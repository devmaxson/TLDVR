using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private RopeStroke ropeLeft,ropeRight;
    private Rope motionRope;
    private float ropeInput;
    private int ropeFrame=-1,ropeGeneration;
    private bool ropeHandsFault;
    private readonly Vector3[] ropeContact=new Vector3[2],ropeTangent=new Vector3[2];
    private readonly float[] ropeBlend=new float[2];
    private int ropeDrops,dropFrame,dropGeneration;
    private Rope seatRope;
    private bool restingGrip;
    private bool ropeLoaded;
    private int seatFrame=-1;
    // The trigger puts TLD into Holding before the first physical stroke.
    // Give that support a visible hand. It cannot drive a step or arm a fall.
    private void RestAtRope(PlayerClimbRope climb,float seconds)
    {
        if(!restingGrip || !_leftControllerTracked || !_xrWorldCamera || !motionRope ||
            !IsFreeInteractionHand(_leftPhysicalGrab) || climb.GetClimbingState()!=ClimbingState.Holding)return;
        var curve=motionRope.m_Spline;
        if(!curve || curve.Length<.25f)return;
        var head=_xrWorldCamera.transform;
        var at=climb.m_CurrentSplineParameter;
        var step=.17f/curve.Length;
        var a=curve.GetPositionOnSpline(Mathf.Clamp01(at-6*step));
        var target=head.position-Vector3.up*.09f;
        float dist=float.PositiveInfinity;
        for(int i=-5;i<=6;i++){
            var b=curve.GetPositionOnSpline(Mathf.Clamp01(at+step*i));
            var span=b-a;
            if(span.sqrMagnitude>.00001f){
                var pos=a+span*Mathf.Clamp01(Vector3.Dot(target-a,span)/span.sqrMagnitude);
                var gap=(pos-target).sqrMagnitude;
                if(gap<dist && Vector3.Dot(pos-head.position,head.forward)>.13f){
                    dist=gap;ropeContact[0]=pos;ropeTangent[0]=span.normalized;
                }
            }
            a=b;
        }
        if(dist>5.85f)return;
        ropeBlend[0]=Mathf.MoveTowards(seatFrame>=Time.frameCount-1?ropeBlend[0]:0f,1f,Mathf.Clamp(seconds,0,.04f)*5.5f);
        seatFrame=Time.frameCount;
    }
    // Bring the climbing socket within arm's reach of the actual spline.
    // XR translation is applied afterwards. Never correct a tracked head turn.
    private int ropeSocketFrame=-1;
    private Vector3 ropeApproach;
    private Vector3 RopeSocket(Vector3 native)
    {
        if(ropeSocketFrame==Time.frameCount)return native+ropeApproach;
        try{
            if(ropeSocketFrame<Time.frameCount-1)ropeApproach=Vector3.zero;
            ropeSocketFrame=Time.frameCount;
            var climb=GameManager.GetPlayerClimbRopeComponent();
            var curve=climb?.m_Rope?.m_Spline;
            Vector3 desired=Vector3.zero;
            if(curve && !climb.IsInOnOffTransition() && !climb.IsSlipping && !climb.FallingWithoutRecovery()){
                float at=climb.m_CurrentSplineParameter;
                var point=curve.GetPositionOnSpline(at);
                var along=point-curve.GetPositionOnSpline(Mathf.Clamp01(at+.20f/Mathf.Max(1f,curve.Length)));
                var planar=Vector3.ProjectOnPlane(point-native,Vector3.up);
                float gap=planar.magnitude;
                if(gap>.46f && gap<2.35f && Mathf.Abs(point.y-native.y)<1.9f && Mathf.Abs(along.normalized.y)>.75f){
                    float amount=Mathf.Min(1.34f,gap-.46f);
                    if(Physics.Raycast(native,planar.normalized,out var wall,amount+.17f,P5DecalMask,QueryTriggerInteraction.Ignore))
                        amount=Mathf.Clamp(wall.distance-.17f,0,amount);
                    desired=planar.normalized*amount;
                }
            }
            float dt=Mathf.Clamp(Time.unscaledDeltaTime,0,.045f);
            ropeApproach=Vector3.MoveTowards(ropeApproach,desired,(climb && climb.IsSlipping?2.45f:1.55f)*dt);
        }catch{ropeApproach=Vector3.zero;}
        return native+ropeApproach;
    }

    private Rope dropRope;
    private void TryBeginRopeFall(PlayerClimbRope climb,int frame)
    {
        if(!dropRope)return;
        var rope=dropRope;
        dropRope=null;
        if(!handTrial || viewOnly || !climb || !climb.isActiveAndEnabled || !climb.m_Rope || climb.m_Rope!=rope ||
           !_sessionStarted || !Application.isFocused || !_sessionFocused || !_leftControllerTracked ||
           !_rightControllerTracked || _leftGripButton.Held || _rightGripButton.Held ||
           frame-dropFrame is <0 or >1 || dropGeneration!=_p5InteractionFocusGeneration ||
           _menuWasOpen || _p5LoadingPresentationActive || _inspectModeActive || _titleActive ||
           _calibrationHand!=null || Time.timeScale<=0 || GameManager.m_IsPaused || vrOpen || IsGameObjectActive(_menuQuad) ||
           climb.IsSlipping || climb.FallingWithoutRecovery() || climb.IsInOnOffTransition())return;
        // The native RequestFall flag (-1) is only consumed in the moving
        // branch of GetPositionOnRope. A stationary climber needs the same
        // entry point, once, before the next native position evaluation.
        climb.SlipBegin(-1f);
        // 2.61 first plays a scripted slide, then a hang, then the actual
        // dynamic fall (stage 2). A deliberate final release skips the wind-up.
        // Leave the native physics helper, exit, damage and landing intact.
        var stages=climb.m_Anim_SlipStageParams;
        if(climb.IsSlipping && !climb.m_FallWillRecover && stages!=null && stages.Length==6 &&
            stages[0].x>0 && stages[1].x>0 && stages[2].x==0 && climb.m_Anim_SlipStageIndex==0){
            float at=climb.m_CurrentSplineParameter;
            stages[0]=new Vector3(.001f,at,0);
            stages[1]=new Vector3(.001f,at,0);
            stages[2]=new Vector3(0,at,Mathf.Max(0,1-at));
            if(ropeDrops<4)LoggerInstance.Msg("P5-ROPE manual release to physics");
        }
        if(ropeDrops++<4)LoggerInstance.Msg($"P5-ROPE final grip released. Native slip={climb.IsSlipping} fall={climb.FallingWithoutRecovery()} state={climb.GetClimbingState()}");
    }
    private static bool RopePresentationActive()
    {
        try{return GameManager.GetPlayerManagerComponent()?.GetControlMode()==PlayerControlMode.Climbing;}
        catch{return false;}
    }
    private bool RopeBound(bool right)=>handTrial && motionRope && !ropeHandsFault &&
        ropeFrame>=Time.frameCount-1 && ((right?ropeRight:ropeLeft).Attached ||
            !right && restingGrip && seatFrame==Time.frameCount);

    private void PlaceRopeGrip(MotionHandVisual visual,bool right)
    {
        if(!handTrial || visual?.HasNativePalmFrame!=true || !visual.PoseRenderer ||
           !visual.HandObject || !_xrWorldCamera)return;
        int n=right?1:0;
        var wrist=visual.HandObject.transform;
        var palm=visual.PoseRenderer.transform;
        var eye=_xrWorldCamera.transform.position;
        // A far-off AIM command can survive the native transition into the
        // climbing camera. Keep the display wrist inside the shoulder's reach.
        // Leave the tracked controller and interaction tests untouched.
        var centreWrist=palm.TransformPoint(visual.NativePalmWrist);
        var shoulder=eye+Vector3.down*.21f+_xrWorldCamera.transform.right*(right?.18f:-.18f);
        var reach=centreWrist-shoulder;
        if(reach.sqrMagnitude>.4356f)wrist.position+=Vector3.ClampMagnitude(reach,.66f)-reach;
        if(!RopeBound(right))return;
        var line=ropeTangent[n];
        if(line.sqrMagnitude<.8f)return;
        if(line.y<0)line=-line;
        var centre=ropeContact[n];
        // Bring the knuckle row parallel to the rope. Its normal points
        // towards the gap between the fingers and the thumb on either hand.
        var sight=Vector3.ProjectOnPlane(centre-eye,line).normalized;
        var normal=Vector3.ProjectOnPlane((right?-1:1)*Vector3.Cross(line,sight)+sight*.26f,line).normalized;
        if(normal.sqrMagnitude<.8f)return;
        var across=palm.TransformDirection(visual.NativePalmAcross);
        var inward=palm.TransformDirection(visual.NativePalmNormal);
        float b=ropeBlend[n];
        var align=Quaternion.LookRotation(normal,line)*Quaternion.Inverse(Quaternion.LookRotation(inward,across));
        wrist.rotation=Quaternion.Slerp(wrist.rotation,align*wrist.rotation,b);
        var gripPoint=palm.TransformPoint(visual.NativePalmWrist+visual.NativePalmAlong*(visual.NativePalmLength*.96f))
                        +palm.TransformDirection(visual.NativePalmNormal)*.023f;
        // The native camera may be further from the cliff than arm's length.
        var target=centre;
        if((target-shoulder).sqrMagnitude>.74f*.74f)
            target=eye+Vector3.ClampMagnitude(centre-eye,.62f);
        // Keep the two fists apart on the same projected knot.
        if(RopeBound(!right)){
            var other=ropeContact[1-n];
            float separation=Vector3.Dot(target-other,line);
            if(Mathf.Abs(separation)<.095f){
                float sign=separation>.005f?1:separation<-.005f?-1:right?1:-1;
                target+=line*((.095f*sign-separation)*.5f);
            }
        }
        wrist.position+=(target-gripPoint)*Mathf.SmoothStep(0f,1f,b);
    }

    // The game reads only the sign above its threshold. Restrict its
    // step length for one hand-driven motion step. Do not patch the
    // vector-returning pose query or change stamina, terrain, or rope state.
    private float ropeMetres;
    private bool paceReady;
    private int paceFrame=-1;
    private PlayerClimbRope limitedStep;
    private RopeStroke.Step ropeStep;
    private float fullStride;
    private void InstallRopePace()
    {
        try{
            var advance=AccessTools.Method(typeof(PlayerClimbRope),"UpdatePosition",Type.EmptyTypes);
            if(advance==null || advance.ReturnType!=typeof(void))return;
            _harmony.Patch(advance,prefix:new HarmonyMethod(typeof(CoreMod),nameof(StartClimbStep)),
                finalizer:new HarmonyMethod(typeof(CoreMod),nameof(FinishClimbStep)));
            paceReady=true;
        }catch(Exception e){LoggerInstance.Warning("Optional hand pull unavailable: "+e.Message);}
    }

    private static void StartClimbStep(PlayerClimbRope __instance)
    {
        var mod=Instance;
        if(mod==null || !mod.paceReady || mod.ropeHandsFault)return;
        try{
            int frame=Time.frameCount;
            mod.paceFrame=frame;
            if(mod.dropRope)mod.TryBeginRopeFall(__instance,frame);
            if(mod.ropeFrame!=frame || mod.ropeInput==0 || !mod.motionRope ||
               __instance.m_Rope!=mod.motionRope || __instance.IsSlipping || __instance.IsInOnOffTransition())return;
            float top=mod.ropeInput>0?__instance.m_ClimbSpeedUpFullyRested:__instance.m_ClimbSpeedDownFullyRested;
            float stride=__instance.m_Anim_UnitMotion;
            if(!float.IsFinite(stride) || stride<=0)return;
            float reduced=mod.ropeStep.Length(__instance.m_CurrentSplineParameter,mod.motionRope.m_Spline.Length,
                Math.Sign(mod.ropeInput),mod.ropeMetres,Time.deltaTime,top,stride);
            mod.fullStride=stride;
            mod.limitedStep=__instance;
            __instance.m_Anim_UnitMotion=reduced;
        }catch(Exception e){
            mod.RestoreClimbStep();
            mod.ropeHandsFault=true;
            mod.LoggerInstance.Warning("Rope hand pace suspended: "+e.Message);
        }
    }

    private void RestoreClimbStep()
    {
        var step=limitedStep;
        if(ReferenceEquals(step,null))return;
        try{
            if(step)step.m_Anim_UnitMotion=fullStride;
            limitedStep=null;
        }catch(Exception e){
            if(!ropeHandsFault)LoggerInstance.Warning("Rope pace restoration: "+e.Message);
            ropeHandsFault=true;
        }
    }

    private static Exception FinishClimbStep(Exception __exception)
    {
        Instance?.RestoreClimbStep();
        return __exception;
    }

    private void LeaveRope()
    {
        RestoreClimbStep();
        ropeStep=default;
        motionRope=null;
        ropeLoaded=false;
        ropeLeft=ropeRight=default;
        ropeBlend[0]=ropeBlend[1]=0;
        ropeInput=0;
        ropeFrame=-1;
    }

    private float ReadRopeHand(ref RopeStroke stroke,bool right,float seconds)
    {
        var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
        bool tracked=right?_rightControllerTracked:_leftControllerTracked;
        var grip=right?_rightGripButton:_leftGripButton;
        var hand=right?_rightPhysicalGrab:_leftPhysicalGrab;
        bool take=grip.PressedThisFrame || (restingGrip && grip.Held);
        if(!tracked || !anchor || !grip.Held || !IsFreeInteractionHand(hand) ||
            (!stroke.Attached && !take)){
            stroke=default;
            return 0;
        }
        var curve=motionRope.m_Spline;
        if(!curve){stroke=default;return 0;}
        // TLD deliberately keeps the camera clear of the cliff. Its visible
        // climbing rope can be over a metre in front of the player. On the
        // active rope, accept closing a fist over its image as well as touch.
        var position=anchor.position;
        var eye=_xrWorldCamera?.transform;
        if(!eye){stroke=default;return 0;}
        var p=eye.position;
        var reach=position-p;
        float range=reach.magnitude;
        var sight=reach.normalized;
        var forward=eye.forward;
        if(!float.IsFinite(range) || !stroke.Attached && (range<.18f || Vector3.Dot(reach,forward)<.11f)){stroke=default;return 0;}
        var climb=GameManager.GetPlayerClimbRopeComponent();
        float at=climb.m_CurrentSplineParameter,step=.48f/Mathf.Max(1f,curve.Length);
        float gap=float.PositiveInfinity;
        Vector3 point=default,tangent=default;
        var a=curve.GetPositionOnSpline(Mathf.Clamp01(at-step*4f))-p;
        for(int i=-3;i<=4;i++){
            var b=curve.GetPositionOnSpline(Mathf.Clamp01(at+step*i))-p;
            var span=b-a;
            var normal=span-Vector3.Dot(span,sight)*sight;
            var t=normal.sqrMagnitude<=1e-8f?0:Mathf.Clamp01(-Vector3.Dot(normal,a)/normal.sqrMagnitude);
            var visual=a+t*span;
            float depth=Vector3.Dot(visual,sight);
            float error=RopeStroke.Sight(range,depth,(visual-sight*depth).magnitude,Vector3.Dot(visual,forward));
            if(error<gap){gap=error;point=visual;tangent=span;}
            var touch=a+Vector3.Project(reach-a,span);
            if(Vector3.Dot(touch-a,span)>=0 && Vector3.Dot(touch-b,span)<=0){
                float direct=(touch-reach).magnitude;
                if(direct<gap){gap=direct;point=touch;tangent=span;}
            }
            a=b;
        }
        if(!stroke.Attached && gap<=.148f &&
           (!ReachRay(p,point.normalized,Mathf.Max(.01f,point.magnitude-.04f),out var barrier,true) ||
            barrier.collider && !barrier.collider.transform.IsChildOf(motionRope.transform))){
            stroke=default;
            return 0;
        }
        bool prior=stroke.Attached;
        float height=right?_rightControllerLocalPosition.y:_leftControllerLocalPosition.y;
        float axis=stroke.Read(height,prior?0f:gap,take,grip.Held,seconds);
        if(stroke.Attached){
            int n=right?1:0;
            // Latch the same world point for the lifetime of this grip.
            // Movement comes only from the change in tracked arm height.
            if(!prior){
                ropeContact[n]=p+point;
                ropeTangent[n]=tangent.normalized;
            }
            ropeBlend[n]=Mathf.MoveTowards(prior?ropeBlend[n]:0f,1f,Mathf.Min(.04f,seconds)*9f);
            if(!prior)PulseControllerHaptics(right,.26f,.049f);
        }
        return axis;
    }

    private void ClimbingAxis(ref Vector2 result)
    {
        if(ropeHandsFault || !paceReady)return;
        try{
            var climb=GameManager.GetPlayerClimbRopeComponent();
            if(Mathf.Abs(result.y)>.001f || !climb || !climb.m_Rope || !climb.isActiveAndEnabled ||
               !_sessionFocused || !Application.isFocused || _menuWasOpen || _p5LoadingPresentationActive ||
               _inspectModeActive || _titleActive || _calibrationHand!=null || Time.timeScale<=0 ||
               climb.IsSlipping || climb.IsInOnOffTransition() || vrOpen || IsGameObjectActive(_menuQuad)){
                LeaveRope();
                return;
            }
            if(motionRope!=climb.m_Rope || ropeGeneration!=_p5InteractionFocusGeneration){
                LeaveRope();
                motionRope=climb.m_Rope;
                ropeGeneration=_p5InteractionFocusGeneration;
            }
            if(seatRope!=motionRope){
                seatRope=motionRope;restingGrip=true;seatFrame=-1;
            }
            if(ropeFrame!=Time.frameCount){
                ropeFrame=Time.frameCount;
                float seconds=Time.unscaledDeltaTime;
                // A long pull can move the fist outside the acquisition cone.
                // Keep its load until a real release. Tracking loss never drops a player.
                if(!_leftControllerTracked || !_rightControllerTracked || seconds>.15f)ropeLoaded=false;
                bool lastRelease=handTrial && ropeLoaded && _leftControllerTracked && _rightControllerTracked &&
                    (_leftGripButton.ReleasedThisFrame || _rightGripButton.ReleasedThisFrame);
                var left=ReadRopeHand(ref ropeLeft,false,seconds);
                var right=ReadRopeHand(ref ropeRight,true,seconds);
                if(ropeLeft.Attached || ropeRight.Attached){
                    restingGrip=false;
                    ropeLoaded=_leftControllerTracked && _rightControllerTracked;
                }
                else if(restingGrip)RestAtRope(climb,seconds);
                if(lastRelease && !ropeLeft.Attached && !ropeRight.Attached &&
                   !_leftGripButton.Held && !_rightGripButton.Held &&
                   !climb.FallingWithoutRecovery() && !GameManager.m_IsPaused &&
                   _sessionStarted && seconds>0 && seconds<=.15f){
                    // Authoritative fall, landing, injury and recovery stay in TLD.
                    LeaveRope();
                    dropRope=climb.m_Rope;
                    dropFrame=Time.frameCount;
                    dropGeneration=_p5InteractionFocusGeneration;
                    return;
                }
                ropeInput=RopeStroke.Together(left,right);
                if(ropeInput==0)ropeStep=default;
                ropeMetres=ropeInput==0?0:Mathf.Max(ropeLeft.Velocity,ropeRight.Velocity);
            }
            if(ropeInput!=0 && paceFrame>=0 && Time.frameCount-paceFrame<=1)result.y=Mathf.Sign(ropeInput);
        }catch(Exception e){
            LeaveRope();ropeHandsFault=true;
            LoggerInstance.Warning("Optional rope grips disabled: "+e.Message);
        }
    }
}
