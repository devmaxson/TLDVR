using Il2Cpp;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private P5HudText firstHint;
    private Texture2D firstInk;
    private UITexture firstBrush;
    private float firstSize,firstRecede=-1,firstLevel;
    private void PaintReveal(float visibility){
        firstHint.Root.transform.localScale=Vector3.one*(firstSize*Mathf.Lerp(.84f,1f,visibility));
        firstHint.Label.alpha=visibility;
        if(firstBrush)firstBrush.alpha=.71f*visibility;
    }
    private void FinishPickupHint(){
        // Freeze at the last world anchor. Do not follow a held item or
        // select another object while the caption and brush contract.
        if(firstHint?.Root==null || !firstHint.Root.activeInHierarchy){EndFind();return;}
        if(firstRecede<0){
            firstRecede=Time.unscaledTime;
            firstLevel=Mathf.Clamp01((firstRecede-firstSeenAt)/.26f);
            firstPickup=true;firstTarget=null;
        }
        float t=firstLevel-(Time.unscaledTime-firstRecede)/.26f;
        if(t<=0){EndFind();return;}
        PaintReveal(Mathf.SmoothStep(0,1,t));
    }
    private void PaintFirstHint(){
        // One small shared alpha mask for the caption.
        const int w=192,h=36;
        var pixels=new Color[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            float v=Mathf.Abs(2f*y/(h-1)-1),u=Mathf.Abs(2f*x/(w-1)-1);
            float fade=Mathf.Min((1-v)*16,(1-u)*30-v*v*2);
            float stroke=Mathf.PerlinNoise(x*.064f,y*.71f);
            pixels[y*w+x]=new Color(1,1,1,Mathf.Clamp01(fade-1.6f*stroke)*(.93f+.07f*stroke));
        }
        firstInk=new Texture2D(w,h,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        firstInk.SetPixels(pixels);firstInk.Apply(false,true);
        UITexture Badge(string name,int depth,int width,int height,int y){
            var obj=new GameObject(name){layer=VrUiLayer};
            obj.transform.SetParent(firstHint.Root.transform,false);
            obj.transform.localPosition=Vector3.up*y;
            var widget=obj.AddComponent<UITexture>();
            widget.mainTexture=firstInk;
            widget.width=width;widget.height=height;widget.depth=depth;
            widget.pivot=UIWidget.Pivot.Center;
            return widget;
        }
        firstHint.Label.depth=4;
        firstBrush=Badge("Brush",2,748,88,0);
        firstBrush.color=new Color(.035f,.049f,.059f,.71f);
    }
    private float firstScan,findRemaining,firstSeenAt,firstDepth=1f,firstDepthGoal=1f;
    private GearItem firstTarget;
    private string firstSlot;
    private bool firstPractice,firstPickup;
    private Il2CppReferenceArray<Collider> firstHits;
    private void BeginFirstFind(){
        EndFind();
        firstSlot=SaveGameSystem.GetCurrentSaveName();
        findRemaining=120f;
        firstPractice=!string.IsNullOrEmpty(firstSlot);
    }
    private void EndFind(){
        firstPractice=false;firstPickup=false;firstScan=0;firstTarget=null;firstSlot=null;
        if(firstHint?.Root) UnityEngine.Object.Destroy(firstHint.Root);
        if(firstInk)UnityEngine.Object.Destroy(firstInk);
        firstInk=null;firstHint=null;firstBrush=null;firstRecede=-1;
    }
    private GearItem FindLessonObject(Transform eye){
        // Only while the player requested practice. The current hand target wins
        // over distance. An opaque obstruction invalidates even the old target.
        var hits=firstHits??=new Il2CppReferenceArray<Collider>(64);
        var here=eye.position;
        int n=Physics.OverlapCapsuleNonAlloc(here,here+eye.forward*1.24f,1.58f,hits,ReachLayers,QueryTriggerInteraction.Ignore);
        GearItem nearest=null;
        float best=3;
        for(int i=0;i<n;i++){
            var hit=hits[i];hits[i]=null;
            if(!hit)continue;
            var at=hit.bounds.center-here;
            float dist=at.magnitude;
            if(dist<.22f || dist>2.65f || Vector3.Dot(eye.forward,at)<dist*.68f)continue;
            var item=hit.GetComponentInParent<GearItem>();
            if(!item || item.NonInteractive || item.m_CantDropItem || item.m_InPlayerInventory ||
                item.m_LockedInContainer || item.IsInsideContainer() ||
                IsGearOwnedByEitherVrHand(item) || !item.AllowedInInventory() || item.IsAttachedToPlacePoint() ||
                IsInvalidLooseGearHoverTarget(item.gameObject))continue;
            bool pointed=reachLeft.Target==item.gameObject || reachRight.Target==item.gameObject ||
                (_leftPhysicalGrab.HoveredItemFrame>=Time.frameCount-1 && _leftPhysicalGrab.HoveredItem==item) ||
                (_rightPhysicalGrab.HoveredItemFrame>=Time.frameCount-1 && _rightPhysicalGrab.HoveredItem==item);
            float score=dist+.8f*(1-Vector3.Dot(eye.forward,at/dist))-(pointed?1.8f:0)-(item==firstTarget?.11f:0);
            if(score>=best || !ReachRay(here,at/dist,dist+.04f,out var ray) ||
                !ray.collider || ray.collider.GetComponentInParent<GearItem>()!=item)continue;
            nearest=item;best=score;
        }
        return nearest;
    }
    private void UpdateFind(){
        if(!firstPractice)return;
        // A grab can complete between scans, including on a different item.
        if(firstPickup){FinishPickupHint();return;}
        if(guideAccepted || !Application.isFocused || (CameraFade.IsFading && CameraFade.CurrentAlpha>.05f) || _handRadialSide!=0 || satchel!=null || !_xrWorldCamera || !PackAvailable){
            if(firstHint?.Root)firstHint.Root.SetActive(false);
            return;
        }
        if((findRemaining-=Time.unscaledDeltaTime)<=0){EndFind();return;}
        if(firstTarget && (firstTarget.m_InPlayerInventory || IsGearOwnedByEitherVrHand(firstTarget))){
            FinishPickupHint();return;
        }
        var eye=_xrWorldCamera.transform;
        var now=Time.unscaledTime;
        bool probeCaption=now>=firstScan;
        if(probeCaption){
            firstScan=now+.19f;
            if(SaveGameSystem.GetCurrentSaveName()!=firstSlot){EndFind();return;}
            var next=FindLessonObject(eye);
            if(next!=firstTarget){
                firstTarget=next;firstDepth=firstDepthGoal=1f;
                if(firstHint?.Root)firstHint.Root.SetActive(false);
            }
        }
        if(!firstTarget || !firstTarget.gameObject.activeInHierarchy){
            if(firstHint?.Root)firstHint.Root.SetActive(false);
            return;
        }
        if(firstHint?.Root==null){
            firstHint=CreateP5HudText("TLDVR-FirstFind",710,96,47);
            if(firstHint?.Root==null)return;
            PaintFirstHint();
            firstHint.Root.SetActive(false);
        }
        var pos=firstTarget.transform.position;
        var view=firstHint.Root.transform;
        var d=pos-eye.position;
        float distance=d.magnitude;
        if(distance<.08f || distance>3f || Vector3.Dot(d,eye.forward)<distance*.56f){
            firstHint.Root.SetActive(false);
            return;
        }
        if(!firstHint.Root.activeSelf){
            firstHint.Label.text=TrailText.For(Localization.Language)[36];
            firstHint.Label.effectStyle=UILabel.Effect.Shadow;
            firstHint.Label.effectColor=Color.black;
            firstHint.Label.effectDistance=new Vector2(1,1);
            firstSeenAt=now;
            firstHint.Root.SetActive(true);
            LoggerInstance.Msg("Survival practice loose item "+SafeInstanceId(firstTarget));
        }
        // World up becomes depth when looking straight down. Keep a gap
        // above the object in the viewing plane as well as above its surface.
        Vector3 ray=d/distance;
        var facing=Quaternion.LookRotation(ray,eye.up);
        var up=facing*Vector3.up;
        float scale=Mathf.Clamp(distance,.35f,2.52f);
        float gap=Mathf.Max(.12f*scale,.08f)+TrailTraining.LookDownMargin(-ray.y)*scale;
        float lift=Mathf.Max(0,gap-Vector3.Dot(Vector3.up,up)*.09f);
        var anchor=pos+Vector3.up*.09f+up*lift-ray*Mathf.Min(.08f,.1f*distance);
        // The item centre can be clear while the edge of a pew or shelf
        // masks a word. Check the caption only on the existing search tick.
        // Pull the whole plane forward along the same sight lines and keep
        // angular size. Never show hints for objects hidden from the player.
        var normal=Quaternion.LookRotation(anchor-eye.position,eye.up);
        var delta=anchor-eye.position;
        if(probeCaption){
            firstDepthGoal=1f;
            for(int i=-2;i<=2;i++){
                var path=delta+normal*Vector3.right*(.145f*scale*i);
                float length=path.magnitude;
                if(length>.15f && ReachRay(eye.position,path/length,length,out var hit))
                    firstDepthGoal=Mathf.Min(firstDepthGoal,Mathf.Clamp((hit.distance-.06f)/length,
                        Mathf.Clamp01(.43f/length),1f));
            }
        }
        firstDepth=firstDepthGoal<firstDepth?firstDepthGoal:Mathf.MoveTowards(firstDepth,firstDepthGoal,Time.unscaledDeltaTime*1.4f);
        view.SetPositionAndRotation(eye.position+delta*firstDepth,normal);
        scale*=firstDepth;
        // Grow from the object, without modifying its mesh or assigning a
        // new UI layer to the item.
        firstSize=scale*.00079f;
        PaintReveal(Mathf.SmoothStep(0,1,(now-firstSeenAt)/.26f));

    }
}
