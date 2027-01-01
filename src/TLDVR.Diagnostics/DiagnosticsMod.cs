using System.Text.Json;
using System.Reflection;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: MelonInfo(typeof(TLDVR.Diagnostics.DiagnosticsMod), "TLDVR.Diagnostics", "0.9.3-hotfix.2", "devmaxson")]
[assembly: MelonGame("Hinterland", "TheLongDark")]

namespace TLDVR.Diagnostics;

public sealed class DiagnosticsMod : MelonMod
{
    private const float SceneSettleSeconds = 4f;
    // A full camera/UI snapshot walks several Unity object collections. Keep the
    // automatic forensic cadence useful without introducing a recurring HMD hitch;
    // Core's lightweight health line still runs every five seconds.
    private const float RuntimeSnapshotSeconds = 10f;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private string _outputDirectory = string.Empty;
    private string _runDirectory = string.Empty;
    private string _runId = string.Empty;
    private string _runtimeStatePath = string.Empty;
    private DateTime _runStartedUtc;
    private readonly List<string> _sceneSequence = new();
    private float _snapshotAt = -1f;
    private int _snapshotNumber;
    private int _lastTopologyFrame = -1;
    private float _periodicSnapshotAt;
    private MethodInfo _coreHealthMethod;

    public override void OnInitializeMelon()
    {
        _runStartedUtc = DateTime.UtcNow;
        _runId = SanitizeFileName(Environment.GetEnvironmentVariable("TLDVR_RUN_ID") ?? string.Empty);
        bool direct = string.IsNullOrWhiteSpace(_runId);
        // A mode switch can relaunch Survival with an inherited run archive.
        // Never allow two processes to append to the same diagnostic session.
        const string ownerKey = "TLDVR_DIAGNOSTICS_PROCESS";
        if (Environment.GetEnvironmentVariable(ownerKey) is string parent &&
            parent != Environment.ProcessId.ToString())
        {
            direct = true;
            Environment.SetEnvironmentVariable("TLDVR_RUN_ARCHIVE", null);
            Environment.SetEnvironmentVariable("TLDVR_RUN_ID", null);
        }
        Environment.SetEnvironmentVariable(ownerKey, Environment.ProcessId.ToString());
        if (direct)
        {
            _runId = $"hmd-{DateTime.Now:yyyyMMdd-HHmmss-fff}-p{Environment.ProcessId}-{Guid.NewGuid():N}";
        }

        var requestedRunDirectory = Environment.GetEnvironmentVariable("TLDVR_RUN_ARCHIVE");
        _runDirectory = string.IsNullOrWhiteSpace(requestedRunDirectory)
            ? Path.Combine(MelonEnvironment.UserDataDirectory, "TLDVR", "runs", _runId)
            : Path.GetFullPath(requestedRunDirectory);
        _outputDirectory = Path.Combine(_runDirectory, "Diagnostics");
        _runtimeStatePath = Path.Combine(_runDirectory, $"{_runId}-runtime-state.json");
        Directory.CreateDirectory(_outputDirectory);
        WriteRuntimeState("initialized");
        LoggerInstance.Msg(
            $"TLDVR diagnostics ready: runId={_runId}, process={Environment.ProcessId}, "
            + $"archive={_runDirectory}, snapshots={_outputDirectory}");
        ScheduleSnapshot("initialization");
        if (direct && string.IsNullOrWhiteSpace(requestedRunDirectory)
            && Environment.GetEnvironmentVariable("TLDVR_FLAT_MODE") != "1")
        {
            // Observe this existing process only. Developer launchers own their own archives.
            try
            {
                string observer = Path.GetFullPath(Path.Combine(MelonEnvironment.ModsDirectory, "..", "TLDVR", "SessionLog.exe"));
                if (File.Exists(observer))
                {
                    using var owner = System.Diagnostics.Process.GetCurrentProcess();
                    var start = new System.Diagnostics.ProcessStartInfo(observer)
                    {
                        UseShellExecute = false, CreateNoWindow = true,
                        WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                    };
                    string key=AppDomain.CurrentDomain.GetData("TLDVR.SessionLog.Key") as string??Guid.NewGuid().ToString("N");
                    AppDomain.CurrentDomain.SetData("TLDVR.SessionLog.Key",key);
                    start.Environment["TLDVR_SESSION_KEY"]=key;
                    start.ArgumentList.Add(owner.Id.ToString());
                    start.ArgumentList.Add(owner.StartTime.ToUniversalTime().Ticks.ToString());
                    start.ArgumentList.Add(_runId);
                    start.ArgumentList.Add(Application.consoleLogPath);
                    System.Diagnostics.Process.Start(start)?.Dispose();
                }
            }
            catch (Exception ex) { LoggerInstance.Warning("Local session log unavailable: " + ex.Message); }
        }
        // Periodic full runtime snapshots are for the existing lab only.
        _periodicSnapshotAt = direct ? float.PositiveInfinity : Time.realtimeSinceStartup + RuntimeSnapshotSeconds;
    }

