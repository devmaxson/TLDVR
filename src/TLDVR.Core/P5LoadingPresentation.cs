using System;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private Panel_Loading _p5LoadingPanel;
    private Panel_Loading _p5LoadingPresentationFault;
    private GameObject _p5LoadingBackdrop;
    private Material _p5LoadingBackdropMaterial;
    private bool _p5LoadingPresentationActive;
    private bool _p5LoadingAnchored;
    private float _p5LoadingStableSince;
    private Vector3 _p5LoadingBasePosition;
    private Quaternion _p5LoadingBaseRotation;

    // The native panel remains the authority for loading, quote visibility,
    // Continue, and fade completion. Use the existing NGUI capture to present
    // that panel, with a full stereo blackout behind it during the hold.
    private bool PresentP5NativeLoading()
    {
        var panel=_p5LoadingPanel;
        try
        {
            if(viewOnly || (!guideAccepted && (panel==null || panel==_p5LoadingPresentationFault ||
                !panel.gameObject.activeInHierarchy || !panel.IsEnabled())))
            {
                EndP5LoadingPresentation();
                return false;
            }
            var camera=_xrWorldCamera;
            if(camera==null || _menuQuad==null || _menuTexture==null ||
                !TryGetStereoUnionProjection(camera,out var fov,out var aspect))return false;

            if(!_p5LoadingPresentationActive)
            {
                var root=panel.transform;
                if(!_vrMenuPanels.Any(s=>s.Panel==root))
                    _vrMenuPanels.Add(new VrPanelState(root,ResolveGameAssembly()));
                SetLayerRecursively(root,MenuCaptureLayer);
                EnsureP5LoadingBackdrop();
                ConfigureVrOverlay();
                ReleaseControllerMenuMouse();
                ResetMenuPointerSmoothing();
                _menuWasOpen=true;
                _menuQuad.SetActive(false);
                _p5LoadingStableSince=-1f;
                _p5LoadingPresentationActive=true;
                LoggerInstance.Msg($"P5-NEWGAME loading-presentation begin frame={Time.frameCount} nativePanel={root.GetInstanceID()} captureLayer={MenuCaptureLayer}");
            }

            var view=camera.transform;
            if(!guideAccepted)AnchorP5LoadingWhenReady(panel,view);
            if(_rightControllerRay!=null)_rightControllerRay.enabled=false;
            if(_menuCursor!=null&&_menuCursor.GetComponent<Renderer>() is { } cursor)cursor.enabled=false;
            var backdrop=_p5LoadingBackdrop.transform;
            if(backdrop.parent!=view)backdrop.SetParent(view,false);
            float depth=Mathf.Max(.22f,2*camera.nearClipPlane);
            float height=2*depth*Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
            backdrop.localPosition=Vector3.forward*depth;
            backdrop.localRotation=Quaternion.identity;
            backdrop.localScale=new Vector3(height*aspect+Mathf.Abs(camera.stereoSeparation)+.18f,height+.16f,1f);
            _p5LoadingBackdrop.SetActive(true);
            ShowTrailGuide(panel,view);
            return true;
        }
        catch(Exception ex)
        {
            _p5LoadingPresentationFault=panel;
            EndP5LoadingPresentation();
            LoggerInstance.Warning("P5 native loading presentation recovered: "+ex.Message);
            return false;
        }
    }

    private void AnchorP5LoadingWhenReady(Panel_Loading panel, Transform eye)
    {
        // Native loading can still turn and raise the player camera after the
        // capture camera is ready. Qualify the untracked camera base so a real
        // headset turn neither delays anchoring nor moves a visible card.
        if(_p5LoadingAnchored || !_trackingOriginCaptured ||
            _p0LateWorldBaseFrame<Time.frameCount-1)return;
        if(panel.HasPendingSceneLoads)
        {
            _p5LoadingStableSince=-1f;
            return;
        }
        float now=Time.realtimeSinceStartup;
        if(_p5LoadingStableSince<0f ||
            Vector3.SqrMagnitude(_p0LateWorldBasePosition-_p5LoadingBasePosition)>.01f ||
            Quaternion.Angle(_p0LateWorldBaseRotation,_p5LoadingBaseRotation)>3f)
        {
            _p5LoadingStableSince=now;
            _p5LoadingBasePosition=_p0LateWorldBasePosition;
            _p5LoadingBaseRotation=_p0LateWorldBaseRotation;
            return;
        }
        if(now-_p5LoadingStableSince<.18f)return;
        var yaw=Quaternion.Euler(0f,eye.eulerAngles.y,0f);
        _menuQuad.transform.SetPositionAndRotation(eye.position+yaw*Vector3.forward*1.6f,yaw);
        _menuQuad.SetActive(true);
        _p5LoadingAnchored=true;
        LoggerInstance.Msg($"P5-NEWGAME loading-anchor ready frame={Time.frameCount}");
    }

    private void EnsureP5LoadingBackdrop()
    {
        if(_p5LoadingBackdrop!=null)return;
        var shader=Shader.Find("UI/Default");
        if(shader==null)throw new InvalidOperationException("Missing UI shader");
        _p5LoadingBackdrop=GameObject.CreatePrimitive(PrimitiveType.Quad);
        _p5LoadingBackdrop.name="TLDVR Native Loading Backdrop";
        _p5LoadingBackdrop.layer=VrUiLayer;
        var collider=_p5LoadingBackdrop.GetComponent<Collider>();
        if(collider!=null){collider.enabled=false;UnityEngine.Object.Destroy(collider);}
        _p5LoadingBackdropMaterial=new Material(shader)
        {name="TLDVR Native Loading Backdrop Material",mainTexture=Texture2D.whiteTexture,color=Color.black};
        SetMaterialAlwaysOnTop(_p5LoadingBackdropMaterial);
        _p5LoadingBackdropMaterial.renderQueue=3998;
        _p5LoadingBackdrop.GetComponent<MeshRenderer>().sharedMaterial=_p5LoadingBackdropMaterial;
        _p5LoadingBackdrop.SetActive(false);
    }

    private void EndP5LoadingPresentation()
    {
        if(_p5LoadingBackdrop!=null)_p5LoadingBackdrop.SetActive(false);
        if(!_p5LoadingPresentationActive)return;
        if(guideAccepted || guideOwner || guideRoot || groundMist)RemoveTrailGuide();
        _p5LoadingPresentationActive=false;
        _p5LoadingAnchored=false;
        _menuWasOpen=false;
        _nextMenuStateCheckAt=0f;
        if(_menuQuad!=null)_menuQuad.SetActive(false);
        LoggerInstance.Msg($"P5-NEWGAME loading-presentation end frame={Time.frameCount}");
    }

    private void ReleaseP5LoadingPresentation()
    {
        EndP5LoadingPresentation();
        if(_p5LoadingBackdrop!=null)UnityEngine.Object.Destroy(_p5LoadingBackdrop);
        if(_p5LoadingBackdropMaterial!=null)UnityEngine.Object.Destroy(_p5LoadingBackdropMaterial);
        _p5LoadingBackdrop=null;
        _p5LoadingBackdropMaterial=null;
        _p5LoadingPanel=null;
        _p5LoadingPresentationFault=null;
    }
}
