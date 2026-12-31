using Il2Cpp;
using UnityEngine;
using UnityEngine.XR;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // One owned-ammo supply for the currently genuinely held native firearm.
    // Reserve by native Drop(1); insertion uses the existing native transaction.
    // The preview contains no GearItem/collider, ammo count or gameplay effects.
    private sealed class P5AmmoPouch
    {
        public PhysicalHandGrabState Primary,ReservedHand;
        public GearItem Gun,Source,ReservedRound;
        public GameObject Preview;
        public Vector3 BodyPosition;
        public bool BodyFrameValid;
        public P5RifleSupport Contact;
        public readonly List<Mesh> Meshes=new();
        public float NextInventoryRead;
        public int Available,Retrievals,Returns;
        public bool TriggerHeld;
    }
    private P5AmmoPouch _p5AmmoPouch;
    private bool _p5AmmoPouchFault;
    private void DestroyP5AmmoPouchPreview()
    {
        var p=_p5AmmoPouch;if(p==null)return;
        if(p.Preview!=null)UnityEngine.Object.Destroy(p.Preview);
        foreach(var mesh in p.Meshes)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
        p.Meshes.Clear();p.Preview=null;p.Contact=null;p.Source=null;
    }
    private bool P5ReturnOwnedRound(string reason)
    {
        var p=_p5AmmoPouch;var hand=p?.ReservedHand;
        if(p?.ReservedRound==null||hand?.HeldItem!=p.ReservedRound)return false;
        if(!TryGetLiveGearItem(p.ReservedRound,out var round))return false;
        var inventory=GameManager.GetInventoryComponent();var before=inventory.GetAmmoAvailableForWeapon(p.Gun);
        if(!CommitP5AmmoHandToNativeInventory(hand,round,reason))return false;
        if(inventory.GetAmmoAvailableForWeapon(p.Gun)!=before+1)throw new InvalidOperationException("Native reserved round return did not restore exactly one inventory unit");
        p.Returns++;p.ReservedRound=null;p.ReservedHand=null;p.TriggerHeld=false;p.NextInventoryRead=0;
        LoggerInstance.Msg($"P5-AMMO-POUCH return frame={Time.frameCount} reason={reason} nativePickup=True worldLootInfo=False");
        return true;
    }
    private void ClearP5AmmoPouch()
    {
        // A physically dropped/released round is already real world Gear and
        // must remain there. Only an actively owned reservation can be returned.
        try{P5ReturnOwnedRound("source-cleanup");}catch(Exception e){P5AmmoPouchFault(e);}
        DestroyP5AmmoPouchPreview();_p5AmmoPouch=null;
    }
    private void P5AmmoPouchFault(Exception e)
    {
        if(_p5AmmoPouchFault)return;_p5AmmoPouchFault=true;
        LoggerInstance.Warning($"P5-AMMO-POUCH fail-open {e.GetType().Name}:{e.Message}");
    }
    private void BuildP5AmmoPouchPreview(P5AmmoPouch p,GearItem source)
    {
        DestroyP5AmmoPouchPreview();p.Source=source;
        var prototype=source;
        // Actual native stack-sharing prefab chooses the single cartridge;
        // do not invent another ammo type, condition or unlimited supply.
        if(source.m_StackableItem?.m_ShareStackWithGear!=null)foreach(var peer in source.m_StackableItem.m_ShareStackWithGear){
            var gear=peer?.GetComponent<GearItem>();
            if(gear?.m_AmmoItem?.m_AmmoForGunType==p.Gun.m_GunItem.m_GunType&&gear.m_StackableItem?.m_DefaultUnitsInItem==1){prototype=gear;break;}
        }
        var filters=prototype.GetComponentsInChildren<MeshFilter>(true);
        if(filters.Length>12)throw new InvalidOperationException("Unexpected native ammo preview geometry");
        var triangles=new List<P5SupportTriangle>();
        p.Preview=new GameObject("TLDVR-Owned-Inventory-Ammo-Supply");p.Preview.hideFlags=HideFlags.HideAndDontSave;p.Preview.layer=MotionHandsLayer;
        // Flattened vertices are prototype-local. Apply the same independently
        // qualified native cartridge/world parity as the actual reserved Gear.
        var profile=GripProfiles.Resolve(prototype.name);
        p.Preview.transform.localScale=new Vector3(profile.WorldVisualScale*profile.WorldVisualHorizontalScale,
            profile.WorldVisualScale,profile.WorldVisualScale*profile.WorldVisualHorizontalScale);
        foreach(var f in filters){
            var renderer=f.GetComponent<MeshRenderer>();var native=f.sharedMesh;
            if(renderer==null||native==null||!native.isReadable||native.vertexCount>20000)continue;
            var vertices=native.vertices.Select(v=>prototype.transform.InverseTransformPoint(f.transform.TransformPoint(v))).ToArray();
            var indices=native.triangles.ToArray();
            var mesh=UnityEngine.Object.Instantiate(native);mesh.vertices=vertices;mesh.RecalculateBounds();p.Meshes.Add(mesh);
            var child=new GameObject(f.name);child.hideFlags=HideFlags.HideAndDontSave;child.layer=MotionHandsLayer;child.transform.SetParent(p.Preview.transform,false);
            child.AddComponent<MeshFilter>().sharedMesh=mesh;child.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            for(var i=0;i+2<indices.Length;i+=3){var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];
                var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);triangles.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=bounds});}
        }
        if(triangles.Count==0)throw new InvalidOperationException("Actual native single-ammo mesh unavailable");
        p.Contact=new P5RifleSupport{Primary=p.Primary,Visual=p.Preview.transform,ContactTriangles=triangles.ToArray(),ContactIndex=new P5SurfaceIndex(triangles.ToArray())};
    }
    private void UpdateP5AmmoPouch()
    {
        try{
            if(_p5AmmoPouch!=null)_p5AmmoPouch.BodyFrameValid=false;
            var primary=ResolveP5PrimaryGunOwner();
            if(primary==null||_xrWorldCamera==null){ClearP5AmmoPouch();return;}
            var player=GameManager.GetPlayerManagerComponent();var inventory=GameManager.GetInventoryComponent();if(player==null||inventory==null)return;
            if(_p5AmmoPouch==null)_p5AmmoPouch=new P5AmmoPouch{Primary=primary,Gun=primary.NativeEquippedItem};
            var p=_p5AmmoPouch;
            if(p.Primary!=primary||p.Gun!=primary.NativeEquippedItem){
                P5ReturnOwnedRound("weapon-change");DestroyP5AmmoPouchPreview();p.Primary=primary;p.Gun=primary.NativeEquippedItem;p.NextInventoryRead=0;
            }
            if(p.ReservedRound!=null&&p.ReservedHand?.HeldItem!=p.ReservedRound){
                // Native insertion/Stow already completed, or genuine physical
                // Drop left the round in the world. Never add it a second time.
                p.ReservedRound=null;p.ReservedHand=null;p.TriggerHeld=false;p.NextInventoryRead=0;
            }
            var blocked=_menuWasOpen||_inspectModeActive||_calibrationHand!=null||player.GetControlMode()!=PlayerControlMode.Normal;
            if(blocked){P5ReturnOwnedRound("modal-or-calibration");if(p.Preview!=null)p.Preview.SetActive(false);return;}
            if(Time.realtimeSinceStartup>=p.NextInventoryRead){
                p.NextInventoryRead=Time.realtimeSinceStartup+.25f;p.Available=inventory.GetAmmoAvailableForWeapon(p.Gun);
                GearItem source=null;
                if(p.Available>0&&p.Gun.m_GunItem.TryGetSelectedAmmo(out var selected))for(var i=0;i<inventory.m_Items.Count;i++){
                    var item=inventory.m_Items[i].m_GearItem;
                    if(item?.m_InPlayerInventory!=true||item.m_AmmoItem?.m_AmmoForGunType!=p.Gun.m_GunItem.m_GunType)continue;
#if !WINTERMUTE
                    bool selectedStack=item.GearItemData==selected;
#else
                bool selectedStack=item.name==selected;
#endif
                    // Native Inventory accepts the authored box/single shared
                    // stack as the same ammunition. Its two GearData assets
                    // differ; requiring identity hid legitimate box-only stock.
                    // Restrict equivalence to actual native stack peers, never
                    // merely the firearm family or a guessed prefab name.
                    if(!selectedStack&&item.m_StackableItem?.m_ShareStackWithGear!=null)
                        foreach(var peer in item.m_StackableItem.m_ShareStackWithGear)
#if !WINTERMUTE
                            if(peer?.GetComponent<GearItem>()?.GearItemData==selected){selectedStack=true;break;}
#else
                    if(peer?.GetComponent<GearItem>()?.name==selected){selectedStack=true;break;}
#endif
                    if(selectedStack){source=item;break;}
                }
                if(source!=null&&(p.Preview==null||p.Source!=source))BuildP5AmmoPouchPreview(p,source);
                if(source==null)p.Source=null;
            }
            var head=_xrWorldCamera.transform;
            // Same qualified XR tracking-to-world mapping as controller anchors.
            // The203 native yaw-only probe moved this supply23cm while the
            // player/head position stayed fixed. Head look must not turn a hip
            // source. Remove the real local HMD pose to recover the body frame.
            if(!TryP5BodyFrame(out var bodyOrigin,out var rotation,out var eyeHeight))return;
            var point=bodyOrigin+rotation*new Vector3(P5AmmoBodySide()*.25f,Mathf.Max(.35f,eyeHeight*.61f),.10f);
            p.BodyPosition=point;p.BodyFrameValid=true;
            if(p.Preview==null)return;
            p.Preview.transform.SetPositionAndRotation(point,rotation);
            p.Preview.SetActive(p.Available>0&&p.Source!=null);
        }catch(Exception e){P5AmmoPouchFault(e);ClearP5AmmoPouch();}
    }
    private GearItem DropP5NativeOwnedSingleAmmo(GearItem source)
    {
        var stack=source.m_StackableItem;var peers=stack?.m_ShareStackWithGear;
        GearItem round;
        // Actual native InstantiateStackable consults only share-stack peers
        // before its own GearData fallback. The Rifle/Revolver single
        // inventory stacks share a5/10unit box: native Drop(1) visibly
        // returned that box. Select the owned single's native fallback for this
        // one transaction; never edit shared prefabs, counts or condition.
        var useNativeSingleFallback=source.name.EndsWith("AmmoSingle",StringComparison.Ordinal)
            &&stack?.m_DefaultUnitsInItem==1&&peers?.Length>0;
        GearItem single=null;
        if(stack?.m_DefaultUnitsInItem>1&&peers!=null)foreach(var peer in peers){
            var candidate=peer?.GetComponent<GearItem>();
            if(candidate?.m_AmmoItem?.m_AmmoForGunType==source.m_AmmoItem?.m_AmmoForGunType
                &&candidate.m_StackableItem?.m_DefaultUnitsInItem==1){single=candidate;break;}
        }
        var instantiate=stack?.m_InstantiateStackItem;
        try{
            // Native peer traversal requires a valid array object even
            // when there are no peers;202 proved null throws before Drop.
            if(useNativeSingleFallback)stack.m_ShareStackWithGear=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<StackableItem>(0);
            if(single!=null){
                // Native InstantiateStackable chooses a peer's instantiate
                // override, which can point back to a box even for one unit.
                // Supply the authored single through THIS owned stack's native
                // split recipe for the synchronous Drop only. Never change a
                // prefab/shared peer, GearData, quantity, HP or condition.
                stack.m_InstantiateStackItem=single;
                stack.m_ShareStackWithGear=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<StackableItem>(new[]{stack});
            }
            round=source.Drop(1,false,true,true);
        }finally{
            if((useNativeSingleFallback||single!=null)&&TryGetLiveGearItem(source,out var live)&&live.m_StackableItem!=null){
                live.m_StackableItem.m_ShareStackWithGear=peers;
                live.m_StackableItem.m_InstantiateStackItem=instantiate;
            }
        }
        return round;
    }
    private bool TrySpillHeldAmmoBox(PhysicalHandGrabState hand,Transform anchor,bool triggerPressed,MotionButtonState grip)
    {
        if(!triggerPressed || !grip.Held || !anchor || hand.NativeEquippedItem!=null ||
           hand.HeldItem is not { } box || !box || box.m_InPlayerInventory ||
           box.name is not ("GEAR_RifleAmmoBox" or "GEAR_RevolverAmmoBox") || IsActiveContainerPreviewGear(box))return false;
        var stack=box.m_StackableItem;
        if(!stack || stack.m_Units<=0 || !box.m_AmmoItem || !TryGetGearWorldVisualBounds(box,out var bounds))return true;
        GearItem round=null;
        int before=stack.m_Units;
        bool committed=false;
        try{
            string single=box.name=="GEAR_RifleAmmoBox"?"GEAR_RifleAmmoSingle":"GEAR_RevolverAmmoSingle";
#if !WINTERMUTE
            round=GearItem.InstantiateGearItem(single);
#else
            round=Utils.InstantiateGearFromPrefabName(single);
#endif
            if(!round || !IsP5SingleLiveAmmo(round) ||
               round.m_AmmoItem.m_AmmoForGunType!=box.m_AmmoItem.m_AmmoForGunType)
                return true;
            round.CurrentHP=box.CurrentHP;
            var away=Vector3.ProjectOnPlane(bounds.center-anchor.position,Vector3.up);
            if(away.sqrMagnitude<.0001f)away=Vector3.ProjectOnPlane(anchor.forward,Vector3.up);
            if(away.sqrMagnitude<.0001f)away=Vector3.right;
            var point=bounds.center+away.normalized*(Mathf.Max(bounds.extents.x,bounds.extents.z)+.032f);
            point.y=bounds.min.y-.025f;
            round.gameObject.SetActive(true);
            round.transform.SetPositionAndRotation(point,box.transform.rotation);
#if !WINTERMUTE
            round.InitializeInteraction();
#endif
            round.SetInteractive(true,false);
            round.EnablePhysics();
            round.ToggleColliders(true);
            var body=round.GetComponent<Rigidbody>();
            if(!body)return true;
            body.position=point;body.rotation=box.transform.rotation;
            body.isKinematic=false;body.useGravity=true;body.drag=0;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity=away.normalized*.23f;
            RegisterReleasedGearGuard(round,body);
            // Both are real world GearItems. Only after the authored one-unit
            // cartridge is ready does the exact physical source lose one unit.
            stack.m_Units=before-1;
            committed=true;
            if(stack.m_Units==0){
                RestoreRoll(hand);hand.Clear();
#if WINTERMUTE
                GearManager.DestroyGearObject(box.gameObject);
#else
                GearManager.DestroyGearObject(box);
#endif
            }
            PulseControllerHaptics(hand.Right,.18f,.035f);
            LoggerInstance.Msg($"VR ammo box released original {single}, {before} -> {before-1}, condition={round.CurrentHP}");
        }catch(Exception e){LoggerInstance.Warning("Optional ammo box release failed: "+e.Message);}
        finally{
#if WINTERMUTE
            if(!committed && round)GearManager.DestroyGearObject(round.gameObject);
#else
            if(!committed && round)GearManager.DestroyGearObject(round);
#endif
        }
        return true;
    }

    private bool TryP5AmmoPouchGrip(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor,MotionButtonState grip)
    {
        var p=_p5AmmoPouch;
        if(p?.Primary==other&&p.BodyFrameValid&&p.Available<=0&&anchor!=null&&!HandOwnsItem(hand)
            &&!_menuWasOpen&&!_inspectModeActive&&_calibrationHand==null
            &&P5SmallTriggerState(hand.Right).PressedThisFrame&&(anchor.position-p.BodyPosition).sqrMagnitude<.105f*.105f){
            // Empty is still a physical body slot, not a request to activate
            // a distant world door. No inventory/native use transaction.
            PulseControllerHaptics(hand.Right,.06f,.02f);return true;
        }
        if(p?.Preview==null||other!=p.Primary||!IsP5SupportedGunHand(other)||_menuWasOpen||_inspectModeActive||_calibrationHand!=null)return false;
        try{
            if(!(p.ReservedHand==hand&&p.ReservedRound!=null&&hand.HeldItem==p.ReservedRound))grip=P5SmallTriggerState(hand.Right);
            if(hand.HeldItem==p.ReservedRound&&p.ReservedRound!=null&&(grip.ReleasedThisFrame||!grip.Held)
                &&TryGetGearLocalVisualBounds(p.ReservedRound,out var heldBounds)
                &&(p.ReservedRound.transform.TransformPoint(heldBounds.center)-p.Preview.transform.position).sqrMagnitude<.11f*.11f)return P5ReturnOwnedRound("physical-pouch-release");
            if(!grip.PressedThisFrame||HandOwnsItem(hand)||p.Available<=0||p.Source?.m_InPlayerInventory!=true
                ||GameManager.GetPlayerManagerComponent()?.IsActionInProgress==true||!p.Preview.activeInHierarchy)return false;
            // Keep ordinary contacted world Gear authoritative over an adjacent
            // body supply. This is not a global P3 contact exception.
            if(GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,other.HeldItem)!=null)return false;
            if(!TryP5FirearmSupportContact(hand,p.Contact,out var contact))return false;
            var inventory=GameManager.GetInventoryComponent();var before=inventory.GetAmmoAvailableForWeapon(p.Gun);
            var round=DropP5NativeOwnedSingleAmmo(p.Source);
            if(round==null||round.m_InPlayerInventory||round.m_AmmoItem?.m_AmmoForGunType!=p.Gun.m_GunItem.m_GunType)
                throw new InvalidOperationException("Native one-round inventory reservation failed");
            p.ReservedRound=round;p.ReservedHand=hand;
            var after=inventory.GetAmmoAvailableForWeapon(p.Gun);
            if(after!=before-1){GameManager.GetPlayerManagerComponent().ProcessPickupItemInteraction(round,false,false,true);p.ReservedRound=null;p.ReservedHand=null;p.TriggerHeld=false;
                throw new InvalidOperationException("Native reservation did not deduct exactly one unit; native pickup rollback attempted");}
#if !WINTERMUTE
            round.InitializeInteraction();round.transform.SetPositionAndRotation(p.Preview.transform.position,p.Preview.transform.rotation);
#else
            round.transform.SetPositionAndRotation(p.Preview.transform.position,p.Preview.transform.rotation);
#endif
            BeginPhysicalGrab(hand,anchor,round,suppressItemInfoPresentation:true);
            if(hand.HeldItem!=round){GameManager.GetPlayerManagerComponent().ProcessPickupItemInteraction(round,false,false,true);
                p.ReservedRound=null;p.ReservedHand=null;p.TriggerHeld=false;throw new InvalidOperationException("Native reserved round did not enter physical ownership");}
            p.TriggerHeld=true;
            p.Retrievals++;p.Available=after;p.NextInventoryRead=0;hand.GripIntentUntil=0;
            PracticeCompleted(7);
            LoggerInstance.Msg($"P5-AMMO-POUCH reserve frame={Time.frameCount} hand={(hand.Right?"right":"left")} type={round.m_AmmoItem.m_AmmoForGunType} gear={SafeInstanceId(round)} before={before} after={after} source=owned-inventory nativeDrop=True worldLootInfo=False");
            return true;
        }catch(Exception e){P5AmmoPouchFault(e);return false;}
    }
}