    public override void OnDeinitializeMelon()
    {
        WriteRuntimeState("deinitialized");
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        var sceneEntry = $"{buildIndex}:{sceneName}";
        if (_sceneSequence.Count == 0
            || !string.Equals(_sceneSequence[^1], sceneEntry, StringComparison.Ordinal))
        {
            _sceneSequence.Add(sceneEntry);
            WriteRuntimeState("scene-loaded");
        }
        CaptureSnapshot($"scene-loaded-immediate:{buildIndex}:{sceneName}");
        ScheduleSnapshot($"scene-loaded:{buildIndex}:{sceneName}");
    }

    public override void OnUpdate()
    {
        if (_snapshotAt >= 0f && Time.realtimeSinceStartup >= _snapshotAt)
        {
            _snapshotAt = -1f;
            CaptureSnapshot("settled-scene");
        }
        if (Time.realtimeSinceStartup >= _periodicSnapshotAt)
        {
            _periodicSnapshotAt = Time.realtimeSinceStartup + RuntimeSnapshotSeconds;
            CaptureSnapshot("runtime-heartbeat");
        }
    }

    private void ScheduleSnapshot(string reason)
    {
        _snapshotAt = Time.realtimeSinceStartup + SceneSettleSeconds;
        LoggerInstance.Msg($"Scheduled diagnostic snapshot ({reason}).");
    }

