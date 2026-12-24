using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Source: exact installed BODY sections and original weighted native skin.
    // Closed-form link tangents, not an angle grid or a vertex deformation.
    // The independent trigger Index and every root/weapon/calibration stay intact.
    private static readonly (string Bone,float Degrees,bool Thumb)[] P5RifleRightBareTangencies={
        ("Right_HandMiddle1",-8.933138f,false),
        ("Right_HandMiddle2",-23.703869f,false),
        ("Right_HandMiddle3",-16.402961f,false),
        ("Right_HandRing1",-6.406241f,false),
        ("Right_HandRing2",-24.530638f,false),
        ("Right_HandRing3",-16.779005f,false),
        ("Right_HandPinky1",-30.203460f,false),
        ("Right_HandPinky2",0f,false),
        ("Right_HandPinky3",-25.209163f,false),
        ("RightThumbCarpal",14.131436f,true),
        ("Right_HandThumb2",0f,true),
        ("Right_HandThumb3",16.289265f,true)
    };
    private void ApplyP5NativePrimaryGripTangency(MotionHandVisual visual,P5ArticulatedHandSkin skin,P5AuthoredGunPose pose,bool primary)
    {
        skin.NativePrimaryGripAdaptation=null;skin.NativePrimaryGripAdaptationFrame=-1;
        if(!primary||!visual.Right||!visual.IsBareHand||visual.SkinSource==null
            ||pose.Clip!="FPH_HuntingRifle_Aim_Loop"
            ||_rightPhysicalGrab.NativeEquippedItem?.name!="GEAR_Rifle")return;
        bool male=skin.NativeCount==3732
            &&visual.SkinSource.NeutralAsset?.EndsWith("/FPH_BareHands_M.prefab",StringComparison.OrdinalIgnoreCase)==true
            &&Mathf.Abs(visual.SkinSource.GeometryScale-1.0748768f)<=1e-5f;
        // Actual native375 Bare_F control and original engine/prefab replay.
        // The EXACT same12 qualified Bare hinges pass required Index controls;
        // no garment, angle, length, root, scale or calibration adaptation.
        bool female=skin.NativeCount==3744
            &&visual.SkinSource.NeutralAsset?.EndsWith("/FPH_BareHands_F.prefab",StringComparison.OrdinalIgnoreCase)==true
            &&Mathf.Abs(visual.SkinSource.GeometryScale-1.1165404f)<=1e-5f;
        if(!male&&!female)return;
        var size=pose.Visual.lossyScale;
        if(Mathf.Abs(size.x-1.2851064f)>1e-5f||Mathf.Abs(size.y-1.2851064f)>1e-5f||Mathf.Abs(size.z-1.2851064f)>1e-5f)return;
        if(skin.RifleRightBareTangencyNodes==null){
            // Validate all bindings before any pose change. Optional unsupported
            // anatomy retains the complete prior authored pose, never half a hand.
            var indices=new int[P5RifleRightBareTangencies.Length];bool valid=true;
            for(int i=0;i<indices.Length;i++)if(!skin.AuthoredNames.TryGetValue(P5RifleRightBareTangencies[i].Bone,out indices[i])){valid=false;break;}
            skin.RifleRightBareTangencyNodes=valid?indices:Array.Empty<int>();
            try{LoggerInstance.Msg($"P5-NATIVE-GRASP tangent-bind right=True bare=True rifle=True nodes={skin.RifleRightBareTangencyNodes.Length} originalRootAndLengths=True calibrationUnchanged=True");}catch{}
        }
        if(skin.RifleRightBareTangencyNodes.Length!=P5RifleRightBareTangencies.Length)return;
        // Called only AFTER the complete original world-bone pose is restored.
        // Parent-to-child local hinge deltas therefore never accumulate.
        for(int i=0;i<P5RifleRightBareTangencies.Length;i++){
            var change=P5RifleRightBareTangencies[i];if(change.Degrees==0)continue;
            var node=skin.Nodes[skin.RifleRightBareTangencyNodes[i]];
            node.localRotation*=Quaternion.AngleAxis(change.Degrees,change.Thumb?Vector3.up:Vector3.forward);
        }
        skin.NativePrimaryGripAdaptation=female?"RifleRightFemaleBare-NativeLinkTangency371":"RifleRightBare-NativeLinkTangency366";
        skin.NativePrimaryGripAdaptationFrame=Time.frameCount;
    }
}
