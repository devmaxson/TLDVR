using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using SceneManager = UnityEngine.SceneManagement.SceneManager;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class WoodChopBlade
    {
        internal readonly WoodChopMotion Motion = new();
        internal GearItem Gear;
        internal Transform Mesh;
        internal Vector3 First, Last, PreviousFirst, PreviousLast;
    }

    private sealed class WoodChopContact(PhysicalHandGrabState hand, GearItem gear, BreakDown limb, int frame)
    {
        internal readonly PhysicalHandGrabState Hand = hand;
        internal readonly GearItem Gear = gear;
        internal readonly BreakDown Limb = limb;
        internal readonly int Frame = frame;
    }

    private sealed class WoodChopToolReturn(WoodChopContact contact, Panel_BreakDown panel, int scene)
    {
        internal readonly WoodChopContact Contact = contact;
        internal readonly Panel_BreakDown Panel = panel;
        internal readonly int Scene = scene;
        internal float ClosedAt = float.NaN;
    }

    private readonly bool _woodChopLab = Environment.GetEnvironmentVariable("TLDVR_WOOD_CHOP_LAB") == "1";
    private readonly WoodChopBlade[] _woodChopBlades = { new(), new() };
    private Il2CppStructArray<RaycastHit> _woodChopHits;
    private WoodChopContact _woodChopContact;
    private WoodChopToolReturn _woodChopToolReturn;
    
    private float _woodChopRetryAt;
    private bool _woodChopFault;
    private readonly bool _woodChopTraceEnabled = Environment.GetEnvironmentVariable("TLDVR_WOOD_CHOP_TRACE") == "1";
    private readonly Queue<object> _woodChopTrace = new();

    private bool HoldsWoodChopGrip(PhysicalHandGrabState hand) => _sessionFocused
        && (hand.Right ? _rightControllerTracked && _rightGripButton.Held : _leftControllerTracked && _leftGripButton.Held);

    private bool CanWoodChop(PhysicalHandGrabState hand) => !_woodChopFault && HoldsWoodChopGrip(hand)
        && _calibrationHand == null && !_p5WristCalibrationActive && !_inspectModeActive
        && !_menuWasOpen && !IsGameObjectActive(_menuQuad);

    private void SampleWoodChop(PhysicalHandGrabState hand)
    {
        try
        {
            var blade = _woodChopBlades[hand.Right ? 1 : 0];
            var gear = hand.HeldItem;
            if (!hand.DirectToolActive || gear == null || !CanWoodChop(hand)
                || gear.name is not ("GEAR_Hatchet" or "GEAR_HatchetImprovised"))
            {
                blade.Gear = null;
                blade.Mesh = null;
                blade.Motion.Reset();
                return;
            }
            if (blade.Gear != gear) BindWoodChopBlade(blade, gear);
            if (blade.Mesh == null) return;

            Vector3 first = blade.Mesh.TransformPoint(blade.First);
            Vector3 last = blade.Mesh.TransformPoint(blade.Last);
            Vector3 previousFirst = blade.PreviousFirst;
            Vector3 previousLast = blade.PreviousLast;
            blade.PreviousFirst = first;
            blade.PreviousLast = last;
            bool swing = blade.Motion.Sample(ToNumerics(Vector3.Lerp(first, last, .5f)),
                ToNumerics(blade.Mesh.forward), Time.unscaledTime);
            bool diagnostic = _woodChopTraceEnabled && blade.Motion.Travel >= .01f;
            if ((!swing && !diagnostic) || _woodChopContact != null || Time.unscaledTime < _woodChopRetryAt) return;

            BreakDown limb = null;
            string surface = null;
            for (int i = 0; i < 3 && limb == null; i++)
            {
                float t = i * .5f;
                limb = TraceWoodChopBlade(gear, Vector3.Lerp(previousFirst, previousLast, t), Vector3.Lerp(first, last, t), out var hit);
                if (hit != null) surface = hit;
            }
            if (diagnostic)
            {
                if (_woodChopTrace.Count == 72) _woodChopTrace.Dequeue();
                _woodChopTrace.Enqueue(new {
                    frame = Time.frameCount, seconds = Time.unscaledTime, hand.Right, blade.Motion.Travel, blade.Motion.Elapsed,
                    blade.Motion.Downward, blade.Motion.SharpEdgeAlignment, blade.Motion.MovingSamples, swing, surface,
                    eligible = limb != null ? limb.name : null,
                    first = new[] { first.x, first.y, first.z }, last = new[] { last.x, last.y, last.z }
                });
            }
            if (swing && limb != null) _woodChopContact = new WoodChopContact(hand, gear, limb, Time.frameCount);
        }
        catch (Exception error) { WoodChopFailed(error); }
    }

    private static void BindWoodChopBlade(WoodChopBlade blade, GearItem gear)
    {
        bool improvised = gear.name == "GEAR_HatchetImprovised";
        string meshName = improvised ? "GEAR_HatchetImprovised" : "HatchetMesh";
        int vertices = improvised ? 971 : 250;
        var source = gear.GetComponentsInChildren<MeshFilter>(false).FirstOrDefault(f =>
            f != null && f.sharedMesh?.name == meshName && f.sharedMesh.vertexCount == vertices);
        blade.Gear = gear;
        blade.Mesh = source != null ? source.transform : null;
        // The narrow edge on the positive-Z face of each exact stock mesh.
        blade.First = improvised ? new Vector3(.998f, 0f, .363f) : new Vector3(.145f, 0f, .081f);
        blade.Last = improvised ? new Vector3(1.167f, 0f, .360f) : new Vector3(.208f, 0f, .080f);
        blade.Motion.Reset();
    }

    private BreakDown TraceWoodChopBlade(GearItem gear, Vector3 from, Vector3 to, out string hitName)
    {
        hitName = null;
        var move = to - from;
        float distance = move.magnitude;
        if (distance < .001f) return null;

        _woodChopHits ??= new Il2CppStructArray<RaycastHit>(24);
        int count = Physics.SphereCastNonAlloc(from, .008f, move / distance, _woodChopHits, distance,
            ~(1 << MotionHandsLayer), QueryTriggerInteraction.Ignore);
        if (count >= _woodChopHits.Length) return null;
        var player = GameManager.GetPlayerTransform();
        float nearest = float.PositiveInfinity;
        Collider surface = null;
        for (int i = 0; i < count; i++)
        {
            var hit = _woodChopHits[i];
            var collider = hit.collider;
            if (collider == null || hit.distance >= nearest || collider.transform.IsChildOf(gear.transform)
                || (player != null && collider.transform.IsChildOf(player))) continue;
            nearest = hit.distance;
            surface = collider;
        }

        var limb = surface?.GetComponentInParent<BreakDown>();
        if (_woodChopTraceEnabled && surface != null) hitName = limb?.name ?? surface.name;
        return IsNativeWoodLimbForTool(limb, gear.name) ? limb : null;
    }

    private static bool IsNativeWoodLimbForTool(BreakDown limb, string tool)
    {
        if (limb == null || !limb.gameObject.scene.IsValid() || !limb.gameObject.activeInHierarchy
#if !WINTERMUTE
            || !limb.IsEnabled || limb.EditModeDestroyOnly || limb.m_CorpseRemoval || !limb.RequiresTool()) return false;
#else
            || !limb.CanInteract || !limb.RequiresTool())return false;
