using UnityEngine;
using NVector=System.Numerics.Vector3;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5SupportPalmRegion
    {public int[] Vertices=Array.Empty<int>();public NVector Palmar;}
    // Values contain only managed indices/vectors, so retired native hand/glove
    // generations do not remain alive through this per-generation weak cache.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<MotionHandVisual,P5SupportPalmRegion> _p5SupportPalms=new();
    private static P5SupportPalmRegion BuildP5SupportPalm(MotionHandVisual hand)
    {
        var result=new P5SupportPalmRegion();var points=hand.OpenVertices;
        var fist=hand.FistFrames?.LastOrDefault();var index=hand.IndexFrames?.LastOrDefault();var thumb=hand.ThumbFrames?.LastOrDefault();
        if(points==null||fist?.Length!=points.Length||index?.Length!=points.Length||thumb?.Length!=points.Length)return result;
        int count=hand.WristClosure?.OriginalVertices??points.Length;
        var wrist=NV(hand.WristClosure?.Centre??hand.NativeWristLocal);
        NVector Centre(Vector3[] end){var sum=NVector.Zero;float weight=0;
            for(int i=0;i<count;i++){var p=NV(points[i]);float w=NVector.DistanceSquared(NV(end[i]),p);sum+=p*w;weight+=w;}
            return weight>1e-8f?sum/weight:wrist;}
        var along=Centre(fist)-wrist;if(along.LengthSquared()<.00001f)return result;along=NVector.Normalize(along);
        var side=Centre(thumb)-wrist;side-=along*NVector.Dot(side,along);if(side.LengthSquared()<.00001f)return result;side=NVector.Normalize(side);
        // Same actual native wrist/finger/side basis already qualified for the
        // original dorsal wrist HUD; palmar is its opposite, never a guessed
        // controller axis or global hand rotation.
        var dorsal=NVector.Cross(along,side)*(hand.Right?-1f:1f);
        if(hand.HasNativePalmFrame){
            // HUMAN287/67 exact rig reconstruction: the wrist-HUD centroid
            // estimate is tilted relative to the real MCP/wrist palm plane.
            // Use actual anatomy and genuine first finger-flex direction only.
            wrist=NV(hand.NativePalmWrist);along=NV(hand.NativePalmAlong);
            dorsal=-NV(hand.NativePalmNormal);
        }
        var stationary=new List<int>();float palmLength=0;
        for(int i=0;i<count;i++){
            var p=NV(points[i]);var d=p-wrist;float longitudinal=NVector.Dot(d,along);
            if(p.LengthSquared()<1e-10f||longitudinal<=0
                ||NVector.DistanceSquared(NV(fist[i]),p)>.000025f
                ||NVector.DistanceSquared(NV(index[i]),p)>.000025f
                ||NVector.DistanceSquared(NV(thumb[i]),p)>.000025f)continue;
            stationary.Add(i);palmLength=MathF.Max(palmLength,longitudinal);
        }
        if(hand.HasNativePalmFrame)palmLength=hand.NativePalmLength;
        // Central real palm before the MCP knuckles, independent of the added
        // wrist cap, controller frame, personal calibration or finger closure.
        if(palmLength<.02f)return result;
        var candidates=stationary.Where(i=>{
            float l=NVector.Dot(NV(points[i])-wrist,along);
            return l>=palmLength*.45f&&l<=palmLength*.90f;
        }).ToArray();
        if(candidates.Length<2)return result;
        float front=candidates.Min(i=>NVector.Dot(NV(points[i])-wrist,dorsal));
        result.Vertices=candidates.Where(i=>NVector.Dot(NV(points[i])-wrist,dorsal)<=front+.008f).ToArray();
        result.Palmar=-dorsal;return result;
    }
    private bool TryP5RiflePalmSupport(PhysicalHandGrabState hand,P5RifleSupport support,out Vector3 contact,out Vector3 handContact)
    {
        contact=handContact=default;
        var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
        if(visual?.PoseRenderer==null||support?.ContactIndex==null||support.Visual==null)return false;
        var region=_p5SupportPalms.GetValue(visual,BuildP5SupportPalm);if(region.Vertices.Length<2)return false;
        var weapon=support.Primary.NativeWeapon;var source=support.Primary.NativeSourceProp;var emission=weapon?.m_BulletEmissionPoint?.transform;
        if(source==null||emission==null)return false;
        var up=support.Visual.TransformDirection(source.InverseTransformDirection(emission.up)).normalized;
        var normal=visual.PoseRenderer.transform.TransformDirection(UV(region.Palmar)).normalized;
        if(TryP5CurrentAuthoredPalmarNormal(visual,UV(region.Palmar),out var posedNormal))normal=posedNormal;
        if(Vector3.Dot(normal,up)<.25f)return false;
        var mesh=new Mesh();
        try{
            visual.PoseRenderer.BakeMesh(mesh,false);var vertices=mesh.vertices;
            var rendered=new bool[vertices.Length];foreach(var i in mesh.triangles)if((uint)i<rendered.Length)rendered[i]=true;
            var worldMatrix=NM(visual.PoseRenderer.transform.localToWorldMatrix);var inverse=NM(support.Visual.worldToLocalMatrix);var surfaceMatrix=NM(support.Visual.localToWorldMatrix);
            var scale=support.Visual.lossyScale;float min=MathF.Min(MathF.Abs(scale.x),MathF.Min(MathF.Abs(scale.y),MathF.Abs(scale.z)));if(min<.00001f)return false;
            int samples=0;var first=NVector.Zero;var centre=NVector.Zero;bool span=false;
            const float reach=P5RifleSupport.StockContact;
            foreach(var i in region.Vertices){
                if((uint)i>=vertices.Length||!rendered[i])continue;
                var world=NVector.Transform(NV(vertices[i]),worldMatrix);var local=NVector.Transform(world,inverse);
                if(!support.ProjectStock(local,min,out var nearest))continue;
                var surface=NVector.Transform(nearest,surfaceMatrix);float distance=NVector.DistanceSquared(surface,world);
                if(distance>reach*reach)continue;
                if(samples++==0)first=world;else if(NVector.DistanceSquared(first,world)>=.012f*.012f)span=true;
                centre+=world;
            }
            if(samples<2||!span)return false;
            // Project the middle of the contacting patch. The nearest single
            // vertex can jump from the wrist to a knuckle at the magazine.
            centre/=samples;
            if(!support.ProjectStock(NVector.Transform(centre,inverse),min,out var station))return false;
            handContact=UV(centre);
            contact=UV(NVector.Transform(station,surfaceMatrix));
            return (contact-handContact).sqrMagnitude<=reach*reach;
        }finally{UnityEngine.Object.Destroy(mesh);}
    }
    private bool IsP5FrontRifleSupport(PhysicalHandGrabState hand)
        =>_p5RifleSupport?.Held==true&&_p5RifleSupport.SupportHand==hand
            &&_p5RifleSupport.Primary?.NativeEquippedItem?.m_GunItem?.m_GunType==Il2Cpp.GunType.Rifle
            &&!(_p5TransferredHold?.Hand==_p5RifleSupport.Primary&&_p5TransferredHold.ForeEnd);
}
