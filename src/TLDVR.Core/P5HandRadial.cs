using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private GameObject _handRadial;
    private Mesh _handRadialMesh;
    private Camera _handRadialCamera;
    private CommandBuffer _handRadialDraw;
    private HandRadialCompositor _handRadialMaterials;
    private int _handRadialSide;
    private int _pendingHandRadialSide;
    private float _handRadialButtonAt = float.NegativeInfinity;
    private Vector3 _handRadialOrigin;
    private Quaternion _handRadialBasis;
    private bool _handRadialFault;
    private bool _handRadialHasOrigin;
    private bool _handRadialHasOtherPanel;
    private bool _handRadialTriggerReady;
    private bool _handRadialClosing;
    private Vector3 wheelHome, wheelDrift;
    private Transform wheelTitle;
    private Vector3 wheelTitleLocal;
    private Vector3 wheelScale;
    private GameObject wheelTime;
    private bool wheelTimeActive;
    private readonly List<UIWidget> wheelLegend=new();
    private Quaternion wheelFacing;
    private int _handRadialSector = -1;

    private bool HandRadialOwnsOverlay => _handRadialSide != 0 || _handRadialClosing;

    private void NoteHandRadialButton(bool left)
    {
        if (_handRadialSide != 0 || !_sessionFocused
            || !(left ? _leftControllerTracked : _rightControllerTracked)) return;
        int side = left ? -1 : 1;
        float now = Time.unscaledTime;
        if (_pendingHandRadialSide != side || now - _handRadialButtonAt > .35f)
            _nextMenuStateCheckAt = 0f;
        _pendingHandRadialSide = side;
        _handRadialButtonAt = now;
    }

    private Transform TrackedHandRadialAnchor()
    {
        if (!_sessionFocused) return null;
        return _handRadialSide < 0 ? (_leftControllerTracked ? _leftControllerAnchor : null)
            : (_rightControllerTracked ? _rightControllerAnchor : null);
    }

    private void UpdateHandRadialPresentation(bool menuOpen, bool refreshMenuPanels)
    {
        if (_handRadialFault || !_radialPointerInstalled || _radialPointerFault)
        {
            if (HandRadialOwnsOverlay) LeaveHandRadial();
            return;
        }
        try
        {
            var panel = menuOpen ? InterfaceManager.GetPanel<Panel_ActionsRadial>() : null;
            // Inventory, pause and other native panels keep the original overlay
            // even if the native wheel is still registered underneath them.
            bool wheelActive = panel != null && panel.IsEnabled() && !panel.m_IsExiting;
            // Read the cached panels immediately when the native wheel starts to exit.
            if (refreshMenuPanels || (_handRadialSide != 0 && !wheelActive))
                _handRadialHasOtherPanel = menuOpen && (panel != null || HandRadialOwnsOverlay)
                    && _vrMenuPanels.Any(p => p.Panel != null && p.Panel.name != "Panel_ActionsRadial" && p.IsOpen);
            bool wheelOnly = wheelActive && !_handRadialHasOtherPanel;
            if (!wheelOnly)
            {
                if (_handRadialSide != 0)
                    LeaveHandRadial(keepFlatHidden: menuOpen && !_handRadialHasOtherPanel);
                else if (_handRadialClosing && (!menuOpen || _handRadialHasOtherPanel))
                    LeaveHandRadial();
                return;
            }
            if (_handRadialSide == 0)
            {
                if (Time.unscaledTime - _handRadialButtonAt > .35f || _pendingHandRadialSide == 0) return;
                EnsureHandRadial();
                _handRadialClosing = false;
                _handRadialSide = _pendingHandRadialSide;
                radialStickGeneration=int.MinValue;
                radialToggle=default;
                _radialButtonWasDown = true;
                _radialAcceptedSector = -1;
                ReleaseP5MenuMouse();
                SetFlatRadialVisibility(false);
            }

            var hand = TrackedHandRadialAnchor();
            _handRadial.SetActive(hand != null);
            if (hand == null)
            {
                _handRadialDraw.Clear();
                _handRadialHasOrigin = false;
                radialStickGeneration=int.MinValue;
                _handRadialTriggerReady = false;
                _handRadialSector = -1;
                return;
            }
            bool newOrigin = !_handRadialHasOrigin || _handRadialCamera != _xrWorldCamera;
            if (newOrigin)
            {
                _handRadialOrigin = hand.position;
                if(!wheelTitle && panel.m_SegmentLabel){
                    wheelTitle=panel.m_SegmentLabel.transform;
                    wheelTitleLocal=wheelTitle.localPosition;
                    wheelScale=wheelTitle.localScale;
                    wheelTitle.localPosition=Vector3.Scale(wheelTitleLocal,new Vector3(1,.72f,1));
                }
                if(!wheelTime && panel.m_TimeWidgetPos){
                    wheelTime=panel.m_TimeWidgetPos;
                    wheelTimeActive=wheelTime.activeSelf;
                }
                var eye = _xrWorldCamera.transform;
                // The opening grip defines the centre. Leave it there while
                // the same hand moves to a sector, also in the next level.
                var ray=_handRadialOrigin-eye.position;
                var facing=Vector3.ProjectOnPlane(eye.forward,Vector3.up);
            if(facing.sqrMagnitude<.001f)facing=Vector3.Cross(eye.right,Vector3.up);
            facing.Normalize();
            _handRadialBasis=Quaternion.LookRotation(facing,Vector3.up);
            var depth=Mathf.Max(.30f,Vector3.Dot(ray,facing)-.035f);
            var centre=eye.position+depth*facing+Vector3.ClampMagnitude(Vector3.ProjectOnPlane(ray,facing)*Mathf.Clamp(depth/Mathf.Max(.20f,Vector3.Dot(ray,facing)), .65f,1.10f),.49f);
            // Centre the visual on the rendered hand once, without
                // letting glove changes or finger motion steer the input.
                var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==(_handRadialSide>0)
                    && IsGameObjectActive(v.HandObject));
                if(visual?.PoseRenderer!=null && ray.sqrMagnitude>.0001f){
                    var shift=Vector3.ProjectOnPlane(visual.PoseRenderer.bounds.center-_handRadialOrigin,ray);
                    if(shift.sqrMagnitude<.015f)centre+=Vector3.ClampMagnitude(shift,.02f);
                }
                // Lift the visual once, by one icon radius plus the projected
                // palm. Keep the actual gesture origin under the controller.
                // Use the opposite clearance only for an already raised hand.
                float clearance=.060f;
                bool high=Vector3.Dot(centre-eye.position,eye.up)>.24f*depth;
                centre+=Vector3.up*(high?-clearance:clearance)+facing*.125f;
                // Keep the panel plumb even if the opening hand is well below eye level.
                _handRadial.transform.SetPositionAndRotation(
                    wheelHome=centre, wheelFacing=Quaternion.RotateTowards(_handRadialBasis,
                    Quaternion.LookRotation(centre-eye.position, Vector3.up),5f));
                wheelDrift=Vector3.zero;
                // The native icons sit at 1/9 of the capture height. Keep
                // those targets outside the palm's silhouette at selection.
                var scale=1.25f*Mathf.Min(1.13f,1.23f*depth)*(depth+.125f)/(depth+.05f);
                _handRadial.transform.localScale=Vector3.one*scale;
                _handRadialHasOrigin = true;
            }
            if(!newOrigin){
                // Filter only the picture. Keep the angular selection reference fixed.
                var offset=Quaternion.Inverse(_handRadialBasis)*(hand.position-_handRadialOrigin);
                var desired=vrPrefs.RadialStick?Vector3.zero:Vector3.ClampMagnitude(new Vector3(offset.x,offset.y,0)*26f,3.8f);
                wheelDrift=Vector3.Lerp(wheelDrift,desired,1f-Mathf.Exp(-11f*Time.unscaledDeltaTime));
                var axis=new Vector3(-wheelDrift.y,wheelDrift.x,0);
                _handRadial.transform.SetPositionAndRotation(wheelHome,
                    wheelFacing*Quaternion.AngleAxis(wheelDrift.magnitude,
                        axis.sqrMagnitude>1e-8f?axis.normalized:Vector3.right));
            }
            if(wheelTime && wheelTime.activeSelf)wheelTime.SetActive(false);
            if(wheelTitle){
                // TLD reuses the segment heading for the waiting sub-menu. Keep the
                // original pivot, cap transient tween scale on the hand projection.
                wheelTitle.localPosition=Vector3.Scale(wheelTitleLocal,new Vector3(1,.72f,1));
                var scaleNow=wheelTitle.localScale;
                if(scaleNow.sqrMagnitude>wheelScale.sqrMagnitude*1.04f)wheelTitle.localScale=wheelScale;
            }
            if(_handRadialSide!=0 && !_handRadialHasOtherPanel)SetFlatRadialVisibility(false);
            if((newOrigin || refreshMenuPanels) && panel.m_ButtonLegendContainer?.m_ButtonLegendParent is { } legend && legend){
                foreach(var widget in legend.GetComponentsInChildren<UIWidget>(true))
                    if(widget && !wheelLegend.Contains(widget))wheelLegend.Add(widget);
            }
            foreach(var widget in wheelLegend)if(widget && widget.enabled)LeaseP5HudWidget(widget,true);
            RefreshHandRadialDraw();
            if (!(_handRadialSide < 0 ? _leftTriggerHeld : _rightTriggerHeld)) _handRadialTriggerReady = true;
        }
        catch (Exception error)
        {
            _handRadialFault = true;
            LeaveHandRadial();
            LoggerInstance.Warning("Handradial presentation unavailable: " + error.Message);
        }
    }

    private RadialToggle radialToggle;
    private int radialStickGeneration=int.MinValue;
    private bool RadialOwnsStick(bool right) => vrPrefs.RadialStick &&
        _handRadialSide==(right?1:-1) && !_handRadialHasOtherPanel;

    private int HandRadialIndex()
    {
        var hand = TrackedHandRadialAnchor();
        if (!_handRadialHasOrigin || hand == null) return _handRadialSector = -1;
        if(vrPrefs.RadialStick){
            bool right=_handRadialSide>0;
            bool readable=right?_p5LookStickReadable:_p5WalkStickReadable;
            if(!readable || !_sessionFocused)radialStickGeneration=int.MinValue;
            var axis=ReadP5FocusedStick(right?_rightControllerStick:_leftControllerStick,.22f,
                readable,ref radialStickGeneration);
            _handRadialSector=HandRadialSelection.FromStick(axis.x,axis.y,_handRadialSector);
            // Require a return to neutral before walking or turning after selection.
            if(right)_p5LookArmedGeneration=int.MinValue;
            else _p5WalkArmedGeneration=int.MinValue;
        }else{
            var offset = Quaternion.Inverse(_handRadialBasis) * (hand.position - _handRadialOrigin);
            _handRadialSector=HandRadialSelection.FromDisplacement(offset.x,offset.y,_handRadialSector);
        }
        // Releasing on the same sector after entering a submenu is a new
        // selection once the player has moved away from that sector.
        if(_handRadialSector!=_radialAcceptedSector)_radialAcceptedSector=-1;
        return _handRadialSector;
    }

    private bool _radialButtonWasDown, _radialRelease, _radialKeepSubmenu;
    private int _radialAcceptedSector = -1;

    private bool HoldRadialForSelection(bool held)
    {
        if(vrPrefs.RadialStick && _handRadialSide<0)
            return radialToggle.KeepOpen(held,TrackedHandRadialAnchor()!=null && !_handRadialHasOtherPanel);
        if(held){
            if(!_radialButtonWasDown)_radialAcceptedSector=-1;
            _radialButtonWasDown=true;
            _radialKeepSubmenu=false;
            return true;
        }
        if(!TrackedHandRadialAnchor())return false;
        if(_radialButtonWasDown){
            _radialButtonWasDown=false;
            int index=HandRadialIndex();
#if !WINTERMUTE
            _radialRelease=(index>=0 && index!=_radialAcceptedSector) ||
                (index<0 && roomArm && roomArm.gameObject.activeInHierarchy &&
                 roomArm.m_Sprite?.spriteName=="ico_SafehouseCustomization" &&
                 InterfaceManager.GetPanel<Panel_ActionsRadial>()?.m_Queue?.Count==2);
#else
            _radialRelease=index>=0 && index!=_radialAcceptedSector;
#endif
        }
        return _radialRelease || _radialKeepSubmenu;
    }

    private bool HandRadialConfirmPressed() => !radialToggle.Closing && _handRadialTriggerReady && _handRadialHasOrigin &&
        TrackedHandRadialAnchor() != null &&
        (_handRadialSide < 0 ? _leftTriggerPressedThisFrame : _rightTriggerPressedThisFrame);

    private bool KeepLooseItemDuringHandRadial(PhysicalHandGrabState hand, bool tracked, bool gripping) =>
        _handRadialSide == (hand.Right ? -1 : 1)
        && tracked && gripping && !_inspectModeActive
        && hand.HeldItem != null && hand.NativeEquippedItem == null && !hand.NativeReleasePending;

    private void EnsureHandRadial()
    {
        if (_handRadial != null) return;
        _handRadialMaterials = new HandRadialCompositor(_menuTexture);
        _handRadialMesh = HandRadialCompositor.CreateQuad((float)_menuTexture.width / _menuTexture.height);
        _handRadialDraw = new CommandBuffer { name = "TLDVR Actions Radial" };
        _handRadial = new GameObject("TLDVR-HandRadial") { layer = VrUiLayer };
        _handRadial.SetActive(false);
    }

    private void RefreshHandRadialDraw()
    {
        var transform = _handRadial.transform.localToWorldMatrix;
        _handRadialDraw.Clear();
        // Clip the native desktop corner readouts outside the centre
        // panel. Keep native label positions and aspect, including long names.
        var window=transform*Matrix4x4.Scale(new Vector3(
            Mathf.Min(.43f,1.20f*_menuTexture.height/_menuTexture.width),.80f,1));
        _handRadialMaterials.Begin(_handRadialDraw, _handRadialMesh, window);
        // The carried menu sits just in front of the opening grip. Drawing
        // the entire hand silhouette into its stencil would hide selectable
        // sectors even when the menu itself is closer to the eye.
        // NGUI reuses and updates its meshes and font/material draw calls
        // during submenu transitions. Composite its finished native camera
        // output as a single texture so vertices can never sample a stale atlas.
        _handRadialMaterials.End(_handRadialDraw,_handRadialMesh,transform);

        if(_menuCursor && _menuCursor.activeSelf)_menuCursor.SetActive(false);
        if (_handRadialCamera == _xrWorldCamera) return;
        DetachHandRadialDraw();
        _xrWorldCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _handRadialDraw);
        _handRadialCamera = _xrWorldCamera;
    }

    private void DrawHandRadialMask(Renderer renderer, HandRadialCompositor mask = null, CommandBuffer buffer = null)
    {
        if (renderer == null || !renderer.enabled || renderer.forceRenderingOff
            || !renderer.gameObject.activeInHierarchy || renderer.gameObject.layer != MotionHandsLayer
            || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return;

        var skinned = renderer.TryCast<SkinnedMeshRenderer>();
        var mesh = skinned != null ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh != null) (mask ?? _handRadialMaterials).Mask(buffer ?? _handRadialDraw, renderer, mesh.subMeshCount);
    }

    private void DetachHandRadialDraw()
    {
        if (_handRadialCamera != null)
            _handRadialCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _handRadialDraw);
        _handRadialCamera = null;
    }

    private void SetFlatRadialVisibility(bool visible)
    {
        if (_menuQuad != null) _menuQuad.GetComponent<MeshRenderer>().enabled = visible;
        if (_menuBackdrop != null) _menuBackdrop.SetActive(visible && !deathBackground);
        if (_menuCursor != null) _menuCursor.SetActive(visible);
        if (!visible && _rightControllerRay != null) _rightControllerRay.enabled = false;
    }

    private void LeaveHandRadial(bool keepFlatHidden = false)
    {
        foreach(var widget in wheelLegend)LeaseP5HudWidget(widget,false);
        wheelLegend.Clear();
        if(wheelTitle){wheelTitle.localPosition=wheelTitleLocal;wheelTitle.localScale=wheelScale;}
        if(wheelTime)wheelTime.SetActive(wheelTimeActive);
        wheelTitle=null;wheelTime=null;
        _radialButtonWasDown=_radialRelease=_radialKeepSubmenu=false;
        _handRadialSide = 0;
        _handRadialClosing = keepFlatHidden;
        _handRadialSector = -1;
        _handRadialHasOrigin = false;
        _handRadialTriggerReady = false;
        _pendingHandRadialSide = 0;
        _handRadialButtonAt = float.NegativeInfinity;
        DetachHandRadialDraw();
        _handRadialDraw?.Clear();
        if (_handRadial != null) _handRadial.SetActive(false);
        SetFlatRadialVisibility(!keepFlatHidden);
        _p5MenuRequiresNeutral = true;
    }

    private void DestroyHandRadial()
    {
        LeaveHandRadial();
        if (_handRadial != null) UnityEngine.Object.Destroy(_handRadial);
        if (_handRadialMesh != null) UnityEngine.Object.Destroy(_handRadialMesh);
        _handRadialDraw?.Dispose();
        _handRadialMaterials?.Dispose();
        _handRadial = null;
        _handRadialMesh = null;
        _handRadialDraw = null;
        _handRadialMaterials = null;
    }
}
