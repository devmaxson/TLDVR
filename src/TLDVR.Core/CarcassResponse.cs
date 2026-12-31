#if !STORY
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One static render mesh per working animal. No rig, collider, inventory
    // object, shared mesh or material is changed. Read the visible LOD once,
    // asynchronously, since the mesh used by the collider is much coarser.
    private sealed class HideResponse
    {
        private MeshRenderer target;
        private MeshFilter filter;
        private Mesh original,stream;
        private GraphicsBuffer buffer;
        private AsyncGPUReadbackRequest ticket;
        private int stride,start,count;
        private Vector3[] basePositions,relative;
        private int[] ids;
        private Il2CppStructArray<Vector3> display;
        private Vector3 displacement,velocity,focus;
        private bool disabled;
        internal int Patch;
        internal float Peak,Deepest;
        internal void Begin(KnifeContact hit)
        {
            if(disabled || target || !hit.Carcass || !SystemInfo.supportsAsyncGPUReadback)return;
            try{
                MeshRenderer best=null;
                float score=0;
                foreach(var r in hit.Carcass.GetComponentsInChildren<MeshRenderer>(false)){
                    if(!r || !r.enabled || r.isPartOfStaticBatch || r.additionalVertexStreams ||
                       r.bounds.SqrDistance(hit.Entry)>.0225f)continue;
                    var size=r.bounds.size;
                    float rank=size.x*size.y*size.z*(r.isVisible?2:1);
                    if(rank<=score)continue;
                    var mf=r.GetComponent<MeshFilter>();
                    if(!mf || !mf.sharedMesh || mf.sharedMesh.vertexCount is <90 or >32000)continue;
                    score=rank;best=r;filter=mf;
                }
                if(!best){disabled=true;return;}
                target=best;original=filter.sharedMesh;count=original.vertexCount;
                const VertexAttribute attr=VertexAttribute.Position;
                if(original.GetVertexAttributeFormat(attr)!=VertexAttributeFormat.Float32 ||
                   original.GetVertexAttributeDimension(attr)!=3){Close();return;}
                int channel=original.GetVertexAttributeStream(attr);
                stride=original.GetVertexBufferStride(channel);
                start=original.GetVertexAttributeOffset(attr);
                if(stride%4!=0 || start%4!=0 || start<0 || start+12>stride || stride>128){Close();return;}
                buffer=original.GetVertexBuffer(channel);
                ticket=AsyncGPUReadback.Request(buffer,null);
            }catch(Exception e){Fail(e);}
        }
        private void Bind(Vector3 entry)
        {
            if(!ticket.done)return;
            if(ticket.hasError || ticket.layerDataSize<stride*count){Close();return;}
            var ptr=ticket.GetDataRaw(0);
            if(ptr==IntPtr.Zero){Close();return;}
            float[] data=new float[stride*count/4];
            Marshal.Copy(ptr,data,0,data.Length);
            buffer.Release();buffer=null;
            var basis=target.transform.localToWorldMatrix;
            var bounds=original.bounds;bounds.Expand(.03f);
            ids=new int[count];relative=new Vector3[count];basePositions=new Vector3[count];
            for(int i=0,k=start/4;i<count;++i,k+=stride/4){
                var p=new Vector3(data[k],data[k+1],data[k+2]);
                if(!float.IsFinite(p.sqrMagnitude) || !bounds.Contains(p)){Close();return;}
                basePositions[i]=p;
                var d=basis.MultiplyPoint3x4(p)-entry;
                if(d.sqrMagnitude<.49f*.49f){relative[Patch]=d;ids[Patch++]=i;}
            }
            if(Patch<6 || target.additionalVertexStreams){Close();return;}
            display=basePositions;
            stream=new Mesh{name="TLDVR local hide response"};
            stream.MarkDynamic();
            stream.vertices=display;
            stream.bounds=original.bounds;
            target.additionalVertexStreams=stream;
        }
        internal void React(KnifeContact hit,Vector3 at,Vector3 normal,Vector3 drag,float depth,float dt)
        {
            if(disabled || dt<=0)return;
            try{
                if(!target)Begin(hit);
                if(!target || !filter || filter.sharedMesh!=original || !target.enabled){Close();return;}
                if(buffer!=null)Bind(hit.Entry);
                if(!stream)return;
                if(target.additionalVertexStreams!=stream){Close();return;}
                float pressure=Mathf.SmoothStep(0,1,depth/.039f);
                if(pressure>0){
                    focus=Vector3.ClampMagnitude(at-hit.Entry,.207f);
                    Deepest=Math.Max(Deepest,depth);
                }
                if(pressure==0 && displacement.sqrMagnitude==0)return;
                var force=pressure*(Vector3.ClampMagnitude(drag*.036f,.012f)-normal*.012f);
                // Closed-form critically damped return, stable on a long frame.
                float rate=pressure>0?42:25;
                var change=displacement-force;
                var speed=velocity+change*rate;
                float fall=Mathf.Exp(-rate*dt);
                displacement=force+(change+speed*dt)*fall;
                velocity=(velocity-speed*rate*dt)*fall;
                if(pressure==0 && displacement.sqrMagnitude<1e-8f)displacement=velocity=default;
                Peak=Math.Max(Peak,displacement.magnitude);
                var local=target.transform.worldToLocalMatrix.MultiplyVector(displacement);
                for(int k=0;k<Patch;++k){
                    float w=Mathf.Clamp01(1-(relative[k]-focus).sqrMagnitude/(.28f*.28f));
                    int i=ids[k];
                    display[i]=basePositions[i]+local*(w*w);
                }
                stream.vertices=display;
            }catch(Exception e){Fail(e);}
        }
        private void Fail(Exception e){
            Close();
            Instance?.LoggerInstance.Warning("P5-CUT local surface disabled: "+e.Message);
        }
        internal void Close()
        {
            disabled=true;
            try{if(target && stream && target.additionalVertexStreams==stream)target.additionalVertexStreams=null;}catch{}
            try{if(stream)UnityEngine.Object.Destroy(stream);}catch{}
            try{buffer?.Release();}catch{}
            stream=null;target=null;buffer=null;display=null;filter=null;
            relative=basePositions=null;ids=null;
        }
    }
}
#endif
