using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.XR;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Native inventory remains the sole storage owner. These are physical
    // access targets, not cloned Gear, invisible world loot or a second inventory.
    private sealed class P5WeaponSlot
    {
        public GunType Type;
        public bool Pocket;
        public bool Shoulder,LeftShoulder;
        public float? ContactDepth;
        public string Name;
        public Vector3 Offset,Position;
        public GearItem Gear;
        public string Guid;
        public bool IdentityAssigned;
        public P5HudText Label;
        public UITexture Icon;
        public GearItem IconGear;
        public float NextIconRead;
        public bool FeedbackFault;
        public GameObject Model;
        public GearItem ModelGear;
        public readonly List<Mesh> ModelMeshes=new();
        public P5RifleSupport ModelContact;
        public Bounds ModelBounds;
        public Quaternion BodyRotation,ModelRotationBasis;
        public int Stores,Retrievals;
        public bool NearLeft,NearRight;
    }
    private readonly P5WeaponSlot[] _p5WeaponSlots={
        new(){Type=GunType.Revolver,Name="REVOLVER",Offset=new Vector3(.30f,.57f,-.10f)},
        new(){Type=GunType.FlareGun,Name="FLAREGUN",Offset=new Vector3(-.30f,.57f,-.10f)},
        new(){Type=GunType.Rifle,Name="RIFLE",Shoulder=true,Offset=new Vector3(.23f,.86f,-.48f)},
        new(){Type=GunType.Rifle,Name="LEFT_SHOULDER",Shoulder=true,LeftShoulder=true,Offset=new Vector3(-.23f,.86f,-.48f)}
    };
    private static bool SlotAcceptsGear(P5WeaponSlot slot,GearItem gear)
    {
        if(!gear)return false;
        if(!slot.Shoulder)return gear.m_GunItem?.m_GunType==slot.Type;
        return gear.m_GunItem?.m_GunType==GunType.Rifle || IsBowGear(gear) ||
            gear.name is "GEAR_Hatchet" or "GEAR_HatchetImprovised";
    }
    private bool CanStoreAtSlot(P5WeaponSlot slot,GearItem gear) =>
        !P5OwnsInventoryGear(slot.Gear) || slot.Gear==gear ||
        (handTrial && !viewOnly && slot.Shoulder && !slot.LeftShoulder && !IsGearOwnedByEitherVrHand(slot.Gear)) ||
        (slot.LeftShoulder && IsBowGear(gear) && slot.Gear.m_GunItem?.m_GunType==GunType.Rifle &&
         !IsGearOwnedByEitherVrHand(slot.Gear));

    private bool AtSlot(P5WeaponSlot slot, Vector3 hand, GearItem gear){
        if((slot.Position-hand).sqrMagnitude<=.16f*.16f)return true;
        if(!slot.Shoulder || !_xrWorldCamera || !SlotAcceptsGear(slot,gear) ||
           _gripCalibrationPoses.ContainsKey(P5WeaponSlotKey(slot)))return false;
        // Allow an over-shoulder release before the generic backpack plane.
        var head=_xrWorldCamera.transform;
        var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
        if(forward.sqrMagnitude<.001f)return false;
        var local=Quaternion.Inverse(Quaternion.LookRotation(forward,Vector3.up))*(hand-head.position);
        float side=slot.LeftShoulder?-local.x:local.x;
        return side>.085f && side<.46f && local.y>-.36f && local.y<.20f && local.z<-.035f && local.z>-.52f;
    }

    // A native release may go directly to the backpack while the bow is
    // winding down. Bind the shortcut only after native unequip succeeds.
    private void BindReturnedBow(GearItem bow,Vector3 release)
    {
        if(_p5SlotFault || !bow || !IsBowGear(bow))return;
        try{
            if(!P5OwnsInventoryGear(bow) || GameManager.GetPlayerManagerComponent()?.m_ItemInHands==bow ||
               !UpdateP5SlotBodyFrame())return;
            foreach(var slot in _p5WeaponSlots){
                // The native fallback must honour a right-side return even without
                // the technical pack. Keep the legacy left-only rule outside this trial.
                if(!slot.Shoulder || (slot.LeftShoulder ? technicalStrap : !handTrial || viewOnly))continue;
                if(!CanStoreAtSlot(slot,bow) || !AtSlot(slot,release,bow))continue;
                AssignWeaponSlot(slot,bow);
                slot.Stores++;
                return;
            }
        }catch(Exception e){
            _p5SlotFault=true;
            LoggerInstance.Warning("Bow shortcut disabled: "+e.GetType().Name);
        }
    }

    private static int SlotClip(GearItem gear)=>gear?.m_GunItem?.NumRoundsInClip()??0;
    private int strapInventoryCount=-1;
    private GearItem displacedLeft;
    private void ForgetWeaponHint(P5WeaponSlot slot){
        foreach(var mechanism in _p5FirearmMechanisms.Values)
            if(mechanism.Slot==slot.Name)mechanism.Slot=null;
    }
    private void SetTechnicalStrap(bool present){
        if(present==technicalStrap)return;
        technicalStrap=present;
        displacedLeft=null;
        if(!present)return;
        var left=_p5WeaponSlots[3];
        // Move only a shortcut. Ownership and the native clip never change.
        if(P5OwnsInventoryGear(left.Gear) && !IsGearOwnedByEitherVrHand(left.Gear))displacedLeft=left.Gear;
        var key=P5WeaponSlotKey(left);
        if(slotWait==key || _p5SlotDragKey==key)ResetSlotHold();
        _p5SlotCalibrationFrames.Remove(key);
        ForgetWeaponHint(left);
        left.Gear=null;left.Guid=null;left.IdentityAssigned=false;
        left.NearLeft=left.NearRight=false;
        DestroyP5SlotModel(left);
        if(left.Label?.Root)left.Label.Root.SetActive(false);
    }
    private void AssignWeaponSlot(P5WeaponSlot slot,GearItem gear){
        if(slot.Gear!=gear)ForgetWeaponHint(slot);
        if(gear==displacedLeft)displacedLeft=null;
        foreach(var other in _p5WeaponSlots){
            if(other==slot || other.Gear!=gear)continue;
            other.Gear=null;other.Guid=null;other.IdentityAssigned=false;
        }
#if !WINTERMUTE
        gear.ForceGUIDSetup();
#else
        // Preserve the saved legacy identity, including objects without a GUID.
#endif
        slot.Gear=gear;slot.Guid=P5NativeWeaponIdentity(gear);slot.IdentityAssigned=!string.IsNullOrEmpty(slot.Guid);
        if(gear.m_GunItem)P5Mechanism(gear).Slot=slot.Name;
    }
    private float _p5NextSlotInventoryRead;
    private PhysicalHandGrabState _p5SlotPendingHand;
    private GearItem _p5SlotPendingGear;
    private bool _p5SlotPendingReleased;
    private float _p5SlotPendingUntil;
    private int _p5SlotPendingClip;
    private bool _p5SlotFault;
    private PhysicalHandGrabState _p5UiFirearmHand;
    private GearItem _p5UiFirearmGear;

    private PhysicalHandGrabState ResolveP5UiNativeEquipOwner(GearItem equipped)
    {
        var hand=_p5UiFirearmHand;var gear=_p5UiFirearmGear;
        _p5UiFirearmHand=null;_p5UiFirearmGear=null;
        // Native Inventory may automatically re-equip its last item on close.
        // Retain only that exact Gear's prior tracked hand, never a new selection.
        return hand!=null&&gear!=null&&equipped==gear&&!HandOwnsItem(hand)?hand:null;
    }

    private void ClearP5SlotReservation()
    {
        _p5SlotPendingHand=null;_p5SlotPendingGear=null;_p5SlotPendingReleased=false;
    }
    private void ClearP5WeaponSlots()
    {
        ResetSlotHold();_p5SlotCalibrationFrames.Clear();
        ClearP5UtilitySlot();ClearChestLight();displacedLeft=null;strapInventoryCount=-1;
        _p5UiFirearmHand=null;_p5UiFirearmGear=null;
        ClearP5SlotReservation();
        foreach(var slot in _p5WeaponSlots){DestroyP5SlotModel(slot);if(slot.Label?.Root!=null)UnityEngine.Object.Destroy(slot.Label.Root);slot.Label=null;slot.Icon=null;slot.IconGear=null;slot.NextIconRead=0;slot.FeedbackFault=false;slot.NearLeft=false;slot.NearRight=false;slot.Gear=null;slot.Guid=null;slot.IdentityAssigned=false;}
        _p5NextSlotInventoryRead=0;
    }
    // Current native PDID is the authoritative identity. m_Guid is the legacy
    // serialized ID and can legitimately be null for every inventory firearm.
    private static string P5NativeWeaponIdentity(GearItem gear)=>gear==null?null:ObjectGuid.GetGuidFromGameObject(gear.gameObject,false);
    // A validated slot hint avoids traversing every IL2CPP inventory entry for
    // each holster, every frame. Never cache the ownership decision itself.
    private readonly Dictionary<int,int> _p5InventoryHints=new();
    private bool P5OwnsInventoryGear(GearItem gear)
    {
        if(!TryGetLiveGearItem(gear,out var live)||!live.m_InPlayerInventory)return false;
        var inventory=GameManager.GetInventoryComponent();
        if(inventory?.m_Items==null)return false;
        var items=inventory.m_Items;
        var id=live.GetInstanceID();
        var count=items.Count;
        if(_p5InventoryHints.TryGetValue(id,out var hint) && (uint)hint<(uint)count && items[hint]?.m_GearItem==live)
            return true;
        for(int i=0;i<count;i++){
            if(items[i]?.m_GearItem!=live)continue;
            if(_p5InventoryHints.Count>=48)_p5InventoryHints.Clear();
            _p5InventoryHints[id]=i;
            return true;
        }
        _p5InventoryHints.Remove(id);
        return false;
    }
    private bool UpdateP5SlotBodyFrame()
    {
        if(!TryP5BodyFrame(out var origin,out var rotation,out var eyeHeight))return false;
        foreach(var slot in _p5WeaponSlots){
            if(slot.LeftShoulder && technicalStrap)continue;
            if (Mounted(GearMount(slot),out var surface)) {
                slot.Position=surface.Point;slot.BodyRotation=surface.Rotation;
                if(slot.Shoulder){
                    slot.Position=CalibrateP5SlotPoint(P5WeaponSlotKey(slot),
                        surface.Point+rotation*new Vector3(slot.LeftShoulder?-.18f:.18f,.08f,0),rotation);
                }
                continue;
            }
            var offset=slot.Offset;offset.y=Mathf.Max(.35f,eyeHeight*offset.y);
            slot.Position=CalibrateP5SlotPoint(P5WeaponSlotKey(slot),origin+rotation*offset,rotation);slot.BodyRotation=rotation;
        }
        return true;
    }
    private void UpdateP5WeaponSlots()
    {
        if(slotWait!=null && (!_sessionFocused || _menuWasOpen || _inspectModeActive || _titleActive))ResetSlotHold();
        if(_p5SlotFault)return;
        try{
            if(!UpdateP5SlotBodyFrame())return;
            var pm=GameManager.GetPlayerManagerComponent();var inventory=GameManager.GetInventoryComponent();
            if(pm==null||inventory?.m_Items==null)return;
            if(Time.unscaledTime>=_p5NextSlotInventoryRead || inventory.m_Items.Count!=strapInventoryCount){
                strapInventoryCount=inventory.m_Items.Count;
                _p5NextSlotInventoryRead=Time.unscaledTime+1;
                bool foundPack=false;
                if(handTrial && !viewOnly)foreach(var entry in inventory.m_Items){
                    var g=entry?.m_GearItem;
                    if(g && g.m_InPlayerInventory && SafeGearName(g,null)=="GEAR_TechnicalBackpack"){foundPack=true;break;}
                }
                SetTechnicalStrap(foundPack);
                if(displacedLeft && !P5OwnsInventoryGear(displacedLeft))displacedLeft=null;
                foreach(var slot in _p5WeaponSlots){
                    if(slot.LeftShoulder && technicalStrap){
                        slot.Gear=null;slot.Guid=null;slot.IdentityAssigned=false;continue;
                    }
                    if(P5OwnsInventoryGear(slot.Gear)||IsGearOwnedByEitherVrHand(slot.Gear))continue;
                    slot.Gear=null;
                    // Rebind the native saved assignment when it is still
                    // present. An obsolete GUID must not make an owned rifle
                    // disappear from an otherwise empty shoulder slot.
                    var saved=_p5FirearmMechanisms.Values.FirstOrDefault(x=>x.Slot==slot.Name&&
                        SlotAcceptsGear(slot,x.Gear)&&P5OwnsInventoryGear(x.Gear)&&
                        !_p5WeaponSlots.Any(other=>other!=slot&&other.Gear==x.Gear));
                    if(saved!=null){AssignWeaponSlot(slot,saved.Gear);continue;}
                    GearItem fallback=null;
                    foreach(var item in inventory.m_Items){
                        var gear=item?.m_GearItem;
                        if(!SlotAcceptsGear(slot,gear)||!gear.m_InPlayerInventory||
                           _p5WeaponSlots.Any(other=>other!=slot&&other.Gear==gear))continue;
                        if(slot.IdentityAssigned && P5NativeWeaponIdentity(gear)==slot.Guid){fallback=gear;break;}
                        // Prefer the bow on an unassigned left shoulder.
                        if(slot.LeftShoulder && IsBowGear(gear) && !slot.IdentityAssigned){fallback=gear;break;}
                        if(fallback==null && (gear.m_GunItem || (slot.Shoulder && !slot.LeftShoulder && handTrial && !viewOnly)))fallback=gear;
                        if(slot.Shoulder && !slot.LeftShoulder && !slot.IdentityAssigned && gear.m_GunItem)fallback=gear;
                    }
                    if(fallback!=null)AssignWeaponSlot(slot,fallback);
                    else{slot.Guid=null;slot.IdentityAssigned=false;}
                }
            }
            bool visible=GetNativeStruggleView()==null&&!_menuWasOpen&&!_inspectModeActive&&_calibrationHand==null&&!IsGameObjectActive(_menuQuad);
            var head=_xrWorldCamera.transform;
            foreach(var slot in _p5WeaponSlots)UpdateP5SlotFeedback(slot,head,visible,pm);
            if(_p5SlotPendingHand!=null&&(_menuWasOpen||_inspectModeActive||_calibrationHand!=null||Time.unscaledTime>_p5SlotPendingUntil))
                ClearP5SlotReservation();
        }catch(Exception e){
            _p5SlotFault=true;ClearP5WeaponSlots();LoggerInstance.Warning($"P5-WEAPON-SLOTS fail-open: {e.GetType().Name}:{e.Message}");
        }
    }
    private void UpdateP5SlotFeedback(P5WeaponSlot slot,Transform head,bool visible,PlayerManager pm)
    {
        if(slot.FeedbackFault)return;
        if(slot.LeftShoulder && technicalStrap){if(slot.Model)slot.Model.SetActive(false);if(slot.Label?.Root)slot.Label.Root.SetActive(false);return;}
        try{
            var held=SlotAcceptsGear(slot,_rightPhysicalGrab.NativeEquippedItem??_rightPhysicalGrab.HeldItem)?_rightPhysicalGrab:
                SlotAcceptsGear(slot,_leftPhysicalGrab.NativeEquippedItem??_leftPhysicalGrab.HeldItem)?_leftPhysicalGrab:null;
            var heldGear=held?.NativeEquippedItem??held?.HeldItem;
            bool occupied=P5OwnsInventoryGear(slot.Gear)&&slot.Gear!=pm.m_ItemInHands&&!IsGearOwnedByEitherVrHand(slot.Gear);
            bool canStore=heldGear!=null&&CanStoreAtSlot(slot,heldGear)
                &&!HasP5SupportingOwner(held,held.Right?_leftPhysicalGrab:_rightPhysicalGrab);
            bool canRetrieve=occupied&&(!pm.ItemCanEquipInHands(slot.Gear)||pm.m_ItemInHands==null||IsP5IndependentPortableLight(pm.m_ItemInHands));
            bool left=visible&&_leftControllerTracked&&(!HandOwnsItem(_leftPhysicalGrab)||held==_leftPhysicalGrab)
                &&AtSlot(slot,_leftControllerAnchor.position,heldGear??slot.Gear);
            bool right=visible&&_rightControllerTracked&&(!HandOwnsItem(_rightPhysicalGrab)||held==_rightPhysicalGrab)
                &&AtSlot(slot,_rightControllerAnchor.position,heldGear??slot.Gear);
            // In hands-only a deep reach can expose unsupported belt and
            // shoulder models directly over a waiting container. Keep the
            // slot, the item being handled and all actual retrieval paths.
            bool previewBlocksBody=!trialFull && _containerPreview?.CurrentGear!=null
                && !_p5WristCalibrationActive && !left && !right;
            UpdateP5SlotModel(slot,visible&&occupied&&!previewBlocksBody);
            if((canStore||canRetrieve)&&left&&!slot.NearLeft)PulseControllerHaptics(false,.14f,.03f);
            if((canStore||canRetrieve)&&right&&!slot.NearRight)PulseControllerHaptics(true,.14f,.03f);
            slot.NearLeft=left;slot.NearRight=right;
            var delta=slot.Position-head.position;
            // A natural downward glance need not point within18degrees of the
            // invisible hip. Proximity also includes its matching held gun,
            // so actual stowing receives feedback, not only empty-hand retrieval.
            bool show=visible&&(_p5WristCalibrationActive||left||right);
            if(slot.Label==null&&show)slot.Label=CreateP5HudText("TLDVR-Native-Holster-"+slot.Name,420,45,22);
            if(slot.Label?.Root==null)return;
            slot.Label.Root.SetActive(show);if(!show)return;
            var preview=heldGear??slot.Gear;
            var name=preview?.GetBasicDisplayNameForInventoryInterfaces()??HudNative(slot.Type switch {
                GunType.Revolver=>"GAMEPLAY_Revolver", GunType.FlareGun=>"GAMEPLAY_FlareGun", _=>"GAMEPLAY_HuntingRifle"
            },slot.Name);
            slot.Label.Label.text=name+"\n"+HolsterHint(canStore,canRetrieve,occupied);
            slot.Label.Label.color=Color.white;slot.Label.Label.alpha=(left||right) ? .9f : .45f;
            slot.Label.Root.transform.SetPositionAndRotation(slot.Position,Quaternion.LookRotation(delta,head.up));
            slot.Label.Root.transform.localScale=Vector3.one*.0007f;
            // The real native firearm geometry is the stored representation.
            // Text is transient proximity guidance only; no Gear-icon overlay.
            if(slot.Icon!=null){UnityEngine.Object.Destroy(slot.Icon.gameObject);slot.Icon=null;}
        }catch(Exception e){
            slot.FeedbackFault=true;DestroyP5SlotModel(slot);
            if(slot.Label?.Root!=null)UnityEngine.Object.Destroy(slot.Label.Root);slot.Label=null;slot.Icon=null;
            LoggerInstance.Warning($"P5-SLOT-FEEDBACK visual unavailable for {slot.Type}; native storage remains active: {e.GetType().Name}:{e.Message}");
        }
    }
    private PhysicalHandGrabState ResolveP5SlotNativeEquipOwner(GearItem equipped)
    {
        var hand=_p5SlotPendingHand;
        return hand!=null&&equipped==_p5SlotPendingGear&&!HandOwnsItem(hand)&&Time.unscaledTime<=_p5SlotPendingUntil?hand:null;
    }
    private bool TryP5WeaponSlotGrip(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor,MotionButtonState grip)
    {
        if(_p5SlotFault||anchor==null||_menuWasOpen||_inspectModeActive||_calibrationHand!=null)return false;
        try{
            if(_p5SlotPendingHand==hand){
                _p5SlotPendingReleased|=grip.ReleasedThisFrame||!grip.Held;
                if(hand.NativeEquippedItem==_p5SlotPendingGear&&hand.NativeVisualBound){
                    if(SlotClip(hand.NativeEquippedItem)!=_p5SlotPendingClip)throw new InvalidOperationException("Native holster equip changed loaded ammo");
                    hand.NativeGripLatched=true;var released=_p5SlotPendingReleased;ClearP5SlotReservation();
                    if(released){if(!BeginPendingNativeRelease(hand))ReleaseNativeEquippedGrab(hand,true);return true;}
                    return false;
                }
                if(Time.unscaledTime<=_p5SlotPendingUntil)return true;
                ClearP5SlotReservation();
            }
            if(!UpdateP5SlotBodyFrame())return false;
            var heldItem=hand.NativeEquippedItem??hand.HeldItem;
            var slot=_p5WeaponSlots
                .Where(s=>!(s.LeftShoulder && technicalStrap))
                .Where(s=>heldItem==null ? P5OwnsInventoryGear(s.Gear) :
                    SlotAcceptsGear(s,heldItem)&&CanStoreAtSlot(s,heldItem))
                .OrderBy(s=>AtSlot(s,anchor.position,heldItem??s.Gear)?0:1)
                .ThenBy(s=>(s.Position-anchor.position).sqrMagnitude).FirstOrDefault();
            if(slot==null)return false;
            bool modelContact=false;
            if(grip.PressedThisFrame&&!HandOwnsItem(hand)){
                // Actual rendered native firearm contact, not a hidden point or
                // an ordinary P3 world-Gear exception. All native ownership
                // checks below still precede the sole native Equip transaction.
                var touched=_p5WeaponSlots.FirstOrDefault(s=>!(s.LeftShoulder && technicalStrap)&&s.Model?.activeInHierarchy==true&&s.ModelContact!=null
                    &&TryP5FirearmSupportContact(hand,s.ModelContact,out _));
                if(touched!=null){slot=touched;modelContact=true;}
            }
            if(!modelContact&&!AtSlot(slot,anchor.position,heldItem??slot.Gear))return false;
            var pm=GameManager.GetPlayerManagerComponent();
            if(pm==null||pm.GetControlMode()!=PlayerControlMode.Normal||pm.IsActionInProgress)return false;
            var owned=hand.NativeEquippedItem??hand.HeldItem;
            if(grip.ReleasedThisFrame&&SlotAcceptsGear(slot,owned)){
                if(HasP5SupportingOwner(hand,other))return false;
                if(!CanStoreAtSlot(slot,owned))return false; // occupied: normal Drop/backpack behavior survives.
                int clip=SlotClip(owned);
                if(hand.HeldItem){
                    if(!TryStowPhysicalItemAtStorage(hand,anchor,true))return false;
                }else{ClearP5ManualReload();StowNativeEquippedGrab(hand);}
                if(!P5OwnsInventoryGear(owned)||pm.m_ItemInHands==owned||SlotClip(owned)!=clip)
                    throw new InvalidOperationException("Native holster stow not committed; no secondary owner created");
                AssignWeaponSlot(slot,owned);slot.Stores++;
                LoggerInstance.Msg($"P5-WEAPON-SLOTS native-stow type={slot.Type} gear={SafeInstanceId(owned)} hand={hand.Right} clip={clip}");
                return true;
            }
            if(!grip.PressedThisFrame||HandOwnsItem(hand)||_p5SlotPendingHand!=null)return false;
            var source=slot.Gear;
            if(!P5OwnsInventoryGear(source)||!SlotAcceptsGear(slot,source)||source==pm.m_ItemInHands||IsGearOwnedByEitherVrHand(source))return false;
            if(!pm.ItemCanEquipInHands(source)){
                if(source.m_CantDropItem)return false;
                var world=source.Drop(1,false,false,false);
                if(!world || world.m_InPlayerInventory)return false;
#if !WINTERMUTE
                world.InitializeInteraction();world.transform.position=anchor.position;
#else
                world.transform.position=anchor.position;
#endif
                BeginPhysicalGrab(hand,anchor,world,suppressItemInfoPresentation:true);
                if(hand.HeldItem==world){slot.Retrievals++;hand.GripIntentUntil=0;return true;}
                if(!world.m_InPlayerInventory)pm.ProcessPickupItemInteraction(world,false,true,true);
                return true;
            }
            if((other?.NativeEquippedItem!=null||pm.m_ItemInHands!=null)&&!TryP5YieldNativePortableLight(other,hand))return false;
            if(pm.m_ItemInHands!=null||!pm.ItemCanEquipInHands(source)||!pm.IsReadyToEquip())return false;
            _p5SlotPendingHand=hand;_p5SlotPendingGear=source;_p5SlotPendingClip=SlotClip(source);
            _p5SlotPendingReleased=false;_p5SlotPendingUntil=Time.unscaledTime+3;
            pm.EquipItem(source,false); // Native eligibility, animation, clip and inventory identity.
            slot.Retrievals++;hand.GripIntentUntil=0;
            LoggerInstance.Msg($"P5-WEAPON-SLOTS native-equip-request type={slot.Type} gear={SafeInstanceId(source)} hand={hand.Right} clip={_p5SlotPendingClip}");
            return true;
        }catch(Exception e){
            ClearP5SlotReservation();LoggerInstance.Warning($"P5-WEAPON-SLOTS interaction rejected: {e.GetType().Name}:{e.Message}");return false;
        }
    }
}
