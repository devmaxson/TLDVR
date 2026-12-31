using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class TrialHandPair
    {
        public Mesh Source;
        public P5NeutralHandSource Neutral;
        public MotionHandVisual[] Hands;
        public GameObject[] Objects;
        public Mesh[] Meshes;
    }

    private readonly Dictionary<int, TrialHandPair> trialParkedHands = new();
    private MotionHandVisual trialWarmupAttempted;

    private void CarryTrialHandPoseAcrossSwap(TrialHandPair outgoing)
    {
        if (outgoing == null || _motionHandVisuals.Count != 4) return;
        foreach (var previous in outgoing.Hands)
        {
            var incoming = _motionHandVisuals[2].Right == previous.Right
                ? _motionHandVisuals[2] : _motionHandVisuals[3];
            incoming.SmoothedGrip = previous.SmoothedGrip;
            incoming.SmoothedIndex = previous.SmoothedIndex;
            incoming.SmoothedThumb = previous.SmoothedThumb;
            incoming.SmoothedReadiness = previous.SmoothedReadiness;
        }
    }

    private bool HasTrialNativeHand(MotionHandVisual hand, string gear)
    {
        var renderer = hand?.PoseRenderer;
        return hand?.HasNativePalmFrame == true && hand.HasNativeWrist && renderer != null
            && renderer.enabled && renderer.gameObject.activeInHierarchy
            && renderer is SkinnedMeshRenderer && renderer == hand.LegacyPoseRenderer
            && TrialHandActorMatches(hand, gear);
    }

    private bool TrialHandActorMatches(MotionHandVisual hand, string gear)
    {
        string asset = P5NeutralSource(hand.SkinSource?.Source)?.Asset;
#if WINTERMUTE
        string gender = TLDVR.Core.WintermutePlayer.CurrentVoice == Il2Cpp.VoicePersona.Female ? "f" : "m";
        // Pre-addressables 2.25, verified when baking the split wrist.
        if(hand.IsBareHand && string.IsNullOrEmpty(gear) &&
            ((hand.LegacyWillWrist && gender=="m") || (hand.LegacyAstridWrist && gender=="f")))
            return true;
#else
        string gender = Il2Cpp.PlayerManager.m_VoicePersona == Il2Cpp.VoicePersona.Female ? "f" : "m";
#endif
        if (hand.IsBareHand || gear == "GEAR_BasicGloves")
        {
            string source = hand.IsBareHand ? "BareHands" : "BasicGloves";
            return (!hand.IsBareHand || string.IsNullOrEmpty(gear))
                && asset?.EndsWith($"/fph_{source}_{gender}.prefab", StringComparison.OrdinalIgnoreCase) == true;
        }
        return TrialHandAssetMatches(gear, asset);
    }

    private static bool TrialHandAssetMatches(string gear, string asset)
    {
        if (asset == null || gear?.StartsWith("GEAR_", StringComparison.Ordinal) != true) return false;
        string name = "/fph_" + gear[5..] + "_";
        return asset.EndsWith(name + "m.prefab", StringComparison.OrdinalIgnoreCase)
            || asset.EndsWith(name + "f.prefab", StringComparison.OrdinalIgnoreCase);
    }

    private TrialHandPair CaptureTrialHandPair(bool prepared = false)
    {
        int count = prepared ? 4 : 2;
        if (!trialEnabled || _motionHandVisuals.Count != count || _standaloneHandObjects.Count != count
            || _standaloneHandMeshes.Count != count) return null;
        var hands = _motionHandVisuals.Skip(count - 2).ToArray();
        if (hands[0].Right == hands[1].Right) return null;
        var first = hands[0];
        var neutral = P5NeutralSource(first.SkinSource?.Source);
        if (neutral?.Renderer?.sharedMesh == null
            || hands[1].SkinSource?.Source != neutral.Renderer || first.PoseRenderer == null) return null;
        return new TrialHandPair
        {
            Source = neutral.Renderer.sharedMesh,
            Neutral = neutral,
            Hands = hands,
            Objects = _standaloneHandObjects.Skip(count - 2).ToArray(),
            Meshes = _standaloneHandMeshes.Skip(count - 2).ToArray(),
        };
    }

    // While talking the original first-person renderer can remain disabled
    // through TakeOff. Use the same actor-specific source as prewarming.
    // Called only on a confirmed change of hand clothing.
    private SkinnedMeshRenderer BareSourceAfterRemoval()
    {
        if(!trialEnabled || trialFault || !_p5NeutralHandBundle || _p5NeutralHandAssetNames==null)
            return null;
        try{
#if WINTERMUTE
            var actor = TLDVR.Core.WintermutePlayer.CurrentVoice == Il2Cpp.VoicePersona.Female ? "f" : "m";
#else
            var actor = Il2Cpp.PlayerManager.m_VoicePersona == Il2Cpp.VoicePersona.Female ? "f" : "m";
#endif
            var suffix = $"/fph_barehands_{actor}.prefab";
            var path = _p5NeutralHandAssetNames.SingleOrDefault(p => p.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if(path==null)return null;
            var prefab = _p5NeutralHandBundle.LoadAsset(path, Il2CppInterop.Runtime.Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
            return prefab?.GetComponentsInChildren<SkinnedMeshRenderer>(true).SingleOrDefault();
        }catch(Exception e){LoggerInstance.Warning("Bare hand source unavailable: "+e.Message);return null;}
    }

    private void PrepareTrialHandCounterpart()
    {
        if (!trialEnabled || !trialFull || trialFault || _p5NeutralHandBundle == null
            || _p5NeutralHandAssetNames == null || trialParkedHands.Count != 0) return;
        var active = CaptureTrialHandPair();
        if (active == null || trialWarmupAttempted == active.Hands[0]) return;
        trialWarmupAttempted = active.Hands[0];
#if WINTERMUTE
        var actor = TLDVR.Core.WintermutePlayer.CurrentVoice == Il2Cpp.VoicePersona.Female ? "f" : "m";
#else
        var actor = Il2Cpp.PlayerManager.m_VoicePersona == Il2Cpp.VoicePersona.Female ? "f" : "m";
#endif
        string suffix = active.Hands[0].IsBareHand
            ? $"/fph_basicgloves_{actor}.prefab" : $"/fph_barehands_{actor}.prefab";
        try
        {
            var path = _p5NeutralHandAssetNames.SingleOrDefault(p => p.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (path == null) return;
            var prefab = _p5NeutralHandBundle.LoadAsset(path, Il2CppInterop.Runtime.Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
            var source = prefab?.GetComponentsInChildren<SkinnedMeshRenderer>(true).SingleOrDefault();
            if (source?.sharedMesh == null || source.sharedMesh == active.Source) return;
            if (!CreateStandaloneControllerHands(new[] { source })) return;
            var prepared = CaptureTrialHandPair(true);
            if (prepared != null && trialParkedHands.TryAdd(prepared.Source.GetInstanceID(), prepared))
            {
                foreach (var obj in prepared.Objects) obj.SetActive(false);
                foreach (var hand in prepared.Hands) _motionHandVisuals.Remove(hand);
                _standaloneHandObjects.RemoveRange(2, 2);
                _standaloneHandMeshes.RemoveRange(2, 2);
                LoggerInstance.Msg($"FB160 prepared before first gameplay hand change: {prepared.Source.name}");
                return;
            }
        }
        catch (Exception error)
        {
            LoggerInstance.Warning($"FB160 hand preparation: {error.Message}");
        }
        for (int i = _standaloneHandObjects.Count - 1; i >= 2; i--)
        {
            var obj = _standaloneHandObjects[i];
            _motionHandVisuals.RemoveAll(hand => hand.HandObject == obj);
            if (obj != null) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); }
            _standaloneHandObjects.RemoveAt(i);
        }
        for (int i = _standaloneHandMeshes.Count - 1; i >= 2; i--)
        {
            UnityEngine.Object.Destroy(_standaloneHandMeshes[i]);
            _standaloneHandMeshes.RemoveAt(i);
        }
        ReleaseP5NeutralHandSources();
    }

    private bool TryRestoreTrialHandPair(Renderer selected)
    {
        if (!trialEnabled || GetMotionSkinnedRenderer(selected) is not { sharedMesh: not null } native)
            return false;
        int id = native.sharedMesh.GetInstanceID();
        if (!trialParkedHands.TryGetValue(id, out var pair)) return false;
        if (pair.Source != native.sharedMesh || pair.Neutral?.Renderer == null
            || pair.Objects.Any(hand => hand == null)
            || pair.Hands.Any(hand => hand.PoseRenderer == null || hand.LegacyPoseRenderer == null)
            || !TrialPreparedHandSkeletonMatches(pair.Neutral.Renderer, native))
        {
            if (pair.Source != null) LoggerInstance.Warning($"FB161 prepared source rejected: {pair.Source.name}");
            DestroyTrialHandPair(pair);
            trialParkedHands.Remove(id);
            return false;
        }

        // A live ClothingSpawner renderer can have instanced materials and
        // different shadow flags. Those are display properties, independent of
        // the baked geometry, contact samples and neutral bone graph.
        var materials = native.sharedMaterials;
        var shadows = native.shadowCastingMode;
        var receives = native.receiveShadows;
        void Bind(Renderer renderer)
        {
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = receives;
        }
        Bind(pair.Neutral.Renderer);
        pair.Neutral.Original = native;
        foreach (var hand in pair.Hands)
        {
            Bind(hand.PoseRenderer);
            if (hand.LegacyPoseRenderer != hand.PoseRenderer) Bind(hand.LegacyPoseRenderer);
        }
        trialParkedHands.Remove(id);
        _standaloneHandObjects.AddRange(pair.Objects);
        _standaloneHandMeshes.AddRange(pair.Meshes);
        _motionHandVisuals.AddRange(pair.Hands);
        LoggerInstance.Msg($"FB159 reused prepared hand pair {native.sharedMesh.name}");
        return true;
    }

    private static bool TrialPreparedHandSkeletonMatches(SkinnedMeshRenderer neutral, SkinnedMeshRenderer live)
    {
        var a = neutral.bones;
        var b = live.bones;
        if (a.Length != b.Length || a.Length == 0 || a.Length > 128) return false;
        for (int i = 0; i < a.Length; ++i)
            if (a[i] == null || b[i] == null || a[i].name != b[i].name) return false;
        return true;
    }

    private bool ParkTrialHandPair(TrialHandPair pair)
    {
        if (pair?.Source == null || trialParkedHands.Count >= 2 || _standaloneHandObjects.Count < 4
            || _standaloneHandMeshes.Count < 4
            || !_standaloneHandObjects.Take(2).SequenceEqual(pair.Objects)
            || !_standaloneHandMeshes.Take(2).SequenceEqual(pair.Meshes)
            || !trialParkedHands.TryAdd(pair.Source.GetInstanceID(), pair)) return false;
        foreach (var hand in pair.Objects) if (hand != null) hand.SetActive(false);
        foreach (var hand in pair.Hands) _motionHandVisuals.Remove(hand);
        _standaloneHandObjects.RemoveRange(0, 2);
        _standaloneHandMeshes.RemoveRange(0, 2);
        return true;
    }

    private bool TrialParkedOwnsSource(Renderer source)
        => trialParkedHands.Values.Any(pair => pair.Hands.Any(hand => hand.SkinSource?.Source == source));

    private static void DestroyTrialHandPair(TrialHandPair pair)
    {
        foreach (var hand in pair.Objects) if (hand != null) UnityEngine.Object.Destroy(hand);
        foreach (var mesh in pair.Meshes) if (mesh != null) UnityEngine.Object.Destroy(mesh);
    }

    private void ClearTrialHandPairs()
    {
        foreach (var pair in trialParkedHands.Values) DestroyTrialHandPair(pair);
        trialParkedHands.Clear();
        trialWarmupAttempted = null;
    }
}
