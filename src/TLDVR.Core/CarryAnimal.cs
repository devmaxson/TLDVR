#if !WINTERMUTE
using System;
using UnityEngine;
using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private AnimalTwist animalTwist;
    private Transform liveHead,liveProp;
    private Transform liveView;
    private Vector3 animalStart,animalPoint,liveHeadLocal;
    private Quaternion animalRollReference,animalFrame;
    private float animalFrameAt;
    private bool animalViewFault,animalDecision,animalReleasing;
    private float animalViewAt,animalContactTime;
    private int animalContactFrame=-2;
    private bool CurrentAnimalContact()=>AnimalTwist.FreshContact(
        Time.frameCount-animalContactFrame,Time.unscaledTime-animalContactTime);
    private int liveHeadRank;
    private bool birdHead;
    private void ResetAnimalView()
    {
        EndLiftPreview();
        liveHead=liveProp=liveView=null;
        animalTwist.Clear();animalViewFault=animalDecision=animalReleasing=false;
        birdHead=false;liveHeadRank=0;animalViewAt=animalContactTime=animalFrameAt=-10;
        animalContactFrame=-2;
        heldParts.Clear();
        headAngle=poseAt=decidedAt=signedHeadTurn=0;
        liveHeadLocal=posedHead=posedNeck=Vector3.zero;
        crownGrip=earSpread=0;
        animalPalmMesh=null;animalPads=null;coatSurface=null;
        posedGripAxis=Vector3.zero;animalSeat=default;animalHoldFit=animalHeadFit=null;
        animalTurnAxis=animalTrailing=animalLastPalm=posedSeat=Vector3.zero;
    }

    private void BindLiveAnimal(PhysicalHandGrabState hand,SkinnedMeshRenderer skin,Transform prop,Mesh mesh)
    {
        // Cache a single native bake. The second grip and the supporting
        // hand own the pose until the game's choice callback dismisses it.
        if(liveProp && liveProp!=prop)heldParts.Clear();
        if(mesh && mesh.vertexCount is >0 and <40000 && heldParts.Count<8)
            heldParts.Add(new WildlifePart(mesh,skin.name));
        liveProp=prop;
        // The held ptarmigan in 2.61 is four rigid pieces. Its own
        // skin has no bones, although an inactive rabbit rig shares the
        // prop point. In prop coordinates the tail is -Z and wings span X.
        // Keep this fallback specific to the measured body, never its wings.
        if(skin.name=="Ptarmigan_001_Body" && !liveHead){
            var box=mesh.bounds;
            if(box.size.z>.12f && box.size.z<.65f){
                var tip=box.max.z;
                var sum=Vector3.zero;int n=0;
                foreach(var v in mesh.vertices){
                    if(v.z<tip-.075f || Mathf.Abs(v.x-box.center.x)>.056f)continue;
                    sum+=v;n++;
                }
                if(n>=3){
                    liveHeadLocal=sum/n;
                    birdHead=true;liveHeadRank=1;
                }
            }
        }
        foreach(var bone in skin.bones){
            if(!bone)continue;
            var name=bone.name.ToLowerInvariant();
            if(name.Contains("capsule") || name.Contains("end") || name.Contains("target"))continue;
            int rank=name.EndsWith("head")?4:name.Contains("head")?3:name.Contains("neck")?2:name.Contains("beak")?1:0;
            if(rank<=liveHeadRank)continue;
            liveHeadRank=rank;liveHead=bone;
        }
    }

    private void CarryAnimal(PhysicalHandGrabState hand,Transform visual,ref Vector3 position,ref Quaternion rotation,bool custom)
    {
        if(animalViewFault || !liveProp)return;
        float now=Time.unscaledTime;
        if(liveView!=visual){
            liveView=visual;animalViewAt=now;EndLiftPreview();
            if(wildlifeReports++<5)LoggerInstance.Msg($"P5-CARRY bird={birdHead} parts={heldParts.Count} grip={animalSeat.Zone} measured={animalSeat.Measured} scale={visual.lossyScale:F3}");
        }
        if(liveHead && !birdHead && liveHeadLocal==Vector3.zero)
            liveHeadLocal=liveProp.InverseTransformPoint(liveHead.position);
        if(liveHead || birdHead)PoseWildlife(now);
        // Use the measured animal basis, not the generic first-person item
        // pivot. The free hand must be able to reach the head from its side.
        var controller=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(!custom && controller && (liveHead || birdHead) && hand.HasNativeDetachedLocalBounds){
            var view=_motionHandVisuals.Find(v=>v.Right==hand.Right);
            var palm=view?.HasNativePalmFrame==true && view.PoseRenderer?
                view.PoseRenderer.transform.TransformPoint(AnimalWall(view,true)):controller.position;
            float side=hand.Right?-1:1;
            var front=Vector3.ProjectOnPlane(controller.forward,Vector3.up);
            if(front.sqrMagnitude<.015f)front=Vector3.ProjectOnPlane(_xrWorldCamera.transform.forward,Vector3.up);
            if(front.sqrMagnitude<.015f)front=Vector3.forward;
            var neutral=Quaternion.LookRotation(front,Vector3.up);
            // Support the animal crosswise. Do not send its hips or folded
            // feathers down the length of the supporting forearm. Keep the
            // contact point fixed when the hand turns under the load.
            var aim=Quaternion.Slerp(neutral,controller.rotation,.14f);
            float step=now-animalFrameAt;
            if(step>.14f || step<0)animalFrame=aim;
            else animalFrame=Quaternion.Slerp(animalFrame,aim,1-Mathf.Exp(-step*19f));
            animalFrameAt=now;
            float sag=animalDecision?Mathf.SmoothStep(0,1,(now-decidedAt)*3.2f):0;
            float breathe=animalDecision?0:Mathf.Sin((now-animalViewAt)*5.4f);
            rotation=animalFrame*Quaternion.Euler(3f+sag*19f-1.6f*breathe,side*(birdHead?107f:101f),side*(birdHead?-8f:-6f));
            rotation=WildlifeOrientation(rotation,palm,step);
            if(animalSeat.Zone==WildlifeGrip.Body)
                palm-=rotation*Vector3.up*DorsalSeat(view,rotation,now);
            position=palm-rotation*Vector3.Scale(posedSeat,visual.lossyScale);
        }
        float t=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((now-animalViewAt)/.22f));
        if(t<1 && hand.HasNativeDetachedLocalBounds){
            bool mapped=animalSeat.Measured && !custom && posedSeat.sqrMagnitude>0;
            var pivot=mapped?Vector3.Scale(posedSeat,visual.lossyScale):hand.NativeDetachedVisualCenter;
            var end=position+rotation*pivot;
            var start=mapped?animalSeat.World:animalStart;
            if(animalGroundDirection!=Vector3.zero && (liveHead || birdHead))
                rotation=Quaternion.Slerp(Quaternion.FromToRotation(rotation*Vector3.forward,animalGroundDirection)*rotation,rotation,t);
            position=end+Vector3.ClampMagnitude(start-end,1.25f)*(1-t)-rotation*pivot;
        }
        if((!liveHead && !birdHead) || t<1)return;
        animalSpace=rotation;animalTurnAxis=rotation*posedNeck;
        // The opposite hand braces the chest if the lifting hand took the crown.
        Vector3 support=animalSeat.Zone==WildlifeGrip.Head ?
            new Vector3(0,birdHead?.131f:.162f,-.019f):posedHead;
        animalPoint=position+rotation*Vector3.Scale(support,visual.lossyScale);
        if((animalPoint-position).sqrMagnitude<.36f){
            animalContactTime=now;
            animalContactFrame=Time.frameCount;
        }else animalContactFrame=-2;
    }

    private void SupportAnimalHead(MotionHandVisual visual)
    {
        if(!CurrentAnimalContact() || !visual.HandObject || !visual.PoseRenderer ||
           !visual.HasNativePalmFrame || !AnimalInputValid())return;
        var palm=visual.PoseRenderer.transform;
        var grip=palm.TransformPoint(AnimalWall(visual,false));
        var delta=animalPoint-grip;
        if(delta.sqrMagnitude>.24f*.24f)return;
        // Correct the visible palm centre throughout the roll, including the
        // short interval in which the game owns the final action. Never move
        // the tracked controller or feed this correction into the roll itself.
        float gain=Mathf.SmoothStep(0,1,(Time.unscaledTime-animalLatchTime)/.085f);
        visual.HandObject.transform.position+=Vector3.ClampMagnitude(delta,.118f)*gain;
    }

    private float animalLatchTime;
    private void AnimalChoice(MotionButtonState grip)
    {
        var main=rescuedRight?_rightControllerAnchor:_leftControllerAnchor;
        var other=rescuedRight?_leftControllerAnchor:_rightControllerAnchor;
        var key=rescuedRight?_leftGripButton:_rightGripButton;
        var hand=rescuedRight?_leftPhysicalGrab:_rightPhysicalGrab;
        if(animalViewFault || animalDecision || !grip.Held || !main || !other ||
           !(rescuedRight?_leftControllerTracked:_rightControllerTracked) || HandOwnsItem(hand) ||
           !CurrentAnimalContact() || !rescuedAnimal.IsActionAllowed()){
            animalTwist.Clear();return;
        }
        // For a head-first lift measure the primary wrist relative to the
        // bracing hand in the same frame used by the neck axis.
        var relative=Quaternion.Inverse(animalSpace)*other.rotation;
        bool headFirst=animalSeat.Zone==WildlifeGrip.Head;
        if(headFirst)relative=Quaternion.Inverse(other.rotation)*main.rotation;
        var held=animalTwist.Attached;
        if(!held)animalRollReference=relative;
        var turn=relative*Quaternion.Inverse(animalRollReference);
        var neck=headFirst?Quaternion.Inverse(other.rotation)*animalTurnAxis:posedNeck;
        if(!held && key.PressedThisFrame){
            // Keep the user's wrist rotation. Approach from the crown or roll
            // the palm onto it to thread the index between the ears.
            var v=_motionHandVisuals.Find(x=>x.Right!=rescuedRight);
            var toward=animalSpace*Vector3.up;
            var dorsal=Vector3.Dot(other.position-animalPoint,toward);
            float facing=v!=null && v.HasNativePalmFrame && v.PoseRenderer?
                Vector3.Dot(-v.PoseRenderer.transform.TransformDirection(v.NativePalmNormal),toward):0;
            crownGrip=Mathf.Max(Mathf.InverseLerp(.008f,.044f,dorsal),Mathf.InverseLerp(.29f,.80f,facing));
            animalHeadFit=null;
            animalLatchTime=Time.unscaledTime;
        }
        bool axial=AnimalTwist.AroundNeck(new(turn.x,turn.y,turn.z,turn.w),
            new(neck.x,neck.y,neck.z),out float roll);
        float distance=Vector3.Distance(animalPoint,other.position);
        if(ReceivingPalm(hand) is Vector3 palm)distance=Mathf.Min(distance,Vector3.Distance(animalPoint,palm));
        var done=animalTwist.Sample(axial,key.PressedThisFrame,key.Held,distance,roll,Time.unscaledTime);
        if(animalTwist.Attached || done)signedHeadTurn=Mathf.Clamp(roll,-56f,56f);
        if(!held && animalTwist.Attached)PulseControllerHaptics(!rescuedRight,.18f,.04f);
        if(!done)return;
        // The original animation and its callback own both the AI and the
        // single inventory change. Never create or grant a carcass here.
        animalDecision=true;decidedAt=Time.unscaledTime;
        rescuedAnimal.StartKillAnimation();
        SupportNote("wildlife=two-hand");
        PulseControllerHaptics(!rescuedRight,.31f,.067f);
        PulseControllerHaptics(rescuedRight,.24f,.059f);
    }
}
#endif
