using UnityEngine;
using Object=UnityEngine.Object;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private Mesh _frontMesh;
    private GameObject _rim;
    private bool _pointLeft,_chosePointer;
    private int _pointerL,_pointerR,_selectL,_selectR;
    private bool _heldL,_heldR,_titleTracked,_titleHeld,_titlePressed;
    private int _titleSample=-1;
    private const float Radius=.041f;

    // Normalised mesh coordinates keep the NGUI inverse mapping exact on resize.
    private static bool InTitleCutout(Vector3 local,Vector3 scale)
    {
        float x=Mathf.Max(0,Radius-(.5f-Mathf.Abs(local.x))*scale.x);
        float y=Mathf.Max(0,Radius-(.5f-Mathf.Abs(local.y))*scale.y);
        return x*x+y*y>Radius*Radius;
    }

    private void TitlePanel(float width,float height)
    {
        if(!_frontMesh)
        {
            _frontMesh=new Mesh {name="Shelter window"};
            _titleOwned.Add(_frontMesh);
            _menuQuad.GetComponent<MeshFilter>().sharedMesh=_frontMesh;
            _rim=TitleObject("TLDVR-Title-Edge");
            var holder=_rim.AddComponent<MeshFilter>();
            var halo=new Mesh{name="Menu ambient glow"};
            holder.sharedMesh=halo;
            _titleOwned.Add(halo);
            halo.vertices=new Vector3[]{new(-.5f,-.5f,0),new(-.5f,.5f,0),new(.5f,.5f,0),new(.5f,-.5f,0)};
            halo.uv=new Vector2[]{new(0,0),new(0,1),new(1,1),new(1,0)};
            halo.triangles=new int[]{0,1,2,2,3,0};
            halo.RecalculateBounds();
            var glow=_rim.AddComponent<MeshRenderer>();
            glow.enabled=TitleRoom.PresentationShader;
            if(glow.enabled)glow.sharedMaterial=TitleEffect(21,2990);
        }
        BuildPanelOutline(_frontMesh,width,height);
        _rim.transform.localPosition=_menuQuad.transform.localPosition+Vector3.forward*.005f;
        _rim.transform.localScale=new Vector3(width+.78f,height+.78f,1);
        if(TitleRoom.PresentationShader)_rim.GetComponent<MeshRenderer>().sharedMaterial.SetVector("_Surface",new Vector4(width,height,0,0));
    }

    private Mesh floatingPanel;
    private Vector2 floatingSize;
    private bool outlineFault;

    private static void BuildPanelOutline(Mesh target,float width,float height,float radius=Radius)
    {
        var verts=new Vector3[37];
        var tex=new Vector2[37];
        var indices=new int[108];
        tex[0]=new Vector2(.5f,.5f);
        for(int i=0;i<36;i++)
        {
            int side=i/9;
            float a=(side+(i%9)/8f)*MathF.PI*.5f;
            float x=(side==0||side==3?1:-1)*(.5f-radius/width)+Mathf.Cos(a)*radius/width;
            float y=(side<2?1:-1)*(.5f-radius/height)+Mathf.Sin(a)*radius/height;
            verts[i+1]=new Vector3(x,y,0);
            tex[i+1]=new Vector2(x+.5f,y+.5f);
            indices[3*i+1]=1+(i+1)%36;
            indices[3*i+2]=i+1;
        }
        target.vertices=verts;target.uv=tex;target.triangles=indices;
        target.RecalculateBounds();
    }

    // Only the two surfaces of the rectangular game window share this mesh.
    // The title retains its own lifetime and halo. UV and ray space stay 1:1.
    private void RoundOverlay(float width,float height)
    {
        if (_titleActive || outlineFault || !_menuQuad || width<Radius*2 || height<Radius*2)return;
        if (floatingPanel && floatingSize.x==width && floatingSize.y==height)return;
        try
        {
            if (!floatingPanel)floatingPanel=new Mesh{name="TLDVR floating window"};
            BuildPanelOutline(floatingPanel,width,height);
            _menuQuad.GetComponent<MeshFilter>().sharedMesh=floatingPanel;
            if(_menuBackdrop)_menuBackdrop.GetComponent<MeshFilter>().sharedMesh=floatingPanel;
            floatingSize=new Vector2(width,height);
        }
        catch(Exception e)
        {
            outlineFault=true;
            LoggerInstance.Warning("Optional window shape: "+e.Message);
        }
    }

    private bool PointingHand(ulong id,ref int trigger,ref int primary,bool previous,
        out Vector3 p,out Quaternion q,out bool pressed)
    {
        pressed=false;
        if(!TryReadControllerPose(id,out p,out q))return false;
        if(TryGetNativeXrVector3(id,"PointerPosition",out var a) &&
           TryGetNativeXrQuaternion(id,"PointerRotation",out var b)){p=a;q=b;}
        bool read=TryGetNativeXrFloat(id,"Trigger",out var value);
        pressed=ReadFocusedTrigger(true,id,value,read,previous,ref trigger)
            | ReadFocusedFaceButton(true,id,"PrimaryButton",ref primary);
        return true;
    }

    private void TitleAim()
    {
        if (_titleSample==Time.frameCount || !_titleEye || !_menuQuad) return;
        _titleSample=Time.frameCount;
        RefreshOpenXrControllerDeviceIds();
        _p5StickSampleGeneration=System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration);
        _p5StickSampleFocused=_sessionFocused;
        bool left=PointingHand(_leftControllerDeviceId,ref _pointerL,ref _selectL,_heldL,out var lp,out var lq,out var ld);
        bool right=PointingHand(_rightControllerDeviceId,ref _pointerR,ref _selectR,_heldR,out var rp,out var rq,out var rd);
        // Keep the transaction on its initiating hand through release, even on loss.
        if(!_controllerMenuMouseDown && !_titleHeld)
        {
            bool prior=_pointLeft;
            if((ld&&!_heldL)!=(rd&&!_heldR))
            {
                _pointLeft=ld&&!_heldL;
                _chosePointer=true;
            }
            else if(!left || !right || !_chosePointer) _pointLeft=left && !right;
            if(prior!=_pointLeft)ResetMenuPointerSmoothing();
        }
        _titleTracked=_pointLeft?left:right;
        bool down=_pointLeft?ld:rd;
        _titlePressed=down && !(_pointLeft?_heldL:_heldR) && !_titleHeld;
        _titleHeld=down;
        _heldL=ld;_heldR=rd;
        bool aim=_titleAligned && P5MenuHasFocus() && _titleSources.Count>0;
        if(aim)
        {
            _rightControllerAimAnchor.localPosition=TitleTrackingPoint(_pointLeft?lp:rp);
            _rightControllerAimAnchor.localRotation=_titleAxes*(_pointLeft?lq:rq);
        }
        TickVrOptions(_titleAligned && _titleSources.Count>0);
        aim &= !_titleOutside;
        if (aim && _titleTracked && _titlePressed && !vrOpen) ConfirmTitleNotice();
        var facing=false;
        if(_titleAligned && _sessionFocused && TryGetPresentationHeadPose(out var eyePos,out var eyeRot)){
            var toward=_menuQuad.transform.localPosition-TitleTrackingPoint(eyePos);
            facing=Vector3.Dot(_titleAxes*eyeRot*Vector3.forward,toward.normalized)>.72f;
        }
        bool hit=aim && _titleTracked && facing && UpdateControllerMenuPointer();
        if(!facing || !_titleTracked) { ReleaseControllerMenuMouse(); ResetMenuPointerSmoothing(); }
        if(!aim){ResetMenuPointerSmoothing();ResetP5MenuInputForFocus();}
        
        // Keep the guide near the display. A controller pointed out into
        // the room should not paint a floating line over the scenery.
        _rightControllerRay.enabled=hit;
        _titleHit=hit;
        if(_rightControllerRay.enabled) MarkBeam(_rightControllerRay,hit,true);
        if(_menuCursor)_menuCursor.SetActive(hit);
    }
}
