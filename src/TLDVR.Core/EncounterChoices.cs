using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Keep NGUI's UV coordinates for the touched stock button. Only change
    // the presentation of this one panel, never the default size of other menus.
    private bool _timedPanelLayout;
    private Vector3 _regularQuadScale, _regularBackScale, _regularBackPosition;
    private void TimedPanel(bool active)
    {
        if (_timedPanelLayout == active) return;
        if (_menuQuad == null || _menuBackdrop == null) { _timedPanelLayout=false; return; }
        var back = _menuBackdrop.transform;
        var panel = _menuQuad.transform;
        if (active)
        {
            _regularQuadScale = panel.localScale;
            _regularBackScale = back.localScale;
            _regularBackPosition = back.localPosition;
            panel.localScale = Vector3.Scale(_regularQuadScale, new Vector3(1.34f,1.34f,1f));
            back.localScale = new Vector3(.62f,.34f,1f);
            back.localPosition = new Vector3(0f,-.175f,.005f);
        }
        else
        {
            panel.localScale=_regularQuadScale;
            back.localScale=_regularBackScale;
            back.localPosition=_regularBackPosition;
        }
        _timedPanelLayout=active;
    }

    private P5NativeHudPiece _encounterAction;
    private UIWidget[] _encounterDesktopHints;
    private void LeaveEncounterHints()
    {
        ReleaseEncounterOverlay();
        if (_encounterDesktopHints!=null)
            foreach(var w in _encounterDesktopHints) LeaseP5HudWidget(w,false);
        _encounterDesktopHints=null;
        RestoreP5NativePiece(_encounterAction);
    }

    private void SyncEncounterHints(Panel_HUD hud, Vector3 centre, Quaternion rotation)
    {
        // Read the original choice-specific prompt and hide only the desktop
        // controls. Native damage, selection, progress and accessibility own state.
        if (_encounterDesktopHints==null)
        {
            var widgets=hud.m_StruggleWidget.GetComponentsInChildren<UIWidget>(true);
            _encounterDesktopHints=System.Array.FindAll(widgets.ToArray(),w=>{
                for(var t=w.transform;t!=null && t!=hud.m_StruggleWidget.transform;t=t.parent)
                    if(t.name is "Mouse" or "Gamepad" or "Key")return true;
                return false;
            });
        }
        foreach(var w in _encounterDesktopHints)
            if (w!=null && w.enabled)LeaseP5HudWidget(w,true);
        var label=hud.m_Label_Struggle_Revolver_Shoot_Caption;
        if (hud.m_StruggleRevolverWidget?.activeInHierarchy==true && label!=null && label.gameObject.activeInHierarchy)
        {
            _encounterAction ??= BindP5NativePiece("Struggle-Action",label.transform,Vector2.zero,.21f);
            // The forward paws can cross the top of the defense meter.
            // Put the contextual label in its own row under the native fill.
            PositionP5NativePiece(_encounterAction,centre-rotation*Vector3.up*.056f,rotation,.225f,true);
        }
        else RestoreP5NativePiece(_encounterAction);
    }

    // Only acknowledge the game's extra context after it is actually on screen.
    private static void StruggleOptionalAction(MonoBehaviour __0, ref bool __result)
    {
        var vr=Instance;
        if (vr==null || !vr.HasEncounterControl || !vr._sessionFocused
            || vr._menuWasOpen || !vr._struggleDisplayPlaced || __0==null) return;
        try
        {
            var context=GameManager.GetPlayerStruggleComponent();
            if (context==null || __0!=context || !InputManager.HasContext(context)
                || !context.InStruggleWIthWolf() || vr._p5SpatialNativeHud?.m_StruggleRevolverWidget?.activeInHierarchy!=true) return;
            vr.SampleMotionControllerInput();
            __result=false;
            bool confirm=vr._selectionRight ?
                vr._rightControllerTracked && vr._rightTriggerPressedThisFrame :
                vr._leftControllerTracked && vr._leftTriggerPressedThisFrame;
            if(confirm && Time.unscaledTime>=vr._contextUntil && vr.ContextContact())
            {
                __result=true;
                vr._contextShift=vr._encounterDisplayOffset;
                vr._contextUntil=Time.unscaledTime+.92f;
            }
        }
        catch (System.Exception e)
        {
            if (!vr._struggleInputFaultLogged) vr.LoggerInstance.Warning("Encounter context input unavailable. "+e.Message);
            vr._struggleInputFaultLogged=true;
        }
    }
}
