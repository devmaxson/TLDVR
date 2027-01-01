using UnityEngine;
using Il2Cpp;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private TrailActions rehearsal;
    private Quaternion wheelProjection;
    private float guideDraw;
    private readonly UITexture[] spokes=new UITexture[8];
    private Texture2D dotInk;

    // Keep XR triggers away from the quote while an exercise owns input.
    // The opening invitation and the final native continue remain available.
    private bool PractisingAtQuote=>guideOwner && guidePage && guidePage.activeInHierarchy &&
        guideAccepted;

    private TrailActions.Input ReadRehearsal(bool focus,bool left,bool right,float now){
        int topic=guidePages.Topic;
        if(!focus){rehearsal=default;return TrailActions.Input.Wait;}
        if(topic==0)return TrailActions.Input.Wait;
        TryGetPresentationHeadPose(out var head,out var orientation);
        var flat=Quaternion.Inverse(Quaternion.Euler(0,orientation.eulerAngles.y,0));
        if(!rehearsal.Open)wheelProjection=flat;
        var wheel=wheelProjection*_leftControllerLocalPosition;
        var l=flat*(_leftControllerLocalPosition-head);
        var r=flat*(_rightControllerLocalPosition-head);
        float depth=topic==9?r.z:l.z;
        guideDraw=Mathf.SmoothStep(0,1,Mathf.InverseLerp(topic==10?.13f:-.11f,topic==10?.37f:.18f,depth));
        var stick=_leftControllerStick.normalized*vrPrefs.StickMagnitude(_leftControllerStick.magnitude,topic==1?.16f:.22f);
        return rehearsal.Read(topic,focus,_leftControllerTracked,_rightControllerTracked,
            left,right,_leftSecondaryButton.Held,_leftTriggerHeld,vrPrefs.RadialStick,
            stick.x,stick.y,_rightControllerStick.x,wheel.x,wheel.y,l.y,r.y,now,
            l.x,l.z,r.x,r.z);
    }

    private void PaintWheel(float fade,float pulse){
        // One bound button and the live sector suffice in both input modes.
        KeyCue(0,1,0);
        KeyCue(1,1,0);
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