#endif
        // Confirm original native limb yields and tool compatibility. Furniture,
        // stick branches and ordinary scenery have different or no native yields.
        var yields = limb.m_YieldObject;
        if (yields == null || !yields.Any(gear => gear != null && gear.name is ("GEAR_Softwood" or "GEAR_Hardwood"))
            || yields.Any(gear => gear == null || gear.name is not ("GEAR_Softwood" or "GEAR_Hardwood" or "GEAR_Tinder"))) return false;
        var tools = limb.GetFilteredUsableTools();
        if (tools == null) return false;
        foreach (var allowed in tools)
            if (allowed != null && allowed.name == tool) return true;
        return false;
    }

    private void CommitWoodChop()
    {
        var contact = _woodChopContact;
        _woodChopContact = null;
        if (_woodChopToolReturn != null)
        {
            try { ResumeWoodChopTool(); }
            catch (Exception error) { WoodChopFailed(error); }
            return;
        }
        if (contact == null || Time.frameCount - contact.Frame > 1 || !CanWoodChop(contact.Hand)
            || contact.Gear == null || contact.Hand.HeldItem != contact.Gear || IsModalWorldInteractionUiActive()) return;
        try
        {
            var player = GameManager.GetPlayerManagerComponent();
            if (player == null || player.GetControlMode() != PlayerControlMode.Normal
                || player.IsActionInProgress
                || !(contact.Gear.CurrentHP > 0f) || !IsNativeWoodLimbForTool(contact.Limb, contact.Gear.name)) return;
            var anchor = contact.Hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
            if (anchor == null) return;
            _woodChopRetryAt = Time.unscaledTime + .5f;

            // The native panel only offers inventory tools. Return the exact
            // held instance using the same stock inventory transaction as stow.
            if (!contact.Gear.m_InPlayerInventory
                && !CommitHeldItemToInventory(contact.Hand, contact.Gear, anchor, doorTransfer: false)) return;
            if (contact.Gear == null || !contact.Gear.m_InPlayerInventory || !contact.Limb.PerformInteraction()) return;

            var panel = InterfaceManager.GetPanel<Panel_BreakDown>();
            if (panel == null || !panel.IsEnabled() || panel.m_BreakDown != contact.Limb) return;
            SelectWoodChopTool(panel, contact.Gear);
            _woodChopToolReturn = new WoodChopToolReturn(contact, panel, SceneManager.GetActiveScene().handle);
            LoggerInstance.Msg($"P5-WOOD-CHOP opened native target={contact.Limb.name} tool={contact.Gear.name} right={contact.Hand.Right}");
        }
        catch (Exception error) { WoodChopFailed(error); }
    }

    private void ResumeWoodChopTool()
    {
        var pending = _woodChopToolReturn;
        var contact = pending.Contact;
        var hand = contact.Hand;
        var gear = contact.Gear;
        if (pending.Panel == null || pending.Scene != SceneManager.GetActiveScene().handle
            || !HoldsWoodChopGrip(hand) || gear == null || !gear.m_InPlayerInventory
            || gear.m_CantDropItem || !(gear.CurrentHP > 0f) || HandOwnsItem(hand)
            || IsGearOwnedByEitherVrHand(gear))
        {
            _woodChopToolReturn = null;
            return;
        }

        if (pending.Panel.IsBreakingDown()) return;
        if (pending.Panel.IsEnabled())
        {
            if (pending.Panel.m_BreakDown != contact.Limb) _woodChopToolReturn = null;
            return;
        }
        float now = Time.unscaledTime;
        if (float.IsNaN(pending.ClosedAt)) pending.ClosedAt = now;
        if (now - pending.ClosedAt >= .75f)
        {
            _woodChopToolReturn = null;
            return;
        }
        var player = GameManager.GetPlayerManagerComponent();
        if (!CanWoodChop(hand) || IsModalWorldInteractionUiActive() || player == null
            || player.GetControlMode() != PlayerControlMode.Normal || player.IsActionInProgress) return;
        _woodChopToolReturn = null;
        ReturnBorrowedTool(player,hand,gear);
    }

    private void ReturnBorrowedTool(PlayerManager player,PhysicalHandGrabState hand,GearItem gear,int units=1,bool refreshFoodMesh=false)
    {
        var anchor = hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
        if (anchor == null || player.m_ItemInHands == gear) return;

        // The native panel borrowed the axe from the backpack. Reacquire it
        // only if the player kept holding its grip throughout the panel.
        var world = gear.Drop(units, playSound: false, stickToFeet: false, force: false);
        if (!TryGetLiveGearItem(world, out var itemInWorld) || itemInWorld.m_InPlayerInventory) return;
#if !WINTERMUTE
        itemInWorld.InitializeInteraction();
#endif
        if (refreshFoodMesh && itemInWorld.GetComponentInChildren<MeshSwapItem>(true) is { } swap && swap)
            swap.Update();
        itemInWorld.transform.position = anchor.position;
        BeginPhysicalGrab(hand, anchor, itemInWorld, suppressItemInfoPresentation: true);
        if (hand.HeldItem == itemInWorld)
        {
            LoggerInstance.Msg($"P5-WOOD-CHOP restored tool={itemInWorld.name} right={hand.Right}");
            return;
        }
        player.ProcessPickupItemInteraction(itemInWorld, forceEquip: false, forceEquipImmediate: true, skipAudio: true);
    }

    private static void SelectWoodChopTool(Panel_BreakDown panel, GearItem gear)
    {
        var tools = panel.m_Tools;
        if (tools == null || tools.Count < 2) return;
        int desired = -1;
        for (int i = 0; i < tools.Count; i++)
        {
            if (tools[i] != gear) continue;
            desired = i;
            break;
        }
        if (desired < 0) return;
        for (int i = 0; i < tools.Count && panel.m_SelectedToolItemIndex != desired; i++)
            panel.OnNextTool();
    }

    private void WoodChopFailed(Exception error)
    {
        _woodChopFault = true;
        ClearWoodChop();
        LoggerInstance.Warning("Optional wooden limb interaction stopped: " + error.Message);
    }

    private void ClearWoodChop()
    {
        _woodChopContact = null;
        _woodChopToolReturn = null;
        foreach (var blade in _woodChopBlades)
        {
            blade.Gear = null;
            blade.Mesh = null;
            blade.Motion.Reset();
        }
    }
}
