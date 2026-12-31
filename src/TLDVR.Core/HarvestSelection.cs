#if !STORY
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // A native click with empty hands is also a valid route. Only take over
    // reachable dead animals with a real collider. Do not move the animal.
    private void PrepareDirectHarvest(Panel_BodyHarvest panel)
    {
        if(_knifeReturn!=null || cutView!=null || !panel || !_xrWorldCamera)return;
        var body=panel.m_BodyHarvest;
        if(!IsNativeCarcass(body))return;
        var hand=_rightControllerTracked && !HandOwnsItem(_rightPhysicalGrab)?_rightPhysicalGrab:
            _leftControllerTracked && !HandOwnsItem(_leftPhysicalGrab)?_leftPhysicalGrab:null;
        if(hand==null)return;
        var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(!anchor)return;
        var eye=_xrWorldCamera.transform.position;
        Collider best=null;RaycastHit entry=default;
        foreach(var col in body.GetComponentsInChildren<Collider>(false)){
            if(!col || !col.enabled || col.isTrigger || col.bounds.extents.magnitude>3.5f)continue;
            if(!col.Raycast(new Ray(eye,(col.bounds.center-eye).normalized),out var hit,1.18f) ||
               best && hit.distance>=entry.distance)continue;
            best=col;entry=hit;
        }
        if(!best)return;
        var contact=new KnifeContact(hand,null,body,null,0,Time.unscaledTime){
            Entry=entry.point,Normal=entry.normal,Surface=best,Focus=_p5InteractionFocusGeneration};
        PrepareCutView(contact,anchor,panel);
    }

    private void SelectHarvestTool(HarvestView view,GearItem selected)
    {
        if(view.Resolved && view.Selected==selected)return;
        EndDraw(view);
        if(view.Blade)FreePackObject(view.Blade);
        view.Blade=null;view.Selected=selected;view.Resolved=true;view.Stroke=default;
        view.Motion=HarvestMotion.Slice;
        var contact=view.Contact;
        if(!selected || !selected.m_InPlayerInventory || !contact.Carcass)return;
        var anchor=contact.Hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(!anchor)return;
        MeshFilter source=null;
        Vector3 point=default;
        bool knife=IsKnifeForCut(selected);
        if(knife){
            var edge=new KnifeBlade();BindKnifeBlade(edge,selected,true);
            if(!edge.Mesh)return;
            source=edge.Mesh.GetComponent<MeshFilter>();
            view.First=edge.First;view.Middle=edge.Middle;view.Last=edge.Point;
            point=KnifeHandle(selected.name);
        }else{
            // Native mesh-local edge and grip samples, including the saw frame.
            string target;
            switch(selected.name){
                case "GEAR_Hatchet":
                    target="HatchetMesh";point=new(-.119f,0,-.036f);
                    view.First=new(.121f,0,.079f);view.Last=new(.199f,0,.081f);
                    view.Motion=HarvestMotion.Chop;break;
                case "GEAR_HatchetImprovised":
                    target="GEAR_HatchetImprovised";point=new(-.704545f,0,-.018182f);
                    view.First=new(.868f,0,.338f);view.Last=new(1.37f,0,.338f);
                    view.Motion=HarvestMotion.Chop;break;
                case "GEAR_Hacksaw":
                    target="OBJ_Hacksaw";point=new(-1.01f,0,.151f);
                    view.First=new(-.675f,0,.528f);view.Last=new(.86f,0,.528f);
                    view.Motion=HarvestMotion.Saw;break;
                default:return;
            }
            source=selected.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f && f.sharedMesh?.name==target);
            view.Middle=(view.First+view.Last)*.5f;
        }
        var original=source?source.GetComponent<MeshRenderer>():null;
        if(!original || !source.sharedMesh)return;
        var proxy=view.Blade=new GameObject("TLDVR-HarvestTool"){layer=0};
        proxy.SetActive(false);
        var tr=proxy.transform;
        if(selected==contact.Gear && view.Original){
            // These are already in the controller's local frame.
            tr.SetParent(anchor,false);
            tr.localPosition=view.Grip;tr.localRotation=view.Turn;tr.localScale=view.Scale;
        }else{
            // The tracking proxy is a 55 mm debug sphere. Establish the tool
            // in metres, then preserve its world transform when attaching it.
            var scale=source.transform.lossyScale;
            tr.localScale=scale;
            var palm=ReceivingPalm(contact.Hand)??anchor.position;
            var forward=anchor.forward;
            var down=Vector3.ProjectOnPlane(-anchor.up,forward).normalized;
            // Put +X along the grip, +Z on the cutting side.
            var cutting=knife && selected.name!="GEAR_SurvivalKnife"?-down:down;
            var pose=Quaternion.LookRotation(cutting,Vector3.Cross(cutting,forward));
            tr.SetPositionAndRotation(palm-pose*Vector3.Scale(point,scale),pose);
            tr.SetParent(anchor,true);
        }
        proxy.AddComponent<MeshFilter>().sharedMesh=source.sharedMesh;
        var visible=proxy.AddComponent<MeshRenderer>();
        visible.sharedMaterials=original.sharedMaterials;
        visible.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        proxy.SetActive(true);
        LoggerInstance.Msg($"P5-CUT selected={selected.name} mesh={source.sharedMesh.name} path={view.Motion} span={Vector3.Distance(tr.TransformPoint(view.First),tr.TransformPoint(view.Last)):F3}");
    }
}
#endif