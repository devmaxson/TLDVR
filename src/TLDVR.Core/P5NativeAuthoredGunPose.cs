using System.Runtime.InteropServices;
using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // The existing generic controller pose channel is attenuated before its
    //14Hz easing. Native authored endpoints require that channel's full range.
    private const float P5MaximumTriggerPose=0.62f;
    private static bool IsP5OriginalMatchWeapon(PhysicalHandGrabState hand) =>
        hand?.NativeEquippedItem is { } gear && gear && gear.m_FireStarterItem != null
        && gear.name is ("GEAR_WoodMatches" or "GEAR_PackMatches")
        && hand.NativeWeapon?.m_Renderable?.name == "FPHand_Matches_Rig";

    private static bool IsP5OriginalShortwaveHand(PhysicalHandGrabState hand) =>
        hand?.NativeEquippedItem is { } gear && gear && gear.name == "GEAR_HandheldShortwave"
        && gear.m_HandheldShortwaveItem != null && hand.NativeWeapon?.name == "FPH_HandheldShortwave(Clone)"
        && hand.NativeVisualBound && !hand.NativeReleasePending
        && GameManager.GetPlayerManagerComponent()?.m_ItemInHands == gear;

    private static bool IsP5OriginalUtilityHand(PhysicalHandGrabState hand) =>
        IsP5OriginalLightHand(hand) || IsP5OriginalShortwaveHand(hand) || IsP5OriginalCameraHand(hand);

    private static bool IsP5OriginalCameraHand(PhysicalHandGrabState hand) =>
#if !WINTERMUTE
        hand?.NativeEquippedItem is { } gear && gear && gear.name == "GEAR_Camera" && gear.m_GunItem?.m_GunType == GunType.Camera
        && hand.NativeWeapon?.name == "Cine_Camera(Clone)" && hand.NativeWeapon.m_Renderable?.name == "Cine_Camera:GAME_DATA"
        && hand.NativeVisualBound && !hand.NativeReleasePending
        && GameManager.GetPlayerManagerComponent()?.m_ItemInHands == gear;
#else
        false; // No camera item in the original campaign.
