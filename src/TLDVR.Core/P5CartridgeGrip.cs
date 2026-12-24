using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Only genuine small Rifle/Revolver singles. No hand fitting, IK, altered
    // mesh, contact probes or ordinary Gear input/ownership rules.
    private static bool IsP5SmallLiveCartridge(GearItem gear)=>gear?.m_AmmoItem!=null
        &&gear.name.EndsWith("AmmoSingle",StringComparison.Ordinal)
        &&gear.m_AmmoItem.m_AmmoForGunType is GunType.Rifle or GunType.Revolver;
    private static bool UsesP5SmallAmmoGrip(GearItem gear) =>
        IsP5SmallLiveCartridge(gear)
        || (gear?.m_AmmoCasingItem?.m_AmmoForGunType is GunType.Rifle or GunType.Revolver);

    private sealed class P5CartridgePad
    {
        public MotionHandVisual Visual;public P5HandSkinSource Source;public bool NativeWeighted;
        public float Grip,Thumb;
        public Vector3 Centre,Forward,Across;
    }
    private P5CartridgePad _p5LeftCartridgePad,_p5RightCartridgePad;
    private GearItem _p5LeftCartridgeAxisGear,_p5RightCartridgeAxisGear;
    private GearItem _p5LeftCartridgeModelRefresh,_p5RightCartridgeModelRefresh;
    private void QueueP5HeldCartridgeModelRefresh()
    {
        // Replacement is an existing bounded clothing event. Preserve the
        // exact owned native round; only its old-hand grip relation is stale.
        _p5LeftCartridgeModelRefresh=UsesP5SmallAmmoGrip(_leftPhysicalGrab.HeldItem)?_leftPhysicalGrab.HeldItem:null;
        _p5RightCartridgeModelRefresh=UsesP5SmallAmmoGrip(_rightPhysicalGrab.HeldItem)?_rightPhysicalGrab.HeldItem:null;
    }
    private void RefreshP5HeldCartridgeModel(PhysicalHandGrabState hand,Transform anchor)
    {
        var pending=hand.Right?_p5RightCartridgeModelRefresh:_p5LeftCartridgeModelRefresh;
        if(pending==null)return;
        // F8 keeps its established calibration authority. A pending ordinary
        // world-round refresh may resume only after calibration exits.
        if(_calibrationHand!=null||_p5WristCalibrationActive)return;
        if(hand.Right)_p5RightCartridgeModelRefresh=null;else _p5LeftCartridgeModelRefresh=null;
        if(hand.HeldItem!=pending||hand.NativeEquippedItem!=null||pending.m_InPlayerInventory)return;
        try{
            if(!TryP5SingleCartridgeGripPose(pending,anchor,hand.Right,out var p,out var q))return;
            hand.PositionOffset=p;hand.RotationOffset=q;
            try{LoggerInstance.Msg($"P5-CARTRIDGE-PAD model-refresh right={hand.Right} sameNativeRound={pending.GetInstanceID()} ownershipUnchanged=True calibrationUnchanged=True");}catch{}
        }catch(Exception e){
            // Optional grip refresh must never roll back an otherwise valid
            // held item or prevent the normal rigidbody follow below it.
            try{LoggerInstance.Warning($"P5-CARTRIDGE-PAD model refresh retained previous relation: {e.GetType().Name}:{e.Message}");}catch{}
        }
    }
    private Vector3 _p5LeftCartridgeAxis,_p5RightCartridgeAxis;
    private bool TryP5PhysicalCartridgeForward(PhysicalHandGrabState hand,GearItem gear,out Vector3 forward)
    {
        forward=default;
        if((hand.Right?_p5RightCartridgeAxisGear:_p5LeftCartridgeAxisGear)!=gear)return false;
        forward=gear.transform.TransformDirection(hand.Right?_p5RightCartridgeAxis:_p5LeftCartridgeAxis).normalized;
        return forward.sqrMagnitude>.9f;
    }
    private P5CartridgePad P5NativeCartridgePad(MotionHandVisual visual,GearItem gear)
    {
        var calibration=GetGripCalibrationPose(gear,visual.Right,false);
        float grip=Mathf.Clamp01(.25f+(calibration?.HandClosure??0f));
        float thumb=Mathf.Clamp((visual.Right?.14f:.18f)+(calibration?.HandThumb??0f),-.5f,1f);
        bool nativeWeighted=CanP5NativeCartridgeTemplate(visual,thumb);
        var cached=visual.Right?_p5RightCartridgePad:_p5LeftCartridgePad;
        if(cached?.Visual==visual&&cached.Source==visual.SkinSource&&cached.NativeWeighted==nativeWeighted&&cached.Grip==grip&&cached.Thumb==thumb)return cached;
        var open=visual.OpenVertices;var index=visual.IndexFrames;var thumbs=visual.ThumbFrames;
        if(open==null||index?.Length<2||thumbs?.Length<2||visual.FistFrames?.Length<2)return null;
        var affected=Enumerable.Range(0,open.Length).Where(i=>(index[^1][i]-open[i]).sqrMagnitude>.005f*.005f).ToArray();
        // Native thumb's distal pad is the most mobile tenth of its own authored
        // curve. The nearest authored index surface supplies the opposing contact.
        var pad=Enumerable.Range(0,open.Length).Where(i=>(thumbs[^1][i]-open[i]).sqrMagnitude>.005f*.005f)
            .OrderByDescending(i=>(thumbs[^1][i]-open[i]).sqrMagnitude).ToArray();
        if(affected.Length<8||pad.Length<8)return null;
        int count=Mathf.Max(1,Mathf.CeilToInt(pad.Length*.1f));
        Vector3 Blend(Vector3[][] frames,float t,int i){GetPoseFrameBlend(frames,t,out var a,out var b,out var w);return Vector3.LerpUnclamped(a[i],b[i],w);}
        Vector3[] nativeTemplate=null;
        if(nativeWeighted&&!TryP5NativeManipulationTemplate(visual,grip,Mathf.Max(grip,.62f),thumb,out nativeTemplate))nativeWeighted=false;
        Vector3 Pose(int i)=>nativeWeighted?nativeTemplate[i]:Blend(visual.FistFrames,grip,i)+Blend(index,Mathf.Max(grip,.62f),i)-Blend(index,grip,i)
            +(thumb>=0?Blend(thumbs,thumb,i):Vector3.LerpUnclamped(open[i],thumbs[1][i],thumb*2f))-open[i];
        var thumbPoint=Vector3.zero;for(int i=0;i<count;i++)thumbPoint+=Pose(pad[i]);thumbPoint/=count;
        var nearest=affected.OrderBy(i=>(Pose(i)-thumbPoint).sqrMagnitude).First();var indexPoint=Pose(nearest);
        var across=thumbPoint-indexPoint;if(across.sqrMagnitude<.000001f||across.sqrMagnitude>.06f*.06f)return null;
        // Direction comes from the actual native open index, not a guessed
        // controller Euler. Left/right anatomy is already mirrored by the asset.
        var distal=affected.OrderByDescending(i=>(index[^1][i]-open[i]).sqrMagnitude).Take(Mathf.Max(1,affected.Length/10)).ToArray();
        var tip=distal.Aggregate(Vector3.zero,(v,i)=>v+open[i])/distal.Length;
        var forward=Vector3.ProjectOnPlane(tip-visual.NativeWristLocal,across.normalized).normalized;
        if(forward.sqrMagnitude<.9f)return null;
        cached=new P5CartridgePad{Visual=visual,Source=visual.SkinSource,NativeWeighted=nativeWeighted,Grip=grip,Thumb=thumb,Centre=(thumbPoint+indexPoint)*.5f,Forward=forward,Across=across.normalized};
        if(visual.Right)_p5RightCartridgePad=cached;else _p5LeftCartridgePad=cached;
        try{LoggerInstance.Msg($"P5-CARTRIDGE-PAD nativeWeighted={nativeWeighted} right={visual.Right} grip={grip:R} thumb={thumb:R} sourceTemplateUnchanged=True calibrationUnchanged=True");}catch{}
        return cached;
    }
    private bool TryP5SingleCartridgeGripPose(GearItem gear,Transform anchor,bool right,out Vector3 p,out Quaternion q)
    {
        p=default;q=Quaternion.identity;
        if(!UsesP5SmallAmmoGrip(gear))return false;
        try{
            var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==right&&v.HandObject?.activeInHierarchy==true);
            if(visual?.PoseRenderer==null||!TryGetGearLocalVisualBounds(gear,out var bounds))return false;
            var pad=P5NativeCartridgePad(visual,gear);if(pad==null)return false;
            // Both installed single-cartridge meshes use local Z. The genuine
            // Rifle single measured94mm along Z/15.5mm across, exactly matching
            // its FPH round. Using X turned the pinched Rifle cartridge90deg.
            var axis=Vector3.forward;
            var measured=new List<Vector3>();
            var filters=gear.GetComponentsInChildren<MeshFilter>(true);if(filters.Length>12)return false;
            foreach(var f in filters){
                var mesh=f.sharedMesh;if(mesh?.isReadable!=true||mesh.vertexCount>=20000)continue;
                foreach(var vertex in mesh.vertices)measured.Add(gear.transform.InverseTransformPoint(f.transform.TransformPoint(vertex)));
            }
            var points=measured.ToArray();
            if(points.Length<8)return false;
            float lo=points.Min(v=>Vector3.Dot(v,axis)),hi=points.Max(v=>Vector3.Dot(v,axis)),edge=(hi-lo)*.05f;
            float Radius(bool upper){var cap=points.Where(v=>upper?Vector3.Dot(v,axis)>=hi-edge:Vector3.Dot(v,axis)<=lo+edge).ToArray();return cap.Average(v=>Vector3.ProjectOnPlane(v-bounds.center,axis).sqrMagnitude);}
            if(Radius(false)<Radius(true))axis=-axis;
            // Only a live round supplies an insertion direction to the reload adapter.
            if (IsP5SmallLiveCartridge(gear))
            {
                if(right){_p5RightCartridgeAxisGear=gear;_p5RightCartridgeAxis=axis;}
                else{_p5LeftCartridgeAxisGear=gear;_p5LeftCartridgeAxis=axis;}
            }
            var hand=visual.PoseRenderer.transform;
            var rotation=Quaternion.LookRotation(hand.TransformDirection(pad.Forward),hand.TransformDirection(pad.Across))*Quaternion.Inverse(Quaternion.LookRotation(axis,Vector3.up));
            var position=hand.TransformPoint(pad.Centre)-rotation*Vector3.Scale(bounds.center,gear.transform.lossyScale);
            p=Quaternion.Inverse(anchor.rotation)*(position-anchor.position);q=Quaternion.Inverse(anchor.rotation)*rotation;
            return true;
        }catch{return false;} // unusual native variant retains its ordinary contact grab
    }
}
