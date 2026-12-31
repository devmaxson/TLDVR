#if !WINTERMUTE
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private GameObject tapStart;
    private bool tapRight;
    private ContainerInteraction tapContainer;
    private OpenClose tapDoor;
    private Vector3 tapOrigin;
    private int tapCancelFrame=-1;

    private void RememberTapTarget(GameObject target,bool right)
    {
        if(!vrPrefs.TapActions)return;
        tapStart=target;
        tapRight=right;
    }

    // Only the native interaction started by this precise trigger can continue.
    // Instant interactions stay native. Grip, tools and menu clicks never latch.
    private bool ContinueTappedAction(bool right)
    {
        if(!vrPrefs.TapActions || !tapStart || right!=tapRight || !_sessionFocused
            || _containerPreview!=null || IsGameObjectActive(_menuQuad)
            || !(right?_rightControllerTracked:_leftControllerTracked))return false;
        try{
            var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
            var player=GameManager.GetPlayerManagerComponent();
            var active=player?player.ActiveInteraction:null;
            if(!anchor || active==null)return false;
            var box=active.TryCast<ContainerInteraction>();
            var door=active.TryCast<OpenClose>();
            if(!(box && box.m_IsHoldActive) && !(door && door.m_IsHoldActive))return false;
            var owner=box?box.transform:door.transform;
            var target=tapStart.transform;
            if(owner!=target && !owner.IsChildOf(target) && !target.IsChildOf(owner))return false;
            tapOrigin=anchor.position;
            tapContainer=box;
            tapDoor=door;
            tapStart=null;
            return true;
        }catch{return false;}
    }

    private void CheckTappedAction()
    {
        if(ReferenceEquals(tapContainer,null) && ReferenceEquals(tapDoor,null))return;
        try{
            bool active=tapContainer && tapContainer.m_IsHoldActive || tapDoor && tapDoor.m_IsHoldActive;
            if(active){
                var anchor=tapRight?_rightControllerAnchor:_leftControllerAnchor;
                bool cancel=_leftTriggerPressedThisFrame || _rightTriggerPressedThisFrame;
                if(!cancel && vrPrefs.TapActions && _sessionFocused && anchor
                    && (tapRight?_rightControllerTracked:_leftControllerTracked)
                    && IsFreeInteractionHand(tapRight?_rightPhysicalGrab:_leftPhysicalGrab)
                    && !IsGameObjectActive(_menuQuad) && _containerPreview==null
                    && (anchor.position-tapOrigin).sqrMagnitude<.18f*.18f)return;
                if(cancel)tapCancelFrame=Time.frameCount;
                if(tapContainer)tapContainer.CancelHold();
                else if(tapDoor)tapDoor.CancelHold();
            }
        }catch{ /* The level may have unloaded. Never retain a stale owner. */ }
        tapContainer=null;
        tapDoor=null;
    }
}
#endif
