using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // The physical owner/action disambiguates native pre-reach and post-release
    // plateaus. Native elapsed time never drives a controller or mechanism.
    private static void P5OriginalMechanicalClips(GunType type,bool closing,out string hand,out string gun,out float length)
    {
        if(type==GunType.Rifle){hand=closing?"FPH_HuntingRifle_Reload_Single_CloseBolt":"FPH_HuntingRifle_Reload_Cartridge_CloseBolt_";
            gun=closing?"HuntingRifle_Reload_Single_Loaded_CloseBolt":"HuntingRifle_Reload_Single_OpenBolt";length=closing?2.5000010f:1.7666668f;return;}
        if(type==GunType.Revolver){hand=closing?"FPH_Revolver_Reload_Close":"FPH_Revolver_Reload_Open";
            gun=closing?"Revolver_Reload_Close6":"FPH_Revolver_ReloadOpen";length=closing?1.6333337f:2.6666667f;return;}
        if(type==GunType.FlareGun){hand="FPH_FlareGun_Reload";gun="FlareGun_Reload";length=5.4f;return;}
        throw new InvalidOperationException("Inspected original firearm mechanical action required");
    }
    private static float P5NativeMechanicalSourceAmount(GunType type,Vector3 closedPosition,Quaternion closedRotation,Vector3 position,Quaternion rotation)
    {
        var delta=Quaternion.Inverse(closedRotation)*rotation;
        float component=type==GunType.FlareGun?delta.x:delta.z;
        float angle=2*Mathf.Atan2(component,delta.w);angle=Mathf.Repeat(angle+Mathf.PI,2*Mathf.PI)-Mathf.PI;
        float full=type==GunType.Rifle?2*Mathf.Atan2(.537299633f,.843391418f):type==GunType.Revolver?Mathf.PI*.5f:58.94599914f*Mathf.Deg2Rad;
        float rotationAmount=Mathf.Clamp01(angle/full);
        return type==GunType.Rifle?.4f*rotationAmount+.6f*Mathf.Clamp01((closedPosition.z-position.z)/.120000005f):rotationAmount;
    }
    private static P5AuthoredGunPose PrepareP5NativeMechanicalStroke(P5AuthoredGunPose[] all,bool closing,GunType type)
    {
        int full=closing?Array.FindIndex(all,p=>p.MechanicalAmount>=.96f):-1;
        if(closing&&full<0)throw new InvalidOperationException("Original full-open native action stage unavailable");
        int active=closing?Array.FindIndex(all,Math.Min(full+1,all.Length-1),p=>p.MechanicalAmount<.96f)
            :Array.FindIndex(all,p=>p.MechanicalAmount>.04f);
        if(active<1)throw new InvalidOperationException("Original acquired mechanical stroke entry unavailable");
        int start=active-1,end=Array.FindIndex(all,start,p=>closing?p.MechanicalAmount<=.04f:p.MechanicalAmount>=.96f);
        if(end<=start)throw new InvalidOperationException("Original retained mechanical stroke completion unavailable");
        if(type!=GunType.Rifle){
            // A native Revolver closing clip contains an earlier partial run,
            // a real reversal, then the terminal hand-push. Preserve that
            // evidence; use its distinct terminal monotonic action stage.
            // No discarded reversal, relaxed threshold, pose score or clock.
            int terminal=start;
            for(int i=start+1;i<=end;i++)if((all[i].MechanicalAmount-all[i-1].MechanicalAmount)*(closing?-1:1)<-.00001f)terminal=i;
            start=terminal;
        }
        var frames=all.Skip(start).Take(end-start+1).ToArray();
        if(frames.Length<2)throw new InvalidOperationException("Native terminal mechanical action needs two source samples");
        for(int i=1;i<frames.Length;i++)if((frames[i].MechanicalAmount-frames[i-1].MechanicalAmount)*(closing?-1:1)<-.00001f)
            throw new InvalidOperationException("Original retained mechanical stroke is not monotonic");
        if(type!=GunType.Rifle){
            // Normalize anatomy over this original hand-action stage. Actual
            // native component angles/travel and controller input never change.
            float lo=Mathf.Min(frames[0].MechanicalAmount,frames[^1].MechanicalAmount),hi=Mathf.Max(frames[0].MechanicalAmount,frames[^1].MechanicalAmount);
            if(hi-lo<.00001f)throw new InvalidOperationException("Native hand-action mechanical span unavailable");
            foreach(var p in frames)p.MechanicalAmount=(p.MechanicalAmount-lo)/(hi-lo);
        }
        // An acquired VR grip has already completed the native reach. Keep an
        // original complete contact pose rigidly attached to the moving part.
        // Opening uses the first full-open authored contact, before withdrawal;
        // closing retains the entry of its original terminal pushing action.
        int graspIndex=closing?0:frames.Length-1;var f=frames[graspIndex];
        var closed=closing?all[^1].MechanicalPartToGun:all[0].MechanicalPartToGun;
        var registration=closed*f.MechanicalPartToGun.inverse;
        var rotation=Quaternion.LookRotation(registration.MultiplyVector(Vector3.forward),registration.MultiplyVector(Vector3.up));
        var copied=new Dictionary<string,P5AuthoredGunPose.Bone>(StringComparer.Ordinal);
        foreach(var pair in f.Bones)copied.Add(pair.Key,new P5AuthoredGunPose.Bone{
            Position=registration.MultiplyPoint3x4(pair.Value.Position),Rotation=rotation*pair.Value.Rotation});
        return new P5AuthoredGunPose{Visual=f.Visual,Clip=f.Clip,WeaponClip=f.WeaponClip,ReleaseClip="Original acquired part-relative contact; native reach/withdrawal excluded while held",
            Bones=copied,RigScale=f.RigScale,MechanicalPartRelative=true,MechanicalGraspIndex=graspIndex,
            MechanicalPartToGun=f.MechanicalPartToGun,MechanicalClosedPartToGun=closed,MechanicalRegistration=registration,
            LocalRotations=f.LocalRotations,RightWrist=registration.MultiplyPoint3x4(f.RightWrist),LeftWrist=registration.MultiplyPoint3x4(f.LeftWrist),
            RightPalm=registration.MultiplyPoint3x4(f.RightPalm),LeftPalm=registration.MultiplyPoint3x4(f.LeftPalm),
            RightWristRotation=rotation*f.RightWristRotation,LeftWristRotation=rotation*f.LeftWristRotation,
            MirrorNormal=f.MirrorNormal,MirrorPoint=f.MirrorPoint,SourceNormalizedTime=f.SourceNormalizedTime,
            MechanicalAmount=f.MechanicalAmount,MechanicalClosing=closing,MechanicalRightSource=f.MechanicalRightSource,MechanicalFrames=frames};
    }
    private static void SelectP5NativeMechanicalStroke(P5AuthoredGunPose pose,float amount)
    {
        if(!pose.MechanicalPartRelative||pose.MechanicalFrames==null||pose.MechanicalFrames.Length<2)
            throw new InvalidOperationException("Original acquired mechanical part contact required");
        // Physical input still owns the actual mechanism. No clock, pose solver,
        // finger fitting or independent controller-relative hand writer.
        pose.MechanicalAmount=Mathf.Clamp01(amount);
    }

    private bool TryP5NativeMechanicalOwner(PhysicalHandGrabState hand,out PhysicalHandGrabState primary)
    {
        primary=null;var s=_p5ManualReload;
        if(hand==null||s==null||!s.NativeMechanicalPoseKnown||s.Manipulator!=hand||s.ExtractorHand==hand
            ||_p5ManualTrackingRelease.Contains(hand)||hand.HeldItem!=null||hand.NativeEquippedItem!=null
            ||!IsP5SupportedGunHand(s.Primary)||s.Root!=s.Primary.NativeWeaponTransform)return false;
        primary=s.Primary;return true;
    }
}
