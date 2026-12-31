using Il2Cpp;
using TLDVR.MatchboxLab;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class WoodMatchSession
    {
        internal PhysicalHandGrabState Holder, Picker;
        internal GearItem Gear;
        internal int BoxId;
        internal MatchboxSequence Sequence;
        internal Mesh ClosedSleeve, OpenSleeve, DrawerMesh;
        internal MeshFilter BoxFilter;
        internal MeshRenderer OriginalBoxRenderer;
        internal bool OriginalBoxHidden, Paper;
        internal float ReachUntil,ShakeAt,Slide,PinchGrace;
        internal bool Closing;
        internal Texture2D Board;
        internal Mesh TouchMesh;
        internal int InitialUnits;
        internal bool Inventory,LatchedBox,LatchedStick,ReturnOpen,ManualTray,TrayHeld;
        internal GearItem Shell;
        internal bool Separate;
        internal int ContactSide;
        internal Vector3 Constraint;
        internal Vector3 AppliedAt;
        internal bool Applied;
        internal void Project(Transform item)
        {
            if (!item || Constraint.sqrMagnitude<1e-12f){Applied=false;return;}
            item.position+=Constraint;
            AppliedAt=item.position;
            Applied=true;
        }
        internal Vector3 LastHead,LastHeel,Heel;
        internal bool HasHeel;
        internal bool HasHead,Warm;
        internal float TrayTarget,TrayStart,TrayHandStart;
        internal Vector3 LastVelocity;
        internal Transform Cover,Printed;
        internal Material DrawerMaterial;
        internal Transform Box, Drawer, SelectedStick;
        internal Vector3 HolderPosition, Mouth, HolderChannels;
        internal MotionHandVisual HolderVisual;
        internal P5AuthoredGunPose BoxGrip;
        internal Transform PriorAttachment;
        internal Quaternion HolderRotation, HolderWrist;
        internal Bounds SleeveBounds;
        internal MeshFilter NativeStick;
        internal Mesh BoundStickMesh;
        internal Transform CheckedNativeVisual;
        internal float RetryTipAt;
        internal Vector3 Tip;
    }

    private WoodMatchSession _woodMatch;
    private readonly bool _woodMatchLab = Environment.GetEnvironmentVariable("TLDVR_WOOD_MATCH_LAB") != "0";
    private bool _woodMatchFault;

    private bool TryPhysicalWoodMatches(PhysicalHandGrabState hand, PhysicalHandGrabState other,
        Transform anchor, MotionButtonState grip, bool triggerPressed)
    {
        if (!_woodMatchLab || _woodMatchFault) return false;
        bool pinch=hand.Right?_rightTriggerHeld:_leftTriggerHeld;
        if (_woodMatch==null && hand.NativeWoodMatchCarrier && hand.NativeWoodMatchCarrier==hand.NativeEquippedItem){
            if(!pinch)ReleaseSingleMatch(hand);
            return true;
        }
        try
        {
            var s = _woodMatch;
            var gear = s == null ? hand.HeldItem : null;
            bool trayRequest=s==null && !(other.Right?_rightTriggerHeld:_leftTriggerHeld) && triggerPressed && other.HeldItem?.name=="GEAR_WoodMatches" &&
                !HandOwnsItem(hand) && WoodMatchGripHeld(other) && anchor &&
                TryGetGearWorldVisualBounds(other.HeldItem,out var boxBounds) &&
                boxBounds.SqrDistance(ReceivingPalm(hand)??anchor.position)<.045f*.045f;
            // The holding hand can open the box with Trigger. Pulling the drawer
            // with the other hand remains available for manual operation.
            if (s == null && !trayRequest && (!triggerPressed || gear?.name is not ("GEAR_PackMatches" or "GEAR_WoodMatches"))) return false;
            if (!WoodMatchHandsAvailable())
            {
                ClearPhysicalWoodMatches();
                return false;
            }
            if (s == null)
            {
                var holder=trayRequest?other:hand;
                var picker=trayRequest?hand:other;
                gear=holder.HeldItem;
                var holderAnchor=holder.Right?_rightControllerAnchor:_leftControllerAnchor;
                if ((!WoodMatchGripHeld(holder) && !holder.WaitForRecoveryGrip) || HandOwnsItem(picker) || gear.m_MatchesItem?.IsBurning() != false
                    || !(gear.m_StackableItem?.m_Units > 0))return true;
                if(!OpenWoodMatches(holder,picker,holderAnchor,gear))PulseControllerHaptics(holder.Right,.12f,.04f);
                if(_woodMatch!=null){
                    _woodMatch.Inventory=holder.WaitForRecoveryGrip;
                    if(!trayRequest && (picker.Right?_rightTriggerHeld:_leftTriggerHeld))
                        _woodMatch.ReachUntil=Time.unscaledTime+.55f;
                }
                if(trayRequest && _woodMatch is { } opened){
                    opened.ManualTray=true;
                    opened.TrayHeld=true;
                    opened.TrayHandStart=opened.Box.InverseTransformPoint(anchor.position).x;
                    opened.TrayStart=0f;
                }
                return true;
            }

            if (hand == s.Holder)
            {
                if(grip.Held){s.LatchedBox=true;hand.WaitForRecoveryGrip=false;}
                if ((!grip.Held && (!s.Inventory || s.LatchedBox)) || (s.Sequence.Phase == MatchPhase.Open && hand.HeldItem != s.Gear))
                {
                    ClearPhysicalWoodMatches();
                    return false;
                }
                if(triggerPressed && s.Sequence.Phase==MatchPhase.Held){
                    s.ManualTray=false;
                    s.ReturnOpen=!s.ReturnOpen;
                    PulseControllerHaptics(hand.Right,.15f,.024f);
                    return true;
                }
                if (triggerPressed && s.Sequence.Phase == MatchPhase.Open)
                {
                    s.ManualTray=false;
                    s.Closing=!s.Closing;
                    s.ReachUntil=0;
                    return true;
                }
                return true;
            }

            if (hand != s.Picker) return false;
            if (s.ManualTray && anchor && s.Box && (s.Sequence.Phase is MatchPhase.Open or MatchPhase.Held)){
                bool trigger=hand.Right?_rightTriggerHeld:_leftTriggerHeld;
                var local=s.Box.InverseTransformPoint(anchor.position);
                if(triggerPressed && s.Sequence.Phase==MatchPhase.Open && s.TrayTarget<WoodMatchDrawerLayout.Travel-.008f && (!HandOwnsItem(hand) || hand.NativeEquippedItem==s.Gear) &&
                    Mathf.Abs(local.x-(s.SleeveBounds.max.x+s.TrayTarget))<.055f &&
                    Mathf.Abs(local.z-s.SleeveBounds.center.z)<.06f &&
                    Mathf.Abs(local.y-s.SleeveBounds.center.y)<.06f){
                    s.TrayHeld=true;s.TrayStart=s.TrayTarget;s.TrayHandStart=local.x;
                }
                if(s.TrayHeld && trigger){
                    s.TrayTarget=Mathf.Clamp(s.TrayStart+local.x-s.TrayHandStart,0f,WoodMatchDrawerLayout.Travel);
                    s.ReturnOpen=s.TrayTarget>.003f;
                    return true;
                }
                s.TrayHeld=false;
            }
            if (s.Sequence.Phase == MatchPhase.Open)
            {
                if(s.Closing)return pinch || grip.Held;
                if (triggerPressed) s.ReachUntil=Time.unscaledTime+.55f;
                if (pinch && Time.unscaledTime<=s.ReachUntil && !HandOwnsItem(hand)
                    && TryReachOpenedWoodMatch(s, hand, out var fromMouth)
                    && s.Sequence.TryExtract(s.BoxId, hand.Right, true, ToNumerics(fromMouth)))
                {
                    double started=Time.realtimeSinceStartupAsDouble;
                    bool took=TakeSingleMatch(s,hand,anchor);
                    double split=Time.realtimeSinceStartupAsDouble;
                    if(!took || !TryActivateHeldPhysicalItem(hand, anchor)
                    || hand.NativeEquippedItem == null || hand.NativeEquippedItem.name is not ("GEAR_WoodMatches" or "GEAR_PackMatches")
                        || hand.NativeEquippedItem.m_MatchesItem?.IsBurning() != false)
                    {
                        ClearPhysicalWoodMatches();
                        return true;
                    }
                    SupportNote($"match draw splitMs={(split-started)*1000:F1} equipMs={(Time.realtimeSinceStartupAsDouble-split)*1000:F1}");
                    s.SelectedStick.gameObject.SetActive(false);
                    s.ReturnOpen=true;
                    s.Gear = hand.NativeEquippedItem; s.LatchedStick=true;
                    s.PinchGrace=Time.unscaledTime+.09f;
                    hand.NativeWoodMatchCarrier = s.Gear;
                    if (!s.Gear.m_MatchesItem.IsFresh()) s.Gear.m_MatchesItem.OnEquip();
                    LoggerInstance.Msg($"P5-WOOD-MATCH extracted box={s.BoxId} native={s.Gear.GetInstanceID()} right={hand.Right}");
                    return true;
                }
                // The second grip belongs to the exposed matches while open,
                // never let the generic transfer take the whole packet.
                return pinch || grip.Held;
            }
            if(hand.NativeEquippedItem!=s.Gear){
                ClearPhysicalWoodMatches();
                return false;
            }
            if(s.Inventory && !s.LatchedStick){
                if(!pinch)return true;
                s.LatchedStick=true;
            }
            if(!pinch && Time.unscaledTime>=s.PinchGrace)ReturnSingleMatch(s);
            return true;
        }
        catch (Exception error)
        {
            _woodMatchFault = true;
            ClearPhysicalWoodMatches();
            LoggerInstance.Warning("Optional wooden matches interaction stopped: " + error.Message);
            return false;
        }
    }

    // Split only one native unit out of a loose stack. The original pack
    // stays a world object in the box hand, even while the other is alight.
    private bool TakeSingleMatch(WoodMatchSession session, PhysicalHandGrabState hand, Transform anchor)
    {
        var pack=session.Shell;
        if(!IsMatchPack(pack) || session.Holder.HeldItem!=pack || pack.m_InPlayerInventory)return false;
        int count=pack.m_StackableItem.m_Units;
        if(count==1){
            session.OriginalBoxRenderer.forceRenderingOff=session.OriginalBoxHidden;
            TransferPhysicalItemBetweenHands(hand,anchor,session.Holder);
            return hand.HeldItem==pack;
        }
#if !WINTERMUTE
        var single=pack.InstantiateStackable(1);
        if(!single || single==pack)return false;
#else
        var matchObject=pack.InstantiateStackable(1);
        if(!matchObject || matchObject==pack.gameObject)return false;
        var single=matchObject.GetComponent<GearItem>();
        if(!single){UnityEngine.Object.Destroy(matchObject);return false;}
#endif
        if(single.m_StackableItem?.m_Units!=1 || single.name!=pack.name || pack.m_StackableItem.m_Units!=count){
            UnityEngine.Object.Destroy(single.gameObject);
            return false;
        }
        pack.m_StackableItem.m_Units=count-1;
        session.Separate=true;
        single.transform.position=anchor.position;
        single.gameObject.SetActive(true);
#if !WINTERMUTE
        single.InitializeInteraction();
#endif
        BeginPhysicalGrab(hand,anchor,single,suppressItemInfoPresentation:true);
        return hand.HeldItem==single;
    }

    private void ReleaseSingleMatch(PhysicalHandGrabState hand)
    {
        var item=hand.NativeWoodMatchCarrier;
        if(!item || hand.NativeEquippedItem!=item)return;
        hand.NativeGripLatched=false;
        if(item.m_MatchesItem.IsBurning()){
            hand.NativeWoodMatchFx?.Extinguish();
#if !WINTERMUTE
            item.m_MatchesItem.PutoutMatch(true,false);
#else
            item.m_MatchesItem.PutOut(true);
#endif
        }
        else StowNativeEquippedGrab(hand);
    }

    private void ReturnSingleMatch(WoodMatchSession session)
    {
        var hand=session.Picker;
        var holder=session.Holder;
        var unit=session.Gear;
        bool unused=unit && unit.m_MatchesItem.IsFresh() && !unit.m_MatchesItem.IsBurning();
        ClearPhysicalWoodMatches();
        ReleaseSingleMatch(hand);
        var pack=holder.HeldItem;
        if(unused && IsMatchPack(unit) && unit.m_InPlayerInventory && P5OwnsInventoryGear(unit)){
            if(session.Separate && pack && pack==session.Shell && pack.name==unit.name &&
                !pack.m_InPlayerInventory && pack.m_StackableItem.m_Units==session.InitialUnits-1){
                var inventory=GameManager.GetInventoryComponent();
                if(inventory){
                    if(unit.m_StackableItem.m_Units>1)unit.m_StackableItem.m_Units--;
#if WINTERMUTE
                    else inventory.DestroyGear(unit.gameObject);
#else
                    else inventory.DestroyGear(unit);
#endif
                    pack.m_StackableItem.m_Units++;
                }
            }else if(!session.Separate && !HandOwnsItem(holder)){
                ReturnBorrowedTool(GameManager.GetPlayerManagerComponent(),holder,unit,
                    Mathf.Min(session.InitialUnits,unit.m_StackableItem.m_Units));
                pack=holder.HeldItem;
            }
        }
        if(!pack || !IsMatchPack(pack))return;
        holder.WaitForRecoveryGrip=session.Inventory && !session.LatchedBox;
        var anchor=holder.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(anchor && !HandOwnsItem(hand) && OpenWoodMatches(holder,hand,anchor,pack,true) && _woodMatch!=null)
            _woodMatch.Inventory=holder.WaitForRecoveryGrip;
    }

    private static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.x, v.y, v.z);

    private bool WoodMatchHandsAvailable() => _sessionFocused && _leftControllerTracked && _rightControllerTracked
        && _calibrationHand == null && !_p5WristCalibrationActive && !IsModalWorldInteractionUiActive();

    private bool WoodMatchGripHeld(PhysicalHandGrabState hand) =>
        hand.Right ? _rightGripButton.Held : _leftGripButton.Held;

    private static bool IsFreshWoodMatchCarrier(PhysicalHandGrabState hand) =>
        hand.NativeWoodMatchCarrier != null && hand.NativeWoodMatchCarrier == hand.NativeEquippedItem
        && hand.NativeEquippedItem.m_MatchesItem is { } matches && matches.IsFresh() && !matches.IsBurning();

    private static Transform FindWoodMatchFxHook(PhysicalHandGrabState hand, GameObject renderable)
    {
        if (renderable.name != "FPHand_Matches_Rig" || hand.NativeWoodMatchCarrier == null
            || hand.NativeWoodMatchCarrier != hand.NativeEquippedItem) return null;
        var hook = renderable.transform.Find("GAME_DATA/origin/FX_Hook");
        return hook != null && hook.Find("FX/MatchFlame")?.GetComponent<ParticleSystem>() != null ? hook : null;
    }

    private void BindWoodMatchFx(PhysicalHandGrabState hand, Transform hook, Transform sourceProp)
    {
        var before = new NativeEffectTransformState(hook,true);
        try
        {
            // Leave FX local to its original hook. The native burn update
            // writes the local slide of this same effect object.
            var pose = new WoodMatchFxPose(hook, sourceProp);
            if(pose.Glow)hand.NativeOriginalWeaponEffectTransformStates.Add(new NativeEffectTransformState(pose.Glow));
            // The desktop animation moves its origin again after LateUpdate.
            // Keep the native emitter with the tracked visual until Restore.
            hook.SetParent(hand.NativeDetachedWeaponRoot.transform,true);
            SetLayerRecursively(hook, MotionHandsLayer);
            hand.NativeOriginalWeaponEffectTransformStates.Add(before);
            hand.NativeWoodMatchFx = pose;
        }
        catch (Exception error)
        {
            before.Restore();
            LoggerInstance.Warning("Tracked wood match effect unavailable: " + error.Message);
        }
    }

    private void EquipInventoryPack(PhysicalHandGrabState picker,GearItem gear){
        if(!_woodMatchLab || _woodMatchFault || _woodMatch!=null || !gear || !gear.m_MatchesItem ||
            gear.name is not ("GEAR_WoodMatches" or "GEAR_PackMatches") || gear.m_MatchesItem.IsBurning())return;
        picker.NativeWoodMatchCarrier=gear;
        var holder=picker.Right?_leftPhysicalGrab:_rightPhysicalGrab;
        var anchor=holder.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(!anchor || HandOwnsItem(holder) || !WoodMatchHandsAvailable())return;
        var prior=holder.UtilityGrip;
        try{
            if(!BindUtilityGrip(holder,gear))return;
            if(!OpenWoodMatches(holder,picker,anchor,gear,true) || _woodMatch==null)return;
            var s=_woodMatch;
            if(!s.Sequence.TryExtract(s.BoxId,picker.Right,true,System.Numerics.Vector3.Zero)){ClearPhysicalWoodMatches();return;}
            s.Inventory=true;
            s.SelectedStick.gameObject.SetActive(false);
            s.OriginalBoxRenderer.forceRenderingOff=s.OriginalBoxHidden;
        }catch{ClearPhysicalWoodMatches();}
        finally{holder.UtilityGrip=prior;}
    }

    private bool OpenWoodMatches(PhysicalHandGrabState holder, PhysicalHandGrabState picker, Transform anchor, GearItem gear,bool inventory=false)
    {
        bool paper=gear.name=="GEAR_PackMatches";
        var expected=paper?new Vector3(.080f,.01346f,.06508f):new Vector3(.10334f,.020f,.048f);
        var source = gear.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f =>
            f != null && f.sharedMesh!=null && (paper ? (f.sharedMesh.bounds.size-expected).sqrMagnitude<.000001f :
            f.sharedMesh.name=="OBJ_WoodMatches_LOD0" && f.sharedMesh.vertexCount==194));
        var renderer = source?.GetComponent<MeshRenderer>();
        if (renderer == null || (!paper && !source.sharedMesh.isReadable) || gear.m_StackableItem == null)
        {
            LoggerInstance.Msg($"P5-WOOD-MATCH source box mesh readable={source?.sharedMesh?.isReadable} renderer={renderer != null}");
            return false;
        }
        var size = source.sharedMesh.bounds.size;
        if ((size - expected).sqrMagnitude > .000001f)
        {
            LoggerInstance.Msg($"P5-WOOD-MATCH unexpected original box size={size}");
            return false;
        }
        var binding = holder.UtilityGrip;
        var grasp = binding?.Hand;
        if (grasp?.PoseRenderer == null || binding.Gear != gear || (!paper && !binding.FixedWoodMatch))
            return false;
        float upDot = Vector3.Dot(source.transform.up, Vector3.up);
        // The player controls the tray angle. An attempted opening in the
        // wrong orientation must not fall through to ordinary item Trigger.
        if (!inventory && paper && !WoodMatchDrawerLayout.AllowsOpening(upDot,paper)) {
            PulseControllerHaptics(holder.Right,.13f,.065f);
            return true;
        }
        var matches = OriginalWoodMatchMesh(gear);
        if (matches?.sharedMesh == null)
        {
            LoggerInstance.Msg("P5-WOOD-MATCH original wooden part unavailable");
            return false;
        }

        var calibration = GetGripCalibrationPose(gear, holder.Right, create: false, holder.NativeAlternateGripTarget);
        var channels = binding.Channels + new Vector3(calibration?.HandClosure ?? 0f, 0f, calibration?.HandThumb ?? 0f);
        var s = new WoodMatchSession { Paper=paper, Holder = holder, Picker = picker, Gear = gear, BoxId = gear.GetInstanceID(),
            Shell=gear, InitialUnits=gear.m_StackableItem.m_Units,
            Sequence = new MatchboxSequence(paper?new StrikerStrip(PaperStriker.Length,PaperStriker.Width):new StrikerStrip(.082f,WoodMatchDrawerLayout.HeadContactWidth)), OriginalBoxRenderer = renderer,
            OriginalBoxHidden = renderer.forceRenderingOff, HolderVisual = grasp, HolderChannels = channels,
            HolderWrist = Quaternion.Inverse(anchor.rotation) * grasp.HandObject.transform.rotation };
        if (!s.Sequence.TryOpen(s.BoxId, holder.Right, gear.m_StackableItem.m_Units, true, true))
        {
            LoggerInstance.Msg($"P5-WOOD-MATCH sequence refused box={s.BoxId}");
            return false;
        }
        _woodMatch = s;
        var bounds = s.SleeveBounds = source.sharedMesh.bounds;
        s.Box = WoodMatchModel("TLDVR-WoodMatches", null);
        s.Box.localScale = source.transform.lossyScale;
        s.BoxGrip = binding.BoxGrip;
        if (s.BoxGrip != null){s.PriorAttachment=s.BoxGrip.Attachment; s.BoxGrip.Attachment = s.Box;}
        s.HolderPosition = anchor.InverseTransformPoint(source.transform.position);
        s.HolderRotation = Quaternion.Inverse(anchor.rotation) * source.transform.rotation;
        if(inventory){
            var hand=s.BoxGrip!=null ? grasp.HandObject.transform : grasp.PoseRenderer.transform;
            var rotation=hand.rotation*binding.HandRotation;
            var position=hand.TransformPoint(binding.HandPoint)-rotation*Vector3.Scale(binding.ItemCentre,gear.transform.lossyScale);
            s.HolderPosition=anchor.InverseTransformPoint(position+rotation*Vector3.Scale(gear.transform.InverseTransformPoint(source.transform.position),gear.transform.lossyScale));
            s.HolderRotation=Quaternion.Inverse(anchor.rotation)*rotation*Quaternion.Inverse(gear.transform.rotation)*source.transform.rotation;
        }
        s.Box.SetPositionAndRotation(anchor.TransformPoint(s.HolderPosition),anchor.rotation*s.HolderRotation);
        // Keep the open sleeve in the tracked frame even between LateUpdate
        // and the render pose refresh. Preserve its world scale.
        s.Box.SetParent(anchor,true);

        if (!paper) {
        s.OpenSleeve = UnityEngine.Object.Instantiate(source.sharedMesh).TryCast<Mesh>();
        var vertices = source.sharedMesh.vertices;
        var indices = source.sharedMesh.triangles;
        var opened = new List<int>(indices.Length);
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            if (Mathf.Min(vertices[a].x, Mathf.Min(vertices[b].x, vertices[c].x)) >= bounds.max.x - .0005f) continue;
            opened.Add(a); opened.Add(b); opened.Add(c);
        }
        if (indices.Length - opened.Count != 16 * 3)
        {
            LoggerInstance.Msg($"P5-WOOD-MATCH unexpected sleeve end triangles={(indices.Length - opened.Count) / 3}");
            ClearPhysicalWoodMatches();
            return false;
        }
        s.OpenSleeve.triangles = opened.ToArray();
        }
        s.BoxFilter = s.Box.gameObject.AddComponent<MeshFilter>();
        // Extracting the last unit from a split stack can merge it back
        // into another stack. Its GameObject then dies before the tray
        // closes. Retain the shared asset, never the transient component.
        s.ClosedSleeve = source.sharedMesh;
        s.BoxFilter.sharedMesh = s.ClosedSleeve;
        s.Box.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        s.Drawer = WoodMatchModel("TLDVR-WoodMatches-Tray", s.Box);
        s.Drawer.gameObject.SetActive(false);
        if(paper){
            // The matchbook folds about its short edge. Reuse its actual printed
            // cover. Only the hinge and the printed face rotate.
            s.Cover=WoodMatchModel("Fold",s.Box);
            s.Cover.localPosition=new Vector3(bounds.min.x,bounds.max.y,bounds.center.z);
            var flap=s.Printed=WoodMatchModel("Printed cover",s.Cover);
            flap.localScale=new Vector3(1,.065f,1);
            flap.localPosition=new Vector3(-bounds.min.x,-bounds.min.y*.065f,-bounds.center.z);
            flap.gameObject.AddComponent<MeshFilter>().sharedMesh=source.sharedMesh;
            flap.gameObject.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            s.Cover.gameObject.SetActive(false);
        }else{
        s.DrawerMesh = WoodMatchDrawer();
        s.Drawer.gameObject.AddComponent<MeshFilter>().sharedMesh = s.DrawerMesh;
        // Use the installed simple texture shader already exercised by the
        // action wheel. The default unlit colour shader can be stripped.
        var shader = Shader.Find("UI/Default") ?? Shader.Find("Unlit/Transparent");
        if (shader == null)
        {
            LoggerInstance.Msg("P5-WOOD-MATCH no installed tray shader");
            ClearPhysicalWoodMatches();
            return false;
        }
        s.DrawerMaterial = new Material(shader) {
            mainTexture = s.Board = TrayBoard(),
            color = Color.white
        };
        s.Drawer.gameObject.AddComponent<MeshRenderer>().sharedMaterial = s.DrawerMaterial;
        }
        int displayedMatches = Mathf.Min(paper ? 6 : 12, gear.m_StackableItem.m_Units);
        int lanes=paper?6:4; int selected = displayedMatches-1;
        float stickOrigin = WoodMatchDrawerLayout.StickOrigin(matches.sharedMesh.bounds.min.y);
        for (int i = 0; i < displayedMatches; i++)
        {
            var stick = WoodMatchModel("TLDVR-WoodMatches-Tray-Stick", s.Drawer);
            stick.localPosition = new Vector3(stickOrigin, WoodMatchDrawerLayout.StickHeight,
                WoodMatchDrawerLayout.StickLane(i%lanes,Mathf.Min(lanes,displayedMatches-(i/lanes)*lanes)));
            stick.localPosition+=Vector3.up*((i/lanes)*.0035f);
            if(paper)stick.localPosition+=new Vector3(bounds.center.x,bounds.max.y+.003f-WoodMatchDrawerLayout.StickHeight,bounds.center.z);
            stick.localRotation = Quaternion.AngleAxis(90f, Vector3.forward);
            stick.gameObject.AddComponent<MeshFilter>().sharedMesh = matches.sharedMesh;
            stick.gameObject.AddComponent<MeshRenderer>().sharedMaterials = matches.sharedMaterials;
            if (i == selected) s.SelectedStick = stick;
        }
        s.Mouth = s.SelectedStick.localPosition + Vector3.right *
            ((paper?0f:WoodMatchDrawerLayout.Travel) - WoodMatchDrawerLayout.ShaftGrip);
        renderer.forceRenderingOff = true;
        LoggerInstance.Msg($"P5-WOOD-MATCH opened box={s.BoxId} units={gear.m_StackableItem.m_Units} right={holder.Right}");
        return true;
    }

    private SkinnedMeshRenderer OriginalWoodMatchMesh(GearItem gear)
    {
#if !WINTERMUTE
        var item = gear.GetFPSItem();
        var camera = GameManager.GetVpFPSCamera();
        var weapon = item == null || camera == null ? null : camera.GetWeaponFromItemData(item);
#else
        var item=gear;
        var camera=GameManager.GetVpFPSCamera();
        var weapon=camera && gear ? camera.GetWeaponFromID(gear.GetFPSMeshID()) : null;
#endif
        var prefab = weapon?.m_FirstPersonWeaponRightHandPrefab;
        LoggerInstance.Msg($"P5-WOOD-MATCH native source item={item?.name} owner={weapon?.name} prefab={prefab?.name}");
        if (prefab == null || prefab.name != "FPH_Match") return null;
        return prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).SingleOrDefault(r =>
            r?.sharedMesh?.name == "WoodenMatchMesh" && r.sharedMesh.vertexCount == 57);
    }

    private static Transform WoodMatchModel(string name, Transform parent)
    {
        var model = new GameObject(name) { layer = MotionHandsLayer };
        model.transform.SetParent(parent, false);
        return model.transform;
    }

    private static Texture2D TrayBoard()
    {
        const int n=64;
        var paper=new Texture2D(n,n,TextureFormat.RGBA32,true);
        var grain=new System.Random(214);
        var pixels=new Color[n*n];
        for(int y=0;y<n;y++){
            float fiber=0;
            for(int x=0;x<n;x++){
                fiber=fiber*.72f+((float)grain.NextDouble()-.5f)*.075f;
                float fold=Mathf.Min(x,n-1-x,Mathf.Min(y,n-1-y));
                float light=.82f+Mathf.Min(fold,4)*.045f+fiber;
                pixels[y*n+x]=new Color(.64f*light,.475f*light,.31f*light,1);
            }
        }
        paper.SetPixels(pixels);
        paper.Apply(true,true);
        return paper;
    }

    private static Mesh WoodMatchDrawer()
    {
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        void Panel(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int start = vertices.Count;
            vertices.AddRange(new[] { a, b, c, d });
            uv.AddRange(new[]{Vector2.zero, Vector2.right, Vector2.one, Vector2.up});
            triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3,
                start + 2, start + 1, start, start + 3, start + 2, start });
        }
        const float x = WoodMatchDrawerLayout.HalfLength, z = WoodMatchDrawerLayout.HalfWidth,
            bottom = WoodMatchDrawerLayout.Floor, top = WoodMatchDrawerLayout.Rim;
        // Continuous inner and outer walls with mitred rims. Adjacent walls
        // share their edges, never an overlapping face.
        const float thickness=.001f;
        Vector3[] Loop(float a,float b,float y)=>new Vector3[]{
            new(-a,y,-b),new(a,y,-b),new(a,y,b),new(-a,y,b)};
        var sole=Loop(x,z,bottom-thickness);
        var rim=Loop(x,z,top);
        var lip=Loop(x-thickness,z-thickness,top);
        var bed=Loop(x-thickness,z-thickness,bottom);
        Panel(sole[0],sole[1],sole[2],sole[3]);
        Panel(bed[0],bed[1],bed[2],bed[3]);
        for(int i=0;i<4;i++){
            int j=(i+1)%4;
            Panel(sole[i],sole[j],rim[j],rim[i]);
            Panel(rim[i],rim[j],lip[j],lip[i]);
            Panel(lip[i],lip[j],bed[j],bed[i]);
        }
        var mesh = new Mesh { name = "Wooden matches drawer" };
        mesh.vertices = vertices.ToArray();
        mesh.uv = uv.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private bool TryReachOpenedWoodMatch(WoodMatchSession session, PhysicalHandGrabState picker, out Vector3 fromMouth)
    {
        fromMouth = default;
        if (!session.Drawer.gameObject.activeSelf)return false;
        if (!session.Paper && session.Drawer.localPosition.x < WoodMatchDrawerLayout.Travel - .008f) return false;
        var hand = _motionHandVisuals.FirstOrDefault(v => v.Right == picker.Right)?.PoseRenderer;
        if (hand == null) return false;
        var target = session.Box.TransformPoint(session.Mouth);
        var up = session.Box.up;
        float upDot = session.Paper?Vector3.Dot(up, Vector3.up):1f;
        // The real tracked grip can reach the stick before the rendered
        // fingers finish curling. Use the same 18 mm opening from above.
        var grip=picker.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(grip!=null && (picker.Right?_rightControllerTracked:_leftControllerTracked)){
            fromMouth=grip.position-target;
            float height=Vector3.Dot(fromMouth,up);
            if(fromMouth.sqrMagnitude<=.035f*.035f && WoodMatchDrawerLayout.AllowsPickup(upDot,height,height,session.Paper))
                return true;
        }
        float palmHeight = Vector3.Dot(hand.bounds.center - target, up);
        if (!WoodMatchDrawerLayout.AllowsPickup(upDot, palmHeight, 0f,session.Paper)) return false;
        if (hand.bounds.SqrDistance(target) > .035f * .035f) return false;
        var scratch = session.TouchMesh ??= new Mesh();
        {
            hand.BakeMesh(scratch, false);
            var vertices = scratch.vertices;
            var nearest = float.PositiveInfinity;
            int touched = 0;
            foreach (var vertex in vertices)
            {
                var relative = hand.transform.TransformPoint(vertex) - target;
                if (Vector3.Dot(relative, up) < 0f) continue;
                var distance = relative.sqrMagnitude;
                if (distance <= .035f * .035f) touched++;
                if (distance >= nearest) continue;
                nearest = distance;
                fromMouth = relative;
            }
            return touched >= 4;
        }

    }

    private static bool WoodMatchTip(WoodMatchSession s, PhysicalHandGrabState hand, out Vector3 tip)
    {
        tip = default;
        var visual = hand.NativeWeaponTransform;
        if (visual == null || hand.NativeWeapon?.m_Renderable == null) return false;
        if (s.CheckedNativeVisual != visual || s.NativeStick == null || s.BoundStickMesh != s.NativeStick.sharedMesh)
        {
            if (s.CheckedNativeVisual == visual && Time.unscaledTime < s.RetryTipAt) return false;
            s.CheckedNativeVisual = visual;
            s.NativeStick = null;
            s.BoundStickMesh = null;
            s.RetryTipAt = Time.unscaledTime + .15f;
            var playing = visual.GetComponentsInChildren<MeshFilter>(true)
                .FirstOrDefault(f => f != null && f.gameObject.activeInHierarchy && f.sharedMesh?.vertexCount == 57 &&
                    f.name.EndsWith("WoodenMatchMesh", StringComparison.Ordinal));
            if (playing == null) return false;
            var raw = hand.NativeWeapon.m_Renderable.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .FirstOrDefault(r => r?.sharedMesh?.name == "WoodenMatchMesh" && r.sharedMesh.vertexCount == 57);
            if (raw?.sharedMesh?.isReadable != true || playing?.sharedMesh?.isReadable != true) return false;
            var original = raw.sharedMesh.vertices;
            var displayed = playing.sharedMesh.vertices;
            var upper = raw.sharedMesh.bounds.max.y - .004f;
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < original.Length; i++)
                if (original[i].y >= upper) { sum += displayed[i]; count++; }
            if (count < 3) return false;
            s.NativeStick = playing;
            s.BoundStickMesh = playing.sharedMesh;
            s.Tip = sum / count;
            sum=Vector3.zero;count=0;
            // The skinned source bounds include the rig's animation envelope.
            // Find the far end of the actual baked stick in its display pose.
            float longest=0;
            foreach(var v in displayed)longest=Mathf.Max(longest,(v-s.Tip).sqrMagnitude);
            foreach(var v in displayed)
                if((v-s.Tip).sqrMagnitude>=longest*.96f){sum+=v;count++;}
            s.HasHeel=count>0;
            if(s.HasHeel)s.Heel=sum/count;
        }
        if (s.NativeStick == null) return false;
        tip = s.NativeStick.transform.TransformPoint(s.Tip);
        return true;
    }

    private void UpdatePhysicalWoodMatchesVisual()
    {
        var s = _woodMatch;
        if (s == null) return;
        if (!s.Gear || !WoodMatchHandsAvailable() || (!WoodMatchGripHeld(s.Holder) && (!s.Inventory || s.LatchedBox))
            || (s.Sequence.Phase == MatchPhase.Open ? s.Holder.HeldItem != s.Gear
                : s.Picker.NativeEquippedItem != s.Gear))
        {
            ClearPhysicalWoodMatches();
            return;
        }
        var hand = s.Holder.Right ? _rightControllerAnchor : _leftControllerAnchor;
        if (hand == null) { ClearPhysicalWoodMatches(); return; }
        if (_motionHandVisuals.FirstOrDefault(v => v.Right == s.Holder.Right) != s.HolderVisual)
        {
            ClearPhysicalWoodMatches();
            return;
        }
        if(s.Box.parent!=hand){
            s.Box.SetParent(hand,true);
            s.Box.SetLocalPositionAndRotation(s.HolderPosition,s.HolderRotation);
        }
        // Build the picker once, before extraction rather than on its input edge.
        if(s.Sequence.Phase==MatchPhase.Open && !s.Warm){
            s.Warm=true;
            if(s.Paper)try{PreparePaperClip();}catch{warmPaperClip=null;}
            var free=_motionHandVisuals.FirstOrDefault(v=>v.Right==s.Picker.Right);
            if(free?.SkinSource!=null && !free.ArticulatedAttempted && free.HandObject){
                try{ free.Articulated=BuildP5ArticulatedHandSkin(free);free.ArticulatedAttempted=free.Articulated!=null; }
                catch(Exception e){LoggerInstance.Warning($"Match hand warmup skipped: {e.GetType().Name}");}
            }
        }
        if(s.OriginalBoxRenderer && s.Holder.HeldItem==s.Shell)s.OriginalBoxRenderer.forceRenderingOff=true;
        if (s.Paper && s.Sequence.Phase == MatchPhase.Open && Vector3.Dot(s.Box.up, Vector3.up) < 0f)
        {
            ClearPhysicalWoodMatches();
            return;
        }
        if(s.Sequence.Phase==MatchPhase.Burning){
            if(!s.Gear.m_MatchesItem.IsBurning()){ClearPhysicalWoodMatches();return;}
            if(ember==null && WoodMatchTip(s,s.Picker,out var tip))s.Picker.NativeWoodMatchFx?.AtTip(tip,_xrWorldCamera?.transform);
            var velocity=s.Picker.Right?_rightControllerLinearVelocity:_leftControllerLinearVelocity;
            float now=Time.unscaledTime;
            if(velocity.sqrMagnitude>2.25f){
                if(now-s.ShakeAt<.27f && now>s.ShakeAt && Vector3.Dot(s.LastVelocity.normalized,velocity.normalized)<-.52f){
                    s.Picker.NativeWoodMatchFx?.Extinguish();
                    if(ember!=null)ember.Out=true;
#if !WINTERMUTE
                    s.Gear.m_MatchesItem.PutoutMatch(true,false);
#else
            s.Gear.m_MatchesItem.PutOut(true);
#endif
                    ClearPhysicalWoodMatches();return;
                }
                s.ShakeAt=now;s.LastVelocity=velocity;
            }
            return;
        }
        if(s.Paper){
            bool opened=!s.Closing && (s.Sequence.Phase==MatchPhase.Open || s.ReturnOpen);
            s.Cover.gameObject.SetActive(true);
            s.Cover.localRotation=Quaternion.RotateTowards(s.Cover.localRotation,
                Quaternion.AngleAxis(opened?115f:0f,Vector3.forward),Time.unscaledDeltaTime*460f);
            float angle=Quaternion.Angle(s.Cover.localRotation,Quaternion.identity);
            s.Drawer.gameObject.SetActive(opened && angle>=22f);
            if(!opened && angle<1f){s.Cover.gameObject.SetActive(false);if(s.Closing)ClearPhysicalWoodMatches();}
            if(s.Sequence.Phase==MatchPhase.Held)CheckWoodMatchStrike(s);
            return;
        }
        if (((s.Sequence.Phase == MatchPhase.Open && (!s.ManualTray || s.TrayTarget>0f)) || s.ReturnOpen) && s.BoxFilter.sharedMesh != s.OpenSleeve)
        {
            s.BoxFilter.sharedMesh = s.OpenSleeve;
            s.Drawer.gameObject.SetActive(true);
        }
        float target = s.Closing ? 0f : s.ManualTray && (s.Sequence.Phase is MatchPhase.Open or MatchPhase.Held) ? s.TrayTarget : s.Sequence.Phase == MatchPhase.Open || s.ReturnOpen ? WoodMatchDrawerLayout.Travel : 0f;
        s.Slide=Mathf.MoveTowards(s.Slide,target/WoodMatchDrawerLayout.Travel,Time.unscaledDeltaTime*4.8f);
        float position=WoodMatchDrawerLayout.Travel*(s.ManualTray?s.Slide:Mathf.SmoothStep(0f,1f,s.Slide));
        s.Drawer.localPosition = new Vector3(position, 0, 0);
        if (target == 0f && position == 0f && s.Drawer.gameObject.activeSelf)
        {
            s.BoxFilter.sharedMesh = s.ClosedSleeve;
            s.Drawer.gameObject.SetActive(false);
            if(s.Closing)ClearPhysicalWoodMatches();
        }
        if (s.Sequence.Phase == MatchPhase.Held) CheckWoodMatchStrike(s);
    }

    private void CheckWoodMatchStrike(WoodMatchSession s)
    {
        // The last presentation pass can have placed the tip on the striker.
        // Remove that displacement only if the hand has not already been reposed.
        var visual=s.Picker.NativeWeaponTransform;
        if(s.Applied && visual && (visual.position-s.AppliedAt).sqrMagnitude<1e-10f)
            visual.position-=s.Constraint;
        s.Applied=false;
        bool hasTip = WoodMatchTip(s, s.Picker, out var tip);
        var local = hasTip ? s.Box.InverseTransformPoint(tip) : new Vector3(float.NaN, 0, 0);
        var bounds = s.SleeveBounds;
        int side=1;
        System.Numerics.Vector3 metres;
        // The narrow printed stripe is contacted by a finite head. Project
        // small penetrations back to its face. A free sweep in mid-air,
        // through a short end or over the lid never counts.
        s.Constraint=Vector3.zero;
        if(hasTip){
            s.LastHead=s.Picker.NativeWeaponTransform.InverseTransformPoint(tip);
            s.HasHead=true;
            if(s.HasHeel)s.LastHeel=visual.InverseTransformPoint(s.NativeStick.transform.TransformPoint(s.Heel));
        }
        if(s.Paper){
            // The closed booklet uses the native print. The thin duplicate
            // rotates with the flap and has a different surface normal.
            bool open=s.Printed && s.Printed.gameObject.activeInHierarchy;
            var surface=open?s.Printed:s.Box;
            var centre=surface.TransformPoint(new Vector3(PaperStriker.CentreX,PaperStriker.CentreY,bounds.center.z));
            var along=surface.TransformVector(Vector3.forward).normalized;
            var tangent=surface.TransformVector(new Vector3(1,PaperStriker.Slope,0)).normalized;
            var outward=Vector3.Cross(along,tangent).normalized;
            var offset=tip-centre;
            bool stable=!open || Quaternion.Angle(s.Cover.localRotation,
                Quaternion.AngleAxis(s.ReturnOpen?115f:0f,Vector3.forward))<1f;
            metres=PaperStriker.Sample(hasTip && stable?Vector3.Dot(offset,along):float.NaN,
                Vector3.Dot(offset,tangent),Vector3.Dot(offset,outward),s.Sequence.InContact,out var push);
            if(push>0){s.Constraint=outward*push;s.Project(visual);}
        }else{
        side=WoodMatchDrawerLayout.StrikerSide(local.z,bounds.center.z);
        float face = side < 0 ? bounds.min.z : bounds.max.z;
        metres=WoodMatchDrawerLayout.ToStriker(ToNumerics(local),side,face,bounds.center.x,ToNumerics(s.Box.lossyScale));
        const float extent=.041f,halfHeight=.011f;
        if(hasTip && Math.Abs(metres.X)<=extent+.003f && Math.Abs(metres.Y)<=halfHeight &&
            metres.Z>=-.018f && metres.Z<=.005f && (s.ContactSide==0 || s.ContactSide==side)){
            s.ContactSide=side;
            var target=local;
            target.z=face+side*.0018f/Mathf.Max(.001f,s.Box.lossyScale.z);
            float dy=Mathf.Clamp(metres.Y,-.0039f,.0039f);
            target.y+=(dy-metres.Y)/Mathf.Max(.001f,s.Box.lossyScale.y);
            s.Constraint=s.Box.TransformPoint(target)-tip;
            s.Project(visual);
            metres.Y=dy;
            metres.Z=.0018f;
        }else{
            s.ContactSide=0;
            if(hasTip && (metres.Z<-.018f || Mathf.Abs(metres.Y)>halfHeight))
                metres.Z=float.NaN;
        }
        }
        bool contact = s.Sequence.InContact;
        if (!s.Sequence.UpdateStrike(s.BoxId, s.Picker.Right, metres, Time.unscaledTime, true, true, true, side))
        {
            if (!contact && s.Sequence.InContact) PulseControllerHaptics(s.Picker.Right, .12f, .026f);
            return;
        }

        var matches = s.Gear.m_MatchesItem;
        var player = GameManager.GetPlayerManagerComponent();
        if (matches?.IsFresh() != true || player?.m_ItemInHands != s.Gear || !(s.Gear.m_StackableItem?.m_Units > 0))
        {
            ClearPhysicalWoodMatches();
            return;
        }
        int previousUnits = s.Gear.m_StackableItem.m_Units;
        s.Constraint=Vector3.zero;
        // Capture geometry before Ignite swaps the render rig.
        try{StartEmber(s);}catch(Exception ex){LoggerInstance.Warning("Match presentation skipped: "+ex.Message);}
        matches.Ignite();
        bool burning = matches.IsBurning();
        // Ignite owns the native split and replaces the equipped stack component.
        // Post-ignite accounting is read from the surviving inventory remainder.
        LoggerInstance.Msg($"P5-WOOD-MATCH strike box={s.BoxId} unitsBefore={previousUnits} nativeBurning={burning}");
        if (s.Sequence.CompleteIgnition(s.BoxId, burning)){
            PulseControllerHaptics(s.Picker.Right, .22f, .045f);
        }else{
            ClearEmber();
            ClearPhysicalWoodMatches();
        }
    }

    // TLD normally equips the next match after burnout. The player
    // picks it from the box in VR. Leave the actual PutOut, destroy,
    // inventory and unequip operations to the game.
    private static void KeepMatchRemainderInPack(MatchesItem __instance, ref bool __0)
    {
        if (!__0 || !__instance || Instance is not { } vr) return;
        var left = vr._leftPhysicalGrab?.NativeWoodMatchCarrier;
        var right = vr._rightPhysicalGrab?.NativeWoodMatchCarrier;
        if ((left && left.m_MatchesItem == __instance) || (right && right.m_MatchesItem == __instance))
            __0 = false;
    }

    // Ignite splits the stack. When the stick expires, Unity destroys its
    // GearItem before the managed reference goes away. Release the old VR
    // presentation before either hand pass can read it. Never touch the
    // inventory remainder or a new item equipped in the meantime.
    // After TLD destroys the spent unit, its separate FPS props still
    // animate for the put-away. Keep only the two originals hidden for
    // their remaining lifetime. Preserve any pre-existing renderer mask.
    private readonly System.Collections.Generic.List<Renderer> _retiringMatchParts = new(2);

    private void ReleaseRetiredMatchParts(bool reset)
    {
        if(reset)ClearEmber();
        for (int i = _retiringMatchParts.Count-1; i >= 0; --i)
        {
            var part = _retiringMatchParts[i];
            if (!reset && part && part.gameObject.activeInHierarchy) continue;
            if (part) part.forceRenderingOff = false;
            _retiringMatchParts.RemoveAt(i);
        }
    }

    private void ReleaseExpiredMatchHands()
    {
        ReleaseRetiredMatchParts(false);
        if (_leftPhysicalGrab?.NativeWoodMatchCarrier is not null)
            ReleaseExpiredMatch(_leftPhysicalGrab);
        if (_rightPhysicalGrab?.NativeWoodMatchCarrier is not null)
            ReleaseExpiredMatch(_rightPhysicalGrab);
    }

    private void ReleaseExpiredMatch(PhysicalHandGrabState hand)
    {
        var carrier = hand.NativeWoodMatchCarrier;
        if (carrier) return;
        foreach (var original in hand.NativeOriginalWeaponRenderers)
        {
            if (!original || original.forceRenderingOff ||
                (original.name != "Matches" && original.name != "UsedWoodenMatchMesh")) continue;
            original.forceRenderingOff = true;
            _retiringMatchParts.Add(original);
        }
        hand.NativeWoodMatchCarrier = null;
        if (_woodMatch?.Picker == hand && !_woodMatch.Gear)
            ClearPhysicalWoodMatches();
        if (ReferenceEquals(hand.NativeEquippedItem, carrier) && !hand.HeldItem)
            ClearNativeVisualBinding(hand);
    }

    private void ClearPhysicalWoodMatches()
    {
        var s = _woodMatch;
        if (s == null) return;
        _woodMatch = null;
        if (s.OriginalBoxRenderer != null) s.OriginalBoxRenderer.forceRenderingOff = s.OriginalBoxHidden;
        if(s.BoxGrip!=null && s.BoxGrip.Attachment==s.Box && s.Shell && s.Holder.HeldItem==s.Shell)
            s.BoxGrip.Attachment=s.PriorAttachment;
        if (s.Box != null) UnityEngine.Object.Destroy(s.Box.gameObject);
        if (s.OpenSleeve != null) UnityEngine.Object.Destroy(s.OpenSleeve);
        if (s.DrawerMesh != null) UnityEngine.Object.Destroy(s.DrawerMesh);
        if (s.Board) UnityEngine.Object.Destroy(s.Board);
        if (s.TouchMesh) UnityEngine.Object.Destroy(s.TouchMesh);
        if (s.DrawerMaterial != null) UnityEngine.Object.Destroy(s.DrawerMaterial);
    }
}
