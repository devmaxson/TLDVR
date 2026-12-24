using Il2Cpp;
using TLDVR.FullBodyTrial;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // A single native FlareA supply access, independent of firearm assignments.
    // Inventory and PlayerManager remain the sole Gear/quantity authorities.
    private GearItem _p5UtilitySource,_p5UtilityModelSource,_p5UtilityPendingGear;
    private PhysicalHandGrabState _p5UtilityPendingHand;
    private float _p5UtilityNextRead,_p5UtilityPendingUntil;
    private bool _p5UtilityPendingReleased,_p5UtilityFault,_p5UtilityNearLeft,_p5UtilityNearRight;
    private Vector3 _p5UtilityPosition;
    private Quaternion _p5UtilityBodyRotation,_p5UtilityModelBasis=Quaternion.identity;
    private GameObject _p5UtilityModel;
    private Bounds _p5UtilityBounds;
    private float flareContactDepth;
    private readonly List<Mesh> _p5UtilityMeshes=new();
    private P5HudText _p5UtilityLabel;
    private int _p5UtilityRetrievals,_p5UtilityStores;
    private static bool IsP5UtilityFlare(GearItem gear)=>TryGetLiveGearItem(gear,out var live)
        &&SafeGearName(live,null)=="GEAR_FlareA"&&live.m_FlareItem?.IsFresh()==true;
    private void ClearP5UtilityPending(){_p5UtilityPendingHand=null;_p5UtilityPendingGear=null;_p5UtilityPendingReleased=false;}
    private void DestroyP5UtilityModel()
    {
        if(_p5UtilityModel!=null){_p5UtilityModel.SetActive(false);UnityEngine.Object.Destroy(_p5UtilityModel);}
        foreach(var mesh in _p5UtilityMeshes)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
        _p5UtilityMeshes.Clear();_p5UtilityModel=null;_p5UtilityModelSource=null;
    }
    private void ClearP5UtilitySlot()
    {
        DestroyP5UtilityModel();ClearP5UtilityPending();_p5UtilitySource=null;_p5UtilityNextRead=0;
        _p5UtilityNearLeft=_p5UtilityNearRight=false;
        if(_p5UtilityLabel?.Root!=null)UnityEngine.Object.Destroy(_p5UtilityLabel.Root);_p5UtilityLabel=null;
    }
    private bool UpdateP5UtilityFrame()
    {
        if(!TryP5BodyFrame(out var origin,out var rotation,out var height))return false;
        if (Mounted(TrialRig.Mount.RightChest,out var site)) {
            _p5UtilityPosition=site.Point; _p5UtilityBodyRotation=site.Rotation; return true;
        }
        // Opposite the fixed ammo side, above the hip slots and in front of the
        // torso. Native crouch/room-scale/body heading use the existing frame.
        _p5UtilityPosition=CalibrateP5SlotPoint(P5FlareSlotKey,origin+rotation*new Vector3(-P5AmmoBodySide()*.18f,height*.76f,.16f),rotation);
        _p5UtilityBodyRotation=rotation;return true;
    }
    private void BuildP5UtilityModel()
    {
        DestroyP5UtilityModel();var gear=_p5UtilitySource;
        if(!P5OwnsInventoryGear(gear)||!IsP5UtilityFlare(gear))return;
        var cap=gear.m_FlareItem.m_FlareCapMeshObject?.GetComponent<MeshFilter>();
        if(cap?.sharedMesh==null)return;
        var root=new GameObject("TLDVR-Native-Utility-Flare");root.hideFlags=HideFlags.HideAndDontSave;
        root.layer=MotionHandsLayer;root.SetActive(false);_p5UtilityModel=root;_p5UtilityModelSource=gear;
        bool any=false;var bounds=new Bounds();var filters=gear.GetComponentsInChildren<MeshFilter>(true);
        if(filters.Length>32)throw new InvalidOperationException("Unexpected native Flare world mesh hierarchy");
        foreach(var f in filters){
            var renderer=f.GetComponent<MeshRenderer>();var native=f.sharedMesh;
            if(renderer==null||native?.isReadable!=true||native.vertexCount==0||native.vertexCount>20000
                ||!IsActiveRelativeToRoot(f.transform,gear.transform))continue;
            if(f.name.Contains("Gradient",StringComparison.OrdinalIgnoreCase)||f.name.Contains("Glow",StringComparison.OrdinalIgnoreCase))continue;
            var basis=gear.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            var vertices=native.vertices.Select(v=>basis.MultiplyPoint3x4(v)).ToArray();
            var mesh=UnityEngine.Object.Instantiate(native);_p5UtilityMeshes.Add(mesh);mesh.hideFlags=HideFlags.HideAndDontSave;
            mesh.vertices=vertices;var normalBasis=basis.inverse.transpose;
            if(native.normals?.Length==vertices.Length)mesh.normals=native.normals.Select(v=>normalBasis.MultiplyVector(v).normalized).ToArray();
            mesh.RecalculateBounds();var child=new GameObject(f.name);child.hideFlags=HideFlags.HideAndDontSave;child.layer=MotionHandsLayer;
            child.transform.SetParent(root.transform,false);child.AddComponent<MeshFilter>().sharedMesh=mesh;
            child.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            foreach(var v in vertices){if(!any){bounds=new Bounds(v,Vector3.zero);any=true;}else bounds.Encapsulate(v);}
        }
        if(!any){DestroyP5UtilityModel();return;}
        var capCentre=gear.transform.InverseTransformPoint(cap.transform.TransformPoint(cap.sharedMesh.bounds.center));
        var axis=capCentre-bounds.center;if(axis.sqrMagnitude<.000025f){DestroyP5UtilityModel();return;}
        _p5UtilityBounds=bounds;_p5UtilityModelBasis=Quaternion.FromToRotation(axis.normalized,Vector3.up);
        root.transform.localScale=gear.transform.lossyScale;
        var fabricAxis=Quaternion.Inverse(_p5UtilityModelBasis)*Vector3.forward;
        flareContactDepth=float.NegativeInfinity;
        foreach(var part in _p5UtilityMeshes) foreach(var point in part.vertices)
            flareContactDepth=Mathf.Max(flareContactDepth,-Vector3.Dot(
                Vector3.Scale(point-bounds.center,root.transform.localScale),fabricAxis));
        // Mesh/material only: never clone Gear, colliders, native scripts, light,
        // particles, inventory payload, animator or a second physical item.
    }
    private void UpdateP5UtilitySlot()
    {
        if(_p5UtilityFault)return;
        try{
            if(!UpdateP5UtilityFrame())return;var pm=GameManager.GetPlayerManagerComponent();var inventory=GameManager.GetInventoryComponent();
            if(pm==null||inventory?.m_Items==null)return;
            if(Time.unscaledTime>=_p5UtilityNextRead){
                _p5UtilityNextRead=Time.unscaledTime+1;
                if(!IsP5UtilityFlare(_p5UtilitySource)||(!P5OwnsInventoryGear(_p5UtilitySource)&&!IsGearOwnedByEitherVrHand(_p5UtilitySource)))_p5UtilitySource=null;
                if(_p5UtilitySource==null)foreach(var item in inventory.m_Items){var gear=item?.m_GearItem;if(P5OwnsInventoryGear(gear)&&IsP5UtilityFlare(gear)&&!IsGearOwnedByEitherVrHand(gear)){_p5UtilitySource=gear;break;}}
            }
            bool visible=GetNativeStruggleView()==null&&!_menuWasOpen&&!_inspectModeActive&&_calibrationHand==null&&!IsGameObjectActive(_menuQuad);
            bool stored=P5OwnsInventoryGear(_p5UtilitySource)&&pm.m_ItemInHands!=_p5UtilitySource&&!IsGearOwnedByEitherVrHand(_p5UtilitySource);
            if(_p5UtilityModelSource!=_p5UtilitySource)DestroyP5UtilityModel();
            if(visible&&stored&&_p5UtilityModel==null)BuildP5UtilityModel();
            if (_p5UtilityModel!=null && Mounted(TrialRig.Mount.RightChest,out var touch)) {
                var q=touch.Rotation*Quaternion.AngleAxis(touch.Twist,Vector3.forward)*_p5UtilityModelBasis;
                var center=touch.Point+touch.Rotation*Vector3.forward*(flareContactDepth+.001f);
                _p5UtilityModel.transform.SetPositionAndRotation(center-q*Vector3.Scale(_p5UtilityBounds.center,_p5UtilityModel.transform.localScale),q);
                _p5UtilityModel.SetActive(visible&&stored);
            } else if(_p5UtilityModel!=null){var q=_p5UtilityBodyRotation*P5SlotRotation(P5FlareSlotKey)*_p5UtilityModelBasis;_p5UtilityModel.transform.SetPositionAndRotation(_p5UtilityPosition-q*Vector3.Scale(_p5UtilityBounds.center,_p5UtilityModel.transform.localScale),q);_p5UtilityModel.SetActive(visible&&stored);}
            bool Near(PhysicalHandGrabState hand,Transform anchor,bool tracked)=>visible&&tracked&&anchor!=null
                &&(!HandOwnsItem(hand)||IsP5UtilityFlare(hand.NativeEquippedItem))
                && (MountContext && !HandOwnsItem(hand) ? TouchesUtilityModel(anchor.position) : (anchor.position-_p5UtilityPosition).sqrMagnitude<.12f*.12f);
            var left=Near(_leftPhysicalGrab,_leftControllerAnchor,_leftControllerTracked);var right=Near(_rightPhysicalGrab,_rightControllerAnchor,_rightControllerTracked);
            if(left&&!_p5UtilityNearLeft)PulseControllerHaptics(false,.14f,.03f);if(right&&!_p5UtilityNearRight)PulseControllerHaptics(true,.14f,.03f);
            _p5UtilityNearLeft=left;_p5UtilityNearRight=right;
            if(_p5UtilityPendingHand!=null&&(!visible||Time.unscaledTime>_p5UtilityPendingUntil))ClearP5UtilityPending();
            bool showHint=left||right||(visible&&_p5WristCalibrationActive);
            if(_p5UtilityLabel==null&&showHint)_p5UtilityLabel=CreateP5HudText("TLDVR-Utility-Flare",420,45,22);
            if(_p5UtilityLabel?.Root!=null){_p5UtilityLabel.Root.SetActive(showHint);if(showHint){
                var held=IsP5UtilityFlare(_rightPhysicalGrab.NativeEquippedItem)?_rightPhysicalGrab.NativeEquippedItem:IsP5UtilityFlare(_leftPhysicalGrab.NativeEquippedItem)?_leftPhysicalGrab.NativeEquippedItem:null;
                var gear=held??_p5UtilitySource;_p5UtilityLabel.Label.text=(gear?.GetBasicDisplayNameForInventoryInterfaces()??HudNative("GAMEPLAY_Flare","Flare"))+"\n"+HolsterHint(held!=null,stored,false,MountContext);
                _p5UtilityLabel.Root.transform.SetPositionAndRotation(_p5UtilityPosition,Quaternion.LookRotation(_p5UtilityPosition-_xrWorldCamera.transform.position,Vector3.up));_p5UtilityLabel.Root.transform.localScale=Vector3.one*.0007f;
            }}
        }catch(Exception e){_p5UtilityFault=true;ClearP5UtilitySlot();LoggerInstance.Warning($"P5-UTILITY fail-open: {e.GetType().Name}:{e.Message}");}
    }
    private PhysicalHandGrabState ResolveP5UtilityNativeEquipOwner(GearItem gear)=>gear!=null&&gear==_p5UtilityPendingGear
        &&_p5UtilityPendingHand!=null&&!HandOwnsItem(_p5UtilityPendingHand)&&Time.unscaledTime<=_p5UtilityPendingUntil?_p5UtilityPendingHand:null;
    private enum UtilityInput { None, Waiting, Draw }
    private sealed class UtilityPull {
        public GearItem Gear;
        public TrialRig.Mount Region;
        public string Fabric;
        public Vector3 Local;
    }
    private readonly UtilityPull[] utilityPulls={new(),new()};

    private bool TouchesUtilityModel(Vector3 point)
    {
        if (_p5UtilityModel?.activeInHierarchy!=true) return false;
        var t=_p5UtilityModel.transform;
        var local=t.InverseTransformPoint(point);
        var closest=t.TransformPoint(_p5UtilityBounds.ClosestPoint(local));
        return (point-closest).sqrMagnitude<=.024f*.024f;
    }

    private UtilityInput MountedUtilityInput(PhysicalHandGrabState hand,PhysicalHandGrabState other,
        Transform anchor,MotionButtonState grip,ClothMount site)
    {
        var pull=utilityPulls[hand.Right?1:0];
        if (!grip.Held || P5SmallTriggerState(hand.Right).Held || HandOwnsItem(other) ||
            !CanReachMount(site.Region,hand.Right) || _p5UtilityModel?.activeInHierarchy!=true) {
            pull.Gear=null;
            return UtilityInput.None;
        }
        var local=Quaternion.Inverse(site.Rotation)*(anchor.position-site.Point);
        if (pull.Gear==null) {
            if (!grip.PressedThisFrame || !TouchesUtilityModel(anchor.position) || !P5OwnsInventoryGear(_p5UtilitySource) ||
                GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,other?.HeldItem)!=null) return UtilityInput.None;
            pull.Gear=_p5UtilitySource;
            pull.Fabric=site.Fabric;
            pull.Region=site.Region;
            pull.Local=local;
            hand.GripIntentUntil=0;
            return UtilityInput.Waiting;
        }
        if (pull.Region!=site.Region || pull.Fabric!=site.Fabric || pull.Gear!=_p5UtilitySource) {
            pull.Gear=null;
            return UtilityInput.None;
        }
        if ((local-pull.Local).sqrMagnitude<.035f*.035f) return UtilityInput.Waiting;
        pull.Gear=null;
        return UtilityInput.Draw;
    }

    private bool TryP5UtilityGrip(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor,MotionButtonState grip)
    {
        if(_p5UtilityFault||anchor==null||_menuWasOpen||_inspectModeActive||_calibrationHand!=null)return false;
        try{
            if(_p5UtilityPendingHand==hand){
                _p5UtilityPendingReleased|=grip.ReleasedThisFrame||!grip.Held;
                if(hand.NativeEquippedItem==_p5UtilityPendingGear&&hand.NativeVisualBound){
                    hand.NativeGripLatched=true;var released=_p5UtilityPendingReleased;ClearP5UtilityPending();
                    if(released){if(!BeginPendingNativeRelease(hand))ReleaseNativeEquippedGrab(hand,true);return true;}return false;
                }
                if(Time.unscaledTime<=_p5UtilityPendingUntil)return true;ClearP5UtilityPending();
            }
            if(!UpdateP5UtilityFrame())return false;
            bool draw=grip.PressedThisFrame;
            if (Mounted(TrialRig.Mount.RightChest,out var cloth) && !HandOwnsItem(hand)) {
                var input=MountedUtilityInput(hand,other,anchor,grip,cloth);
                if (input==UtilityInput.Waiting) return true;
                if (input!=UtilityInput.Draw) return false;
                draw=true;
            } else if((anchor.position-_p5UtilityPosition).sqrMagnitude>.12f*.12f)return false;
            var pm=GameManager.GetPlayerManagerComponent();if(pm==null||pm.GetControlMode()!=PlayerControlMode.Normal||pm.IsActionInProgress)return false;
            if(grip.ReleasedThisFrame&&IsP5UtilityFlare(hand.NativeEquippedItem)){
                var owned=hand.NativeEquippedItem;StowNativeEquippedGrab(hand);
                if(!P5OwnsInventoryGear(owned)||pm.m_ItemInHands==owned)throw new InvalidOperationException("Native utility stow did not commit");
                _p5UtilitySource=owned;_p5UtilityStores++;return true;
            }
            if(!draw||HandOwnsItem(hand)||HandOwnsItem(other)||pm.m_ItemInHands!=null||_p5UtilityPendingHand!=null)return false;
            if(GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,other?.HeldItem)!=null)return false; // ordinary P3 world Gear wins.
            var source=_p5UtilitySource;if(!P5OwnsInventoryGear(source)||!IsP5UtilityFlare(source)||!pm.ItemCanEquipInHands(source)||!pm.IsReadyToEquip())return false;
            _p5UtilityPendingHand=hand;_p5UtilityPendingGear=source;_p5UtilityPendingReleased=false;_p5UtilityPendingUntil=Time.unscaledTime+3;
            pm.EquipItem(source,false);_p5UtilityRetrievals++;hand.GripIntentUntil=0;return true;
        }catch(Exception e){ClearP5UtilityPending();LoggerInstance.Warning($"P5-UTILITY interaction rejected: {e.GetType().Name}:{e.Message}");return false;}
    }
}
