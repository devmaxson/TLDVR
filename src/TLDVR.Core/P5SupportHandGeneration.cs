using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool _p5SupportHandGenerationFaultLogged;
    private bool RefreshP5SupportHandGeneration(P5RifleSupport support)
    {
        if(support?.Held!=true||support.SupportHand==null||HandOwnsItem(support.SupportHand)
            ||!IsP5SupportedGunHand(support.Primary)||support.Visual!=support.Primary.NativeWeaponTransform)return false;
        try{
            MotionHandVisual visual=null;
            foreach(var candidate in _motionHandVisuals){
                if(candidate.Right==support.SupportHand.Right&&candidate.HandObject?.activeInHierarchy==true){visual=candidate;break;}
            }
            var root=visual?.HandObject?.transform;
            if(root==null)return false;
            if(root==support.SecondaryHandRoot)return true;
            // Clothing can replace the visual hand while the SAME physical Grip
            // still holds the SAME material contact. Never reacquire from the
            // old constrained render pose or relax physical retention limits.
            if(!IsP5SupportPhysicalReachValid(support))return false;
            var anchor=support.SupportHand.Right?_rightControllerAnchor:_leftControllerAnchor;
            var primary=support.Primary.Right?_rightControllerAnchor:_leftControllerAnchor;
            if(anchor==null||primary==null)return false;
            var physical=anchor.position+anchor.rotation*support.ControllerContactLocal;
            var previous=SafeInstanceId(support.SecondaryHandRoot);
            support.SecondaryHandRoot=root;
            support.SecondaryHandContactLocal=root.InverseTransformPoint(physical);
            support.SecondaryHandInVisual=Quaternion.Inverse(support.Visual.rotation)*root.rotation;
            support.SecondaryHandInController=Quaternion.Inverse(anchor.rotation)*root.rotation;
            support.SecondaryHandInPrimaryController=Quaternion.Inverse(primary.rotation)*root.rotation;
            // AcquiredContactLocal, controller contact references, primary pose,
            // Gear, input ownership and weapon transform deliberately stay intact.
            LoggerInstance.Msg($"P5-SUPPORT hand-generation-rebind frame={Time.frameCount} nativeOwner={SafeInstanceId(support.Primary.NativeEquippedItem)} supportRight={support.SupportHand.Right} oldRoot={previous} newRoot={SafeInstanceId(root)} sameSupportContact=True actualGripHeld={(support.SupportHand.Right?_rightGripButton:_leftGripButton).Held} automatic={support.Automatic} reacquire=False");
            return true;
        }catch(Exception e){
            if(!_p5SupportHandGenerationFaultLogged){_p5SupportHandGenerationFaultLogged=true;LoggerInstance.Warning($"P5-SUPPORT hand-generation visual bind unavailable: {e.GetType().Name}:{e.Message}");}
            return false;
        }
    }
}
