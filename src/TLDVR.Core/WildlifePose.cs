#if !WINTERMUTE
using UnityEngine;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using N=System.Numerics;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // All vertices are on the already detached display. Never write into a
    // shared wildlife asset, the animation controller, a collider or the AI.
    private sealed class WildlifePart
    {
        internal Mesh Mesh;
        internal readonly bool IsBody;
        internal N.Vector3[] Crown(WildlifeDrape pose){
            var v=new N.Vector3[source.Length];
            for(int i=0;i<source.Length;i++){
                var n=default(N.Vector3);
                v[i]=pose.Hang(pose.Gather(V(source[i])),ref n);
            }
            return v;
        }
        private readonly bool eyes,wing,tail;
        private readonly Vector3[] source,normals;
        private readonly Il2CppStructArray<Vector3> render,light;
        private readonly float[] influence,fold;
        private readonly float flank;
        internal WildlifePart(Mesh mesh,string name){
            Mesh=mesh;
            IsBody=name=="mesh_rabbit" || name=="Ptarmigan_001_Body";
            eyes=name=="mesh_eyes";
            wing=name.EndsWith("Wing");
            tail=name.EndsWith("FeathersTail");
            bool bird=name.StartsWith("Ptarmigan_");
            flank=Mathf.Sign(mesh.bounds.center.x);
            source=mesh.vertices;normals=mesh.normals;
            render=new Il2CppStructArray<Vector3>(source.Length);
            if(normals.Length==source.Length)light=new Il2CppStructArray<Vector3>(source.Length);
            influence=new float[source.Length];fold=new float[source.Length];
            for(int i=0;i<source.Length;i++){
                var p=source[i];
                float z=Mathf.InverseLerp(bird?.068f:.074f,bird?.135f:.148f,p.z);
                float y=Mathf.InverseLerp(bird?.105f:.136f,bird?.176f:.189f,p.y);
                influence[i]=eyes?1:wing || tail?0:Mathf.SmoothStep(0,1,z*y)*
                    (bird?1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.043f,.088f,Mathf.Abs(p.x))):1);
                fold[i]=!bird || tail?0:Mathf.SmoothStep(0,1,Mathf.InverseLerp(.038f,.094f,Mathf.Abs(p.x)));
            }
            mesh.MarkDynamic();
        }
        private static N.Vector3 V(Vector3 p)=>new(p.x,p.y,p.z);
        private static Vector3 U(N.Vector3 p)=>new(p.X,p.Y,p.Z);
        internal void Pose(Quaternion head,Vector3 pivot,float flap,WildlifeDrape drape,WildlifeDrape.Gravity gravity){
            if(!Mesh)return;
            var q=new N.Quaternion(head.x,head.y,head.z,head.w);
            // The wing feathers span 42 cm from the body axis. Flex the
            // elbow back toward the tail as well as closing the shoulder.
            // A single downward rotation would put them through the wrist.
            float foldAngle=flap*MathF.PI/180;
            var right=N.Quaternion.CreateFromYawPitchRoll(foldAngle,0,-foldAngle*.13f);
            var left=new N.Quaternion(right.X,-right.Y,-right.Z,right.W);
            var h=V(pivot);
            for(int i=0;i<source.Length;i++){
                var p=drape.Gather(V(source[i]));var normal=light!=null?V(normals[i]):default;
                if(influence[i]>0){
                    float w=influence[i];
                    p=N.Vector3.Lerp(p,h+N.Vector3.Transform(p-h,q),w);
                    normal=N.Vector3.Lerp(normal,N.Vector3.Transform(normal,q),w);
                }
                if(fold[i]>0){
                    float side=wing?flank:p.X>0?1:-1;
                    var shoulder=new N.Vector3(side*.053f,.144f,.017f);
                    var rot=side>0?right:left;
                    p=N.Vector3.Lerp(p,shoulder+N.Vector3.Transform(p-shoulder,rot),fold[i]);
                    normal=N.Vector3.Lerp(normal,N.Vector3.Transform(normal,rot),fold[i]);
                }
                p=gravity.Bend(V(source[i]),p,ref normal,fold[i]);
                p=drape.Hang(p,ref normal);
                render[i]=U(p);
                if(light!=null)light[i]=U(normal);
            }
            Mesh.vertices=render;
            if(light!=null)Mesh.normals=light;
            Mesh.RecalculateBounds();
        }
    }

    private readonly List<WildlifePart> heldParts=new();
    private float signedHeadTurn,headAngle,poseAt,decidedAt;
    private Vector3 posedHead,posedNeck,posedGripAxis;
    private float earSpread,crownGrip;
    private int wildlifeReports;
    private void PoseWildlife(float now){
        if(now<poseAt)return;
        float dt=Mathf.Clamp(now-(poseAt-.022f),.001f,.06f);
        poseAt=now+.022f;
        float age=now-animalViewAt;
        float rest=animalDecision?Mathf.SmoothStep(0,1,(now-decidedAt)/.26f):0;
        float turn=animalDecision?Mathf.Sign(signedHeadTurn)*Mathf.Lerp(52f,29f,rest):
            animalTwist.Attached?signedHeadTurn:0;
        headAngle=Mathf.Lerp(headAngle,turn,1-Mathf.Exp(-dt*(animalTwist.Attached?38:20)));
        // Release queues a native action. The live mesh can still be in the hand
        // until TLD takes it away. Never blend back into the bind pose here.
        float alert=animalDecision?0f:1f;
        float lift=alert*(2.5f*Mathf.Sin(age*5.4f)+1.2f*Mathf.Sin(age*10.1f));
        var pivot=liveHeadLocal-NeckOffset;
        var head=Quaternion.AngleAxis(headAngle,NeckOffset.normalized)*
            Quaternion.Euler(lift+rest*23f,alert*Mathf.Sin(age*4.6f)*3.1f,0);
        float fold=Mathf.SmoothStep(0,1,age/.32f)*(79f+alert*3.8f*Mathf.Sin(age*9.1f)+rest*4f);
        float load=Mathf.SmoothStep(0,1,(age-.035f)/.30f);
        float spread=animalSeat.Zone==WildlifeGrip.Head?1:animalTwist.Attached || animalDecision?crownGrip:0;
        earSpread=Mathf.Lerp(earSpread,spread,1-Mathf.Exp(-dt*15));
        var drape=new WildlifeDrape(animalSeat.Zone,birdHead,load,earSpread);
        var down=Quaternion.Inverse(animalSpace)*Vector3.down;
        var gravity=new WildlifeDrape.Gravity(drape,new N.Vector3(down.x,down.y,down.z),
            alert*Mathf.Sin(age*7.7f),rest);
        foreach(var part in heldParts)part.Pose(head,pivot,fold,drape,gravity);
        Vector3 At(Vector3 p,bool moves){
            var n=default(N.Vector3);
            var g=drape.Gather(new N.Vector3(p.x,p.y,p.z));
            var a=new Vector3(g.X,g.Y,g.Z);
            if(moves)a=pivot+head*(a-pivot);
            var b=drape.Hang(gravity.Bend(new(p.x,p.y,p.z),new(a.x,a.y,a.z),ref n),ref n);
            return new Vector3(b.X,b.Y,b.Z);
        }
        posedHead=At(liveHeadLocal,true);
        posedNeck=(posedHead-At(pivot,false)).normalized;
        bool headContact=animalSeat.Zone is WildlifeGrip.Ears or WildlifeGrip.Head;
        posedSeat=At(AnimalSeatPoint,headContact);
        // Follow the held segment through the same deformation as the fur.
        // The lower leg bends away from the toes and the ears follow the skull.
        var span=animalSeat.Zone switch{
            WildlifeGrip.Ears=>new Vector3(0,.026f,-.004f),
            WildlifeGrip.Hindpaw=>new Vector3(0,.021f,-.009f),
            WildlifeGrip.Forepaw=>new Vector3(0,.020f,-.005f),
            WildlifeGrip.Foot=>new Vector3(0,.016f,-.004f),
            _=>Vector3.zero
        };
        posedGripAxis=span==Vector3.zero?Vector3.zero:
            (At(AnimalSeatPoint+span,headContact)-At(AnimalSeatPoint-span,headContact)).normalized;
    }
}
#endif
