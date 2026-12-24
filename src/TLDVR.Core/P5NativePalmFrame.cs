using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Read the genuine rig once while its exact open hand is being baked.
    // These managed vectors describe anatomy, never a new hand/IK pose system.
    private static void CaptureP5NativePalmFrame(MotionHandVisual hand,Transform wrist,
        Quaternion inverseHandRotation,Vector3 centre,float scale)
    {
        try{
            var bones=wrist.GetComponentsInChildren<Transform>(true);
            Transform Bone(string suffix)=>bones.SingleOrDefault(t=>t.name.EndsWith(suffix,StringComparison.Ordinal));
            var index=Bone("HandIndex1");var middle=Bone("HandMiddle1");var ring=Bone("HandRing1");var pinky=Bone("HandPinky1");
            if(index==null||middle==null||ring==null||pinky==null)return;
            Vector3 Local(Vector3 p)=>inverseHandRotation*(p-centre)*scale;
            var origin=Local(wrist.position);var knuckles=Local((index.position+middle.position+ring.position+pinky.position)*.25f);
            var along=knuckles-origin;float length=along.magnitude;if(length<.02f||length>.2f)return;along/=length;
            var across=Local(index.position)-Local(pinky.position);across-=along*Vector3.Dot(across,along);
            if(across.sqrMagnitude<.00001f)return;across.Normalize();var normal=Vector3.Cross(along,across).normalized;
            var open=hand.OpenVertices;var first=hand.FistFrames?.ElementAtOrDefault(1);var last=hand.FistFrames?.LastOrDefault();
            var thumb=hand.ThumbFrames?.LastOrDefault();
            if(first?.Length!=open.Length||last?.Length!=open.Length||thumb?.Length!=open.Length)return;
            double curl=0,weight=0;
            for(int i=0;i<open.Length;i++){
                if((last[i]-open[i]).sqrMagnitude<=.000025f||(thumb[i]-open[i]).sqrMagnitude>.000025f)continue;
                var delta=first[i]-open[i];float w=delta.sqrMagnitude;
                curl+=Vector3.Dot(delta,normal)*w;weight+=w;
            }
            if(weight<1e-10||Math.Abs(curl/weight)<.00001)return;
            hand.NativePalmWrist=origin;hand.NativePalmAlong=along;hand.NativePalmAcross=across;
            hand.NativePalmNormal=normal*(curl>0?1:-1);hand.NativePalmLength=length;hand.HasNativePalmFrame=true;
        }catch{/* Unknown rig retains existing hand presentation and fallback contact. */}
    }
}
