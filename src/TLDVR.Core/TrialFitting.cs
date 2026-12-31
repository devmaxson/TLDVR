using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private readonly Wardrobe wardrobe;
    private readonly int layer;
    private readonly Dictionary<string, (Mesh mesh, GameObject obj)> pieces = new();
    private readonly Dictionary<string, string> pieceTextures = new();
    private readonly Dictionary<string, int> retainedBodyHands = new();
    private readonly Dictionary<Mesh, MountMesh> pieceMountData = new();
    private bool greenCoatWorn;
    private readonly Dictionary<string, int> lastFittedUse = new();
    private int fittingGeneration;
    private int outfit = -1;
    private int variant;
    private string garmentKey;
    private int? fittedHandTriangles;
    private int hips;
    private readonly int[,] leg = new int[2, 3];
    private Vector3 gait, gaitStep;
    private float stepPhase, eyeReference;

    public TrialRig(Wardrobe wardrobe, int layer)
    {
        this.wardrobe = wardrobe;
        this.layer = layer;
        var actor = wardrobe.Actor;
        data = new BodyData {
            names = actor.names, parents = actor.parents, bones = actor.bones, eye = actor.eye, hands = actor.hands
        };
        eye = MeshValues.At(data.eye);
        rest = MeshValues.Vectors(data.bones);
        LeftKnuckleFrame=KnuckleFrame(0);
        bones = new Transform[rest.Length + 6 * GuideCount];
        root = MeshValues.Child(actor.actor + " Full Body", null, layer).transform;
        surfaces = MeshValues.Child("Körper und Kleidung", root, layer);
        try {
            Transform JointFor(int index)
            {
                if (bones[index] != null) return bones[index];
                var parent = index == 0 ? root : JointFor(data.parents[index]);
                bones[index] = MeshValues.Child(data.names[index], parent, layer).transform;
                bones[index].position = rest[index];
                return bones[index];
            }
            for (int i = 0; i < rest.Length; i++) JointFor(i);
            for (int side = 0; side < 2; side++) {
                int wrist = data.hands[side].wrist;
                for (int j = 0; j < GuideCount; j++) {
                    var guide = MeshValues.Child("Handwurzel " + side + "/" + j, bones[wrist], layer).transform;
                    guide.position = rest[wrist] + GuideDistance(j) * RestAxis(side);
                    bones[Guide(side, j)] = guide;
                }
                AddElbowGuides(side);
            }
            hips = Array.IndexOf(data.names, "Hips_jnt");
            for (int side = 0; side < 2; side++) {
                string prefix = side == 0 ? "Left" : "Right";
                leg[side,0] = Array.IndexOf(data.names, prefix + "Hip_jnt");
                leg[side,1] = Array.IndexOf(data.names, prefix + "Knee_jnt");
                leg[side,2] = Array.IndexOf(data.names, prefix + "Foot_jnt");
            }
            fittedHandTriangles = 0;
            SetMode(false);
        } catch {
            Dispose();
            throw;
        }
    }

    internal bool FootwearContact(Vector3 hand, float padding)
    {
        for (int side = 0; side < 2; side++)
        {
            int ankle = leg[side, 2];
            if (ankle < 0) continue;
            // The native boot can be grabbed anywhere between heel and toe,
            // including the lower shaft, on either solved foot.
            var local = root.InverseTransformDirection(hand - bones[ankle].position);
            var offset = local - new Vector3(0f, .065f, .055f);
            var fit = new Vector3(offset.x / (.123f + padding),
                offset.y / (.195f + padding), offset.z / (.188f + padding));
            if (fit.sqrMagnitude <= 1f) return true;
        }
        return false;
    }

    // Only this pair closes the skin completely. The original avatar surface
    // is reloaded on gear changes by Dress's mesh + outfit cache key.
    private void CoverClosedWrist(Surface surface)
    {
        bool UnderClosedCuff(int vertex)
        {
            var at=MeshValues.At(surface.v,vertex);
            for(int side=0;side<2;side++) {
                var offset=at-rest[data.hands[side].wrist];
                var axis=RestAxis(side);
                float along=Vector3.Dot(offset,axis);
                if(along<-.145f || along>.190f) continue;
                if((offset-along*axis).sqrMagnitude<.104f*.104f) return true;
            }
            return false;
        }
        var covered=new bool[surface.v.Length/3];
        for(int i=0;i<covered.Length;i++) covered[i]=UnderClosedCuff(i);
        int[] Visible(int[] input)
        {
            if(input==null) return null;
            var keep=new List<int>(input.Length);
            for(int i=0;i<input.Length;i+=3) {
                int a=input[i],b=input[i+1],c=input[i+2];
                if(covered[a] && covered[b] && covered[c]) continue;
                keep.Add(a); keep.Add(b); keep.Add(c);
            }
            return keep.ToArray();
        }
        surface.tri=Visible(surface.tri);
        surface.handTriangles=Visible(surface.handTriangles);
    }

    // Turn the coat's hem back slightly where it meets the short leather glove.
    // The bare cuff and the original leather topology and texture are unaffected.
    private void FitDrivingGloveCuff(Surface surface)
    {
        var facesToOpen = new bool[surface.tri.Length / 3];
        for (int side = 0; side < 2; ++side) {
            var wrist = rest[data.hands[side].wrist];
            var axis = RestAxis(side);
            var offsets = new Vector3[surface.v.Length / 3];
            var stations = new float[offsets.Length];
            var radii = new float[offsets.Length];
            for (int i = 0; i < offsets.Length; ++i)
            {
                offsets[i] = MeshValues.At(surface.v, i) - wrist;
                stations[i] = Vector3.Dot(offsets[i], axis);
                radii[i] = (offsets[i] - axis * stations[i]).magnitude;
            }

            // The men's fitted coat has an interior panel across each cuff.
            // The more open cut has just the stitched rim. Keep that rim intact.
            bool Within(int vertex, float station, float radius)
                => stations[vertex] > station && radii[vertex] < radius;
            int innerFaces = 0;
            for (int i = 0; i < surface.tri.Length; i += 3)
            {
                int a = surface.tri[i], b = surface.tri[i+1], c = surface.tri[i+2];
                if (Within(a, -.045f, .087f) && Within(b, -.045f, .087f) && Within(c, -.045f, .087f)
                    && (radii[a] < .027f || radii[b] < .027f || radii[c] < .027f))
                    innerFaces++;
            }
            bool closedLining = innerFaces >= 12;
            if (closedLining)
            {
                for (int i = 0; i < surface.tri.Length; i += 3)
                {
                    int a = surface.tri[i], b = surface.tri[i+1], c = surface.tri[i+2];
                    if (Within(a, -.057f, .090f) && Within(b, -.057f, .090f) && Within(c, -.057f, .090f)
                        && (Within(a, -.049f, .035f) || Within(b, -.049f, .035f) || Within(c, -.049f, .035f)))
                        facesToOpen[i/3] = true;
                }
            }
            for (int i = 0; i < offsets.Length; ++i)
            {
                if (offsets[i].sqrMagnitude >= .114f * .114f) continue;
                float station = stations[i], radius = radii[i];
                Vector3 delta;
                if (closedLining)
                {
                    float taper = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.102f, -.005f, station));
                    delta = -axis * (.043f * taper);
                    if (radius > .002f)
                        delta += (offsets[i] - axis * station) * (Mathf.Max(0f, .058f - radius) * taper / radius);
                }
                else
                {
                    float t = Mathf.Clamp01((station + .085f) / .085f);
                    delta = -axis * (.010f * t * t * (3f - 2f * t));
                }
                int vertex = 3 * i;
                surface.v[vertex] += delta.x;
                surface.v[vertex + 1] += delta.y;
                surface.v[vertex + 2] += delta.z;
            }
        }
        if (!Array.Exists(facesToOpen, face => face)) return;
        var visible = new List<int>(surface.tri.Length);
        for (int i = 0; i < facesToOpen.Length; ++i)
        {
            if (facesToOpen[i]) continue;
            visible.Add(surface.tri[3*i]);
            visible.Add(surface.tri[3*i+1]);
            visible.Add(surface.tri[3*i+2]);
        }
        surface.tri = visible.ToArray();
    }

    private (int[] left, int[] right) HideAuthoredHands(Surface surface)
    {
        if (surface.handTriangles == null || surface.handTriangles.Length == 0) return default;
        var openings = FindAuthoredWristOpenings(surface);
        var hands = new HashSet<(int, int, int)>();
        for (int i = 0; i < surface.handTriangles.Length; i += 3)
            hands.Add((surface.handTriangles[i], surface.handTriangles[i + 1], surface.handTriangles[i + 2]));
        var triangles = new List<int>(surface.tri.Length);
        for (int i = 0; i < surface.tri.Length; i += 3)
        {
            var a = surface.tri[i]; var b = surface.tri[i + 1]; var c = surface.tri[i + 2];
            if (hands.Contains((a, b, c))) continue;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
        surface.tri = triangles.ToArray();
        surface.handTriangles = Array.Empty<int>();
        return openings;
    }

#if WINTERMUTE
    // Blackrock's substitute coat is worn without gloves. Give the
    // forearm sweep clearance for the tracked wrist. The cuff rim,
    // elbow, weights and all body surfaces keep their authored values.
    private void FitPrologueSleeves(Surface coat)
    {
        for(int side=0;side<2;side++)
        {
            Vector3 at=rest[data.hands[side].wrist],axis=-RestAxis(side);
            for(int i=0;i<coat.v.Length/3;i++)
            {
                Vector3 delta=MeshValues.At(coat.v,i)-at;
                float d=Vector3.Dot(delta,axis);
                if(d<=.018f || d>=.216f)continue;
                Vector3 r=delta-axis*d;
                if(r.sqrMagnitude<.0004f || r.sqrMagnitude>.009025f)continue;
                float fade=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.018f,.062f,d))
                          *Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.216f,.141f,d));
                Vector3 lift=r.normalized*(.006f*fade);
                coat.v[3*i]+=lift.x;
                coat.v[3*i+1]+=lift.y;
                coat.v[3*i+2]+=lift.z;
            }
        }
    }