    private void CaptureSnapshot(string reason)
    {
        try
        {
            var scene = SceneManager.GetActiveScene();
            int frame = Time.frameCount;
            bool inventory = reason != "runtime-heartbeat";
            // Heartbeats retain live XR and health data without walking scene
            // collections during gameplay. Full topology stays on scene entry,
            // and after settling. The player does not need to press a key.
            Array cameras = !inventory ? Array.Empty<object>() : Resources.FindObjectsOfTypeAll<Camera>()
                .Where(IsRuntimeObject)
                .Select(camera => new
                {
                    InstanceId = camera.GetInstanceID(),
                    Path = GetHierarchyPath(camera.transform),
                    Active = camera.gameObject.activeInHierarchy,
                    Enabled = camera.enabled,
                    Tag = camera.tag,
                    Depth = camera.depth,
                    Orthographic = camera.orthographic,
                    FieldOfView = camera.fieldOfView,
                    NearClip = camera.nearClipPlane,
                    FarClip = camera.farClipPlane,
                    StereoEnabled = camera.stereoEnabled,
                    StereoTargetEye = camera.stereoTargetEye.ToString(),
                    TargetTexture = camera.targetTexture == null ? null : camera.targetTexture.name,
                    CullingMask = camera.cullingMask,
                    ClearFlags = camera.clearFlags.ToString(),
                    BackgroundColor = camera.backgroundColor.ToString(),
                    Rect = camera.rect.ToString(),
                    PixelRect = camera.pixelRect.ToString(),
                    Aspect = camera.aspect,
                    TargetDisplay = camera.targetDisplay,
                    RenderingPath = camera.renderingPath.ToString(),
                    ActualRenderingPath = camera.actualRenderingPath.ToString(),
                    OcclusionCulling = camera.useOcclusionCulling,
                    Position = camera.transform.position.ToString(),
                    Rotation = camera.transform.rotation.eulerAngles.ToString(),
                    Components = camera.gameObject.GetComponents<Component>()
                        .Where(component => component != null)
                        .Select(component => new
                        {
                            Type = component.GetType().FullName,
                            Enabled = component is Behaviour behaviour ? behaviour.enabled : (bool?)null
                        })
                        .ToArray()
                })
                .OrderByDescending(camera => camera.Active && camera.Enabled)
                .ThenBy(camera => camera.Path, StringComparer.Ordinal)
                .ToArray();

            Array canvases = !inventory ? Array.Empty<object>() : Resources.FindObjectsOfTypeAll<Canvas>()
                .Where(IsRuntimeObject)
                .Select(canvas => new
                {
                    Path = GetHierarchyPath(canvas.transform),
                    Active = canvas.gameObject.activeInHierarchy,
                    Enabled = canvas.enabled,
                    RenderMode = canvas.renderMode.ToString(),
                    SortingOrder = canvas.sortingOrder,
                    ScaleFactor = canvas.scaleFactor,
                    WorldCamera = canvas.worldCamera == null ? null : GetHierarchyPath(canvas.worldCamera.transform)
                })
                .OrderByDescending(canvas => canvas.Active && canvas.Enabled)
                .ThenBy(canvas => canvas.Path, StringComparer.Ordinal)
                .ToArray();

            Array uiRenderers = !inventory ? Array.Empty<object>() : Resources.FindObjectsOfTypeAll<Renderer>()
                .Where(IsRuntimeObject)
                .Where(renderer => renderer.gameObject.layer == 5)
                .Select(renderer => new
                {
                    Path = GetHierarchyPath(renderer.transform),
                    Active = renderer.gameObject.activeInHierarchy,
                    Enabled = renderer.enabled,
                    RendererType = renderer.GetType().FullName,
                    Materials = renderer.sharedMaterials
                        .Select(material => material == null
                            ? "null"
                            : $"{material.name}|{material.shader?.name}|{material.mainTexture?.name}")
                        .ToArray()
                })
                .OrderByDescending(renderer => renderer.Active && renderer.Enabled)
                .ThenBy(renderer => renderer.Path, StringComparer.Ordinal)
                .ToArray();

            var snapshot = new
            {
                RunId = _runId,
                ProcessId = Environment.ProcessId,
                RunStartedUtc = _runStartedUtc,
                CapturedUtc = DateTime.UtcNow,
                Reason = reason,
                Frame = frame,
                Detail = inventory ? "full-topology" : "runtime-health",
                TopologyFrame = inventory ? frame : _lastTopologyFrame,
                UnityVersion = Application.unityVersion,
                GameVersion = Application.version,
                ApplicationFocused = Application.isFocused,
                TimeScale = Time.timeScale,
                Realtime = Time.realtimeSinceStartup,
                P2RenderOwner = Environment.GetEnvironmentVariable("TLDVR_P2_RENDER_OWNER") ?? "unset",
                P2SnowSplit = Environment.GetEnvironmentVariable("TLDVR_P2_SNOW_SPLIT") ?? "unset",
                CenterEyeLocalPosition = UnityEngine.XR.InputTracking
                    .GetLocalPosition(UnityEngine.XR.XRNode.CenterEye).ToString(),
                CenterEyeLocalRotation = UnityEngine.XR.InputTracking
                    .GetLocalRotation(UnityEngine.XR.XRNode.CenterEye).eulerAngles.ToString(),
                CoreHealth = ReadCoreHealth(),
                Scene = new
                {
                    BuildIndex = scene.buildIndex,
                    Name = scene.name,
                    IsLoaded = scene.isLoaded,
                    RootCount = scene.rootCount
                },
                Cameras = cameras,
                Canvases = canvases,
                UiRenderers = uiRenderers
            };

            var safeSceneName = SanitizeFileName(string.IsNullOrWhiteSpace(scene.name) ? "unnamed" : scene.name);
            var path = Path.Combine(
                _outputDirectory,
                $"{_runId}-diag-{++_snapshotNumber:000000}-{safeSceneName}-frame-{Time.frameCount}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(snapshot, JsonOptions));
            if (inventory) _lastTopologyFrame = frame;
            LoggerInstance.Msg(
                $"Snapshot saved: {Path.GetFileName(path)} " +
                (inventory
                    ? $"({cameras.Length} cameras, {canvases.Length} canvases, {uiRenderers.Length} UI renderers)"
                    : $"(runtime-health, topologyFrame={_lastTopologyFrame})"));
        }
        catch (Exception exception)
        {
            LoggerInstance.Error($"Diagnostic snapshot failed: {exception}");
        }
    }

    private string ReadCoreHealth()
    {
        try
        {
            _coreHealthMethod ??= AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("TLDVR.Core.CoreMod", throwOnError: false))
                .Where(type => type != null)
                .Select(type => type.GetMethod(
                    "GetRuntimeHealthSummary",
                    BindingFlags.Public | BindingFlags.Static))
                .FirstOrDefault(method => method != null);
            return _coreHealthMethod?.Invoke(null, null)?.ToString()
                ?? "core-health-method-unavailable";
        }
        catch (Exception exception)
        {
            return $"core-health-read-failed:{exception.GetType().Name}:{exception.Message}";
        }
    }