#endif

    private static bool IsP5OriginalLightHand(PhysicalHandGrabState h)
    {
        var gear=h?.NativeEquippedItem;
        return gear!=null&&((gear.m_FlareItem!=null&&gear.name=="GEAR_FlareA")
            ||(gear.m_TorchItem!=null&&gear.name=="GEAR_Torch")||IsP5OriginalMatchWeapon(h))&&h.NativeVisualBound
            &&!h.NativeReleasePending&&GameManager.GetPlayerManagerComponent()?.m_ItemInHands==gear;
    }
    private bool HasP5CustomGunHandPose(PhysicalHandGrabState hand)
    {
        if(!IsP5SupportedGunHand(hand)&&!IsP5OriginalUtilityHand(hand))return false;
        var pose=GetGripCalibrationPose(hand.NativeEquippedItem,hand.Right,create:false,hand.NativeAlternateGripTarget);
        // Exact stored corrections, not a new tolerance or pose configuration.
        // Authored FPS anatomy cannot consume these legacy hand-pose controls.
        // Keep the already established calibrated renderer/placement together.
        return pose!=null&&(pose.HandEuler.sqrMagnitude>0f||pose.HandClosure!=0f||pose.HandThumb!=0f);
    }
    // Item calibration still edits the controller-to-weapon transform. Keep
    // the complete original weapon-and-hand assembly during that operation.
    // Explicit legacy HandPose controls and wrist calibration retain their path.
    private bool P5OriginalGunItemCalibration(PhysicalHandGrabState hand)
        =>_gripCalibrationMode==GripCalibrationMode.Item&&(IsP5SupportedGunHand(hand)||IsP5OriginalUtilityHand(hand))&&!HasP5CustomGunHandPose(hand);
    private sealed class P5AuthoredGunPose
    {
        public sealed class Bone{public Vector3 Position;public Quaternion Rotation;}
        public Transform Visual;
        public string Clip,WeaponClip,ReleaseClip;
        public Dictionary<string,Quaternion> LocalRotations;
        public Dictionary<string,Quaternion> ReleasedIndexRotations;
        public Dictionary<string,string> ReleasedIndexParents;
        public Dictionary<string,Bone> Bones;
        public Vector3 RightWrist,RightPalm,LeftWrist,LeftPalm;
        public Quaternion RightWristRotation,LeftWristRotation;
        public Vector3 MirrorNormal,MirrorPoint;
        public float RigScale;
        public Transform Attachment;
        public bool MechanicalPartRelative;
        public Matrix4x4 MechanicalPartToGun,MechanicalClosedPartToGun,MechanicalRegistration;
        public int MechanicalGraspIndex=-1;
        public bool Faulted;
        public float SourceNormalizedTime,MechanicalAmount;public bool MechanicalClosing,MechanicalRightSource;
        public P5AuthoredGunPose[] MechanicalFrames;
        public int AlignmentFrame=-1;
    }
    private readonly Dictionary<bool,P5AuthoredGunPose> _p5AuthoredGunPoses=new();
    private readonly Dictionary<bool,P5AuthoredGunPose> _p5AuthoredFlareCartridgePoses=new();
    private readonly Dictionary<(bool Right,bool Closing),P5AuthoredGunPose> _p5AuthoredMechanicalPoses=new();

    private Animator _p5OriginalFlarePrefabOwner;
    private FirstPersonWeapon _p5OriginalFlarePrefab;
    private bool _p5OriginalFlarePrefabAttempted;
    private FirstPersonWeapon P5OriginalFlareCartridgePrefab()
    {
        var player=GameManager.GetPlayerAnimationComponent()?.m_Animator;
        if(player==null)return null;
        if(_p5OriginalFlarePrefabOwner!=player){
            _p5OriginalFlarePrefabOwner=player;_p5OriginalFlarePrefab=null;_p5OriginalFlarePrefabAttempted=false;
        }
        if(_p5OriginalFlarePrefabAttempted)return _p5OriginalFlarePrefab;
        _p5OriginalFlarePrefabAttempted=true;
        //493 proves this exact original owner/prefab is present before any
        // firearm equip. Read one bounded player hierarchy per native player,
        // never a global scan or per-frame reflection/native gear spawn.
        var root=player.transform;
        for(int n=0;root.parent!=null&&root.name!="CHARACTER_FPSPlayer"&&n<8;n++)root=root.parent;
        if(root.name!="CHARACTER_FPSPlayer")return null;
        var owners=root.GetComponentsInChildren<vp_FPSWeapon>(true);
        if(owners.Length>64)return null;
        FirstPersonWeapon found=null;
        foreach(var owner in owners){
            if(owner.name!="FlareGun")continue;
            var prefab=owner.m_FirstPersonWeaponRightHandPrefab;
            if(prefab==null||prefab.name!="FPH_FlareGun"||prefab.scene.IsValid())continue;
            var weapons=prefab.GetComponentsInChildren<FirstPersonWeapon>(true);
            if(weapons.Length!=1||weapons[0].m_Animator==null||weapons[0].m_Renderable==null||found!=null)return null;
            found=weapons[0];
        }
        _p5OriginalFlarePrefab=found;return found;
    }

    // Unity6000.0.60f1's generated struct wrappers incorrectly cast the graph
    // to Il2CppObjectBase. These exact registered icalls and signatures were
    // qualified on owned graphs in343B-E. No RVA or live Animator mutation.
    private static class P5OwnedPoseGraph
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Action(ref PlayableGraph graph);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Mode(ref PlayableGraph graph,DirectorUpdateMode mode);
        static readonly Action PlayNative=IL2CPP.ResolveICall<Action>("UnityEngine.Playables.PlayableGraph::Play");
        static readonly Action DestroyNative=IL2CPP.ResolveICall<Action>("UnityEngine.Playables.PlayableGraph::Destroy");
        static readonly Mode ModeNative=IL2CPP.ResolveICall<Mode>("UnityEngine.Playables.PlayableGraph::SetTimeUpdateMode");
        internal static void Play(ref PlayableGraph graph){ModeNative(ref graph,DirectorUpdateMode.Manual);PlayNative(ref graph);}
        internal static void Destroy(ref PlayableGraph graph)=>DestroyNative(ref graph);
    }
    private RuntimeAnimatorController warmPaperController;
    private AnimationClip warmPaperClip;
    private void PreparePaperClip()
    {
        var controller=GameManager.GetPlayerAnimationComponent()?.m_Animator?.runtimeAnimatorController;
        if(!controller || (warmPaperClip && warmPaperController==controller))return;
        var clips=controller.animationClips.Where(c=>c && c.name=="FPH_LightSource_Match_Lit_Idle" &&
                Mathf.Abs(c.length-2.4f)<.00001f)
            .GroupBy(c=>c.GetInstanceID()).Select(g=>g.First()).ToArray();
        if(clips.Length!=1 || clips[0].humanMotion)return;
        warmPaperController=controller;
        warmPaperClip=clips[0];
    }
    private P5AuthoredGunPose GetP5AuthoredGunPose(PhysicalHandGrabState hand,bool mechanicalGrip=false,bool mechanicalClosing=false,GearItem cartridge=null,FirstPersonWeapon cartridgeSource=null)
    {
        bool originalLight=IsP5OriginalLightHand(hand);
        bool shortwave=IsP5OriginalShortwaveHand(hand);
        bool camera=IsP5OriginalCameraHand(hand);
        bool stone=StonePoseOwner(hand);
        bool originalUtility=originalLight||shortwave||camera||stone;
        bool torch=originalLight&&hand.NativeEquippedItem.m_TorchItem!=null;
        bool match=originalLight&&IsP5OriginalMatchWeapon(hand);
        bool lightBurning=originalLight&&!match&&(torch?hand.NativeEquippedItem.m_TorchItem.IsBurning():hand.NativeEquippedItem.m_FlareItem.IsBurning());
        // The native inventory visualization is the single match. Its original
        // held pinch comes from the inspected paired Match idle. Ignition and
        // the independently grabbable closed boxes keep their existing paths.
        string utilityClip=stone?StoneAimClip:camera?"FPH_Camera_Idle":shortwave?"FPH_Radio_Idle":match?"FPH_LightSource_Match_Lit_Idle":originalLight
            ?(lightBurning?"FPH_LightSource_Generic_Lit_Idle":"FPH_LightSource_Generic_Unlit_Idle"):null;
        if(originalUtility&&(mechanicalGrip||cartridge!=null))return null;
        bool cartridgeGrip=cartridge!=null;
        bool prefabCartridge=cartridgeGrip&&cartridgeSource!=null;
        if(hand==null||!prefabCartridge&&((!HasVisualGun(hand)&&!originalUtility)||hand.NativeWeaponTransform==null))return null;
        var target=cartridgeGrip?cartridge.transform:hand.NativeWeaponTransform;
        var found=cartridgeGrip?_p5AuthoredFlareCartridgePoses.TryGetValue(hand.Right,out var old)
            :mechanicalGrip?_p5AuthoredMechanicalPoses.TryGetValue((hand.Right,mechanicalClosing),out old)
            :_p5AuthoredGunPoses.TryGetValue(hand.Right,out old);
        if(found&&old.Visual==target&&(!originalUtility||old.Clip==utilityClip))return old.Faulted?null:old;
        void Cache(P5AuthoredGunPose p){if(cartridgeGrip)_p5AuthoredFlareCartridgePoses[hand.Right]=p;else if(mechanicalGrip)_p5AuthoredMechanicalPoses[(hand.Right,mechanicalClosing)]=p;else _p5AuthoredGunPoses[hand.Right]=p;}
        var result=new P5AuthoredGunPose{Visual=target,Clip=utilityClip,Faulted=true};Cache(result);
        GameObject holder=null;PlayableGraph graph=default;
        try{
            var player=GameManager.GetPlayerAnimationComponent()?.m_Animator;
            var originalWeapon=prefabCartridge?cartridgeSource:hand.NativeWeapon;
            var weapon=originalWeapon?.m_Animator;
            if(player?.avatar==null||player.runtimeAnimatorController==null
                || !stone && !shortwave && (weapon?.avatar==null||weapon.runtimeAnimatorController==null))
                throw new InvalidOperationException("Original player/weapon Animator references unavailable");
            GunType? type=originalUtility?null:prefabCartridge?GunType.FlareGun:hand.NativeEquippedItem.m_GunItem.m_GunType;
            if(cartridgeGrip&&(type!=GunType.FlareGun||cartridge.m_AmmoItem?.m_AmmoForGunType!=GunType.FlareGun))
                throw new InvalidOperationException("Original Flare cartridge source context required");
            string mechanicalClip=null,mechanicalGunClip=null;float mechanicalLength=-1;
            if(mechanicalGrip)P5OriginalMechanicalClips(type.Value,mechanicalClosing,out mechanicalClip,out mechanicalGunClip,out mechanicalLength);
            string clip=originalUtility?utilityClip:mechanicalGrip?mechanicalClip:type==GunType.Rifle?"FPH_HuntingRifle_Aim_Loop":type==GunType.Revolver?"FPH_Revolver_AimLoop":"FPH_FlareGun_AimLoop";
            string gunClip=camera?"Camera_Idle":match?"@FPPROP_Matches_Lit_Idle":originalLight?(torch?"FPH_Torch_Idle":lightBurning?"FPHands_CapOff_Idle":"FPHand_Idle"):mechanicalGrip?mechanicalGunClip:type==GunType.Rifle?"HuntingRifle_Idle":type==GunType.Revolver?"Revolver_Idle":"FlareGun_Idle_Loaded";
            int variantRevolverVertices = type == GunType.Revolver ? hand.NativeEquippedItem.name switch
            {
                "GEAR_RevolverFancy" => 1971,
                "GEAR_RevolverGreen" => 2392,
                "GEAR_RevolverStubNosed" => 2461,
                _ => 0,
            } : 0;
            string bodyName = camera ? "OBJ_Camera_LOD0" : match ? "WoodenMatchMesh"
                : originalLight ? (torch ? "TorchMesh" : "UncappedFlareMesh")
                : type switch
                {
                    GunType.Rifle => "mesh_rifle",
                    GunType.Revolver => variantRevolverVertices > 0 ? "body" : "FPH_Revolver_44Mag:revolver44mag_body_geo",
                    _ => "mesh_Body",
                };
            string joint=camera?"Cine_Camera:COG_int":match?"MatchStick_handle":originalLight?(torch?"origin":"Flare_Joint"):type==GunType.Rifle?"body":type==GunType.Revolver?"handle_joint":"FPH_FlareGun_Handle";
            AnimationClip Exact(Animator a,string name,float expectedLength=-1){
                var matches=a.runtimeAnimatorController.animationClips.Where(c=>c!=null&&c.name==name&&(expectedLength<0||Mathf.Abs(c.length-expectedLength)<0.00001f))
                    .GroupBy(c=>c.GetInstanceID()).Select(g=>g.First()).ToArray();
                if(matches.Length!=1||matches[0].humanMotion||matches[0].length<=0)throw new InvalidOperationException("Unique inspected original clip required: "+name);
                return matches[0];
            }
            // The native controller contains homonymous reload clips. Match the
            // original name AND measured length, as qualified by source helper45.
            if(cartridgeGrip){clip="FPH_FlareGun_Reload";gunClip="FlareGun_Reload";}
            var handClip=match && _woodMatch?.Paper==true && warmPaperClip &&
                player.runtimeAnimatorController==warmPaperController && warmPaperClip.name==clip
                ? warmPaperClip : Exact(player,clip,stone?2.5f:camera?1.6666667f:shortwave?7.7333336f:match?2.4f:originalLight?6.3333335f:cartridgeGrip?5.4f:mechanicalGrip?mechanicalLength:-1);
            var originalGunClip=stone||shortwave?null:Exact(weapon,gunClip,camera?1.6666667f:-1f);
            Transform body,bodySource=null;
            Matrix4x4 liveBodyToDetached;
            if (stone)
            {
                if(hand.NativeSourceProp?.name!="right_prop_point" || originalWeapon?.name!="FPH_Stone(Clone)")
                    throw new InvalidOperationException("Stone prop unavailable");
                body=hand.NativeSourceProp;
                liveBodyToDetached=Matrix4x4.identity;
                gunClip=null;
            }
            else if (shortwave)
            {
                // BindNativeReceiver reparents the actual radio branches into
                // a root initialized at this exact original native prop point.
                // Its needle and antenna stay live without a prop Animator.
                var bodyParts = target.GetComponentsInChildren<MeshFilter>(true).Where(filter =>
                    filter.sharedMesh?.name == "shortwave_handheld_body_geo" && filter.sharedMesh.vertexCount == 1667).ToArray();
                if (weapon != null || bodyParts.Length != 1 || hand.NativeSourceProp == null)
                    throw new InvalidOperationException("Exact native static receiver body and source attachment required");
                body = hand.NativeSourceProp;
                liveBodyToDetached = Matrix4x4.identity;
                gunClip = null;
            }
            else
            {
                var bodies=originalWeapon.m_Renderable.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s=>s.name==bodyName).ToArray();
                if(bodies.Length!=1)throw new InvalidOperationException("Unique original firearm body required");
                var source=bodies[0];bodySource=source.transform;var bones=source.bones.Where(b=>b!=null&&b.name==joint).ToArray();
                if(bones.Length!=1)throw new InvalidOperationException("Inspected original rigid body joint required");
                body=bones[0];
                // Preserve the exact detached-generation BakeMesh(false) space. All
                // three primary bodies are inspected OneBone skins; FlareGun body
                // uses palette entry2 (Handle), not an assumed palette entry0.
                var mesh=source.sharedMesh;
                if(mesh==null||mesh.skinWeightBufferLayout!=SkinWeights.OneBone)
                    throw new InvalidOperationException("Original rigid firearm body layout changed");
                if (variantRevolverVertices > 0 && mesh.vertexCount != variantRevolverVertices)
                    throw new InvalidOperationException("Inspected original variant revolver body required");
                if (match && (mesh.vertexCount != 57 || weapon.avatar.name != "FPHand_Matches_RigAvatar"
                    || weapon.runtimeAnimatorController.name != "FPH_Matches_controller"))
                    throw new InvalidOperationException("Inspected original Match mesh and animator required");
                if (camera && (mesh.vertexCount != 2336 || weapon.avatar.name != "Cine_CameraAvatar"
                    || weapon.runtimeAnimatorController.name != "FPH_Camera_Controller"))
                    throw new InvalidOperationException("Inspected original camera mesh and animator required");
                var scale=source.transform.lossyScale;
                if(Mathf.Max(scale.x,Mathf.Max(scale.y,scale.z))-Mathf.Min(scale.x,Mathf.Min(scale.y,scale.z))>1e-5f||scale.x<=0)
                    throw new InvalidOperationException("Original rigid firearm scale must be uniform");
                liveBodyToDetached=cartridgeGrip?Matrix4x4.identity:hand.NativeSourceProp.worldToLocalMatrix*source.transform.localToWorldMatrix
                    *Matrix4x4.Scale(Vector3.one*scale.x)*source.transform.worldToLocalMatrix*body.localToWorldMatrix;
            }
            holder=new GameObject("TLDVR-Owned-Original-Gun-Pose"){hideFlags=HideFlags.HideAndDontSave};holder.SetActive(false);
            var copies=new Dictionary<int,Transform>();var named=new Dictionary<string,List<Transform>>(StringComparer.Ordinal);
            Transform Copy(Transform original,Transform parent){
                if(copies.Count>=2048)throw new InvalidOperationException("Original pose graph exceeds inspected bound");
                var go=new GameObject(original.name){hideFlags=HideFlags.HideAndDontSave};var t=go.transform;t.SetParent(parent,false);
                t.SetLocalPositionAndRotation(original.localPosition,original.localRotation);t.localScale=original.localScale;
                copies.Add(original.GetInstanceID(),t);
                if(!named.TryGetValue(t.name,out var list))named.Add(t.name,list=new List<Transform>());list.Add(t);
                for(int i=0;i<original.childCount;i++)Copy(original.GetChild(i),t);
                return t;
            }
            var root=Copy(player.transform,holder.transform);root.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);root.localScale=Vector3.one;
            bool preview=(hand==_defenseHand || hand==sampleHand) && hand.NativeEquippedItem!=null;
            Transform previewFrame=null;
            if(preview)previewFrame=copies[hand.NativeSourceProp.GetInstanceID()];
            if(prefabCartridge){
                var point=GameManager.GetPlayerAnimationComponent().m_RightPropPoint?.transform;
                if(point==null||!copies.TryGetValue(point.GetInstanceID(),out var ownedPoint))
                    throw new InvalidOperationException("Original right prop-point source required");
                // Copy only original transforms under the original attachment;
                // no native prefab components, object activation or gameplay.
                Copy(cartridgeSource.transform,ownedPoint);
            }
            Animator Owned(Transform t,Avatar avatar){var a=t.gameObject.AddComponent<Animator>();a.avatar=avatar;a.fireEvents=false;
                a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;return a;}
            var pa=Owned(root,player.avatar);
            var ga=stone||shortwave?null:Owned(copies[weapon.transform.GetInstanceID()],weapon.avatar);
            holder.SetActive(true);pa.Rebind();ga?.Rebind();
            UnityEngine.Bindings.ManagedSpanWrapper empty=default;PlayableGraph.Create_Injected(ref empty,out graph);
            AnimationPlayableOutput Output(Animator a,AnimationClip c,out AnimationClipPlayable p){
                p=AnimationClipPlayable.Create(graph,c);p.SetApplyFootIK(false);p.SetApplyPlayableIK(false);p.SetSpeed(0);p.SetTime(0);
                PlayableOutputHandle handle=default;
                if(!AnimationPlayableGraphExtensions.InternalCreateAnimationOutput_Injected(ref graph,ref empty,out handle))throw new InvalidOperationException("Owned pose graph output unavailable");
                var output=new AnimationPlayableOutput(handle);output.SetTarget(a);output.SetSourcePlayable(p,0);
                return output;
            }
            var handOutput=Output(pa,handClip,out var handPlayable);
            AnimationClipPlayable gunPlayable=default;
            if (ga != null) Output(ga,originalGunClip,out gunPlayable);
            P5OwnedPoseGraph.Play(ref graph);graph.Evaluate(0);
            Transform NativeWrist(bool right){
                var animation=GameManager.GetPlayerAnimationComponent();var t=(right?animation.m_RightPropPoint:animation.m_LeftPropPoint)?.transform;
                for(int i=0;t!=null&&i<16;i++,t=t.parent)if(t.name==(right?"RightWristJoint":"LeftWristJoint"))return copies[t.GetInstanceID()];
                throw new InvalidOperationException("Actual player prop-point WristJoint chain required");
            }
            var rw=NativeWrist(true);var lw=NativeWrist(false);
            var rp=rw.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="RightPalm");
            var lp=lw.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="LeftPalm");
            Transform nativeShell=null;
            if(cartridgeGrip){
                var originalShell=body.Find("FPH_FlareGun_ShellOffset/FPH_FlareGun_Shell");
                if(originalShell==null||!copies.TryGetValue(originalShell.GetInstanceID(),out nativeShell))
                    throw new InvalidOperationException("Inspected original native Flare shell joint required");
                var filters=cartridge.GetComponentsInChildren<MeshFilter>(true);
                var shells=filters.Where(f=>f.name=="FlareGunAmmoSingle_LOD0"&&f.sharedMesh?.vertexCount==500).ToArray();
                if(filters.Length>12||shells.Length!=1||shells[0].transform.localPosition.sqrMagnitude>1e-10f
                    ||Quaternion.Angle(shells[0].transform.localRotation,Quaternion.identity)>.001f
                    ||(shells[0].sharedMesh.bounds.size-new Vector3(.05335191f,.05335192f,.1071747f)).magnitude>.0001f)
                    throw new InvalidOperationException("Qualified actual native world Flare cartridge asset required");
                handPlayable.SetTime(1.5);gunPlayable.SetTime(1.5);graph.Evaluate(0);
            }
            Transform nativeBolt=null;
            if(mechanicalGrip){
                string partJoint=type==GunType.Rifle?"bolt":type==GunType.Revolver?"crane_joint":"FPH_FlareGun_Barrel";
                var originalBolt=body.Find(partJoint);
                if(originalBolt==null||originalBolt.parent!=body||!copies.TryGetValue(originalBolt.GetInstanceID(),out nativeBolt))
                    throw new InvalidOperationException("Actual selected firearm body/part reference required");
            }
            P5AuthoredGunPose Capture(float phase){
                var captured=new P5AuthoredGunPose{Visual=target,Clip=clip,WeaponClip=gunClip,
                    Faulted=false,SourceNormalizedTime=phase,MechanicalClosing=mechanicalClosing,MechanicalRightSource=type==GunType.Rifle};
            var map=liveBodyToDetached*copies[body.GetInstanceID()].worldToLocalMatrix;
            if(preview)
            {
                // The original OneBone visual is baked without renderer scale.
                // Apply the same body-space conversion as the gameplay path,
                // using only transforms from this sampled frame.
                var renderCopy=copies[bodySource.GetInstanceID()];
                var frameMap=previewFrame.worldToLocalMatrix;
                map=frameMap*renderCopy.localToWorldMatrix*Matrix4x4.Scale(Vector3.one*renderCopy.lossyScale.x)*renderCopy.worldToLocalMatrix;
                LoggerInstance.Msg($"Encounter paired model right={hand.Right} renderer={renderCopy.lossyScale.x:R} prop={previewFrame.lossyScale.x:R} sample={map.MultiplyVector(Vector3.right).magnitude:R}");
                SampleEncounterModel(originalWeapon,previewFrame,copies);
            }
            if(cartridgeGrip){
                // Exact native asset correspondence479: both surfaces match
                // within35nm. This converts authored shell coordinates only;
                // no hand fitting, mesh scaling or physical item writer.
                var nativeAsset=Matrix4x4.TRS(new Vector3(0,.0267592246f,.0501101614f),
                    Quaternion.Euler(0,180,0),Vector3.one*1.251762623f);
                map=nativeAsset*nativeShell.worldToLocalMatrix;
            }
            var orientation=Quaternion.LookRotation(map.MultiplyVector(Vector3.forward),map.MultiplyVector(Vector3.up));
            var sx=map.MultiplyVector(Vector3.right);var sy=map.MultiplyVector(Vector3.up);var sz=map.MultiplyVector(Vector3.forward);
            float rigScale=sx.magnitude;
            if(!float.IsFinite(rigScale)||rigScale<=0||Mathf.Abs(sy.magnitude-rigScale)>rigScale*.0001f
                ||Mathf.Abs(sz.magnitude-rigScale)>rigScale*.0001f||Vector3.Dot(Vector3.Cross(sx,sy),sz)<=0)
                throw new InvalidOperationException("Original hand-to-detached-weapon frame must retain a positive uniform metric");
            captured.RigScale=rigScale;
            if(nativeBolt!=null)captured.MechanicalPartToGun=map*nativeBolt.localToWorldMatrix;
            captured.RightWrist=map.MultiplyPoint3x4(rw.position);captured.RightPalm=map.MultiplyPoint3x4(rp.position);
            captured.LeftWrist=map.MultiplyPoint3x4(lw.position);captured.LeftPalm=map.MultiplyPoint3x4(lp.position);
            captured.RightWristRotation=orientation*rw.rotation;captured.LeftWristRotation=orientation*lw.rotation;
            captured.LocalRotations=new Dictionary<string,Quaternion>(StringComparer.Ordinal);
            foreach(var t in rw.GetComponentsInChildren<Transform>(true).Concat(lw.GetComponentsInChildren<Transform>(true)))
                if(t.name.Contains("Right",StringComparison.Ordinal)||t.name.Contains("Left",StringComparison.Ordinal)||t.name=="Lef_tHandThumb3")captured.LocalRotations.Add(t.name,t.localRotation);
            captured.Bones=new Dictionary<string,P5AuthoredGunPose.Bone>(StringComparer.Ordinal);
            foreach(bool right in new[]{true,false}){
                var branch=right?rw:lw;string expected=right?"Right_Shoulder_Joint_Offset":"Left_Shoulder_Joint_Offset";
                for(int i=0;branch!=null&&branch.name!=expected&&i<16;i++)branch=branch.parent;
                if(branch==null||branch.name!=expected)throw new InvalidOperationException("Inspected actual arm branch required");
                foreach(var t in branch.GetComponentsInChildren<Transform>(true)){
                    if(!t.name.Contains(right?"Right":"Left",StringComparison.Ordinal)&&!( !right&&t.name=="Lef_tHandThumb3"))continue;
                    captured.Bones.Add(t.name,new P5AuthoredGunPose.Bone{Position=map.MultiplyPoint3x4(t.position),Rotation=orientation*t.rotation});
                }
            }
            if(originalUtility){
                //508/509 paired native light hand/wrist/prop source;524 adds
                // the original TorchMesh/weighted origin with FPH_Torch_Idle.
                // Mirror anatomy about the original rod axis, retain actual
                // positive firearm/Flare geometry and all physical authority.
                captured.MirrorNormal=liveBodyToDetached.MultiplyVector(Vector3.right).normalized;
                captured.MirrorPoint=liveBodyToDetached.MultiplyPoint3x4(Vector3.zero);
                if(match && !hand.Right && bodySource){
                    // The animator joint is not the centre line of the wood.
                    // Reflect the hand around the shaft of the displayed stick.
                    var raw=bodySource.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
                    var part=target.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>
                        f && f.gameObject.activeInHierarchy && f.sharedMesh?.vertexCount==57 &&
                        f.name.EndsWith("WoodenMatchMesh",StringComparison.Ordinal));
                    if(part && raw?.isReadable==true && part.sharedMesh.isReadable){
                        var a=raw.vertices;var b=part.sharedMesh.vertices;
                        Vector3 low=default,high=default;int nl=0,nh=0;
                        var cut=raw.bounds;
                        for(int k=0;k<a.Length && k<b.Length;k++){
                            if(a[k].y<=cut.min.y+.003f){low+=b[k];nl++;}
                            if(a[k].y>=cut.max.y-.004f){high+=b[k];nh++;}
                        }
                        if(nl>=2 && nh>=2){
                            var root=target.InverseTransformPoint(part.transform.TransformPoint(low/nl));
                            var tip=target.InverseTransformPoint(part.transform.TransformPoint(high/nh));
                            var n=Vector3.ProjectOnPlane(captured.MirrorNormal,tip-root);
                            if(n.sqrMagnitude>.04f && (tip-root).sqrMagnitude>.0001f){
                                captured.MirrorNormal=n.normalized;
                                captured.MirrorPoint=root;
                            }
                        }
                    }
                }
            }
            else if(cartridgeGrip){captured.MirrorNormal=Vector3.right;captured.MirrorPoint=new Vector3(0,.02668234f,0);}
            else if(preview)
            {
                var jointCopy=copies[originalWeapon.m_BulletEmissionPoint.transform.GetInstanceID()];
                captured.MirrorNormal=previewFrame.InverseTransformDirection(jointCopy.right).normalized;
                captured.MirrorPoint=previewFrame.InverseTransformPoint(jointCopy.position);
                var barrelAxis=previewFrame.InverseTransformDirection(jointCopy.forward).normalized;
                    if(samplingChoice!=null){samplingChoice.Muzzle=captured.MirrorPoint;samplingChoice.Forward=barrelAxis;}
                    else{_answerPoint=captured.MirrorPoint;_contextForward=barrelAxis;}
            }
            else{
                var emission=hand.NativeWeapon.m_BulletEmissionPoint.transform;
                captured.MirrorNormal=hand.NativeSourceProp.InverseTransformDirection(emission.right).normalized;
                captured.MirrorPoint=hand.NativeSourceProp.InverseTransformPoint(emission.position);
            }
                return captured;
            }
            if(mechanicalGrip){
                void Sample(float phase){handPlayable.SetTime(handClip.length*phase);gunPlayable.SetTime(originalGunClip.length*phase);graph.Evaluate(0);}
                if(Mathf.Abs(handClip.frameRate-30)>.001f)throw new InvalidOperationException("Inspected original30fps mechanical stroke required");
                // Direct original part reference was resolved once before capture.
                Sample(mechanicalClosing?1:0);
                var closedPosition=nativeBolt.localPosition;var closedRotation=nativeBolt.localRotation;
                int steps=Mathf.RoundToInt(handClip.length*handClip.frameRate);
                if(steps<1||steps>240)throw new InvalidOperationException("Original mechanical source exceeds bounded phase window");
                var frames=new List<P5AuthoredGunPose>();
                for(int i=0;i<=steps;i++){
                    float phase=(float)i/steps;Sample(phase);var p=Capture(phase);
                    p.MechanicalAmount=P5NativeMechanicalSourceAmount(type.Value,closedPosition,closedRotation,nativeBolt.localPosition,nativeBolt.localRotation);frames.Add(p);
                }
                result=PrepareP5NativeMechanicalStroke(frames.ToArray(),mechanicalClosing,type.Value);Cache(result);
            }else{result=Capture(cartridgeGrip?1.5f/5.4f:0);Cache(result);}
            if(!originalUtility&&!mechanicalGrip&&type!=GunType.FlareGun){
                // Original Idle has the verified off-trigger index for these
                // two guns. Keep the Aim grip/palm; transfer only this original
                // index chain. FlareGun Idle/Aim right index are identical.
                string idleName=type==GunType.Rifle?"FPH_HuntingRifle_IdleLoop":"FPH_Revolver_Idle";
                var idle=AnimationClipPlayable.Create(graph,Exact(player,idleName));idle.SetApplyFootIK(false);idle.SetApplyPlayableIK(false);
                idle.SetSpeed(0);idle.SetTime(0);handOutput.SetSourcePlayable(idle,0);graph.Evaluate(0);
                result.ReleasedIndexRotations=new Dictionary<string,Quaternion>(StringComparer.Ordinal);
                result.ReleasedIndexParents=new Dictionary<string,string>(StringComparer.Ordinal);
                var originalRightIndex=rw.GetComponentsInChildren<Transform>(true);
                for(int indexJoint=1;indexJoint<=3;indexJoint++){
                    // Native Index4 is weighted in Bare but its original
                    // Idle/Aim local rotation is identical in all three guns.
                    // Transfer three articulation joints; tip4 follows them.
                    var t=originalRightIndex.Single(t=>t.name=="Right_HandIndex"+indexJoint);
                    if(!result.Bones.ContainsKey(t.parent.name))throw new InvalidOperationException("Original index parent unavailable");
                    result.ReleasedIndexRotations.Add(t.name,t.localRotation);result.ReleasedIndexParents.Add(t.name,t.parent.name);
                }
                if(result.ReleasedIndexRotations.Count!=3)throw new InvalidOperationException("Inspected original three-joint index required");
                result.ReleaseClip=idleName;
            }else result.ReleaseClip=camera?"Original Camera idle hand":shortwave?"Original Shortwave idle hand":originalLight?"Original complete native light unlit/lit hand":mechanicalGrip?"Original retained Rifle bolt role; source Right anatomy":"Original neutral; verified identical FlareGun Idle/Aim index";
            P5OwnedPoseGraph.Destroy(ref graph);if(graph.IsValid())throw new InvalidOperationException("Owned original pose graph destruction failed");
            result.Clip=clip;result.WeaponClip=gunClip;result.Faulted=false;
            LoggerInstance.Msg($"P5-AUTHORED-GRIP captured type={(stone?"Stone":camera?"Camera":shortwave?"Shortwave":match?"Match":originalLight?(torch?"Torch":"FlareA"):type.ToString())} right={hand.Right} handClip={clip} gunClip={gunClip} bones={result.LocalRotations.Count} originalWrites=False trackedInputUnchanged=True boltRole={mechanicalGrip} sourceNormalizedTime={result.SourceNormalizedTime:R} closingBranch={mechanicalClosing} cachedStrokeFrames={result.MechanicalFrames?.Length??0}");
            return result;
        }catch(Exception e){result.Faulted=true;Cache(result);LoggerInstance.Warning($"P5-AUTHORED-GRIP existing grip retained: {e.GetType().Name}:{e.Message}");return null;}
        finally{
            try{if(graph.IsValid())P5OwnedPoseGraph.Destroy(ref graph);}
            catch(Exception e){LoggerInstance.Warning("P5-AUTHORED-GRIP owned graph cleanup: "+e.GetType().Name);}
            finally{if(holder!=null)UnityEngine.Object.Destroy(holder);}
        }
    }
    private static Vector3 ReflectP5Anatomy(Vector3 v,Vector3 normal)=>v-2*Vector3.Dot(v,normal)*normal;
    private static string P5OppositeAnatomy(string name){
        if(name=="Lef_tHandThumb3")return "Right_HandThumb3";
        if(name=="Right_HandThumb3")return "Lef_tHandThumb3";
        if(name.Contains("Right",StringComparison.Ordinal))return name.Replace("Right","Left",StringComparison.Ordinal);
        if(name.Contains("Left",StringComparison.Ordinal))return name.Replace("Left","Right",StringComparison.Ordinal);
        return null;
    }
    private P5AuthoredGunPose GetP5OriginalFlareCartridge(PhysicalHandGrabState hand)
    {
        var gear=hand?.HeldItem;
        if(gear==null||hand.NativeEquippedItem!=null||gear.m_InPlayerInventory
            ||gear.name!="GEAR_FlareGunAmmoSingle"||gear.m_AmmoItem?.m_AmmoForGunType!=GunType.FlareGun)return null;
        // Only bind the authored reload hand when the opposite gun actually exists.
        var other=hand.Right?_leftPhysicalGrab:_rightPhysicalGrab;
        if(!IsP5SupportedGunHand(other) || other.NativeEquippedItem?.m_GunItem?.m_GunType!=GunType.FlareGun)return null;
        var calibration=GetGripCalibrationPose(gear,hand.Right,create:false);
        if(calibration!=null&&(calibration.HandEuler.sqrMagnitude>0||calibration.HandClosure!=0||calibration.HandThumb!=0))return null;
        foreach(var cached in _p5AuthoredFlareCartridgePoses.Values)
            if(cached.Visual==gear.transform)return cached.Faulted?null:cached;
        var primary=hand.Right?_leftPhysicalGrab:_rightPhysicalGrab;
        if(IsP5SupportedGunHand(primary)&&primary.NativeEquippedItem.m_GunItem.m_GunType==GunType.FlareGun)
            return GetP5AuthoredGunPose(primary,cartridge:gear);
        var source=P5OriginalFlareCartridgePrefab();
        return source==null?null:GetP5AuthoredGunPose(hand,cartridge:gear,cartridgeSource:source);
    }
    private bool TryP5AuthoredGripTarget(MotionHandVisual visual,out P5AuthoredGunPose pose,out bool originalRight,out bool mirror)
    {
        var hand=EncounterHand(visual.Right);
        originalRight=visual.Right;mirror=false;pose=null;
        if(stoneOwner!=null && StonePoseOwner(stoneOwner)){
            originalRight=hand==stoneOwner;
            mirror=visual.Right!=originalRight;
            pose=GetP5AuthoredGunPose(stoneOwner);
            return pose!=null;
        }
        pose=BoxPose(visual);
        if(pose!=null){originalRight=false;mirror=visual.Right;return true;}
        pose=GetP5OriginalFlareCartridge(hand);
        if(pose!=null){originalRight=false;mirror=visual.Right;return true;}
        // These established VR poses use the original target model's own
        // weighted rig. They must not inherit a stale gun/support FPS role.
        if(P5NativeManipulationRole(hand)!=P5NativeManipulationKind.None||HasP5CustomGunHandPose(hand))return false;
        originalRight=true;mirror=!visual.Right;pose=GetP5AuthoredGunPose(hand);
        // The native camera idle holds the asymmetrical housing with both hands.
        // Use the real left contact branch instead of reflecting the shutter hand.
        if (pose != null && !visual.Right && IsP5OriginalCameraHand(hand))
        {
            originalRight = false;
            mirror = false;
        }
        if(TryP5NativeMechanicalOwner(hand,out var boltOwner)){
            // Original operating hand is part-specific: Right Rifle bolt,
            // Left Revolver cylinder/Flare barrel. Convert anatomy, not the gun.
            pose=GetP5AuthoredGunPose(boltOwner,true,_p5ManualReload.NativeMechanicalPoseClosing);
            if(pose!=null){
                SelectP5NativeMechanicalStroke(pose,_p5ManualReload.Amount);originalRight=pose.MechanicalRightSource;
                if (pose.MechanicalRightSource && !visual.Right && !pose.MechanicalClosing)
                {
                    // The mirrored palm crosses the stationary rifle at the closed end.
                    // Keep the open hand orientation around the contact as the part lifts.
                    // Turning a mirror plane by half an angle turns its reflection by the full angle.
                    var remainingLift = Quaternion.Inverse(_p5ManualReload.Part.localRotation) * _p5ManualReload.OpenRotation;
                    var originalNormal = pose.MechanicalFrames[pose.MechanicalGraspIndex].MirrorNormal;
                    pose.MirrorNormal = Quaternion.Slerp(Quaternion.identity, remainingLift, 0.5f) * originalNormal;
                }
                if(pose.Attachment!=_p5ManualReload.Part){
                    var triangles=_p5ManualReload.Contact?.ContactTriangles;
                    if(triangles==null||triangles.Length==0||triangles.Length>20000)
                        throw new InvalidOperationException("Existing native mechanical contact surface required");
                    var bounds=new Bounds(triangles[0].A,Vector3.zero);
                    foreach(var t in triangles){bounds.Encapsulate(t.A);bounds.Encapsulate(t.B);bounds.Encapsulate(t.C);}
                    // Mirror the hand around this actual authored handle/cylinder/
                    // barrel contact, never the opposite side of the whole gun.
                    // These existing local triangles move with the physical part.
                    pose.MirrorPoint = bounds.center;
                    // In the original revolver opening pose the fingers brace the frame.
                    // Shift only the mirrored opening plane to recover that cylinder-side contact.
                    if (_p5ManualReload.Type == GunType.Revolver && visual.Right && !pose.MechanicalClosing)
                        pose.MirrorPoint -= pose.MirrorNormal * 0.0031f;
                    pose.Attachment = _p5ManualReload.Part;
                }
            }
            mirror=visual.Right!=originalRight;return pose!=null;
        }
        if(pose!=null){if(_p5TransferredHold?.Hand==hand&&_p5TransferredHold.ForeEnd){originalRight=false;mirror=visual.Right;}return true;}
        if(ShowSupportHand(hand)&&IsP5SupportedGunHand(_p5RifleSupport.Primary)){
            pose=GetP5AuthoredGunPose(_p5RifleSupport.Primary);originalRight=false;mirror=visual.Right;return pose!=null;
        }
        return false;
    }
    private static void EnsureP5AuthoredRest(P5HandSkinSource source)
    {
        if(source.AuthoredNames!=null)return;
        var names=new Dictionary<string,int>(StringComparer.Ordinal);
        var rest=new Matrix4x4[source.Nodes.Length];
        for(int i=0;i<rest.Length;i++){
            var n=source.Nodes[i];
            if(n.Parent>=i)throw new InvalidOperationException("Original hand rest parent order changed");
            names.Add(n.Name,i);var m=Matrix4x4.TRS(n.Position,n.Rotation,n.Scale);
            rest[i]=n.Parent<0?m:rest[n.Parent]*m;
        }
        source.AuthoredRest=rest;source.AuthoredNames=names;
    }
    private static bool TryP5OriginalTargetPalmOffset(P5HandSkinSource source, P5AuthoredGunPose pose,
        out Vector3 offset, out Quaternion targetWrist)
    {
        offset=default;targetWrist=Quaternion.identity;if(source.AuthoredPalmFaulted)return false;
        try{
            EnsureP5AuthoredRest(source);var rest=source.AuthoredRest;var names=source.AuthoredNames;
            int right=names["RightWristJoint"],left=names["LeftWristJoint"],palm=names["LeftPalm"];
            var normal=(rest[right].MultiplyPoint3x4(Vector3.zero)-rest[left].MultiplyPoint3x4(Vector3.zero)).normalized;
            var mapping=pose.RightWristRotation*Quaternion.Inverse(rest[right].rotation);
            var targetNeutral=rest[left].rotation;
            Vector3 Axis(Vector3 axis)=>ReflectP5Anatomy(mapping*ReflectP5Anatomy(targetNeutral*axis,normal),pose.MirrorNormal);
            targetWrist=Quaternion.LookRotation(Axis(Vector3.forward),Axis(Vector3.up));
            var nativePalm=Quaternion.Inverse(targetNeutral)*(rest[palm].MultiplyPoint3x4(Vector3.zero)-rest[left].MultiplyPoint3x4(Vector3.zero));
            offset=targetWrist*(nativePalm*source.GeometryScale);
            if(!float.IsFinite(offset.x)||!float.IsFinite(offset.y)||!float.IsFinite(offset.z))throw new InvalidOperationException("Original target palm correspondence is not finite");
            return true;
        }catch{source.AuthoredPalmFaulted=true;return false;}
    }
    private bool AlignP5AuthoredPrimaryGrip(PhysicalHandGrabState hand,Quaternion rotation,ref Vector3 position)
    {
        // A stone is seated in the tracked palm frame, never at the generic gun pivot.
        if(StonePoseOwner(hand))return false;
        if(_calibrationHand!=null&&!P5OriginalGunItemCalibration(hand)||_p5WristCalibrationActive||HasP5CustomGunHandPose(hand))return false;
        var hv=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true&&v.HasNativeWrist);
        if(hv?.SkinSource==null)return false;var pose=GetP5AuthoredGunPose(hand);if(pose==null)return false;
        bool originalLeftCamera = !hand.Right && IsP5OriginalCameraHand(hand);
        var wrist = originalLeftCamera ? pose.LeftWrist : pose.RightWrist;
        var palm = originalLeftCamera ? pose.LeftPalm : pose.RightPalm;
        if(!hand.Right && !originalLeftCamera){wrist=pose.MirrorPoint+ReflectP5Anatomy(wrist-pose.MirrorPoint,pose.MirrorNormal);
            palm=pose.MirrorPoint+ReflectP5Anatomy(palm-pose.MirrorPoint,pose.MirrorNormal);}
        var trackedWrist=hv.HandObject.transform.TransformPoint(hv.NativeWristLocal);
        // Original authored palm correspondence compensates only the measured
        // existing hand/gun metric difference. No new gun size/rotation or curve.
        var targetPalmOffset=(palm-wrist)*hv.SkinSource.GeometryScale;
        //375 preserves the target LEFT anatomy. The original gun palm seat
        // must meet that same target palm, not the old reflected RIGHT length.
        // No contact fit, new offset value, calibration write or gun scaling.
        if(!hand.Right&&!originalLeftCamera&&!(_p5TransferredHold?.Hand==hand&&_p5TransferredHold.ForeEnd)
            &&TryP5OriginalTargetPalmOffset(hv.SkinSource,pose,out var ownPalm,out _))targetPalmOffset=ownPalm;
        position=trackedWrist+rotation*targetPalmOffset
            -rotation*Vector3.Scale(palm,hand.NativeWeaponTransform.lossyScale);
        if(!_p5PrimaryGripGeometry.TryGetValue(hand.Right,out var pivot)||pivot.Visual!=hand.NativeWeaponTransform||pivot.SourceHandId!=hv.HandObject.GetInstanceID()){
            // Keep the previously qualified actual rear-region eligibility. Its
            // anatomical fitting result is not used for authored alignment.
            if(!TryBuildP5PrimaryGrip(hand,hv,out pivot))pivot=new P5PrimaryGripGeometry();
            _p5PrimaryGripGeometry[hand.Right]=pivot;
        }
        pivot.Visual=hand.NativeWeaponTransform;pivot.SourceHandId=hv.HandObject.GetInstanceID();pivot.Attempted=true;
        pivot.HandRoot=hv.HandObject.transform;pivot.GripLocal=palm;
        pivot.Authored=true;pose.AlignmentFrame=Time.frameCount;
        pivot.HandLocal=pivot.HandRoot.InverseTransformPoint(trackedWrist+rotation*targetPalmOffset);
        return true;
    }
    private bool HasP5AuthoredGripAlignment(PhysicalHandGrabState hand)=>
        hand!=null&&_p5AuthoredGunPoses.TryGetValue(hand.Right,out var pose)&&!pose.Faulted
        &&pose.Visual==hand.NativeWeaponTransform&&pose.AlignmentFrame==Time.frameCount;

    // Apply the game's finger articulation in the controller wrist frame.
    // The animation's camera-space wrist belongs to the prop, not to the player's arm.
    private void ResolveHeldUtilityWrist(PhysicalHandGrabState hand,ref Quaternion rotation)
    {
        var v=_motionHandVisuals.Find(x=>x.Right==hand.Right && x.HasNativeWrist && x.HandObject);
        if(v?.SkinSource==null || HasP5CustomGunHandPose(hand))return;
        var pose=GetP5AuthoredGunPose(hand);
        if(pose==null)return;
        var frame=pose.RightWristRotation;
        if(!hand.Right){
            if(IsP5OriginalCameraHand(hand))frame=pose.LeftWristRotation;
            else if(!TryP5OriginalTargetPalmOffset(v.SkinSource,pose,out _,out frame))return;
        }
        var q=v.HandObject.transform.rotation*v.NativeWristRotation*Quaternion.Inverse(frame);
        if(float.IsFinite(q.w))rotation=q;
    }

    private bool AlignP5TrackedUtilityWrist(PhysicalHandGrabState hand, ref Quaternion rotation, ref Vector3 position)
    {
        // The native finger pose seats on the VR wrist. Bind the actual
        // camera's left hand when used left-handed, and reflect other tools.
        if (!IsP5OriginalMatchWeapon(hand) && !IsP5OriginalCameraHand(hand) &&
            !IsP5OriginalShortwaveHand(hand)) return false;
        var visual = _motionHandVisuals.FirstOrDefault(v => v.Right == hand.Right && v.HasNativeWrist
            && v.SkinSource != null && v.HandObject?.activeInHierarchy == true);
        if (visual == null || HasP5CustomGunHandPose(hand)) return false;
        var pose = GetP5AuthoredGunPose(hand);
        if (pose == null || (pose.Attachment != null && pose.Attachment != pose.Visual)) return false;

        Vector3 wrist = pose.RightWrist;
        Quaternion wristFrame = pose.RightWristRotation;
        if (!hand.Right)
        {
            if(IsP5OriginalCameraHand(hand)){
                wrist=pose.LeftWrist;
                wristFrame=pose.LeftWristRotation;
            }else{
                if (!TryP5OriginalTargetPalmOffset(visual.SkinSource, pose, out _, out wristFrame)) return false;
                wrist = pose.MirrorPoint + ReflectP5Anatomy(wrist-pose.MirrorPoint, pose.MirrorNormal);
            }
        }

        // Move the native utility and its authored fingers together in the
        // tracked wrist frame on either side.
        var trackedHand = visual.HandObject.transform;
        rotation = trackedHand.rotation * visual.NativeWristRotation * Quaternion.Inverse(wristFrame);
        position = trackedHand.TransformPoint(visual.NativeWristLocal)
            - rotation * Vector3.Scale(wrist, hand.NativeWeaponTransform.lossyScale);
        return true;
    }
    private bool ApplyP5AuthoredGunAnatomy(MotionHandVisual visual,P5ArticulatedHandSkin skin,float index)
    {
        if(!TryP5AuthoredGripTarget(visual,out var pose,out bool rightSource,out bool mirror))return false;
        if(skin.AuthoredNames==null){
            EnsureP5AuthoredRest(visual.SkinSource);
            skin.AuthoredNames=visual.SkinSource.AuthoredNames;
            skin.AuthoredRest=visual.SkinSource.AuthoredRest;
        }
        var byName=skin.AuthoredNames;var rest=skin.AuthoredRest;
        if(skin.AuthoredCoveragePose!=pose||skin.AuthoredMirrored!=mirror||skin.AuthoredRightSource!=rightSource){
            // Actual original weights, not a prefix-based assumption about the
            //87-bone palette. OuterRight/LeftCarpal carry substantial hand skin.
            var used=new HashSet<int>(skin.Mesh.triangles.Where(i=>i<skin.NativeCount));var weighted=new HashSet<string>(StringComparer.Ordinal);
            foreach(int vertex in used){var w=skin.Weights[vertex];
                void Bone(int b,float weight){if(weight<=0)return;
                    if((uint)b>=visual.SkinSource.Palette.Length)throw new InvalidOperationException("Native rendered hand references an unmapped helper bone");
                    string name=skin.SourceNodes[visual.SkinSource.Palette[b]].Name;string sourceName=mirror?P5OppositeAnatomy(name):name;
                    if(sourceName==null||!pose.Bones.ContainsKey(sourceName))throw new InvalidOperationException("Original authored weighted bone missing: "+name);
                    weighted.Add(name);
                }
                Bone(w.boneIndex0,w.weight0);Bone(w.boneIndex1,w.weight1);Bone(w.boneIndex2,w.weight2);Bone(w.boneIndex3,w.weight3);
            }
            skin.AuthoredCoveragePose=pose;
            LoggerInstance.Msg($"P5-AUTHORED-GRIP weighted-coverage right={visual.Right} sourceRight={rightSource} mirrored={mirror} bones={weighted.Count} nativeVertices={used.Count} targetNativeLocalTranslations={mirror} sourceWrites=False");
        }
        int rightWrist=byName["RightWristJoint"],leftWrist=byName["LeftWristJoint"];
        var neutralNormal=(rest[rightWrist].MultiplyPoint3x4(Vector3.zero)-rest[leftWrist].MultiplyPoint3x4(Vector3.zero)).normalized;
        string targetSide=visual.Right?"Right":"Left";
        // Player Animator and clothing prefabs share bind geometry, but do not
        // share every local parent (notably Pinky1 and forearm/cuff helpers).
        // Transfer actual authored bone frames, not incompatible local angles.
        // Only this existing cropped hand skin is posed; no body/arm feature.
        for(int i=0;i<skin.Nodes.Length;i++){var n=skin.SourceNodes[i];skin.Nodes[i].SetLocalPositionAndRotation(n.Position,n.Rotation);}
        int targetWrist=visual.Right?rightWrist:leftWrist;
        if(skin.AuthoredTargetWristBranch==null){
            // Native target rigs are not metrically left/right symmetric.
            // Cache only the original hierarchy membership; no pose fitting.
            var branch=new bool[skin.SourceNodes.Length];
            for(int i=0;i<branch.Length;i++){
                int parent=skin.SourceNodes[i].Parent;
                if(parent>=i)throw new InvalidOperationException("Native target hand parent order changed");
                branch[i]=i==targetWrist||(parent>=0&&branch[parent]);
            }
            skin.AuthoredTargetWristBranch=branch;
        }
        // Attached hands are a complete original weapon-relative assembly.
        // Controller pose drives the existing weapon transform, never a second
        // independent wrist constraint on these original bone frames.
        var attachment=pose.Attachment!=null?pose.Attachment:pose.Visual;
        var alignment=attachment.rotation;
        var weaponScale=attachment.lossyScale;var parentScale=skin.Root.transform.lossyScale;
        if(pose.RigScale<=0||Mathf.Abs(weaponScale.x-weaponScale.y)>1e-4f||Mathf.Abs(weaponScale.x-weaponScale.z)>1e-4f
            ||parentScale.x<=0||Mathf.Abs(parentScale.x-parentScale.y)>1e-4f||Mathf.Abs(parentScale.x-parentScale.z)>1e-4f)
            throw new InvalidOperationException("Original attached hand assembly requires the existing uniform weapon/root scale");
        float assemblyScale = pose.RigScale * weaponScale.x;
        var owner = EncounterHand(visual.Right);
        bool nativeTorchHand = (!visual.IsBareHand || !trialEnabled) && owner.NativeEquippedItem?.m_TorchItem != null
            && pose.Visual == owner.NativeWeaponTransform && !pose.MechanicalPartRelative;
        // A standalone bare hand and a worn glove use the original articulated mesh.
        // Keep its authored palm on the torch while retaining the actor's hand scale.
        bool gunHand = !pose.MechanicalPartRelative && visual.SkinSource!=null &&
            (HasVisualGun(owner) || ShowSupportHand(owner));
        // Both stone hands use the player's regular hand metric. The world
        // stone is larger than its first-person prop and must not grow the hands.
        bool stoneHands=pose.Clip==StoneAimClip;
        float handScale = stoneHands ? visual.SkinSource.GeometryScale :
            nativeTorchHand ? pose.RigScale : assemblyScale;
        if(gunHand){
            float neutral=visual.SkinSource.GeometryScale;
            if(neutral>assemblyScale*.68f && neutral<assemblyScale*1.35f)handScale=neutral;
        }
        if (!float.IsFinite(handScale) || handScale <= 0f || assemblyScale <= 0f) return false;
        var gripPalm = rightSource ? pose.RightPalm : pose.LeftPalm;
        if ((nativeTorchHand || gunHand || stoneHands) && mirror)
            gripPalm = pose.MirrorPoint + ReflectP5Anatomy(gripPalm-pose.MirrorPoint,pose.MirrorNormal);
        var handSlide=Vector3.zero;
        bool supportPose = gunHand && !rightSource && ShowSupportHand(owner) &&
            _p5RifleSupport.Visual == attachment && _p5RifleSupport.SecondaryHandRoot == visual.HandObject.transform;
        if(supportPose && _p5RifleSupport.SupportAxis.sqrMagnitude > .9f){
            var rail=_p5RifleSupport.SupportAxis;
            var station=Vector3.Dot(_p5RifleSupport.ContactLocal,rail);
            var gripStation=Vector3.Dot(gripPalm,rail);
            if(trialRig!=null && weaponScale.x>1e-5f && rail.sqrMagnitude>.9f){
                var source=pose.LeftWrist;
                if(mirror)source=pose.MirrorPoint+ReflectP5Anatomy(source-pose.MirrorPoint,pose.MirrorNormal);
                var wristAt=attachment.TransformPoint(gripPalm+rail*(station-gripStation)
                    +(source-gripPalm)*(handScale/assemblyScale));
                var back=trialRig.StockRetreat(visual.Right?1:0,wristAt,alignment*rail);
                station=Mathf.Max(_p5RifleSupport.RearStation,station-back/weaponScale.x);
            }
            var lower=_p5RifleSupport.Bottom(station)-_p5RifleSupport.Bottom(gripStation);
            handSlide=rail*(station-gripStation)+_p5RifleSupport.SupportUp*Mathf.Clamp(lower,-.026f,.024f);
        }
        skin.Normalizer.localScale=Vector3.one*(handScale/parentScale.x);
        Quaternion AnatomicalRotation(int target,string source,Quaternion rotation){
            if(!mirror)return rotation;
            int sourceIndex=byName[source];var mapping=rotation*Quaternion.Inverse(rest[sourceIndex].rotation);var targetNeutral=rest[target].rotation;
            Vector3 Axis(Vector3 axis)=>ReflectP5Anatomy(mapping*ReflectP5Anatomy(targetNeutral*axis,neutralNormal),pose.MirrorNormal);
            return Quaternion.LookRotation(Axis(Vector3.forward),Axis(Vector3.up));
        }
        // Move every weighted bone with the wrist during entry. Previously
        // the carpal helpers outside the wrist hierarchy stayed on the gun.
        var enterDelta=Quaternion.identity;
        var enterShift=Vector3.zero;
        float amount = stoneHands ? Mathf.SmoothStep(0f,1f,stoneBlend) : supportPose ? _p5RifleSupport.HandBlend : 1f;
        // Each stone hand keeps its tracked wrist. Only the articulation
        // comes from the original animation, independent of the prop pivot.
        bool guide=stoneHands;
        if (guide || amount < 1f) {
            var relative=visual.HandObject.transform;
            var name=mirror?P5OppositeAnatomy(skin.SourceNodes[targetWrist].Name):skin.SourceNodes[targetWrist].Name;
            if(name!=null && pose.Bones.TryGetValue(name,out var src)){
                var pos=mirror?pose.MirrorPoint+ReflectP5Anatomy(src.Position-pose.MirrorPoint,pose.MirrorNormal):src.Position;
                var origin=attachment.TransformPoint(gripPalm+handSlide+(pos-gripPalm)*(handScale/assemblyScale));
                var rot=alignment*AnatomicalRotation(targetWrist,name,src.Rotation);
                enterDelta=Quaternion.Slerp(relative.rotation*visual.NativeWristRotation,rot,guide?0:amount)*Quaternion.Inverse(rot);
                enterShift=Vector3.Lerp(relative.TransformPoint(visual.NativeWristLocal),origin,guide?0:amount)-enterDelta*origin;
            }
        }
        for(int i=0;i<skin.Nodes.Length;i++){
            var n=skin.SourceNodes[i];
            if(!n.Name.Contains(targetSide,StringComparison.Ordinal)&&!(targetSide=="Left"&&n.Name=="Lef_tHandThumb3"))continue;
            var sourceName=mirror?P5OppositeAnatomy(n.Name):n.Name;
            if(sourceName==null||!pose.Bones.TryGetValue(sourceName,out var authored))continue;
            var rotation=AnatomicalRotation(i,sourceName,authored.Rotation);
            if(mirror&&skin.AuthoredTargetWristBranch[i]&&i!=targetWrist){
                // Retain the target side's real link lengths and asymmetric
                // thumb/carpal anatomy with the established anatomical mapping.
                skin.Nodes[i].rotation=enterDelta*alignment*rotation;
            }else{
                var position=authored.Position;
                if(mirror)position=pose.MirrorPoint+ReflectP5Anatomy(position-pose.MirrorPoint,pose.MirrorNormal);
                if (nativeTorchHand || gunHand || stoneHands) position = gripPalm + handSlide + (position - gripPalm) * (handScale / assemblyScale);
                skin.Nodes[i].SetPositionAndRotation(enterShift+enterDelta*attachment.TransformPoint(position),enterDelta*alignment*rotation);
            }
        }
        if (amount < 1f)
        {
            // Rotate the finger chain relative to the moving wrist. Keep
            // link lengths, wrist and all weighted carpal helpers together.
            for (int i = 0; i < skin.Nodes.Length; i++)
            {
                if (!skin.AuthoredTargetWristBranch[i] || i == targetWrist) continue;
                var bone = skin.Nodes[i];
                var node = skin.SourceNodes[i];
                var free = node.Rotation;
                bool joined = visual.NativeJoinedFingers;
                if (TryGetHandPoseRotation(node.Name, MotionHandPoseKind.Thumb, joined, out var delta))
                    free *= Quaternion.Slerp(Quaternion.identity, delta, visual.CurrentThumb);
                else if (TryGetHandPoseRotation(node.Name, MotionHandPoseKind.Index, joined, out delta))
                    free *= Quaternion.Slerp(Quaternion.identity, delta, visual.CurrentIndex);
                else if (TryGetHandPoseRotation(node.Name, MotionHandPoseKind.Fist, joined, out delta))
                    free *= Quaternion.Slerp(Quaternion.identity, delta, visual.CurrentGrip);
                bone.localRotation = Quaternion.Slerp(free, bone.localRotation, amount);
            }
        }
        skin.AuthoredWeaponRelative=true;skin.AuthoredSourceScale=pose.RigScale;
        skin.AuthoredTracksWristOrientation=false;skin.AuthoredIndexBlend=1;
        skin.NativePrimaryGripAdaptation=null;skin.NativePrimaryGripAdaptationFrame=-1;
        // Original entire finger/thumb pose: no trigger-based partial blend,
        // analytic tangency, palmar morph or controller-wrist fitting.
        var sourceWrist=rightSource?pose.RightWrist:pose.LeftWrist;
        if(mirror)sourceWrist=pose.MirrorPoint+ReflectP5Anatomy(sourceWrist-pose.MirrorPoint,pose.MirrorNormal);
        if(gunHand || stoneHands)sourceWrist=gripPalm+handSlide+(sourceWrist-gripPalm)*(handScale/assemblyScale);
        skin.AuthoredSourceWristError=(skin.Nodes[targetWrist].position-(enterShift+enterDelta*attachment.TransformPoint(sourceWrist))).magnitude;
        skin.AuthoredClip=pose.Clip;skin.AuthoredWeaponClip=pose.WeaponClip;skin.AuthoredMirrored=mirror;skin.AuthoredRightSource=rightSource;
        skin.AuthoredSourceNormalizedTime=pose.SourceNormalizedTime;skin.AuthoredMechanicalClosing=pose.MechanicalClosing;
        skin.AuthoredFrame=Time.frameCount;
        skin.AuthoredWristTrackingError=(skin.Nodes[targetWrist].position-visual.HandObject.transform.TransformPoint(visual.NativeWristLocal)).magnitude;
        return true;
    }
    private static bool TryP5CurrentAuthoredPalmarNormal(MotionHandVisual visual,Vector3 neutralHandNormal,out Vector3 world)
    {
        world=default;var skin=visual.Articulated;
        if(!visual.ArticulatedActive||skin?.AuthoredNames==null||skin.AuthoredRest==null||visual.SkinSource==null)return false;
        if(!skin.AuthoredNames.TryGetValue(visual.Right?"RightPalm":"LeftPalm",out int palm))return false;
        var neutralHandPalm=visual.SkinSource.InverseHandRotation*skin.AuthoredRest[palm].rotation;
        world=skin.Nodes[palm].rotation*(Quaternion.Inverse(neutralHandPalm)*neutralHandNormal);
        return world.sqrMagnitude>.99f&&world.sqrMagnitude<1.01f;
    }
    private void UpdateP5AuthoredGunSkins()
    {
        // Final current weapon/support/recoil transform, after virtual-hand
        // presentation. No source-animation update ever drives tracked input.
        foreach(var visual in _motionHandVisuals)
        {
            // Inventory adoption happens after the ordinary hand update. An
            // authored primary palm can already be aligned this frame even
            // though the previous frame used the open, unarticulated hand.
            // Use this exact pose only after alignment on the tracked hand.
            if(!visual.ArticulatedActive){
                var primary=visual.Right?_rightPhysicalGrab:_leftPhysicalGrab;
                if(primary?.NativeEquippedItem==null || !primary.NativeVisualBound ||
                    primary.NativeReleasePending || !HasP5AuthoredGripAlignment(primary) ||
                    !visual.HandObject || !visual.HandObject.activeInHierarchy)continue;
            }
            if(!P5UsesArticulatedGunSkin(visual))continue;
            var index=UseP5IndependentGunTriggerFinger(visual)?visual.CurrentIndex:Mathf.Max(visual.CurrentGrip,visual.CurrentIndex);
            UpdateP5ArticulatedGunSkin(visual,visual.CurrentGrip,index,
                visual.ArticulatedActive?visual.CurrentThumb:Mathf.Max(0f,visual.CurrentThumb),0);
        }
    }
}