#endif

    private void FitParkaUpperSleeves(Surface surface)
    {
        // Give the upper sleeve room over the biceps in the deeply bent pose.
        // The fade leaves the shoulder, elbow, cuff and body skin intact.
        for (int side = 0; side < 2; side++)
        {
            int upper = 2 + side * 3;
            Vector3 origin = rest[upper];
            Vector3 shaft = rest[upper + 1] - origin;
            float length = shaft.magnitude;
            Vector3 axis = shaft / length;
            for (int i = 0; i < surface.v.Length / 3; i++)
            {
                float influence = 0f;
                for (int weight = 0; weight < 4; weight++)
                {
                    int slot = 4 * i + weight;
                    if (surface.ids[slot] == upper) influence += surface.weights[slot];
                }
                if (influence < .25f) continue;
                Vector3 offset = MeshValues.At(surface.v, i) - origin;
                float along = Vector3.Dot(offset, axis);
                if (along <= .025f || along >= length - .025f) continue;
                Vector3 radius = offset - along * axis;
                if (radius.sqrMagnitude < .000001f || radius.sqrMagnitude > .0169f) continue;
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.025f, .085f, along))
                    * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(length - .025f, length - .075f, along));
                Vector3 lift = .010f * fade * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, .70f, influence))
                    * radius.normalized;
                int vertex = i * 3;
                surface.v[vertex] += lift.x;
                surface.v[vertex + 1] += lift.y;
                surface.v[vertex + 2] += lift.z;
            }
        }
    }

    public Quaternion LeftKnuckleFrame { get; private set; }

    private Quaternion KnuckleFrame(int side)
    {
        var hand=data.hands[side];
        var index=rest[hand.digits[3]];
        var little=rest[hand.digits[12]];
        var centre=(index+rest[hand.digits[6]]+rest[hand.digits[9]]+little)*.25f;
        var basis=Quaternion.LookRotation(centre-rest[hand.wrist],index-little);
        return MeshValues.Q(hand.freePalm)*basis;
    }

    // The long tactical cuff grazes the hoodie's outer fabric during a wrist roll.
    // Recess just the leather covered by that sleeve, keeping the visible hand and wrist rim.
    private void RecessTacticalCuffUnderHoodie(Surface surface)
    {
        for (int side = 0; side < 2; side++)
        {
            var wrist = rest[data.hands[side].wrist];
            var axis = RestAxis(side);
            for (int i = 0; i < surface.v.Length / 3; i++)
            {
                var point = MeshValues.At(surface.v, i) - wrist;
                float station = Vector3.Dot(point, axis);
                if (station <= -.115f || station >= -.026f) continue;
                var radial = point - axis * station;
                float radius = radial.magnitude;
                if (radius <= .029f || radius >= .083f) continue;
                float reveal = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.026f, -.047f, station));
                float upper = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.115f, -.082f, station));
                var inset = radial * (Mathf.Min(.008f, radius - .029f) * reveal * upper / radius);
                int start = 3 * i;
                surface.v[start] -= inset.x;
                surface.v[start + 1] -= inset.y;
                surface.v[start + 2] -= inset.z;
            }
        }
    }

    public int Outfit => outfit;
    public Vector3 WaistPosition => bones[hips].position;

    public bool Dress(int requested, int appearance=0, FittedSelection selection=null, bool nativeHands=false,
        string nativeGlove=null, bool prepare=false)
    {
        appearance &= ((requested & 16) != 0 ? 1 : 0) | ((requested & 2) != 0 ? 2 : 0);
        string extraKey = selection?.Key;
        string fitKey = nativeHands ? extraKey + "|NativeHands" : extraKey;
        if (!prepare && outfit == requested && variant == appearance && garmentKey == fitKey) return true;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var layers = new List<FittedLayer>(wardrobe.Layouts[appearance][requested & 31].layers);
        if (selection != null)
            foreach (var item in selection.Overlays) layers.AddRange(item.surfaces);
        var current = selection?.Current;
        if (current == null) DressBlackrockOnGreenCoat(layers);
        else {
            layers.RemoveAll(fit => current.Replaced.Contains(fit.gear));
            layers.AddRange(current.Layers);
        }
        if (nativeHands && !string.IsNullOrEmpty(nativeGlove))
            layers.RemoveAll(piece => piece.gear == nativeGlove);
        if (!prepare) greenCoatWorn = layers.Exists(piece => piece.gear == "GEAR_BasicWinterCoat");
        bool hoodieWorn = layers.Exists(piece => piece.gear == "GEAR_CottonHoodie");
        var worn = new HashSet<string>();
        ++fittingGeneration;
        int built = 0;
        var materials = new HashSet<string>();
        int newHandTriangles = layers[0].hands;
        if (!prepare) ReleaseConnectedBody();
        foreach (var fit in layers) {
            string id = fit.mesh + fit.texture + fit.gear;
#if WINTERMUTE
            bool prologueSleeves = fit.gear=="GEAR_MilitaryParka" && extraKey?.Contains("|BlackrockPrologue")==true;
            if(prologueSleeves)id+="|BlackrockPrologue";
#endif
            bool recessTacticalCuff = hoodieWorn && fit.gear == "GEAR_TacticalGloves";
            if (recessTacticalCuff) id += "|HoodieTacticalCuff";
            bool independentSleeve = wardrobe.Draft?.IsUpperGarment(fit.gear) == true;
            bool covered = selection?.Covers(fit.mesh, independentSleeve) == true;
            if (covered) id += "|" + selection.CoverageKey(fit.mesh, independentSleeve);
            if (fit.gear.Length == 0)
            {
                if (nativeHands) id += ".NativeHands";
            }
            bool coveredCollar=(requested&4)!=0 && fit.gear=="GEAR_FleeceSweater" && !fit.mesh.EndsWith(".fbmesh",StringComparison.Ordinal);
            if (coveredCollar) id += ".Kragen";
            string texture = fit.gear.Length == 0 ? wardrobe.Actor.actor + "-Haut.fbpng" : fit.texture;
            materials.Add(texture);
            worn.Add(id);
            lastFittedUse[id] = fittingGeneration;
            if (pieces.TryGetValue(id, out var cached))
            {
                if (prepare) continue;
                cached.obj.SetActive(true);
                if (fit.gear.Length == 0)
                {
                    SkinRenderer = cached.obj.GetComponent<SkinnedMeshRenderer>();
                    newHandTriangles = retainedBodyHands[id];
                }
                continue;
            }
            if (prepare && pieces.Count >= 48) return true;
            ++built;
            bool avatar = fit.gear.Length == 0;
            var surface = wardrobe.ReadSkin(fit.mesh);
            if (recessTacticalCuff) RecessTacticalCuffUnderHoodie(surface);
            if (covered) selection.ApplyCoverage(surface, fit.mesh, independentSleeve);
            if (fit.gear == "GEAR_LightParka") FitParkaUpperSleeves(surface);
#if WINTERMUTE
            if (prologueSleeves) FitPrologueSleeves(surface);
#endif
            if (coveredCollar) KeepFleeceAtNeck(surface,true);
            if (avatar)
            {
                EnsureAnatomicalArms(wardrobe.MaterialFor(texture));
                SeparateArmSurface(surface, nativeHands);
            }
            if (avatar) newHandTriangles = surface.handTriangles?.Length ?? 0;
            var displayedSkin = SkinRenderer;
            var mesh = Skin(surface, wardrobe.MaterialFor(texture), layer,
                avatar ? wardrobe.Actor.actor + " Körper und Hände" : fit.gear, avatar);
            var garment = surfaces.transform.GetChild(surfaces.transform.childCount - 1).gameObject;
            if (surface.fittedCurrent && current?.Headwear.Contains(fit.gear) == true)
                garment.GetComponent<SkinnedMeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            pieces.Add(id, (mesh, garment));
            pieceTextures.Add(id, texture);
            if (avatar) retainedBodyHands[id] = newHandTriangles;
            if (prepare)
            {
                garment.SetActive(false);
                SkinRenderer = displayedSkin;
                return false;
            }
        }
        if (prepare) return true;
        // Keep recent fitted meshes with their exact materials. Skinning builds
        // and native resource reads are confined to previously unseen surfaces.
        int evict = Mathf.Max(0, pieces.Count - Mathf.Max(48, worn.Count));
        foreach (var id in pieces.Keys.OrderBy(key => lastFittedUse[key]).ToArray())
        {
            if (worn.Contains(id)) continue;
            var old = pieces[id];
            if (old.obj.activeSelf) old.obj.SetActive(false);
            if (evict <= 0)
            {
                materials.Add(pieceTextures[id]);
                continue;
            }
            --evict;
            lastFittedUse.Remove(id);
            sleeveOpenings.Remove(old.mesh);
            pieceMountData.Remove(old.mesh);
            pieces.Remove(id);
            pieceTextures.Remove(id);
            retainedBodyHands.Remove(id);
            UObject.Destroy(old.obj);
            UObject.Destroy(old.mesh);
        }
        InvalidateMounts();
        outfit = requested;
        variant = appearance;
        garmentKey = fitKey;
        hasLinedCollar = layers.Exists(fit => fit.gear is "GEAR_BasicWinterCoat" or "GEAR_CottonHoodie");
        wardrobe.KeepCurrentMaterials(materials);
        fittedHandTriangles = newHandTriangles;
        double elapsed = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - started)
            / System.Diagnostics.Stopwatch.Frequency;
        UnityEngine.Debug.Log($"FB155 wardrobe rebuild actor={wardrobe.Actor.actor} ms={elapsed:F2} nativeHands={nativeHands} built={built}");
        if (current != null) UnityEngine.Debug.Log($"FB152 fitted actor={wardrobe.Actor.actor} profile={current.Name} surfaces={current.Layers.Length}");
        return true;
    }

    public void MoveLowerBody(float height, float dt, Vector3 head, float viewDown, float physicalDrop)
    {
        if (wardrobe == null || dt <= 0) return;
        if (eyeReference <= 0) eyeReference = height;
        eyeReference = liveEyeHeight>0 ? liveEyeHeight : Mathf.Max(eyeReference, height);
        // A low physical crouch must bring the shoulders within reach of the
        // boot. Keep pelvis clearance proportional to this actor's lower leg.
        float ankleHeight = Mathf.Max(rest[leg[0,2]].y, rest[leg[1,2]].y);
        float lowerLeg = Vector3.Distance(rest[leg[0,1]], rest[leg[0,2]]);
        float maxDrop = Mathf.Max(0, rest[hips].y - ankleHeight - .35f * lowerLeg);
        float crouch = Mathf.Clamp(eyeReference - height - .045f, 0, maxDrop);
        var velocity = dt <= .08f && gaitStep.sqrMagnitude < .38f * .38f ? gaitStep / dt : Vector3.zero;
        gait = Vector3.Lerp(gait, Vector3.ClampMagnitude(velocity, 2.4f), 1 - Mathf.Exp(-dt * 12));
        var walk = root.InverseTransformDirection(gait);
        float speed = walk.magnitude;
        float low = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .48f, crouch));
        float speedForStride = Mathf.Max(0f, speed - Mathf.Lerp(.02f, .10f, low));
        if (speedForStride > .03f)
            stepPhase += dt * Mathf.Lerp(5.4f, 11f, Mathf.Clamp01(speedForStride / 2.4f));

        bones[hips].localPosition = rest[hips] + new Vector3(0, -crouch, -.17f * crouch);
        FitTrackedTorso(head, viewDown, physicalDrop);
        Vector3 stride = speedForStride > .01f
            ? walk.normalized * Mathf.Min(Mathf.Lerp(.19f, .10f, low), .15f * speedForStride) : Vector3.zero;
        for (int side = 0; side < 2; side++) {
            float phase = stepPhase + Mathf.PI * side;
            var ankle = rest[leg[side,2]] + stride * Mathf.Sin(phase)
                + Vector3.up * (stride.magnitude * Mathf.Lerp(.47f,.31f,low) * Mathf.Max(0, Mathf.Cos(phase)));
            SolveLeg(side, root.TransformPoint(ankle));
        }
    }

    private void SolveLeg(int side, Vector3 target)
    {
        int upper = leg[side,0], lower = leg[side,1], ankle = leg[side,2];
        var hip = bones[upper];
        var knee = bones[lower];
        var foot = bones[ankle];
        hip.localRotation = knee.localRotation = Quaternion.identity;
        float thigh = Vector3.Distance(rest[upper], rest[lower]);
        float shin = Vector3.Distance(rest[lower], rest[ankle]);
        var towards = target - hip.position;
        if (towards.sqrMagnitude < .000001f) return;
        var direction = towards.normalized;
        float reach = Mathf.Clamp(towards.magnitude, Mathf.Abs(thigh - shin) + .0001f, thigh + shin - .0001f);
        float along = (thigh * thigh + reach * reach - shin * shin) / (2 * reach);
        var pole = StablePole(direction, root.forward, root.up);
        var bend = direction * along + pole * Mathf.Sqrt(Mathf.Max(0, thigh * thigh - along * along));
        hip.rotation = Quaternion.FromToRotation(knee.position - hip.position, bend) * hip.rotation;
        knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, target - knee.position) * knee.rotation;
        foot.rotation = root.rotation;
    }

    private void DisposeFittedLayers()
    {
        DisposeConnectedBodies();
        HideDetachedTorchHand();
        for (int side = 0; side < 2; side++) DisposeDetachedTorchHand(side);
        if (anatomicalForearms != null) UObject.Destroy(anatomicalForearms.sharedMesh);
        foreach (var value in pieces.Values) UObject.Destroy(value.mesh);
        pieces.Clear();
        pieceMountData.Clear();
        sleeveOpenings.Clear();
        RemoveSleeveBand(0);
        RemoveSleeveBand(1);
        InvalidateMounts();
    }
}