    private void WriteRuntimeState(string state)
    {
        if (string.IsNullOrWhiteSpace(_runtimeStatePath))
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(_runDirectory);
            var runtimeState = new
            {
                RunId = _runId,
                ProcessId = Environment.ProcessId,
                StartedUtc = _runStartedUtc,
                UpdatedUtc = DateTime.UtcNow,
                State = state,
                CoreVersion = ReadLoadedMelonVersion("TLDVR.Core.CoreMod"),
                DiagnosticsVersion = ReadLoadedMelonVersion("TLDVR.Diagnostics.DiagnosticsMod"),
                UnityVersion = Application.unityVersion,
                GameVersion = Application.version,
                P2RenderOwner = Environment.GetEnvironmentVariable("TLDVR_P2_RENDER_OWNER") ?? "unset",
                P2SnowSplit = Environment.GetEnvironmentVariable("TLDVR_P2_SNOW_SPLIT") ?? "unset",
                SceneSequence = _sceneSequence.ToArray(),
                SnapshotDirectory = _outputDirectory
            };
            var temporaryPath = _runtimeStatePath + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(runtimeState, JsonOptions));
            File.Move(temporaryPath, _runtimeStatePath, true);
        }
        catch (Exception exception)
        {
            LoggerInstance.Warning(
                $"Run-state manifest update failed: {exception.GetType().Name}:{exception.Message}");
        }
    }

    private static string ReadLoadedMelonVersion(string typeName)
    {
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(candidate => candidate.GetType(typeName, false) != null);
            return assembly?.GetCustomAttribute<MelonInfoAttribute>()?.Version ?? "loaded-version-unavailable";
        }
        catch
        {
            return "loaded-version-unavailable";
        }
    }

    private static bool IsRuntimeObject(Component component)
    {
        return component != null
            && component.gameObject != null
            && component.gameObject.scene.IsValid();
    }

    private static string GetHierarchyPath(Transform transform)
    {
        var names = new Stack<string>();
        Transform current = transform;
        while (current != null)
        {
            names.Push(current.name);
            current = current.parent;
        }

        return string.Join("/", names);
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidCharacter, '_');
        }

        return value;
    }

}
