using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5HandResponse
    {
        public PhysicalHandGrabState Owner;
        public int Frame;
        public Vector3 Pivot,Translation,BaseHandPosition,AppliedHandPosition;
        public Quaternion Rotation=Quaternion.identity,BaseHandRotation,AppliedHandRotation;
        public Quaternion NativeRecoilRotation=Quaternion.identity;
        public Transform Hand;
        public bool Applied;
    }
    private readonly Dictionary<bool,P5HandResponse> _p5HandResponses=new();
    private int _p5FlareAimFrame=-1;
    private bool _p5FlareAimRight;
    private Quaternion _p5FlareAimLocal;
    private bool _p5FlareAimValid;

    private void AlignP5FlareGunToXrAim(PhysicalHandGrabState hand,Transform controller,ref Quaternion rotation)
    {
        if(hand?.NativeEquippedItem?.m_GunItem?.m_GunType!=GunType.FlareGun
            ||hand.NativeSourceProp==null||hand.NativeWeapon?.m_BulletEmissionPoint==null||controller==null)return;
        if(_p5FlareAimFrame!=Time.frameCount||_p5FlareAimRight!=hand.Right)
        {
            _p5FlareAimFrame=Time.frameCount;_p5FlareAimRight=hand.Right;
            _p5FlareAimValid=TryGetNativeXrQuaternion(hand.Right?_rightControllerDeviceId:_leftControllerDeviceId,"PointerRotation",out _p5FlareAimLocal);
        }
        // Aim and grip are distinct real XR spaces on Touch/VDXR. Align the
        // actual authored barrel, not the trigger-part origin, to the real aim.
        // Unknown pointer usage retains grip tracking, never invents a45° offset.
        var gripLocal=hand.Right?_rightControllerLocalRotation:_leftControllerLocalRotation;
        var aim=_p5FlareAimValid?controller.rotation*Quaternion.Inverse(gripLocal)*_p5FlareAimLocal:controller.rotation;
        var emission=hand.NativeWeapon.m_BulletEmissionPoint.transform;
        var boreLocal=Quaternion.Inverse(hand.NativeSourceProp.rotation)*emission.rotation;
        rotation=aim*Quaternion.Inverse(boreLocal);
    }
    private void RecordP5VirtualHandResponse(PhysicalHandGrabState hand,Transform controller,
        Vector3 beforePosition,Quaternion beforeRotation,Quaternion beforeRecoilRotation,Vector3 afterPosition,Quaternion afterRotation)
    {
        if(hand?.NativeEquippedItem?.m_GunItem==null||controller==null)return;
        if(!_p5HandResponses.TryGetValue(hand.Right,out var response))_p5HandResponses[hand.Right]=response=new P5HandResponse();
        response.Owner=hand;response.Frame=Time.frameCount;response.Pivot=controller.position;
        response.Rotation=afterRotation*Quaternion.Inverse(beforeRotation);
        response.NativeRecoilRotation=afterRotation*Quaternion.Inverse(beforeRecoilRotation);
        response.Translation=afterPosition-(controller.position+response.Rotation*(beforePosition-controller.position));
    }
    private void UpdateP5VirtualWeaponHands()
    {
        foreach(var response in _p5HandResponses.Values)
        {
            var hand=response.Owner;
            if(response.Frame!=Time.frameCount||hand?.NativeVisualBound!=true
                ||hand.NativeEquippedItem?.m_GunItem==null||hand.NativeReleasePending)continue;
            var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
            var root=visual?.HandObject?.transform;if(root==null)continue;
            if(response.Applied&&response.Hand==root
                &&(root.position-response.AppliedHandPosition).sqrMagnitude<1e-10f
                &&Quaternion.Angle(root.rotation,response.AppliedHandRotation)<.001f)
                root.SetPositionAndRotation(response.BaseHandPosition,response.BaseHandRotation);
            response.Hand=root;response.BaseHandPosition=root.position;response.BaseHandRotation=root.rotation;
            response.AppliedHandPosition=response.Pivot+response.Rotation*(root.position-response.Pivot)+response.Translation;
            response.AppliedHandRotation=response.Rotation*root.rotation;
            root.SetPositionAndRotation(response.AppliedHandPosition,response.AppliedHandRotation);response.Applied=true;
        }
        var support=_p5RifleSupport;
        RefreshP5SupportHandGeneration(support);
        ApplyP5TransferredHand();
        if(support?.Held==true&&!IsP5SupportPhysicalReachValid(support))EndP5SupportContact(support,"presentation-physical-boundary");
        if(support?.Held==true&&support.Primary?.NativeEquippedItem?.m_GunItem!=null
            &&support.Visual==support.Primary.NativeWeaponTransform&&support.SecondaryHandRoot!=null){
            var anchor=support.SupportHand.Right?_rightControllerAnchor:_leftControllerAnchor;
            if(anchor==null)return;
            // Preserve actual wrist tracking around the one material contact.
            // Only the original weapon recoil is added; never feed a previously
            // constrained virtual hand or an offhand rotation into gun steering.
            var q=anchor.rotation*support.SecondaryHandInController;
            if(_p5HandResponses.TryGetValue(support.Primary.Right,out var recoil)&&recoil.Frame==Time.frameCount)
                q=recoil.NativeRecoilRotation*q;
            var scale=support.SecondaryHandRoot.lossyScale;
            var point=support.Visual.TransformPoint(support.ContactLocal);
            var goal=point-q*Vector3.Scale(support.SecondaryHandContactLocal,scale);
            if(support.AnimateHand)goal=Vector3.Lerp(anchor.position+anchor.rotation*support.ControllerContactLocal-q*Vector3.Scale(support.SecondaryHandContactLocal,scale),goal,support.Entry);
            support.SecondaryHandRoot.SetPositionAndRotation(goal,q);
        }
    }
}
