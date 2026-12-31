using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2Cpp;
using TLDVR.FullBodyTrial;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly bool trialEnabled = FitResources.OptionEnabled("TLDVR_FULLBODY_TRIAL");
    private bool trialFull = Environment.GetEnvironmentVariable("TLDVR_FULLBODY_MODE") == "full";
    private readonly bool trialBlackrockPreview = Environment.GetEnvironmentVariable("TLDVR_FB145_VEST_PREVIEW") == "1";
    private bool trialFault;
    private TrialRig trialRig;
    private Wardrobe trialWardrobe;
    private readonly HandVisibility[] trialVisibility = { new(), new() };
    private readonly Quaternion[][] trialDeltas = { new Quaternion[15], new Quaternion[15] };
    private readonly Quaternion[][] trialBases = { new Quaternion[15], new Quaternion[15] };
    private readonly MotionHandVisual[] trialSources = new MotionHandVisual[2];
    private float trialNextClothes;
    private int trialOutfit, trialPrevious = -2, trialSamples;
    private bool trialMatchedGloves;
    private string trialNativeGloveGear;
    private int trialAppearance;
    private FittedSelection trialDraftSelection;
    private bool TrialBare => trialDraftSelection != null ? !trialDraftSelection.ClothedHands : (trialOutfit & 8) == 0;
    private string trialMissing, trialReportedMissing;

    private static Stream TrialResource(string name)
        => typeof(CoreMod).Assembly.GetManifestResourceStream("FB13." + name)
           ?? FitResources.Open(name) ?? throw new InvalidDataException(name);

    private sealed class BodyPocket
    {
        public TrialRig.Mount Mount;
        public string[] GearNames;
        public readonly PocketKeeper Keeper=new();
        public GearItem Source, Withdrawn;
        public string Preferred;
        public P5WeaponSlot View = new() { Pocket = true };
        public int Draws, Stores;
    }

    private sealed class PocketPull
    {
        public BodyPocket Pocket;
        public int SourceId;
        public TrialRig.Mount Region;
        public string Fabric;
        public Vector3 LocalContact;
    }
    private readonly PocketPull[] pocketPulls = { new(), new() };

    private sealed class ClothMount
    {
        public Vector3 Point;
        public Quaternion Rotation;
        public string Fabric;
        public Vector2 Offset;
        public TrialRig.Mount Region;
        public float Twist;
        public bool Valid;
    }

    private readonly BodyPocket[] bodyPockets = {
        new() { Mount = TrialRig.Mount.LeftChest, GearNames = new[] { "GEAR_Firestriker", "GEAR_PackMatches", "GEAR_WoodMatches" } },
        new() { Mount = TrialRig.Mount.LeftForearm, GearNames = new[] { "GEAR_Knife", "GEAR_KnifeImprovised", "GEAR_CougarClawKnife", "GEAR_SurvivalKnife" } }
    };
    private readonly ClothMount[] clothMounts = Enumerable.Range(0,6).Select(_=>new ClothMount()).ToArray();
    private readonly TrialRig.Mount[] mountTypes = { TrialRig.Mount.LeftChest,TrialRig.Mount.LeftForearm,
        TrialRig.Mount.RightChest,TrialRig.Mount.LeftHip,TrialRig.Mount.RightHip,TrialRig.Mount.Back };
    private readonly TrialRig.Mount[] adjustableRegions = (TrialRig.Mount[])Enum.GetValues(typeof(TrialRig.Mount));
    private TrialRig.Mount editRegion, editRegionStart;
    private float nextPocketRead;
    private int mountFrame = -1;
    private TrialRig mountRig;
    private bool mountFault;
    private int mountEdits;
    private readonly string mountFile = FitResources.LayoutFile;
    private Dictionary<string,float[]> mountLayout;
    private TrialRig.Mount? editMount;
    private bool editRight, editing;
    private float editBegan, nextMountPreview;
    private int mountHoldPulse;
    private Vector2 editStart, editPreview;
    private float twistStart, twistPreview;
    private Vector3 editOrigin;
    private Quaternion editHandRotation;
    private bool MountContext => trialEnabled && !trialFault && !mountFault
        && _sessionFocused && !_menuWasOpen && !_inspectModeActive && _calibrationHand == null
        && !_p5WristCalibrationActive && trialRig?.TracksMounts == true;

    private string LayoutKey(TrialRig.Mount mount) => "fullbody-mount:" + trialWardrobe.Actor.actor + ":" + mount;

    private Dictionary<string,JsonElement> ReadP5MountDocument()
    {
        try {
            using var stream = File.OpenRead(mountFile);
            using var document = JsonDocument.Parse(stream);
            var result = new Dictionary<string,JsonElement>();
            foreach (var row in document.RootElement.EnumerateObject()) {
                if (!result.TryAdd(row.Name,row.Value.Clone()))
                    throw new InvalidDataException("Duplicate holster profile entry " + row.Name);
            }
            return result;
        } catch (FileNotFoundException) { return new(); }
          catch (DirectoryNotFoundException) { return new(); }
    }

    private void ReadMountLayout()
    {
        if (mountLayout != null) return;
        mountLayout = new Dictionary<string,float[]>();
        if (string.IsNullOrEmpty(mountFile)) return;
        try {
            foreach (var row in ReadP5MountDocument()) {
                var value = row.Value;
                if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is not (3 or 4)) continue;
                var values = new float[value.GetArrayLength()];
                int count = 0;
                foreach (var element in value.EnumerateArray()) {
                    if (element.ValueKind != JsonValueKind.Number || !element.TryGetSingle(out var number) || !float.IsFinite(number)) break;
                    values[count++] = number;
                }
                if (count == values.Length) mountLayout[row.Key] = values;
            }
        } catch (Exception ex) { LoggerInstance.Warning("Full Body: Holsterprofil konnte nicht gelesen werden: " + ex.Message); }
    }

    private void SavedMount(TrialRig.Mount mount, out Vector2 offset, out float twist, out TrialRig.Mount region)
    {
        ReadMountLayout();
        var key = LayoutKey(mount);
        region=mount;
        if (mountLayout.TryGetValue(key, out var v)) {
            offset=new Vector2(v[0],v[1]); twist=v[2];
            if (v.Length==4 && v[3]>=0 && v[3]<adjustableRegions.Length && v[3]==(int)v[3]) region=(TrialRig.Mount)(int)v[3];
        }
        else { offset = Vector2.zero; twist = 0; }
        offset = TrialRig.LimitMountOffset(region, offset);
    }

    private void CommitMount(TrialRig.Mount mount)
    {
        var key = LayoutKey(mount);
        var v = new[] {editPreview.x, editPreview.y, twistPreview, (float)editRegion};
        if (!string.IsNullOrEmpty(mountFile)) {
            string staged = null;
            try {
                // Only this mount belongs to the gesture. Preserve other actors and newer profile entries.
                var updated = ReadP5MountDocument();
                updated[key] = JsonSerializer.SerializeToElement(v);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(mountFile)));
                var path = mountFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    staged = path;
                    JsonSerializer.Serialize(stream,updated);
                }
                File.Move(staged,mountFile,true);
                staged = null;
            } catch (Exception ex) {
                LoggerInstance.Warning("Full Body: Holsterposition konnte nicht gespeichert werden: " + ex.Message);
                return;
            } finally {
                if (staged != null) {
                    try { File.Delete(staged); }
                    catch (IOException ex) { LoggerInstance.Warning("Full Body: Temporaeres Holsterprofil: " + ex.Message); }
                    catch (UnauthorizedAccessException ex) { LoggerInstance.Warning("Full Body: Temporaeres Holsterprofil: " + ex.Message); }
                }
            }
        }
        mountLayout[key] = v;
        mountEdits++;
        LoggerInstance.Msg($"FB53 layout actor={trialWardrobe.Actor.actor} mount={mount} offset={editPreview} twist={twistPreview:F1}");
    }

    private void CancelMountEdit(bool keepPocketContact = false)
    {
        if (editMount.HasValue && !keepPocketContact)
            pocketPulls[editRight ? 1 : 0].Pocket = null;
        editMount = null; editing = false; mountFrame = -1;
    }

    private bool UpdateMounts(bool presentation=false)
    {
        // Keep the fitted sheaths attached through the hand wheel and its
        // closing frame. MountContext still gates all pulls and editing.
        bool picker=presentation && (_choiceShown || _encounterMenuAnchored || HasEncounterControl
            || (HandRadialOwnsOverlay && !_handRadialHasOtherPanel))
            && trialEnabled && !trialFault && !mountFault && _sessionFocused && !_inspectModeActive
            && _calibrationHand==null && !_p5WristCalibrationActive && trialRig?.TracksMounts==true;
        if (!MountContext && !picker) return false;
        try { return UpdateMountFrames(); }
        catch (Exception e) {
            mountFault=true; ClearPockets();
            LoggerInstance.Warning("Full Body: Stoffbefestigungen deaktiviert: "+e); return false;
        }
    }

    private bool UpdateMountFrames()
    {
        if (mountFrame == Time.frameCount && mountRig == trialRig) return true;
        mountRig = trialRig; mountFrame = Time.frameCount;
        foreach (var mount in mountTypes) {
            var site = clothMounts[(int)mount];
            SavedMount(mount,out site.Offset,out site.Twist,out site.Region);
            if (editing && editMount == mount) { site.Offset = editPreview; site.Twist = twistPreview; site.Region=editRegion; }
            site.Valid = (site.Region != TrialRig.Mount.LeftForearm || _leftControllerTracked)
                && (site.Region!=TrialRig.Mount.RightForearm || _rightControllerTracked)
                && trialRig.TryMount(site.Region,site.Offset,out site.Point,out site.Rotation,out site.Fabric,1+(int)mount);
        }
        return true;
    }

    private bool Mounted(TrialRig.Mount mount, out ClothMount site)
    {
        site = clothMounts[(int)mount];
        return UpdateMounts() && site.Valid;
    }

    private static TrialRig.Mount GearMount(P5WeaponSlot slot) => slot.Type switch {
        GunType.Revolver => TrialRig.Mount.RightHip, GunType.FlareGun => TrialRig.Mount.LeftHip, _ => TrialRig.Mount.Back
    };

    private static bool PocketAccepts(BodyPocket pocket, GearItem gear) =>
        TryGetLiveGearItem(gear,out var live) && Array.IndexOf(pocket.GearNames,SafeGearName(live,null)) >= 0;

    private bool HandleMountEdit(PhysicalHandGrabState hand, Transform anchor, ref MotionButtonState grip)
    {
        if (editMount.HasValue && editRight != hand.Right) return false;
        bool modifier = _sessionFocused && !_menuWasOpen && !HasEncounterControl;
        if (!UpdateMounts() || !(_leftControllerTracked && _rightControllerTracked) ||
            HandOwnsItem(_leftPhysicalGrab) || HandOwnsItem(_rightPhysicalGrab) ||
            P5SmallTriggerState(true).Held || P5SmallTriggerState(false).Held) {
            if (editMount.HasValue) CancelMountEdit();
            return false;
        }
        if (!editMount.HasValue) {
            if (!grip.PressedThisFrame || !modifier || GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,null) != null) return false;
            float best = .092f*.092f;
            foreach (var mount in mountTypes) {
                if (mount==TrialRig.Mount.Back || !CanReachMount(clothMounts[(int)mount].Region,hand.Right)) continue;
                var site = clothMounts[(int)mount];
                float distance = (site.Point-anchor.position).sqrMagnitude;
                if (!site.Valid || distance >= best) continue;
                best = distance; editMount = mount;
            }
            if (!editMount.HasValue) return false;
            slotStart=anchor.position; editRight = hand.Right; editBegan = Time.unscaledTime; mountHoldPulse = 0; hand.GripIntentUntil = 0;
        }
        var active = clothMounts[(int)editMount.Value];
        if (!active.Valid || !modifier) { CancelMountEdit(); return true; }
        if (!grip.Held) {
            if (editing && grip.ReleasedThisFrame && PreviewMountRegion(editMount.Value,anchor,hand.Right)) CommitMount(editMount.Value);
            CancelMountEdit(); return true;
        }
        if (!editing) {
            if ((active.Point-anchor.position).sqrMagnitude > .11f*.11f || (slotStart-anchor.position).sqrMagnitude>.042f*.042f){
                CancelMountEdit(keepPocketContact: true); grip.PressedThisFrame=true; return false;
            }
            float held = Time.unscaledTime - editBegan;
            if (held < SlotHoldSeconds)
            {
                int tick = Mathf.FloorToInt(held);
                if (tick > mountHoldPulse)
                {
                    mountHoldPulse = tick;
                    PulseControllerHaptics(hand.Right,.18f,.045f);
                }
                return true;
            }
            editRegionStart=editRegion=active.Region;
            editStart = editPreview = active.Offset; twistStart = twistPreview = active.Twist;
            editOrigin = Quaternion.Inverse(active.Rotation)*(anchor.position-active.Point);
            editHandRotation = Quaternion.Inverse(active.Rotation)*anchor.rotation;
            pocketPulls[hand.Right ? 1 : 0].Pocket = null;
            nextMountPreview = 0; editing = true; PulseControllerHaptics(hand.Right,.3f,.07f);
        }
        if (Time.unscaledTime < nextMountPreview) return true;
        nextMountPreview = Time.unscaledTime + .12f;
        PreviewMountRegion(editMount.Value,anchor,hand.Right);
        return true;
    }

    private bool PreviewMountRegion(TrialRig.Mount slot, Transform anchor, bool right)
    {
        float best = .135f;
        TrialRig.Mount selected = editRegion;
        Vector2 next = editPreview;
        Quaternion frame = Quaternion.identity;
        bool found = false;
        foreach (TrialRig.Mount region in adjustableRegions) {
            if (!CanReachMount(region,right)) continue;
            var baseOffset = region == editRegionStart ? editStart : Vector2.zero;
            if (!trialRig.TryMount(region,baseOffset,out var origin,out var basis,out _,20)) continue;
            var relative = Quaternion.Inverse(basis)*(anchor.position-origin);
            // Preserve the initial hand-to-cloth contact when starting a drag.
            // A region change starts at the new surface under the controller.
            if (region == editRegionStart) relative -= editOrigin;
            var proposal = TrialRig.LimitMountOffset(region,baseOffset+new Vector2(relative.x,relative.y));
            var actualDelta = proposal-baseOffset;
            float residual = (relative-new Vector3(actualDelta.x,actualDelta.y,0)).magnitude;
            if (residual > best+.025f || !trialRig.TryMount(region,proposal,out var at,out var rotation,out _,21)) continue;
            float distance = (anchor.position-at).magnitude;
            if (region == editRegion) distance = Mathf.Max(0,distance-.012f);
            if (distance >= best) continue;
            bool overlap = false;
            foreach (var other in mountTypes) {
                var site = clothMounts[(int)other];
                if (other!=slot && site.Valid && (site.Point-at).sqrMagnitude<.050f*.050f) { overlap=true; break; }
            }
            if (overlap) continue;
            best=distance; selected=region; next=proposal; frame=rotation; found=true;
        }
        if (!found) return false;
        var delta = Quaternion.Inverse(frame)*anchor.rotation*Quaternion.Inverse(editHandRotation);
        var twist=Vector3.ProjectOnPlane(delta*Vector3.up,Vector3.forward);
        editRegion=selected; editPreview=next;
        if (twist.sqrMagnitude>.05f) twistPreview=twistStart+Vector3.SignedAngle(Vector3.up,twist,Vector3.forward);
        mountFrame=-1;
        return true;
    }

    private static bool CanReachMount(TrialRig.Mount region,bool right) =>
        region != (right ? TrialRig.Mount.RightForearm : TrialRig.Mount.LeftForearm);


    private void ClearPockets()
    {
        utilityPulls[0].Gear=utilityPulls[1].Gear=null;
        pocketPulls[0].Pocket=pocketPulls[1].Pocket=null;
        foreach (var pocket in bodyPockets) {
            RemoveKeeper(pocket); DestroyP5SlotModel(pocket.View); pocket.Source = null; pocket.Withdrawn = null; pocket.Preferred = null; pocket.View.Gear = null;
        }
        CancelMountEdit(); nextPocketRead = 0; mountRig = null;
    }

    // With no visible forearm, the virtual sheath can cross the sightline to
    // the left dorsal display. Keep the physical socket and grab tests live.
    private void CheckWristSightline(P5WeaponSlot slot)
    {
        if(wristKnife!=slot.Model){
            wristKnife=slot.Model;
            wristRenderers=wristKnife.GetComponentsInChildren<MeshRenderer>(true).ToArray();
            wristBlocked=false;
        }
        bool blocked=false;
        if(!trialFull && _wristOpacity>.05f && _p5NativeWristAnchor && _xrWorldCamera && !_p5WristCalibrationActive){
            var t=wristKnife.transform;
            var eye=t.InverseTransformPoint(_xrWorldCamera.transform.position);
            var view=t.InverseTransformPoint(_p5NativeWristAnchor.transform.position)-eye;
            var box=slot.ModelBounds;
            var scale=Abs(t.lossyScale);
            var margin=wristBlocked?.052f:.038f;
            box.extents+=new Vector3(margin/Mathf.Max(.001f,scale.x),margin/Mathf.Max(.001f,scale.y),margin/Mathf.Max(.001f,scale.z));
            blocked=box.IntersectRay(new Ray(eye,view),out var distance) && distance<view.magnitude;
        }
        if(wristBlocked==blocked)return;
        wristBlocked=blocked;
        foreach(var part in wristRenderers)if(part)part.forceRenderingOff=blocked;
    }
    private GameObject wristKnife;
    private MeshRenderer[] wristRenderers;
    private bool wristBlocked;

    private void UpdatePockets()
    {
        if (!_leftControllerTracked) { pocketPulls[0].Pocket=null; utilityPulls[0].Gear=null; }
        if (!_rightControllerTracked) { pocketPulls[1].Pocket=null; utilityPulls[1].Gear=null; }
        // Hands-only has no visible forearm to carry the sheathed knife
        // through a bite. Keep the actual inventory and Full Body straps.
        if ((!trialFull && (_choiceShown || _encounterMenuAnchored || HasEncounterControl || _encounterAttached)) ||
            !UpdateMounts(presentation:true)) {
            utilityPulls[0].Gear=utilityPulls[1].Gear=null;
            pocketPulls[0].Pocket=pocketPulls[1].Pocket=null;
            if (editMount.HasValue) CancelMountEdit();
            foreach (var p in bodyPockets) {
                if (p.View.Model?.activeSelf == true) p.View.Model.SetActive(false);
#if !STORY
                // The original harvest UI borrows the knife for the tool list.
                // Keep only the empty keeper on the tracked sleeve. Leave all
                // pickup, edit and equipment gates closed.
                if (p.Mount == TrialRig.Mount.LeftForearm && trialFull && !trialFault && !mountFault
                    && _sessionFocused && _leftControllerTracked && trialRig?.TracksMounts == true
                    && _menuWasOpen && !_inspectModeActive && _knifeReturn != null
                    && cutView?.Panel && _knifeReturn.Harvest == cutView.Panel
                    && cutView.Panel.IsEnabled() && UpdateMountFrames()) {
                    try { UpdateKeeper(p, clothMounts[(int)p.Mount], false); }
                    catch (Exception ex) {
                        RemoveKeeper(p); p.Keeper.Unavailable=true;
                        LoggerInstance.Warning("Full Body: Unterarmhalter beim Zerlegen ausgeblendet. "+ex.Message);
                    }
                    continue;
                }
#endif
                if (p.Keeper.Root?.activeSelf == true) p.Keeper.Root.SetActive(false);
            }
            return;
        }
        if (editMount.HasValue && (!_leftControllerTracked || !_rightControllerTracked)) CancelMountEdit();
        var inventory = GameManager.GetInventoryComponent();
        var pm = GameManager.GetPlayerManagerComponent();
        if (inventory?.m_Items == null || pm == null) return;
        bool refresh = Time.unscaledTime >= nextPocketRead;
        if (refresh) nextPocketRead = Time.unscaledTime + .65f;
        foreach (var pocket in bodyPockets) {
            if (pocket.Withdrawn!=null && !IsGearOwnedByEitherVrHand(pocket.Withdrawn)) pocket.Withdrawn=null;
            // The one loose match unit merges into inventory as soon as the
            // other hand extracts it. The offhand still owns the original cover.
            bool inHand=pocket.Withdrawn!=null ||
                (pocket.Mount==TrialRig.Mount.LeftChest && _woodMatch?.Box!=null);
            if (refresh && !inHand) {
                var previous=pocket.Source;
                pocket.Source = null;
                int best = int.MaxValue;
                foreach (var entry in inventory.m_Items) {
                    var gear = entry?.m_GearItem;
                    if (gear == null || !gear.m_InPlayerInventory || gear == pm.m_ItemInHands || IsGearOwnedByEitherVrHand(gear)) continue;
                    int index = Array.IndexOf(pocket.GearNames,SafeGearName(gear,null));
                    if (index<0) continue;
                    int rank=String.Equals(pocket.Preferred,pocket.GearNames[index],StringComparison.Ordinal)?0:index+1;
                    if (rank<best || (rank==best && previous==gear)) { pocket.Source=gear; best=rank; }
                }
            }
            var view = pocket.View;
            view.Gear = pocket.Source;
            if(pocket.Mount==TrialRig.Mount.LeftForearm && rollHand==_rightPhysicalGrab &&
               wrap.Active && !wrap.Completed && !editMount.HasValue){
                // Only clear the bandage lane during treatment. Keep ownership.
                if(view.Model && view.Model.activeSelf)view.Model.SetActive(false);
                var keeper=pocket.Keeper.Root;
                if(keeper && keeper.activeSelf)keeper.SetActive(false);
                continue;
            }
            var s = clothMounts[(int)pocket.Mount];
            // The late fitted arm owns its cloth mount during a bite as well.
            // Keep its straps even if the player borrows the actual knife.
            bool stored = !inHand && s.Valid && pocket.Source != null && pocket.Source.m_InPlayerInventory
                && pm.m_ItemInHands != pocket.Source && !IsGearOwnedByEitherVrHand(pocket.Source);
            // The temporary encounter display borrows the same inventory
            // object. Retract only the actual duplicate tool mesh.
            if(stored && _encounterAttached && _fallWolf && _fallOwner!=null &&
               (_fallOwner.m_WeaponUsed==pocket.Source || _defenseHand?.HeldItem==pocket.Source ||
                _defenseHand?.NativeEquippedItem==pocket.Source))stored=false;
            if (view.ModelGear != view.Gear) DestroyP5SlotModel(view);
            if (stored && view.Model == null && refresh) BuildP5SlotModel(view);
            if (view.Model != null) {
                if (stored) PlaceSlotOnFabric(view,s,pocket.Mount == TrialRig.Mount.LeftForearm && SafeGearName(view.ModelGear,null) == "GEAR_Knife");
                view.Model.SetActive(stored);
                if(stored && pocket.Mount==TrialRig.Mount.LeftForearm)CheckWristSightline(view);
            }
            try { UpdateKeeper(pocket,s,stored && view.Model!=null); }
            catch(Exception ex) {
                RemoveKeeper(pocket); pocket.Keeper.Unavailable=true;
                LoggerInstance.Warning("Full Body: Stoffhalter "+pocket.Mount+" ausgeblendet. "+ex.Message);
            }
        }
    }

    private sealed class PocketKeeper
    {
        public GameObject Root;
        public Mesh Mesh;
        public Material Leather;
        public GearItem SizedFor;
        public Vector3 HalfSize, BoxMin, BoxMax;
        public Vector3[] Vertices, Previous, Normals;
        public readonly Vector3[] Ends=new Vector3[4];
        public readonly string[] EndFabrics=new string[4];
        public float MaxEdgeDistance;
        public int EndsOnFabric;
        public bool Unavailable;
    }

    private void RemoveKeeper(BodyPocket pocket)
    {
        var k=pocket.Keeper;
        if (k.Root!=null) { k.Root.SetActive(false); UnityEngine.Object.Destroy(k.Root); }
        if (k.Mesh!=null) UnityEngine.Object.Destroy(k.Mesh);
        if (k.Leather!=null) UnityEngine.Object.Destroy(k.Leather);
        k.Root=null; k.Mesh=null; k.Leather=null; k.SizedFor=null; k.EndsOnFabric=0; k.Unavailable=false;
    }

    private void CreateKeeper(BodyPocket pocket)
    {
        var k=pocket.Keeper;
        var shader=Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
        if (shader==null) {k.Unavailable=true; return;}
        k.Root=new GameObject("TLDVR-Stoffhalter-"+pocket.Mount);
        k.Root.hideFlags=HideFlags.HideAndDontSave; k.Root.layer=MotionHandsLayer; k.Root.SetActive(false);
        k.Mesh=new Mesh { name="TLDVR Lederhalter",hideFlags=HideFlags.HideAndDontSave };
        k.Mesh.MarkDynamic();
        int bands = pocket.Mount == TrialRig.Mount.LeftForearm ? 4 : 2;
        k.Vertices = new Vector3[bands * 18];
        k.Previous = new Vector3[k.Vertices.Length];
        k.Normals = new Vector3[k.Vertices.Length];
        k.Mesh.vertices=k.Vertices;
        var faces=new int[bands * 96]; int n=0;
        for (int band=0;band<bands;band++) for(int i=0;i<8;i++) {
            int a=band*18+i,b=a+1,c=a+9,d=b+9;
            foreach(int j in new[]{a,b,c,b,d,c,c,b,a,c,d,b}) faces[n++]=j;
        }
        k.Mesh.triangles=faces;
        k.Root.AddComponent<MeshFilter>().sharedMesh=k.Mesh;
        k.Leather=new Material(shader) { name="TLDVR geÃ¶ltes Leder",hideFlags=HideFlags.HideAndDontSave };
        if(k.Leather.HasProperty("_Color")) k.Leather.SetColor("_Color",new Color(.255f,.143f,.087f));
        if(k.Leather.HasProperty("_Glossiness")) k.Leather.SetFloat("_Glossiness",.17f);
        var renderer=k.Root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=k.Leather;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void UpdateKeeper(BodyPocket pocket,ClothMount site,bool stored)
    {
        var k=pocket.Keeper;
#if WINTERMUTE
        // At the hangar table and in the cuffs there is no issued knife.
        // Do not draw empty bands across these sleeves. Keep them on handoff.
        if (pocket.Mount==TrialRig.Mount.LeftForearm && !stored &&
            pocket.Source==null && pocket.Withdrawn==null && k.SizedFor==null && !editMount.HasValue){
            if(k.Root?.activeSelf==true)k.Root.SetActive(false);
            return;
        }
#endif
        if (!site.Valid || !trialRig.FullBody) {
            if (k.Root?.activeSelf==true) k.Root.SetActive(false);
            return;
        }
        if(k.Unavailable) return;
        if(k.Root==null) CreateKeeper(pocket);
        if(k.Root==null) return;
        bool fore=pocket.Mount==TrialRig.Mount.LeftForearm;
        var frame=site.Rotation*Quaternion.AngleAxis(site.Twist,Vector3.forward);
        var inverse=Quaternion.Inverse(frame);
        var slot=pocket.View;
        if(stored && slot.Model!=null && k.SizedFor!=slot.ModelGear) {
            k.HalfSize=Vector3.zero;
            k.BoxMin=Vector3.one*float.PositiveInfinity; k.BoxMax=Vector3.one*float.NegativeInfinity;
            var orientation=inverse*slot.Model.transform.rotation;
            foreach(var mesh in slot.ModelMeshes) foreach(var v in mesh.vertices) {
                var local=orientation*Vector3.Scale(v-slot.ModelBounds.center,slot.Model.transform.localScale);
                k.BoxMin=Vector3.Min(k.BoxMin,local); k.BoxMax=Vector3.Max(k.BoxMax,local);
                k.HalfSize=Vector3.Max(k.HalfSize,new Vector3(Mathf.Abs(local.x),Mathf.Abs(local.y),Mathf.Abs(local.z)));
            }
            k.SizedFor=slot.ModelGear;
        }
        var half=k.HalfSize;
        float span=Mathf.Clamp(half.x+.010f,.021f,fore?.041f:.054f);
        float separation=Mathf.Clamp(half.y*.48f,.012f,fore?.043f:.027f);
        float height=stored?Mathf.Clamp(.004f+2*half.z,.010f,.049f):.008f;
        float breadth=fore?.014f:.010f;
        bool box=stored && !fore && slot.Model!=null && (slot.ModelGear.name.StartsWith("GEAR_WoodMatches",StringComparison.Ordinal) || slot.ModelGear.name.StartsWith("GEAR_PackMatches",StringComparison.Ordinal));
        bool knifeBand = stored && fore && slot.Model != null && SafeGearName(slot.ModelGear, null) == "GEAR_Knife";
        var boxCentre = box || knifeBand
            ? inverse * (slot.Model.transform.TransformPoint(slot.ModelBounds.center) - site.Point)
            : Vector3.zero;
        if (box) span=Mathf.Max(span,Mathf.Max(Mathf.Abs(boxCentre.x+k.BoxMin.x),Mathf.Abs(boxCentre.x+k.BoxMax.x))+.012f);
        var turn=Quaternion.AngleAxis(site.Twist,Vector3.forward);
        k.Root.transform.SetPositionAndRotation(site.Point,frame);
        k.EndsOnFabric=0; k.MaxEdgeDistance=0;
        for(int b=0;b<2;b++) {
            var leftSample = Vector2.zero;
            var rightSample = Vector2.zero;
            float y=(b==0?-1f:1f)*separation;
            for (int edge=0;edge<2;edge++) {
                var direction=turn*new Vector3((edge==0?-1f:1f)*span,y,0);
                var off=site.Offset+new Vector2(direction.x,direction.y);
                int channel=40+(int)pocket.Mount*4+b*2+edge;
                bool Attach(Vector2 sample,int key,out Vector3 point,out Quaternion orientation,out string cloth)
                {
                    if (!trialRig.TryFabric(site.Region,sample,out point,out orientation,out cloth,key,null)) return false;
                    // A cuff can end between the four stitches. Use the first
                    // real material reached at each end, including the sleeve
                    // beside a short glove, within this physical keeper's span.
                    if ((point-site.Point).sqrMagnitude >= .09f*.09f) return false;
                    if (edge == 0) leftSample = sample; else rightSample = sample;
                    return true;
                }
                if (!Attach(off,channel,out var at,out var localFrame,out var actualFabric)
                    && !Attach(Vector2.Lerp(site.Offset,off,.72f),channel+12,out at,out localFrame,out actualFabric)
                    && !Attach(Vector2.Lerp(site.Offset,off,.48f),channel+24,out at,out localFrame,out actualFabric)) {
                    k.Root.SetActive(false); return;
                }
                // Each end stays sewn to its own animated cloth triangle.
                var contact=at+localFrame*Vector3.forward*.0014f;
                k.Ends[b*2+edge]=inverse*(contact-site.Point);
                k.EndFabrics[b*2+edge]=actualFabric;
                k.MaxEdgeDistance=Mathf.Max(k.MaxEdgeDistance,(contact-at).magnitude);
                k.EndsOnFabric++;
            }
            var left=k.Ends[b*2]; var right=k.Ends[b*2+1];
            if ((right-left).magnitude<.014f) { k.Root.SetActive(false); return; }
            if (fore)
            {
                int row = 18 * (b + 2);
                bool wrap = true;
                for (int j = 1; j < 8; j++)
                {
                    if (!trialRig.TryForearmReturn(site.Region, leftSample, rightSample, j / 8f,
                        180 + b * 8 + j, out var surface) || (surface - site.Point).sqrMagnitude > .22f*.22f)
                    {
                        wrap = false;
                        break;
                    }
                    k.Vertices[row + j] = inverse * (surface - site.Point);
                }
                k.Vertices[row] = left;
                k.Vertices[row + 8] = right;
                var halfBand = Vector3.up * (wrap ? breadth * .5f : 0f);
                for (int j = 0; j <= 8; j++)
                {
                    var point = wrap ? k.Vertices[row + j] : left;
                    k.Vertices[row + j] = point - halfBand;
                    k.Vertices[row + 9 + j] = point + halfBand;
                }
            }
            for(int j=0;j<=8;j++) {
                float t=j/8f;
                var p=Vector3.Lerp(left,right,t);
                // Rounded sides steepen near both sewn ends to clear the
                // native item without changing its scale or its grip pose.
                var arch=Mathf.Sin(t*Mathf.PI);
                if(j!=0 && j!=8) p.z=Mathf.Max(p.z,p.z*(1-arch)+height*Mathf.Pow(arch,.42f));
                if (box && j>0 && j<8) {
                    float x0=boxCentre.x+k.BoxMin.x-.0035f,x1=boxCentre.x+k.BoxMax.x+.0035f;
                    float top=boxCentre.z+k.BoxMax.z+.003f;
                    p.x=Mathf.Lerp(x0,x1,Mathf.Clamp01((j-2)/4f));
                    p.z=j==1 ? left.z : j==7 ? right.z : top;
                }
                if (knifeBand && j > 0 && j < 8)
                {
                    // Keep the layers above the native handle, including the
                    // segments connecting neighbouring ribbon samples.
                    float sampleReach = Mathf.Abs(right.x - left.x) / 8f;
                    if (p.x >= boxCentre.x + k.BoxMin.x - sampleReach
                        && p.x <= boxCentre.x + k.BoxMax.x + sampleReach
                        && y + breadth * .5f >= boxCentre.y + k.BoxMin.y
                        && y - breadth * .5f <= boxCentre.y + k.BoxMax.y)
                        p.z = Mathf.Max(p.z, boxCentre.z + k.BoxMax.z + .0025f);
                }
                k.Vertices[18*b+j]=p-Vector3.up*breadth*.5f;
                k.Vertices[18*b+9+j]=p+Vector3.up*breadth*.5f;
            }
        }
        bool changed=!k.Root.activeSelf;
        for(int i=0;i<k.Vertices.Length && !changed;i++) changed=(k.Vertices[i]-k.Previous[i]).sqrMagnitude>1e-7f;
        if(changed) {
            Array.Copy(k.Vertices,k.Previous,k.Vertices.Length);
            k.Mesh.vertices=k.Vertices;
            for(int b=0;b<k.Vertices.Length/18;b++) for(int j=0;j<=8;j++) {
                var across=k.Vertices[b*18+Mathf.Min(8,j+1)]-k.Vertices[b*18+Mathf.Max(0,j-1)];
                k.Normals[b*18+j]=k.Normals[b*18+j+9]=Vector3.Cross(across,Vector3.up).normalized;
            }
            k.Mesh.normals=k.Normals; k.Mesh.RecalculateBounds();
        }
        if(!k.Root.activeSelf) k.Root.SetActive(true);
    }


    private void PlaceSlotOnFabric(P5WeaponSlot slot, ClothMount surface, bool knifeRoll = false)
    {
        var q = surface.Rotation * Quaternion.AngleAxis(surface.Twist,Vector3.forward)
            * Quaternion.LookRotation(Vector3.down,Vector3.right)
            * (knifeRoll ? Quaternion.AngleAxis(180, Vector3.forward) : Quaternion.identity) * slot.ModelRotationBasis;
        var scale = slot.Model.transform.localScale;
        var outward = surface.Rotation * Vector3.forward;
        // The native model's thinnest axis faces away from the cloth.
        if (!slot.ContactDepth.HasValue) {
            var inward = Quaternion.Inverse(q)*outward;
            float min = float.PositiveInfinity;
            foreach (var mesh in slot.ModelMeshes)
                foreach (var vertex in mesh.vertices)
                    min = Mathf.Min(min,Vector3.Dot(Vector3.Scale(vertex-slot.ModelBounds.center,scale),inward));
            slot.ContactDepth = float.IsFinite(min) ? -min : 0;
        }
        if(slot.Shoulder)q=slot.BodyRotation*P5SlotRotation(P5WeaponSlotKey(slot))*Quaternion.Inverse(slot.BodyRotation)*q;
        var centre = (slot.Shoulder?slot.Position:surface.Point) + outward*(slot.ContactDepth.Value+.001f);
        slot.Model.transform.SetPositionAndRotation(centre-q*Vector3.Scale(slot.ModelBounds.center,scale),q);
    }

    private static bool TryPocketSurfaceDistance(P5WeaponSlot slot, Vector3 hand, bool knife, out float distance)
    {
        distance = float.PositiveInfinity;
        var support = slot.ModelContact;
        if (support?.ContactIndex == null || support.Visual == null)
            return false;
        var scale = support.Visual.lossyScale;
        float scaleMin = Mathf.Min(Mathf.Abs(scale.x),Mathf.Min(Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
        if (scaleMin < .0001f)
            return false;
        var query = support.Visual.InverseTransformPoint(hand);
        if (!support.ContactIndex.Nearest(NV(query),.060f/scaleMin,out var nativePoint))
            return false;
        var point = UV(nativePoint);
        var bounds = slot.ModelBounds;
        float length = Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
        float longitudinal = (slot.ModelRotationBasis*(point-bounds.center)).z;
        if (knife && !ReviewGeometry.AlongKnifeHandle(longitudinal,length))
            return false;
        distance = (support.Visual.TransformPoint(point)-hand).sqrMagnitude;
        return distance < .060f*.060f;
    }

    private bool TryBodyPocket(PhysicalHandGrabState hand, PhysicalHandGrabState other, Transform anchor, MotionButtonState grip)
    {
        if (!trialEnabled || mountFault) return false;
        try {
            var pull=pocketPulls[hand.Right?1:0];

            if (pull.Pocket==null && !grip.PressedThisFrame && !grip.ReleasedThisFrame) return false;
            var pm=GameManager.GetPlayerManagerComponent();
            if (!UpdateMounts() || pm==null || pm.GetControlMode()!=PlayerControlMode.Normal ||
                pm.IsActionInProgress || P5SmallTriggerState(hand.Right).Held) {
                pull.Pocket=null;
                return false;
            }
            var owned=hand.HeldItem ?? hand.NativeEquippedItem;
            BodyPocket target=pull.Pocket;
            if (target!=null) {
                var site=clothMounts[(int)target.Mount];
                if (!grip.Held || owned!=null || !site.Valid || site.Region!=pull.Region || site.Fabric!=pull.Fabric ||
                    target.View.Model?.activeInHierarchy!=true || target.Withdrawn!=null ||
                    SafeInstanceId(target.Source)!=pull.SourceId) {
                    pull.Pocket=null;
                    return false;
                }
                var contact=Quaternion.Inverse(site.Rotation)*(anchor.position-site.Point);
                if ((contact-pull.LocalContact).sqrMagnitude<.035f*.035f) return true;
                pull.Pocket=null;
            } else {
                float nearest=owned==null ? .060f*.060f : .090f*.090f;
                foreach (var pocket in bodyPockets) {
                    var site=clothMounts[(int)pocket.Mount];
                    if (!site.Valid || !CanReachMount(site.Region,hand.Right)) continue;
                    if (owned == null)
                    {
                        // An empty or hidden slot cannot win a draw over a usable one.
                        if (pocket.View.Model?.activeInHierarchy != true || pocket.Withdrawn != null
                            || !P5OwnsInventoryGear(pocket.Source))
                            continue;
                    }
                    else if (!PocketAccepts(pocket,owned))
                        continue;
                    var distance = (site.Point-anchor.position).sqrMagnitude;
                    bool knife = SafeGearName(pocket.Source, null) == "GEAR_Knife";
                    bool chest = pocket.Mount is TrialRig.Mount.LeftChest or TrialRig.Mount.RightChest;
                    var side = site.Rotation * Vector3.forward;
                    bool outside = Vector3.Dot(anchor.position - site.Point, side) >= -.015f;
                    if (owned == null && ((knife && pocket.Mount == TrialRig.Mount.LeftForearm) || (chest && outside))
                        && TryPocketSurfaceDistance(pocket.View, anchor.position, knife, out float surfaceDistance))
                        distance = Mathf.Min(distance, surfaceDistance);
                    if (distance<nearest) { nearest=distance; target=pocket; }
                }
                if (target==null) return false;
                if (owned==null) {
                    if (!grip.PressedThisFrame || !grip.Held || target.View.Model?.activeInHierarchy!=true ||
                        target.Withdrawn!=null || !P5OwnsInventoryGear(target.Source) || HandOwnsItem(hand) ||
                        GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,other?.HeldItem)!=null) return false;
                    var site=clothMounts[(int)target.Mount];
                    pull.Pocket=target;
                    pull.SourceId=SafeInstanceId(target.Source);
                    pull.Region=site.Region;
                    pull.Fabric=site.Fabric;
                    pull.LocalContact=Quaternion.Inverse(site.Rotation)*(anchor.position-site.Point);
                    hand.GripIntentUntil=0;
                    return true;
                }
            }
            if (grip.ReleasedThisFrame && owned != null) {
                string name = SafeGearName(owned,null);
                bool stored;
                if (hand.HeldItem != null) stored = TryStowPhysicalItemAtStorage(hand,anchor,true);
                else { StowNativeEquippedGrab(hand); stored=P5OwnsInventoryGear(owned); }
                if (!stored) return false;
                // A stack can absorb the returned world wrapper. TLD owns the
                // resulting units; select the surviving entry on refresh.
                target.Source = P5OwnsInventoryGear(owned) ? owned : null;
                target.Preferred=name; target.Withdrawn=null;
                target.Stores++; nextPocketRead=0;
                LoggerInstance.Msg($"FB53 store mount={target.Mount} gear={name} physical={hand.HeldItem==null}");
                return true;
            }
            if (target.Withdrawn!=null || !grip.Held || HandOwnsItem(hand)) return false;
            var source = target.Source;
            if (!P5OwnsInventoryGear(source) || !PocketAccepts(target,source) || source.m_CantDropItem ||
                source == pm.m_ItemInHands || IsGearOwnedByEitherVrHand(source)) return false;
            string id = SafeGearName(source,null);
            // These utilities have a contact-relative world grip. Use the actual
            // model the hand selected so Drop's new world yaw cannot replace it.
            // Forearm tools use the same physical grip binding as a world pickup.
            var contactModel = target.Mount == TrialRig.Mount.LeftChest
                && target.View.ModelGear == source ? target.View.Model?.transform : null;
            var world = source.Drop(MatchPackUnits(source),playSound:false,stickToFeet:false,force:false);
            if (!TryGetLiveGearItem(world,out var item) || item.m_InPlayerInventory) return false;
#if !WINTERMUTE
            item.InitializeInteraction();
#endif
            if (contactModel == null) item.transform.position = anchor.position;
            else item.transform.SetPositionAndRotation(contactModel.position, contactModel.rotation);
            BeginPhysicalGrab(hand,anchor,item,suppressItemInfoPresentation:true);
            bool held = hand.HeldItem == item;
            if (held) { target.Withdrawn=item; hand.GripIntentUntil=0; target.Draws++; PulseControllerHaptics(hand.Right,.2f,.045f); }
            else if (!item.m_InPlayerInventory && item.gameObject.activeInHierarchy)
                pm.ProcessPickupItemInteraction(item,forceEquip:false,forceEquipImmediate:true,skipAudio:true);
            nextPocketRead=0;
            LoggerInstance.Msg($"FB53 draw mount={target.Mount} gear={id} held={held} returned={SafeInstanceId(item)}");
            return true;
        } catch (Exception e) {
            mountFault=true; ClearPockets(); LoggerInstance.Warning("FB53 pocket interaction disabled: "+e); return false;
        }
    }

    private void ClearTrial(bool releaseCapsule = true)
    {
        if (releaseCapsule) ReleaseTrialBodyCollision();
        ResetTrialDressing();
        ClearPockets();
        trialRemovedLayers.Clear();
        for (int i = 0; i < 2; i++) {
            trialVisibility[i].Release();
            ShowTrialHandOpening(i, null);
            trialSources[i] = null;
        }
        trialRig?.Dispose();
        trialWardrobe?.Dispose();
        trialRig = null;
        trialWardrobe = null;
        trialDraftSelection = null;
        trialPreparedDresses.Clear();
        trialFittingSeeded = false;
        rejectedWristAppearance = default;
        trialPrevious = -2;
        trialNextClothes = 0;
        trialGloveHandoverUntil = 0;
        trialReportedMissing = null;
    }

    private void TrialReset()
    {
        try { ClearTrial(); mountFault = false; trialFault = false; trialSamples = 0; }
        catch (Exception e) { trialFault = true; LoggerInstance.Warning("FB13 cleanup: " + e.Message); }
    }

    private void TrialFail(Exception e)
    {
        trialFault = true;
        try { ClearTrial(releaseCapsule: false); }
        catch (Exception cleanup) { LoggerInstance.Warning("FB13 cleanup: " + cleanup.Message); }
        LoggerInstance.Warning("FB13 presentation restored: " + e);
    }

    private void TrialState(int state)
    {
        if (trialPrevious == state) return;
        trialPrevious = state;
        if (trialSamples++ >= 40) return;
        LoggerInstance.Msg($"FB13 frame={Time.frameCount} presentation={state} outfit={trialOutfit} actorHandTriangles={trialRig?.HandTriangles ?? 0}");
    }

    private float trialGloveRemovedAt=-100;
    private bool resolveRemovedGloves;
    private float lastLiveBody=-100;
    private void HoldTransition(){
        // Never hold a pose over a tracking/session break. While the native
        // attachment changes keep the last valid outfit through the bind.
        if(!trialFull || trialRig?.FullBody!=true || !_sessionFocused ||
            Time.unscaledTime-lastLiveBody>.45f)TrialHide();
    }
    private void TrialHide()
    {
        ShowTrialHandOpening(0, null);
        ShowTrialHandOpening(1, null);
        foreach (var lease in trialVisibility) lease.Release();
        trialRig?.SetMode(false);
        TrialState(0);
    }

    private bool TrialItem(PhysicalHandGrabState hand, out bool useTrackedItemHand)
    {
        useTrackedItemHand = false;
        // A pending release still owns its model until the handoff commits.
        if (hand.NativeReleasePending && !hand.NativeVisualBound) return false;
        if (hand.NativeEquippedItem == null) return true;
        var gear = hand.NativeEquippedItem;
        if (trialWardrobe == null || !trialMatchedGloves || HasP5CustomGunHandPose(hand)) return false;
#if !WINTERMUTE
        if (gear.m_GunItem?.m_GunType == GunType.Camera)
        {
            useTrackedItemHand = IsP5OriginalCameraHand(hand);
            return useTrackedItemHand;
        }
#endif
        if (gear.m_GunItem != null) return (TrialBare || TrialWornNativeHands) && HasVisualGun(hand);
        if (gear.m_KeroseneLampItem != null)
        {
            bool bound = hand.NativeVisualBound && GameManager.GetPlayerManagerComponent()?.m_ItemInHands == gear;
            useTrackedItemHand = bound && (TrialBare || TrialWornNativeHands);
            return bound && (TrialBare || useTrackedItemHand);
        }
        // BlueFlare uses the player's original prop attachment and has no
        // FirstPersonWeapon Animator for the authored FlareA hand adapter.
        if (gear.m_TorchItem != null || (gear.m_FlareItem != null && gear.name != "GEAR_BlueFlare"))
            return !hand.NativeAlternateGripTarget && hand.NativeAlternateGripBlend == 0 && IsP5OriginalLightHand(hand)
                && (gear.m_TorchItem != null || IsP5UtilityFlare(gear) || (TrialFlareHands && gear.m_FlareItem.IsBurning()));
        // The bound item keeps its own grip, finger animation and calibration.
        // The connected wrist is admitted only after the actual source renderer is checked.
        useTrackedItemHand = hand.NativeVisualBound && GameManager.GetPlayerManagerComponent()?.m_ItemInHands == gear;
        return useTrackedItemHand;
    }

    private bool TrialWornNativeHands => !TrialBare && !string.IsNullOrEmpty(trialNativeGloveGear)
        && trialDraftSelection?.UsesBareInput != true;

    private bool TrialFlareHands => TrialBare || TrialWornNativeHands;

    private bool trialCrouchBaseReady, trialWasCrouched, trialStickBaseReady;
    private int trialCrouchPlayer, trialCrouchSpace;
    private float trialStickDepth, trialDropAtPress;
    private float trialStandingBase, trialDisplayedBase, trialCrouchShift, trialCrouchVelocity;
    private void ResetTrialCrouchBase()
    {
        trialCrouchBaseReady = trialStickBaseReady = false;
        trialCrouchShift = trialCrouchVelocity = 0f;
    }
    private float trialCrouchStarted,trialCrouchMaxStep,trialCrouchInitial,trialCrouchFinal;
    private int trialCrouchFrames;
    private int trialBodyNotes;
    private string trialLastCondition;

    private void TrialBodyCondition(string reason)
    {
        if (trialLastCondition == reason) return;
        trialLastCondition = reason;
        if (trialBodyNotes++ < 36)
            LoggerInstance.Msg($"FB87 body={reason} full={trialRig?.FullBody} menu={_menuWasOpen} left={_leftControllerTracked} right={_rightControllerTracked} reach={trialRig?.ReachError:F3}");
    }

    private void ApplyTrialCrouchBase(Camera source, ref Vector3 at)
    {
        if (!_sessionStarted || _p7CrouchFault || !_sessionFocused || !_trackingOriginCaptured) {
            ResetTrialCrouchBase(); return;
        }
        if (source==_weaponCamera) { at.y+=trialCrouchShift; return; }
        if (source!=_worldCamera) return;
        var player=GameManager.GetPlayerTransform();
        var manager=GameManager.GetPlayerManagerComponent();
        if (player==null || manager==null || !_vrComfortStableBaseValid) {
            ResetTrialCrouchBase(); return;
        }
        int id=player.GetInstanceID();
        bool crouched=manager.PlayerIsCrouched();
        float raw=at.y-player.position.y;
        if (!trialCrouchBaseReady || id!=trialCrouchPlayer || trialCrouchSpace!=_p5AppSpaceGeneration) {
            trialCrouchPlayer=id;
            trialCrouchSpace=_p5AppSpaceGeneration;
            trialStickBaseReady=false;
            trialStandingBase=crouched ? Mathf.Max(raw,1.70f) : raw;
            trialDisplayedBase=raw; trialCrouchVelocity=0; trialWasCrouched=crouched;
            trialCrouchBaseReady=true;
        }
        float physicalDrop=Mathf.Max(0,_trackingOriginPosition.y-UnityEngine.XR.InputTracking.GetLocalPosition(UnityEngine.XR.XRNode.CenterEye).y);
        bool stick = crouched && trialButtonCrouch;
        // The calibrated standing offset must disappear at the native
        // crouch endpoint. Keep tracking beyond that endpoint, including
        // hand reach to the floor, without charging the same descent twice.
        float reference = vrPrefs.Seated ? 1.64f :
            vrPrefs.ReferenceMm > 0 || trialHeightLoaded ? StandingWorldEye : trialStandingBase;
        if (stick) {
            // Account once for any crouch already performed before clicking.
            // Recomputing with live head height cancels a real lean and makes the floor rise.
            if(!trialStickBaseReady)trialDropAtPress=physicalDrop;
            trialStickDepth=Mathf.Max(0f,reference - raw - trialDropAtPress);
        }
        trialStickBaseReady = stick;
        // Physical tracking retains its full range after the stick press. The
        // additive offset is shared by eyes and hands and ends near the floor.
        float spaceAboveFloor = Mathf.Max(0f, reference - physicalDrop - .38f);
        float target = crouched
            ? trialStandingBase - (stick ? Mathf.Min(trialStickDepth, spaceAboveFloor) : 0f)
            : raw;
        float previous=trialDisplayedBase;
        if (crouched!=trialWasCrouched) {
            trialCrouchStarted=Time.unscaledTime; trialCrouchFrames=0; trialCrouchMaxStep=0; trialCrouchInitial=previous;
        }
        if (crouched || trialWasCrouched || Mathf.Abs(trialCrouchShift)>.0005f) {
            float eased=Mathf.SmoothDamp(trialDisplayedBase,target,ref trialCrouchVelocity,.145f,4f,Mathf.Min(Time.unscaledDeltaTime,.1f));
            trialDisplayedBase=Mathf.MoveTowards(previous,eased,.035f);
        } else { trialDisplayedBase=raw; trialCrouchVelocity=0; }
        if (!crouched) trialStandingBase=raw;
        trialWasCrouched=crouched;
        trialCrouchShift=trialDisplayedBase-raw;
        if (trialCrouchStarted>0 && Time.unscaledTime-trialCrouchStarted<.8f) {
            trialCrouchFrames++;
            trialCrouchMaxStep=Mathf.Max(trialCrouchMaxStep,Mathf.Abs(trialDisplayedBase-previous));
            trialCrouchFinal=trialDisplayedBase;
        }
        at.y+=trialCrouchShift;
    }

    private bool TrialInventoryOpen()
        => _menuWasOpen && InterfaceManager.GetPanel<Panel_Inventory>()?.IsEnabled()==true;


    // The fishing and reward panels can still own the transaction when their
    // screen is hidden. Keep the equipped body and sleeves on the physical hands.
    private bool WorldActionVisible => !vrOpen && (IceOwnsDisplay || CanWalkAtBox ||
#if !WINTERMUTE
        (IsIceCatch && catchView!=null) || (iceCatchOwner!=null && iceCatchOwner.IsFishingInProgress));
#else
        (IsIceCatch && catchView!=null) || (iceCatchOwner!=null && iceCatchOwner.IsFishingInProgress()));
#endif

    private bool TrialSession()
        => _sessionStarted && _sessionFocused && _xrWorldCamera != null
           // Native panels own input, not the avatar.
           && (trialFull || ((!_menuWasOpen || HasEncounterControl || _encounterMenuAnchored || _handRadialSide!=0)
               && !_inspectModeActive && _calibrationHand==null && !_p5WristCalibrationActive))
           && (_leftControllerTracked || _rightControllerTracked || (trialFull && trialRig?.FullBody==true))
           && GameManager.GetPlayerManagerComponent() != null;

    private static bool TrialSource(MotionHandVisual visual)
        => visual?.HandObject?.activeInHierarchy == true && visual.LegacyPoseRenderer != null
           && visual.PoseRenderer != null && visual.PoseRenderer.enabled;

    private readonly Queue<(FittedSelection Fit, bool Native, string Glove)> trialPreparedDresses = new();
    private bool trialFittingSeeded;
    private float trialGloveHandoverUntil;

    private void SeedTrialDresses(List<NativeWear> worn)
    {
        trialFittingSeeded = true;
        void Add(List<NativeWear> kit)
        {
            var fit = trialWardrobe.Draft.Select(kit);
            fit.Current = trialWardrobe.Fits?.Select(kit);
            if (fit.Current != null) fit.Key += "|FB152-" + fit.Current.Name;
            var glove = kit.FirstOrDefault(item => item.Region == "Hands").Gear;
            trialPreparedDresses.Enqueue((fit, true, glove));
            trialPreparedDresses.Enqueue((fit, false, glove));
        }
        var layers = new List<List<NativeWear>> { worn };
        var chest = worn.Where(item => item.Region == "Chest").OrderByDescending(item => item.Layer).ToArray();
        for (int i = 0; i < Math.Min(2, chest.Length); ++i)
            layers.Add(worn.Where(item => !chest.Take(i + 1).Any(top => top.Layer == item.Layer && top.Gear == item.Gear)).ToList());
        foreach (var kit in layers)
        {
            Add(kit);
            foreach (var region in new[] { "Hands", "Head", "Legs" })
            {
                var outer = kit.Where(item => item.Region == region).OrderByDescending(item => item.Layer).FirstOrDefault();
                if (outer.Gear != null)
                    Add(kit.Where(item => item.Gear != outer.Gear || item.Layer != outer.Layer).ToList());
            }
        }
    }

    private void PrepareTrialDresses()
    {
        if (trialPreparedDresses.Count == 0) return;
        var (fit, native, glove) = trialPreparedDresses.Peek();
        try
        {
            if (trialRig.Dress(fit.Outfit, fit.Variant, fit, native, glove, prepare: true))
                trialPreparedDresses.Dequeue();
        }
        catch (Exception error)
        {
            trialPreparedDresses.Clear();
            LoggerInstance.Warning($"FB178 wardrobe preparation: {error.Message}");
        }
    }

    private bool shownCuffs;
    private void ReadTrialClothes(bool boundPose)
    {
#if WINTERMUTE
        // Blackrock's cut-rope track keeps the green sleeves on both sides
        // of the cut. The inventory still reports the same Will sweater.
        // Match only the legacy aliases through the camera handover.
        bool storySleeves=inPrologue && trialFull && !viewOnly;
        bool mappedLegacySleeve=false;
#endif
        if (shownCuffs==boundPose && Time.unscaledTime < trialNextClothes) return;
        shownCuffs=boundPose;
        trialNextClothes = Time.unscaledTime + .20f;
        var wardrobe = trialWardrobe.Actor.gear;
        var inventory = GameManager.GetInventoryComponent()?.m_Items;
        if (trialWardrobe.Draft != null) {
            var worn = new List<NativeWear>();
            if (inventory != null) {
                for (int i=0; i<inventory.Count; i++) {
                    var gear = inventory[i].m_GearItem;
                    var clothing = gear?.m_ClothingItem;
                    if (clothing == null || !gear.m_InPlayerInventory || !clothing.IsWearing()) continue;
                    var region=clothing.m_Region.ToString();
#if STORY
#if WINTERMUTE
                    if(storySleeves && region=="Chest" &&
                       gear.name is "GEAR_WillSweater" or "GEAR_WillSweaterStart" or "GEAR_WillShirt" or "GEAR_WillShirtStart")
                        mappedLegacySleeve=true;
                    var visualName=StoryWardrobe.Fitted(gear.name,region,boundPose || storySleeves);
#else
                    var visualName=StoryWardrobe.Fitted(gear.name,region,boundPose);
#endif
#else
                    var visualName=gear.name;
#endif
                    worn.Add(new NativeWear(visualName,region,(int)clothing.GetEquippedLayer()));
                }
            }
            if (trialBlackrockPreview
                && worn.Exists(item => item.Gear == "GEAR_BasicWinterCoat")
                && !worn.Exists(item => item.Gear == "GEAR_BallisticVest"))
                worn.Add(new NativeWear("GEAR_BallisticVest", "Accessory", 1));
            if (!trialFittingSeeded && trialFull && inventory != null && worn.Count > 0)
                SeedTrialDresses(worn);
            var nextGlove = worn.FirstOrDefault(item => item.Region == "Hands").Gear;
            if (trialDraftSelection != null && trialFull && !_menuWasOpen && nextGlove != trialNativeGloveGear)
            {
                if (trialGloveHandoverUntil == 0) trialGloveHandoverUntil = Time.unscaledTime + .45f;
                bool HasIncomingHand(bool right) => _motionHandVisuals.Any(hand =>
                    hand.Right == right && TrialSource(hand) && TrialHandActorMatches(hand, nextGlove));
                if (Time.unscaledTime < trialGloveHandoverUntil
                    && (!HasIncomingHand(false) || !HasIncomingHand(true)))
                {
                    // Finish the switch with the ready native pair. Drawing the
                    // new outfit against the old source selects the fallback
                    // body hands and briefly moves their apparent wrist.
                    trialNextClothes = Time.unscaledTime + .025f;
                    return;
                }
            }
            trialGloveHandoverUntil = 0;
            trialDraftSelection = trialWardrobe.Draft.Select(worn);
#if WINTERMUTE
            // Blackrock can report a Chest item the survival catalogue cannot
            // draw. Only the rendered selection tells us if sleeves exist.
            // Substitute in the transient display list, never on a GearItem.
            if((boundPose || mappedLegacySleeve) && !trialDraftSelection.OriginalWinterCoat &&
                !Array.Exists(trialDraftSelection.Overlays, item=>item.region=="Chest")){
                worn.RemoveAll(item=>item.Region=="Chest");
                worn.Add(new NativeWear("GEAR_MilitaryParka","Chest",3));
                trialDraftSelection=trialWardrobe.Draft.Select(worn);
#if WINTERMUTE
                if(storySleeves)trialDraftSelection.Key+="|BlackrockPrologue";
#endif
            }
#endif
            trialNativeGloveGear = nextGlove;
            trialDraftSelection.Current = trialWardrobe.Fits?.Select(worn);
            if (trialDraftSelection.Current != null)
                trialDraftSelection.Key += "|FB152-" + trialDraftSelection.Current.Name;
            trialOutfit = trialDraftSelection.Outfit;
            trialAppearance = trialDraftSelection.Variant;
            trialMatchedGloves = inventory != null && trialDraftSelection.HasMatchingGloves;
            return;
        }
        trialNativeGloveGear = null;
        var missing = new List<string>();
        int wanted = 0;
        bool workBoots = false;
        int footwearLayer = int.MinValue;
        bool fleece = false;
        int fleeceLayer = int.MinValue;
        trialMatchedGloves = inventory != null;
        if (inventory != null) {
            for (int i = 0; i < inventory.Count; i++) {
                var current = inventory[i].m_GearItem;
                var clothing = current?.m_ClothingItem;
                if (clothing == null || !current.m_InPlayerInventory || !clothing.IsWearing()) continue;
                if (clothing.m_Region == ClothingRegion.Hands) trialNativeGloveGear = current.name;
                int known = Array.IndexOf(wardrobe, current.name);
                bool alternate = current.name == "GEAR_WorkBoots";
                if (known == 4 || alternate) {
                    int layer = (int)clothing.GetEquippedLayer();
                    if (layer > footwearLayer) { footwearLayer = layer; workBoots = alternate; }
                    wanted |= 16;
                    continue;
                }
                bool isFleece = current.name == "GEAR_FleeceSweater";
                if (known == 1 || isFleece) {
                    int layer = (int)clothing.GetEquippedLayer();
                    if (layer > fleeceLayer) { fleeceLayer = layer; fleece = isFleece; }
                    wanted |= 2;
                    continue;
                }
                if (known < 0) {
                    missing.Add(current.name);
                    if (clothing.m_Region == ClothingRegion.Hands) trialMatchedGloves = false;
                } else wanted |= 1 << known;
            }
        }
        trialOutfit = wanted;
        trialAppearance = (workBoots ? 1 : 0) | (fleece ? 2 : 0);
        missing.Sort(StringComparer.Ordinal);
        trialMissing = string.Join(",", missing);
        if (trialReportedMissing != trialMissing) {
            trialReportedMissing = trialMissing;
            LoggerInstance.Msg($"FB13 {trialWardrobe.Actor.actor} worn mask={wanted} unsupported={trialMissing}");
        }
    }

    private static Quaternion Triad(Vector3 a, Vector3 b, Vector3 c)
    {
        var axis = b-a;
        var normal = Vector3.Cross(axis,c-a);
        return Quaternion.LookRotation(axis.normalized,normal.normalized);
    }

    // The bare male hand uses the FB12 markers and original authored curves.
    // Other hands use their live anatomical wrist/frame and the shared controller values.
    private bool TrialFingerPose(int slot, MotionHandVisual source, out Vector3? wrist, out Quaternion? frame)
    {
        wrist = null;
        frame = null;
        var hand = trialWardrobe.Actor.hands[slot];
        bool detailed = source.IsBareHand && trialWardrobe.Actor.actor == "Mackenzie"
            && source.SkinSource?.NativeScaleReference?.EndsWith("fph_barehands_m.prefab",StringComparison.OrdinalIgnoreCase) == true
            && source.OpenVertices.Length > hand.markers[^1];
        if (!detailed) {
            if (!source.HasNativePalmFrame) return false;
            var native = source.PoseRenderer.transform;
            wrist = native.TransformPoint(source.NativePalmWrist);
            var worldPalm = Quaternion.LookRotation(native.TransformDirection(source.NativePalmAlong),
                native.TransformDirection(source.NativePalmNormal));
            var basis=MeshValues.Q(hand.nativeFrame);
            frame = worldPalm * Quaternion.Inverse(basis);
            float curlSign=1f;
            if (slot==0) {
                // Map wrist-to-knuckles and little-to-index independently. The
                // palm normal inferred from closing fingers has an ambiguous sign.
                var knuckles=Quaternion.LookRotation(native.TransformDirection(source.NativePalmAlong),
                    native.TransformDirection(source.NativePalmAcross));
                frame=knuckles*Quaternion.Inverse(trialRig.LeftKnuckleFrame);
                var oldCurlDirection=frame.Value*(basis*Vector3.up);
                curlSign=Vector3.Dot(oldCurlDirection,native.TransformDirection(source.NativePalmNormal))<0 ? -1f : 1f;
            }
            for (int digit = 0; digit < 15; digit++) {
                int which = digit / 3;
                float grip = which == 0 ? source.CurrentThumb
                    : which == 1 ? Mathf.Max(source.CurrentIndex,source.CurrentGrip) : source.CurrentGrip;
                var axis = MeshValues.At(hand.curlAxes, digit);
                trialDeltas[slot][digit] = Quaternion.AngleAxis(curlSign * Mathf.Clamp01(grip) * (which == 0 ? 28f : 65f),axis);
            }
            trialSources[slot] = source;
            return true;
        }
        if (source.HasNativePalmFrame)
            wrist = source.PoseRenderer.transform.TransformPoint(source.NativePalmWrist);
        var markers = hand.markers;
        if (trialSources[slot] != source) {
            var open = source.OpenVertices;
            for (int k = 0; k < hand.digits.Length; k++) {
                int n = 3*k;
                if (Mathf.Max(markers[n],Mathf.Max(markers[n+1],markers[n+2])) >= open.Length) return false;
                trialBases[slot][k] = Quaternion.Inverse(Triad(open[markers[n]],open[markers[n+1]],open[markers[n+2]]));
            }
        }
        trialSources[slot] = source;
        float closing = source.CurrentGrip, thumb = source.CurrentThumb;
        float index = source.CurrentIndependentGunIndex ? source.CurrentIndex : Mathf.Max(closing,source.CurrentIndex);
        float ready = source.CurrentReadiness*2.2f*(1-Mathf.Clamp01(Mathf.Max(index,thumb)*2));
        GetPoseFrameBlend(source.FistFrames,closing,out var fa,out var fb,out var ft);
        GetPoseFrameBlend(source.IndexFrames,closing,out var ba,out var bb,out var bt);
        GetPoseFrameBlend(source.IndexFrames,index,out var ia,out var ib,out var it);
        GetPoseFrameBlend(source.ThumbFrames,Mathf.Max(0,thumb),out var ta,out var tb,out var tt);
        Vector3 Sample(int n)
        {
            var open = source.OpenVertices[n];
            var t = thumb<0 ? Vector3.LerpUnclamped(open,source.ThumbFrames[1][n],2*thumb) : Vector3.LerpUnclamped(ta[n],tb[n],tt);
            var delta = (source.FistFrames[1][n]-open)+(source.ThumbFrames[1][n]-open);
            return Vector3.LerpUnclamped(fa[n],fb[n],ft)+Vector3.LerpUnclamped(ia[n],ib[n],it)
                   -Vector3.LerpUnclamped(ba[n],bb[n],bt)+t-open-ready*delta;
        }
        for (int k = 0; k < hand.digits.Length; k++) {
            int n = k*3;
            trialDeltas[slot][k] = Triad(Sample(markers[n]),Sample(markers[n+1]),Sample(markers[n+2])) * trialBases[slot][k];
        }
        return true;
    }

    private void TrialSwitch()
    {
        if (Input.GetKey(KeyCode.LeftControl)&&Input.GetKey(KeyCode.LeftAlt)&&Input.GetKeyDown(KeyCode.B)) {
            ChangeTrialMode();
        }
    }

    // Standalone wrists live on the same lit world layer as the body.
    // Only opt in the two generated pose renderers. Never change the
    // native FPS source or the visibility of a hidden joined hand.
    private static void EnableHandShadow(MotionHandVisual hand)
    {
        if(hand?.PoseRenderer is {} renderer && renderer &&
           renderer.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off)
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On;
    }

    private void ChangeTrialMode()
    {
            trialFull = !trialFull;
            utilityPulls[0].Gear=utilityPulls[1].Gear=null;
            pocketPulls[0].Pocket=pocketPulls[1].Pocket=null;
            ResetTrialDressing();
    }

    private (MotionHandVisual Left, MotionHandVisual Right, string Outfit) rejectedWristAppearance;

    private static TrialRig.NativeWrist WristInput(MotionHandVisual hand)
    {
        if (hand.ConnectedWrist is not { } input || input.Renderer != hand.PoseRenderer)
        {
            var renderer = hand.PoseRenderer as SkinnedMeshRenderer;
            var opening = hand.WristClosure?.Ring?.ToArray();
            // The mirrored native hand has no synthetic wrist cap. Recover the
            // actual UV-welded contour from that hand's own open triangles.
            if (opening == null && !hand.IsBareHand && renderer?.sharedMesh != null
                && hand.HasNativeWrist && hand.OpenVertices != null)
                opening = FindP5HandWristBoundary(hand.OpenVertices, renderer.sharedMesh.triangles.ToArray(), hand.NativeWristLocal);
            input = new TrialRig.NativeWrist(renderer,
                hand.NativeWristLocal, hand.NativePalmAlong, hand.IsBareHand,
                hand.WristClosure?.Submesh ?? -1, hand.WristClosure?.OpenTriangles?.ToArray(),
                opening, hand.WristClosure?.InteriorJoinRing, AnatomySubmesh: hand.WristClosure?.AnatomySubmesh ?? -1,
                OriginalHandAsset: hand.SkinSource?.NeutralAsset,
                StandaloneLiningSubmesh: hand.WristClosure?.StandaloneLiningSubmesh ?? -1,
                OriginalAnatomyTriangles: hand.WristClosure?.OriginalAnatomyTriangles?.ToArray());
            hand.ConnectedWrist = input;
        }
        return input;
    }

    private bool TryAuthoredItemWrist(MotionHandVisual hand, PhysicalHandGrabState held, out TrialRig.NativeWrist input)
    {
        input = default;
        bool roadFlare = held.NativeEquippedItem?.m_FlareItem != null;
        bool glovedTorch = TrialWornNativeHands && held.NativeEquippedItem?.m_TorchItem != null;
        if (hand?.ArticulatedActive != true || (!hand.IsBareHand && !TrialWornNativeHands)
            || !TrialHandActorMatches(hand, trialNativeGloveGear)) return false;
        var skin = hand.Articulated;
        bool originalMatch = (IsP5OriginalMatchWeapon(held)
            && skin?.AuthoredClip == "FPH_LightSource_Match_Lit_Idle")
            || (skin?.AuthoredClip == "FPH_LightSource_Match_Ignite_Idle" && BoxPose(hand) != null);
        bool originalShortwave = IsP5OriginalShortwaveHand(held) && skin?.AuthoredClip == "FPH_Radio_Idle";
        bool originalCamera = IsP5OriginalCameraHand(held) && skin?.AuthoredClip == "FPH_Camera_Idle";
        bool originalCartridge = skin?.AuthoredClip == "FPH_FlareGun_Reload"
            && held.HeldItem?.m_AmmoItem?.m_AmmoForGunType == GunType.FlareGun
            && !held.HeldItem.m_InPlayerInventory && held.NativeEquippedItem == null;
        // The small-round and extractor poses animate the tracked skin directly.
        // Join the sleeve to that same live wrist while this hand owns the pose.
        var role = P5NativeManipulationRole(held);
        bool trackedManipulation = role != P5NativeManipulationKind.None
            && skin != null && skin.NativeManipulationFrame == Time.frameCount
            && skin.NativeManipulationRole == P5NativeManipulationName(role);
        bool holdingStone = HoldsSeatedStone(held);
        bool aimingStone = holdingStone || (skin?.AuthoredClip == StoneAimClip && StonePoseOwner(stoneOwner));
        if (!aimingStone && !roadFlare && !glovedTorch && !originalMatch && !originalShortwave && !originalCamera && !originalCartridge && !trackedManipulation && !HasVisualGun(held)
            && !ShowSupportHand(held)
            && !TryP5NativeMechanicalOwner(held,out _)) return false;
        if (skin == null || (!holdingStone && !trackedManipulation && !skin.AuthoredWeaponRelative) || skin.Renderer != hand.PoseRenderer
            || ((roadFlare || glovedTorch) && skin.AuthoredClip is not ("FPH_LightSource_Generic_Lit_Idle" or "FPH_LightSource_Generic_Unlit_Idle"))) return false;
        if (hand.ConnectedWrist is { } cached && cached.Renderer == skin.Renderer && cached.LiveJoint != null) {
            input = cached;
            return true;
        }
        string side = hand.Right ? "Right" : "Left";
        EnsureP5AuthoredRest(hand.SkinSource);
        var names = hand.SkinSource.AuthoredNames;
        Transform Find(string name) => names.TryGetValue(name, out int index) ? skin.Nodes[index] : null;
        var wrist = Find(side + "WristJoint");
        var middle = Find(side + "_HandMiddle1");
        if (!hand.IsBareHand && (middle == null || Array.IndexOf(skin.Palette,middle) < 0))
            middle = Find(side + "Palm");
        if (wrist == null || middle == null || skin.Mesh.blendShapeCount != 0) return false;
        int wristId = Array.IndexOf(skin.Palette,wrist), middleId = Array.IndexOf(skin.Palette,middle);
        if (wristId < 0 || middleId < 0) return false;
        var inBind = skin.Bind[wristId].inverse.MultiplyPoint3x4(Vector3.zero);
        var bindAlong = skin.Bind[middleId].inverse.MultiplyPoint3x4(Vector3.zero) - inBind;
        if (bindAlong.sqrMagnitude < .0001f) return false;
        var source = WristInput(hand);
        input = source with { Joint = inBind, Along = bindAlong.normalized, LiveJoint = wrist, LiveMiddle = middle };
        hand.ConnectedWrist = input;
        return true;
    }

    private TrialRig preparedWristRig;
    private bool trialReportedDetachedTorchError;

    private void PrepareParkedWrists(MotionHandVisual left, MotionHandVisual right)
    {
        if (trialParkedHands.Count == 0 && !HandOwnsItem(_leftPhysicalGrab) && !HandOwnsItem(_rightPhysicalGrab))
            PrepareTrialHandCounterpart();
        if (preparedWristRig == trialRig || trialParkedHands.Count == 0) return;
        var pair = trialParkedHands.Values.First();
        var parkedLeft = Array.Find(pair.Hands, hand => !hand.Right);
        var parkedRight = Array.Find(pair.Hands, hand => hand.Right);
        if (parkedLeft?.HasNativePalmFrame != true || parkedRight?.HasNativePalmFrame != true
            || !parkedLeft.HasNativeWrist || !parkedRight.HasNativeWrist) return;
        preparedWristRig = trialRig;

        var a = parkedLeft.PoseRenderer.transform;
        var b = parkedRight.PoseRenderer.transform;
        var aPos = a.localPosition; var aRot = a.localRotation;
        var bPos = b.localPosition; var bRot = b.localRotation;
        static void Align(MotionHandVisual parked, MotionHandVisual live)
        {
            var target = live.PoseRenderer.transform;
            var source = parked.PoseRenderer.transform;
            var world = Quaternion.LookRotation(target.TransformDirection(live.NativePalmAlong),
                target.TransformDirection(live.NativePalmNormal));
            source.rotation = world * Quaternion.Inverse(Quaternion.LookRotation(parked.NativePalmAlong, parked.NativePalmNormal));
            source.position += target.TransformPoint(live.NativeWristLocal) - source.TransformPoint(parked.NativeWristLocal);
        }
        try
        {
            Align(parkedLeft, left);
            Align(parkedRight, right);
            trialRig.PrepareConnectedBody(WristInput(parkedLeft), WristInput(parkedRight));
        }
        catch (Exception ex) { LoggerInstance.Warning($"FB199 hand preload: {ex.Message}"); }
        finally
        {
            a.localPosition = aPos; a.localRotation = aRot;
            b.localPosition = bPos; b.localRotation = bRot;
        }
    }

    private void UpdateTrial()
    {
        if (!trialEnabled) return;
        if (trialFault) { RestoreTrialCollisionWhenClear(); return; }
        try {
            TrialSwitch();
            if (!TrialSession()) { TrialBodyCondition("session"); TrialHide(); return; }
            var player = GameManager.GetPlayerTransform();
            if (player == null) { TrialHide(); return; }
#if WINTERMUTE
            string actor = TLDVR.Core.WintermutePlayer.CurrentVoice == VoicePersona.Female ? "Astrid" : "Mackenzie";
#else
            string actor = PlayerManager.m_VoicePersona == VoicePersona.Female ? "Astrid" : "Mackenzie";
#endif
            if (trialWardrobe?.Actor.actor != actor) {
                ClearTrial();
                trialWardrobe = new Wardrobe(actor, TrialResource);
                trialRig = new TrialRig(trialWardrobe, MotionHandsLayer);
            }
            if (trialFull) ApplyTrialBodyCollision(); else RestoreTrialCollisionWhenClear();
            var shownLeft=EncounterHand(false);var shownRight=EncounterHand(true);
            bool Free(PhysicalHandGrabState grab) => grab.NativeEquippedItem==null && !grab.NativeReleasePending;
#if WINTERMUTE
            bool boundPose=Free(shownLeft) && Free(shownRight) && BindAnimation(_xrWorldCamera.transform.position);
#else
            bool boundPose=false;
#endif
            ReadTrialClothes(boundPose);
            if (!trialMatchedGloves || !TrialItem(shownLeft, out bool trackedLeft)
                || !TrialItem(shownRight, out bool trackedRight)) { TrialBodyCondition("item"); HoldTransition(); return; }
            MotionHandVisual left = null, right = null;
            foreach (var h in _motionHandVisuals) {
                if (!TrialSource(h)) continue;
                if (h.Right) right = h; else left = h;
            }
            bool bare = TrialBare || trialDraftSelection?.UsesBareInput == true;
#if WINTERMUTE
            // SafeHouseA wears fleece mittens but the legacy rig animates the
            // bare Will pair. Read that pair's poses and let Dress render the
            // fitted mittens. A real pair of glove sources still wins.
            if(trialNativeGloveGear=="GEAR_FleeceMittens" && trialDraftSelection?.ClothedHands==true &&
               left?.LegacyWillWrist==true && right?.LegacyWillWrist==true)
                bare=true;
#endif
            bool Ready(bool tracked, MotionHandVisual visual, PhysicalHandGrabState grab)
                => boundPose || (tracked && visual!=null && visual.IsBareHand==bare) || (trialRig.TracksMounts && Free(grab));
            if (!Ready(_leftControllerTracked,left,shownLeft) || !Ready(_rightControllerTracked,right,shownRight)) {
                TrialBodyCondition("waiting-hand"); HoldTransition(); return;
            }
            var head = _xrWorldCamera.transform.position;
            var forward = TrialBodyForward(player);
            var ropeView = GetNativeRopeView();
            float standing = vrPrefs.Seated && ropeView==null ? 1.64f : HasTrialFloor || ropeView != null ? StandingWorldEye : trialStandingBase;
            trialRig.SetLiveEyeHeight(trialFull && trialCrouchBaseReady ? standing : 0f, HasTrialFloor);
            Vector3 footing = player.position;
            if (ropeView != null)
            {
                // While climbing the native player root is already at head level.
                // Place the standing rig below the rope eye by the calibrated height.
                footing = ropeView.position - Vector3.up * standing;
            }
            else
            {
                try { footing = TrialVisualFooting(player); }
                catch (Exception) { } // Optional visual grounding preserves the native pose.
            }
            // The authored knockdown lowers the eye below normal crouch
            // range. Keep a chest-to-eye clearance as the arms follow XR.
            if(trialFull && GetNativeStruggleView()!=null)
                footing.y=Mathf.Min(footing.y,head.y-1.11f);
#if WINTERMUTE
            if(boundPose){forward=_p0LateWorldBaseRotation*Vector3.forward;footing=head-Vector3.up*1.63f;}
#endif
            var trackedEye = UnityEngine.XR.InputTracking.GetLocalPosition(UnityEngine.XR.XRNode.CenterEye);
            float physicalDrop = Mathf.Max(0f, _trackingOriginPosition.y - trackedEye.y);
            float viewDown = Mathf.Max(0f, -_xrWorldCamera.transform.forward.y);
            trialRig.PlaceTrackedBody(head, forward, footing, _p5AppSpaceGeneration,
                PoseAgreement.UprightWeight(physicalDrop, viewDown),vrPrefs.Seated && !HasEncounterControl && ropeView==null);
            trialRig.MoveLowerBody(head.y-footing.y,Time.unscaledDeltaTime,head,viewDown,physicalDrop);
            trialRig.EncounterReachEye=trialFull && _fallWolf && _encounterAttached ? head : null;
            bool originalLeft = TryAuthoredItemWrist(left,shownLeft,out var itemLeft);
            bool originalRight = TryAuthoredItemWrist(right,shownRight,out var itemRight);
            bool authoredPair = originalLeft || originalRight;
            bool trackedItem = trackedLeft || trackedRight;
            bool nativeHands = !boundPose && _leftControllerTracked && _rightControllerTracked
                && (originalLeft || trackedLeft || Free(shownLeft))
                && (originalRight || trackedRight || Free(shownRight))
                && trialDraftSelection?.UsesBareInput != true
                && left?.IsBareHand == bare && right?.IsBareHand == bare
                && (originalLeft || HasTrialNativeHand(left, trialNativeGloveGear))
                && (originalRight || HasTrialNativeHand(right, trialNativeGloveGear))
                && (authoredPair || rejectedWristAppearance != (left, right, trialDraftSelection?.Key));
            if (!nativeHands && (trackedItem || (TrialFlareHands && (shownLeft.NativeEquippedItem?.m_FlareItem != null
                || shownRight.NativeEquippedItem?.m_FlareItem != null)) ||
                (bare && (shownLeft.NativeEquippedItem?.m_GunItem != null
                || shownRight.NativeEquippedItem?.m_GunItem != null)))) { HoldTransition(); return; }
            trialRig.Dress(trialOutfit, trialAppearance, trialDraftSelection, nativeHands, trialNativeGloveGear);

            int owner = 0, trackedArms = 0;
            for (int i = 0; i < 2; i++) {
#if WINTERMUTE
                if(boundPose){BindArm(i,head);trackedArms++;continue;}
#endif
                var physical = i == 0 ? shownLeft : shownRight;
                var hand = i == 0 ? left : right;
                if (!(i==0 ? _leftControllerTracked : _rightControllerTracked) || hand==null || hand.IsBareHand!=bare) {
                    trialRig.RestFreeArm(i,trialDeltas[i],Time.unscaledDeltaTime);
                    continue;
                }
                bool held = physical.NativeEquippedItem != null;
                if (held && (owner != 0 || physical.NativeWeaponTransform == null)) { HoldTransition(); return; }
                if (!TrialFingerPose(i,hand,out var wrist,out var frame)) {
                    if (!held) { trialRig.RestFreeArm(i,trialDeltas[i],Time.unscaledDeltaTime); continue; }
                    TrialBodyCondition("held-pose"); HoldTransition(); return;
                }
                if (nativeHands)
                    wrist = hand.PoseRenderer.transform.TransformPoint(hand.NativeWristLocal);
                if (held) owner = i+1;
                trackedArms++;
                bool usesTrackedGrip = i == 0 ? trackedLeft : trackedRight;
                bool utility = (held && (physical.NativeEquippedItem.m_KeroseneLampItem != null ||
                    IsP5OriginalMatchWeapon(physical))) || _woodMatch?.Holder == physical;
                trialRig.UtilityWrist[i] = utility;
                Vector3? nativePalmAlong = nativeHands && trialFull && (hand.IsBareHand || (hand.HasNativePalmFrame && (utility || trialNativeGloveGear=="GEAR_FleeceMittens"))) && (!held || usesTrackedGrip)
                    ? hand.PoseRenderer.transform.TransformDirection(hand.NativePalmAlong).normalized : null;
                bool authoredHand = i == 0 ? originalLeft : originalRight;
                if (authoredHand) {
                    var input = i == 0 ? itemLeft : itemRight;
                    wrist = input.LiveJoint.position;
                    nativePalmAlong = (input.LiveMiddle.position - input.LiveJoint.position).normalized;
                    // Align the wrist guides with the same live gun hand, including
                    // twist. Tracking can still roll independently of a braced hand.
                    if(hand.HasNativeWrist && (utility || HoldsSeatedStone(physical) || StonePoseOwner(stoneOwner) || HasVisualGun(physical) ||
                        ShowSupportHand(physical)))
                    {
                        var tracked=hand.HandObject.transform.rotation;
                        var posed=input.LiveJoint.rotation*Quaternion.Inverse(hand.NativeWristRotation);
                        frame=posed*Quaternion.Inverse(tracked)*(frame??hand.LegacyPoseRenderer.transform.rotation);
                    }
                }
                // The lamp wrist is a fixed point on the held prop. Let the shoulder
                // follow the tracked reach without shifting the lamp or stretching an arm.
                // The visual wrist is still attached while the fingers release.
                // Keep the sleeve on that joint through the last blended frame.
                trialRig.StockArm[i]=authoredHand && ShowSupportHand(physical) &&
                    _p5RifleSupport.SupportAxis.sqrMagnitude > .9f;
                bool trackedReach = nativeHands || (held && (physical.NativeEquippedItem.m_TorchItem!=null ||
                    (bare && physical.NativeEquippedItem.m_KeroseneLampItem != null)));
                trialRig.PoseTrackedArm(i,hand.LegacyPoseRenderer.transform,held && !authoredHand && !usesTrackedGrip ? physical.NativeWeaponTransform : null,
                    trialDeltas[i],wrist,frame,Time.unscaledDeltaTime,trackedReach,nativePalmAlong);
                if (trialFull && !nativeHands && bare && (physical.UtilityGrip?.WaterCanRadius > 0f
#if !WINTERMUTE
                    || AnimalBinding(hand)!=null
#endif
                    ))
                    FitBodyWaterThumb(i,hand);
                if (held && bare && i == 1 && actor == "Astrid"
                    && physical.NativeEquippedItem.m_TorchItem != null)
                    trialRig.RelieveRightTorchThumb(physical.NativeWeaponTransform);
            }
            if (nativeHands && trialFull)
            {
                foreach (var lease in trialVisibility) lease.Release();
                if (!trialRig.PoseConnectedBody(originalLeft ? itemLeft : WristInput(left), originalRight ? itemRight : WristInput(right)))
                {
                    if (authoredPair || trackedItem) { HoldTransition(); return; }
                    rejectedWristAppearance = (left, right, trialDraftSelection?.Key);
                    nativeHands = false;
                    trialRig.Dress(trialOutfit, trialAppearance, trialDraftSelection, false, trialNativeGloveGear);
                }
                else PrepareParkedWrists(left, right);
            }
            trialRig.LearnArmSpan(!boundPose && trialFull && TrialGameplayInput() && trackedArms == 2 && owner == 0
                && left != null && right != null && left.IsBareHand == bare && right.IsBareHand == bare
                && _leftControllerTracked && _rightControllerTracked
                && !HandOwnsItem(shownLeft) && !HandOwnsItem(shownRight)
                && !_leftGripButton.Held && !_rightGripButton.Held);
            if (!trialFull) {
                EnableHandShadow(left);
                EnableHandShadow(right);
                bool reachable = trialRig.ReachError <= .08f;
                trialRig.SetMode(false, reachable);
                var held = owner == 1 ? shownLeft : shownRight;
                var visual = owner == 1 ? left : right;
                if (reachable && owner != 0 && bare && visual?.IsBareHand == true
                    && (held.NativeEquippedItem?.m_TorchItem != null || held.NativeEquippedItem?.m_KeroseneLampItem != null))
                {
                    trialVisibility[2-owner].Release();
                    try {
                        if (!trialRig.ShowDetachedTorchHand(owner - 1) ||
                            !trialVisibility[owner - 1].Suppress(visual.PoseRenderer)) {
                            trialVisibility[owner - 1].Release();
                            trialRig.HideDetachedTorchHand();
                        }
                    }
                    catch (Exception ex) {
                        trialVisibility[owner - 1].Release();
                        trialRig.HideDetachedTorchHand();
                        if (!trialReportedDetachedTorchError) {
                            trialReportedDetachedTorchError = true;
                            LoggerInstance.Warning($"FB222 detached Torch hand: {ex.Message}");
                        }
                    }
                }
                else {
                    foreach (var lease in trialVisibility) lease.Release();
                    trialRig.HideDetachedTorchHand();
                }
                mountFrame=-1; TrialState(0); return;
            }
            if (!nativeHands)
            {
                trialRig.HideConnectedBody();
                if ((left!=null && !trialVisibility[0].Suppress(left.PoseRenderer))
                    || (right!=null && !trialVisibility[1].Suppress(right.PoseRenderer)))
                {
                    TrialHide(); return;
                }
            }
            trialRig.SetMode(true);
            trialRig.SetHeadShadow(_xrWorldCamera.transform);
            PrepareTrialDresses();
            try { RecordTrialBodyGeometry(player); }
            catch (Exception) { } // Measurements are isolated from presentation.
            TrialBodyCondition(_menuWasOpen ? "inventory" : trialRig.ReachError>.08f ? "reach-limited" :
                !_leftControllerTracked || !_rightControllerTracked ? "resting-arm" : "tracked");
            mountFrame = -1;
            lastLiveBody=Time.unscaledTime;
            TrialState(4+owner);
#if WINTERMUTE
            if(boundPose && trackedArms==2 && owner==0)pairedFrame=Time.frameCount;
            if(cabinFillPending)MatchCabinFill();
#endif
        } catch (Exception e) { TrialFail(e); }
    }
}
