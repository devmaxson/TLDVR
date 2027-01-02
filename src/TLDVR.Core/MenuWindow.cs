using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private WindowSizeChange pendingWindow;
    private bool waitingOnWindow;

    private bool WindowMatchesCapture()
    {
        if(viewOnly)return true;
        var target=_titleActive?_titleFrame:_menuTexture;
        return !target || (target.width==Screen.width && target.height==Screen.height);
    }

    private void CheckMenuWindow()
    {
        if(viewOnly || _titleActive || !_sessionFocused || !_menuTexture || !_desktopUiCamera || !_menuMaterial)return;
        int w=Screen.width,h=Screen.height;
        if(w==_menuTexture.width && h==_menuTexture.height){
            if(waitingOnWindow){waitingOnWindow=false;pendingWindow=default;ResetP5MenuInputForFocus();}
            return;
        }
        if(!waitingOnWindow){waitingOnWindow=true;ResetP5MenuInputForFocus();}
        if(!pendingWindow.Ready(w,h,_menuTexture.width,_menuTexture.height,SystemInfo.maxTextureSize,Time.realtimeSinceStartup))return;
        var old=_menuTexture;
        var oldMesh=_handRadialMesh;
        RenderTexture next=null;
        Mesh mesh=null;
        var scale=_menuQuad.transform.localScale;
        var cursor=_menuCursor?_menuCursor.transform.localScale:Vector3.one;
        try{
            next=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32){name="TLDVR-Menu-Capture"};
            if(!next.Create() || next.width!=w || next.height!=h)return;
            if(oldMesh)mesh=HandRadialCompositor.CreateQuad((float)w/h);
            if(old.IsCreated()){
                var active=RenderTexture.active;
                try{Graphics.Blit(old,next);}finally{RenderTexture.active=active;}
            }
            // Preserve the world anchor and user size. Only the pixel aspect changes.
            var size=new Vector3(scale.x,scale.x*h/w,scale.z);
            _desktopUiCamera.targetTexture=next;
            _menuMaterial.mainTexture=next;
            if(deathSurface)deathSurface.mainTexture=next;
            _handRadialMaterials?.SetCapture(next);
            _menuTexture=next;
            _handRadialMesh=mesh;
            _menuQuad.transform.localScale=size;
            if(_menuCursor)_menuCursor.transform.localScale=new Vector3(cursor.x,cursor.y*scale.y/size.y,cursor.z);
            if(mesh && _handRadialSide!=0 && _handRadial && _handRadial.activeSelf)RefreshHandRadialDraw();
            if(enlarged)nativeSize.y=nativeSize.x*h/w;
            RoundOverlay(size.x,size.y);
        }catch(Exception e){
            _menuTexture=old;
            _handRadialMesh=oldMesh;
            _menuQuad.transform.localScale=scale;
            if(_menuCursor)_menuCursor.transform.localScale=cursor;
            _desktopUiCamera.targetTexture=old;
            _menuMaterial.mainTexture=old;
            if(deathSurface)deathSurface.mainTexture=old;
            _handRadialMaterials?.SetCapture(old);
            LoggerInstance.Warning("VR menu resize deferred: "+e.Message);
            return;
        }finally{
            if(_menuTexture==old){
                if(next)Object.Destroy(next);
                if(mesh)Object.Destroy(mesh);
            }
        }
        // The native resize callback can run before our new target exists.
        // Re-evaluate the HUD scale and anchored menus against the final camera.
        try{
            var roots=Il2Cpp.UIRoot.list;
            if(roots!=null)for(int i=0;i<roots.Count;i++){
                var root=roots[i];
                if(root && root.isActiveAndEnabled)root.UpdateScale(true);
            }
            Il2Cpp.UICamera.onScreenResize?.Invoke();
        }catch(Exception e){LoggerInstance.Warning("VR menu layout refresh: "+e.Message);}
        if(oldMesh)Object.Destroy(oldMesh);
        Object.Destroy(old);
        waitingOnWindow=false;
        pendingWindow=default;
        ResetP5MenuInputForFocus();
        LoggerInstance.Msg($"VR menu capture resized to {w}x{h}");
    }
}
