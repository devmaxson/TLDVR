using UnityEngine;
using Il2CppTLD.IntBackedUnit;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private struct PhysicalLoad
    {
        internal int Id;
        internal float Mass,Lever;
        internal HandInertia Response;
    }
    private PhysicalLoad loadLeft,loadRight;
    private void ApplyLoad(Transform anchor,bool tracked,ref Vector3 pos,ref Quaternion rot)
    {
        bool right=anchor==_rightControllerAnchor;
        var hand=right?_rightPhysicalGrab:_leftPhysicalGrab;
        ref var load=ref (right?ref loadRight:ref loadLeft);
        var item=hand.HeldItem;
        if(!handTrial || !tracked || !item || hand.NativeEquippedItem || _calibrationHand==hand ||
           !_sessionFocused || viewOnly || _menuWasOpen || _titleActive || _choiceShown ||
           _woodMatch!=null || Time.timeScale<=0 || IsGameObjectActive(_menuQuad)){
            load=default;return;
        }
        int id=SafeInstanceId(item);
        if(id==0)return;
        if(load.Id!=id){
            load=new PhysicalLoad{Id=id};
            // Exclude liquid transfers, precision grips, weapons with a support hand
            // and simulated physics of the controller itself.
            load.Lever=item.name switch{
                "GEAR_Hatchet" or "GEAR_HatchetImprovised"=>.245f,
                "GEAR_Hammer" or "GEAR_Prybar"=>.195f,
                "GEAR_Hacksaw"=>.14f,
                "GEAR_Knife" or "GEAR_KnifeImprovised"=>.066f,
                "GEAR_FirewoodCedar" or "GEAR_FirewoodFir" or "GEAR_Firelog"=>.106f,
                _=>0f
            };
            if(load.Lever>0){
                try{load.Mass=item.GetItemWeightKG(false)/ItemWeight.FromKilograms(1f);}
                catch{load.Mass=0;}
            }
        }
        if(!(load.Mass>0))return;
        load.Response.Step(Time.frameCount,Time.unscaledDeltaTime,load.Mass,load.Lever,
            new(pos.x,pos.y,pos.z),new(rot.x,rot.y,rot.z,rot.w));
        var v=load.Response.Position;var q=load.Response.Rotation;
        pos=new(v.X,v.Y,v.Z);rot=new(q.X,q.Y,q.Z,q.W);
    }
}