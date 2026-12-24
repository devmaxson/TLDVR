using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Native HUMAN287/87+89: animated bare/gloved hands overlap around a gun.
    // A per-vertex Voronoi cut against prop points assigns90/918 instead of504/504
    // and even mixes parts of both hands. Follow actual immutable mesh islands.
    // This runs only at model creation; no pose, vertices, curves or contacts change.
    private static bool TryP5NativeHandSide(Renderer renderer,Mesh mesh,bool right,out bool[] mask)
    {
        mask=null;
        var skin=GetMotionSkinnedRenderer(renderer);
        if(skin?.sharedMesh==null||mesh==null||mesh.vertexCount<32||mesh.vertexCount>20000||mesh.vertexCount%2!=0)return false;
        var vertices=mesh.vertices;int count=vertices.Length;
        var parent=Enumerable.Range(0,count).ToArray();
        int Root(int n){while(parent[n]!=n){parent[n]=parent[parent[n]];n=parent[n];}return n;}
        void Join(int a,int b){a=Root(a);b=Root(b);if(a!=b)parent[b]=a;}
        for(int sub=0;sub<mesh.subMeshCount;sub++){
            var indices=mesh.GetTriangles(sub);
            for(int i=0;i+2<indices.Length;i+=3){
                int a=indices[i],b=indices[i+1],c=indices[i+2];
                if((uint)a>=count||(uint)b>=count||(uint)c>=count)return false;
                Join(a,b);Join(b,c);
            }
        }
        // Weld topology ownership only at coincident UV/material seam positions.
        // Never alter the actual native render vertices or triangle indices.
        const float epsilon=.00001f;
        var scale=renderer.transform.lossyScale;
        var metric=vertices.Select(v=>Vector3.Scale(v,scale)).ToArray();
        var buckets=new Dictionary<(int,int,int),List<int>>();
        for(int i=0;i<count;i++){
            var p=metric[i];
            if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))return false;
            int x=Mathf.FloorToInt(p.x/epsilon),y=Mathf.FloorToInt(p.y/epsilon),z=Mathf.FloorToInt(p.z/epsilon);
            for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++)
                if(buckets.TryGetValue((x+dx,y+dy,z+dz),out var nearby))
                    foreach(int other in nearby)if((metric[other]-p).sqrMagnitude<=epsilon*epsilon)Join(i,other);
            if(!buckets.TryGetValue((x,y,z),out var own))buckets[(x,y,z)]=own=new List<int>();
            own.Add(i);
        }
        var islands=Enumerable.Range(0,count).GroupBy(Root).Select(g=>g.ToArray()).ToArray();
        // Actual hand-only sources: BareHand3732, WorkGloves2260, Mittens1008
        // each have two complete equal islands. Refuse unknown
        // topology rather than accepting a wrist/finger fragment as a hand.
        if(islands.Length!=2||islands.Any(g=>g.Length!=count/2))return false;
        Transform left=null,rightPalm=null;
        foreach(var weighted in skin.bones){
            var bone=weighted;
            for(int depth=0;bone!=null&&depth<12;depth++,bone=bone.parent){
                if(bone.name=="LeftPalm")left=bone;
                if(bone.name=="RightPalm")rightPalm=bone;
            }
        }
        if(left==null||rightPalm==null||(left.position-rightPalm.position).sqrMagnitude<.00000001f)return false;
        var matrix=renderer.transform.localToWorldMatrix;
        double Cost(int[] island,Vector3 palm){
            double sum=0;foreach(int i in island)sum+=(matrix.MultiplyPoint3x4(vertices[i])-palm).sqrMagnitude;
            return sum/island.Length;
        }
        double normal=Cost(islands[0],left.position)+Cost(islands[1],rightPalm.position);
        double swapped=Cost(islands[1],left.position)+Cost(islands[0],rightPalm.position);
        if(!double.IsFinite(normal)||!double.IsFinite(swapped)||Math.Abs(normal-swapped)<1e-8)return false;
        int leftIsland=normal<swapped?0:1;var wanted=islands[right?1-leftIsland:leftIsland];
        mask=new bool[count];foreach(int i in wanted)mask[i]=true;
        return true;
    }
}
