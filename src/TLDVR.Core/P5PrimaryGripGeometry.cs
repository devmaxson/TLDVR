using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5PrimaryGripGeometry
    {
        public Transform Visual,HandRoot;
        public int SourceHandId;
        public Vector3 GripLocal,HandLocal;
        public Bounds GripBounds;
        public float ObservedGrip=float.NaN,ObservedThumb=float.NaN;
        public bool Attempted;
        public bool Authored;
    }
    private readonly Dictionary<bool,P5PrimaryGripGeometry> _p5PrimaryGripGeometry=new();

    private static bool IsP5CylindricalGrip(PhysicalHandGrabState hand) =>
        hand?.NativeEquippedItem?.m_SprayPaintCan != null
        || (hand?.NativeEquippedItem?.m_FlareItem != null
            && SafeGearName(hand.NativeEquippedItem,null)=="GEAR_FlareA");

    private void AlignP5CylinderGripGeometry(PhysicalHandGrabState hand,Transform controller,
        Quaternion rotation,ref Vector3 position)
    {
        if(!IsP5CylindricalGrip(hand))return;
        var visual=hand.NativeWeaponTransform;
        var hv=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
        if(visual==null||hv?.PoseRenderer==null||controller==null)return;
        try
        {
            if(!_p5PrimaryGripGeometry.TryGetValue(hand.Right,out var fit)||fit.Visual!=visual)
            {
                fit=new P5PrimaryGripGeometry{Visual=visual,Attempted=true};
                _p5PrimaryGripGeometry[hand.Right]=fit;
                var flare=hand.NativeEquippedItem.m_FlareItem!=null;
                var suffix=flare?"-UncappedFlareMesh":"spraycan_base";
                var bodies=visual.GetComponentsInChildren<MeshFilter>(true)
                    .Where(p=>p.name.EndsWith(suffix,StringComparison.Ordinal)
                        &&p.sharedMesh?.isReadable==true&&p.sharedMesh.vertexCount<=20000).ToArray();
                if(bodies.Length!=1||!TryGetP5AuthoredHeldGripVertices(hand,hv,out var vv))return;
                // A single semantic body-centre/cavity correspondence using the
                // existing authored rest pose. No vertex-residual optimization,
                // pose search, bone fitting, new template or scale change.
                var fist=hv.FistFrames[^1];var index=hv.IndexFrames[^1];var thumb=hv.ThumbFrames[^1];
                var digits=new List<Vector3>();var thumbs=new List<Vector3>();
                for(var i=0;i<vv.Length;i++)
                {
                    var d=(fist[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                    var ix=(index[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                    var t=(thumb[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                    if(d&&!ix&&!t)digits.Add(vv[i]);if(t)thumbs.Add(vv[i]);
                }
                if(digits.Count<16||thumbs.Count<16)return;
                var minZ=digits.Min(p=>p.z);var cavity=new List<Vector3>();
                foreach(var d in digits)
                {
                    var best=float.PositiveInfinity;var nearest=default(Vector3);
                    foreach(var t in thumbs)
                    {
                        if(t.z<minZ)continue;var distance=(d-t).sqrMagnitude;
                        if(distance<best){best=distance;nearest=t;}
                    }
                    if(best>.0001f&&best<.0025f)cavity.Add((d+nearest)*.5f);
                }
                if(cavity.Count<16)return;
                float Median(int a){var v=cavity.Select(p=>p[a]).OrderBy(p=>p).ToArray();return(v[(v.Length-1)/2]+v[v.Length/2])*.5f;}
                var palm=new Vector3(Median(0),Median(1),Median(2));
                fit.GripLocal=visual.InverseTransformPoint(bodies[0].transform.TransformPoint(bodies[0].sharedMesh.bounds.center));
                fit.HandRoot=hv.HandObject.transform;
                fit.HandLocal=fit.HandRoot.InverseTransformPoint(hv.PoseRenderer.transform.TransformPoint(palm));
                LoggerInstance.Msg($"P5-GRIP cylinder-basis gear={SafeInstanceId(hand.NativeEquippedItem)} right={hand.Right} body={bodies[0].name} nativeScaleUnchanged=True calibrationUnchanged=True");
            }
            if(fit.HandRoot!=null)
                position+=fit.HandRoot.TransformPoint(fit.HandLocal)
                    -(position+rotation*Vector3.Scale(fit.GripLocal,visual.lossyScale));
        }
        catch{/* Unknown authored geometry retains the existing profile. */}
    }

    private void PreserveP5PrimaryGripRotationPivot(PhysicalHandGrabState hand,
        Quaternion before,Quaternion after,ref Vector3 position)
    {
        if ((hand?.NativeEquippedItem?.m_GunItem == null && !IsP5CylindricalGrip(hand))
            || !_p5PrimaryGripGeometry.TryGetValue(hand.Right,out var fit)
            || fit.HandRoot == null || fit.Visual != hand.NativeWeaponTransform) return;
        // Fitting precedes the existing profile/F8 item rotation. Rotating about
        // the source trigger afterwards moved the fitted stock-neck/handle away
        // from the palm. Keep the same positively identified grip as the pivot;
        // all user translations and rotations retain their exact values.
        var grip = Vector3.Scale(fit.GripLocal,fit.Visual.lossyScale);
        position += before*grip-after*grip;
    }

    private bool UseP5IndependentGunTriggerFinger(MotionHandVisual visual)
    {
        if(visual.NativeJoinedFingers)return false;
        var h=EncounterHand(visual.Right);
        if(_p5TransferredHold?.Hand==h && _p5TransferredHold.ForeEnd)return false;
        return HasVisualGun(h);
    }

    private void AlignP5PrimaryGripGeometry(PhysicalHandGrabState h,Transform controller,
        Quaternion rotation,ref Vector3 position)
    {
        if(AlignP5AuthoredPrimaryGrip(h,rotation,ref position))return;
        if(h!=null&&_p5PrimaryGripGeometry.TryGetValue(h.Right,out var previous)&&previous.Authored)_p5PrimaryGripGeometry.Remove(h.Right);
        var type=h?.NativeEquippedItem?.m_GunItem?.m_GunType;
        // Preserve the current Revolver primary pose. Never copy it or alter
        // generic/P3/world pickup. These two sources demonstrably pivot on the
        // trigger rather than the actual lower/rear gripping neck.
        if(type!=GunType.Rifle && type!=GunType.FlareGun) return;
        var visual=h.NativeWeaponTransform;
        var hv=_motionHandVisuals.FirstOrDefault(v=>v.Right==h.Right&&v.HandObject?.activeInHierarchy==true);
        if(visual==null||hv?.PoseRenderer==null||controller==null)return;
        try
        {
            var handId=hv.HandObject.GetInstanceID();
            if(!_p5PrimaryGripGeometry.TryGetValue(h.Right,out var cache)||cache.Visual!=visual||cache.SourceHandId!=handId)
            {
                cache=new P5PrimaryGripGeometry{Visual=visual,SourceHandId=handId};
                _p5PrimaryGripGeometry[h.Right]=cache;
            }
            if(cache.HandRoot==null)
            {
                if(cache.Attempted)return;
                // Fit to the existing authored held-grip endpoint before the
                // first visible native generation. Waiting for animated fingers
                // to settle produced the measured same-generation 8cm snap.
                // This read-only prediction never changes hand/contact pose.
                cache.Attempted=true;
                if(!TryBuildP5PrimaryGrip(h,hv,out cache))return;
                _p5PrimaryGripGeometry[h.Right]=cache;
            }
            if(cache.HandRoot==null)return;
            var grip=position+rotation*Vector3.Scale(cache.GripLocal,visual.lossyScale);
            var palm=cache.HandRoot.TransformPoint(cache.HandLocal);
            position+=palm-grip;
        }
        catch { /* Unknown authored geometry preserves the existing profile. */ }
    }

    private bool TryBuildP5PrimaryGrip(PhysicalHandGrabState h,MotionHandVisual hv,
        out P5PrimaryGripGeometry result)
    {
        result=null;
        Mesh baked=null;
        try
        {
            var root=h.NativeWeaponTransform;
            var source=h.NativeSourceProp;
            var emission=h.NativeWeapon?.m_BulletEmissionPoint?.transform;
            if(root==null||source==null||emission==null||hv.OpenVertices==null
                ||hv.FistFrames?.Length<2||hv.IndexFrames?.Length<2||hv.ThumbFrames?.Length<2)return false;
            var bodySuffix=h.NativeEquippedItem.m_GunItem.m_GunType==GunType.Rifle?"-mesh_rifle":"-mesh_Body";
            var bodies=root.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.name.EndsWith(bodySuffix,StringComparison.Ordinal)).ToArray();
            var triggers=root.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.name.EndsWith("-mesh_trigger",StringComparison.Ordinal)||f.name.EndsWith("-mesh_Trigger",StringComparison.Ordinal)).ToArray();
            if(bodies.Length!=1||triggers.Length!=1||bodies[0].sharedMesh?.isReadable!=true||triggers[0].sharedMesh?.isReadable!=true)return false;
            if(!TryGetP5AuthoredHeldGripVertices(h,hv,out var vv))return false;
            if(vv.Length!=hv.OpenVertices.Length||vv.Length>20000)return false;
            var fist=hv.FistFrames[^1];var index=hv.IndexFrames[^1];var thumb=hv.ThumbFrames[^1];
            var digits=new List<Vector3>();var thumbs=new List<Vector3>();
            for(var i=0;i<vv.Length;i++)
            {
                var finger=(fist[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                var trigger=(index[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                var t=(thumb[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                // Native Mittens share the index deformation with the entire
                // joined finger island. It is still the real opposing surface.
                if(finger&&!t&&(!trigger||hv.NativeJoinedFingers))digits.Add(vv[i]);
                if(t)thumbs.Add(vv[i]);
            }
            if(digits.Count<16||thumbs.Count<16)return false;
            var dlo=digits.Aggregate(Vector3.positiveInfinity,Vector3.Min);
            var dhi=digits.Aggregate(Vector3.negativeInfinity,Vector3.Max);
            var span=Vector3.Scale(dhi-dlo,hv.PoseRenderer.transform.lossyScale).magnitude;
            var cavity=new List<Vector3>();
            // Opposing authored thumb/curled-finger surfaces, excluding wrist
            // seam/overlap. The identified rear grip also bounds rear regripping;
            // this does not alter generic world-Gear/P3 pickup eligibility.
            foreach(var d in digits)
            {
                var best=float.PositiveInfinity;var nearest=default(Vector3);
                foreach(var t in thumbs)
                {
                    if(t.z<dlo.z)continue;
                    var distance=(t-d).sqrMagnitude;
                    if(distance<best){best=distance;nearest=t;}
                }
                if(best>.0001f&&best<.0025f)cavity.Add((d+nearest)*.5f);
            }
            if(cavity.Count<16)return false;
            float Median(int axis){var a=cavity.Select(v=>v[axis]).OrderBy(v=>v).ToArray();return(a[(a.Length-1)/2]+a[a.Length/2])*.5f;}
            var handPoint=new Vector3(Median(0),Median(1),Median(2));
            var tlo=Vector3.positiveInfinity;var thi=Vector3.negativeInfinity;
            foreach(var v in triggers[0].sharedMesh.vertices)
            {var p=root.InverseTransformPoint(triggers[0].transform.TransformPoint(v));tlo=Vector3.Min(tlo,p);thi=Vector3.Max(thi,p);}
            var triggerCentre=(tlo+thi)*.5f;
            var forward=source.InverseTransformDirection(emission.forward).normalized;
            var up=source.InverseTransformDirection(emission.up).normalized;
            var lo=Vector3.positiveInfinity;var hi=Vector3.negativeInfinity;var count=0;
            foreach(var v in bodies[0].sharedMesh.vertices)
            {
                var p=root.InverseTransformPoint(bodies[0].transform.TransformPoint(v));
                var delta=p-triggerCentre;
                if(Vector3.Dot(delta,forward)>=0||Vector3.Dot(delta,up)>=0
                    ||Vector3.Scale(delta,root.lossyScale).magnitude>=span)continue;
                lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);count++;
            }
            if(count<8)return false;
            result=new P5PrimaryGripGeometry{Visual=root,HandRoot=hv.HandObject.transform,SourceHandId=hv.HandObject.GetInstanceID(),Attempted=true,
                GripLocal=(lo+hi)*.5f,GripBounds=new Bounds((lo+hi)*.5f,hi-lo),HandLocal=hv.HandObject.transform.InverseTransformPoint(hv.PoseRenderer.transform.TransformPoint(handPoint))};
            return true;
        }
        finally{if(baked!=null)UnityEngine.Object.Destroy(baked);}
    }

    private bool TryGetP5AuthoredHeldGripVertices(PhysicalHandGrabState h,MotionHandVisual hv,out Vector3[] vertices)
    {
        vertices=null;
        if(h?.NativeEquippedItem==null||hv?.OpenVertices==null||hv.FistFrames?.Length<2||hv.ThumbFrames?.Length<2)return false;
        var profile=GripProfiles.Resolve(h.NativeEquippedItem.name);
        var calibration=GetGripCalibrationPose(h.NativeEquippedItem,h.Right,create:false,h.NativeAlternateGripTarget);
        var grip=Mathf.Clamp01(profile.MaximumHandClosure+profile.HandClosureAdjustment+(calibration?.HandClosure??0f));
        var thumb=Mathf.Clamp((hv.IsBareHand?(h.Right ? .14f : .18f):.24f)+(calibration?.HandThumb??0f),-.5f,1f);
        GetPoseFrameBlend(hv.FistFrames,grip,out var f0,out var f1,out var fb);
        GetPoseFrameBlend(hv.ThumbFrames,Mathf.Max(0f,thumb),out var t0,out var t1,out var tb);
            var gun=h.NativeEquippedItem.m_GunItem;
            var independentIndex=!hv.NativeJoinedFingers&&gun!=null
                &&(gun.m_GunType==GunType.Rifle||gun.m_GunType==GunType.Revolver||gun.m_GunType==GunType.FlareGun);
        if(independentIndex&&hv.IndexFrames?.Length<2)return false;
        GetPoseFrameBlend(hv.IndexFrames,grip,out var i0,out var i1,out var ib);
        vertices=new Vector3[hv.OpenVertices.Length];
        for(var i=0;i<vertices.Length;i++)
        {
            var open=hv.OpenVertices[i];
            var posedThumb=thumb<0f?Vector3.LerpUnclamped(open,hv.ThumbFrames[1][i],thumb*2f):Vector3.LerpUnclamped(t0[i],t1[i],tb);
            // Exact rest-held rendering formula: index target equals grip;
            // readiness extrapolation has zero strength at this closure.
            vertices[i]=Vector3.LerpUnclamped(f0[i],f1[i],fb)+(posedThumb-open);
            if(independentIndex)vertices[i]+=open-Vector3.LerpUnclamped(i0[i],i1[i],ib);
        }
        return true;
    }
}
