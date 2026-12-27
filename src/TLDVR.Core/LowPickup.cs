using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // A squeeze may bridge a small gap to a visible, solid item. Never
    // change the tactile contact test, handoffs, or the item's grip pose.
    private GearItem TryReachPickup(PhysicalHandGrabState hand,Transform anchor,GearItem other)
    {
        float gap=vrPrefs.ReachExtra;
        if(gap<=0 || !_sessionFocused || !(hand.Right?_rightControllerTracked:_leftControllerTracked)
            || ReceivingPalm(hand) is not { } palm || _containerPreview!=null)return null;
        int layers=Physics.DefaultRaycastLayers & ~((1<<MotionHandsLayer)|(1<<VrUiLayer));
        int count=Physics.OverlapSphereNonAlloc(anchor.position,PhysicalGrabRadius+gap,
            _physicalGrabColliders,~0,QueryTriggerInteraction.Collide);
        int exclude=other?other.GetInstanceID():0;
        GearItem nearest=null;
        float best=float.PositiveInfinity;
        _physicalGrabCandidateGearIds.Clear();
        for(int i=0;i<count;i++){
            var hit=_physicalGrabColliders[i];
            if(!hit || !hit.enabled)continue;
            var gear=hit.GetComponentInParent<GearItem>();
            if(!gear || !_physicalGrabCandidateGearIds.Add(gear.GetInstanceID()) ||
                (hand.TouchingItemId!=0 && hand.TouchingItemId!=gear.GetInstanceID()) ||
                !IsPhysicalGrabCandidate(gear,exclude,hand) || IsActiveContainerPreviewGear(gear)
                || PrecisionRound(gear) || !TryGetGearWorldVisualBounds(gear,out var bounds))continue;
            var solid=FindClosestSolidGearCollider(gear,palm);
            if(!solid)continue;
            var point=bounds.ClosestPoint(palm);
            var distance=Mathf.Max(Vector3.Distance(palm,point),Vector3.Distance(palm,GetSupportedColliderClosestPoint(solid,palm)));
            if(distance>gap || distance>=best || IsInvalidLooseGearHoverTarget(gear.gameObject)
                || LongReachBlocked(anchor.position,gear.transform))continue;
            if(Physics.Linecast(palm,point,out var block,layers,QueryTriggerInteraction.Ignore)
                && block.collider && block.collider.GetComponentInParent<GearItem>()!=gear)continue;
            nearest=gear;
            best=distance;
            hand.HoveredContact=point;
        }
        if(nearest)PulseControllerHaptics(hand.Right,.18f,.035f);
        return nearest;
    }

    // One short downward query on a fresh grip, only after direct contact missed.
    // The existing eligibility, door, ownership and seating paths still decide.
    private GearItem TryLowPickup(PhysicalHandGrabState hand, Transform anchor, GearItem other)
    {
        var player=GameManager.GetPlayerTransform();
        var pm=GameManager.GetPlayerManagerComponent();
        if (!player || !pm || !_xrWorldCamera || !_sessionFocused
            || !(hand.Right ? _rightControllerTracked : _leftControllerTracked)
            || ReceivingPalm(hand) is not { } palm) return null;
        bool crouching=pm.PlayerIsCrouched();
        bool seated=vrPrefs.Seated && crouching;
        var floor=player.position.y;
        var extra=vrPrefs.ReachExtra;
        if (!FloorReach.Eligible(palm.y-floor,_xrWorldCamera.transform.position.y-floor,crouching,seated,extra)) return null;
        var down=FloorReach.Down(seated,extra);
        var centre=palm-Vector3.up*(down*.5f);
        var count=Physics.OverlapSphereNonAlloc(centre,down*.5f+.09f+extra,_physicalGrabColliders,~0,QueryTriggerInteraction.Collide);
        int exclude=other ? other.GetInstanceID() : 0;
        var best=float.PositiveInfinity;
        GearItem nearest=null;
        _physicalGrabCandidateGearIds.Clear();
        for (int i=0;i<count;++i)
        {
            var c=_physicalGrabColliders[i];
            if (!c || !c.enabled) continue;
            var gear=c.GetComponentInParent<GearItem>();
            if (!gear || !_physicalGrabCandidateGearIds.Add(gear.GetInstanceID())
                || IsActiveContainerPreviewGear(gear) || !IsPhysicalGrabCandidate(gear,exclude,hand)
                || !FindClosestSolidGearCollider(gear,palm) || !TryGetGearWorldVisualBounds(gear,out var bounds)) continue;
            var contact=bounds.ClosestPoint(palm);
            var delta=contact-palm;
            float lateral=delta.x*delta.x+delta.z*delta.z;
            if (!FloorReach.Close(contact.y-floor,-delta.y,lateral,seated,extra)) continue;
            var score=lateral*2f+delta.y*delta.y;
            if (score>=best || LongReachBlocked(anchor.position,gear.transform)) continue;
            var layers=Physics.DefaultRaycastLayers & ~((1<<MotionHandsLayer)|(1<<VrUiLayer));
            if (Physics.Linecast(palm,contact,out var hit,layers,QueryTriggerInteraction.Ignore)
                && hit.collider && hit.collider.GetComponentInParent<GearItem>()!=gear) continue;
            hand.HoveredContact=contact;
            nearest=gear;
            best=score;
        }
        if (nearest) PulseControllerHaptics(hand.Right,.18f,.035f);
        return nearest;
    }
}
