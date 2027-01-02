using Il2Cpp;
using UnityEngine;
using UnityEngine.XR;
using Object = UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One session from Empty through the native menu and into the existing player rig.
    private const float HubFloorBelowOrigin = 1.58f;
    private const float HubAvatarEyeHeight = 1.773f; // Eye anchor of the approved Mackenzie Hub avatar.
    private const float HubTrackingHeightOffset = HubAvatarEyeHeight - HubFloorBelowOrigin;
    private bool _titleActive, _titleFault;
    private volatile bool _titleAligned;
    private GameObject _shelter;
    private Camera _titleEye;
    private RenderTexture _titleFrame;
    private Vector3 _titleOrigin;
    private Quaternion _titleAxes;
    private Vector3 TitleTrackingPoint(Vector3 tracked) =>
        _titleAxes * (tracked - _titleOrigin) + Vector3.up * HubTrackingHeightOffset;
    private int _titleRefresh;
    private float _titleNext;
    private readonly List<(Camera camera, StereoTargetEyeMask stereo)> _titleSources = new();
    private readonly List<Object> _titleOwned = new();
    private TitleRoom _art;
    private static void StyleMenuRay(LineRenderer line)
    {
        line.startWidth=.00236f;
        line.endWidth=.0043f;
        line.startColor=new Color(.79f,.94f,1f,.78f);
        line.endColor=new Color(.86f,.96f,1f,.88f);
    }

    private void StartTitle(string scene)
    {
        if (_titleFault) return;
        if (!_nativeInitialized && !_initializationAttempted)
        {
            _initializationAttempted = true;
            TryStartOpenXr();
            if (!_nativeInitialized)
            {
                // Empty may arrive while the headset service is starting.
                // Retry a missing library at the actual menu only. Never
                // restart a partially created native session here.
                _titleFault=!_loaderUnavailable || !string.Equals(scene,"Empty",StringComparison.OrdinalIgnoreCase);
                _initializationAttempted=false;
                return;
            }
        }
        if (!_nativeInitialized) return;
        _titleActive=true;
        RefreshTitleBindings();
        LoggerInstance.Msg($"VR-TITLE entry={scene}, session={_sessionStarted}, initialized={_nativeInitialized}");
    }

    private void RefreshTitleBindings()
    {
        _titleRefresh=7;
        _titleNext=0;
    }

    private GameObject TitleObject(string name)
    {
        var o=new GameObject(name){layer=VrUiLayer};
        o.transform.SetParent(_shelter.transform,false);
        return o;
    }

    private void BuildTitle()
    {
        _shelter=new GameObject("TLDVR-Shelter"){layer=VrUiLayer};
        Object.DontDestroyOnLoad(_shelter);
        _shelter.transform.position=new Vector3(0,-500f,0);
        _titleEye=TitleObject("TLDVR-Title-Eye").AddComponent<Camera>();
        _titleEye.clearFlags=CameraClearFlags.SolidColor;
        _titleEye.backgroundColor=new Color(.12f,.18f,.24f);
        _titleEye.nearClipPlane=.035f;
        _titleEye.farClipPlane=52;
        _titleEye.cullingMask=1<<VrUiLayer;
        _titleEye.allowHDR=false;
        _titleEye.useOcclusionCulling=false;
        ConfigureXrOutputCamera(_titleEye,100f);
        ArmHubTracking();

        _art=new TitleRoom(TitleObject,msg=>LoggerInstance.Msg("VR-TITLE "+msg),VrRoom()==1,VrRoom()==2);
        _art.WarmLight();
        _menuQuad=GameObject.CreatePrimitive(PrimitiveType.Quad);
        _menuQuad.name="TLDVR-Native-Title";
        _menuQuad.layer=VrUiLayer;
        _menuQuad.transform.SetParent(_shelter.transform,false);
        _menuQuad.transform.localPosition=new Vector3(0,.22f,2.55f);
        Object.Destroy(_menuQuad.GetComponent<Collider>());
        var shader=TitleRoom.PresentationShader ?? Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default");
        if (!shader) throw new InvalidOperationException("No title material");
        var screen=new Material(shader){name="TLDVR-Title-Surface"};
        if(TitleRoom.PresentationShader)screen.SetFloat("_Kind",20);
        _titleOwned.Add(screen);
        _menuQuad.GetComponent<MeshRenderer>().sharedMaterial=screen;
        _rightControllerAimAnchor=TitleObject("TLDVR-Title-Aim").transform;
        _rightControllerRay=TitleObject("TLDVR-Title-Ray").AddComponent<LineRenderer>();
        _rightControllerRay.positionCount=2;
        _rightControllerRay.useWorldSpace=true;
        _rightControllerRay.enabled=false;
        StyleMenuRay(_rightControllerRay);
        var beam=new Material(TitleRoom.PresentationShader ?? Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default") ?? shader);
        ConfigureBeam(beam,_rightControllerRay);
        ConfigureVrBeam();
        _titleOwned.Add(beam);
        _rightControllerRay.sharedMaterial=beam;
        PrepareTitleExtras();
        if(_art.Empty)_titleEye.backgroundColor=Color.black;
        else if(_art.CaveSelected)_titleEye.backgroundColor=new Color(.64f,.77f,.84f);
        ResizeTitle();
        _p5MenuRequiresNeutral=true;
        LoggerInstance.Msg($"VR-TITLE shelter constructed, surface={shader.name}");
    }

    private void ResizeTitle()
    {
        int w=Mathf.Max(1,Screen.width), h=Mathf.Max(1,Screen.height);
        var next=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32)
            {name="TLDVR-Title-Original",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        if(!next.Create()){Object.Destroy(next);throw new InvalidOperationException("No title texture");}
        var active=RenderTexture.active;
        try {RenderTexture.active=next; GL.Clear(true,true,Color.black);}
        finally {RenderTexture.active=active;}
        var old=_titleFrame;
        _titleFrame=next;
        foreach(var (camera,_) in _titleSources)
            if(camera && camera.targetTexture==old) camera.targetTexture=next;
        if(old){old.Release();Object.Destroy(old);}
        float width=Mathf.Min(2.16f,1.35f*w/h),height=width*h/w;
        TitlePanel(width,height);
        if(_rim)_rim.SetActive(!_art.Empty);
        _menuQuad.transform.localScale=new Vector3(width,height,1);
        _menuQuad.GetComponent<MeshRenderer>().sharedMaterial.mainTexture=next;
        EnsureMenuCursor(width,height);
        if (_menuCursor && !viewOnly) _menuCursor.transform.localScale=new Vector3(.0068f/width,.0068f/height,1f);
        RefreshTitleBindings();
    }

    private void BindTitle()
    {
        // Only cameras that would draw directly to the desktop. Preserve TLD's
        // own layers, projection, clear order, NGUI layout and video composition.
        _titleSources.RemoveAll(x=>!x.camera);
        foreach (var cam in Camera.allCameras)
        {
            if(!cam || cam==_titleEye || !cam.isActiveAndEnabled || cam.targetTexture || cam.targetDisplay!=0) continue;
            if(!_titleSources.Any(x=>x.camera==cam))
            {
                _titleSources.Add((cam,cam.stereoTargetEye));
                LoggerInstance.Msg($"VR-TITLE native surface {cam.name} depth={cam.depth} size={_titleFrame.width}x{_titleFrame.height}");
            }
            cam.stereoTargetEye=StereoTargetEyeMask.None;
            cam.targetTexture=_titleFrame;
        }
    }

    // Measure the first confirmation through the menu scene boundary once.
    // Unity can spend time between callbacks as well as within these two stages.
    private int titleSamples;
    private double lastTitleTick,maxTitleGap,maxTitleUpdate,maxTitleLate;
    private void BeginTitleTiming()
    {
        if (lastTitleTick!=0) return;
        lastTitleTick=Time.realtimeSinceStartupAsDouble;
        titleSamples=90;
    }
    private void TickTitle()
    {
        if (titleSamples<=0) { TickTitleInput(); return; }
        double t=Time.realtimeSinceStartupAsDouble;
        maxTitleGap=Math.Max(maxTitleGap,t-lastTitleTick);
        lastTitleTick=t;
        TickTitleInput();
        maxTitleUpdate=Math.Max(maxTitleUpdate,Time.realtimeSinceStartupAsDouble-t);
    }
    private void TickTitleInput()
    {
        if (!_shelter) BuildTitle();
        UpdateRoomSelection();

        if ((_titleFrame.width!=Screen.width || _titleFrame.height!=Screen.height) &&
                WindowSizeChange.Valid(Screen.width,Screen.height,SystemInfo.maxTextureSize)){
                if(!viewOnly)ResetP5MenuInputForFocus();
                ResizeTitle();
            }
        // Some menu pages temporarily return the NGUI camera to the desktop.
        // Reacquire only owned outputs. No repeated scene-wide enumeration.
        foreach(var (source,_) in _titleSources)
        {
            if(!source || !source.isActiveAndEnabled || source.targetTexture) continue;
            source.stereoTargetEye=StereoTargetEyeMask.None;
            source.targetTexture=_titleFrame;
        }
        if(_titleRefresh>0 && Time.realtimeSinceStartup>=_titleNext)
        {
            BindTitle();
            _titleRefresh--;
            _titleNext=Time.realtimeSinceStartup+.4f;
        }
        if(viewOnly){RunFrameStage("classic-cursor",()=>ClassicCursor(true));return;}
        TitleAim();
        TurnInTitle();
    }

    private void LateTitle()
    {
        if (titleSamples<=0) { DrawTitle(); return; }
        double t=Time.realtimeSinceStartupAsDouble;
        DrawTitle();
        maxTitleLate=Math.Max(maxTitleLate,Time.realtimeSinceStartupAsDouble-t);
        if (--titleSamples==0)
            LoggerInstance.Msg(FormattableString.Invariant($"VR-BOOT timing first90 maxIntervalMs={1000*maxTitleGap:F1} maxTitleInputMs={1000*maxTitleUpdate:F1} maxTitleViewMs={1000*maxTitleLate:F1}"));
    }
    private void DrawTitle()
    {
        if (!_titleEye) return;
        if (ReadTitleHead(out var p,out var q))
        {
            if(!_titleAligned)
            {
                _titleOrigin=p;
                if(vrPrefs.ReferenceMm>0)_titleOrigin.y=vrPrefs.ReferenceMm*.001f;
                _titleAxes=Quaternion.Euler(0,-q.eulerAngles.y,0);
                _titleAligned=true;
                LoggerInstance.Msg(FormattableString.Invariant(
                    $"VR-TITLE first pose={p}, heading={q.eulerAngles.y:F1}, seated={vrPrefs.Seated}, referenceMm={vrPrefs.ReferenceMm}, originY={_titleOrigin.y:F3}"));
            }
            _titleEye.transform.SetLocalPositionAndRotation(TitleTrackingPoint(p),_titleAxes*q);
        }
        _art?.Animate(Time.realtimeSinceStartup);
        UpdatePendingRoom();
        UpdateTitleExtras();
    }

    private void AbortTitle()
    {
        _titleFault=true;
        LeaveTitle();
        StopOpenXr();
        _initializationAttempted=false;
    }

    private void LeaveTitle()
    {
        StopHubTracking();
        _titleActive=false;
        _titleAligned=false;
        ResetP5MenuInputForFocus();
        ResetMenuPointerSmoothing();
        DestroyVrOptions();
        ReleaseTitleBody();
        ClearTitleExtras();
        _pendingRoom?.Dispose();_pendingRoom=null;_swapTitleRoom=false;_turnHub.Reset();_turnNeutral=false;
        if(_shelter)_shelter.SetActive(false);
        foreach(var (camera,stereo) in _titleSources)
        {
            if(!camera) continue;
            if(camera.targetTexture==_titleFrame)camera.targetTexture=null;
            camera.stereoTargetEye=stereo;
        }
        _titleSources.Clear();
        if(_titleFrame){_titleFrame.Release();Object.Destroy(_titleFrame);}
        _art?.Dispose();
        if(_shelter)Object.Destroy(_shelter);
        if(_menuCursorMaterial) Object.Destroy(_menuCursorMaterial);
        if(_menuCursorTexture) Object.Destroy(_menuCursorTexture);
        foreach(var item in _titleOwned) if(item) Object.Destroy(item);
        _titleOwned.Clear();
        _menuCursorMaterial=null;_menuCursorTexture=null;
        _menuCursor=null;_menuQuad=null;
        _titleEye=null;_shelter=null;_titleFrame=null;_art=null;
        _frontMesh=null;_rim=null;_chosePointer=false;_pointLeft=false;_heldL=false;_heldR=false;
        _pointerL=_pointerR=_selectL=_selectR=0;
        _rightControllerAimAnchor=null;_rightControllerRay=null;
        _titleSample=-1;
        _titleTracked=_titleHeld=_titlePressed=false;
        _trackingOriginCaptured=false;
        _sceneRepairAttemptsRemaining=5;
        _nextSceneRepairAt=Time.realtimeSinceStartup+.25f;
        ResetP0TimingWindow();
        LoggerInstance.Msg($"VR-TITLE released native sources and room, session={_sessionStarted}");
    }
}
