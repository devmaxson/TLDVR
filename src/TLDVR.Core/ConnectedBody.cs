using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    internal readonly record struct NativeWrist(SkinnedMeshRenderer Renderer, Vector3 Joint, Vector3 Along,
        bool Bare, int OpenSubmesh, int[] OpenTriangles, int[] OriginalRim, int[] InteriorJoinRing,
        Transform LiveJoint = null, Transform LiveMiddle = null, int AnatomySubmesh = -1, string OriginalHandAsset = null,
        int StandaloneLiningSubmesh = -1, int[] OriginalAnatomyTriangles = null);

    private sealed class ConnectedBodyState
    {
        internal GameObject Object;
        internal SkinnedMeshRenderer Renderer;
        internal Mesh Mesh;
        internal Renderer[] Sources;
        internal SkinnedMeshRenderer[] Hands;
        internal int[] BodyRings, HandRings;
        internal Il2CppStructArray<Vector3> Positions, Normals;
        internal Dictionary<int, WristSurface.Sample>[] HandSamples;
        internal float[][] HandWeights;
        internal int[][] BodyEdges, HandEdges, ContinuationEdges;
        internal int[][] NativeCorrespondence;
        internal List<Material> WristMaterials;
        internal WristBend[] Bends;
#if WINTERMUTE
        internal Material HangarHand;
#endif
    }

    private readonly Dictionary<(int Skin, int Left, int Right, bool CoatInset), ConnectedBodyState> connectedBodies = new();
    private int connectedBuildSamples, connectedPoseSamples;
    private Mesh posedHandMesh;
    private readonly WristSkin.AtlasReads wristAtlases = new();
    private ConnectedBodyState connectedBody;
    internal SkinnedMeshRenderer EncounterRenderer=>connectedBody?.Renderer;
    internal IEnumerable<SkinnedMeshRenderer> EncounterSleeves()
    {
        foreach(var part in pieces.Values)
            if(part.obj && part.obj.activeInHierarchy && part.mesh &&
               (wardrobe.Draft?.IsUpperGarment(part.mesh.name)==true || sleeveOpenings.ContainsKey(part.mesh)))
                yield return part.obj.GetComponent<SkinnedMeshRenderer>();
    }
    private bool[] connectedSourceVisibility;

    internal void HideConnectedBody() => ReleaseConnectedBody();

    private (int Skin, int Left, int Right, bool CoatInset) ConnectedKey(
        SkinnedMeshRenderer skin, NativeWrist left, NativeWrist right)
    {
        // The articulated renderer's mesh has a generic name. Its native
        // asset still identifies the same glove as the legacy wrist renderer.
        static bool AstridBasicGloves(NativeWrist wrist) =>
            wrist.OriginalHandAsset?.EndsWith("/FPH_BasicGloves_F.prefab", StringComparison.OrdinalIgnoreCase) == true
            || wrist.Renderer.sharedMesh.name.Contains("-BasicGloves_F", StringComparison.Ordinal);
        bool inset = greenCoatWorn && wardrobe.Actor.actor == "Astrid" && !left.Bare && !right.Bare
            && AstridBasicGloves(left) && AstridBasicGloves(right);
        return (skin.GetInstanceID(), left.Renderer.GetInstanceID(), right.Renderer.GetInstanceID(), inset);
    }

    internal bool PoseConnectedBody(NativeWrist left, NativeWrist right)
    {
        var skin = anatomicalForearms;
        if (skin?.sharedMesh == null || left.Renderer?.sharedMesh == null || right.Renderer?.sharedMesh == null)
            return false;
        var key = ConnectedKey(skin, left, right);
        if (!connectedBodies.TryGetValue(key, out var result))
        {
            if (connectedBodies.Count >= 6)
            {
                ReleaseConnectedBody();
                DisposeConnectedBodies();
            }
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try { result = BuildConnectedBody(skin, new[] { left, right }, key.CoatInset); }
            catch (Exception error) { Debug.LogWarning("FB179 connected wrists: " + error); }
            connectedBodies.Add(key, result);
            if (connectedBuildSamples++ < 16)
            {
                var elapsed = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                    / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"FB192 joint mesh frame={Time.frameCount} source=anatomical "
                    + $"bare={left.Bare} ok={result != null} ms={elapsed:F2}");
            }
        }
        if (result == null || result.Renderer == null)
        {
            ReleaseConnectedBody();
            return false;
        }

        try { UpdateConnectedHands(result); }
        catch (Exception error)
        {
            Debug.LogWarning("FB195 joint pose: " + error);
            ReleaseConnectedBody();
            connectedBodies[key] = null;
            DisposeConnectedBody(result);
            return false;
        }

        if (!ReferenceEquals(result, connectedBody))
        {
            ReleaseConnectedBody();
            connectedBody = result;
            connectedSourceVisibility = Array.ConvertAll(result.Sources, source => source.forceRenderingOff);
            result.Object.SetActive(true);
        }
        foreach (var source in result.Sources)
            if (!source.forceRenderingOff) source.forceRenderingOff = true;
        foreach (var bend in result.Bends) bend?.Pose();
        return true;
    }

    // Build the opposite hand appearance during initial fitting. The cached
    // renderer stays inactive until the native game equips that exact pair.
    internal void PrepareConnectedBody(NativeWrist left, NativeWrist right)
    {
        var key = ConnectedKey(anatomicalForearms, left, right);
        if (connectedBodies.ContainsKey(key) || connectedBodies.Count >= 6) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var state = BuildConnectedBody(anatomicalForearms, new[] { left, right }, key.CoatInset);
        if (state == null) return;
        connectedBodies.Add(key, state);
        Debug.Log($"FB199 preloaded anatomical wrists frame={Time.frameCount} bare={left.Bare} ms={clock.Elapsed.TotalMilliseconds:F2}");
    }

    private void UpdateConnectedHands(ConnectedBodyState result)
    {
        bool changed = false;
        long started = 0;
        var positions = result.Positions.AsSpan();
        var normals = result.Normals.AsSpan();
        for (int side = 0; side < 2; side++)
        {
            var source = result.Hands[side];
            var weights = result.HandWeights[side];
            bool refresh = false;
            for (int index = 0; index < weights.Length; index++)
            {
                float weight = source.GetBlendShapeWeight(index);
                if (weight == weights[index]) continue;
                weights[index] = weight;
                refresh = true;
            }
            if (!refresh) continue;
            if (!changed) started = System.Diagnostics.Stopwatch.GetTimestamp();
            changed = true;
            if (posedHandMesh == null)
            {
                posedHandMesh = new Mesh { name = "Full Body native finger pose samples" };
                posedHandMesh.MarkDynamic();
            }
            // The source has one identity-bound bone at the renderer. Baking
            // samples the native finger pose in controller-local coordinates.
            source.BakeMesh(posedHandMesh, false);
            var inputPositions = posedHandMesh.vertices;
            var inputNormals = posedHandMesh.normals;
            var points = inputPositions.AsSpan();
            var directions = inputNormals.AsSpan();
            foreach (var (index, sample) in result.HandSamples[side])
            {
                positions[index] = sample.Read(points);
                if (directions.Length == points.Length)
                    normals[index] = sample.Read(directions).normalized;
            }
            GC.KeepAlive(inputPositions);
            GC.KeepAlive(inputNormals);
        }
        if (!changed) return;
        result.Mesh.vertices = result.Positions;
        result.Mesh.normals = result.Normals;
        if (connectedPoseSamples++ < 18)
        {
            double elapsed = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                / System.Diagnostics.Stopwatch.Frequency;
            Debug.Log($"FB195 joint pose frame={Time.frameCount} ms={elapsed:F2}");
        }
    }

    private void ReleaseConnectedBody()
    {
        if (connectedBody == null) return;
        for (int i = 0; i < connectedBody.Sources.Length; i++)
        {
            var source = connectedBody.Sources[i];
            if (source != null) source.forceRenderingOff = connectedSourceVisibility[i];
        }
        if (connectedBody.Object != null) connectedBody.Object.SetActive(false);
        connectedBody = null;
        connectedSourceVisibility = null;
    }

    private void DisposeConnectedBodies()
    {
        ReleaseConnectedBody();
        foreach (var body in connectedBodies.Values)
            if (body != null) DisposeConnectedBody(body);
        connectedBodies.Clear();
        if (posedHandMesh != null) UnityEngine.Object.Destroy(posedHandMesh);
        posedHandMesh = null;
    }

    private static void DisposeConnectedBody(ConnectedBodyState body)
    {
        if (body.Object != null) UnityEngine.Object.Destroy(body.Object);
        if (body.Mesh != null) UnityEngine.Object.Destroy(body.Mesh);
        foreach (var material in body.WristMaterials) DestroyWristMaterial(material);
#if WINTERMUTE
        if (body.HangarHand) UnityEngine.Object.Destroy(body.HangarHand);
#endif
    }

