#if !WINTERMUTE
using Il2Cpp;
using Il2CppTLD.Trader;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One UI owner: keep the original moving text quads and the game's own
    // SelectDialogueChoice dispatch (including its dialogue and trade gates).
    private TraderRadio talkStation;
    private Il2CppSystem.Action pendingRadioAction;
    private int resumeRadioFrame;
    private static bool SkipRadioSync(TraderRadio __instance, TimelinePlayback.TimelineInfo __0, Il2CppSystem.Action __1)
    {
        var vr=Instance;
        if(vr?._sessionStarted!=true || vr._titleActive || __instance==null || __0==null ||
           __1==null || vr.pendingRadioAction!=null ||
           (__0!=__instance.m_PickupRadioTimeline && __0!=__instance.m_PutdownRadioTimeline))return true;
        vr.talkStation=__instance;
        // The native caller is still setting up the conversation. Leave this
        // stack before returning control to its original completion delegate.
        __instance.EnterRadioState(TraderRadio.RadioState.PlayingTimeline);
        vr.pendingRadioAction=__1;
        vr.resumeRadioFrame=Time.frameCount+1;
        return false;
    }

    private void AdvanceRadioTransition()
    {
        if(pendingRadioAction==null){
            if(_sessionFocused && !_titleActive && !_menuWasOpen && !_inspectModeActive &&
               !HasEncounterControl && !GameManager.m_IsPaused && AtVrRadio &&
               talkStation.m_CurrentState!=TraderRadio.RadioState.PlayingTimeline){
                var live=GameManager.GetPlayerManagerComponent();
                if(live?.GetControlMode()==PlayerControlMode.InConversation)
                    live.SetControlMode(PlayerControlMode.Normal);
            }
            if(!RadioTakesTurnStick && (AtVrRadio || MealInWorld || WorkingInWorld || PhysicalTorchLighting) && _p5LookStickReadable && _sessionFocused)
                StepVrLook(ReadP5FocusedStick(_rightControllerStick,.18f,_p5LookStickReadable,ref _p5LookArmedGeneration));
            return;
        }
        if(Time.frameCount<resumeRadioFrame)return;
        var done=pendingRadioAction;pendingRadioAction=null;
        if(talkStation==null || !talkStation.isActiveAndEnabled)return;
        done.Invoke();
        var pm=GameManager.GetPlayerManagerComponent();
        if(TraderRadio.s_IsOnRadio && pm!=null && pm.GetControlMode()==PlayerControlMode.InConversation){
            // Preserve native conversation state, voice and quest transitions.
            pm.SetControlMode(PlayerControlMode.Normal);
            var view=GameManager.GetVpFPSCamera();
            if(view!=null){
                view.SetPitchLimit(talkStation.m_StartPitchLimit);
                view.SetYawLimit(view.transform.rotation,talkStation.m_StartYawLimit);
            }
        }
        LoggerInstance.Msg($"VR radio transition {talkStation.m_CurrentState} control={pm?.GetControlMode()}");
    }

    private sealed class RadioOption
    {
        public TraderDialogueChoice Choice;
        public Renderer Quad;
        public Transform Face;
        public Vector3 Scale, Home;
        public Quaternion Local, Base;
        public Vector3 World;
        public bool Positioned,Selectable,SwayReady;
        public Vector3 FirstSway;
        public Vector3 NativeSway()
        {
            // The same looping curve and clock used by TraderDialogueChoice.Update.
            // No second oscillator, time advance, or feedback of our last pose.
            if(!Choice || Choice.m_TotalSwayTime<=0 || Choice.m_Spline==null)return Vector3.zero;
            var curve=Choice.m_Spline;
            float t=curve.SelectCps(Choice.m_SwayTimer/Choice.m_TotalSwayTime,true);
            var position=curve.CalcPoint(t);
            if(!SwayReady){FirstSway=position;SwayReady=true;}
            var difference=position-FirstSway;
            var parent=Choice.transform.parent;
            var delta=parent?parent.TransformVector(difference):difference;
            return float.IsFinite(delta.sqrMagnitude)?Vector3.ClampMagnitude(delta,.045f):Vector3.zero;
        }
        public MaterialPropertyBlock Saved = new(), Tint = new();
        public void Restore()
        {
            if(Face==null)return;
            Face.localScale=Scale;
            if(Positioned){Face.localPosition=Home;Face.localRotation=Local;}
            if(Quad!=null)Quad.SetPropertyBlock(Saved);
            if(Choice!=null && Choice.IsHovered) Choice.SetHovered(false);
        }
    }
    private readonly List<RadioOption> radioOptions=new();
    private TraderRadio gazeRadio;
    private TraderRadio.RadioState gazeMode;
    private RadioOption gazeChoice;
    private float gazeSeconds, gazeReady, lastGazeAbort;
    private Vector3 previousSelectionRay;
    private const float RadioDwellSeconds=3f;
    private bool gazeMustLeave, gazeFault, gazeConfirmArmed;
    private int gazeFrame=-1;

    private void ClearRadioChoices()
    {
        gazeChoice=null;gazeSeconds=0;gazeRadio=null;gazeConfirmArmed=false;
        answerArmed=int.MinValue;answerDial=default;
        foreach(var option in radioOptions)option.Restore();
        radioOptions.Clear();
    }
    private void DisableRadioGaze(Exception error)
    {
        gazeFault=true;
        LoggerInstance.Warning("Radio gaze returned to controller confirmation: "+error.Message);
        ClearRadioChoices();
    }
    private void PositionRadioOptions()
    {
        if(!TraderRadio.s_IsOnRadio)gazeMustLeave=false;
        if(radioOptions.Count==0)return;
        if(!TraderRadio.s_IsOnRadio || gazeRadio==null || !gazeRadio.isActiveAndEnabled ||
           gazeRadio.m_CurrentState!=gazeMode || !_sessionStarted || _titleActive){
            ClearRadioChoices();return;
        }
        foreach(var option in radioOptions){
            var face=option.Face;
            if(face==null || !face.gameObject.activeInHierarchy)continue;
            var eye=_xrWorldCamera.transform;
            // Move around a fixed station slot. Hit testing uses this same rendered pose.
            var point=option.World+option.NativeSway();
            if(!option.Positioned){
                option.Local=face.localRotation;
                option.Home=face.localPosition;
                option.Base=Quaternion.Inverse(Quaternion.LookRotation(point-eye.position,Vector3.up))*face.rotation;
            }
            if((point-eye.position).sqrMagnitude>.02f)
                face.SetPositionAndRotation(point,Quaternion.LookRotation(point-eye.position,Vector3.up)*option.Base);
            option.Positioned=true;
        }
    }
    // Hide the gameplay dot only over the answer area. This must also work
    // before picking up the microphone, when dwell itself is disarmed.
    private bool RadioAnswerInSight()
    {
        if(radioOptions.Count==0 || !gazeRadio || !TraderRadio.s_IsOnRadio || !_xrWorldCamera)return false;
        if(gazeChoice!=null)return true;
        var eye=_xrWorldCamera.transform;
        var ray=new Ray(eye.position,eye.forward);
        foreach(var o in radioOptions)
        {
            if(!o.Face || !o.Quad || !o.Quad.enabled || !o.Positioned)continue;
            var plane=new Plane(o.Face.forward,o.Face.position);
            if(!plane.Raycast(ray,out var d) || d>4f)continue;
            var offset=ray.GetPoint(d)-o.Face.position;
            if(Mathf.Abs(Vector3.Dot(offset,o.Face.right))<.22f &&
                Mathf.Abs(Vector3.Dot(offset,o.Face.up))<.085f)return true;
        }
        return false;
    }
    private bool DriveRadioGaze(TraderRadio radio)
    {
        if(gazeFault || !_sessionStarted || _xrWorldCamera==null || !TraderRadio.s_IsOnRadio)return false;
        var mode=radio.m_CurrentState;
        if(mode!=TraderRadio.RadioState.ShowingMain && mode!=TraderRadio.RadioState.ShowingConversations &&
           mode!=TraderRadio.RadioState.ShowingCancel)return false;
        var list=radio.m_ActiveDialogueChoices;
        if(list==null || list.Count==0){ClearRadioChoices();return false;}
        bool changed=gazeRadio!=radio || gazeMode!=mode || list.Count!=radioOptions.Count;
        if(!changed)for(int i=0;i<list.Count;i++)if(list[i]!=radioOptions[i].Choice){changed=true;break;}
        var eye=_xrWorldCamera.transform;
        if(changed){
            ClearRadioChoices();
            gazeMode=mode;gazeRadio=radio;gazeReady=Time.unscaledTime+.45f;
            // Each new set owns its own dwell. Never require leaving the last
            // screen's ray before the first hover on a different choice set.
            gazeMustLeave=false;
            for(int i=0;i<list.Count;i++){
                var ch=list[i];var r=ch?.m_QuadRenderer;
                if(r==null){ClearRadioChoices();return false;}
                var face=r.transform;
                var from=radio.transform.position;
                var offset=face.position-from;
                // The feed cable is on the microphone side, opposite the antenna.
            var away=Vector3.ProjectOnPlane(eye.position-from,Vector3.up).normalized;
            var across=Vector3.Cross(Vector3.up,away);
            var point=from+new Vector3(offset.x*.52f,offset.y*.52f+.115f,offset.z*.52f)
                +away*(handTrial?.109f:.062f)+across*.115f; // Leave the entire right label clear of the aerial at the desk.
                var option=new RadioOption{Choice=ch,Quad=r,Face=face,Scale=face.localScale,World=point};
                r.GetPropertyBlock(option.Saved);r.GetPropertyBlock(option.Tint);
                radioOptions.Add(option);
            }
            // Move the entire group so the lowest line clears the caption even
            // while enlarged, without collapsing a three-choice conversation.
            float floor=radio.transform.position.y+(handTrial?.452f:.382f);
            float lowest=radioOptions.Min(o=>o.World.y);
            foreach(var o in radioOptions)o.World+=Vector3.up*(floor-lowest);
            PositionRadioOptions();
        }
        if(gazeFrame==Time.frameCount)return true;
        gazeFrame=Time.frameCount;
        var forward=eye.forward;
        if(gazeMustLeave && Vector3.Angle(previousSelectionRay,forward)>3f)gazeMustLeave=false;
        SampleMotionControllerInput();
        bool holding=UsingMicrophone(radio);
        bool ready=holding && _sessionFocused && !gazeMustLeave && Time.unscaledTime>=gazeReady &&
            Time.timeScale>0f && !IsGameObjectActive(_menuQuad) && !vrOpen && _calibrationHand==null;
        RadioOption best=null;
        float nearest=180;
        if(ready)foreach(var op in radioOptions){
            op.Selectable=false;
            if(op.Quad==null || !op.Quad.enabled || !op.Face.gameObject.activeInHierarchy ||
                !op.Choice.gameObject.activeInHierarchy || op.Choice.m_UILabel==null ||
                string.IsNullOrWhiteSpace(op.Choice.m_UILabel.text))continue;
            var toChoice=op.Face.position-eye.position;
            if(toChoice.sqrMagnitude<.04f || toChoice.sqrMagnitude>16f ||
                op.Choice.m_QuadRenderTextureGrabber?.m_RenderTexture==null ||
                (op.Face.position-radio.transform.position).sqrMagnitude>1.44f)continue;
            op.Selectable=true;
            // Test the whole rendered line, including either end of long translations.
            var ray=new Ray(eye.position,forward);
            float angle=Vector3.Angle(forward,toChoice);
            var plane=new Plane(op.Face.forward,op.Face.position);
            if(plane.Raycast(ray,out float distance)){
                var local=op.Face.InverseTransformPoint(ray.GetPoint(distance));
                var extent=Mathf.Clamp(.0054f*op.Choice.m_UILabel.text.Length,.045f,.158f);
                local.x=Mathf.Clamp(local.x,-extent,extent);
                local.y=Mathf.Clamp(local.y,-.027f,.027f);local.z=0;
                angle=Vector3.Angle(forward,op.Face.TransformPoint(local)-eye.position);
            }
            float score=angle+.15f*Vector3.Angle(forward,toChoice)-(op==gazeChoice?.9f:0f);
            if(angle<(op==gazeChoice?7.0f:5.8f) && score<nearest){nearest=score;best=op;}
        }
        bool priorStick=answerDial.Active;
        bool directional=ChooseRadioDirection(ready,eye,ref best,ref nearest);
        var dt=Time.unscaledDeltaTime;
        if(best!=gazeChoice || dt>.18f || directional || priorStick){
            if(gazeChoice!=null && gazeSeconds>0f)lastGazeAbort=gazeSeconds;
            gazeSeconds=0;
        }
        else if(best!=null)gazeSeconds+=Mathf.Min(.065f,dt);
        gazeChoice=best;
        // Confirm only a fresh right A in this dialogue. A held across a
        // change of list, a focus loss or a press with no target cannot carry.
        bool canConfirm=ready && _rightControllerTracked && vrLastAction!=Time.frameCount && dt<=.18f;
        bool pressed=canConfirm && gazeConfirmArmed && _rightPrimaryButton.PressedThisFrame;
        gazeConfirmArmed=canConfirm && !_rightPrimaryButton.Held;
        float progress=Mathf.Clamp01(gazeSeconds/RadioDwellSeconds);
        // Gentle start. Grow, tint and fade the siblings on the same curve.
        float t=directional?.82f:progress*(.35f+.65f*progress);
        foreach(var op in radioOptions){
            if(op.Quad==null || op.Choice==null)continue;
            bool on=op==best;
            if(on!=op.Choice.IsHovered)op.Choice.SetHovered(on);
            var special=op.Choice.m_IsSpecialRequest;
            var normal=special?op.Choice.m_SpecialNormalColor:op.Choice.m_DefaultNormalColor;
            var lit=special?op.Choice.m_SpecialHoveredColor:op.Choice.m_DefaultHoveredColor;
            normal=Color.Lerp(normal,Color.white,.60f);
            lit=Color.Lerp(lit,Color.white,.44f);
            var color=on?Color.Lerp(normal,lit,t):normal;
            if(best!=null && !on){
                float gray=.28f*normal.grayscale;
                color=Color.Lerp(normal,new Color(gray,gray,gray,normal.a*.42f),t);
            }
            if(handTrial){
                // During stick navigation both lines must remain legible for
                // as long as the user takes to read. Selection uses size and
                // warm ink instead of fading the other labels into the dark.
                normal=Color.Lerp(normal,Color.white,.66f);
                normal.a=1f;
                var selected=special?new Color(1f,.88f,.58f,1):new Color(1f,.90f,.67f,1);
                var other=Color.Lerp(normal,new Color(.83f,.87f,.88f,1),t);
                color=on?Color.Lerp(normal,selected,t):other;
            }
            op.Tint.SetColor(TraderDialogueChoice.s_TintColorPropertyID,color);
            op.Quad.SetPropertyBlock(op.Tint);
            op.Face.localScale=op.Scale*((handTrial?.80f:.73f)+(on?.15f*t:0f));
        }
        if(best!=null && (pressed || progress>=1f) && radio.m_CurrentState==mode && best.Choice.IsHovered){
            previousSelectionRay=forward;gazeMustLeave=true;gazeReady=Time.unscaledTime+.75f;gazeConfirmArmed=false;
            var choice=best.Choice;
            LoggerInstance.Msg($"VR radio gaze selected {choice.name} at {nearest:F1} degrees after {gazeSeconds:F3}s via {(directional?"stick+A":pressed?"A":"dwell")}");
            gazeSeconds=0;gazeChoice=null;
            radio.SelectDialogueChoice(choice);
        }
        return true;
    }
}
#endif