public sealed partial class TrialRig
{
    private readonly bool[] returningHand = new bool[2];
    private readonly Quaternion[][] relaxedFingers = {new Quaternion[15], new Quaternion[15]};

    // The last solved joints are still children of the player's moving body.
    // Only the visual arm is allowed to rest. No controller/gear transform is written.
    public void RestFreeArm(int side, Quaternion[] lastFingers, float deltaTime)
    {
        var hand=data.hands[side];
        var wrist=bones[hand.wrist];
        if (!returningHand[side])
            System.Array.Copy(lastFingers,relaxedFingers[side],lastFingers.Length);
        returningHand[side]=true;
        float blend=1-Mathf.Exp(-4*Mathf.Clamp(deltaTime,0,.1f));
        var at=Vector3.Lerp(wrist.position,root.TransformPoint(rest[hand.wrist]),blend);
        var palm=Quaternion.Slerp(wrist.rotation,root.rotation,blend);
        var frame=palm*Quaternion.Inverse(MeshValues.Q(hand.freePalm));
        var fingers=relaxedFingers[side];
        for(int i=0;i<fingers.Length;i++) fingers[i]=Quaternion.Slerp(fingers[i],Quaternion.identity,blend);
        Pose(side,root,null,fingers,at,frame);
    }

    public void PoseTrackedArm(int side, Transform tracker, Transform prop, Quaternion[] fingers,
        Vector3? wristOverride, Quaternion? frameOverride,float deltaTime, bool nativeSeam, Vector3? nativePalmAlong)
    {
        if(!returningHand[side] || prop!=null || nativeSeam) {
            returningHand[side]=false;
            Pose(side,tracker,prop,fingers,wristOverride,frameOverride,nativeSeam,nativePalmAlong);
            return;
        }
        var hand=data.hands[side];
        var frame=frameOverride??tracker.rotation;
        var target=wristOverride??(tracker.position+frame*MeshValues.At(hand.freeW));
        var previous=bones[hand.wrist];
        var previousFrame=previous.rotation*Quaternion.Inverse(MeshValues.Q(hand.freePalm));
        float dt=Mathf.Clamp(deltaTime,0,.1f);
        float blend=1-Mathf.Exp(-18*dt);
        var smoothFingers=relaxedFingers[side];
        for(int k=0;k<smoothFingers.Length;k++)
            smoothFingers[k]=Quaternion.Slerp(smoothFingers[k],fingers[k],blend);
        if(Vector3.Distance(previous.position,target)<.004f && Quaternion.Angle(previousFrame,frame)<1.5f) {
            returningHand[side]=false;
            blend=1;
        }
        var step=Vector3.MoveTowards(previous.position,Vector3.Lerp(previous.position,target,blend),1.35f*dt);
        var rotation=Quaternion.RotateTowards(previousFrame,Quaternion.Slerp(previousFrame,frame,blend),330f*dt);
        Pose(side,tracker,null,smoothFingers,step,rotation);
    }
}