#if WINTERMUTE
    // 2.25, Will's bare hands at the card table. The FPH skin normally
    // receives the weapon camera's custom light. Here it shares a renderer
    // with the lit wrist and sleeve. Match them without changing the owner
    // of either texture or touching the wounded variant.
    private static Material HangarLighting(List<Material> parts, NativeWrist[] wrists)
    {
        Material local = null;
        try
        {
            if (wrists.Length != 2 || !wrists[0].Bare || !wrists[1].Bare ||
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name is not ("Hangar" or "Hangar_STORY")) return null;
            var hand = parts.FirstOrDefault(m => m && m.name == "CHA_FP_Hands_Will");
            if (!hand || hand.shader?.name != "Shader Forge/TLD_StandardSkinned") return null;
            var map = hand.mainTexture;
            if (!map || map.name != "HMM_FP_Hands_Will" || map.width != 2048 || map.height != 2048) return null;
            var shader = Shader.Find("Standard");
            if (!shader || !shader.isSupported) return null;
            local = new Material(shader);
            local.name = "TLDVR Hangar Will";
            local.mainTexture = map;
            local.SetFloat("_Glossiness", .17f);
            var positions = Enumerable.Range(0,parts.Count).Where(i => parts[i] == hand).ToArray();
            foreach (var i in positions) parts[i] = local;
            return local;
        }
        catch
        {
            if (local) UnityEngine.Object.Destroy(local);
            return null;
        }
    }
