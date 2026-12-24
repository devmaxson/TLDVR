using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Official complete Mackenzie generic rig. No replacement hand interaction,
    // controller/HMD writes, imported geometry or per-frame reflection/baking.
    private sealed class P5AvatarLimb
    {
        public bool Right;
        public Transform Upper,Joint,End,Twist;
        public Quaternion UpperRest,JointRest,EndRest,TwistRest,HandRetarget;
        public float UpperLength,LowerLength,TwistFraction;
        public Vector3 RestEndLocal,Goal;
        public float Error;
        public Transform Clavicle;
        public Quaternion ClavicleRest;
        public P5CuffSkin Cuff;
        public Vector3 HandOpeningLocal,HandOpeningNormal;
        public float CuffError,CuffNormalError;
    }
    private AssetBundle _p5AvatarBundle;
    private GameObject _p5AvatarSource,_p5AvatarRoot;
    private Transform _p5AvatarPlayerSource,_p5AvatarHips;
    private Mesh _p5AvatarVisibleMesh;
    private P5AvatarLimb[] _p5AvatarArms,_p5AvatarLegs;
    private Vector3 _p5AvatarEyeLocal,_p5AvatarHipsRest;
    private float _p5AvatarEyeHeight,_p5AvatarScale;
    private bool _p5AvatarAttempted,_p5AvatarFault;

    private static Quaternion P5HandAnatomyFrame(Transform wrist,Transform middle,Transform thumb)
    {
        var f=(middle.position-wrist.position).normalized;
        var side=thumb.position-wrist.position;
        var normal=Vector3.Cross(f,side).normalized;
        if(f.sqrMagnitude<.9f||normal.sqrMagnitude<.9f)throw new InvalidOperationException("Native hand anatomical frame degenerate");
        return Quaternion.Inverse(wrist.rotation)*Quaternion.LookRotation(f,normal);
    }
    private void DestroyP5OfficialAvatar()
    {
        if(_p5AvatarRoot!=null)UnityEngine.Object.Destroy(_p5AvatarRoot);
        if(_p5AvatarVisibleMesh!=null)UnityEngine.Object.Destroy(_p5AvatarVisibleMesh);
        _p5AvatarRoot=null;_p5AvatarVisibleMesh=null;_p5AvatarArms=null;_p5AvatarLegs=null;_p5AvatarPlayerSource=null;
    }
    private void CreateP5OfficialAvatar(Transform playerSource)
    {
        if(_p5AvatarSource==null)
        {
            // Use the established Melon runtime path authority. AppDomain's
            // empty base directory produced a managed-relative path accepted
            // by File.Exists but rejected by Unity's native archive loader.
            var path=System.IO.Path.GetFullPath(System.IO.Path.Combine(GetMelonModsDirectory(),"TLDVR.NativeAvatar.bundle"));
            if(!System.IO.File.Exists(path)){
                LoggerInstance.Warning("P5-AVATAR official local source cache absent; experimental broken sleeves disabled, existing tracked hands retained");return;
            }
            _p5AvatarBundle=AssetBundle.LoadFromFile(path);
            if(_p5AvatarBundle==null)throw new InvalidOperationException("Qualified private official source namespace unavailable");
            _p5AvatarSource=_p5AvatarBundle.LoadAsset<GameObject>("Assets/ArtAssets/Characters/Mackenzie_Ep5/MackenzieIndoor_Ep5.fbx");
            if(_p5AvatarSource==null)throw new InvalidOperationException("Exact authored player body absent");
        }
        _p5AvatarRoot=UnityEngine.Object.Instantiate(_p5AvatarSource);_p5AvatarRoot.name="TLDVR-Official-Mackenzie-Avatar";
        foreach(var a in _p5AvatarRoot.GetComponentsInChildren<Animator>(true))a.enabled=false;
        foreach(var c in _p5AvatarRoot.GetComponentsInChildren<Collider>(true))c.enabled=false;
        var names=new Dictionary<string,Transform>(StringComparer.Ordinal);
        foreach(var t in _p5AvatarRoot.GetComponentsInChildren<Transform>(true)){
            t.gameObject.layer=MotionHandsLayer;t.gameObject.hideFlags=HideFlags.HideAndDontSave;
            if(!names.TryAdd(t.name,t))throw new InvalidOperationException("Duplicate authored avatar bone name");
        }
        Transform B(string name)=>names.TryGetValue(name,out var b)?b:throw new InvalidOperationException("Exact native avatar bone missing: "+name);
        var skins=_p5AvatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if(skins.Length!=1||skins[0].bones.Length!=206||skins[0].sharedMesh?.vertexCount!=18546)
            throw new InvalidOperationException("Source seal/native player model contract differs");
        var skin=skins[0];var sourceMesh=skin.sharedMesh;
        if(!sourceMesh.isReadable)throw new InvalidOperationException("Authored mesh unavailable for one-time first-person visibility mask");
        _p5AvatarVisibleMesh=UnityEngine.Object.Instantiate(sourceMesh);_p5AvatarVisibleMesh.name="TLDVR-Official-Avatar-FirstPersonMask";
        var palette=skin.bones;var weights=sourceMesh.boneWeights;
        var handBones=new bool[palette.Length];
        for(var i=0;i<palette.Length;i++)handBones[i]=palette[i].IsChildOf(B("RightHand_jnt"))||palette[i].IsChildOf(B("LeftHand_jnt"));
        bool HandVertex(int i){var w=weights[i];var sum=0f;
            if(handBones[w.boneIndex0])sum+=w.weight0;if(handBones[w.boneIndex1])sum+=w.weight1;
            if(handBones[w.boneIndex2])sum+=w.weight2;if(handBones[w.boneIndex3])sum+=w.weight3;return sum>.5f;}
        var original=sourceMesh.GetTriangles(0);var visible=new List<int>(original.Length);
        for(var i=0;i+2<original.Length;i+=3){
            if(HandVertex(original[i])||HandVertex(original[i+1])||HandVertex(original[i+2]))continue;
            visible.Add(original[i]);visible.Add(original[i+1]);visible.Add(original[i+2]);
        }
        _p5AvatarVisibleMesh.SetTriangles(visible.ToArray(),0,false);
        // Actual native submeshes1/2 are head and hair. Preserve all body skin
        // data; hide only those authored faces and original hands in first person.
        _p5AvatarVisibleMesh.SetTriangles(Array.Empty<int>(),1,false);_p5AvatarVisibleMesh.SetTriangles(Array.Empty<int>(),2,false);
        skin.sharedMesh=_p5AvatarVisibleMesh;skin.updateWhenOffscreen=true;
        skin.localBounds=new Bounds(Vector3.up,new Vector3(3f,3f,3f));
        var cuffBake=new Mesh();Vector3[] cuffVertices;
        try{skin.BakeMesh(cuffBake,false);cuffVertices=cuffBake.vertices.ToArray();}finally{UnityEngine.Object.Destroy(cuffBake);}
        var nativeNames=new Dictionary<string,Transform>(StringComparer.Ordinal);
        foreach(var t in playerSource.GetComponentsInChildren<Transform>(true))nativeNames.TryAdd(t.name,t);
        var arms=new List<P5AvatarLimb>();var legs=new List<P5AvatarLimb>();
        foreach(var right in new[]{false,true}){
            var side=right?"Right":"Left";
            var upper=B(side+"UpArm_jnt");var elbow=B(side+"Elbow_jnt");var wrist=B(side+"Hand_jnt");var twist=B(side+"Forearm_jnt");
            if(!nativeNames.TryGetValue(side+"WristJoint",out var fpWrist)||!nativeNames.TryGetValue(side+"_HandMiddle1",out var fpMiddle)
                ||!nativeNames.TryGetValue(side+"ThumbCarpal",out var fpThumb))throw new InvalidOperationException("Existing native visible-hand frame missing");
            var retarget=P5HandAnatomyFrame(fpWrist,fpMiddle,fpThumb)*Quaternion.Inverse(P5HandAnatomyFrame(wrist,B(side+"Middle1_jnt"),B(side+"InThumb_jnt")));
            var visual=_motionHandVisuals.First(v=>v.Right==right&&v.HasNativeWrist);
            var handCentre=visual.OpenVertices.Aggregate(Vector3.zero,(a,b)=>a+b)/visual.OpenVertices.Length;
            var handOpening=FindP5NativeOpening(visual.OpenVertices,visual.Mesh.triangles.ToArray(),visual.NativeWristLocal,handCentre-visual.NativeWristLocal);
            var bodyOpening=FindP5NativeOpening(cuffVertices,_p5AvatarVisibleMesh.GetTriangles(0).ToArray(),skin.transform.InverseTransformPoint(wrist.position),
                skin.transform.InverseTransformDirection(wrist.position-elbow.position));
            var cuff=CacheP5NativeCuff(skin,bodyOpening,wrist);
            arms.Add(new P5AvatarLimb{Right=right,Upper=upper,Joint=elbow,End=wrist,Twist=twist,Clavicle=B(side+"Shoulder_jnt"),ClavicleRest=B(side+"Shoulder_jnt").localRotation,
                Cuff=cuff,HandOpeningLocal=handOpening.Centre,HandOpeningNormal=handOpening.Normal,
                UpperRest=upper.localRotation,JointRest=elbow.localRotation,EndRest=wrist.localRotation,TwistRest=twist.localRotation,
                UpperLength=(elbow.position-upper.position).magnitude,LowerLength=(wrist.position-elbow.position).magnitude,
                TwistFraction=(twist.position-elbow.position).magnitude/(wrist.position-elbow.position).magnitude,HandRetarget=retarget});
            upper=B(side+"Hip_jnt");elbow=B(side+"Knee_jnt");wrist=B(side+"Foot_jnt");
            legs.Add(new P5AvatarLimb{Right=right,Upper=upper,Joint=elbow,End=wrist,
                UpperRest=upper.localRotation,JointRest=elbow.localRotation,EndRest=wrist.localRotation,
                UpperLength=(elbow.position-upper.position).magnitude,LowerLength=(wrist.position-elbow.position).magnitude,
                RestEndLocal=_p5AvatarRoot.transform.InverseTransformPoint(wrist.position)});
        }
        _p5AvatarHips=B("Hips_jnt");_p5AvatarHipsRest=_p5AvatarHips.localPosition;
        _p5AvatarEyeLocal=_p5AvatarRoot.transform.InverseTransformPoint((B("l_eye_pivot_jnt").position+B("r_eye_pivot_jnt").position)*.5f);
        var head=_xrWorldCamera.transform;var feet=GameManager.GetPlayerTransform();
        _p5AvatarEyeHeight=head.position.y-feet.position.y;_p5AvatarScale=_p5AvatarEyeHeight/_p5AvatarEyeLocal.y;
        if(_p5AvatarScale<.7f||_p5AvatarScale>1.4f)throw new InvalidOperationException("Actual eye/floor avatar scale outside native plausible range");
        _p5AvatarRoot.transform.localScale=Vector3.one*_p5AvatarScale;
        _p5AvatarArms=arms.ToArray();_p5AvatarLegs=legs.ToArray();_p5AvatarPlayerSource=playerSource;
        LoggerInstance.Msg($"P5-AVATAR created official=MackenzieIndoor_Ep5 bones=206 nativeVertices=18546 visibleBodyTriangles={visible.Count/3} scale={_p5AvatarScale:F4} handInteractionReplaced=False clothingMapping=False");
    }
    private void SolveP5AvatarLimb(P5AvatarLimb limb,Vector3 target,Vector3 hint,Quaternion? endRotation=null)
    {
        limb.Upper.localRotation=limb.UpperRest;limb.Joint.localRotation=limb.JointRest;limb.End.localRotation=limb.EndRest;
        if(limb.Twist!=null)limb.Twist.localRotation=limb.TwistRest;
        var start=limb.Upper.position;var delta=target-start;var d=delta.magnitude;
        if(d<.001f)return;
        var a=limb.UpperLength*_p5AvatarScale;var b=limb.LowerLength*_p5AvatarScale;
        var dir=delta/d;var reachable=Mathf.Clamp(d,Mathf.Abs(a-b)+.001f,a+b-.001f);
        var pole=Vector3.ProjectOnPlane(hint-start,dir);
        if(pole.sqrMagnitude<.00001f)pole=Vector3.ProjectOnPlane(_p5AvatarRoot.transform.forward,dir);
        var c=Mathf.Clamp((reachable*reachable+a*a-b*b)/(2f*reachable*a),-1f,1f);
        var joint=start+dir*(a*c)+pole.normalized*(a*Mathf.Sqrt(Mathf.Max(0,1f-c*c)));
        limb.Upper.rotation=Quaternion.FromToRotation(limb.Joint.position-start,joint-start)*limb.Upper.rotation;
        limb.Joint.rotation=Quaternion.FromToRotation(limb.End.position-limb.Joint.position,target-limb.Joint.position)*limb.Joint.rotation;
        if(endRotation.HasValue){
            var rest=limb.End.localRotation;limb.End.rotation=endRotation.Value;
            if(limb.Twist!=null){
                var change=limb.End.localRotation*Quaternion.Inverse(rest);
                var twist=P5AxialTwist(change,limb.End.localPosition.normalized);
                limb.Twist.localRotation=Quaternion.Slerp(Quaternion.identity,twist,limb.TwistFraction)*limb.TwistRest;
            }
        }
        limb.Goal=target;limb.Error=(limb.End.position-target).magnitude;
    }
    private void UpdateP5OfficialAvatar()
    {
        try{
            var source=_motionPlayerAnimation?.m_Animator?.transform;
            if(source==null||_xrWorldCamera==null){DestroyP5OfficialAvatar();return;}
            if(_p5AvatarRoot!=null&&source!=_p5AvatarPlayerSource){DestroyP5OfficialAvatar();_p5AvatarAttempted=false;}
            if(_p5AvatarRoot==null){
                if(_p5AvatarAttempted||_motionHandVisuals.Count<2)return;
                _p5AvatarAttempted=true;CreateP5OfficialAvatar(source);if(_p5AvatarRoot==null)return;
            }
            var head=_xrWorldCamera.transform;var floor=GameManager.GetPlayerTransform();if(floor==null)return;
            var direction=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if(direction.sqrMagnitude<.001f)direction=_p5AvatarRoot.transform.forward;
            var q=Quaternion.LookRotation(direction.normalized,Vector3.up);
            var offset=q*new Vector3(_p5AvatarEyeLocal.x,0,_p5AvatarEyeLocal.z)*_p5AvatarScale;
            _p5AvatarRoot.transform.SetPositionAndRotation(new Vector3(head.position.x,floor.position.y,head.position.z)-offset,q);
            var height=head.position.y-floor.position.y;
            _p5AvatarHips.localPosition=_p5AvatarHipsRest+Vector3.up*(Mathf.Min(0,height-_p5AvatarEyeHeight)/_p5AvatarScale);
            foreach(var leg in _p5AvatarLegs){
                var target=_p5AvatarRoot.transform.TransformPoint(leg.RestEndLocal);
                SolveP5AvatarLimb(leg,target,leg.Upper.position+_p5AvatarRoot.transform.forward*.4f);
            }
            foreach(var arm in _p5AvatarArms){
                MotionHandVisual hand=null;foreach(var h in _motionHandVisuals)if(h.Right==arm.Right){hand=h;break;}
                if(hand?.HasNativeWrist!=true||hand.HandObject?.activeInHierarchy!=true)continue;
                var target=hand.HandObject.transform.TransformPoint(hand.NativeWristLocal);
                var rotation=hand.HandObject.transform.rotation*hand.NativeWristRotation*arm.HandRetarget;
                var opening=hand.HandObject.transform.TransformPoint(arm.HandOpeningLocal);
                var normal=hand.HandObject.transform.TransformDirection(arm.HandOpeningNormal).normalized;
                rotation=Quaternion.FromToRotation(rotation*arm.Cuff.RestNormalInWrist,normal)*rotation;
                target=opening-rotation*(arm.Cuff.RestPointInWrist*_p5AvatarScale);
                arm.Clavicle.localRotation=arm.ClavicleRest;
                var reach=(arm.UpperLength+arm.LowerLength)*_p5AvatarScale-.003f;
                var delta=target-arm.Upper.position;
                if(delta.magnitude>reach){
                    var span=arm.Upper.position-arm.Clavicle.position;
                    var desired=span+delta.normalized*Mathf.Min(delta.magnitude-reach,.06f);
                    var shrug=Quaternion.FromToRotation(span,desired);
                    arm.Clavicle.rotation=Quaternion.RotateTowards(Quaternion.identity,shrug,25f)*arm.Clavicle.rotation;
                }
                // Drive the rendered seam, not just an unrelated wrist pivot.
                // Actual opening normal selects the anatomically reachable plane.
                var hint=opening-normal*(arm.LowerLength*_p5AvatarScale);
                for(var pass=0;pass<2;pass++){
                    SolveP5AvatarLimb(arm,target,hint,rotation);
                    SampleP5NativeCuff(arm.Cuff,out var actual,out var actualNormal);
                    if(Vector3.Dot(actualNormal,arm.End.rotation*arm.Cuff.RestNormalInWrist)<0)actualNormal=-actualNormal;
                    arm.CuffError=(actual-opening).magnitude;arm.CuffNormalError=Vector3.Angle(actualNormal,normal);
                    if(pass==0){target+=opening-actual;rotation=Quaternion.FromToRotation(actualNormal,normal)*rotation;}
                }
            }
        }catch(Exception e){
            if(!_p5AvatarFault){_p5AvatarFault=true;LoggerInstance.Warning($"P5-AVATAR fail-open {e.GetType().Name}:{e.Message}; tracked hands retained");}
            DestroyP5OfficialAvatar();
        }
    }
}
