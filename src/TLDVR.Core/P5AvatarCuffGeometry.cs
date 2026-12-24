using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5CuffRing
    {
        public int[] Indices;
        public Vector3 Centre,Normal;
    }
    private sealed class P5CuffSkin
    {
        public Transform[] Bones;
        public Matrix4x4[] Matrices;
        public Vector3[] BindPoints,Positions;
        public int[] Slots;
        public float[] Weights;
        public Vector3 RestPointInWrist,RestNormalInWrist;
    }
    private static P5CuffRing FindP5NativeOpening(Vector3[] vertices,int[] triangles,Vector3 near,Vector3 forward)
    {
        // UV seams duplicate native vertices. Weld only coincident geometry;
        // index-only boundaries incorrectly measured whole-arm/hand seams.
        var unique=new Dictionary<(int,int,int),int>();var map=new int[vertices.Length];var representatives=new List<int>();
        for(var i=0;i<vertices.Length;i++){
            var p=vertices[i];var key=(Mathf.RoundToInt(p.x*100000),Mathf.RoundToInt(p.y*100000),Mathf.RoundToInt(p.z*100000));
            if(!unique.TryGetValue(key,out var index)){index=representatives.Count;unique[key]=index;representatives.Add(i);}map[i]=index;
        }
        var edges=new Dictionary<(int,int),int>();
        void Edge(int a,int b){if(a==b)return;var key=a<b?(a,b):(b,a);edges.TryGetValue(key,out var n);edges[key]=n+1;}
        for(var i=0;i+2<triangles.Length;i+=3){var a=map[triangles[i]];var b=map[triangles[i+1]];var c=map[triangles[i+2]];Edge(a,b);Edge(b,c);Edge(c,a);}
        var graph=new Dictionary<int,List<int>>();
        void Link(int a,int b){if(!graph.TryGetValue(a,out var list)){list=new List<int>(2);graph[a]=list;}list.Add(b);}
        foreach(var e in edges)if(e.Value==1){Link(e.Key.Item1,e.Key.Item2);Link(e.Key.Item2,e.Key.Item1);}
        var seen=new HashSet<int>();P5CuffRing best=null;var distance=float.PositiveInfinity;
        foreach(var seed in graph.Keys){
            if(seen.Contains(seed))continue;var group=new List<int>();var stack=new Stack<int>();stack.Push(seed);var closed=true;
            while(stack.Count>0){var i=stack.Pop();if(!seen.Add(i))continue;group.Add(i);closed&=graph[i].Count==2;foreach(var n in graph[i])if(!seen.Contains(n))stack.Push(n);}
            if(!closed||group.Count<12||group.Count>100)continue;
            var ordered=new List<int>(group.Count);var current=seed;var previous=-1;
            do{ordered.Add(representatives[current]);var next=graph[current][0]==previous?graph[current][1]:graph[current][0];previous=current;current=next;}while(current!=seed&&ordered.Count<=group.Count);
            if(current!=seed||ordered.Count!=group.Count)continue;
            var centre=Vector3.zero;foreach(var i in ordered)centre+=vertices[i];centre/=ordered.Count;
            var normal=Vector3.zero;for(var i=0;i<ordered.Count;i++)normal+=Vector3.Cross(vertices[ordered[i]]-centre,vertices[ordered[(i+1)%ordered.Count]]-centre);
            if(normal.sqrMagnitude<.00000001f)continue;normal.Normalize();if(Vector3.Dot(normal,forward)<0)normal=-normal;
            var d=(centre-near).sqrMagnitude;if(d>=distance)continue;distance=d;best=new P5CuffRing{Indices=ordered.ToArray(),Centre=centre,Normal=normal};
        }
        if(best==null||distance>.12f*.12f)throw new InvalidOperationException("Actual native wrist opening not identified");
        return best;
    }
    private static P5CuffSkin CacheP5NativeCuff(SkinnedMeshRenderer skin,P5CuffRing ring,Transform wrist)
    {
        var mesh=skin.sharedMesh;var vertices=mesh.vertices;var weights=mesh.boneWeights;var bind=mesh.bindposes;var palette=skin.bones;
        var bones=new List<Transform>();var slots=new Dictionary<int,int>();
        var result=new P5CuffSkin{BindPoints=new Vector3[ring.Indices.Length*4],Slots=new int[ring.Indices.Length*4],
            Weights=new float[ring.Indices.Length*4],Positions=new Vector3[ring.Indices.Length]};
        for(var i=0;i<ring.Indices.Length;i++){
            var v=ring.Indices[i];var w=weights[v];var bi=new[]{w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};var bw=new[]{w.weight0,w.weight1,w.weight2,w.weight3};
            for(var k=0;k<4;k++){
                if(bw[k]<=0)continue;var b=bi[k];if(!slots.TryGetValue(b,out var slot)){slot=bones.Count;slots[b]=slot;bones.Add(palette[b]);}
                result.Slots[i*4+k]=slot;result.Weights[i*4+k]=bw[k];result.BindPoints[i*4+k]=bind[b].MultiplyPoint3x4(vertices[v]);
            }
        }
        result.Bones=bones.ToArray();result.Matrices=new Matrix4x4[bones.Count];
        SampleP5NativeCuff(result,out var centre,out var normal);
        if(Vector3.Dot(normal,skin.transform.TransformDirection(ring.Normal))<0)normal=-normal;
        result.RestPointInWrist=wrist.InverseTransformPoint(centre);
        result.RestNormalInWrist=Quaternion.Inverse(wrist.rotation)*normal;
        return result;
    }
    private static Vector3 P5ManagedSkinPoint(Matrix4x4 m,Vector3 p)=>new(
        m.m00*p.x+m.m01*p.y+m.m02*p.z+m.m03,
        m.m10*p.x+m.m11*p.y+m.m12*p.z+m.m13,
        m.m20*p.x+m.m21*p.y+m.m22*p.z+m.m23);
    private static void SampleP5NativeCuff(P5CuffSkin s,out Vector3 centre,out Vector3 normal)
    {
        // Finite21-vertex ring and its actual <=4 influence bones, not a mesh
        // rebuild or contact/collision scan. Buffers are allocated only at setup.
        for(var i=0;i<s.Bones.Length;i++)s.Matrices[i]=s.Bones[i].localToWorldMatrix;
        centre=Vector3.zero;
        for(var i=0;i<s.Positions.Length;i++){
            var p=Vector3.zero;for(var k=0;k<4;k++){var j=i*4+k;if(s.Weights[j]>0)p+=P5ManagedSkinPoint(s.Matrices[s.Slots[j]],s.BindPoints[j])*s.Weights[j];}
            s.Positions[i]=p;centre+=p;
        }
        centre/=s.Positions.Length;normal=Vector3.zero;
        for(var i=0;i<s.Positions.Length;i++)normal+=Vector3.Cross(s.Positions[i]-centre,s.Positions[(i+1)%s.Positions.Length]-centre);
        normal.Normalize();
    }
}
