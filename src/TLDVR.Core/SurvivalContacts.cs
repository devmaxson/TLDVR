#if !WINTERMUTE
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Match the exact branch of WildlifeItemInteraction.PerformInteraction.
    // CanInteract alone also accepts DEAD animals (and spawns a carcass).
    private static bool StunnedPickup(WildlifeItemInteraction target)
        =>target && target.isActiveAndEnabled && target.m_WildlifeItem && target.m_BaseAi &&
          target.m_BaseAi.GetAiMode()==AiMode.Stunned && target.CanInteract;
    private static Vector3 AnimalCentre(WildlifeItemInteraction target)
        =>target.m_BaseAi.transform.position+Vector3.up*.11f;

    private static bool WithinAnimal(Vector3 position,WildlifeItemInteraction target)
    {
        var offset=position-AnimalCentre(target);
        return WildlifeReach.Contains(offset.x,offset.y,offset.z);
    }
    private int wildlifePress=-1,mealPress=-1;

    // The hand that picked up the animal remains its owner. A fresh
    // opposite grip and relative wrist turn replace the flat fire button.
    private WildlifeItem rescuedAnimal;
    private bool rescuedRight,releaseAnimal;
    private int animalGeneration;
    private float animalWaitUntil;

    private void ClearAnimalHold()
    {
        rescuedAnimal=null;
        releaseAnimal=false;ResetAnimalView();
    }

    private bool AnimalInputValid()
        => handTrial && !viewOnly && _sessionFocused && !_menuWasOpen &&
           !_inspectModeActive && !IsGameObjectActive(_menuQuad) &&
           (rescuedRight?_rightControllerTracked:_leftControllerTracked) &&
           _p5InteractionFocusGeneration==animalGeneration;

    private void UpdateAnimalHold()
    {
        if(!rescuedAnimal){ClearAnimalHold();return;}
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || !pm.m_ItemInHands || pm.m_ItemInHands.m_WildlifeItem!=rescuedAnimal ||
            !pm.IsHoldingWildlifeItem()){
            if(Time.unscaledTime>animalWaitUntil)ClearAnimalHold();
            return;
        }
        animalWaitUntil=0;
        if(!AnimalInputValid()){
            animalTwist.Clear();releaseAnimal=false;
            animalGeneration=_p5InteractionFocusGeneration;
            return;
        }
        if(Time.frameCount==wildlifePress)return;
        var grip=rescuedRight?_rightGripButton:_leftGripButton;
        if(animalDecision || animalReleasing)return;
        if(grip.ReleasedThisFrame){releaseAnimal=true;animalTwist.Clear();}
        if(!releaseAnimal){AnimalChoice(grip);return;}
        if(!rescuedAnimal.IsActionAllowed())return;
        releaseAnimal=false;animalReleasing=true;
        InputManager.ExecuteAltFire();
        SupportNote("wildlife=release-command");
    }

    private bool TouchWildlife(GameObject target,bool right)
    {
        if(!handTrial || viewOnly || !target)return false;
        var hit=target.GetComponentInParent<WildlifeItemInteraction>();
        if(!StunnedPickup(hit))return false;
        var pm=GameManager.GetPlayerManagerComponent();
        var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
        if(!pm || !anchor || pm.m_ItemInHands || pm.IsActionInProgress || pm.GetControlMode()!=PlayerControlMode.Normal)return true;
        LiftStunned(right?_rightPhysicalGrab:_leftPhysicalGrab,anchor,pm,hit.m_WildlifeItem);
        return true;
    }

    private bool LiftStunned(PhysicalHandGrabState hand,Transform anchor,PlayerManager pm,WildlifeItem expected=null)
    {
        if(wildlifePress==Time.frameCount)return true;
        if(!handTrial || viewOnly || !IsFreeInteractionHand(hand) || !_sessionFocused ||
            pm.IsHoldingWildlifeItem())return false;
        Vector3 palm=ReceivingPalm(hand)??anchor.position;
        int n=NearHearth(palm,.105f);
        WildlifeItemInteraction best=null;
        float score=float.PositiveInfinity;
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var target=hit.GetComponentInParent<WildlifeItemInteraction>();
            if(!StunnedPickup(target) || (expected && target.m_WildlifeItem!=expected))continue;
            var point=AnimalCentre(target);
            if(!WithinAnimal(palm,target) && !WildlifeContact.AtLimb(target.m_BaseAi,palm,out point))continue;
            float d=(point-palm).sqrMagnitude;
            if(d>score || (Physics.Linecast(palm,point,out var block,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                block.collider && block.collider.GetComponentInParent<WildlifeItemInteraction>()!=target))continue;
            best=target;score=d;
        }
        if(!StunnedPickup(best))return false;
        wildlifePress=Time.frameCount;
        var animal=best.m_WildlifeItem;
        ClearAnimalHold();
        animalStart=AnimalCentre(best);
        BeginLiftPreview(best.m_BaseAi,palm);
        bool success=false;
        try{success=best.PerformInteraction();}
        finally{if(!success)EndLiftPreview();}
        if(success){
            rescuedAnimal=animal;rescuedRight=hand.Right;
            try{ShowLiftPreview();}catch{EndLiftPreview();}
            animalGeneration=_p5InteractionFocusGeneration;
            animalWaitUntil=Time.unscaledTime+1.5f;
            PulseControllerHaptics(hand.Right,.18f,.035f);
            SupportNote("wildlife=stunned-pickup");
        }
        return true;
    }

    // Only the native placement owner may inspect or collect a meal.
    // It can be a dummy whose own renderers are disabled. The cooked
    // GearItem may be a non-interactive child or represented by a prop.
    private bool BurnerBounds(CookingSlot slot,GearItem gear,out Bounds shape)
    {
        shape=default;
        if(!slot || !gear || !gear.m_CookingPotItem || gear.m_InPlayerInventory)return false;
        var pot=gear.m_CookingPotItem;
        if(!pot.IsDummyPot() && TryGetGearWorldVisualBounds(gear,out shape))return true;
        var meal=pot.m_GearItemBeingCooked;
        if(!meal || meal.m_InPlayerInventory || IsGearOwnedByEitherVrHand(meal))return false;
        var seat=slot.m_GearPlacePoint;
        if(!seat || seat.GetPlacedGear()!=gear)return false;
        var pos=seat.transform.position;
        if(TryGetGearWorldVisualBounds(meal,out shape) && (pos-shape.center).sqrMagnitude<.0625f &&
            shape.size.sqrMagnitude<.26f)return true;
        if(!pot.IsDummyPot())return false;
        shape=new Bounds(pos+Vector3.up*.053f,new Vector3(.105f,.115f,.105f));
        return true;
    }

    private bool InspectBurner(Transform anchor,GameObject target)
    {
        if(mealPress==Time.frameCount)return true;
        if(!handTrial || !anchor || viewOnly || _inspectModeActive || !_sessionFocused)return false;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress || pm.m_ItemInHands)return false;
        var hitGear=target?target.GetComponentInParent<GearItem>():null;
        float score=.11f*.11f;
        CookingSlot nearest=null;GearItem owner=null;
        int n=NearHearth(anchor.position,.32f);
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var slot=hit.GetComponentInParent<CookingSlot>();
            if(!slot || !slot.isActiveAndEnabled || !slot.m_GearPlacePoint)continue;
            var gear=slot.m_GearPlacePoint.GetPlacedGear();
            if(!gear || !gear.m_CookingPotItem || gear.m_InPlayerInventory || IsGearOwnedByEitherVrHand(gear))continue;
            var pot=gear.m_CookingPotItem;
            if(!pot.IsCookingSomething() || pot.IsBeingPlaced() || pot.m_IsBeingInspected ||
                (hitGear && hitGear!=gear && hitGear!=pot.m_GearItemBeingCooked) ||
                !BurnerBounds(slot,gear,out var shape))continue;
            float d=shape.SqrDistance(anchor.position)+.025f*(anchor.position-shape.center).sqrMagnitude;
            if(d>=score || (Physics.Linecast(anchor.position,shape.ClosestPoint(anchor.position),out var block,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && block.collider &&
                block.collider.GetComponentInParent<CookingSlot>()!=slot &&
                block.collider.GetComponentInParent<GearItem>()!=gear &&
                (!pot.m_GearItemBeingCooked || block.collider.GetComponentInParent<GearItem>()!=pot.m_GearItemBeingCooked)))continue;
            score=d;nearest=slot;owner=gear;
        }
        if(!owner || !nearest || nearest.m_GearPlacePoint.GetPlacedGear()!=owner)return false;
        mealPress=Time.frameCount;
        SupportNote("burner=meal-interact");
#if !STORY
        try{ BeforePlateInteraction(nearest,owner); }catch{plateLook=null;}
#endif
        owner.m_CookingPotItem.PerformInteraction();
        return true;
    }
}
#endif
