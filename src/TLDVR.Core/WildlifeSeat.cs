#if !WINTERMUTE
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private WildlifeContact animalSeat;
    private UtilityGripBinding animalHoldFit,animalHeadFit;
    private Vector3 animalTurnAxis,animalLastPalm,animalTrailing,posedSeat;
    private Quaternion animalSpace;
    private SkinnedMeshRenderer animalPalmMesh;
    private System.Numerics.Vector3[] animalPads;
    private float animalGap;
    private float animalSampleAt;
    // Sample the top of the actual detached coat once. Interpolate each
    // triangle in the plane of the grip. A point on a knuckle then has a
    // signed separation rather than a distance to an estimated ellipsoid.
    private float[] coatSurface;
    private const int PatchSize=69;
    private const float PitchMetres=.003f;
    private static int Cell(float x)=>Mathf.RoundToInt(x/PitchMetres)+PatchSize/2;
    private void ReadCoat()
    {
        coatSurface=new float[PatchSize*PatchSize];
        var full=new WildlifeDrape(WildlifeGrip.Body,birdHead,1,0);
        foreach(var part in heldParts){
            if(!part.Mesh || !part.IsBody)continue;
            var tris=part.Mesh.triangles;
            var shape=part.Crown(full);
            for(int i=0;i+2<tris.Length;i+=3){
                var a=shape[tris[i]];var b=shape[tris[i+1]];var c=shape[tris[i+2]];
                if(MathF.Max(a.Y,MathF.Max(b.Y,c.Y))<(birdHead?.145f:.18f))continue;
                int x0=Math.Max(0,Cell(MathF.Min(a.X,MathF.Min(b.X,c.X))));
                int x1=Math.Min(PatchSize-1,Cell(MathF.Max(a.X,MathF.Max(b.X,c.X))));
                int z0=Math.Max(0,Cell(MathF.Min(a.Z,MathF.Min(b.Z,c.Z))));
                int z1=Math.Min(PatchSize-1,Cell(MathF.Max(a.Z,MathF.Max(b.Z,c.Z))));
                b-=a;c-=a;float det=b.X*c.Z-b.Z*c.X;
                if(MathF.Abs(det)<1e-10f)continue;
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++){
                    float dx=(x-PatchSize/2)*PitchMetres-a.X,dz=(z-PatchSize/2)*PitchMetres-a.Z;
                    float v=(dx*c.Z-dz*c.X)/det,w=(dz*b.X-dx*b.Z)/det;
                    if(v<0 || w<0 || v+w>1)continue;
                    int k=z*PatchSize+x;
                    coatSurface[k]=MathF.Max(coatSurface[k],a.Y+v*b.Y+w*c.Y);
                }
            }
        }
    }
    private float DorsalSeat(MotionHandVisual v,Quaternion rotation,float now)
    {
        if(v==null || !v.HasNativePalmFrame || !v.PoseRenderer)return .016f;
        var renderer=v.PoseRenderer;
        if(renderer!=animalPalmMesh){
            animalPads=null;
            animalPalmMesh=renderer;
            animalGap=.006f;animalSampleAt=animalViewAt+.19f;
        }
        if(now<animalSampleAt)return animalGap;
        if(animalPads==null){
            Mesh sample=null;
            try{
                sample=new Mesh{hideFlags=HideFlags.HideAndDontSave};
                renderer.BakeMesh(sample,false);
                Vector3[] hand=sample.vertices;
                var origin=AnimalWall(v,true);
                var pts=new System.Collections.Generic.List<System.Numerics.Vector3>();
                for(int i=0;i<hand.Length;i+=1+hand.Length/3100){
                    var p=hand[i]-origin;
                    if(p.sqrMagnitude<=.033f)pts.Add(new(p.x,p.y,p.z));
                }
                animalPads=pts.ToArray();
            }catch{animalPads=System.Array.Empty<System.Numerics.Vector3>();}
            finally{if(sample)UnityEngine.Object.Destroy(sample);}
        }
        animalSampleAt=now+.029f;
        if(animalPads.Length<30)return animalGap;
        var q=Quaternion.Inverse(rotation)*renderer.transform.rotation;
        var local=new System.Numerics.Quaternion(q.x,q.y,q.z,q.w);
        if(coatSurface==null){
            try{ReadCoat();}catch{coatSurface=System.Array.Empty<float>();}
        }
        if(coatSurface.Length==0)return animalGap;
        float contact=float.NegativeInfinity;
        foreach(var p in animalPads){
            var vtx=System.Numerics.Vector3.Transform(p,local);
            int x=Cell(vtx.X+posedSeat.x),z=Cell(vtx.Z+posedSeat.z);
            if((uint)x>=PatchSize || (uint)z>=PatchSize)continue;
            float y=coatSurface[z*PatchSize+x];
            if(y>0)contact=MathF.Max(contact,y-vtx.Y);
        }
        if(float.IsFinite(contact)){
            // Slight compression of cloth and fur. The mesh remains at full
            // size and never drifts as the pressure is recalculated.
            var rest=AnimalSeatPoint;
            var peak=new WildlifeDrape(WildlifeGrip.Body,birdHead,1,0).Gather(new(rest.x,rest.y,rest.z));
            // Fur at the very top of the fold compresses under the pads.
            // Limit penetration relative to the measured exterior, not the
            // undeformed body. Ease in once the posed hand has been sampled.
            float goal=Mathf.Clamp(contact-peak.Y-(birdHead?.016f:.020f),-.034f,.063f);
            animalGap=Mathf.Lerp(animalGap,goal,.63f);
        }
        return animalGap;
    }
    // Roll the hand over a broad back, not the animal into a vertical
    // fist. Keep the controller position fixed. The fingers span the spine
    // and the thumb closes from the near side.
    private void SeatAnimalHand(MotionHandVisual v){
        if(!liveView ||
           !v.HasNativePalmFrame || !v.PoseRenderer || !v.HandObject || animalTurnAxis==Vector3.zero)return;
        var tr=v.PoseRenderer.transform;
        var from=Quaternion.LookRotation(tr.TransformDirection(v.NativePalmAcross),-tr.TransformDirection(v.NativePalmNormal));
        // NativePalmAcross is mirrored by the hand rig already.
        // On both hands the knuckles progress toward the free hand.
        var across=animalSpace*Vector3.forward;
        var target=Quaternion.LookRotation(across,animalSpace*Vector3.up);
        var delta=Quaternion.RotateTowards(Quaternion.identity,target*Quaternion.Inverse(from),89f);
        if(animalSeat.Zone!=WildlifeGrip.Body){
            // Bring the knuckle row along the paired appendage. Preserve
            // wrist roll and choose the closest of the two equivalent axes.
            var row=tr.TransformDirection(v.NativePalmAcross);
            var pair=animalSpace*(animalSeat.Zone==WildlifeGrip.Head?Vector3.right:
                posedGripAxis.sqrMagnitude>.8f?posedGripAxis:Vector3.up);
            if(Vector3.Dot(pair,row)<0)pair=-pair;
            delta=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(row,pair),43);
        }
        float weight=Mathf.SmoothStep(0f,1f,(Time.unscaledTime-animalViewAt-.04f)/.22f);
        var root=v.HandObject.transform;
        root.rotation=Quaternion.Slerp(Quaternion.identity,delta,weight)*root.rotation;
    }
    private Vector3 NeckOffset=>birdHead?new Vector3(0,.034f,.055f):new Vector3(0,.079f,.038f);
    private Vector3 AnimalSeatPoint=>animalSeat.Zone switch{
        WildlifeGrip.Head=>liveHeadLocal,
        WildlifeGrip.Ears=>new Vector3(0,.359f,.162f),
        WildlifeGrip.Hindpaw=>new Vector3(0,.053f,-.105f),
        WildlifeGrip.Forepaw=>new Vector3(0,.044f,.137f),
        WildlifeGrip.Foot=>new Vector3(0,.044f,.050f),
        _=>birdHead?new Vector3(0,.19f,.008f):new Vector3(0,.237f,.003f)
    };
    private float WildlifeRadius(bool primary)=>!primary?(animalSeat.Zone==WildlifeGrip.Head?(birdHead?.049f:.059f):(birdHead?.031f:.040f)):animalSeat.Zone switch{
        WildlifeGrip.Head=>birdHead?.029f:.04f,WildlifeGrip.Ears=>.015f,WildlifeGrip.Foot=>.015f,
        WildlifeGrip.Forepaw=>.020f,WildlifeGrip.Hindpaw=>.023f,
        _=>birdHead?.024f:.028f
    };
    private Vector3 WildlifeCurl(bool primary){
        if(!primary && animalSeat.Zone==WildlifeGrip.Head)return new(.42f,.41f,.34f);
        if(!primary)return Vector3.Lerp(birdHead?new(.49f,.50f,.20f):new Vector3(.35f,.38f,.16f),
            new Vector3(.46f,.19f,.33f),crownGrip);
        return animalSeat.Zone switch{
            WildlifeGrip.Head=>birdHead?new(.55f,.42f,.27f):new Vector3(.49f,.31f,.29f),
            WildlifeGrip.Ears=>new(.82f,.72f,.68f),
            WildlifeGrip.Forepaw=>new(.85f,.81f,.64f),
            WildlifeGrip.Hindpaw=>new(.80f,.74f,.64f),
            WildlifeGrip.Foot=>new(.82f,.72f,.67f),
            _=>birdHead?new(.69f,.64f,.45f):new(.64f,.61f,.41f)
        };
    }
    private Vector3 AnimalWall(MotionHandVisual v,bool primary)=>
        v.NativePalmWrist+v.NativePalmAlong*(v.NativePalmLength*(primary?(animalSeat.Zone==WildlifeGrip.Body?1.09f:1.00f):1.04f))+
            v.NativePalmNormal*(WildlifeRadius(primary)+(primary?.010f:.013f));
    private UtilityGripBinding AnimalBinding(MotionHandVisual v)
    {
        if(!rescuedAnimal || animalViewFault || !v.HasNativePalmFrame || !v.PoseRenderer)return null;
        bool primary=v.Right==rescuedRight;
        if(!primary && !animalTwist.Attached && !animalDecision)return null;
        var binding=primary?animalHoldFit:animalHeadFit;
        float radius=WildlifeRadius(primary);
        if(binding==null || binding.Hand!=v || binding.WaterCanRadius!=radius){
            binding=new UtilityGripBinding{Hand=v,WaterCanRadius=radius,HandPoint=AnimalWall(v,primary),
                HandRotation=Quaternion.FromToRotation(Vector3.up,v.NativePalmAcross.normalized)};
            if(primary)animalHoldFit=binding;else animalHeadFit=binding;
        }
        return binding;
    }

    private Quaternion WildlifeOrientation(Quaternion level,Vector3 palm,float step)
    {
        if(animalSeat.Zone==WildlifeGrip.Body)return level;
        // The grip stays at the pad. Only the free end swings, independently
        // of frame rate. Reset after a tracking gap or a teleport.
        Vector3 drift=palm-animalLastPalm;
        animalLastPalm=palm;
        if(step<0 || step>.14f || drift.sqrMagnitude>.04f)animalTrailing=Vector3.zero;
        else if(step>.0001f){
            var lean=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(drift/step,Vector3.up)*.19f,.32f);
            animalTrailing=Vector3.Lerp(animalTrailing,lean,1-Mathf.Exp(-step*9f));
        }
        var centre=birdHead?new Vector3(0,.128f,.01f):new Vector3(0,.151f,0);
        // Resolve yaw explicitly. A straight shortest-arc flip becomes
        // unstable as an upside-down foot passes the vertical.
        var axis=(AnimalSeatPoint-centre).normalized;
        var local=Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.right,axis),axis);
        var up=(Vector3.up+animalTrailing).normalized;
        return Quaternion.LookRotation(Vector3.ProjectOnPlane(level*Vector3.right,up),up)*Quaternion.Inverse(local);
    }
}
#endif
