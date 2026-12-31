using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using SceneManager = UnityEngine.SceneManagement.SceneManager;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class KnifeBlade
    {
        internal readonly KnifeCutMotion Motion = new();
        internal GearItem Gear;
        internal Transform Mesh;
        internal Vector3 First, Middle, Last, Point, PreviousFirst, PreviousMiddle, PreviousLast, PreviousPoint;
        internal KnifeContact RecentContact;
    }

    private sealed class KnifeContact(PhysicalHandGrabState hand, GearItem gear, BodyHarvest carcass,
        BreakDown curtain, float stroke, float contactTime)
    {
        internal readonly PhysicalHandGrabState Hand = hand;
        // The native panel temporarily borrows this exact instance. Its
        // physical hand state gets cleared by the inventory transfer.
        internal readonly KnifeTurn HeldTurn = hand.Turn;
        internal readonly GearItem Gear = gear;
        internal readonly BodyHarvest Carcass = carcass;
        internal readonly BreakDown Curtain = curtain;
        internal readonly float Stroke = stroke;
        internal readonly float ContactTime = contactTime;
        internal Vector3 Entry,Normal;
        internal Collider Surface;
        internal float Depth;
        internal bool Withdraw,Set;
        internal Vector3 Resistance,AnchorPoint;
        internal int Focus;
    }

    private sealed class KnifeReturn(KnifeContact contact, Panel_BodyHarvest harvest, Panel_BreakDown breakdown, int scene)
    {
        internal readonly KnifeContact Contact = contact;
        internal readonly Panel_BodyHarvest Harvest = harvest;
        internal readonly Panel_BreakDown Breakdown = breakdown;
        internal readonly int Scene = scene;
        internal float ClosedAt = float.NaN;
    }

    private readonly bool _knifeCutLab = Environment.GetEnvironmentVariable("TLDVR_KNIFE_CUT_LAB") == "1";
    private readonly KnifeBlade[] _knifeBlades = { new(), new() };
    private Il2CppStructArray<RaycastHit> _knifeHits;
    private KnifeContact _knifeContact;
    private KnifeReturn _knifeReturn;
    private bool _knifeCutFault;
    private float _knifeCutRetryAt;

    private bool KnifeCutPanelIsOpen() => _knifeReturn?.Harvest?.IsEnabled() == true
        || _knifeReturn?.Breakdown?.IsEnabled() == true;

    private bool CanSampleKnife(PhysicalHandGrabState hand) => !_knifeCutFault && HoldsWoodChopGrip(hand)
        && _calibrationHand == null && !_p5WristCalibrationActive && !_inspectModeActive
        && !_menuWasOpen && !IsGameObjectActive(_menuQuad);

    private static bool IsKnifeForCut(GearItem gear) => gear != null
        && gear.name is ("GEAR_Knife" or "GEAR_KnifeImprovised" or "GEAR_SurvivalKnife" or "GEAR_CougarClawKnife");

    private static Vector3 KnifeHandle(string name)=>name switch{
        "GEAR_KnifeImprovised"=>new(-.235f,.062f,-.009f),
        "GEAR_SurvivalKnife"=>new(-.067f,.015f,-.002f),
        "GEAR_CougarClawKnife"=>new(-.052f,.012f,.006f),
        _=>new(-.051f,.012f,0)
    };

    // Handle position in metres, relative to the gear root. The imported
    // mesh can be a scaled child, especially on the improvised blade.
    private struct KnifeTurn
    {
        internal Vector3 Axis,Offset,Back,Clearance;
        // Let the fingers open before rotating, then close after seating.
        internal float InitialOpen;
        internal readonly float Open {
            get {
                if(Duration<=0 || From==To)return 0;
                float t=Mathf.Clamp01((Time.unscaledTime-Start)/Duration);
                return Mathf.SmoothStep(InitialOpen,1,t/.22f)*
                    (1-Mathf.SmoothStep(0,1,(t-.67f)/.33f));
            }
        }
        internal float Start,From,To,Duration;
        internal readonly float Value => Duration<=0 ? 0 :
            Mathf.SmoothStep(From,To,((Time.unscaledTime-Start)/Duration-.18f)/.64f);
        internal readonly bool Moving => Duration>0 && Time.unscaledTime<Start+Duration+.065f;
    }

    private bool TurnKnife(PhysicalHandGrabState hand){
        var gear=hand.HeldItem;
        if(!handTrial || viewOnly || !IsKnifeForCut(gear) || hand.NativeEquippedItem ||
            !CanSampleKnife(hand) || _knifeContact!=null || _knifeReturn!=null)
            return false;
        var blade=_knifeBlades[hand.Right?1:0];
        if(blade.Gear!=gear || !blade.Mesh)BindKnifeBlade(blade,gear);
        if(!blade.Mesh)return false;
        var root=gear.transform;
        var inverse=Quaternion.Inverse(root.rotation);
        var pivot=inverse*(blade.Mesh.TransformPoint(KnifeHandle(gear.name))-root.position);
        if(!float.IsFinite(pivot.sqrMagnitude) || pivot.sqrMagnitude>.38f*.38f)return false;
        var from=hand.Turn.Value;
        float to=1-hand.Turn.To;
        hand.Turn=new KnifeTurn{Axis=inverse*blade.Mesh.up,Offset=pivot,From=from,To=to,
            // Distance from the measured pivot to the centre of the four fingers.
            Back=inverse*(-blade.Mesh.right*(gear.name=="GEAR_Knife"?.025f:.018f) + blade.Mesh.forward*.004f),
            Clearance=inverse*(-blade.Mesh.up*.024f),
            InitialOpen=hand.Turn.Open,Start=Time.unscaledTime,Duration=Mathf.Max(.18f,.49f*Mathf.Abs(to-from))};
        PulseControllerHaptics(hand.Right,.12f,.03f);
        return true;
    }

    private void SampleKnifeCut(PhysicalHandGrabState hand)
    {
        try
        {
            var blade = _knifeBlades[hand.Right ? 1 : 0];
            var gear = hand.HeldItem;
            if (!IsKnifeForCut(gear) || !CanSampleKnife(hand) || hand.Turn.Moving || _knifeReturn != null)
            {
                ResetKnifeBlade(blade);
                return;
            }
            if (blade.Gear != gear) BindKnifeBlade(blade, gear);
            if (blade.Mesh == null) return;

            Vector3 first = blade.Mesh.TransformPoint(blade.First);
            Vector3 middle = blade.Mesh.TransformPoint(blade.Middle);
            Vector3 last = blade.Mesh.TransformPoint(blade.Last);
            Vector3 point=blade.Mesh.TransformPoint(blade.Point);
            Vector3 previousPoint=blade.PreviousPoint;
            blade.PreviousPoint=point;
            Vector3 previousFirst = blade.PreviousFirst;
            Vector3 previousMiddle = blade.PreviousMiddle;
            Vector3 previousLast = blade.PreviousLast;
            blade.PreviousFirst = first;
            blade.PreviousMiddle = middle;
            blade.PreviousLast = last;
            float now = Time.unscaledTime;
            bool draw = blade.Motion.Sample(ToNumerics(middle), ToNumerics((last - first).normalized), now);
            if (!blade.Motion.Moving || _knifeContact != null || now < _knifeCutRetryAt)
            {
                blade.RecentContact = null;
                return;
            }
            for (int i = handTrial && !viewOnly ? -1 : 0; i < 3; i++)
            {
                Vector3 from = i<0 ? previousPoint : i == 0 ? previousFirst : i == 1 ? previousMiddle : previousLast;
                Vector3 to = i<0 ? point : i == 0 ? first : i == 1 ? middle : last;
                var surface = TraceKnifeBlade(gear, from, to, out var impact);
                if (surface == null) continue;
                var carcass = surface.GetComponentInParent<BodyHarvest>();
                if (carcass == null) carcass = surface.GetComponentInParent<BaseAi>()?.m_BodyHarvest;
                if(i<0){
                    // The tip must lead into the hide. A lateral scrape or
                    // the back of a reversed knife is not a stab.
                    if(!carcass || Vector3.Dot((point-first).normalized,impact.normal)>-.28f ||
                        Vector3.Dot(point-previousPoint,impact.normal)>=-.0005f)continue;
                }else if(carcass && handTrial && !viewOnly)continue;
                var curtain = carcass == null && !workHook ? surface.GetComponentInParent<BreakDown>() : null;
                if (!IsNativeCarcass(carcass) && !IsNativeClothCurtain(curtain)) continue;
                blade.RecentContact = new KnifeContact(hand, gear, carcass, curtain, blade.Motion.StartedAt, now)
                { Entry=impact.point,Normal=impact.normal,Surface=surface,Focus=_p5InteractionFocusGeneration };
                break;
            }
            var recent = blade.RecentContact;
            if (draw && recent != null && recent.Stroke == blade.Motion.StartedAt && now - recent.ContactTime <= .10f)
                _knifeContact = recent;
        }
        catch (Exception error) { KnifeCutFailed(error); }
    }

    private static void BindKnifeBlade(KnifeBlade blade, GearItem gear,bool includeInactive=false)
    {
        ResetKnifeBlade(blade);
        // Three points on each installed blade edge in that mesh's own units.
        // The middle point follows the claw's curve and the survival knife serrations.
        (string meshName, int vertices, blade.First, blade.Middle, blade.Last) = gear.name switch
        {
            "GEAR_KnifeImprovised" => ("OBJ_KnifeImprovised", 1207,
                new Vector3(.0830f, .06157f, -.12023f), new Vector3(.21534f, .06157f, -.12586f), new Vector3(.33971f, .06157f, -.12960f)),
            "GEAR_SurvivalKnife" => ("SurvivalKnifeMesh", 601,
                new Vector3(.02055f, .01293f, .01317f), new Vector3(.05482f, .01293f, .01123f), new Vector3(.08868f, .01293f, .01049f)),
            "GEAR_CougarClawKnife" => ("CougarClawKnifeMesh", 1090,
                new Vector3(.01561f, .01211f, -.02020f), new Vector3(.05279f, .01211f, -.02341f), new Vector3(.08802f, .01211f, -.03650f)),
            _ => ("KnifeMesh", 346,
                new Vector3(.0180f, .01211f, -.01349f), new Vector3(.0550f, .01211f, -.01349f), new Vector3(.08967f, .01211f, -.01042f))
        };
        var source = gear.GetComponentsInChildren<MeshFilter>(includeInactive).FirstOrDefault(f =>
            f != null && f.sharedMesh?.name == meshName && f.sharedMesh.vertexCount == vertices);
        // Terminal vertices from the four installed meshes. Last is the
        // earlier straight-edge sample and remains useful for cloth cuts.
        blade.Point=gear.name switch{
            "GEAR_KnifeImprovised"=>new(.548955f,.061567f,-.012682f),
            "GEAR_SurvivalKnife"=>new(.12094f,.01211f,.00197f),
            "GEAR_CougarClawKnife"=>new(.11594f,.01202f,-.053f),
            _=>new(.120829f,.012107f,.013041f)
        };
        blade.Gear = gear;
        blade.Mesh = source != null ? source.transform : null;
    }

    private Collider TraceKnifeBlade(GearItem gear, Vector3 from, Vector3 to, out RaycastHit impact)
    {
        impact=default;
        var movement = to - from;
        float distance = movement.magnitude;
        if (distance < .001f) return null;
        _knifeHits ??= new Il2CppStructArray<RaycastHit>(24);
        int count = Physics.SphereCastNonAlloc(from, .004f, movement / distance, _knifeHits, distance,
            ~(1 << MotionHandsLayer), QueryTriggerInteraction.Ignore);
        if (count >= _knifeHits.Length) return null;
        var player = GameManager.GetPlayerTransform();
        float nearest = float.PositiveInfinity;
        Collider surface = null;
        for (int i = 0; i < count; i++)
        {
            var hit = _knifeHits[i];
            var collider = hit.collider;
            if (collider == null || hit.distance >= nearest || collider.transform.IsChildOf(gear.transform)
                || (player != null && collider.transform.IsChildOf(player))) continue;
            impact=hit;
            nearest = hit.distance;
            surface = collider;
        }
        return surface;
    }

    private static bool IsNativeCarcass(BodyHarvest carcass)
    {
        if (carcass == null || !carcass.isActiveAndEnabled || !carcass.gameObject.scene.IsValid()) return false;
        var wildlife = carcass.GetComponentInParent<BaseAi>();
        return (wildlife == null || wildlife.m_CurrentHP <= 0f) && carcass.AreResourcesAvailable();
    }

    private static bool IsNativeClothCurtain(BreakDown curtain)
    {
        if (curtain == null || !curtain.gameObject.scene.IsValid() || !curtain.gameObject.activeInHierarchy
#if !WINTERMUTE
            || !curtain.IsEnabled || curtain.EditModeDestroyOnly || curtain.m_CorpseRemoval || curtain.RequiresTool()) return false;
#else
            || !curtain.CanInteract || curtain.RequiresTool())return false;
