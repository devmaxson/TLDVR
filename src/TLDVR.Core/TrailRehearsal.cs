using UnityEngine;
using Il2Cpp;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private TrailActions rehearsal;
    private Quaternion wheelProjection;
    private readonly UITexture[] spokes=new UITexture[8];
    private Texture2D dotInk;

    // Trigger is a native shortcut past the quote. The left trigger is also
    // the confirmation input for stick selection. Reserve it on that card only.
    private bool ConfirmingPracticeWheel=>guideOwner && guidePage && guidePage.activeInHierarchy &&
        !fieldGuide && guideClosing<0 && guidePages.Topic==11 && vrPrefs.RadialStick;

    private TrailActions.Input ReadRehearsal(bool focus,bool left,bool right,float now){
        int topic=guidePages.Topic;
        if(!focus){rehearsal=default;return TrailActions.Input.Wait;}
        if(topic is not (1 or 2 or 4 or 6 or 9 or 11))return TrailActions.Input.Navigate;
        TryGetPresentationHeadPose(out var head,out var orientation);
        var flat=Quaternion.Inverse(Quaternion.Euler(0,orientation.eulerAngles.y,0));
        if(!rehearsal.Open)wheelProjection=flat;
        var wheel=wheelProjection*_leftControllerLocalPosition;
        var l=flat*(_leftControllerLocalPosition-head);
        var r=flat*(_rightControllerLocalPosition-head);
        var pos=left?l:r;
        bool shoulder=SatchelLayout.Shoulder(right,pos.x,pos.y,pos.z);
        var stick=_leftControllerStick.normalized*vrPrefs.StickMagnitude(_leftControllerStick.magnitude,topic==1?.16f:.22f);
        return rehearsal.Read(topic,focus,_leftControllerTracked,_rightControllerTracked,
            left,right,_leftSecondaryButton.Held,_leftTriggerHeld,vrPrefs.RadialStick,
            stick.x,stick.y,_rightControllerStick.x,wheel.x,wheel.y,l.y,r.y,pos.z,shoulder,now);
    }

    private void PaintWheel(float fade,float pulse){
        // Keep both navigation grips visible. The centre shows the actual
        // left secondary binding, then the eight practice sectors on press.
        KeyCue(0,1,fade);KeyCue(1,1,fade);
        if(rehearsal.Open && !dotInk){
            const int size=32;
            var ink=new Color[size*size];
            for(int i=0;i<ink.Length;i++){
                float x=i%size-15.5f,y=i/size-15.5f;
                ink[i]=new Color(1,1,1,Mathf.Clamp01(15.5f-Mathf.Sqrt(x*x+y*y)));
            }
            dotInk=new Texture2D(size,size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            dotInk.SetPixels(ink);dotInk.Apply(false,true);
            for(int i=0;i<8;i++){
                float angle=HandRadialSelection.Angle(i)*Mathf.Deg2Rad;
                var icon=spokes[i]=GuideLayer("Selection",21,21,7);
                icon.mainTexture=dotInk;
                icon.transform.localPosition=new Vector3(103*Mathf.Cos(angle),-86+103*Mathf.Sin(angle),0);
            }
        }
        guideDisc.alpha=fade*(rehearsal.Open?.60f:pulse);
        guideKey.alpha=rehearsal.Open?0:fade*pulse;
        for(int i=0;i<8;i++){
            var icon=spokes[i];
            if(!icon)continue;
            bool selected=i==rehearsal.Sector;
            icon.color=selected?new Color(1f,.77f,.47f):new Color(.72f,.82f,.9f);
            icon.transform.localScale=Vector3.one*(selected?1.52f:1);
            icon.alpha=rehearsal.Open?fade*(selected?1:.52f):0;
        }
    }
}
