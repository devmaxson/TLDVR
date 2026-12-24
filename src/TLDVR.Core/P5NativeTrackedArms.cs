using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5ArmChain
    {
        public bool Right;
        public Transform Upper,Elbow,Wrist;
        public Quaternion UpperRest,ElbowRest,WristRest;
        public Vector3 ElbowRestPosition;
        public float UpperLength,ForeLength;
        public Vector3 Goal,ElbowGoal;
        public Vector3 ForeAxisInWrist;
        public float WristError;
        public P5ArmTwist[] Twists;
    }
    private sealed class P5ArmTwist
    {
        public Transform Bone;
        public Quaternion RestRotation;
        public Vector3 RestPosition;
        public float Fraction;
        public bool Upper;
    }
    private static Quaternion P5AxialTwist(Quaternion delta,Vector3 axis)
    {
        // Swing belongs to the analytic joint solve. Distribute only actual
        // pronation around the measured limb axis through native skin bones.
        var d=Vector3.Dot(new Vector3(delta.x,delta.y,delta.z),axis);
        var v=axis*d;var length=Mathf.Sqrt(v.sqrMagnitude+delta.w*delta.w);
        if(length<.00001f)return Quaternion.identity;
        var q=new Quaternion(v.x/length,v.y/length,v.z/length,delta.w/length);
        return q.w<0?new Quaternion(-q.x,-q.y,-q.z,-q.w):q;
    }
    private GameObject _p5TrackedArmRoot;
    private Transform _p5TrackedArmSource;
    private int _p5TrackedArmAttemptedRig;
    private P5ArmChain[] _p5TrackedArmChains;
    private float _p5BodyReferenceEyeHeight;
    private readonly List<SkinnedMeshRenderer> _p5TrackedArmRenderers=new();
    private void DestroyP5NativeTrackedArms()
    {
        if(_p5TrackedArmRoot!=null)UnityEngine.Object.Destroy(_p5TrackedArmRoot);
        _p5TrackedArmRoot=null;_p5TrackedArmSource=null;_p5TrackedArmChains=null;_p5TrackedArmRenderers.Clear();
    }
    private void UpdateP5NativeTrackedArms()
    {
        var source=_motionPlayerAnimation?.m_Animator?.transform;
        if(source==null||_xrWorldCamera==null){DestroyP5NativeTrackedArms();return;}
        if(_p5TrackedArmRoot!=null&&_p5TrackedArmSource!=source)DestroyP5NativeTrackedArms();
        if(_p5TrackedArmRoot==null)
        {
            if(_motionHandVisuals.Count<2||_p5TrackedArmAttemptedRig==SafeInstanceId(source))return;
            _p5TrackedArmAttemptedRig=SafeInstanceId(source);CreateP5NativeTrackedArms(source);
            if(_p5TrackedArmRoot==null)return;
        }
        var head=_xrWorldCamera.transform;var feet=Il2Cpp.GameManager.GetPlayerTransform();if(feet==null)return;
        if(_p5BodyReferenceEyeHeight<=0)_p5BodyReferenceEyeHeight=head.position.y-feet.position.y;
        var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
        if(forward.sqrMagnitude<.001f)forward=_p5TrackedArmRoot.transform.forward;
        _p5TrackedArmRoot.transform.SetPositionAndRotation(new Vector3(head.position.x,head.position.y-_p5BodyReferenceEyeHeight,head.position.z),Quaternion.LookRotation(forward.normalized,Vector3.up));
        foreach(var arm in _p5TrackedArmChains)
        {
            var hand=_motionHandVisuals.FirstOrDefault(h=>h.Right==arm.Right&&h.HasNativeWrist&&h.HandObject?.activeInHierarchy==true);if(hand==null)continue;
            var target=hand.HandObject.transform.TransformPoint(hand.NativeWristLocal);arm.Goal=target;
            arm.Upper.localRotation=arm.UpperRest;arm.Elbow.localRotation=arm.ElbowRest;arm.Wrist.localRotation=arm.WristRest;arm.Elbow.localPosition=arm.ElbowRestPosition;
            foreach(var twist in arm.Twists){twist.Bone.localRotation=twist.RestRotation;twist.Bone.localPosition=twist.RestPosition;}
            var shoulder=arm.Upper.position;var delta=target-shoulder;var distance=delta.magnitude;if(distance<.001f)continue;
            var upper=arm.UpperLength;var fore=arm.ForeLength;
            // Visual adaptive upper-arm reach only; never move XR/collision or
            // native hand/forearm proportions. No whole-body scaling/mesh bake.
            if(distance>=upper+fore-.001f){upper=distance-fore+.002f;arm.Elbow.localPosition=arm.ElbowRestPosition*(upper/arm.UpperLength);}
            var dir=delta/distance;var side=_p5TrackedArmRoot.transform.right*(arm.Right?1f:-1f);
            var wristTarget=hand.HandObject.transform.rotation*hand.NativeWristRotation;
            // Pick the reachable elbow plane closest to the native wrist's
            // forearm direction. Fixed downward hints turned the sleeve into
            // an unrelated frame (83-114deg measured), despite exact endpoints.
            // Limb lengths and actual tracked wrist remain authoritative.
            var preferredElbow=target-wristTarget*arm.ForeAxisInWrist*fore;
            var pole=Vector3.ProjectOnPlane(preferredElbow-shoulder,dir);
            if(pole.sqrMagnitude<.0001f)pole=Vector3.ProjectOnPlane(side-_p5TrackedArmRoot.transform.up*.75f,dir);
            if(pole.sqrMagnitude<.001f)pole=Vector3.ProjectOnPlane(_p5TrackedArmRoot.transform.forward,dir);
            var cosine=Mathf.Clamp((distance*distance+upper*upper-fore*fore)/(2f*distance*upper),-1f,1f);
            var elbow=shoulder+dir*(upper*cosine)+pole.normalized*(upper*Mathf.Sqrt(Mathf.Max(0,1f-cosine*cosine)));arm.ElbowGoal=elbow;
            arm.Upper.rotation=Quaternion.FromToRotation(arm.Elbow.position-shoulder,elbow-shoulder)*arm.Upper.rotation;
            var upperAxis=(arm.Elbow.position-shoulder).normalized;
            var restPlane=Vector3.ProjectOnPlane(arm.Wrist.position-arm.Elbow.position,upperAxis);
            var targetPlane=Vector3.ProjectOnPlane(target-arm.Elbow.position,upperAxis);
            // The elbow is a native hinge. Orient its bend plane by rolling the
            // upper arm before the lower solve; otherwise the lower joint takes
            //42-44deg axial correction and twists the shoulder-weighted sleeve.
            // Signed angle keeps antiparallel planes on the same upper axis.
            if(restPlane.sqrMagnitude>.000001f&&targetPlane.sqrMagnitude>.000001f)
                arm.Upper.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(restPlane,targetPlane,upperAxis),upperAxis)*arm.Upper.rotation;
            var elbowUntwisted=arm.Elbow.rotation;
            arm.Elbow.rotation=Quaternion.FromToRotation(arm.Wrist.position-arm.Elbow.position,target-arm.Elbow.position)*arm.Elbow.rotation;
            var foreAxis=(arm.Wrist.position-arm.Elbow.position).normalized;
            var upperTwist=P5AxialTwist(arm.Elbow.rotation*Quaternion.Inverse(elbowUntwisted),upperAxis);
            var foreTwist=P5AxialTwist(wristTarget*Quaternion.Inverse(arm.Wrist.rotation),foreAxis);
            foreach(var twist in arm.Twists){
                if(twist.Upper)twist.Bone.localPosition=twist.RestPosition*(upper/arm.UpperLength);
                twist.Bone.rotation=Quaternion.Slerp(Quaternion.identity,twist.Upper?upperTwist:foreTwist,twist.Fraction)*twist.Bone.rotation;
            }
            arm.Wrist.rotation=wristTarget;arm.WristError=(arm.Wrist.position-target).magnitude;
        }
        foreach(var renderer in _p5TrackedArmRenderers)renderer.enabled=_sessionStarted&&!_inspectModeActive;
    }
    private void CreateP5NativeTrackedArms(Transform source)
    {
        var clothes=source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r!=null&&r.gameObject.activeInHierarchy&&r.sharedMesh!=null&&r.bones.Length>=20&&r.name!="WeightedCube"&&!r.name.Contains("Hand",StringComparison.OrdinalIgnoreCase)&&r.transform.IsChildOf(source)).ToArray();
        if(clothes.Length==0)return;
        _p5TrackedArmRoot=new GameObject("TLDVR-Native-Tracked-Arms");_p5TrackedArmRoot.hideFlags=HideFlags.HideAndDontSave;_p5TrackedArmRoot.layer=MotionHandsLayer;_p5TrackedArmSource=source;
        var bones=new Dictionary<int,Transform>();var names=new Dictionary<string,Transform>(StringComparer.Ordinal);
        Transform Clone(Transform original)
        {
            if(original==null||original==source)return _p5TrackedArmRoot.transform;
            var id=SafeInstanceId(original);if(bones.TryGetValue(id,out var ready))return ready;
            if(!original.IsChildOf(source))throw new InvalidOperationException("Native arm bone outside proven rig");
            var parent=Clone(original.parent);var go=new GameObject(original.name);go.layer=MotionHandsLayer;go.hideFlags=HideFlags.HideAndDontSave;
            var t=go.transform;t.SetParent(parent,false);t.localPosition=original.localPosition;t.localRotation=original.localRotation;t.localScale=original.localScale;bones[id]=t;names[original.name]=t;return t;
        }
        foreach(var original in clothes)
        {
            var t=Clone(original.transform);var renderer=t.gameObject.AddComponent<SkinnedMeshRenderer>();
            var sourceBones=original.bones;var palette=new Il2CppReferenceArray<Transform>(sourceBones.Length);for(var i=0;i<palette.Length;i++)palette[i]=Clone(sourceBones[i]);
            renderer.sharedMesh=original.sharedMesh;renderer.bones=palette;renderer.rootBone=Clone(original.rootBone);renderer.sharedMaterials=original.sharedMaterials;
            renderer.localBounds=new Bounds(Vector3.up*1.2f,new Vector3(3f,3f,3f));renderer.updateWhenOffscreen=true;renderer.shadowCastingMode=original.shadowCastingMode;renderer.receiveShadows=original.receiveShadows;_p5TrackedArmRenderers.Add(renderer);
        }
        var chains=new List<P5ArmChain>();
        foreach(var right in new[]{false,true})
        {
            var side=right?"Right":"Left";
            if(!names.TryGetValue(side+"ShoulderJoint",out var upper)||!names.TryGetValue(side+"ElbowJoint",out var elbow)||!names.TryGetValue(side+"WristJoint",out var wrist))throw new InvalidOperationException("Native arm chain missing");
            var twists=new List<P5ArmTwist>();
            foreach(var bone in names.Values.Where(b=>b.name.StartsWith(side,StringComparison.Ordinal)&&b.name.Contains("Twist",StringComparison.Ordinal))){
                var isUpper=bone.parent==upper;var isFore=bone.parent==elbow;if(!isUpper&&!isFore)continue;
                var start=isUpper?upper.position:elbow.position;var end=isUpper?elbow.position:wrist.position;var d=end-start;
                twists.Add(new P5ArmTwist{Bone=bone,RestRotation=bone.localRotation,RestPosition=bone.localPosition,Upper=isUpper,Fraction=Mathf.Clamp01(Vector3.Dot(bone.position-start,d)/d.sqrMagnitude)});
            }
            chains.Add(new P5ArmChain{Right=right,Upper=upper,Elbow=elbow,Wrist=wrist,UpperRest=upper.localRotation,ElbowRest=elbow.localRotation,WristRest=wrist.localRotation,ElbowRestPosition=elbow.localPosition,UpperLength=(elbow.position-upper.position).magnitude,ForeLength=(wrist.position-elbow.position).magnitude,Twists=twists.ToArray(),ForeAxisInWrist=Quaternion.Inverse(wrist.localRotation)*wrist.localPosition.normalized});
        }
        _p5TrackedArmChains=chains.ToArray();
        LoggerInstance.Msg($"P5-BODY native-arm-rig bones={bones.Count} renderers={clothes.Length} cameraWrites=False colliders=False torsoCoverage=unproved legCoverage=missing-native-rig");
    }
}