#endif
        if (curtain.name is not ("OBJ_CurtainA_LOD0" or "OBJ_CurtainB_LOD0" or "OBJ_CurtainB2_LOD0"
            or "OBJ_CurtainC_LOD0" or "OBJ_CurtainC2_LOD0" or "OBJ_CurtainD_LOD0" or "OBJ_CurtainE_LOD0"
            or "OBJ_CurtainF_LOD0" or "OBJ_CurtainG_LOD0" or "OBJ_CurtainG2_LOD0" or "OBJ_CurtainH_LOD0"
            or "OBJ_CurtainH2_LOD0" or "OBJ_CurtainI_LOD0" or "OBJ_CurtainI2_LOD0")) return false;
        var yields = curtain.m_YieldObject;
        return yields != null && yields.Any() && yields.All(g => g != null && g.name == "GEAR_Cloth");
    }

    private void CommitKnifeCut()
    {
        var contact = _knifeContact;
        _knifeContact = null;
        try
        {
            if (_knifeReturn != null)
            {
                ResumeKnifeAfterCut();
                return;
            }
            if (contact == null || !CanSampleKnife(contact.Hand)
                || contact.Gear == null || contact.Hand.HeldItem != contact.Gear || IsModalWorldInteractionUiActive()) return;
            var player = GameManager.GetPlayerManagerComponent();
            if (player == null || player.GetControlMode() != PlayerControlMode.Normal || player.IsActionInProgress
                || !(contact.Gear.CurrentHP > 0f)) return;

            float age=Time.unscaledTime-contact.ContactTime;
            if(age<0 || age>(contact.Withdraw?3f:.11f))return;
            if(handTrial && contact.Carcass){
                // Keep the real mesh, wrist rig, grip and world camera under
                // tracking while the edge is inside the dead animal.
                bool right=contact.Hand.Right;
                var blade=_knifeBlades[right?1:0];
                if(!_sessionFocused || !Application.isFocused || contact.Focus!=_p5InteractionFocusGeneration ||
                   !(right?_rightControllerTracked:_leftControllerTracked) || !blade.Mesh ||
                   blade.Gear!=contact.Gear || !IsNativeCarcass(contact.Carcass) ||
                   !(right?_rightGripButton:_leftGripButton).Held)return;
                // The normal comes from the first swept collision. The tool
                // remains in the tracked fist until the entire edge is clear.
                float Depth(Vector3 vertex)=>Vector3.Dot(contact.Entry-blade.Mesh.TransformPoint(vertex),contact.Normal);
                float inside=Depth(blade.Point);
                float edgeInside=Mathf.Max(inside,Mathf.Max(Depth(blade.First),Mathf.Max(Depth(blade.Middle),Depth(blade.Last))));
                if(!contact.Withdraw){
                    contact.Withdraw=true;
                    PulseControllerHaptics(right,.17f,.036f);
                }
                contact.Depth=Mathf.Max(contact.Depth,inside);
                if(!contact.Set && inside>=DressingStroke.Pierce){
                    contact.Set=true;
                    contact.AnchorPoint=blade.Mesh.TransformPoint(blade.Middle);
                    PulseControllerHaptics(right,.43f,.065f);
                }
                if(contact.Set){
                    // Follow the penetration axis. Resist sideways skating and
                    // bottom out against the heel of this particular mesh.
                    var slip=Vector3.ProjectOnPlane(blade.Mesh.TransformPoint(blade.Middle)-contact.AnchorPoint,contact.Normal);
                    float length=Vector3.Distance(blade.Mesh.TransformPoint(blade.First),blade.Mesh.TransformPoint(blade.Point));
                    float load=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.002f,.025f,inside));
                    var stop=contact.Normal*Mathf.Max(0,inside-length*.91f);
                    var force=Vector3.ClampMagnitude(stop-.42f*slip,.023f)*load;
                    contact.Resistance=Vector3.Lerp(contact.Resistance,force,1-Mathf.Exp(-52f*Time.unscaledDeltaTime));
                }
                if(age<.09f || edgeInside>-.008f){
                    _knifeContact=contact;
                    return;
                }
                // Touching fur alone must not open the skinning UI.
                if(!contact.Set || Vector3.Distance(blade.Mesh.TransformPoint(blade.Middle),contact.Entry)>.85f)return;
                PulseControllerHaptics(right,.23f,.042f);
                LoggerInstance.Msg($"P5-KNIFE-CUT withdrew depth={contact.Depth:F3} age={age:F3}");
            }
            var harvest = IsNativeCarcass(contact.Carcass) ? InterfaceManager.GetPanel<Panel_BodyHarvest>() : null;
            var breakdown = IsNativeClothCurtain(contact.Curtain) ? InterfaceManager.GetPanel<Panel_BreakDown>() : null;
            if (harvest == null && breakdown == null) return;
            var anchor = contact.Hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
            if (anchor == null) return;
            _knifeCutRetryAt = Time.unscaledTime + .5f;
            PrepareCutView(contact,anchor,harvest);

            // Native harvest enumerates inventory tools. Borrow the exact held
            // instance and leave time, yields, hunger and wear to TLD itself.
            if (!contact.Gear.m_InPlayerInventory
                && !CommitHeldItemToInventory(contact.Hand, contact.Gear, anchor, doorTransfer: false)) return;
            if (contact.Gear == null || !contact.Gear.m_InPlayerInventory) return;
            _knifeReturn = new KnifeReturn(contact, harvest, breakdown, SceneManager.GetActiveScene().handle);
            if (harvest != null)
            {
                if (!harvest.CanEnable(contact.Carcass)) return;
#if !WINTERMUTE
                contact.Carcass.InteractWithBodyHarvest(playBookEndAnimation: false);
#else
        if(!GameManager.GetPlayerManagerComponent().ProcessBodyHarvestInteraction(contact.Carcass,false))return;
#endif
                if (!harvest.IsEnabled() || !harvest.IsCurrent(contact.Carcass)) return;
                var tools = harvest.m_Tools;
                if (tools != null)
                {
                    for (int i = 0; i < tools.Count; i++)
                    {
                        if (tools[i] != contact.Gear) continue;
                        for (int step = 0; step < tools.Count && harvest.m_SelectedToolItemIndex != i; step++)
                            harvest.OnToolNext();
                        break;
                    }
                }
            }
            else if (!contact.Curtain.PerformInteraction() || !breakdown.IsEnabled() || breakdown.m_BreakDown != contact.Curtain)
                return;
            LoggerInstance.Msg($"P5-KNIFE-CUT opened native target={contact.Carcass?.name ?? contact.Curtain?.name} tool={contact.Gear.name} right={contact.Hand.Right}");
        }
        catch (Exception error) { KnifeCutFailed(error); }
    }

    private void ResumeKnifeAfterCut()
    {
        var pending = _knifeReturn;
        var contact = pending.Contact;
        var hand = contact.Hand;
        var gear = contact.Gear;
        if (pending.Scene != SceneManager.GetActiveScene().handle || !HoldsWoodChopGrip(hand) || gear == null
            || !gear.m_InPlayerInventory || gear.m_CantDropItem || !(gear.CurrentHP > 0f)
            || HandOwnsItem(hand) || IsGearOwnedByEitherVrHand(gear))
        {
            _knifeReturn = null;
            return;
        }
        if (pending.Harvest?.IsHarvestingOrQuartering() == true || pending.Breakdown?.IsBreakingDown() == true) return;
        if (pending.Harvest?.IsEnabled() == true || pending.Breakdown?.IsEnabled() == true)
        {
            if (pending.Harvest != null && !pending.Harvest.IsCurrent(contact.Carcass)
                || pending.Breakdown != null && pending.Breakdown.m_BreakDown != contact.Curtain) _knifeReturn = null;
            return;
        }
        float now = Time.unscaledTime;
        if (float.IsNaN(pending.ClosedAt)) pending.ClosedAt = now;
        if (now - pending.ClosedAt >= .75f)
        {
            _knifeReturn = null;
            return;
        }
        var player = GameManager.GetPlayerManagerComponent();
        if (!CanSampleKnife(hand) || IsModalWorldInteractionUiActive() || player == null
            || player.GetControlMode() != PlayerControlMode.Normal || player.IsActionInProgress) return;
        var anchor = hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
        _knifeReturn = null;
        if (anchor == null || player.m_ItemInHands == gear) return;
        var world = gear.Drop(1, playSound: false, stickToFeet: false, force: false);
        if (!TryGetLiveGearItem(world, out var itemInWorld) || itemInWorld.m_InPlayerInventory) return;
#if !WINTERMUTE
        itemInWorld.InitializeInteraction();
#endif
        itemInWorld.transform.position = anchor.position;
        BeginPhysicalGrab(hand, anchor, itemInWorld, suppressItemInfoPresentation: true);
        if (hand.HeldItem != itemInWorld)
            player.ProcessPickupItemInteraction(itemInWorld, forceEquip: false, forceEquipImmediate: true, skipAudio: true);
        else if (contact.HeldTurn.To==1 && !hand.KeepTouch && itemInWorld==gear)
        {
            var turn=contact.HeldTurn;
            turn.Start=Time.unscaledTime;
            turn.From=turn.To;
            hand.Turn=turn;
            FollowHeldPhysicalItem(hand,anchor);
        }
    }

    private void KnifeCutFailed(Exception error)
    {
        _knifeCutFault = true;
        ClearKnifeCut();
        LoggerInstance.Warning("Optional knife interaction stopped: " + error.Message);
    }

    private void ClearKnifeCut()
    {
        _knifeContact = null;
        _knifeReturn = null;
        ReleaseCutView();
        foreach (var blade in _knifeBlades) ResetKnifeBlade(blade);
    }

    private static void ResetKnifeBlade(KnifeBlade blade)
    {
        blade.Gear = null;
        blade.Mesh = null;
        blade.RecentContact = null;
        blade.Motion.Reset();
    }
}
