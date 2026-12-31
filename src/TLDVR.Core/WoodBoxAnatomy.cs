using Il2Cpp;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private P5AuthoredGunPose BoxPose(MotionHandVisual visual)
    {
        if (_woodMatch is { } session && session.HolderVisual == visual && session.Box)
            return session.BoxGrip;
        var owner = EncounterHand(visual.Right);
        var binding = owner?.UtilityGrip;
        if (binding?.BoxGrip is not { } pose || binding.Hand != visual
            || !pose.Visual || owner.HeldItem != binding.Gear) return null;
        pose.Attachment = pose.Visual;
        return pose;
    }

    private void TryAlignNativeWoodBox(UtilityGripBinding binding, bool rightHolder)
    {
        if (binding?.Hand?.SkinSource == null || !binding.Hand.HasNativeWrist || !binding.FixedWoodMatch) return;
        var visual = binding.Hand;
        GameObject holder = null;
        PlayableGraph graph = default;
        try
        {
            var player = GameManager.GetPlayerAnimationComponent()?.m_Animator;
            const string clip = "FPH_LightSource_Match_Ignite_Idle";
            var handClip = player?.runtimeAnimatorController?.animationClips?.FirstOrDefault(c => c && c.name == clip);
            if (!handClip || !player.avatar) return;
            var gear = binding.Gear;
            var source = gear.GetComponentsInChildren<MeshFilter>(true)
                .FirstOrDefault(f => f.sharedMesh?.name == "OBJ_WoodMatches_LOD0" && f.sharedMesh.vertexCount == 194);
#if !WINTERMUTE
            var prefab = GameManager.GetVpFPSCamera()?.GetWeaponFromItemData(gear.GetFPSItem())?.m_FirstPersonWeaponLeftHandPrefab;
#else
        var prefab=GameManager.GetVpFPSCamera()?.GetWeaponFromID(gear.GetFPSMeshID())?.m_FirstPersonWeaponLeftHandPrefab;
#endif
            if (!source || prefab?.name != "FPH_Matchbox") return;
            var sleeve = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .FirstOrDefault(m => m.sharedMesh?.name == "Matches");
            if (!sleeve) return;
            var mesh = source.transform;
            // Sample only a transform copy, with no live animation events.
            holder=new GameObject("TLDVR-Owned-Matchbox-Pose"){hideFlags=HideFlags.HideAndDontSave};holder.SetActive(false);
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
            Animator Owned(Transform t,Avatar avatar){var a=t.gameObject.AddComponent<Animator>();a.avatar=avatar;a.fireEvents=false;
                a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;return a;}
            var animator = Owned(root,player.avatar);
            holder.SetActive(true);
            animator.Rebind();
            UnityEngine.Bindings.ManagedSpanWrapper empty=default;PlayableGraph.Create_Injected(ref empty,out graph);
            AnimationPlayableOutput Output(Animator a,AnimationClip c,out AnimationClipPlayable p){
                p=AnimationClipPlayable.Create(graph,c);p.SetApplyFootIK(false);p.SetApplyPlayableIK(false);p.SetSpeed(0);p.SetTime(0);
                PlayableOutputHandle handle=default;
                if(!AnimationPlayableGraphExtensions.InternalCreateAnimationOutput_Injected(ref graph,ref empty,out handle))throw new InvalidOperationException("Owned pose graph output unavailable");
                var output=new AnimationPlayableOutput(handle);output.SetTarget(a);output.SetSourcePlayable(p,0);
                return output;
            }
            Output(animator, handClip, out _);
            P5OwnedPoseGraph.Play(ref graph);
            graph.Evaluate(0);
            Transform NativeWrist(bool right){
                var animation=GameManager.GetPlayerAnimationComponent();var t=(right?animation.m_RightPropPoint:animation.m_LeftPropPoint)?.transform;
                for(int i=0;t!=null&&i<16;i++,t=t.parent)if(t.name==(right?"RightWristJoint":"LeftWristJoint"))return copies[t.GetInstanceID()];
                throw new InvalidOperationException("Actual player prop-point WristJoint chain required");
            }
            var rw=NativeWrist(true);var lw=NativeWrist(false);
            var rp=rw.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="RightPalm");
            var lp=lw.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="LeftPalm");
            var prop = copies[GameManager.GetPlayerAnimationComponent().m_LeftPropPoint.transform.GetInstanceID()];
            if (prop.parent != lp) return;
            var target = source.sharedMesh.bounds.center;
            var original = prefab.transform.InverseTransformPoint(sleeve.transform.TransformPoint(sleeve.sharedMesh.bounds.center));
            // The prop attaches at identity. Preserve its axes and register
            // the two mesh centres, keeping the real world drawer dimensions.
            var map = Matrix4x4.Translate(target - original) * prop.worldToLocalMatrix;
            var captured = new P5AuthoredGunPose {
                Clip=clip, WeaponClip=prefab.name, Visual=mesh, Attachment=mesh,
                MirrorNormal=Vector3.forward, MirrorPoint=target
            };
            var orientation=Quaternion.LookRotation(map.MultiplyVector(Vector3.forward),map.MultiplyVector(Vector3.up));
            var sx=map.MultiplyVector(Vector3.right);var sy=map.MultiplyVector(Vector3.up);var sz=map.MultiplyVector(Vector3.forward);
            float rigScale=sx.magnitude;
            if(!float.IsFinite(rigScale)||rigScale<=0||Mathf.Abs(sy.magnitude-rigScale)>rigScale*.0001f
                ||Mathf.Abs(sz.magnitude-rigScale)>rigScale*.0001f||Vector3.Dot(Vector3.Cross(sx,sy),sz)<=0)
                throw new InvalidOperationException("Original hand-to-detached-weapon frame must retain a positive uniform metric");
            captured.RigScale=rigScale;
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
            var wrist = captured.LeftWrist;
            var rotation = captured.LeftWristRotation;
            if (rightHolder)
            {
                EnsureP5AuthoredRest(visual.SkinSource);
                var names = visual.SkinSource.AuthoredNames;
                var rest = visual.SkinSource.AuthoredRest;
                var l = rest[names["LeftWristJoint"]];
                var r = rest[names["RightWristJoint"]];
                var normal = (r.MultiplyPoint3x4(Vector3.zero)-l.MultiplyPoint3x4(Vector3.zero)).normalized;
                var mapWrist = rotation * Quaternion.Inverse(l.rotation);
                Vector3 Axis(Vector3 axis) => ReflectP5Anatomy(mapWrist * ReflectP5Anatomy(r.rotation * axis, normal), captured.MirrorNormal);
                rotation = Quaternion.LookRotation(Axis(Vector3.forward), Axis(Vector3.up));
                wrist = target + ReflectP5Anatomy(wrist-target, captured.MirrorNormal);
            }
            var inHand = visual.NativeWristRotation * Quaternion.Inverse(rotation);
            // Convert the actual mesh frame to the root frame used by AlignUtilityGrip.
            var rootToMesh = Quaternion.Inverse(gear.transform.rotation) * mesh.rotation;
            binding.ItemCentre = gear.transform.InverseTransformPoint(mesh.TransformPoint(wrist));
            binding.HandRotation = inHand * Quaternion.Inverse(rootToMesh);
            binding.HandPoint = visual.NativeWristLocal;
            binding.BoxGrip = captured;
            LoggerInstance.Msg($"Wood box hand={rightHolder} clip={clip} bones={captured.Bones.Count}");
        }
        catch (Exception e) { LoggerInstance.Warning("Wood box fallback grip: " + e.Message); }
        finally
        {
            try { if (graph.IsValid()) P5OwnedPoseGraph.Destroy(ref graph); }
            finally { if (holder) UnityEngine.Object.Destroy(holder); }
        }
    }
}