#endif

    private static void DestroyWristMaterial(Material material)
    {
        UnityEngine.Object.Destroy(material.mainTexture);
        UnityEngine.Object.Destroy(material);
    }

    private WristSurface.Cut CutForearms(WristSurface source, bool innerGloveJoin)
    {
        Func<Vector3, float> Plane(int side, float cut)
        {
            var wrist = rest[data.hands[side].wrist];
            var axis = RestAxis(side);
            float sign = Mathf.Sign(wrist.x);
            return p => p.x * sign < wrist.x * sign - .16f
                ? .10f : cut - Vector3.Dot(p - wrist, axis) + .000019f;
        }
        float[] cuts = innerGloveJoin ? new[] { -.050f, -.063f, -.077f, -.092f, -.105f }
                                      : new[] { -.033f, -.043f, -.050f, -.063f, -.077f, -.092f, -.105f };
        foreach (float cut in cuts)
        {
            var segment = source.Slice(Plane(0, cut), Plane(1, cut));
            if (segment != null) return segment;
        }
        return null;
    }

    private static (WristSurface.Cut Cut, int GloveSkin, bool InnerGloveJoin) CutNativeWrist(
        WristSurface native, NativeWrist wrist)
    {
        bool driving = wrist.OriginalHandAsset?.Contains("/FPH_BasicGloves_",StringComparison.OrdinalIgnoreCase)==true
            || native.Materials.Any(material => material != null
            && material.name.Contains("Driving_Gloves", StringComparison.OrdinalIgnoreCase));
        // The small closed leather loops of driving gloves can be closer
        // to the joint than the true cuff. Check the physical cross-section,
        // including on mirrored gloves whose interior ring has only 8 points.
        float Width(WristSurface.Cut c)
        {
            var points=c.Rings[0].Select(i=>c.Vertices[i].Read(native.Positions)).ToArray();
            float span=0;
            for(int i=0;i<points.Length;i++)for(int j=0;j<i;j++)
                span=Mathf.Max(span,(points[i]-points[j]).sqrMagnitude);
            return Mathf.Sqrt(span);
        }
        if (driving && wrist.OriginalRim is { Length: >= 6 })
        {
            int skin = wrist.AnatomySubmesh;
            if (skin >= 0 && native.Materials[skin].name.Contains("BareHands", StringComparison.OrdinalIgnoreCase))
            {
                foreach (float cut in new[] { .010f, .017f, .023f, .030f })
                {
                    var skinCut = native.Slice(skin, p => Vector3.Dot(p - wrist.Joint, wrist.Along) - cut + .000019f);
                    // A slice through the palm may close on a small skin
                    // island inside the glove instead of its actual cuff.
                    // In that case use the authored opening and lining below.
                    if (skinCut != null && Width(skinCut) is >=.053f and <=.122f)
                        return (skinCut, skin, false);
                }
            }

            // Some variants have multiple intersecting open skin panels.
            // Their proximal opening is qualified for a back cap, but a
            // swept ring there folds back over a separate worn sleeve.
            var whole = native.Whole();
            foreach(var ring in new[]{wrist.InteriorJoinRing,wrist.OriginalRim})
            {
                if(ring==null || ring.Length<6)continue;
                var opening=new WristSurface.Cut(whole.Vertices,whole.Faces,new[]{ring});
                if(Width(opening) is >=.053f and <=.122f)return (opening,-1,true);
            }
        }
        // The fleece mitten has a separate rolled hem. Joining through that hem
        // leaves two visible lips when the fitted sleeve bends. Use the first
        // continuous cross-section on the palm side for the glove only.
        bool fleece = !wrist.Bare && wrist.OriginalHandAsset?.Contains("/FPH_FleeceMittens_",StringComparison.OrdinalIgnoreCase)==true;
        var cuts = wrist.Bare ? new[] { .014f, .020f, .027f, .004f, -.010f }
            : fleece ? new[] { .009f, .013f, .018f, .005f, -.006f, -.014f, .026f, .034f }
            : new[] { -.014f, -.006f, .004f, .011f, .019f, .026f, .034f };
        foreach (float cut in cuts)
        {
            var result = native.Slice(p => Vector3.Dot(p - wrist.Joint, wrist.Along) - cut + .000019f);
            if (result != null && (!driving || Width(result) is >=.053f and <=.122f)) return (result, -1, false);
        }
        throw new InvalidOperationException("No closed native hand contour " + native.Mesh.name);
    }

    private ConnectedBodyState BuildConnectedBody(SkinnedMeshRenderer skin, NativeWrist[] wrists, bool coatInset)
    {
        long topologyStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        var body = new WristSurface(skin, skin.sharedMesh);
        var nativeSurfaces = wrists.Select(w => new WristSurface(w.Renderer, w.Renderer.sharedMesh,
            w.OpenSubmesh, w.OpenTriangles, w.StandaloneLiningSubmesh, w.AnatomySubmesh, w.OriginalAnatomyTriangles)).ToArray();
        var handCuts = wrists.Select((w, index) => CutNativeWrist(nativeSurfaces[index], w)).ToArray();
        var skinCut = CutForearms(body, handCuts.Any(join => join.InnerGloveJoin));
        if (skinCut == null) throw new InvalidOperationException("No closed anatomical forearm contours");
        // An authored grip already has its own moving finger bones. Keep their original
        // weights and bind poses when the same hand is drawn as part of the joined mesh.
        var palettes = wrists.Select(w => w.LiveJoint == null ? Array.Empty<Transform>() : w.Renderer.bones.ToArray()).ToArray();
        var handBinds = wrists.Select(w => w.LiveJoint == null ? Array.Empty<Matrix4x4>() : w.Renderer.sharedMesh.bindposes.ToArray()).ToArray();
        var offsets = new[] { bones.Length + 2, bones.Length + 2 + palettes[0].Length };
        int extraBones = palettes[0].Length + palettes[1].Length;

        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var uv = new List<Vector2>();
        var skinning = new List<BoneWeight>();
        var faces = new List<List<int>>();
        var materials = new List<Material>();
        var createCharts = new List<(int Submesh, Func<WristSkin.AtlasReads, Material> Make)>();
        var wristMaterials = new List<Material>();
#if WINTERMUTE
        Material hangarHand = null;
#endif
        var sources = new List<Renderer> { skin };
        var handSamples = new Dictionary<int, WristSurface.Sample>[2];
        var sourceRanges = new (int Start, int Count)[2];
        var handEdges = new int[2][];
        var bodyEdges = new int[2][];
        var correspondence = new int[2][];
        var bends = new WristBend[2];
        int bendBones = 0;
        var arm = body;
        var armCut = skinCut;
        const int armStart = 0;

        int AppendVertex(WristSurface surface, WristSurface.Sample sample, int controller)
        {
            int index = positions.Count;
            positions.Add(sample.Read(surface.Positions));
            normals.Add(sample.Read(surface.Normals));
            tangents.Add(surface.Tangents.Length == surface.Positions.Length
                ? sample.Read(surface.Tangents) : new Vector4(0, 0, 0, 1));
            uv.Add(sample.Read(surface.UV));
            if (controller < 0) skinning.Add(surface.Skin(sample));
            else if (palettes[controller].Length == 0) {
                skinning.Add(new BoneWeight { boneIndex0 = bones.Length + controller, weight0 = 1f });
                handSamples[controller].Add(index,sample);
            }
            else {
                var weight = surface.Skin(sample);
                int offset = offsets[controller];
                weight.boneIndex0 += offset; weight.boneIndex1 += offset;
                weight.boneIndex2 += offset; weight.boneIndex3 += offset;
                skinning.Add(weight);
            }
            return index;
        }
        (int Start, int Submesh) AppendPiece(WristSurface surface, WristSurface.Cut cut, int controller = -1)
        {
            int start = positions.Count, submesh = faces.Count;
            foreach (var sample in cut.Vertices) AppendVertex(surface, sample, controller);
            for (int i = 0; i < cut.Faces.Length; i++)
            {
                faces.Add(cut.Faces[i].Select(index => index + start).ToList());
                materials.Add(surface.Materials[i]);
            }
            return (start, submesh);
        }

        void AppendDrivingGloveLining(WristSurface native, NativeWrist wrist, int handStart, int handSection, int side)
        {
            int closure = wrist.OpenSubmesh;
            int centre = native.Positions.Length - 1;
            var cap = new List<int>();
            var closed = wrist.Renderer.sharedMesh.GetTriangles(closure).AsSpan();
            for (int i = 0; i + 2 < closed.Length; i += 3)
            {
                if (closed[i] != centre && closed[i+1] != centre && closed[i+2] != centre) continue;
                cap.Add(closed[i]);
                cap.Add(closed[i+1]);
                cap.Add(closed[i+2]);
            }
            if (cap.Count == 0) return;

            int leather = Array.FindIndex(native.Materials, material => material != null
                && material.name.Contains("Driving_Gloves", StringComparison.OrdinalIgnoreCase));
            if (leather < 0 || leather >= native.Triangles.Length || native.Triangles[leather].Length < 3)
            {
                faces[handSection + closure].AddRange(cap.Select(index => handStart + index));
                return;
            }

            // Only the artificial closure visible inside the worn glove
            // uses leather. Leave the anatomical join and genuine skin faces alone.
            var origin = native.Positions[centre];
            var surface = native.Triangles[leather];
            int closest = 0;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i + 2 < surface.Length; i += 3)
            {
                var point = (native.Positions[surface[i]] + native.Positions[surface[i+1]]
                    + native.Positions[surface[i+2]]) / 3f;
                float distance = (point - origin).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                closest = i;
            }
            var axis = wrist.Along.normalized;
            var across = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var up = Vector3.Cross(axis, across);
            var u = native.UV[surface[closest]];
            var v = native.UV[surface[closest+1]];
            var w = native.UV[surface[closest+2]];
            var remapped = new Dictionary<int, int>();
            var lining = new List<int>(cap.Count);
            foreach (int i in cap)
            {
                if (!remapped.TryGetValue(i, out int index))
                {
                    index = AppendVertex(native, new WristSurface.Sample(i, i, 0f), side);
                    remapped.Add(i, index);
                    var radial = native.Positions[i] - origin;
                    float x = 1f / 3f + .18f * Mathf.Clamp(Vector3.Dot(radial, across) / .025f, -1f, 1f);
                    float y = 1f / 3f + .14f * Mathf.Clamp(Vector3.Dot(radial, up) / .025f, -1f, 1f);
                    uv[index] = (1f - x - y) * u + x * v + y * w;
                }
                lining.Add(index);
            }
            faces.Add(lining);
            materials.Add(native.Materials[leather]);
        }

        AppendPiece(body, skinCut);
        for (int side = 0; side < 2; side++)
        {
            var wrist = wrists[side];
            var native = nativeSurfaces[side];
            var (handCut, gloveSkin, innerGloveJoin) = handCuts[side];
            // Fleece has its own dark ribbed hem. Continue those fibres to
            // the sleeve instead of projecting the arm texture onto the join.
            bool fleeceCuff = wrist.OriginalHandAsset?.Contains("/FPH_FleeceMittens_",StringComparison.OrdinalIgnoreCase)==true;
            bool clothCuff = !wrist.Bare && gloveSkin < 0 && !innerGloveJoin && !fleeceCuff;

            handSamples[side] = new Dictionary<int, WristSurface.Sample>();
            var (handStart, handSection) = AppendPiece(native, handCut, side);
            if (innerGloveJoin && wrist.OpenSubmesh >= 0 && wrist.OpenTriangles != null)
                AppendDrivingGloveLining(native, wrist, handStart, handSection, side);
            sourceRanges[side] = (handStart, native.Positions.Length);
            var proximal = armCut.Rings[side].Select(index => index + armStart).ToArray();
            var distal = handCut.Rings[0].Select(index => index + handStart).ToArray();
            bodyEdges[side] = proximal;
            handEdges[side] = distal;
            sources.Add(wrist.Renderer);
            var toWorld = wrist.LiveJoint ?? wrist.Renderer.transform;
            var bind = arm.Mesh.bindposes.AsSpan().ToArray();
            Vector3 ArmSample(int i, bool normal)
            {
                var w = skinning[i];
                var p = normal ? normals[i] : positions[i];
                Vector3 At(int joint, float value)
                {
                    if (value <= 0f) return Vector3.zero;
                    return (normal ? bones[joint].TransformDirection(bind[joint].MultiplyVector(p))
                        : bones[joint].TransformPoint(bind[joint].MultiplyPoint3x4(p))) * value;
                }
                return At(w.boneIndex0, w.weight0) + At(w.boneIndex1, w.weight1)
                    + At(w.boneIndex2, w.weight2) + At(w.boneIndex3, w.weight3);
            }
            Vector3 WorldArm(int i) => ArmSample(i, false);
            var pRing = Array.ConvertAll(proximal, WorldArm);
            Vector3 HandSample(int i, bool normal)
            {
                var point = normal ? normals[i] : positions[i];
                if (wrist.LiveJoint == null) return normal ? toWorld.TransformDirection(point) : toWorld.TransformPoint(point);
                var weight = skinning[i];
                Vector3 At(int index, float value)
                {
                    if (value <= 0f) return Vector3.zero;
                    index -= offsets[side];
                    var joint = palettes[side][index];
                    var bindPose = handBinds[side][index];
                    return value * (normal ? joint.TransformVector(bindPose.MultiplyVector(point))
                        : joint.TransformPoint(bindPose.MultiplyPoint3x4(point)));
                }
                return At(weight.boneIndex0,weight.weight0) + At(weight.boneIndex1,weight.weight1)
                    + At(weight.boneIndex2,weight.weight2) + At(weight.boneIndex3,weight.weight3);
            }
            var hRing = Array.ConvertAll(distal, i => HandSample(i,false));
            var pCentre = pRing.Aggregate(Vector3.zero, (a,b) => a+b) / pRing.Length;
            var hCentre = hRing.Aggregate(Vector3.zero, (a,b) => a+b) / hRing.Length;
            var handAxis = wrist.LiveJoint == null ? toWorld.TransformDirection(wrist.Along).normalized
                : (wrist.LiveMiddle.position - wrist.LiveJoint.position).normalized;
            var restAxis = RestAxis(side);
            var bindCentre = proximal.Aggregate(Vector3.zero, (sum, index) => sum + positions[index]) / proximal.Length;
            float station = Vector3.Dot(bindCentre - rest[data.hands[side].wrist], restAxis);
            int guide = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(BendStart, BendEnd, station) * (GuideCount - 1)),
                0, GuideCount - 1);
            var armGuide = bones[Guide(side, guide)];
            var armAxis = armGuide.TransformDirection(restAxis).normalized;
            // Compare contours in the forearm plane, including when the
            // first fitting frame catches a wrist already bent sharply.
            var transport = Quaternion.FromToRotation(handAxis, armAxis);
            int[] ordered = MatchWristRings(pRing,
                Array.ConvertAll(hRing, point => hCentre + transport * (point - hCentre)));
            var orderedPoints = Array.ConvertAll(ordered, i => hRing[i]);
            var pLength = Perimeter(pRing);
            var hLength = Perimeter(orderedPoints);
            Material cuffLining = null;
            var cuffA = Vector2.zero;
            var cuffB = Vector2.zero;
            var cuffC = Vector2.zero;
            if (!wrist.Bare && (coatInset || wrist.OriginalHandAsset?.Contains("/FPH_BasicGloves_",StringComparison.OrdinalIgnoreCase)==true))
            {
                // Where the approved coat stops short at an oblique wrist
                // angle, the synthesized bridge is the inside of the glove.
                // Sample its actual nearest leather triangle. Keep both seam
                // contours and the admitted clearance geometry intact.
                int leather = Array.FindIndex(native.Materials, material => material != null
                    && material.name.Contains("Driving_Gloves", StringComparison.OrdinalIgnoreCase));
                if (leather >= 0 && leather < native.Triangles.Length)
                {
                    var centre = wrist.Renderer.transform.InverseTransformPoint(hCentre);
                    var triangles = native.Triangles[leather];
                    float nearest = float.PositiveInfinity;
                    for (int i = 0; i + 2 < triangles.Length; i += 3)
                    {
                        int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                        float distance = ((native.Positions[a] + native.Positions[b] + native.Positions[c]) / 3f - centre).sqrMagnitude;
                        if (distance >= nearest) continue;
                        nearest = distance;
                        cuffA = native.UV[a];
                        cuffB = native.UV[b];
                        cuffC = native.UV[c];
                    }
                    if (float.IsFinite(nearest)) cuffLining = native.Materials[leather];
                }
            }
            bool fleeceLining=false;
            if(fleeceCuff && !wrist.Bare){
                var rib=native.Materials.FirstOrDefault(m=>m && m.mainTexture &&
                    m.mainTexture.name.Equals("CLTH_GLV_Fleece_mitts",StringComparison.OrdinalIgnoreCase));
                if(rib){cuffLining=rib;fleeceLining=true;}
            }
            Vector2 BridgeUV(float around, float along)
            {
                if(fleeceLining){
                    // Local coordinates on the original fleece atlas. Mirror
                    // each section so the join is continuous at the UV seam.
                    float t=Mathf.PingPong(around*6,1);
                    return new Vector2((170f+t*8+Mathf.Clamp01(along)*10-5)/196f,(166f-t*20)/196f);
                }
                if (cuffLining == null) return WristSkin.Chart(around, along, clothCuff);
                float angle = 2f * Mathf.PI * around;
                float b = 1f / 3f + .11f * Mathf.Cos(angle);
                float c = 1f / 3f + .10f * Mathf.Sin(angle) + .09f * (along - .5f);
                return (1f - b - c) * cuffA + b * cuffB + c * cuffC;
            }
            int[] chartArm;
            int surfaceGroup;
            {
                int[] armRim = armCut.Rings[side];
                int[] handRim = Array.ConvertAll(ordered, i => handCut.Rings[0][i]);
                surfaceGroup = faces.Count;
                faces.Add(new List<int>());
                materials.Add(cuffLining);
                float length = WristSkin.Span(pRing, orderedPoints);
                if (cuffLining == null)
                {
                    var armUV = WristSkin.Rim(arm, armCut, armRim);
                    bool nativeSkin = wrist.Bare || gloveSkin >= 0;
                    bool sampleHand = !fleeceCuff && (nativeSkin || clothCuff);
                    var handUV = sampleHand ? WristSkin.Rim(native, handCut, handRim,
                        clothCuff ? -1 : Math.Max(0, gloveSkin)) : armUV;
                    int skinMaterial = Math.Max(0, gloveSkin);
                    bool astrid = wardrobe.Actor.actor == "Astrid";
                    float circumference = 0f;
                    for (int i = 0; i < pRing.Length; i++)
                        circumference += Vector3.Distance(pRing[i], pRing[(i+1) % pRing.Length]);
                    createCharts.Add((surfaceGroup, reads => WristSkin.Make(reads, arm.Materials[0],
                        sampleHand ? native.Materials[skinMaterial] : arm.Materials[0], armUV, handUV,
                        pLength, sampleHand ? hLength : pLength, length, circumference, nativeSkin || fleeceCuff, astrid, clothCuff ? native.Materials : null)));
                }
                chartArm = new int[proximal.Length + 1];
                for (int j = 0; j <= proximal.Length; j++)
                {
                    chartArm[j] = AppendVertex(arm, armCut.Vertices[armRim[j % proximal.Length]], -1);
                    uv[chartArm[j]] = BridgeUV(pLength[j], 0f);
                }
            }
            var tip = new int[ordered.Length];
            for (int j = 0; j < tip.Length; j++)
            {
                int source = handCut.Rings[0][ordered[j]];
                tip[j] = AppendVertex(native, handCut.Vertices[source], side);
                uv[tip[j]] = BridgeUV(hLength[j], 1f);
            }
            int wrapTip = AppendVertex(native, handCut.Vertices[handCut.Rings[0][ordered[0]]], side);
            uv[wrapTip] = BridgeUV(1f, 1f);
            correspondence[side] = tip;
            var submesh = faces[surfaceGroup];
            {
                var armFrame = Quaternion.LookRotation(armAxis, Vector3.ProjectOnPlane(pRing[0] - pCentre, armAxis));
                var handFrame = Quaternion.LookRotation(handAxis, Vector3.ProjectOnPlane(orderedPoints[0] - hCentre, handAxis));
                bends[side] = new WristBend(armGuide, toWorld, pCentre, hCentre, armFrame, handFrame);
                var armProfile = Array.ConvertAll(pRing, p => Quaternion.Inverse(armFrame) * (p - pCentre));
                var handProfile = Array.ConvertAll(orderedPoints, p => Quaternion.Inverse(handFrame) * (p - hCentre));
                var armNormals = Array.ConvertAll(proximal, i => Quaternion.Inverse(armFrame) * ArmSample(i, true).normalized);
                var handNormals = Array.ConvertAll(ordered, i =>
                    Quaternion.Inverse(handFrame) * HandSample(distal[i],true).normalized);
                const int samples = 32;
                float[] stations = Enumerable.Range(0, samples + 1).Select(i => (float)i / samples).ToArray();
                int[] previous = chartArm;
                float[] previousDistances = pLength;
                foreach (float t in WristBend.Stations)
                {
                    int joint = bones.Length + 2 + extraBones + bendBones++;
                    var ring = new int[samples + 1];
                    for (int i = 0; i <= samples; i++)
                    {
                        float around = stations[i];
                        float u = i == samples ? 0f : around;
                        var point = Vector3.Lerp(RingAt(armProfile, pLength, u), RingAt(handProfile, hLength, u), t);
                        if (coatInset)
                        {
                            // Astrid's green coat intersects these two synthetic rings.
                            // The connected native wrist edges and coat lining stay fixed.
                            point *= 1f - .49f * Mathf.Sin(Mathf.PI * t);
                        }
                        else if (clothCuff) point *= 1f - .16f * Mathf.Sin(Mathf.PI * t);
                        point.z = 0f;
                        ring[i] = positions.Count;
                        positions.Add(point);
                        var normal = Vector3.Lerp(RingAt(armNormals, pLength, u), RingAt(handNormals, hLength, u), t);
                        normals.Add(normal.normalized);
                        tangents.Add(new Vector4(0f, 0f, 1f, 1f));
                        uv.Add(BridgeUV(around, t));
                        skinning.Add(new BoneWeight { boneIndex0 = joint, weight0 = 1f });
                    }
                    JoinWristRows(submesh, previous, ring, previousDistances, stations);
                    previous = ring;
                    previousDistances = stations;
                }
                JoinWristRows(submesh, previous, tip.Append(wrapTip).ToArray(), previousDistances, hLength);
                if(cuffLining && !fleeceLining && wrist.OriginalHandAsset?.Contains("/FPH_BasicGloves_",StringComparison.OrdinalIgnoreCase)==true)
                {
                    // The interior of a bent cuff is visible from the palm.
                    // Give this synthetic strip a reverse face, on the same bones.
                    int end=submesh.Count;
                    for(int i=0;i<end;i+=3){
                        submesh.Add(submesh[i+2]);submesh.Add(submesh[i+1]);submesh.Add(submesh[i]);
                    }
                    // The standalone lining section is removed when joining the wrist.
                    // Continue the sampled leather up to the glove mouth on the
                    // joined hand too. Duplicate UVs only, never move the rig.
                    int skinIndex=wrist.AnatomySubmesh;
                    if(skinIndex>=0 && skinIndex<handCut.Faces.Length){
                        var shell=faces[handSection+skinIndex];
                        var remaining=new List<int>(shell.Count);
                        var liner=new Dictionary<int,int>();
                        int Lip(int vertex){
                            if(liner.TryGetValue(vertex,out int ix))return ix;
                            var sample=handCut.Vertices[vertex-handStart];
                            ix=AppendVertex(native,sample,side);
                            var radial=sample.Read(native.Positions)-wrist.Joint;
                            uv[ix]=BridgeUV(Mathf.Repeat(radial.x*9,1),.5f);
                            liner[vertex]=ix;
                            return ix;
                        }
                        float Along(int ix)=>Vector3.Dot(handCut.Vertices[ix-handStart].Read(native.Positions)-wrist.Joint,wrist.Along);
                        for(int i=0;i<shell.Count;i+=3){
                            int a=shell[i],b=shell[i+1],c=shell[i+2];
                            if((Along(a)+Along(b)+Along(c))/3f<.032f){
                                int x=Lip(a),y=Lip(b),z=Lip(c);
                                submesh.AddRange(new[]{x,y,z,z,y,x});
                            }else remaining.AddRange(new[]{a,b,c});
                        }
                        faces[handSection+skinIndex]=remaining;
                    }
                }
            }
        }

        var mesh = new Mesh { name = wardrobe.Actor.actor + " Connected body and native hands",
            indexFormat = positions.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        GameObject obj = null;
        try
        {
            long surfaceStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (var chart in createCharts)
            {
                var material = chart.Make(wristAtlases);
                wristMaterials.Add(material);
                materials[chart.Submesh] = material;
            }
            long uploadStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            mesh.MarkDynamic();
            Il2CppStructArray<Vector3> posedPositions = positions.ToArray();
            Il2CppStructArray<Vector3> posedNormals = normals.ToArray();
            mesh.vertices = posedPositions;
            mesh.normals = posedNormals;
            mesh.tangents = tangents.ToArray();
            mesh.uv = uv.ToArray();
            mesh.boneWeights = skinning.ToArray();
            mesh.bindposes = skin.sharedMesh.bindposes.AsSpan().ToArray()
                .Concat(Enumerable.Repeat(Matrix4x4.identity, 2)).Concat(handBinds[0]).Concat(handBinds[1])
                .Concat(Enumerable.Repeat(Matrix4x4.identity,bendBones)).ToArray();
            mesh.subMeshCount = faces.Count;
            for (int i = 0; i < faces.Count; i++) mesh.SetTriangles(faces[i].ToArray(), i, false);
            if (connectedBuildSamples < 16)
            {
                double milliseconds = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"FB195 joint phases frame={Time.frameCount} topology={(surfaceStarted - topologyStarted) * milliseconds:F2} "
                    + $"surface={(uploadStarted - surfaceStarted) * milliseconds:F2} "
                    + $"upload={(System.Diagnostics.Stopwatch.GetTimestamp() - uploadStarted) * milliseconds:F2}");
            }
            obj = MeshValues.Child("Full Body · connected wrists", surfaces.transform, layer);
            obj.SetActive(false);
            var output = obj.AddComponent<SkinnedMeshRenderer>();
            output.sharedMesh = mesh;
#if WINTERMUTE
            hangarHand = HangarLighting(materials, wrists);
#endif
            output.sharedMaterials = materials.ToArray();
            var joints = new List<Transform>(bendBones);
            for (int side = 0; side < bends.Length; side++)
                if (bends[side] != null)
                    joints.AddRange(bends[side].Create(obj.transform, layer, side == 0 ? "left" : "right"));
            output.bones = bones.Concat(wrists.Select(w => w.Renderer.transform))
                .Concat(palettes[0]).Concat(palettes[1]).Concat(joints).ToArray();
            output.rootBone = skin.rootBone;
            output.updateWhenOffscreen = true;
            // Wrist transforms are finalized after the game cameras can
            // already have skinned this mesh. Refresh for both XR views.
            output.forceMatrixRecalculationPerRender = true;
            output.localBounds = skin.localBounds;
            var counts = string.Join("/", handEdges.Select(edge => edge.Length));
            Debug.Log($"FB179 connected actor={wardrobe.Actor.actor} renderer={output.GetInstanceID()} forearm={skin.sharedMesh.name} rings={counts} shapes={mesh.blendShapeCount}");
            return new ConnectedBodyState { Object = obj, Renderer = output, Mesh = mesh, Sources = sources.ToArray(),
                Hands = wrists.Select(w => w.Renderer).ToArray(), BodyEdges = bodyEdges,
                Positions = posedPositions, Normals = posedNormals, HandSamples = handSamples,
                HandWeights = wrists.Select(w => Enumerable.Repeat(float.NaN,
                    w.Renderer.sharedMesh.blendShapeCount).ToArray()).ToArray(),
                WristMaterials = wristMaterials,
#if WINTERMUTE
                HangarHand = hangarHand,
#endif
                Bends = bends,
                HandEdges = handEdges, ContinuationEdges = correspondence, BodyRings = bodyEdges.Select(edge => edge.Length).ToArray(),
                HandRings = handEdges.Select(edge => edge.Length).ToArray(), NativeCorrespondence = sourceRanges
                    .Select(range => new[] { range.Start, range.Count }).ToArray() };
        }
        catch
        {
            foreach (var material in wristMaterials) DestroyWristMaterial(material);
#if WINTERMUTE
            if (hangarHand) UnityEngine.Object.Destroy(hangarHand);
#endif
            if (obj != null) UnityEngine.Object.Destroy(obj);
            UnityEngine.Object.Destroy(mesh);
            throw;
        }
    }

    private static int[] MatchWristRings(Vector3[] first, Vector3[] second)
    {
        var a = first.Aggregate(Vector3.zero, (x, y) => x + y) / first.Length;
        var b = second.Aggregate(Vector3.zero, (x, y) => x + y) / second.Length;
        var left = Array.ConvertAll(first, p => (p - a).normalized);
        var right = Array.ConvertAll(second, p => (p - b).normalized);
        int offset = 0, direction = 1;
        float best = float.NegativeInfinity;
        for (int k = 0; k < right.Length; k++)
        {
            foreach (int winding in new[] { 1, -1 })
            {
                float score = 0f;
                for (int i = 0; i < left.Length; i++)
                {
                    int index = (right.Length + k + (i * right.Length / left.Length) * winding) % right.Length;
                    score += Vector3.Dot(left[i], right[index]);
                }
                if (score > best) { best = score; offset = k; direction = winding; }
            }
        }
        return Enumerable.Range(0, right.Length).Select(i => (right.Length + offset + i * direction) % right.Length).ToArray();
    }

    private static float[] Perimeter(Vector3[] ring)
    {
        var distance = new float[ring.Length + 1];
        for (int i = 0; i < ring.Length; i++)
            distance[i + 1] = distance[i] + Vector3.Distance(ring[i], ring[(i + 1) % ring.Length]);
        float length = Mathf.Max(.001f, distance[^1]);
        for (int i = 1; i < distance.Length; i++) distance[i] /= length;
        return distance;
    }
}
