using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class P5FlareIgnition
    {
        public PhysicalHandGrabState Primary,Hand;
        public GearItem Gear;
        public Transform Root,Cap,HandRoot;
        public P5RifleSupport Contact;
        public Vector3 Axis,CapBase,Start,ControllerContact,CapContact,HandContact;
        public Quaternion HandRotation;
        public float Stroke,Amount,NextPulse;
    }
    private P5FlareIgnition _p5FlareIgnition;
    private bool _p5FlareCapFault;

    private bool IsP5FreshPhysicalFlare(PhysicalHandGrabState hand)=>hand?.NativeVisualBound==true
        &&!hand.NativeReleasePending&&hand.NativeEquippedItem?.m_FlareItem?.IsFresh()==true
        &&SafeGearName(hand.NativeEquippedItem,null)=="GEAR_FlareA"
        &&GameManager.GetPlayerManagerComponent()?.m_ItemInHands==hand.NativeEquippedItem;
    private void ClearP5FlareIgnition()
    {
        var s=_p5FlareIgnition;_p5FlareIgnition=null;
        if(s?.Cap!=null)s.Cap.localPosition=s.CapBase;
    }
    private void EnsureP5FlareIgnition()
    {
        var primary=IsP5FreshPhysicalFlare(_rightPhysicalGrab)?_rightPhysicalGrab:IsP5FreshPhysicalFlare(_leftPhysicalGrab)?_leftPhysicalGrab:null;
        if(primary==null){ClearP5FlareIgnition();return;}
        var root=primary.NativeWeaponTransform;
        if(_p5FlareIgnition?.Primary==primary&&_p5FlareIgnition.Root==root)return;
        ClearP5FlareIgnition();
        var parts=root.GetComponentsInChildren<MeshFilter>(true);
        // Installed native34: real 80-vertex cap and45-vertex flare body.
        // No replacement asset or hand/finger template is generated.
        var cap=parts.SingleOrDefault(f=>f.name.EndsWith("-FlareCapMesh",StringComparison.Ordinal));
        var body=parts.SingleOrDefault(f=>f.name.EndsWith("-UncappedFlareMesh",StringComparison.Ordinal));
        if(cap?.sharedMesh?.isReadable!=true||body?.sharedMesh==null)return;
        var capCentre=root.InverseTransformPoint(cap.transform.TransformPoint(cap.sharedMesh.bounds.center));
        var bodyCentre=root.InverseTransformPoint(body.transform.TransformPoint(body.sharedMesh.bounds.center));
        var axis=(capCentre-bodyCentre).normalized;
        var vv=cap.sharedMesh.vertices;var ii=cap.sharedMesh.triangles;
        var projections=vv.Select(v=>Vector3.Dot(root.InverseTransformPoint(cap.transform.TransformPoint(v)),axis)).ToArray();
        var stroke=projections.Max()-projections.Min();if(stroke<.005f||stroke>.08f)return;
        var triangles=new List<P5SupportTriangle>();
        for(int i=0;i+2<ii.Length;i+=3){
            var a=vv[ii[i]];var b=vv[ii[i+1]];var c=vv[ii[i+2]];
            var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
            triangles.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=bounds});
        }
        _p5FlareIgnition=new P5FlareIgnition{Primary=primary,Gear=primary.NativeEquippedItem,Root=root,Cap=cap.transform,CapBase=cap.transform.localPosition,Axis=axis,Stroke=stroke,
            Contact=new P5RifleSupport{Primary=primary,Visual=cap.transform,ContactTriangles=triangles.ToArray(),ContactIndex=new P5SurfaceIndex(triangles.ToArray())}};
    }
    private bool P5PhysicalFlareOwnsTrigger(PhysicalHandGrabState hand,PhysicalHandGrabState other)
    {
        var s=_p5FlareIgnition;
        return !_p5FlareCapFault&&s?.Primary==other&&hand!=null&&!HandOwnsItem(hand)
            &&IsP5FreshPhysicalFlare(other)&&(s.Hand==hand||TryP5FirearmSupportContact(hand,s.Contact,out _));
    }
    private bool TryP5PhysicalFlareIgnition(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor)
    {
        if(_p5FlareCapFault)return false;
        var s=_p5FlareIgnition;
        if(s?.Primary!=other||hand==null||anchor==null||HandOwnsItem(hand))return false;
        try{
            if(!IsP5FreshPhysicalFlare(other)||!(other.Right?_rightGripButton.Held:_leftGripButton.Held)
                ||_menuWasOpen||_inspectModeActive||_calibrationHand!=null){ClearP5FlareIgnition();return false;}
            var trigger=P5SmallTriggerState(hand.Right);
            if(s.Hand==hand){
                if(!trigger.Held){s.Hand=null;s.Amount=0;return true;}
                var delta=s.Root.InverseTransformPoint(anchor.TransformPoint(s.ControllerContact))-s.Start;
                s.Amount=Mathf.Clamp01(Vector3.Dot(delta,s.Axis)/s.Stroke);
                if((delta-s.Axis*Vector3.Dot(delta,s.Axis)).magnitude>s.Stroke*2){s.Hand=null;s.Amount=0;return true;}
                if(s.Amount>=.96f){
                    var gear=s.Gear;ClearP5FlareIgnition();
                    gear.m_FlareItem.Ignite();ResetNativeVisualGeometryForStateChange(other);
                    PulseControllerHaptics(hand.Right,.35f,.045f);
                    LoggerInstance.Msg($"P5-FLARE-CAP native-ignite frame={Time.frameCount} hand={hand.Right} gear={SafeInstanceId(gear)} authoredStroke={s.Stroke:F6} burning={gear.m_FlareItem.IsBurning()} audio={gear.m_FlareItem.m_IgniteAudioID}");
                }else if(Time.unscaledTime>=s.NextPulse&&s.Amount>.05f){
                    s.NextPulse=Time.unscaledTime+.09f;PulseControllerHaptics(hand.Right,.08f+.18f*s.Amount,.018f);
                }
                return true;
            }
            if(!trigger.PressedThisFrame||!TryP5FirearmSupportContact(hand,s.Contact,out var contact))return false;
            var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
            if(visual==null)return false;
            s.Hand=hand;s.HandRoot=visual.HandObject.transform;s.Start=s.Root.InverseTransformPoint(contact);
            s.ControllerContact=anchor.InverseTransformPoint(contact);s.CapContact=s.Cap.InverseTransformPoint(contact);
            s.HandContact=s.HandRoot.InverseTransformPoint(contact);s.HandRotation=Quaternion.Inverse(s.Cap.rotation)*s.HandRoot.rotation;
            s.Amount=0;s.NextPulse=Time.unscaledTime+.09f;hand.GripIntentUntil=0;
            PulseControllerHaptics(hand.Right,.12f,.02f);
            LoggerInstance.Msg($"P5-FLARE-CAP acquired frame={Time.frameCount} hand={hand.Right} gear={SafeInstanceId(s.Gear)} stroke={s.Stroke:F6}");
            return true;
        }catch(Exception e){ClearP5FlareIgnition();_p5FlareCapFault=true;LoggerInstance.Warning($"P5-FLARE-CAP fail-open {e.GetType().Name}:{e.Message}");return false;}
    }
    private void UpdateP5FlareIgnitionVisual()
    {
        if(_p5FlareCapFault)return;
        try{
        EnsureP5FlareIgnition();var s=_p5FlareIgnition;if(s==null)return;
        var parent=s.Cap.parent;
        s.Cap.localPosition=s.CapBase+parent.InverseTransformDirection(s.Root.TransformDirection(s.Axis))*s.Stroke*s.Amount;
        if(s.Hand==null||s.HandRoot==null)return;
        var q=s.Cap.rotation*s.HandRotation;var p=s.Cap.TransformPoint(s.CapContact);
        s.HandRoot.SetPositionAndRotation(p-q*Vector3.Scale(s.HandContact,s.HandRoot.lossyScale),q);
        }catch(Exception e){ClearP5FlareIgnition();_p5FlareCapFault=true;LoggerInstance.Warning($"P5-FLARE-CAP presentation fail-open {e.GetType().Name}:{e.Message}");}
    }
}
