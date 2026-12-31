using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Private interaction trial. One empty hand can brace against a wall
    // or the floor in native crouch. No world anchors or player transforms
    // are moved. Grip, loot and the physical thumbsticks take precedence.
    private SurfaceStroke brace;
    private bool bracedRight,braceDisabled;
    private int braceGeneration,braceFrame=-1;
    private Vector3 braceAt,braceBody,braceLocal,braceForward;
    private Collider braceWall;
    private Vector2 braceInput;
    private int braceSamples,braceReads;
    private float bracePeak;
    private string braceStatus;

    private void LeaveSurface()
    {
        brace=default;braceInput=default;braceWall=null;
    }

    private bool TouchSurface(bool right,float dt)
    {
        var button=right?_rightGripButton:_leftGripButton;
        if(!button.Held || (!brace.Attached && !button.PressedThisFrame)){
            if(brace.Attached)braceStatus="released";
            return false;
        }
        var hand=right?_rightPhysicalGrab:_leftPhysicalGrab;
        var palm=right?_rightControllerAnchor:_leftControllerAnchor;
        var target=right?_rightHandInteractionTarget:_leftHandInteractionTarget;
        if(!(right?_rightControllerTracked:_leftControllerTracked) || !palm ||
            !IsFreeInteractionHand(hand) || hand.NativeReleasePending){
            braceStatus="hand";return false;
        }
        // Once held, a passing highlight must not count as a new pickup.
        // Real object ownership still takes precedence on every sample.
        if(!brace.Attached && (hand.TouchingItemId!=0 || hand.ContactGripItemId!=0 || target || ReachFor(hand).Target)){
            braceStatus="target";return false;
        }
        bool start=!brace.Attached;
        if(start){
            braceStatus="surface";
            var eye=_xrWorldCamera.transform.position;
            var ray=palm.position-eye;
            float length=ray.magnitude;
            if(length<.21f || length>1.17f ||
               !ReachRay(eye,ray/length,length+.082f,out var hit) ||
               Mathf.Abs(length-hit.distance)>.081f)return false;
            var c=hit.collider;
            // Small props, animated objects, characters and usable objects
            // are not handholds. Reject ceilings and steeply slanted props.
            if(!c || c.attachedRigidbody || c.isTrigger)return false;
            var size=c.bounds.size;
            float facing=Mathf.Abs(hit.normal.y);
            if(hit.normal.y<-.32f ||
                (facing>.32f && facing<.85f) || Mathf.Max(size.x,size.z)<.60f ||
                (facing<=.32f?size.y<.85f:Mathf.Min(size.x,size.z)<.60f) ||
                c.GetComponentInParent<GearItem>() || c.GetComponentInParent<Container>() ||
                c.GetComponentInParent<BodyHarvest>() || c.GetComponentInParent<Fire>())return false;
            bracedRight=right;braceAt=hit.point;braceWall=c;braceGeneration=_p5InteractionFocusGeneration;
            braceSamples=braceReads=0;bracePeak=0;
        }else if(!braceWall || !braceWall.enabled || !braceWall.gameObject.activeInHierarchy ||
            (braceAt-palm.position).sqrMagnitude>.25f || braceGeneration!=_p5InteractionFocusGeneration){
            braceStatus="lost";return false;
        }
        Vector3 local=Quaternion.Inverse(_trackingOriginRotation)*(right?_rightControllerLocalPosition:_leftControllerLocalPosition);
        brace.Update(start,true,local.x,local.z,dt);
        if(!brace.Attached){braceStatus="discontinuity";return false;}
        braceSamples++;braceStatus="active";
        var body=GameManager.GetPlayerTransform();
        if(!body || !_worldCamera)return false;
        Vector3 forward=Vector3.ProjectOnPlane(_worldCamera.transform.forward,Vector3.up).normalized;
        if(forward.sqrMagnitude<.98f)return false;
        if(start){
            braceBody=body.position;braceLocal=local;braceForward=forward;
            PulseControllerHaptics(right,.12f,.032f);
        }else{
            Vector3 delta=body.position-braceBody;
            if(delta.sqrMagnitude>.8f*.8f || Vector3.Dot(forward,braceForward)<.967f){
                braceStatus="turn";return false;
            }
            Vector3 side=Vector3.Cross(Vector3.up,braceForward);
            brace.MatchTravel(braceLocal.x-local.x,braceLocal.z-local.z,
                Vector3.Dot(delta,side),Vector3.Dot(delta,braceForward));
            if(!brace.Attached)return false;
        }
        braceInput=new Vector2(brace.X,brace.Z);
        bracePeak=Mathf.Max(bracePeak,braceInput.magnitude);
        return true;
    }

    private void BracedAxis(ref Vector2 result)
    {
        if(!brace.Attached)return;
        if(result.sqrMagnitude>.0001f || !_sessionFocused || Time.frameCount-braceFrame>1 ||
            !(bracedRight?_rightGripButton:_leftGripButton).Held){
            braceStatus=result.sqrMagnitude>.0001f?"stick":"expired";
            LeaveSurface();return;
        }
        braceReads++;
        result=braceInput;
    }

    // Some native gait states query the axes from fixed steps only. Sample
    // the tracked hand once per normal interaction frame, after pickups.
    private void ReadBracedHand()
    {
        if(braceDisabled || !handTrial || viewOnly)return;
        try{
            if(!brace.Attached && !_leftGripButton.PressedThisFrame && !_rightGripButton.PressedThisFrame)return;
            var player=GameManager.GetPlayerManagerComponent();
            if(!_trackingOriginCaptured || !_sessionFocused || !_xrWorldCamera ||
               !Application.isFocused || _menuWasOpen || _p5LoadingPresentationActive || _inspectModeActive ||
               _titleActive || _calibrationHand!=null || Time.timeScale<=0 || vrOpen || IsGameObjectActive(_menuQuad) ||
               !player || player.GetControlMode()!=PlayerControlMode.Normal || player.IsActionInProgress ||
               !player.PlayerIsCrouched() || WorkingInWorld || satchel!=null || _p5WristCalibrationActive){
                braceStatus="context";LeaveSurface();return;
            }
            if(braceFrame!=Time.frameCount){
                if(brace.Attached && Time.frameCount-braceFrame>1)LeaveSurface();
                braceFrame=Time.frameCount;
                float dt=Time.unscaledDeltaTime;
                bool active=brace.Attached?TouchSurface(bracedRight,dt):TouchSurface(false,dt)||TouchSurface(true,dt);
                if(!active)LeaveSurface();
            }
        }catch(Exception e){
            LeaveSurface();braceDisabled=true;
            LoggerInstance.Warning("Optional wall grip disabled: "+e.Message);
        }
    }
}