public sealed partial class TrialRig
{
    // A mount is a point on the outermost drawn triangle along an anatomical
    // ray. Retain the triangle and its skin weights across tracked frames.
    // Rebinding is limited to outfit changes or an intentional layout edit.
    public enum Mount { LeftChest, LeftForearm, RightChest, LeftHip, RightHip, Back, RightForearm, LeftThigh, RightThigh, Belt }

    private sealed class MountMesh
    {
        public string Name;
        public Vector3[] V;
        public int[] T;
        public BoneWeight[] Weights;
        public Matrix4x4[] Bind;
        public Bounds Bounds;
        public readonly Dictionary<int, MountMeshRay> Rays = new();
    }

    private readonly record struct MountMeshRay(Vector2 Offset, float Depth, int A, int B, int C,
        Vector3 Barycentric);

    private sealed class MountHit
    {
        public MountMesh Mesh;
        public int A, B, C, UpBone;
        public Vector3 Barycentric, Up;
        public float Sign;
        public Vector2 Offset;
        public string RequiredFabric;
    }

    private readonly Dictionary<int, MountHit> mountHits = new();
    private readonly List<MountMesh> mountMeshes = new();
    private bool mountsReady;

    private void InvalidateMounts()
    {
        mountsReady = false;
        mountHits.Clear();
        mountMeshes.Clear();
    }

