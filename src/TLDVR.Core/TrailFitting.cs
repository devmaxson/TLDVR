using UnityEngine;
using Il2Cpp;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private TrailAdjustment adjustment;
    private TrailExit guideExit;
    private string[] fittingWords;
    private Texture2D fittingRing;
    private UITexture marker,holdArc;
    private UILabel exitCaption;
    private bool guideCancelled;

    // Contact volumes for the schematic only. A paused loading scene may not
    // have a fitted sleeve yet. Never save a calibration from this exercise.
    private bool RehearseAdjustment(Vector3 l,Vector3 r,bool left,bool right,float now){
        bool useLeft=guideSite==PracticeSite.LeftHip;
        var pos=useLeft?_leftControllerLocalPosition:_rightControllerLocalPosition;
        bool contact=guideSite switch{
            PracticeSite.Forearm=>(r-l).sqrMagnitude<.32f*.32f && r.x<.18f && r.y<.10f,
            PracticeSite.RightHip=>r.x>.025f && r.y<-.32f && r.z<.34f,
            PracticeSite.LeftHip=>l.x<-.025f && l.y<-.32f && l.z<.34f,
            PracticeSite.Shoulder=>r.x>.055f && r.y>-.4f && r.z<.04f,
            _=>false
        };
        bool moving=adjustment.Moving;
        bool done=adjustment.Read(_leftControllerTracked && _rightControllerTracked,
            _leftTriggerHeld || _rightTriggerHeld || (useLeft?right:left),left,right,contact,pos.x,pos.y,pos.z,now);
        if(!moving && adjustment.Moving)PulseControllerHaptics(!useLeft,.30f,.065f);
        return done;
    }

    private void SetupFitting(){
        if(!fittingRing){
            const int size=128;
            var ink=new Color[size*size];
            for(int i=0;i<ink.Length;i++){
                float x=i%size-63.5f,y=i/size-63.5f;
                float r=Mathf.Sqrt(x*x+y*y);
                ink[i]=new Color(1,1,1,Mathf.Clamp01(6-Mathf.Abs(r-54)));
            }
            fittingRing=new Texture2D(size,size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            fittingRing.SetPixels(ink);fittingRing.Apply(false,true);
            marker=GuideLayer("Practice contact",62,62,8);marker.mainTexture=fittingRing;
            holdArc=GuideLayer("Grip time",62,62,9);holdArc.mainTexture=fittingRing;
            holdArc.type=UIBasicSprite.Type.Filled;
            holdArc.fillDirection=UIBasicSprite.FillDirection.Radial360;
        }
    }

    private void PaintFitting(float fade,float pulse){
        bool left=guideSite==PracticeSite.LeftHip;
        KeyCue(0,1,left?fade:0);
        KeyCue(1,1,left?0:fade);
        try{GuideFigure(3,adjustment.Travel,fade);}catch(Exception e){FigureFallback(e);}
        float x=guideSite switch{PracticeSite.Forearm=>60,PracticeSite.RightHip=>-48,PracticeSite.LeftHip=>48,_=>-49};
        float y=guideSite switch{PracticeSite.Forearm=>-73,PracticeSite.Shoulder=>4,_=>-127};
        var spot=new Vector3(x,y,0);
        marker.transform.localPosition=spot;
        // The figure faces the player. Its left is screen right. Depth has
        // a projection of its own so pulling closer is also visible.
        var motion=new Vector2(-adjustment.Dx-.52f*adjustment.Dz,adjustment.Dy+.41f*adjustment.Dz);
        var shift=Vector2.ClampMagnitude(motion*540f,109f);
        holdArc.transform.localPosition=spot+new Vector3(shift.x,shift.y,0);
        holdArc.transform.localScale=Vector3.one*Mathf.Clamp(1-.84f*adjustment.Dz,.74f,1.26f);
        holdArc.fillAmount=adjustment.Progress;
        marker.color=new Color(.39f,.75f,1);
        marker.alpha=fade*(adjustment.Progress>0?.46f:pulse);
        holdArc.color=adjustment.Placed?new Color(.49f,.95f,.71f):adjustment.Moving?new Color(1,.63f,.38f):Color.white;
        holdArc.alpha=fade;
    }

    private void ClearFitting(){
        if(fittingRing)UnityEngine.Object.Destroy(fittingRing);
        fittingRing=null;marker=holdArc=null;exitCaption=null;
        guideSite=PracticeSite.None;fittingWords=null;
        adjustment=default;guideExit=default;guideCancelled=false;
    }
}
