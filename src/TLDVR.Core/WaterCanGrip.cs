using TLDVR.FullBodyTrial;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private UtilityGripBinding WaterCanBinding(MotionHandVisual visual)
    {
        var hand=EncounterHand(visual.Right);
        var grip=hand?.UtilityGrip;
        return grip is { WaterCanRadius: >0f } && grip.Hand==visual && hand.HeldItem==grip.Gear ? grip : null;
    }

    // With a full body the source hand can be hidden. The anatomical hand
    // has its own lengths, so follow the fitted thumb knuckle, not the
    // source wrist rotation. PoseTrackedArm resets these joints on each pose.
    private void FitBodyWaterThumb(int side,MotionHandVisual hand)
    {
        var can=WaterCanBinding(hand);
#if !WINTERMUTE
        can??=AnimalBinding(hand);
#endif
        if(can?.WaterThumb is not {} target || !target)return;
        var basis=hand.PoseRenderer.transform;
        var up=basis.TransformDirection(can.HandRotation*Vector3.up).normalized;
        var centre=basis.TransformPoint(can.HandPoint);
        var digits=trialWardrobe.Actor.hands[side].digits;
        var start=trialRig.Joint(digits[0]);
        var middle=trialRig.Joint(digits[1]);
        var end=trialRig.Joint(digits[2]);
        // The body thumb is shorter and the last joint is at the base of
        // the pad. Leave room above the grip band for that final segment.
        var point=target.position+up*.028f;
        void Aim(Transform joint,float limit){
            var origin=joint.position;
            var dest=point-origin;
            if(dest.sqrMagnitude<.0001f)return;
            var turn=Quaternion.FromToRotation(end.position-origin,dest);
            joint.rotation=Quaternion.RotateTowards(Quaternion.identity,turn,limit)*joint.rotation;
        }
        Aim(start,32f);
        Aim(middle,14f);

        // Orient the pad along the wall. Pick the tangent from the actual
        // thumb direction so the same contact works on either side.
        var radial=Vector3.ProjectOnPlane(end.position-centre,up).normalized;
        var tangent=Vector3.Cross(up,radial);
        if(tangent.sqrMagnitude<.5f)return;
        if(Vector3.Dot(tangent,end.position-middle.position)<0)tangent=-tangent;
        var rest=trialWardrobe.Actor.bones;
        var axis=MeshValues.At(rest,digits[2])-MeshValues.At(rest,digits[1]);
        var delta=Quaternion.FromToRotation(end.rotation*axis,tangent-radial*.26f+up*.265f);
        end.rotation=Quaternion.RotateTowards(Quaternion.identity,delta,40f)*end.rotation;
    }

    // Only the ready can uses this grip. Resolve each knuckle once in the
    // renderer frame. The native skeleton supplies lengths, weights and scale.
    private static void FitWaterCan(MotionHandVisual visual,P5ArticulatedHandSkin skin,UtilityGripBinding can)
    {
        if(can.WaterFingerPose is {} cached){
            foreach(var pair in cached)if(pair.node)pair.node.localRotation=pair.local;
            return;
        }
        var basis=skin.Renderer.transform;
        var centre=basis.TransformPoint(can.HandPoint);
        var up=basis.TransformDirection(can.HandRotation*Vector3.up).normalized;
        var forward=basis.TransformDirection(visual.NativePalmAlong);
        var corrections=new List<(Transform,Quaternion)>(15);
        Transform Joint(string suffix){
            string side=visual.Right?"Right":"Left";
            int i=Array.FindIndex(skin.SourceNodes,n=>n.Name.EndsWith(suffix,StringComparison.Ordinal) &&
                (n.Name.Contains(side,StringComparison.Ordinal) || (!visual.Right && n.Name=="Lef_tHandThumb3")));
            return i<0?null:skin.Nodes[i];
        }
        void Wrap(Transform a,Transform b,Transform c,Transform d,float pad){
            if(!a || !b || !c)return;
            var outward=Vector3.ProjectOnPlane(a.position-centre,up);
            float side=Mathf.Sign(Vector3.Dot(Vector3.Cross(-outward,forward),up));
            void Bend(Transform joint,Transform next,float limit,float thickness){
                var origin=joint.position;
                var toward=Vector3.ProjectOnPlane(centre-origin,up);
                var segment=Vector3.ProjectOnPlane(next.position-origin,up);
                float r=toward.magnitude,l=segment.magnitude;
                if(r<.012f || l<.003f)return;
                // The next joint lies on a circle around its parent. Intersect
                // that circle with the cylinder, leaving room for the finger pad.
                float radius=can.WaterCanRadius+thickness;
                var alpha=Mathf.Acos(Mathf.Clamp((r*r+l*l-radius*radius)/(2f*r*l),-1f,1f))*Mathf.Rad2Deg;
                var angle=Vector3.SignedAngle(toward,segment,up);
                float turn=Mathf.Clamp(Mathf.DeltaAngle(angle,side*alpha),-limit,limit);
                joint.rotation=Quaternion.AngleAxis(turn,up)*joint.rotation;
                corrections.Add((joint,joint.localRotation));
            }
            Bend(a,b,27f,pad);
            Bend(b,c,29f,pad-.001f);
            if(d)Bend(c,d,30f,pad-.003f);
        }
        // The thumb approaches from the wrist side and can oppose the
        // fingers in three dimensions. Aim its pad around the near wall.
        var baseJoint=Joint("ThumbCarpal");
        var mid=Joint("HandThumb2");
        var end=Joint("HandThumb3");
        var tip=Joint("HandThumb4");
        if(baseJoint && mid && end){
            var inward=Vector3.ProjectOnPlane(basis.TransformDirection(visual.NativePalmNormal),up).normalized;
            var near=Vector3.Cross(up,inward).normalized;
            if(Vector3.Dot(near,forward)>0)near=-near;
            // Spread the thumb away from the index. Keep the pad against the
            // near wall and extend the tip along the circumference.
            void Oppose(Transform joint,Transform distal,float arc,float height,float limit){
                var radial=near*Mathf.Cos(arc)+inward*Mathf.Sin(arc);
                var goal=centre+radial*(can.WaterCanRadius+.014f)+up*height;
                var turn=Quaternion.FromToRotation(distal.position-joint.position,goal-joint.position);
                joint.rotation=Quaternion.RotateTowards(Quaternion.identity,turn,limit)*joint.rotation;
                corrections.Add((joint,joint.localRotation));
            }
            can.WaterThumb=end;
            Oppose(baseJoint,end,.17f,-.010f,48f);
            Oppose(mid,end,.17f,-.010f,37f);
            if(tip)Oppose(end,tip,.58f,-.009f,39f);
        }
        foreach(var name in new[]{"HandIndex","HandMiddle","HandRing","HandPinky"})
            Wrap(Joint(name+"1"),Joint(name+"2"),Joint(name+"3"),Joint(name+"4"),name=="HandPinky"?.009f:.011f);
        can.WaterFingerPose=corrections.ToArray();
    }
}