    private void CacheMountMeshes()
    {
        if (mountsReady) return;
        void AddMesh(Mesh mesh) {
            if (mesh == null) return;
            if (!pieceMountData.TryGetValue(mesh, out var data))
            {
                data = new MountMesh {
                    Name = mesh.name, Bounds = mesh.bounds, V = mesh.vertices.ToArray(),
                    T = mesh.triangles.ToArray(), Weights = mesh.boneWeights.ToArray(),
                    Bind = mesh.bindposes.ToArray()
                };
                pieceMountData.Add(mesh, data);
            }
            mountMeshes.Add(data);
        }
        foreach (var piece in pieces.Values)
            if (piece.obj.activeSelf) AddMesh(piece.mesh);
        AddMesh(anatomicalForearms?.sharedMesh);
        mountsReady = true;
    }

    public static Vector2 LimitMountOffset(Mount mount, Vector2 offset)
    {
        Vector2 limit;
        switch (mount) {
            case Mount.RightForearm:
            case Mount.LeftForearm: limit = new Vector2(.037f, .070f); break;
            case Mount.LeftThigh:
            case Mount.RightThigh: limit = new Vector2(.063f,.135f); break;
            case Mount.Belt: limit = new Vector2(.145f,.068f); break;
            case Mount.Back: limit = new Vector2(.125f, .175f); break;
            case Mount.LeftHip:
            case Mount.RightHip: limit = new Vector2(.085f, .090f); break;
            default: limit = new Vector2(.080f, .120f); break;
        }
        return new Vector2(Mathf.Clamp(offset.x, -limit.x, limit.x), Mathf.Clamp(offset.y, -limit.y, limit.y));
    }

