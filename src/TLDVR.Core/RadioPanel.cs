#if !WINTERMUTE
using Il2CppTLD.Trader;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private ReplyDirection answerDial;
    private int answerArmed=int.MinValue;
    private bool UsingMicrophone(TraderRadio r)=>handset?.Station==r && handset?.Hand!=null &&
        (handset.Hand.Right?_rightGripButton:_leftGripButton).Held;
    private bool RadioTakesTurnStick=>handTrial && !gazeFault && radioOptions.Count>0 &&
        gazeRadio!=null && TraderRadio.s_IsOnRadio && gazeRadio.m_CurrentState==gazeMode &&
        UsingMicrophone(gazeRadio) && _sessionFocused && !vrOpen && !IsGameObjectActive(_menuQuad);

    private bool ChooseRadioDirection(bool ready,Transform eye,ref RadioOption best,ref float nearest)
    {
        if(!handTrial)return false;
        bool enabled=ready && RadioTakesTurnStick && _rightControllerTracked && _p5LookStickReadable;
        if(!enabled){answerArmed=int.MinValue;answerDial=default;return false;}
        var v=ReadP5FocusedStick(_rightControllerStick,.18f,true,ref answerArmed);
        if(!answerDial.Read(answerArmed==_p5InteractionFocusGeneration,v.x,v.y))return false;
        // The small animated bob of the answer surface must not move a
        // selection boundary. Use the resting coordinates for this list.
        Vector3 center=Vector3.zero;
        int n=0;
        foreach(var o in radioOptions)if(o.Selectable){center+=o.World;n++;}
        best=null;
        if(n==0)return true;
        center/=n;
        if(Vector3.Dot(eye.forward,center-eye.position)<=0f)return true;
        float score=-1;
        foreach(var o in radioOptions){
            if(!o.Selectable)continue;
            var delta=o.World-center;
            float s=n==1?1:ReplyDirection.Score(v.x,v.y,Vector3.Dot(delta,eye.right),
                Vector3.Dot(delta,eye.up),o==gazeChoice);
            if(s>score){best=o;score=s;}
        }
        nearest=score<0?180:Mathf.Acos(Mathf.Clamp01(score))*Mathf.Rad2Deg;
        return true;
    }

}
#endif
