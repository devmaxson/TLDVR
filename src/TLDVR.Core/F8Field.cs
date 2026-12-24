using Il2Cpp;
using UnityEngine;
using SceneManager = UnityEngine.SceneManagement.SceneManager;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Private launcher only. Never infer consent from the scene or slot alone.
    private readonly bool _fieldRequested=Environment.GetEnvironmentVariable("TLDVR_F8_GROUND")=="sandbox8-mt-652"
        && Environment.GetEnvironmentVariable("TLDVR_F8_SERIES")=="1";
    private F8DropCycle _fieldCycle;
    private GearItem[] _fieldItems;
    private Dictionary<int,int> _fieldIndices;
    private GearItem _fieldLoose;
    private float _fieldCheck;
    private bool _fieldFailed;
    private int _fieldScene;

    private void ClearField()
    {
        _fieldArriving=null; _fieldCycle=null; _fieldItems=null; _fieldIndices=null; _fieldLoose=null;
        _fieldGrounded.Clear(); _fieldTouched.Clear();
        _fieldFailed=false; _fieldCheck=0;
    }
    private void FieldFault(Exception ex)
    {
        ClearField(); _fieldFailed=true;
        LoggerInstance.Warning("F8 test field paused: "+ex.Message);
    }
    private static bool InField() => SceneManager.GetActiveScene().name=="MountainTownRegion"
        && SaveGameSystem.GetCurrentSaveName()=="sandbox8";
    // TLD refuses to return a world device from native inventory. Keep
    // both field copies loose for inspection. No changes to native flags.
    private bool FieldDeviceGrip(PhysicalHandGrabState hand,GearItem gear)
    {
        if(!FieldInspection(gear) || !TryGetActiveGearLocalVisualBounds(gear,out var bounds))return false;
        var visual=_motionHandVisuals.FirstOrDefault(x=>x.Right==hand.Right);
        if(visual?.HasNativePalmFrame!=true || !visual.PoseRenderer)return false;
        if(!BindBroadSupport(hand,gear,visual))return false;
        var pose=hand.UtilityGrip;
        var basis=Quaternion.LookRotation(visual.NativePalmAlong,visual.NativePalmNormal);
        pose.ItemCentre=bounds.center;
        pose.HandRotation=basis;
        float half=Mathf.Abs(bounds.extents.y*gear.transform.lossyScale.y);
        pose.HandPoint=visual.NativePalmWrist+basis*new Vector3(0f,half+.024f,.086f);
        pose.Channels=new Vector3(.13f,.25f,-.21f);
        return true;
    }
    private GearItem _fieldArriving;
    // Return the non-inventory display to its own station and equip the
    // existing, non-droppable native device from the private inventory.
    private bool UseFieldDevice(PhysicalHandGrabState hand)
    {
        var prop=hand.HeldItem;
        if(!prop || prop.name is not ("GEAR_Camera" or "GEAR_HandheldShortwave") || !FieldInspection(prop) || !InField()) return false;
        try{
            var pm=GameManager.GetPlayerManagerComponent();
            var own=GameManager.GetInventoryComponent()?.GetBestGearItemWithName(prop.name);
            if(!pm || !own || own==prop || !own.m_InPlayerInventory || !own.m_CantDropItem ||
               pm.m_ItemInHands || !pm.ItemCanEquipInHands(own) || !pm.IsReadyToEquip() ||
               _fieldCycle==null || !_fieldIndices.TryGetValue(SafeInstanceId(prop),out int slot) ||
               _fieldCycle.Held!=SafeInstanceId(prop))return false;
            pm.EquipItem(own,false);
            return true;
        }catch(Exception e){FieldFault(e);return false;}
    }

    private PhysicalHandGrabState FieldDeviceOwner(GearItem equipped)
    {
        if(_fieldCycle==null || !equipped || equipped.name is not ("GEAR_Camera" or "GEAR_HandheldShortwave") ||
            !equipped.m_InPlayerInventory || !equipped.m_CantDropItem || !InField()) return null;
        try{
            var hand=FieldInspection(_rightPhysicalGrab.HeldItem)?_rightPhysicalGrab:_leftPhysicalGrab;
            var prop=hand.HeldItem;
            if(!FieldInspection(prop) || prop.name!=equipped.name || prop==equipped ||
               !_fieldIndices.TryGetValue(SafeInstanceId(prop),out int slot) ||
               _fieldCycle.Held!=SafeInstanceId(prop)) return null;
            int id=SafeInstanceId(prop);
            ReleasePhysicalGrab(hand,false,false);
            var position=F8FieldOrder.Rows[slot].Point+Vector3.up*.123f;
            var rb=prop.GetComponent<Rigidbody>();
            if(rb){rb.position=position;rb.WakeUp();}
            else prop.transform.position=position;
            FieldRelease(id,prop);
            LoggerInstance.Msg($"F8 {equipped.name} display returned. Native inventory device equipped.");
            return hand;
        }catch(Exception e){FieldFault(e);return null;}
    }

    private bool FieldInspection(GearItem gear)
    {
        if(!_fieldRequested || !gear || !gear.m_CantDropItem ||
            gear.name is not ("GEAR_Camera" or "GEAR_HandheldShortwave"))return false;
        return _fieldIndices!=null && _fieldIndices.ContainsKey(gear.GetInstanceID());
    }
    private bool FieldHandleInReach(Transform anchor,PhysicalHandGrabState giver)
    {
        if(_fieldCycle==null || !giver.HeldItem || _fieldCycle.Held!=SafeInstanceId(giver.HeldItem))return false;
        // A held saw has disabled world colliders and a pivot far from
        // the grip. In the field, accept a squeeze at the occupied handle.
        var grip=giver.Right?_rightControllerAnchor:_leftControllerAnchor;
        return grip && (anchor.position-grip.position).sqrMagnitude<.088f*.088f;
    }
    // These are cooking intermediates in TLD, not ordinary loose loot.
    // Only the 17 physical inspection copies in the validated F8 collection
    // need a contact shape. Never give a live cooking slot a rigidbody.
    private bool FieldIngredient(GearItem gear) =>
        _fieldRequested && _fieldIndices!=null && gear &&
        gear.name.StartsWith("GEAR_Uncooked",StringComparison.Ordinal) &&
        _fieldIndices.ContainsKey(gear.GetInstanceID()) && InField()
        && !gear.m_InPlayerInventory && !gear.IsInsideContainer() && !gear.IsAttachedToPlacePoint();

    private void FieldSurface(GearItem gear)
    {
        if (!FieldIngredient(gear)) return;
        foreach(var part in gear.GetComponentsInChildren<Collider>(false))
            if(part && part.enabled && !part.isTrigger) return;
        if(!TryGetActiveGearLocalVisualBounds(gear,out var local) ||
           local.size.x<.001f || local.size.y<.001f || local.size.z<.001f) return;
        var shape=gear.gameObject.AddComponent<BoxCollider>();
        shape.center=local.center;
        shape.size=local.size;
    }
    private void PrepareFieldGear(GearItem gear)
    {
        if(!gear || gear.m_InPlayerInventory || gear.IsInsideContainer() || gear.IsDummy() ||
            gear.IsAttachedToPlacePoint() || gear.NonInteractive || !gear.gameObject.activeInHierarchy ||
            gear.transform.IsChildOf(GameManager.GetPlayerTransform()))return;
        FieldSurface(gear);
        if(!gear.CanInteract)gear.InitializeInteraction();
    }
    private void TouchFieldGear(GearItem gear)
    {
        if(!_fieldRequested || _fieldFailed || !gear || (gear.CanInteract && !gear.m_CantDropItem))return;
        try{
            if(FieldCandidate(gear)>=0 && _fieldTouched.Add(gear.GetInstanceID()))PrepareFieldGear(gear);
        }catch(Exception e){FieldFault(e);}
    }
    private readonly HashSet<int> _fieldTouched=new();
    private int FieldCandidate(GearItem gear)
    {
        if(!_fieldRequested || _fieldFailed || !gear)return -1;
        try {
            if(!InField())return -1;
            var rows=F8FieldOrder.Rows;
            if(_fieldCycle==null){
                // One snapshot, before the first confirmed world grip moves it.
                var names=new Dictionary<string,int>(StringComparer.Ordinal);
                for(int i=0;i<rows.Length;i++)names.Add(rows[i].Name,i);
                if(!names.TryGetValue(gear.name,out int first) ||
                    (gear.transform.position-rows[first].Point).sqrMagnitude>=.65f*.65f)return -1;
                _fieldScene=SceneManager.GetActiveScene().handle;
                var all=new GearItem[rows.Length];
                foreach(var x in UnityEngine.Object.FindObjectsOfType<GearItem>()){
                    if(!x || x.m_InPlayerInventory || !names.TryGetValue(x.name,out int k))continue;
                    float dist=(x.transform.position-rows[k].Point).sqrMagnitude;
                    if(dist<.65f*.65f && (!all[k] || dist<(all[k].transform.position-rows[k].Point).sqrMagnitude))all[k]=x;
                }
                var byId=new Dictionary<int,int>();
                for(int i=0;i<all.Length;i++)if(all[i])byId.Add(all[i].GetInstanceID(),i);
                if(byId.Count!=rows.Length)throw new InvalidOperationException($"Unexpected layout {byId.Count}/{rows.Length}");
                _fieldIndices=byId; _fieldItems=all; _fieldCycle=new F8DropCycle(all.Length);
                foreach(var entry in rows)
                    if(entry.Name.StartsWith("GEAR_Uncooked",StringComparison.Ordinal))FieldSurface(all[names[entry.Name]]);
                LoggerInstance.Msg("F8 field verified "+byId.Count);
            }
            return _fieldIndices.TryGetValue(gear.GetInstanceID(),out int index)?index:-1;
        }catch(Exception e){FieldFault(e);return -1;}
    }
    private void FieldOwn(int k,GearItem gear,PhysicalHandGrabState hand,bool automatic)
    {
        if(k<0 || _fieldCycle==null)return;
        try {
            if(!gear || hand.HeldItem!=gear)return;
            _fieldGrounded.Remove(gear.GetInstanceID());
            _fieldCycle.Own(k,gear.GetInstanceID());
            _fieldLoose=null;
            LoggerInstance.Msg($"F8 field {(automatic?"given":"picked")} {k+1} {gear.name} count={_fieldCycle.Count} right={hand.Right}");
        }catch(Exception e){FieldFault(e);}
    }
    private void FieldRelease(int original,GearItem dropped)
    {
        if(_fieldCycle==null || original==0 || original!=_fieldCycle.Held)return;
        try {
            if(!dropped || dropped.m_InPlayerInventory)return;
            var id=dropped.GetInstanceID();
            _fieldCycle.Release(original,id);
            _fieldItems[_fieldCycle.Index]=dropped;
            _fieldIndices[id]=_fieldCycle.Index;
            _fieldPhase="released"; _fieldPolls=0;
            _fieldLoose=dropped; _fieldCheck=Time.realtimeSinceStartup+.05f;
            LoggerInstance.Msg($"F8 field released {dropped.name} #{id} awaiting ground");
        }catch(Exception e){FieldFault(e);}
    }
    private string _fieldPhase="waiting";
    private int _fieldPolls;
    private readonly HashSet<int> _fieldGrounded=new();
    private bool FieldSupported(GearItem loose)
    {
        if(!loose || !loose.gameObject.activeInHierarchy || loose.m_InPlayerInventory)return false;
        var body=loose.GetComponent<Rigidbody>();
        // Reject fast free fall. Horizontal motion on the snow is valid.
        if(body && !body.isKinematic && body.linearVelocity.y < -1.35f)return false;
        // A log can rest on an edge well away from its AABB centre. Probe
        // actual shape against the support without ever moving either body.
        var player=GameManager.GetPlayerTransform();
        _fieldPhase="no support";
        foreach(var part in loose.GetComponentsInChildren<Collider>()){
            if(!part || !part.enabled || part.isTrigger)continue;
            var bounds=part.bounds;
            var foot=bounds.center-Vector3.up*bounds.extents.y;
            var range=new Vector3(bounds.extents.x+.03f,.105f,bounds.extents.z+.03f);
            foreach(var support in Physics.OverlapBox(foot,range,Quaternion.identity,~0,QueryTriggerInteraction.Ignore)){
                if(!support || support.transform.IsChildOf(loose.transform) || support.transform.IsChildOf(player))continue;
                var other=support.GetComponentInParent<GearItem>();
                var rb=support.attachedRigidbody;
                if(other){
                    // Pile on the test ground. A hand, a falling neighbour or
                    // a previously untested prop is not a valid floor.
                    if(!_fieldGrounded.Contains(other.GetInstanceID()) || other.m_InPlayerInventory ||
                        IsGearOwnedByEitherVrHand(other) || (rb && !rb.isKinematic && !rb.IsSleeping()))continue;
                }else if(rb || support.GetComponentInParent<CharacterController>())continue;
                var a=part.transform;var b=support.transform;
                _fieldPhase="shape "+support.name;
                if(Physics.ComputePenetration(part,a.position-Vector3.up*.028f,a.rotation,
                    support,b.position,b.rotation,out var normal,out float depth) &&
                    normal.y>.52f && depth>.0001f && depth<.11f){
                    _fieldPhase="contact "+support.name;
                    return true;
                }
                // Some terrain/mesh pairs cannot supply a penetration normal.
                // Only a genuinely sleeping dynamic body can take this path.
                if(!other && body && !body.isKinematic && body.IsSleeping() &&
                    support.Raycast(new Ray(foot+Vector3.up*.19f,Vector3.down),out var hit,.27f)
                    && hit.normal.y>.65f && Mathf.Abs(hit.point.y-foot.y)<.082f){
                    _fieldPhase="rest "+support.name;
                    return true;
                }
            }
        }
        return false;
    }

    // Private 652-prop grip fixture only. Do not touch the normal scene LOD,
    // inventory, lights or collision. The authored array is immutable and the
    // series can bring a distant sample directly into the hand on any frame.
    private void AdvanceField()
    {
        if(_fieldCycle==null || _fieldCycle.Dropped==0 || Time.realtimeSinceStartup<_fieldCheck)return;
        try {
            float now=Time.realtimeSinceStartup;
            _fieldCheck=now+.06f;
            if(SceneManager.GetActiveScene().handle!=_fieldScene || !InField()){ClearField();return;}
            var pm=GameManager.GetPlayerManagerComponent();
            bool free=_sessionFocused && !GripSeriesPanelBlocked && !HasEncounterControl &&
                _leftControllerTracked && _rightControllerTracked && _rightControllerAnchor &&
                !_leftGripButton.Held && !_rightGripButton.Held && !_rightGripButton.ReleasedThisFrame &&
                !_leftGripButton.ReleasedThisFrame && !_leftPhysicalGrab.NativeReleasePending &&
                !_rightPhysicalGrab.NativeReleasePending && !HandOwnsItem(_leftPhysicalGrab) &&
                !HandOwnsItem(_rightPhysicalGrab) && pm && pm.GetControlMode()==PlayerControlMode.Normal &&
                !pm.IsActionInProgress && !pm.m_ItemInHands;
            if(!_fieldLoose || _fieldLoose.m_InPlayerInventory || !_fieldLoose.gameObject.activeInHierarchy){
                _fieldCycle.Dropped=0;_fieldLoose=null;return;
            }
            if(!_fieldCycle.Landed)_fieldPhase="moving";
            bool supported=!_fieldCycle.Landed && FieldSupported(_fieldLoose);
            if(++_fieldPolls==27)LoggerInstance.Msg($"F8 field waiting {_fieldPhase} focus={_sessionFocused} session={_sessionStarted} menu={_menuWasOpen} capture={HasEncounterControl} control={pm?.GetControlMode()}");
            int k=_fieldCycle.Next(now,supported,free);
            if(k<0){
                if(_fieldCycle.Dropped==0){_fieldLoose=null;LoggerInstance.Msg("F8 field complete");}
                return;
            }
            var gear=_fieldItems[k];
            _fieldGrounded.Add(_fieldLoose.GetInstanceID());
            LoggerInstance.Msg("F8 field ground confirmed "+_fieldLoose.name+" via "+_fieldPhase);
            _fieldLoose=null;
            PrepareFieldGear(gear);
            if(!IsPhysicalGrabCandidate(gear,0)) {
                LoggerInstance.Warning($"F8 field paused at {k+1} {gear?.name} active={gear?.gameObject?.activeInHierarchy} inventory={gear?.m_InPlayerInventory} interactive={gear?.CanInteract} hidden={gear?.NonInteractive} allowed={gear?.AllowedInInventory()}. Pick up another test object to resume.");
                return;
            }
            var hand=_rightPhysicalGrab;
            bool native=!FieldInspection(gear) && ShouldAutoNativeEquipFromVrGrab(gear);
            _fieldArriving=gear;
            try{ BeginPhysicalGrab(hand,_rightControllerAnchor,gear,false,native); }
            finally{ _fieldArriving=null; }
            if(hand.HeldItem!=gear){LoggerInstance.Warning($"F8 field grip unavailable at {k+1}");return;}
            hand.WaitForRecoveryGrip=true;
            FieldOwn(k,gear,hand,true);
            if(native && !hand.DirectToolActive && !TryActivateHeldPhysicalItem(hand,_rightControllerAnchor) && hand.HeldItem)
                ShowPhysicalItemInfo(hand.HeldItem,true,PhysicalItemInfoSource.WorldPickup);
            if(hand.HeldItem)hand.WaitForRecoveryGrip=true;
            if(hand.NativeEquippedItem)hand.NativeGripLatched=false;
        }catch(Exception e){FieldFault(e);}
    }
}