    private void MountRay(Mount mount, Vector2 offset, out Vector3 origin,
        out Vector3 outward, out Vector3 up, out int upBone, out float length)
    {
        int spine = Array.IndexOf(data.names, "Spine3_jnt");
        float width = (rest[4] - rest[1]).magnitude;
        upBone = spine;
        up = Vector3.up;
        length = .31f;
        if (mount == Mount.LeftForearm || mount == Mount.RightForearm) {
            int side=mount==Mount.LeftForearm?0:1;
            var hand = data.hands[side];
            upBone = 3+3*side;
            up = (rest[hand.wrist] - rest[upBone]).normalized;
            var across = rest[hand.digits[12]] - rest[hand.digits[3]];
            var along = (rest[hand.digits[3]] + rest[hand.digits[12]]) * .5f - rest[hand.wrist];
            outward = (side==0?1f:-1f)*Vector3.ProjectOnPlane(Vector3.Cross(across, along), up).normalized;
            float radius=Mathf.Clamp(Vector3.Distance(rest[upBone],rest[hand.wrist])*.19f,.042f,.065f);
            outward=Quaternion.AngleAxis(offset.x/radius*Mathf.Rad2Deg,up)*outward;
            origin=Vector3.Lerp(rest[upBone],rest[hand.wrist],.50f)+up*offset.y;
            length=.15f;
            return;
        } else if (mount==Mount.LeftThigh || mount==Mount.RightThigh) {
            int side=mount==Mount.LeftThigh?0:1;
            upBone=leg[side,0];
            up=(rest[upBone]-rest[leg[side,1]]).normalized;
            origin=Vector3.Lerp(rest[upBone],rest[leg[side,1]],.46f);
            outward=Vector3.ProjectOnPlane(new Vector3(side==0?-.55f:.55f,0,1),up).normalized;
            length=.19f;
        } else if (mount==Mount.Belt) {
            upBone=hips; origin=rest[hips]+Vector3.up*.035f;
            outward=Vector3.forward;
        } else if (mount == Mount.LeftHip || mount == Mount.RightHip) {
            float sign = mount == Mount.LeftHip ? -1 : 1;
            upBone = hips;
            origin = rest[hips] + Vector3.up * .012f;
            outward = new Vector3(sign, 0, -.15f).normalized;
        } else if (mount == Mount.Back) {
            origin = rest[spine] + new Vector3(.40f * width, -.035f, 0);
            outward = Vector3.back;
        } else {
            float sign = mount == Mount.LeftChest ? -1 : 1;
            origin = rest[spine] + new Vector3(sign * .64f * width, -.022f, 0);
            outward = Vector3.forward;
        }
        origin += Vector3.Cross(up, outward).normalized * offset.x + up * offset.y;
    }

