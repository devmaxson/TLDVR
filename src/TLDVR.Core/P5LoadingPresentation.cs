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

    // The native panel remains the authority for loading, quote visibility,
    // Continue, and fade completion. Use the existing NGUI capture to present
    // that panel, with a full stereo blackout behind it during the hold.
    private bool PresentP5NativeLoading()
    {
        var panel=_p5LoadingPanel;
        try
        {
            if(viewOnly || panel==null || panel==_p5LoadingPresentationFault ||
                !panel.gameObject.activeInHierarchy || !panel.IsEnabled())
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
                var openingEye=camera.transform;
                var yaw=Quaternion.Euler(0f,openingEye.eulerAngles.y,0f);
                _menuQuad.transform.SetPositionAndRotation(openingEye.position+yaw*Vector3.forward*1.6f,yaw);
                _menuQuad.SetActive(true);
                _p5LoadingPresentationActive=true;
                LoggerInstance.Msg($"P5-NEWGAME loading-presentation begin frame={Time.frameCount} nativePanel={root.GetInstanceID()} captureLayer={MenuCaptureLayer}");
            }

            var view=camera.transform;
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
        _p5LoadingPresentationActive=false;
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
