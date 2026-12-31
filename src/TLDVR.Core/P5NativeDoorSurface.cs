using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
#if WINTERMUTE
using ItemLiquidVolume=System.Single;
using WaterMeasure=TLDVR.Core.WintermuteLitres;
#else
using Il2CppTLD.IntBackedUnit;
using WaterMeasure=Il2CppTLD.IntBackedUnit.ItemLiquidVolume;
#endif
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Actual LakeRegion exterior doors use a LoadScene BoxCollider trigger
    // without a solid child or LoadSceneParent. The native ray identifies them,
    // but rejecting their only surface scores the remote transform center and
    // prevents the physically nearby hand from owning its real Trigger edge.
    // Do not relax generic Gear/container/helper-trigger contact rules.
    private static bool IsP5NativeManualDoorSurface(GameObject target,Collider collider)
    {
        var door=target.GetComponent<LoadScene>();
        return door!=null&&door.m_Active&&door.CanInteract&&!door.m_TransitionOnContact
            &&!string.IsNullOrEmpty(door.m_SceneToLoad)
            &&collider.GetComponentInParent<LoadScene>()==door;
    }
    private LoadScene cannerySource,canneryEntry;
    private float nextDoorLookup;
    // At the docks two active entrance boxes overlap. The old exterior
    // target reloads the same region at a missing exit. Use the actual
    // interior interaction, retaining its lock, fade and native save path.
    private GameObject CanneryDoor(GameObject target){
        try{
            var old=target.GetComponent<LoadScene>();
            if(!old || old.m_SceneToLoad!="CanneryRegion" || old.m_ExitPointName!="TrailerSExitPoint3" ||
               target.scene.name!="CanneryRegion" || target.transform.parent?.name!="Tech_TEMP")return target;
            if(old!=cannerySource || (!canneryEntry && Time.unscaledTime>=nextDoorLookup)){
                cannerySource=old;
                canneryEntry=null;
                nextDoorLookup=Time.unscaledTime+2f;
                var box=old.GetComponent<BoxCollider>();
                if(!box || !box.enabled)return null;
                foreach(var c in Physics.OverlapSphere(box.bounds.center,1.1f,~0,QueryTriggerInteraction.Collide)){
                    if(!c || c.name!="TrailerTech" || !c.isTrigger || !box.bounds.Intersects(c.bounds))continue;
                    var entry=c.GetComponent<LoadScene>();
                    if(!entry || entry.m_SceneToLoad!="CanneryTrailerA" || entry.m_ExitPointName!="TrailerAEnterPoint")continue;
                    canneryEntry=entry;
                    break;
                }
            }
            return canneryEntry && canneryEntry.gameObject.activeInHierarchy && canneryEntry.m_Active &&
                   canneryEntry.CanInteract && !canneryEntry.m_TransitionOnContact ? canneryEntry.gameObject : null;
        }catch{return target;}
    }

    private sealed class TransferBalance<T>
    {
        internal T Expected;
    }

    private sealed class LooseDoorTransfer
    {
        internal string Destination, Name, Guid;
        internal int NativeId, Units;
        internal TransferBalance<int> StackBalance;
        internal float Expires, NextInventoryRead;
        internal LiquidQuality WaterQuality;
        internal ItemLiquidVolume WaterVolume;
        internal TransferBalance<ItemLiquidVolume> WaterBalance;
    }

    private LooseDoorTransfer _leftDoorTransfer, _rightDoorTransfer;

    private void ClearLooseDoorTransfers()
    {
        _leftDoorTransfer = null;
        _rightDoorTransfer = null;
    }

    private void InstallLooseDoorTransfer()
    {
        try {
#if !WINTERMUTE
            var load = AccessTools.DeclaredMethod(typeof(LoadScene), "PerformSceneLoad", System.Type.EmptyTypes);
#else
            var load=AccessTools.DeclaredMethod(typeof(LoadScene),"LoadLevelWhenFadeOutComplete",System.Type.EmptyTypes);
#endif
            var before = AccessTools.DeclaredMethod(typeof(CoreMod), nameof(BeforeLooseDoorTransfer));
            _harmony.Patch(load, prefix: new HarmonyMethod(before));
        } catch (System.Exception e) { LoggerInstance.Warning("VR door carry unavailable: " + e.Message); }
        InstallLooseSavePhysics();
    }

    [System.ThreadStatic] private static int _worldGearSaveDepth;
    private bool _looseSaveWarning;

    private void InstallLooseSavePhysics()
    {
        try {
            var world = AccessTools.DeclaredMethod(typeof(GearManager), "Serialize", System.Type.EmptyTypes);
#if !WINTERMUTE
            var gear = AccessTools.DeclaredMethod(typeof(GearItem), "Serialize", new[] { typeof(bool) });
#else
            var gear=AccessTools.DeclaredMethod(typeof(GearItem),"Serialize",System.Type.EmptyTypes);
#endif
            _harmony.Patch(world,
                prefix: new HarmonyMethod(typeof(CoreMod), nameof(BeginWorldGearSave)),
                finalizer: new HarmonyMethod(typeof(CoreMod), nameof(EndWorldGearSave)));
#if !WINTERMUTE
            _harmony.Patch(gear, postfix: new HarmonyMethod(typeof(CoreMod), nameof(StoreHeldSavePhysics)));
#else
            _harmony.Patch(gear,
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(BeginLegacyLooseSave)),
                finalizer:new HarmonyMethod(typeof(CoreMod),nameof(EndLegacyLooseSave)));
            var physics=AccessTools.DeclaredMethod(typeof(GearItem),"SerializeRigidBody",System.Type.EmptyTypes);
            _harmony.Patch(physics,postfix:new HarmonyMethod(typeof(CoreMod),nameof(StoreLegacyLooseBody)));
#endif
        } catch (System.Exception e) { LoggerInstance.Warning("VR held-item save physics unavailable: " + e.Message); }
    }

    private static void BeginWorldGearSave(out bool __state) { _worldGearSaveDepth++; __state = true; }
    private static void EndWorldGearSave(bool __state) { if (__state) _worldGearSaveDepth--; }

    private static void StoreHeldSavePhysics(GearItem __instance, GearItemSaveDataProxy __result)
    {
        if (_worldGearSaveDepth == 0) return;
        var core = Instance;
        if (core == null || !core._sessionStarted || __instance == null || __result == null) return;
        var hand = core._rightPhysicalGrab?.HeldItem == __instance ? core._rightPhysicalGrab : core._leftPhysicalGrab;
        if (hand?.HeldItem != __instance || hand.NativeEquippedItem != null) return;
        try {
            var body = hand.Body;
            if (body == null || __instance.m_InPlayerInventory || __instance.m_CantDropItem ||
                __instance == core._p5AmmoPouch?.ReservedRound || __instance == core._physicalBow.ArrowGear) return;
            // The held object blocks a second pickup in the live session. The
            // world copy on Continue retains its original native eligibility.
            __result.m_NonInteractive = hand.WasNonInteractive;
            if (!string.IsNullOrEmpty(__result.m_RigidBodySerialized)) return;
            // TLD does not recreate a VR-only clothing body on Continue. Save the
            // resting world pose with stock fields, including for a flat-game load.
#if !WINTERMUTE
            if (__instance.m_ClothingItem != null && __instance.GearItemData?.AffectedByProjectilePhysics == false) {
                PlaceHeldGarmentInSave(__instance, __result);
                return;
            }
#endif
            // A running hand owns a kinematic body. Only the saved world copy must
            // settle from rest when Continue constructs the gear without that hand.
            // Steam 2.60 GearItem.SerializeRigidBody uses this same native serializer.
            var profile = GripProfiles.Resolve(__instance.name);
            var physics = new RigidBodySaveData {
                m_Mass = body.mass,
                m_Drag = profile.ReleasedLinearDragOverride >= 0f ? profile.ReleasedLinearDragOverride : body.linearDamping,
                m_AngularDrag = body.angularDamping,
                m_CenterOfMass = body.centerOfMass,
                m_CollisionDetectionMode = CollisionDetectionMode.ContinuousDynamic
            };
            __result.m_RigidBodySerialized = Il2Cpp.Utils.SerializeObject(physics.BoxIl2CppObject());
        } catch (System.Exception e) {
            if (core._looseSaveWarning) return;
            core._looseSaveWarning = true;
            core.LoggerInstance.Warning("VR held-item save physics: " + e.Message);
        }
    }

    private static void PlaceHeldGarmentInSave(GearItem gear, GearItemSaveDataProxy saved)
    {
        // Steam 2.60 GearItem.StickToGroundAndOrientOnSlope uses this surface
        // mask when ignoring corpses and uses the same native slope orientation.
        const int gearSurfaceLayers = 0x180C1B41;
        var root = gear.transform;
        var origin = root.position;
        if (!Physics.Raycast(origin, Vector3.down, out var surface, Mathf.Infinity,
                gearSurfaceLayers, QueryTriggerInteraction.Ignore)) return;
        var orientation = Il2Cpp.Utils.GetOrientationOnSlope(root, surface.normal);
        var position = surface.point;
        if (TryGetActiveGearLocalVisualBounds(gear, out var bounds)) {
            var localNormal = Vector3.Scale(Quaternion.Inverse(orientation) * surface.normal, root.lossyScale);
            float bottom = Vector3.Dot(localNormal, bounds.center) - Vector3.Dot(Abs(localNormal), bounds.extents);
            position -= surface.normal * bottom;
        }
        saved.m_Position += position - origin;
        saved.m_Rotation = saved.m_Rotation * Quaternion.Inverse(root.rotation) * orientation;
    }

    private static void BeforeLooseDoorTransfer(LoadScene __instance)
    {
        var core = Instance;
        if (core == null) return;
        core.ClearLooseDoorTransfers();
        // The game has already accepted the scene load. Both a manual door and
        // walking into a region boundary unload the held object's source scene.
        if (!core._sessionStarted || __instance == null) return;
        try {
            var destination = __instance.GetSceneToLoad();
            if (string.IsNullOrEmpty(destination)) return;
            core.StowLooseDoorItem(core._leftPhysicalGrab, core._leftControllerAnchor, destination, ref core._leftDoorTransfer);
            core.StowLooseDoorItem(core._rightPhysicalGrab, core._rightControllerAnchor, destination, ref core._rightDoorTransfer);
        } catch (System.Exception e) { core.LoggerInstance.Warning("VR door carry: " + e.Message); }
    }

    private void StowLooseDoorItem(PhysicalHandGrabState hand, Transform anchor, string destination, ref LooseDoorTransfer pending)
    {
        var gear = hand.HeldItem;
        if (gear == null || anchor == null || hand.NativeEquippedItem != null || gear.m_InPlayerInventory
            || gear.m_CantDropItem || gear.m_WaterSupply != null || gear == _p5AmmoPouch?.ReservedRound
            || gear == _physicalBow.ArrowGear || !(hand.Right ? _rightGripButton : _leftGripButton).Held) return;
        var player = GameManager.GetPlayerManagerComponent();
        if (player == null || player.m_ItemInHands == gear || player.ItemCanEquipInHands(gear)) return;
        var ticket = new LooseDoorTransfer {
            Destination = destination, Name = gear.name, NativeId = gear.m_InstanceID,
            Guid = ObjectGuid.GetGuidFromGameObject(gear.gameObject, false), Expires = Time.realtimeSinceStartup + 120f
        };
        var inventory = GameManager.GetInventoryComponent();
        var liquid = gear.m_LiquidItem;
        if (inventory != null && liquid != null && liquid.IsWaterBottle()) {
            var quality = liquid.LiquidQuality;
            var volume = liquid.GetVolumeLitres();
            var beforeWater = inventory.GetWaterSupply(quality)?.m_WaterSupply?.m_VolumeInLiters ?? WaterMeasure.Zero;
            if (!CommitHeldItemToInventory(hand, gear, anchor, doorTransfer: true)) return;
            var pool = inventory.GetWaterSupply(quality)?.m_WaterSupply;
            if (_p5WaterFactoryHookReady && volume > WaterMeasure.Zero && pool != null &&
                pool.m_VolumeInLiters - beforeWater == volume) {
                ticket.WaterQuality = quality;
                ticket.WaterVolume = volume;
                // Both hands can contribute to one native pool on a region boundary.
                // Keep their withdrawal amounts independent, even when one grip opens.
                var other = hand.Right ? _leftDoorTransfer : _rightDoorTransfer;
                ticket.WaterBalance = other?.WaterBalance != null && other.WaterQuality == quality &&
                    other.Destination == destination && other.WaterBalance.Expected == beforeWater
                    ? other.WaterBalance : new TransferBalance<ItemLiquidVolume>();
                ticket.WaterBalance.Expected = pool.m_VolumeInLiters;
                pending = ticket;
            }
            return;
        }
        var before = gear.m_StackableItem == null ? null : new Dictionary<int, int>();
        float originalHp = gear.CurrentHP;
        ticket.Units = gear.m_StackableItem?.m_Units ?? 1;
        if (ticket.Units <= 0 || inventory?.m_Items == null) return;
        if (before != null) {
            foreach (var row in inventory.m_Items) {
                var item = row?.m_GearItem;
                if (item?.m_StackableItem != null && item.name == ticket.Name)
                    before[item.GetInstanceID()] = item.m_StackableItem.m_Units;
            }
        }
        if (!CommitHeldItemToInventory(hand, gear, anchor, doorTransfer: true)) return;
        if (before != null) {
            var credited = FindLooseDoorCredit(inventory, ticket.Name, ticket.Units, before);
            if (credited == null || Mathf.Abs(credited.CurrentHP - originalHp) > .001f) return;
            ticket.NativeId = credited.m_InstanceID;
            ticket.Guid = ObjectGuid.GetGuidFromGameObject(credited.gameObject, false);
            int total = credited.m_StackableItem.m_Units;
            var other = hand.Right ? _leftDoorTransfer : _rightDoorTransfer;
            ticket.StackBalance = other?.StackBalance != null && other.Destination == destination &&
                other.Name == ticket.Name && other.NativeId == ticket.NativeId && other.Guid == ticket.Guid &&
                other.StackBalance.Expected == total - ticket.Units
                ? other.StackBalance : new TransferBalance<int>();
            ticket.StackBalance.Expected = total;
        }
        if (ticket.NativeId != 0 || !string.IsNullOrEmpty(ticket.Guid)) pending = ticket;
        LoggerInstance.Msg($"VR door carry committed {ticket.Name} native={ticket.NativeId} guid={ticket.Guid} to {destination}");
    }

    // Examine only the immediate native pickup transaction. Multiple changed rows, a
    // removed old row, or a different credit cannot authorize a destination withdrawal.
    private static GearItem FindLooseDoorCredit(Inventory inventory, string name, int units, Dictionary<int, int> before)
    {
        GearItem credited = null;
        foreach (var row in inventory.m_Items) {
            var item = row?.m_GearItem;
            if (item?.m_StackableItem == null || item.name != name) continue;
            before.Remove(item.GetInstanceID(), out int old);
            int added = item.m_StackableItem.m_Units - old;
            if (added == 0) continue;
            if (added != units || credited != null) return null;
            credited = item;
        }
        return before.Count == 0 ? credited : null;
    }

    private void RestoreLooseDoorTransfers()
    {
        if (_leftDoorTransfer == null && _rightDoorTransfer == null) return;
        try {
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            // Undo credits in reverse order when both hands contributed to one row.
            RestoreLooseDoorItem(ref _rightDoorTransfer, _rightPhysicalGrab, _rightControllerAnchor, _rightControllerTracked, _rightGripButton.Held, scene);
            RestoreLooseDoorItem(ref _leftDoorTransfer, _leftPhysicalGrab, _leftControllerAnchor, _leftControllerTracked, _leftGripButton.Held, scene);
        } catch (System.Exception e) { ClearLooseDoorTransfers(); LoggerInstance.Warning("VR door carry restore: " + e.Message); }
    }

    private void RestoreLooseDoorItem(ref LooseDoorTransfer pending, PhysicalHandGrabState hand, Transform anchor,
        bool tracked, bool gripping, string scene)
    {
        if (pending == null) return;
        if (Time.realtimeSinceStartup >= pending.Expires) { pending = null; return; }
        if (scene != pending.Destination || !_sessionFocused || !tracked || anchor == null) return;
        float now = Time.realtimeSinceStartup;
        if (now < pending.NextInventoryRead) return;
        pending.NextInventoryRead = now + .15f;
        var loading = InterfaceManager.GetPanel<Panel_Loading>();
        if (loading != null && loading.IsEnabled()) return;
        var inventory = GameManager.GetInventoryComponent();
        var player = GameManager.GetPlayerManagerComponent();
        if (inventory?.m_Items == null || player == null) return;
        var ticket = pending;
        if (!gripping || hand.HeldItem != null || hand.NativeEquippedItem != null || player.IsActionInProgress) {
            pending = null;
            return;
        }
        if (ticket.WaterVolume > WaterMeasure.Zero) {
            var supply = inventory.GetWaterSupply(ticket.WaterQuality)?.m_WaterSupply;
            if (supply == null) return;
            pending = null;
            var expected = ticket.WaterBalance.Expected;
            if (supply.m_VolumeInLiters != expected) return;
            var bottle = WithdrawP5WaterBottle(supply, ticket.WaterVolume);
            var liquid = bottle.m_LiquidItem;
            if (liquid == null || liquid.LiquidQuality != ticket.WaterQuality ||
                liquid.GetVolumeLitres() != ticket.WaterVolume ||
                supply.m_VolumeInLiters != expected - ticket.WaterVolume) {
                player.ProcessPickupItemInteraction(bottle, forceEquip: false, forceEquipImmediate: true, skipAudio: true);
                return;
            }
            GrabLooseDoorItem(bottle, hand, anchor, player);
            // A failed grab can return the bottle to the pool. Advance the shared
            // balance only for the exact withdrawal that remained in the world.
            if (supply.m_VolumeInLiters == expected - ticket.WaterVolume)
                ticket.WaterBalance.Expected = supply.m_VolumeInLiters;
            return;
        }
        GearItem match = null;
        foreach (var row in inventory.m_Items) {
            var item = row?.m_GearItem;
            if (item == null || !item.m_InPlayerInventory || item.name != ticket.Name) continue;
            bool same = !string.IsNullOrEmpty(ticket.Guid)
                ? ObjectGuid.GetGuidFromGameObject(item.gameObject, false) == ticket.Guid
                : item.m_InstanceID == ticket.NativeId;
            if (!same) continue;
            if (match != null) { pending = null; return; }
            match = item;
        }
        // TLD deserializes the destination inventory after the active scene changes.
        // Consume this ticket only when its saved item is present and playable.
        if (match == null) return;
        pending = null;
        if (match.m_CantDropItem || match == player.m_ItemInHands || IsGearOwnedByEitherVrHand(match)) return;
        var stack = ticket.StackBalance;
        if (stack != null && match.m_StackableItem?.m_Units != stack.Expected) return;
        var world = match.Drop(ticket.Units, playSound: false, stickToFeet: true, force: false);
        if (!TryGetLiveGearItem(world, out var itemInWorld) || itemInWorld.m_InPlayerInventory) return;
        if ((itemInWorld.m_StackableItem?.m_Units ?? 1) != ticket.Units) {
            player.ProcessPickupItemInteraction(itemInWorld, forceEquip: false, forceEquipImmediate: true, skipAudio: true);
            return;
        }
        GrabLooseDoorItem(itemInWorld, hand, anchor, player);
        if (stack != null && TryGetLiveGearItem(match, out var remaining) && remaining.m_InPlayerInventory &&
            remaining.m_StackableItem?.m_Units == stack.Expected - ticket.Units)
            stack.Expected -= ticket.Units;
    }

    private void GrabLooseDoorItem(GearItem itemInWorld, PhysicalHandGrabState hand, Transform anchor, PlayerManager player)
    {
#if !WINTERMUTE
        itemInWorld.InitializeInteraction();
#endif
        itemInWorld.transform.position = anchor.position;
        BeginPhysicalGrab(hand, anchor, itemInWorld, suppressItemInfoPresentation: true);
        if (hand.HeldItem != itemInWorld && !itemInWorld.m_InPlayerInventory)
            player.ProcessPickupItemInteraction(itemInWorld, forceEquip: false, forceEquipImmediate: true, skipAudio: true);
    }
}
