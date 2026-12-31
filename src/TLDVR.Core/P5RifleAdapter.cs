using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class P5RifleSupport
    {
        public PhysicalHandGrabState Primary,SupportHand;
        public Transform Visual;
        public Vector3 SurfaceLocal;
        public Vector3[] SurfaceVertices;
        public P5SupportTriangle[] ContactTriangles;
        public P5SurfaceIndex ContactIndex;
        // A free palm and a supported palm must reach the same fore-end
        // triangles. The wider lookup is only a short retention grace zone.
        public const float StockContact = .039f;
        public bool ProjectStock(System.Numerics.Vector3 point,float scale,out System.Numerics.Vector3 nearest,bool grace=false)
            => ContactIndex.Nearest(point,(grace?.068f:StockContact)/scale,out nearest);
        public Vector3 ContactVectorLocal;
        public Vector3 ContactLocal,SecondaryHandContactLocal,ControllerContactLocal,PrimaryControllerContactLocal;
        public Vector3 AcquiredContactLocal,AcquiredPrimaryControllerContactLocal;
        public Quaternion SecondaryHandInPrimaryController=Quaternion.identity;
        public Quaternion SecondaryHandInController=Quaternion.identity;
        public Quaternion SecondaryHandInVisual=Quaternion.identity;
        public Vector3 PrimaryPosePositionInController;
        public Quaternion PrimaryPoseRotationInController=Quaternion.identity;
        public bool HasPrimaryPose;
        public Transform SecondaryHandRoot;
        public bool Held;
        public bool ReacquireNeedsGripRelease;
        public float InvalidSince=-1f,ReleaseAt;
        public Vector3 SupportAxis;
        public float RearStation,LockedDistance;
        public Vector3 SupportUp;
        private float[] stockBottom;
        private float step;

        // Sample the lower silhouette once per rifle generation. Work between
        // real triangle edges so a long piece of wood needs no extra vertices.
        public void PrepareStock(Vector3 up)
        {
            if(stockBottom!=null || SurfaceVertices==null || SurfaceVertices.Length<3)return;
            SupportUp=up;
            var axis=SupportAxis;
            RearStation=SurfaceVertices.Min(p=>Vector3.Dot(p,axis));
            var length=SurfaceVertices.Max(p=>Vector3.Dot(p,axis))-RearStation;
            if(length<.01f)return;
            step=length/64;
            var row=new float[65];
            Array.Fill(row,float.PositiveInfinity);
            void Edge(Vector3 a,Vector3 b){
                float x=(Vector3.Dot(a,axis)-RearStation)/step;
                float y=(Vector3.Dot(b,axis)-RearStation)/step;
                if(Mathf.Abs(y-x)<.00001f)return;
                float lo=Vector3.Dot(a,up),hi=Vector3.Dot(b,up);
                for(int i=Mathf.Max(0,Mathf.CeilToInt(Mathf.Min(x,y)-.0001f));i<=Mathf.Min(64,Mathf.Max(x,y)+.0001f);i++)
                    row[i]=Mathf.Min(row[i],Mathf.Lerp(lo,hi,(i-x)/(y-x)));
            }
            foreach(var tri in ContactTriangles){
                Edge(tri.A,tri.B);Edge(tri.B,tri.C);Edge(tri.C,tri.A);
            }
            for(int i=1;i<row.Length;i++)if(!float.IsFinite(row[i]))row[i]=row[i-1];
            for(int i=63;i>=0;i--)if(!float.IsFinite(row[i]))row[i]=row[i+1];
            if(float.IsFinite(row[0]))stockBottom=row;
        }
        public float Bottom(float station)
        {
            if(stockBottom==null)return 0;
            float x=Mathf.Clamp((station-RearStation)/step,0f,64f);
            int i=Mathf.Min((int)x,63);
            return Mathf.Lerp(stockBottom[i],stockBottom[i+1],x-i);
        }
        public bool Automatic,ProximityNeedsExit;
        public PhysicalHandGrabState ProximityCandidate;
        public float ProximitySince=-1f,ProximityLast=-1f,SupportClosure=.62f;
        public int ProximityHandId;
        public float Blend,LatchedAt,FarSince=-1;
        public bool IsRevolver => Primary?.NativeEquippedItem?.m_GunItem?.m_GunType==GunType.Revolver;
        public bool SmoothSupport => IsRevolver || Primary?.NativeEquippedItem?.m_GunItem?.m_GunType==GunType.Rifle;
        public float ReleaseStrength;
        public bool AnimateHand => SmoothSupport || Primary?.NativeEquippedItem?.m_GunItem?.m_GunType == GunType.FlareGun;
        public float Entry => AnimateHand ? Mathf.SmoothStep(0, 1, (Time.unscaledTime - LatchedAt) / .205f) : 1;
        public float HandBlend => Held ? Entry :
            ReleaseStrength * (1f - Mathf.SmoothStep(0, 1, (Time.unscaledTime - ReleaseAt) / .155f));
        public bool EndpointLogged;
        public float NextAcquireAttempt;
    }
    private P5RifleSupport _p5RifleSupport;
    private int _p5RifleVisualId;
    private bool _p5RifleFault;
    private PhysicalHandGrabState _p5RifleFireHand;
    private Transform _p5RifleFireSource;
    private Transform _p5RifleFireGripSource;
    private Quaternion _p5RifleFireAttachmentInGrip;
    private Transform _p5RifleFireParent;
    private Vector3 _p5RifleFirePosition;
    private Quaternion _p5RifleFireRotation;
    private int _p5RifleFireClip;
    private bool _p5RifleFireApplied;
    private Vector3 _p5RifleFireLastPosition;
    private Quaternion _p5RifleFireLastRotation=Quaternion.identity;
    private float _p5RifleFireRemaining,_p5RifleFireReturnStarted=-1f,_p5RifleFireReturnDuration;

    private void BeginP5RifleAuthoredFire(PhysicalHandGrabState h)
    {
        if (!IsP5RifleHand(h) || h.NativeSourceProp == null) return;
        var a=GameManager.GetPlayerAnimationComponent();
        var attachment=h.NativeWeapon==a?.m_EquippedFirstPersonWeaponShoulder
            ? a.m_ShoulderPropPoint?.transform
            : h.NativeWeapon==a?.m_EquippedFirstPersonWeaponLeftHand
                ? a.m_LeftPropPoint?.transform
                : h.NativeWeapon==a?.m_EquippedFirstPersonWeaponRightHand
                    ? a.m_RightPropPoint?.transform : null;
        if (attachment?.parent == null) return;
        // Capture the actual authored attachment's local baseline before the
        // animation advances. No camera/body world transform is transferred.
        // The rigid trigger mesh is the grip origin, not the animator's recoil
        // owner. Keep the proved native slot attachment as the motion source.
        _p5RifleFireHand=h; _p5RifleFireSource=attachment;
        _p5RifleFireGripSource=h.NativeSourceProp;
        _p5RifleFireAttachmentInGrip=Quaternion.Inverse(h.NativeSourceProp.rotation)*attachment.rotation;
        _p5RifleFireParent=attachment.parent;
        _p5RifleFirePosition=attachment.localPosition;
        _p5RifleFireRotation=attachment.localRotation;
        _p5RifleFireClip=0; _p5RifleFireApplied=false;
        _p5RifleFireLastPosition=Vector3.zero;_p5RifleFireLastRotation=Quaternion.identity;
        _p5RifleFireRemaining=0;_p5RifleFireReturnStarted=-1f;
    }
    private void ApplyP5RifleAuthoredFire(PhysicalHandGrabState h,ref Vector3 position,ref Quaternion rotation)
    {
        if (_p5RifleFireHand != h) return;
        try
        {
            var a=GameManager.GetPlayerAnimationComponent();
            var animator=a?.m_Animator;
            if (!IsP5RifleHand(h) || h.NativeSourceProp!=_p5RifleFireGripSource
                || _p5RifleFireSource?.parent != _p5RifleFireParent || animator==null)
            { _p5RifleFireHand=null; return; }
            var current=animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            var transition=animator.IsInTransition(0);
            var next=transition ? animator.GetNextAnimatorStateInfo(0).fullPathHash : 0;
            bool firing=a.GetState()==PlayerAnimation.State.Firing;
            if (_p5RifleFireClip==0 && firing)
                _p5RifleFireClip=transition ? next : current;
            if(_p5RifleFireReturnStarted<0&&!firing&&_p5RifleFireApplied){
                // Native66: after Fire completes, flat ToAiming motion enters
                // the source slot. Dropping that nonzero response at clip exit
                // snaps the VR gun15deg/32cm while native motion is only0.25deg.
                // Retain the last genuine Fire response and return it over the
                // remaining original clip time, never map flat shouldering.
                _p5RifleFireReturnStarted=Time.time;
                _p5RifleFireReturnDuration=Mathf.Max(.001f,Mathf.Max(Time.deltaTime,_p5RifleFireRemaining));
                LoggerInstance.Msg($"P5-RIFLE authored-fire-return frame={Time.frameCount} nativeRemaining={_p5RifleFireReturnDuration:F6} residualP={_p5RifleFireLastPosition.ToString("F7")} residualQ={_p5RifleFireLastRotation.ToString("F7")} cameraWrite=False");
            }
            if(_p5RifleFireReturnStarted>=0){
                float t=Mathf.Clamp01((Time.time-_p5RifleFireReturnStarted)/_p5RifleFireReturnDuration);
                float eased=t*t*(3f-2f*t);
                position+=rotation*Vector3.Lerp(_p5RifleFireLastPosition,Vector3.zero,eased);
                rotation*=Quaternion.Slerp(_p5RifleFireLastRotation,Quaternion.identity,eased);
                if(t>=1)_p5RifleFireHand=null;
                return;
            }
            if (_p5RifleFireClip==0 || (!firing
                && current!=_p5RifleFireClip && next!=_p5RifleFireClip))
            {
                _p5RifleFireHand=null; return;
            }
            var deltaQ=Quaternion.Inverse(_p5RifleFireRotation)*_p5RifleFireSource.localRotation;
            var deltaP=Quaternion.Inverse(_p5RifleFireRotation)*(_p5RifleFireSource.localPosition-_p5RifleFirePosition);
            if (!float.IsFinite(deltaP.x) || !float.IsFinite(deltaP.y) || !float.IsFinite(deltaP.z)
                || !float.IsFinite(deltaQ.x) || !float.IsFinite(deltaQ.y) || !float.IsFinite(deltaQ.z) || !float.IsFinite(deltaQ.w)) return;
            var state=transition&&next==_p5RifleFireClip?animator.GetNextAnimatorStateInfo(0):animator.GetCurrentAnimatorStateInfo(0);
            float remaining=state.length*(1f-Mathf.Clamp01(state.normalizedTime));
            if(float.IsFinite(remaining)&&remaining>0)_p5RifleFireRemaining=remaining;
            _p5RifleFireLastPosition=_p5RifleFireAttachmentInGrip*deltaP;
            _p5RifleFireLastRotation=_p5RifleFireAttachmentInGrip*deltaQ*Quaternion.Inverse(_p5RifleFireAttachmentInGrip);
            position+=rotation*_p5RifleFireLastPosition;
            rotation*=_p5RifleFireLastRotation;
            if (!_p5RifleFireApplied && (deltaP.sqrMagnitude>.000001f || Quaternion.Angle(deltaQ,Quaternion.identity)>.05f))
            {
                _p5RifleFireApplied=true;
                LoggerInstance.Msg($"P5-RIFLE authored-fire-applied frame={Time.frameCount} source={DescribeP5Object(_p5RifleFireSource)} parent={DescribeP5Object(_p5RifleFireParent)} clip={_p5RifleFireClip} nativeDeltaP={deltaP.ToString("F7")} nativeDeltaQ={deltaQ.ToString("F7")} cameraWrite=False");
            }
        }
        catch(Exception e) { _p5RifleFireHand=null; P5RifleFault(e); }
    }

    private static bool IsP5RifleHand(PhysicalHandGrabState h) => h?.NativeEquippedItem?.m_GunItem?.m_GunType == GunType.Rifle
        && h.NativeVisualBound && !h.NativeReleasePending;

    private bool TryP5RiflePrimary(out PhysicalHandGrabState hand)
    {
        hand = null;
        if (!_sessionStarted || _menuWasOpen || _inspectModeActive || IsGameObjectActive(_menuQuad)) return false;
        // Both native guns require AltFire Aim; FlareGun has its separately
        // proved native Fire gate. Support/recoil remain exact Rifle-only.
        bool AimHand(PhysicalHandGrabState candidate) => IsP5RifleHand(candidate)
            || (candidate?.NativeEquippedItem?.m_GunItem?.m_GunType == GunType.FlareGun
                && candidate.NativeVisualBound && !candidate.NativeReleasePending);
        var h = AimHand(_rightPhysicalGrab) ? _rightPhysicalGrab : AimHand(_leftPhysicalGrab) ? _leftPhysicalGrab : null;
        if (h == null || GameManager.GetPlayerManagerComponent()?.m_ItemInHands != h.NativeEquippedItem) return false;
        hand = h;
        return h.Right ? _rightControllerTracked : _leftControllerTracked;
    }
    private static void P5RifleAltFireHeldPostfix(MonoBehaviour __0, ref bool __result) => P5RifleAltFire(__0,ref __result,0);
    private static void P5RifleAltFirePressedPostfix(MonoBehaviour __0, ref bool __result)
    {
#if WINTERMUTE
        if(TryStoryPair(__0,true,ref __result))return;
#endif
        P5RifleAltFire(__0,ref __result,1);
    }
    private static void P5RifleAltFireReleasedPostfix(MonoBehaviour __0, ref bool __result) => P5RifleAltFire(__0,ref __result,2);
    private static void P5RifleAltFire(MonoBehaviour context,ref bool result, int edge)
    {
        var c = Instance;
        try
        {
            // The installed native weapon Aim query uses vp_FPSPlayer.
            // GameManager also queries AltFirePressed to place world Gear.
            // Never feed physical sight alignment into that unrelated owner:
            // native HasContext is true for BOTH and cannot arbitrate them.
            if (c == null || context?.TryCast<vp_FPSPlayer>() == null
                || !InputManager.HasContext(context)) return;
            c.SampleMotionControllerInput();
            c.UpdateP5DirectGunInput(context);
            if (!c.TryP5RiflePrimary(out var h))
            {
                c.UpdateP5RiflePhysicalAim(null);
                return;
            }
            c.UpdateP5RiflePhysicalAim(h);
            var b = h.Right ? c._rightPrimaryButton : c._leftPrimaryButton;
            var value = edge == 0 ? b.Held : edge == 1 ? b.PressedThisFrame : b.ReleasedThisFrame;
            if (h.NativeEquippedItem.m_GunItem.m_GunType == GunType.Rifle)
                value |= edge == 0 ? c._p5RiflePhysicalAim
                    : edge == 1 ? c._p5RiflePhysicalAimPressed : c._p5RiflePhysicalAimReleased;
            result |= value; // Native eligibility remains available; qualified guns only.
            if (edge==0 && c._p5DirectGunHand==h
                && h.NativeEquippedItem.m_GunItem.m_GunType != GunType.Rifle) result=true;
        }
        catch (Exception e) { c?.P5RifleFault(e); }
    }

    private bool TryP5RifleGeometry(PhysicalHandGrabState h, out Vector3 surfaceLocal, out Vector3[] surfaceVertices)
    {
        surfaceLocal = default;
        surfaceVertices = null;
        var v = h.NativeWeaponTransform;
        var source = h.NativeSourceProp;
        var rear = h.NativeWeapon?.m_RearSight;
        var muzzle = h.NativeWeapon?.m_BulletEmissionPoint?.transform;
        if (v == null || source == null || rear == null || muzzle == null) return false;
        var r = source.InverseTransformPoint(rear.position);
        var m = source.InverseTransformPoint(muzzle.position);
        var axis = m-r;
        if (axis.sqrMagnitude < .01f) return false;
        var center = (r+m)*.5f;
        var best = float.PositiveInfinity;
        var points = new List<Vector3>();
        // One bounded geometry extraction per detached generation, not a scene scan.
        // Actual baked surface in the forward half between rear sight and muzzle.
        foreach (var filter in v.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            // The signed/body mesh is the proved forward support geometry, not
            // an animated shell, bolt or FX child. Cache once per generation.
            if (mesh == null || !filter.gameObject.activeInHierarchy || !mesh.isReadable
                || !filter.name.EndsWith("-mesh_rifle",StringComparison.Ordinal)
                || mesh.vertexCount > 20000) continue;
            foreach (var vertex in mesh.vertices)
            {
                var p = v.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                var along = Vector3.Dot(p-r,axis)/axis.sqrMagnitude;
                if (along < .4f || along > .7f) continue;
                points.Add(p);
                var d = (p-center).sqrMagnitude;
                if (d < best) { best=d; surfaceLocal=p; }
            }
        }
        surfaceVertices = points.ToArray();
        return float.IsFinite(best) && surfaceVertices.Length > 0;
    }

    private bool TryUpdateP5RifleSupport(PhysicalHandGrabState hand, PhysicalHandGrabState other, Transform anchor, MotionButtonState grip)
    {
        try
        {
            var s = _p5RifleSupport;
            if (s?.Held == true && s.Primary != hand)
            {
                RefreshP5SupportHandGeneration(s);
                if(s.Automatic&&!s.SmoothSupport&&grip.PressedThisFrame){
                    s.Automatic=false;
                    LoggerInstance.Msg($"P5-SUPPORT explicit-grip-promotion frame={Time.frameCount} right={hand.Right} nativeOwner={SafeInstanceId(s.Primary?.NativeEquippedItem)}");
                }
                if (!IsP5SupportedGunHand(s.Primary) || s.Visual != s.Primary.NativeWeaponTransform || HandOwnsItem(hand)
                    || !KeepP5Support(s,grip)
                    || !IsP5SupportPhysicalReachValid(s) || !_leftControllerTracked || !_rightControllerTracked || _menuWasOpen || _inspectModeActive)
                {
                    EndP5SupportContact(s,"input-contact-or-mode-boundary");
                }
                else if(grip.PressedThisFrame&&TryP5RestoreRearPrimary(s))return true;
                return true;
            }
            if(s?.SupportHand==hand&&s.ReacquireNeedsGripRelease){
                if(!grip.Held || (Time.unscaledTime-s.ReleaseAt>.12f && P5SupportContactExited(s,anchor)))
                s.ReacquireNeedsGripRelease=false;
                return false;
            }
            if (HandOwnsItem(hand) || !IsP5SupportedGunHand(other)
                || other.NativeWeaponTransform == null || _p5RifleSupport?.Primary != other) return false;
            s = _p5RifleSupport;
            // Do not sample the outgoing curled fingers as new palm contact.
            if (s.SupportHand == hand && s.HandBlend > 0) return false;
            if(!grip.Held&&!P5ProximitySupportReady(hand)){
                if(s.ProximityCandidate==hand)ResetP5ProximityCandidate(s);
                return false;
            }
            // The controller pivot is not a hand contact. Match actual rendered
            // hand against real cached solid geometry at this Grip edge, with
            // the protected four samples/15mm span/3mm surface contract.
            if(!grip.PressedThisFrame&&Time.unscaledTime<s.NextAcquireAttempt)return false;
            s.NextAcquireAttempt=Time.unscaledTime+(grip.Held?.025f:.075f);
            if(!P5ProximityRearm(s,hand,anchor,grip))return false;
            if(!grip.Held&&(!s.HasPrimaryPose||!P5SupportControllerNearSurface(s,anchor))){ResetP5ProximityCandidate(s);return false;}
            var primaryHandContact = false;var contact=Vector3.zero;var actualHandContact=Vector3.zero;
            bool frontRifle=other.NativeEquippedItem.m_GunItem.m_GunType==GunType.Rifle
                &&!(_p5TransferredHold?.Hand==other&&_p5TransferredHold.ForeEnd);
            if(frontRifle){
                if(!TryP5RiflePalmSupport(hand,s,out contact,out actualHandContact)){ResetP5ProximityCandidate(s);return false;}
            }else{
                if(!TryP5IndexedContact(hand,s,out contact,.018f,2,.012f)){
                    if(!TryP5HandgunPalmSupportContact(hand,s,out contact)){ResetP5ProximityCandidate(s);return false;}
                    primaryHandContact=true;
                }
                actualHandContact=contact;
            }
            // Native mechanical contact has priority over automatic support.
            // Otherwise proximity can attach the original support skin during
            // a released-input approach, before the fresh Trigger edge. That
            // attached skin no longer occupies the approaching controller's
            // real part contact, so the mechanism edge is lost. Keep the free
            // hand free at an actual bolt/cylinder/barrel/extractor contact.
            // An open Revolver extractor requires Grip already held before a
            // fresh Trigger. Do not attach a support pose at that actual rod
            // contact during its deliberate Grip approach either (run488).
            // Ordinary Grip support and every existing contact limit remain.
            var mechanism=_p5ManualReload;
            if(mechanism?.Primary==other&&mechanism.Root==s.Visual
                &&(!grip.Held&&TryP5MechanismContact(hand,mechanism.Contact,out _)
                    ||mechanism.Type==GunType.Revolver&&mechanism.Amount>=.96f
                        &&mechanism.ExtractorContact!=null
                        &&TryP5MechanismContact(hand,mechanism.ExtractorContact,out _))){
                ResetP5ProximityCandidate(s);return false;
            }
            var primaryAnchor = other.Right ? _rightControllerAnchor : _leftControllerAnchor;
            s.ContactVectorLocal = Quaternion.Inverse(s.Visual.rotation)*(anchor.position-primaryAnchor.position);
            if (s.ContactVectorLocal.sqrMagnitude < .000001f) return false;
            var secondaryVisual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
            if(secondaryVisual==null)return false;
            if(!grip.Held&&!ConfirmP5ProximityContact(s,hand,secondaryVisual))return false;
            s.ReleaseStrength=0;
            s.Automatic=s.IsRevolver||!grip.Held;s.LatchedAt=Time.unscaledTime;s.FarSince=-1;s.ProximityNeedsExit=false;ResetP5ProximityCandidate(s);
            s.ContactLocal=s.Visual.InverseTransformPoint(contact);
            s.AcquiredContactLocal=s.ContactLocal; s.LockedDistance=0;
        s.InvalidSince=-1f;
        s.SupportAxis=frontRifle && other.NativeWeapon?.m_BulletEmissionPoint && other.NativeSourceProp
            ? other.NativeSourceProp.InverseTransformDirection(other.NativeWeapon.m_BulletEmissionPoint.transform.forward).normalized
            : Vector3.zero;
            if(frontRifle && s.SupportAxis.sqrMagnitude>.9f && s.SurfaceVertices is {Length:>0})
                s.PrepareStock(other.NativeSourceProp.InverseTransformDirection(other.NativeWeapon.m_BulletEmissionPoint.transform.up).normalized);
            s.SecondaryHandRoot=secondaryVisual.HandObject.transform;
            s.SecondaryHandContactLocal=s.SecondaryHandRoot.InverseTransformPoint(actualHandContact);
            s.SecondaryHandInVisual=Quaternion.Inverse(s.Visual.rotation)*s.SecondaryHandRoot.rotation;
            s.ControllerContactLocal=Quaternion.Inverse(anchor.rotation)*(contact-anchor.position);
            s.SecondaryHandInController=Quaternion.Inverse(anchor.rotation)*s.SecondaryHandRoot.rotation;
            s.PrimaryControllerContactLocal=Quaternion.Inverse(primaryAnchor.rotation)*(contact-primaryAnchor.position);
            s.AcquiredPrimaryControllerContactLocal=s.PrimaryControllerContactLocal;
            s.SecondaryHandInPrimaryController=Quaternion.Inverse(primaryAnchor.rotation)*s.SecondaryHandRoot.rotation;
            if(!s.HasPrimaryPose)CaptureP5SupportPrimaryPose(other,primaryAnchor,s.Visual.position,s.Visual.rotation);
            s.SupportHand=hand;s.Held=true; s.EndpointLogged=false;
            if(TryP5RestoreRearPrimary(s))return true;
            PulseControllerHaptics(hand.Right,.18f,.035f);
            LoggerInstance.Msg($"P5-SUPPORT acquired frame={Time.frameCount} primary={(other.Right?"right":"left")} source={(frontRifle?"native-palmar-foreend":primaryHandContact?"primary-gripping-hand":"native-grip-mesh")} nativeOwner={SafeInstanceId(other.NativeEquippedItem)} automatic={s.Automatic} gripHeld={grip.Held}");
            hand.GripIntentUntil=0f;
            ;
            return true;
        }
        catch (Exception e) { P5RifleFault(e); return false; }
    }

    private void ApplyP5RifleSupport(PhysicalHandGrabState h, Transform controller, ref Vector3 position, ref Quaternion rotation)
    {
        try
        {
            var s = _p5RifleSupport;
            if (s?.Primary != h || s.Visual != h.NativeWeaponTransform) return;
            var opposite = h.Right ? _leftControllerAnchor : _rightControllerAnchor;
            var grip = h.Right ? _leftGripButton : _rightGripButton;
            // Idle/pending proximity is not a held contact to release. Clearing
            // it here every LateUpdate prevents the unchanged confirmation
            // window from ever reaching its second valid contact sample.
            if (s.Held&&(!IsP5SupportedGunHand(h) || !KeepP5Support(s,grip)
                || !IsP5SupportPhysicalReachValid(s) || (h.Right ? !_leftControllerTracked : !_rightControllerTracked)))EndP5SupportContact(s,"late-physical-boundary");
            s.Blend=s.Held?1f:0f;
            if (s.Blend <= 0f) return;
            // HUMAN172: a handgun's real grip contact is optional support, not
            // a fore-end lever. Retain the proved contact/release state and
            // primary owner, but never steer its muzzle from off-hand position.
            // Rifle keeps its actual two-controller fore-end orientation.
            if (h.NativeEquippedItem.m_GunItem.m_GunType != GunType.Rifle) return;
            // Never read a hand which the previous LateUpdate constrained back
            // onto this weapon. That creates a closed visual feedback loop.
            // Controllers are the sole independent tracking inputs. Preserve the
            // primary grip pivot; the fore-end supplies bounded swing, not position.
            var pivot=controller.position;
            if(_p5TransferredHold?.Hand!=h&&_p5PrimaryGripGeometry.TryGetValue(h.Right,out var primaryFit)&&primaryFit.Visual==s.Visual)
                pivot=position+rotation*Vector3.Scale(primaryFit.GripLocal,s.Visual.lossyScale);
            // Solve the actual material point in THIS incoming primary pose.
            // An acquisition can occur while a previous support solution is
            // visible. Its cached controller-frame direction is therefore not
            // the direction of the next unmodified primary pose. Reusing that
            // direction produced the measured19.9-degree reacquisition offset.
            var material=position+rotation*Vector3.Scale(s.ContactLocal,s.Visual.lossyScale)-pivot;
            var vector=opposite.position+opposite.rotation*s.ControllerContactLocal-pivot;
            if(vector.sqrMagnitude<.01f||material.sqrMagnitude<.01f)return;
            var correction=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(material,vector),s.Entry);
            position=pivot+correction*(position-pivot);rotation=correction*rotation;
        }
        catch (Exception e) { P5RifleFault(e); }
    }

    private PhysicalHandGrabState _p5RifleVisualOwner;
    private void EnsureP5RifleGeneration(PhysicalHandGrabState h)
{ if(!IsP5SupportedGunHand(h))return; try{var id=SafeInstanceId(h.NativeWeaponTransform);
                if(id!=_p5RifleVisualId || _p5RifleVisualOwner!=h){_p5RifleVisualId=id;_p5RifleVisualOwner=h;_p5RifleSupport=null;
                if(TryP5FirearmSupportGeometry(h,out var surface,out var points,out var triangles))_p5RifleSupport=new P5RifleSupport{Primary=h,Visual=h.NativeWeaponTransform,SurfaceLocal=surface,SurfaceVertices=points,ContactTriangles=triangles,ContactIndex=new P5SurfaceIndex(triangles),SupportClosure=GripProfiles.Resolve(h.NativeEquippedItem.name,false).MaximumHandClosure};}}
                catch(Exception e){P5RifleFault(e);} }    private void P5RifleFault(Exception e)
    {
        if (_p5RifleFault) return;
        _p5RifleFault=true;
        LoggerInstance.Warning($"P5-RIFLE fail-open fault={e.GetType().Name}:{e.Message}");
        _p5RifleSupport=null;
    }
}