    private static bool RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b,
        Vector3 c, out float distance, out Vector3 barycentric)
    {
        distance = 0;
        barycentric = Vector3.zero;
        var ab = b - a;
        var ac = c - a;
        var cross = Vector3.Cross(direction, ac);
        var determinant = Vector3.Dot(ab, cross);
        if (Mathf.Abs(determinant) < .00000001f) return false;
        var relative = origin - a;
        float u = Vector3.Dot(relative, cross) / determinant;
        if (u < 0 || u > 1) return false;
        var second = Vector3.Cross(relative, ab);
        float v = Vector3.Dot(direction, second) / determinant;
        if (v < 0 || u + v > 1) return false;
        distance = Vector3.Dot(ac, second) / determinant;
        barycentric = new Vector3(1-u-v, u, v);
        return distance >= 0;
    }

    private static MountMeshRay TraceMountMesh(MountMesh mesh, int channel, Vector2 offset,
        Vector3 origin, Vector3 outward, float length)
    {
        if (mesh.Rays.TryGetValue(channel, out var cached) && cached.Offset.Equals(offset))
            return cached;

        var result = new MountMeshRay(offset, 0, 0, 0, 0, Vector3.zero);
        if (mesh.Bounds.IntersectRay(new Ray(origin, outward)))
        {
            for (int i = 0; i < mesh.T.Length; i += 3)
            {
                int a = mesh.T[i], b = mesh.T[i + 1], c = mesh.T[i + 2];
                if (!RayTriangle(origin, outward, mesh.V[a], mesh.V[b], mesh.V[c],
                    out float depth, out var weights) || depth <= result.Depth || depth > length)
                    continue;
                result = new MountMeshRay(offset, depth, a, b, c, weights);
            }
        }

        // The ray and triangles are in the immutable rest mesh. Retain one
        // result per attachment channel, including misses, while this mesh
        // remains in the fitted-piece cache. Outfit changes still reselect
        // the outermost hit among the pieces being worn now.
        mesh.Rays[channel] = result;
        return result;
    }

    private MountHit FindMount(Mount mount, int channel, Vector2 offset, string requiredFabric)
    {
        MountRay(mount, offset, out var origin, out var outward, out var up, out int upBone, out float length);
        var hit = new MountHit { Offset = offset, Up = up, UpBone = upBone, RequiredFabric = requiredFabric };
        float farthest = 0;
        foreach (var mesh in mountMeshes) {
            if (requiredFabric != null && mesh.Name != requiredFabric) continue;
            var sample = TraceMountMesh(mesh, channel, offset, origin, outward, length);
            if (sample.Depth <= farthest) continue;
            farthest = sample.Depth;
            hit.Mesh = mesh;
            hit.A = sample.A;
            hit.B = sample.B;
            hit.C = sample.C;
            hit.Barycentric = sample.Barycentric;
            hit.Sign = Mathf.Sign(Vector3.Dot(Vector3.Cross(mesh.V[sample.B] - mesh.V[sample.A],
                mesh.V[sample.C] - mesh.V[sample.A]), outward));
        }
        return hit;
    }

    public bool TryForearmReturn(Mount mount, Vector2 from, Vector2 to, float t, int channel, out Vector3 point)
    {
        point = default;
        if (mount != Mount.LeftForearm && mount != Mount.RightForearm) return false;
        int side = mount == Mount.LeftForearm ? 0 : 1;
        var hand = data.hands[side];
        float radius = Mathf.Clamp(Vector3.Distance(rest[3+3*side],rest[hand.wrist])*.19f,.042f,.065f);
        var offset = new Vector2(TLDVR.Core.TrialSurfacePolicy.ForearmReturnOffset(
            from.x, to.x, 2f * Mathf.PI * radius, t), Mathf.Lerp(from.y, to.y, t));
        if (!TryFabric(mount, offset, out var surface, out var facing, out _, channel, null, aroundForearm: true))
            return false;
        point = surface + facing * Vector3.forward * .006f;
        return true;
    }

    private Vector3 MountVertex(MountMesh mesh, int vertex)
    {
        var point = mesh.V[vertex];
        var w = mesh.Weights[vertex];
        Vector3 At(int joint) => bones[joint].TransformPoint(mesh.Bind[joint].MultiplyPoint3x4(point));
        var position = w.weight0 * At(w.boneIndex0);
        if (w.weight1 > 0) position += w.weight1 * At(w.boneIndex1);
        if (w.weight2 > 0) position += w.weight2 * At(w.boneIndex2);
        if (w.weight3 > 0) position += w.weight3 * At(w.boneIndex3);
        return position;
    }

    public bool TryMount(Mount mount, Vector2 offset, out Vector3 point, out Quaternion orientation, out string fabric, int channel=0)
        => TryFabric(mount,offset,out point,out orientation,out fabric,channel,null);

    public bool TryFabric(Mount mount, Vector2 offset, out Vector3 point, out Quaternion orientation,
        out string fabric,int channel,string requiredFabric,bool aroundForearm=false)
    {
        point = Vector3.zero; orientation = Quaternion.identity; fabric = null;
        if (!TracksMounts || outfit < 0 || !float.IsFinite(offset.x) || !float.IsFinite(offset.y)) return false;
        if (!aroundForearm) offset = LimitMountOffset(mount, offset);
        CacheMountMeshes();
        int key=16*channel+(int)mount;
        if (!mountHits.TryGetValue(key, out var hit) || hit.RequiredFabric!=requiredFabric || (hit.Offset-offset).sqrMagnitude > .000004f) {
            hit = FindMount(mount, key, offset, requiredFabric);
            mountHits[key] = hit;
        }
        if (hit.Mesh == null) return false;
        var a = MountVertex(hit.Mesh, hit.A);
        var b = MountVertex(hit.Mesh, hit.B);
        var c = MountVertex(hit.Mesh, hit.C);
        var outward = hit.Sign * Vector3.Cross(b-a, c-a);
        var up = bones[hit.UpBone].TransformDirection(hit.Up);
        float length=outward.magnitude;
        if (length<.00000032f) return false;
        outward/=length;
        if (Vector3.Cross(up,outward).sqrMagnitude<.005f) return false;
        point = a + (b-a)*hit.Barycentric.y + (c-a)*hit.Barycentric.z;
        orientation = Quaternion.LookRotation(outward.normalized, up);
        fabric = hit.Mesh.Name;
        return true;
    }
}


public sealed partial class TrialRig
{
    private float liveEyeHeight;
    private bool liveFloorCalibrated;
    public void SetLiveEyeHeight(float height, bool floorCalibrated) { liveEyeHeight=height; liveFloorCalibrated=floorCalibrated; }
    private bool supportReady;
    private Vector3 supportCentre, lastNativeFloor, lastEyeFloor;
    private Quaternion previousSupportYaw;
    private Vector3 supportLean;
    private int supportSpace;
    private int leanSpine = -1, trackedNeck = -1;
    private float forwardReachWeight;
    private readonly Vector3[] bendingShoulderDisplacements = new Vector3[2];

