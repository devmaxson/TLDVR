using System;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One ownership decision per process. Do not hand over a live NGUI mouse
    // press, a held item or a native animation when switching control schemes.
    private bool viewOnly;
    private bool classicProbeInstalled;

    // Count successful original returns for lifecycle evidence only. No
    // prefix, input replacement, VR gate, or suppression of game errors.
    private void ObserveClassicInput(Type type)
    {
        if(type==null || classicProbeInstalled)return;
        classicProbeInstalled=true;
        try
        {
            var method=HarmonyLib.AccessTools.Method(type,"ProcessInput",new[]{typeof(MonoBehaviour)});
            if(method!=null)_harmony.Patch(method,postfix:new HarmonyLib.HarmonyMethod(
                typeof(CoreMod),nameof(ClassicInputReturned)));
        }
        catch(Exception ex){LoggerInstance.Warning("VR-VIEW input observation unavailable. "+ex.Message);}
    }
    private static void ClassicInputReturned()
    {
        var core=Instance;
        if(core==null || !core.viewOnly || core._p1LifecycleMode!="Gameplay" ||
            core._p1SuccessfulProcessInputCalls>=3 || !core._xrWorldCamera)return;
        try
        {
            var pm=GameManager.GetPlayerManagerComponent();
            if(!pm)return;
            core._playerManager=pm;
            core._p1SuccessfulProcessInputCalls++;
        }
        catch(Exception){ /* Optional observation cannot affect native input. */ }
    }

    private static bool WantsViewOnly()
    {
        if(Environment.GetEnvironmentVariable("TLDVR_VIEW_ONLY")=="1") return true;
        foreach(var arg in Environment.GetCommandLineArgs())
            if(string.Equals(arg,"-tldvr-view-only",StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // Mouse or gamepad turns the game's actual aim. Head movement is local to
    // the two presentation cameras. Keep head translation in a level frame and
    // apply physical yaw before game pitch so looking sideways preserves level.
    private void ClassicPose(bool world,Vector3 origin,Quaternion aim,Vector3 position,Quaternion head,
        out Vector3 eye,out Quaternion rotation)
    {
        // Both normal and late stereo poses must subtract *only* what
        // the native player already turned. Preserve pitch, roll and
        // within-frame motion, and don't orbit the physical head offset.
        if(classicConsumedYaw!=0f && !classicFight)
        {
            var undoTurn=Quaternion.Euler(0,-classicConsumedYaw,0);
            head=undoTurn*head;
            position=undoTurn*position;
        }
        var heading=classicFight && world ? classicLevel : Quaternion.Euler(0,aim.eulerAngles.y,0);
        var yaw=Quaternion.Euler(0,head.eulerAngles.y,0);
        // The native first-person meshes are a camera-relative layer.
        // Leaning moves the viewpoint through the world, not through the
        // inside of the sleeves. Retain the game's own animated origin,
        // per-eye IPD, view rotation and weapon aim on both pose passes.
        eye=world ? origin+heading*position : origin;
        // The animated camera can pass below the snow after a knockdown.
        // Never feed this adjustment back into native locomotion or aim.
        if(classicFight && world)eye.y=Mathf.Max(eye.y,classicFloor);
        rotation=classicFight && world ? aim*head : yaw*aim*Quaternion.Inverse(yaw)*head;
    }

    private bool classicFight;
    private Quaternion classicLevel;
    private float classicFloor;
    private void ApplyClassicPose(Camera source,Camera output)
    {
        var origin=source.transform.position;
        var aim=source.transform.rotation;
        if(output==_xrWorldCamera)
        {
            var pm=GameManager.GetPlayerManagerComponent();
            var active=pm && pm.GetControlMode()==PlayerControlMode.Struggle;
            if(active)
            {
                if(!classicFight)classicLevel=Quaternion.Euler(0,aim.eulerAngles.y,0);
                var fight=GameManager.GetPlayerStruggleComponent();
                var actor=fight ? fight.m_PartnerBaseAi : null;
                var player=GameManager.GetPlayerTransform();
                classicFloor=float.NegativeInfinity;
                if(actor && player)
                {
                    var ground=actor.transform.position;
                    var direction=Vector3.ProjectOnPlane(ground-player.position,Vector3.up);
                    if(!classicFight && direction.sqrMagnitude>.16f)
                        classicLevel=Quaternion.LookRotation(direction,Vector3.up);
                    if((ground-origin).sqrMagnitude<16f && Mathf.Abs(ground.y-player.position.y)<.8f)
                        classicFloor=ground.y+.145f;
                }
                // Rest the view on the shoulder axis when the authored camera
                // crosses the zenith. Physical head motion remains relative to
                // that axis even while looking up during the native animation.
                var front=aim*Vector3.forward;
                var shoulder=classicLevel*Vector3.right;
                var levelUp=Vector3.Cross(front,shoulder);
                aim=levelUp.sqrMagnitude>.01f ? Quaternion.LookRotation(front,levelUp)
                    : Quaternion.FromToRotation(classicLevel*Vector3.forward,front)*classicLevel;
            }
            classicFight=active;
        }
        CacheP0LatePoseBase(output,origin,aim);
        if(!ReadTitleHead(out var p,out var q))
        {
            output.transform.SetPositionAndRotation(origin,aim);
            return;
        }
        if(!_trackingOriginCaptured)
        {
            classicConsumedYaw=0f;
            _trackingOriginPosition=p;
            _trackingOriginRotation=Quaternion.Euler(0,q.eulerAngles.y,0);
            _trackingOriginCaptured=true;
            LoggerInstance.Msg($"VR-VIEW origin={p} heading={_trackingOriginRotation.eulerAngles.y:F1}");
        }
        var undo=Quaternion.Inverse(_trackingOriginRotation);
        ClassicPose(output==_xrWorldCamera,origin,aim,undo*(p-_trackingOriginPosition),undo*q,out var eye,out var rotation);
        output.transform.SetPositionAndRotation(eye,rotation);
        if(output==_xrWorldCamera)RecordP0AppliedWorldPose(p,q,output);
    }

    private int classicWidth,classicHeight;
    private float classicResizeAt;

    // The title has a separate target. In gameplay only replace our own
    // target after a stable window size, never during a transient minimize.
    private void CheckClassicSize()
    {
        if(_titleActive || !_sessionFocused || !_menuMaterial || !_menuTexture)return;
        int w=Screen.width,h=Screen.height;
        if(w==_menuTexture.width && h==_menuTexture.height){
            classicWidth=classicHeight=0;
            return;
        }
        float now=Time.unscaledTime;
        if(w<320 || h<200 || w>SystemInfo.maxTextureSize || h>SystemInfo.maxTextureSize)return;
        if(w!=classicWidth || h!=classicHeight){
            classicWidth=w;classicHeight=h;classicResizeAt=now+.25f;return;
        }
        if(now<classicResizeAt)return;
        classicResizeAt=now+5f;
        var old=_menuTexture;
        RenderTexture next=null;
        try{
            next=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32){name="TLDVR-Menu-Capture"};
            if(!next.Create())return;
            if(old.IsCreated()){
                var active=RenderTexture.active;
                try{Graphics.Blit(old,next);}finally{RenderTexture.active=active;}
            }
            _desktopUiCamera.targetTexture=next;
            _menuMaterial.mainTexture=next;
            _menuTexture=next;
            next=null;
            _nextCaptureCheck=0;
            UnityEngine.Object.Destroy(old);
        }catch{
            if(next && _desktopUiCamera && _desktopUiCamera.targetTexture==next)
                _desktopUiCamera.targetTexture=old;
        }finally{if(next)UnityEngine.Object.Destroy(next);}
    }

    // A native hover dot is separate from the click-and-hold ring. Avoid
    // changing alpha since the game animates it, including on target loss.
    private UISprite classicHiddenDot;
    private void ReleaseClassicDot()
    {
        try {
            if(classicHiddenDot && !classicHiddenDot.enabled)classicHiddenDot.enabled=true;
        }catch{}
        classicHiddenDot=null;
    }

    private void UpdateClassicDot(bool menu)
    {
        try {
            if(!viewOnly || menu || vrOpen || !_sessionFocused || _p5LoadingPresentationActive ||
               _titleActive || vrPrefs.ShowInteractionDot){
                if(classicHiddenDot is not null)ReleaseClassicDot();
                return;
            }
            var pm=GameManager.GetPlayerManagerComponent();
            var hud=InterfaceManager.GetPanel<Panel_HUD>();
            var dot=hud ? hud.m_Sprite_Crosshair : null;
            var hold=hud ? hud.m_Sprite_CrosshairClickHold : null;
            var item=pm ? pm.m_ItemInHands : null;
            if(!pm || !dot || !dot.gameObject.activeInHierarchy || !hud.m_PreviousItemUnderCrosshairs ||
               pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress || pm.IsInspectModeActive() ||
               (item && (item.m_GunItem || item.m_BowItem)) ||
               (hold && hold.enabled && hold.gameObject.activeInHierarchy)){
                ReleaseClassicDot();return;
            }
            if(classicHiddenDot!=dot)ReleaseClassicDot();
            if(dot.enabled){
                classicHiddenDot=dot;
                dot.enabled=false;
            }
        }catch{ReleaseClassicDot();}
    }

    private ClassicPointer classicPointer;

    private void ClassicCursor(bool menu)
    {
        if(!_menuCursor)return;
        ShowClassicCursor(menu,Input.mousePosition);
    }

    private void ShowClassicCursor(bool menu,Vector3 point)
    {
        bool active=(menu || vrOpen) && _sessionFocused && !_p5LoadingPresentationActive;
        bool inside=ClassicPointer.Inside(point.x,point.y,Screen.width,Screen.height);
        if(!inside && vrDrag<0)active=false;
        if(vrOpen && classicKeyFocus)active=false;
        bool visible=classicPointer.Show(active,active && Utils.IsGamepadActive(),
            point.x,point.y,active && (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) ||
            Input.GetMouseButtonDown(1) || Input.mouseScrollDelta.sqrMagnitude>0));
        if(_menuCursor.activeSelf!=visible)_menuCursor.SetActive(visible);
        if(!visible)return;
        var uv=ClassicUv(point);
        float aspect=_menuQuad.transform.localScale.x/Mathf.Max(.001f,_menuQuad.transform.localScale.y);
        float w=ClassicPointer.Width(aspect), h=w*aspect;
        // The black tip, not the centre of the icon, follows the native click.
        var tip=ClassicPointer.Tip;
        _menuCursor.transform.localScale=new Vector3(w,h,1);
        _menuCursor.transform.localPosition=new Vector3(
            uv.x-.5f+(.5f-tip)*w,uv.y-.5f-(.5f-tip)*h,-.005f);
    }

    private static Vector2 ClassicUv(Vector3 p)=>new(
        Mathf.Clamp01(p.x/Mathf.Max(1,Screen.width)),
        Mathf.Clamp01(p.y/Mathf.Max(1,Screen.height)));

    // Leave all original NGUI layers, UICamera hit masks, hierarchy and update
    // methods intact. The original WeaponView is a separate coordinate space.
    // Present the game's UI on its last pass, after both weapon and scene.
    private void ClassicUi()
    {
        if(!_desktopUiCamera || !_xrWorldCamera || !_worldCamera)return;
        if(!_menuQuad || !_menuTexture)EnsureMenuCapture();
        if(!_menuQuad || !_menuTexture)return;
        CheckClassicSize();
        RecoverMenuCapture();
        if(!_desktopUiCamera.enabled || _desktopUiCamera.targetTexture!=_menuTexture ||
           _desktopUiCamera.clearFlags!=CameraClearFlags.SolidColor ||
           _desktopUiCamera.stereoTargetEye!=StereoTargetEyeMask.None || _desktopUiCamera.backgroundColor.a!=0)
            EnforceMenuCaptureCamera();
        bool menu=InterfaceManager.IsOverlayActiveImmediate();
        if((menu || mapSurfaceActive) && Time.realtimeSinceStartup>=_nextMenuStateCheckAt){
            _nextMenuStateCheckAt=Time.realtimeSinceStartup+.05f;
            RefreshMapSurface(menu);
        }
        var primary=_weaponCamera && _xrWeaponCamera ? _weaponCamera : _worldCamera;
        var distance=vrPrefs[4]*.01f;
        var width=distance*1.35f*vrPrefs[3]*.01f;
        var height=width*_menuTexture.height/_menuTexture.width;
        var surface=_menuQuad.transform;
        surface.localScale=new Vector3(width,height,1);
        surface.SetPositionAndRotation(primary.transform.position+primary.transform.forward*distance,
            primary.transform.rotation);
        if(!_menuQuad.activeSelf)_menuQuad.SetActive(true);
        UpdateClassicDot(menu);
        ClassicCaption(menu);
        PresentStatusClock(menu);
        PresentClassicBackdrop(menu,width,height);
        ClassicCursor(vrOpen || (menu && !statusOnly) || (!statusOnly && Cursor.visible && Cursor.lockState!=CursorLockMode.Locked));
    }

    // The original UI camera also draws the HUD. Only shade an actual page,
    // leaving the HUD, status clock, native pointer and hit coordinates alone.
    private bool classicPage;
    private float classicPageCheck;
    private Transform classicPicker;
    private void PresentClassicBackdrop(bool menu,float width,float height)
    {
        try {
            if(!menu || statusOnly){
                classicPage=false;
                classicPicker=null;
                classicPageCheck=0;
            }else if(Time.unscaledTime>=classicPageCheck){
                classicPageCheck=Time.unscaledTime+.05f;
                var picker=InterfaceManager.GetPanel<Panel_ActionPicker>();
                classicPicker=picker && picker.IsEnabled() ? picker.transform : null;
                classicPage=!classicPicker && (vrOpen ||
                    InterfaceManager.GetPanel<Panel_Log>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_Map>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_Inventory>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_Clothing>()?.IsEnabled()==true ||
#if !WINTERMUTE
                    InterfaceManager.GetPanel<Panel_RecipeBook>()?.IsEnabled()==true ||
#endif
                    InterfaceManager.GetPanel<Panel_Crafting>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_FeedFire>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_FireStart>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_Cooking>()?.IsEnabled()==true ||
#if !WINTERMUTE
                    InterfaceManager.GetPanel<Panel_CookWater>()?.IsEnabled()==true ||
#endif
                    InterfaceManager.GetPanel<Panel_OptionsMenu>()?.IsEnabled()==true ||
                    InterfaceManager.GetPanel<Panel_PauseMenu>()?.IsEnabled()==true);
                if(classicPicker)layoutAfter=Time.frameCount+2;
            }
            if(!classicPage && !classicPicker){
                if(_menuBackdrop && _menuBackdrop.activeSelf)_menuBackdrop.SetActive(false);
                return;
            }
            if(!_menuBackdrop)EnsureMenuBackdrop();
            if(!_menuBackdrop || !_menuBackdropMaterial)return;
            RoundOverlay(width,height);
            if(classicPicker){
                FireContrast(InterfaceManager.GetPanel<Panel_ActionPicker>());
                return;
            }
            var back=_menuBackdrop.transform;
            if(back.localScale!=Vector3.one){
                back.localScale=Vector3.one;
                back.localPosition=Vector3.forward*.005f;
                if(floatingPanel)_menuBackdrop.GetComponent<MeshFilter>().sharedMesh=floatingPanel;
                _menuBackdropMaterial.color=new Color(0,0,0,.72f);
            }
            if(!_menuBackdrop.activeSelf)_menuBackdrop.SetActive(true);
        }catch{
            if(_menuBackdrop)_menuBackdrop.SetActive(false);
            classicPageCheck=Time.unscaledTime+1f;
        }
    }
}
