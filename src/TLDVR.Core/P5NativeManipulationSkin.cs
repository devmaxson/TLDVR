using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private enum P5NativeManipulationKind{None,Cartridge,SpentCasing,Extractor,ExtractorApproach}
    private static string P5NativeManipulationName(P5NativeManipulationKind kind)=>kind switch{P5NativeManipulationKind.Cartridge=>"Cartridge",P5NativeManipulationKind.SpentCasing=>"SpentCasing",P5NativeManipulationKind.Extractor=>"Extractor",P5NativeManipulationKind.ExtractorApproach=>"ExtractorApproach",_=>null};
    private P5NativeManipulationKind P5NativeManipulationRole(PhysicalHandGrabState hand)
    {
        if(hand==null)return P5NativeManipulationKind.None;
        var s=_p5ManualReload;
        if(s?.Type==GunType.Revolver&&s.ExtractorHand==hand&&!_p5ManualTrackingRelease.Contains(hand)
            &&hand.HeldItem==null&&hand.NativeEquippedItem==null&&IsP5SupportedGunHand(s.Primary)
            &&s.Root==s.Primary.NativeWeaponTransform)return P5NativeManipulationKind.Extractor;
        // The rod is pressed with an extended native index (or the native
        // joined mitten fingers), not the trigger-curled gripping fist. Prepare
        // that existing curve before contact; actual ownership still requires
        // unchanged Grip+fresh Trigger and real12mm/2sample/6mm surface contact.
        var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        var rod=s?.ExtractorContact;
        if(_calibrationHand==null&&!_p5WristCalibrationActive&&hand.HeldItem==null&&hand.NativeEquippedItem==null
            &&s?.Type==GunType.Revolver&&s.Amount>=.96f&&s.Manipulator!=hand
            &&!_p5ManualTrackingRelease.Contains(hand)&&IsP5SupportedGunHand(s.Primary)&&s.Root==s.Primary.NativeWeaponTransform
            &&(hand.Right?_rightControllerTracked:_leftControllerTracked)
            &&(hand.Right?_rightGripButton:_leftGripButton).Held
            &&!(_p5RifleSupport?.Held==true&&_p5RifleSupport.SupportHand==hand)
            &&anchor!=null&&rod?.Visual!=null&&rod.ContactIndex!=null){
            var point=rod.Visual.InverseTransformPoint(anchor.position);float scale=rod.Visual.lossyScale.x;
            if(scale>0&&rod.ContactIndex.WithinBounds(new System.Numerics.Vector3(point.x,point.y,point.z),.22f/scale))
                return P5NativeManipulationKind.ExtractorApproach;
        }
        var gear=hand.HeldItem;
        if(gear==null||gear.m_InPlayerInventory||hand.NativeEquippedItem!=null)return P5NativeManipulationKind.None;
        if(IsP5SingleLiveAmmo(gear))return P5NativeManipulationKind.Cartridge;
        if(gear.m_AmmoCasingItem!=null&&gear.m_AmmoCasingItem.m_AmmoForGunType is GunType.Rifle or GunType.Revolver or GunType.FlareGun)
            return P5NativeManipulationKind.SpentCasing;
        return P5NativeManipulationKind.None;
    }
    private bool P5RetainTrackedNativeMechanicalHand(PhysicalHandGrabState hand)
    {
        if(hand==null||_calibrationHand!=null||_p5WristCalibrationActive)return false;
        if(!TryP5NativeMechanicalOwner(hand,out _)&&P5NativeManipulationRole(hand)!=P5NativeManipulationKind.Extractor)return false;
        // The existing player-hands stage already reprojected this exact input
        // sample through the final XR camera. Native anatomy is wrist-relative.
        // A second part-relative root writer rotates the whole wrist away from
        // that actual controller (proved90deg/179.687mm on the cylinder).
        // Legacy, calibration and optional-fault paths retain their old writer.
        for(int i=0;i<_motionHandVisuals.Count;i++){
            var visual=_motionHandVisuals[i];var skin=visual.Articulated;
            if(visual.Right!=hand.Right||visual.HandObject?.activeInHierarchy!=true||!visual.ArticulatedActive||skin==null||skin.Faulted)continue;
            return skin.AuthoredFrame==Time.frameCount||skin.NativeManipulationFrame==Time.frameCount;
        }
        return false;
    }
    private bool CanP5NativeCartridgeTemplate(MotionHandVisual visual,float thumb)
        =>visual?.SkinSource!=null&&_calibrationHand==null&&!_p5WristCalibrationActive&&thumb>=0
            &&!visual.SkinSource.ManipulationTemplateFaulted
            &&(visual.Articulated!=null?!visual.Articulated.Faulted:!visual.ArticulatedAttempted);
    private bool TryP5NativeManipulationTemplate(MotionHandVisual visual,float grip,float index,float thumb,out Vector3[] points)
    {
        points=null;var source=visual?.SkinSource;if(source==null||source.ManipulationTemplateFaulted)return false;
        try{
            if(!visual.ArticulatedAttempted){visual.ArticulatedAttempted=true;visual.Articulated=BuildP5ArticulatedHandSkin(visual);}
            var skin=visual.Articulated;if(skin==null||skin.Faulted)throw new InvalidOperationException("Qualified original weighted hand unavailable");
            Vector3[] Evaluate(float fist,float trigger,float thumbValue){
                var nodes=new Matrix4x4[source.Nodes.Length];
                for(int i=0;i<nodes.Length;i++){
                    var n=source.Nodes[i];var rotation=n.Rotation;Quaternion delta;float value=0;
                    bool posed=TryGetHandPoseRotation(n.Name,MotionHandPoseKind.Thumb,visual.NativeJoinedFingers,out delta);
                    if(posed)value=thumbValue;
                    else if((posed=TryGetHandPoseRotation(n.Name,MotionHandPoseKind.Index,visual.NativeJoinedFingers,out delta)))value=trigger;
                    else if((posed=TryGetHandPoseRotation(n.Name,MotionHandPoseKind.Fist,visual.NativeJoinedFingers,out delta)))value=fist;
                    if(posed)rotation*=Quaternion.Slerp(Quaternion.identity,delta,Mathf.Clamp01(value));
                    var local=Matrix4x4.TRS(n.Position,rotation,n.Scale);
                    if(n.Parent>=i)throw new InvalidOperationException("Original hand parent order invalid");
                    nodes[i]=n.Parent<0?local:nodes[n.Parent]*local;
                }
                var normalize=Matrix4x4.TRS(source.InverseHandRotation*(-source.GeometryCentre)*source.GeometryScale,source.InverseHandRotation,Vector3.one*source.GeometryScale);
                var matrices=new Matrix4x4[source.Palette.Length];
                for(int b=0;b<matrices.Length;b++)matrices[b]=normalize*nodes[source.Palette[b]]*skin.Bind[b];
                var result=new Vector3[skin.Rest.Length];
                for(int v=0;v<skin.NativeCount;v++){
                    if(!source.Kept[v])continue;var ww=skin.Weights[v];var p=skin.Rest[v];
                    result[v]=matrices[ww.boneIndex0].MultiplyPoint3x4(p)*ww.weight0+matrices[ww.boneIndex1].MultiplyPoint3x4(p)*ww.weight1
                        +matrices[ww.boneIndex2].MultiplyPoint3x4(p)*ww.weight2+matrices[ww.boneIndex3].MultiplyPoint3x4(p)*ww.weight3;
                }
                if(skin.CapBones.Length>0){var centre=Vector3.zero;
                    for(int i=0;i<skin.CapRing.Length;i++){result[skin.NativeCount+i]=result[skin.CapRing[i]];centre+=result[skin.CapRing[i]];}
                    result[^1] = centre / skin.CapRing.Length;
                    var closure = visual.WristClosure;
                    if (closure.RoundedBareRadius > 0f)
                        WriteRoundedWristCap(result, skin.NativeCount, skin.CapRing.Length, closure.RoundedBareRadius, closure.Normal);
                    else
                        result[^1] += visual.OpenVertices[^1] - closure.Centre;
                }
                return result;
            }
            if(!source.ManipulationNeutralValidated){
                var neutral=Evaluate(0,0,0);float error=0;
                for(int i=0;i<neutral.Length;i++)if(i>=skin.NativeCount||source.Kept[i])error=Mathf.Max(error,(neutral[i]-visual.OpenVertices[i]).magnitude);
                if(error>1e-5f)throw new InvalidOperationException($"Native template neutral correspondence differs {error:R}m");
                source.ManipulationNeutralValidated=true;
            }
            points=Evaluate(grip,index,thumb);return true;
        }catch(Exception e){source.ManipulationTemplateFaulted=true;
            try{LoggerInstance.Warning($"P5-CARTRIDGE-PAD original legacy template retained: {e.GetType().Name}:{e.Message}");}catch{}
            return false;
        }
    }
}