    public void PlaceTrackedBody(Vector3 head, Vector3 forward, Vector3 player, int appSpace, float upright, bool seated=false)
    {
        ReachError=0;
        var floor=new Vector3(player.x,0,player.z);
        var eyes=new Vector3(head.x,0,head.z);
        var gaze=Vector3.ProjectOnPlane(forward,Vector3.up);
        var yaw=Quaternion.LookRotation(gaze.sqrMagnitude>.001f?gaze.normalized:root.forward,Vector3.up);
        // A seated player pivots over the hips with less room to lean away from a collar.
        float clearance=seated?.095f:liveEyeHeight>0&&!liveFloorCalibrated?.035f:0;
        var straight=eyes-yaw*new Vector3(eye.x,0,eye.z+clearance);
        var nativeMove=floor-lastNativeFloor;
        var previousSupport = supportCentre;
        var eyeTravel = eyes-lastEyeFloor;
        var rotating = supportReady && Quaternion.Angle(yaw, previousSupportYaw) > .05f;
        // The private camera pivot already removes turn-induced translation.
        // Use the measured eye travel for the support reset decision.
        if(!supportReady || nativeMove.sqrMagnitude>.45f*.45f || eyeTravel.sqrMagnitude>.45f*.45f || supportSpace!=appSpace) {
            supportCentre=straight;
            supportLean=Vector3.zero;
            gait = gaitStep = Vector3.zero;
            supportReady=true;
        } else {
            supportCentre+=nativeMove;
            var shift = straight - supportCentre;
            if (rotating)
            {
                // Carry the planted stance around the corrected eye position
                // when yaw changes. Never keep an accumulated lateral offset.
                var lean = yaw * (Quaternion.Inverse(previousSupportYaw) * supportLean);
                var restOffset = eyes - straight;
                var support = TLDVR.Core.TrialMotionPolicy.TurnSupport(
                    new System.Numerics.Vector2(eyes.x, eyes.z),
                    new System.Numerics.Vector2(restOffset.x, restOffset.z),
                    new System.Numerics.Vector2(lean.x, lean.z));
                supportCentre = new Vector3(support.X, 0, support.Y);
                shift = lean;
            }
            // A small head excursion is a standing lean. Larger physical
            // displacements carry the stance along with the walking player.
            var excess=shift-Vector3.ClampMagnitude(shift,.16f);
            supportCentre+=excess;
            // Repositioning the pose support during a lean is not a step.
            // Native player motion still moves the legs during crouched walking.
            gaitStep = rotating ? nativeMove : Vector3.Lerp(nativeMove, supportCentre - previousSupport, upright);
            if (!rotating)
                supportCentre = Vector3.LerpUnclamped(supportCentre, straight,
                    TLDVR.Core.PoseAgreement.StanceFollow(Time.unscaledDeltaTime, upright));
            supportLean=straight-supportCentre;
        }
        lastNativeFloor=floor;
        lastEyeFloor=eyes;
        previousSupportYaw=yaw;
        supportSpace=appSpace;
        root.SetPositionAndRotation(supportCentre+Vector3.up*player.y,yaw);
        if (leanSpine < 0)
        {
            leanSpine = System.Array.IndexOf(data.names, "Spine1_jnt");
            trackedNeck = System.Array.IndexOf(data.names, "Neck_jnt");
        }
        if(leanSpine>=0) {
            var lift=liveEyeHeight>0 ? Mathf.Clamp(liveEyeHeight-eye.y+(liveFloorCalibrated?0:.050f),-.04f,.12f) : 0;
            bones[leanSpine].localPosition=rest[leanSpine]-rest[data.parents[leanSpine]]+Vector3.up*lift;
        }
    }

    private void FitTrackedTorso(Vector3 head, float viewDown, float physicalDrop)
    {
        forwardReachWeight = 0f;
        bendingShoulderDisplacements[0] = bendingShoulderDisplacements[1] = Vector3.zero;
        if (leanSpine < 0 || trackedNeck < 0) return;

        var spine = bones[leanSpine];
        var lean = root.InverseTransformDirection(supportLean);
        var restEye = eye - rest[leanSpine];
        var ordinary = Quaternion.FromToRotation(Vector3.up,
            (Vector3.up * Mathf.Max(.35f, restEye.y) + lean).normalized);
        var eyeFromNeck = eye - rest[trackedNeck];
        float leanWeight = TLDVR.Core.PoseAgreement.SmoothRange(.025f, .13f, lean.z)
            * TLDVR.Core.PoseAgreement.SmoothRange(.32f, .76f, viewDown)
            * TLDVR.Core.PoseAgreement.SmoothRange(.20f, .48f, physicalDrop);
        forwardReachWeight = leanWeight;

        // Solve the neck height from the tracked eyes. Let the pelvis trail
        // the upper body during the bend so the neckline stays behind the
        // eyes. The following leg pass keeps the existing foot targets.
        var neutralNeck = ordinary * (rest[trackedNeck] - rest[leanSpine]);
        float neutralPitch = Mathf.Atan2(neutralNeck.z, neutralNeck.y);
        float length = Mathf.Max(.001f, new Vector2(neutralNeck.y, neutralNeck.z).magnitude);
        var spineOrigin = spine.position;
        var parentRotation = spine.parent.rotation;
        var neckAtRest = rest[trackedNeck] - rest[leanSpine];
        (Quaternion LocalRotation, Vector3 Back) Solve(Vector3 neckToEyes)
        {
            var neckGoal = head - root.TransformDirection(neckToEyes);
            float goalY = Vector3.Dot(neckGoal - spineOrigin, root.up);
            float targetPitch = Mathf.Acos(Mathf.Clamp(goalY / length, .12f, 1f));
            float flex = Mathf.Clamp(targetPitch - neutralPitch, 0f, 1.49f - neutralPitch) * leanWeight;
            var rotation = Quaternion.AngleAxis(flex * Mathf.Rad2Deg, Vector3.right) * ordinary;
            var fittedNeck = spineOrigin + parentRotation * (rotation * neckAtRest);
            float forwardError = Vector3.Dot(fittedNeck - neckGoal, root.forward);
            return (rotation, -Vector3.forward * (Mathf.Clamp(forwardError, 0f, .29f) * leanWeight));
        }

        // During a forward bend, the eyes sit farther forward of the base of
        // the neck. Keep that relation while measuring its effect on arm reach.
        var bendingOffset = Quaternion.AngleAxis(36f * leanWeight, Vector3.right) * eyeFromNeck;
        var fit = Solve(bendingOffset);
        if (leanWeight > .001f)
        {
            var uprightOffset = Solve(eyeFromNeck);
            var worldBack = bones[hips].parent.TransformVector(fit.Back - uprightOffset.Back);
            for (int side = 0; side < 2; ++side)
            {
                var shoulder = rest[2 + 3 * side] - rest[leanSpine];
                bendingShoulderDisplacements[side] = worldBack + parentRotation *
                    (fit.LocalRotation * shoulder - uprightOffset.LocalRotation * shoulder);
            }
        }
        spine.localRotation = fit.LocalRotation;
        bones[hips].localPosition += fit.Back;
        // If the pelvis reached its usual crouch depth first, allow the torso
        // to follow the remaining real head drop. Feet still use their world targets.
        float neckHigh = Vector3.Dot(bones[trackedNeck].position - head, root.up) + bendingOffset.y;
        float lower = Mathf.Clamp(neckHigh, 0f, .14f * leanWeight);
        bones[hips].localPosition -= Vector3.up * lower;
        FitShouldersToView(head);
    }
}
