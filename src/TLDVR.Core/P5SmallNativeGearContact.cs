using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class P5DenseHandContact
    {
        public int Frame=-1;
        public Vector3[] Points;
    }
    private readonly P5DenseHandContact _p5RightDenseHand=new();
    private readonly P5DenseHandContact _p5LeftDenseHand=new();

    private static bool UsesExactFoldedContactSurface(GearItem gear) => gear.m_ClothingItem != null
        && gear.name is "GEAR_HatGatorBalaclavaA" or "GEAR_RifleScabbardA";

    private bool TryP5SmallNativeGearRenderedContact(MotionHandVisual visual,
        Collider solid,Bounds visible,out Vector3 point,out float distance,
        out int samples,out float span)
    {
        point=Vector3.zero;distance=float.PositiveInfinity;samples=0;span=0;
        var hand=visual?.Right==true ? _rightPhysicalGrab : _leftPhysicalGrab;
        var button=visual?.Right==true ? _rightGripButton : _leftGripButton;
        // Additional sampling is limited to a real acquisition intent. Hover,
        // normal Gear and all original contact thresholds remain unchanged.
        if(visual?.PoseRenderer==null || solid==null || solid.isTrigger
            || !solid.enabled || !button.Held) return false;
        var gear=solid.GetComponentInParent<GearItem>();
        if(hand.GripIntentUntil<Time.realtimeSinceStartup
            && hand.ContactGripItemId!=SafeInstanceId(gear)) return false;
        if(gear==null || !gear.CanInteract || gear.NonInteractive
            || gear.m_InPlayerInventory || !gear.AllowedInInventory()
            || (gear.IsInsideContainer() && !IsActiveContainerPreviewGear(gear)) || gear.IsDummy()
            || gear.IsAttachedToPlacePoint() || gear.m_CantDropItem) return false;
        try
        {
            // The original claw and two folded accessories can touch their own
            // solid collider without enough sparse hand vertices at the contact.
            // Only admit the exact originals to the same rendered-hand test.
            var round = PrecisionRound(gear);
            var useFoldedSurface = round || UsesExactFoldedContactSurface(gear);
            if (gear.name != "GEAR_CougarClaw" && !useFoldedSurface)
            {
                // Use the real mesh envelope in the item's own basis for other thin gear.
                var lo = Vector3.positiveInfinity;
                var hi = Vector3.negativeInfinity;
                var count = 0;
                foreach (var filter in gear.GetComponentsInChildren<MeshFilter>(false))
                {
                    var renderer = filter.GetComponent<Renderer>();
                    var mesh = filter.sharedMesh;
                    if (renderer == null || !renderer.enabled || mesh == null
                        || !mesh.isReadable || mesh.vertexCount > 20000) continue;
                    foreach (var vertex in mesh.vertices)
                    {
                        var local = gear.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                        lo = Vector3.Min(lo, local);
                        hi = Vector3.Max(hi, local);
                        count++;
                    }
                }
                if (count == 0) return false;
                var size = Vector3.Scale(hi - lo, gear.transform.lossyScale);
                var dimensions = new[] { Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z) };
                Array.Sort(dimensions);
                // Two narrow transverse dimensions and length within hand reach.
                if (dimensions[1] > PhysicalGrabMinimumContactSpan * 2f
                    || dimensions[2] > PhysicalGrabRadius) return false;
            }
            var cache=visual.Right ? _p5RightDenseHand : _p5LeftDenseHand;
            if(cache.Frame!=Time.frameCount)
            {
                Mesh baked=null;
                try
                {
                    if(visual.PoseRenderer.sharedMesh?.vertexCount>20000) return false;
                    baked=new Mesh();visual.PoseRenderer.BakeMesh(baked,false);
                    cache.Points=baked.vertices.Select(p=>visual.PoseRenderer.transform.TransformPoint(p)).ToArray();
                    cache.Frame=Time.frameCount;
                }
                finally{if(baked!=null)UnityEngine.Object.Destroy(baked);}
            }
            var first=Vector3.zero;
            foreach(var p in cache.Points)
            {
                if(visible.SqrDistance(p)>PhysicalGrabSurfaceTolerance*PhysicalGrabSurfaceTolerance) continue;
                var d = useFoldedSurface && TryGetPreciseGrabSurfaceDistance(gear, p, out var surfaceDistance)
                    ? surfaceDistance : Vector3.Distance(p, GetSupportedColliderClosestPoint(solid, p));
                if(d<distance){distance=d;point=p;}
                if(d>PhysicalGrabSurfaceTolerance) continue;
                if(samples++==0)first=p;
                else span=Mathf.Max(span,Vector3.Distance(first,p));
                // A single cartridge is narrower than the normal contact span.
                // Keep the 3 mm surface tolerance even for a visible preview.
                if(samples>=(round ? 2 : PhysicalGrabMinimumContactSamples)
                    && span>=(round ? .005f : PhysicalGrabMinimumContactSpan)) return true;
            }
        }
        catch{return false;} // Unknown geometry/owner fails open to normal path.
        return false;
    }
}
