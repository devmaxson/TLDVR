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
        eye=origin+heading*position;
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

    private void ClassicCursor(bool menu)
    {
        if(!_menuCursor)return;
        var visible=menu && _sessionFocused && !Utils.IsGamepadActive();
        if(_menuCursor.activeSelf!=visible)_menuCursor.SetActive(visible);
        if(!visible)return;
        var mouse=Input.mousePosition;
        _menuCursor.transform.localPosition=new Vector3(
            Mathf.Clamp01(mouse.x/Mathf.Max(1f,Screen.width))-.5f,
            Mathf.Clamp01(mouse.y/Mathf.Max(1f,Screen.height))-.5f,-.004f);
    }

    // Leave all original NGUI layers, UICamera hit masks, hierarchy and update
    // methods intact. The original WeaponView is a separate coordinate space.
    // Present the game's UI on its last pass, after both weapon and scene.
    private void ClassicUi()
    {
        if(!_desktopUiCamera || !_xrWorldCamera || !_worldCamera)return;
        if(!_menuQuad || !_menuTexture)EnsureMenuCapture();
        if(!_menuQuad || !_menuTexture)return;
        EnforceMenuCaptureCamera();
        bool menu=InterfaceManager.IsOverlayActiveImmediate();
        var primary=_weaponCamera && _xrWeaponCamera ? _weaponCamera : _worldCamera;
        var distance=vrPrefs[4]*.01f;
        var width=distance*1.35f*vrPrefs[3]*.01f;
        var height=width*_menuTexture.height/_menuTexture.width;
        var surface=_menuQuad.transform;
        surface.localScale=new Vector3(width,height,1);
        surface.SetPositionAndRotation(primary.transform.position+primary.transform.forward*distance,
            primary.transform.rotation);
        if(!_menuQuad.activeSelf)_menuQuad.SetActive(true);
        ClassicCursor(menu);
    }
}
