using UnityEngine;
using NVector=System.Numerics.Vector3;
using NMatrix=System.Numerics.Matrix4x4;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Exact native triangles with a managed BVH. No native Bounds/Vector3
    // calls inside the vertex×triangle query, no widened contact thresholds.
    private sealed class P5SurfaceIndex
    {
        private struct Triangle { public NVector A,B,C,Min,Max; }
        private sealed class Node { public NVector Min,Max;public Node L,R;public int[] Faces; }
        private readonly Triangle[] _triangles;
        private readonly Node _root;
        public P5SurfaceIndex(P5SupportTriangle[] source)
        {
            _triangles=source.Select(t=>{var a=NV(t.A);var b=NV(t.B);var c=NV(t.C);return new Triangle{A=a,B=b,C=c,Min=NVector.Min(a,NVector.Min(b,c)),Max=NVector.Max(a,NVector.Max(b,c))};}).ToArray();
            _root=Build(Enumerable.Range(0,_triangles.Length).ToArray());
        }
        private Node Build(int[] faces)
        {
            var n=new Node{Min=new NVector(float.PositiveInfinity),Max=new NVector(float.NegativeInfinity)};
            foreach(var f in faces){n.Min=NVector.Min(n.Min,_triangles[f].Min);n.Max=NVector.Max(n.Max,_triangles[f].Max);}
            if(faces.Length<=12){n.Faces=faces;return n;}
            var span=n.Max-n.Min;var axis=span.X>=span.Y&&span.X>=span.Z?0:span.Y>=span.Z?1:2;
            float Key(int f){var c=_triangles[f].Min+_triangles[f].Max;return axis==0?c.X:axis==1?c.Y:c.Z;}
            Array.Sort(faces,(a,b)=>Key(a).CompareTo(Key(b)));
            var middle=faces.Length/2;n.L=Build(faces[..middle]);n.R=Build(faces[middle..]);return n;
        }
        private static float DistanceBox(NVector p,NVector min,NVector max)
        {var q=NVector.Max(min,NVector.Min(max,p));return NVector.DistanceSquared(q,p);}
        public bool WithinBounds(NVector p,float radius)
            =>_root!=null&&DistanceBox(p,_root.Min,_root.Max)<=radius*radius;
        public bool Contact(NVector p,float tolerance,out NVector surface)
        {surface=default;return Query(_root,p,tolerance*tolerance,ref surface);}
        public bool Nearest(NVector p,float tolerance,out NVector surface)
        {
            surface=default;float squared=tolerance*tolerance;bool found=false;
            QueryNearest(_root,p,ref squared,ref surface,ref found);return found;
        }
        private void QueryNearest(Node n,NVector p,ref float squared,ref NVector surface,ref bool found)
        {
            if(n==null||DistanceBox(p,n.Min,n.Max)>squared)return;
            if(n.Faces==null){
                var first=n.L;var second=n.R;
                if(DistanceBox(p,first.Min,first.Max)>DistanceBox(p,second.Min,second.Max)){first=n.R;second=n.L;}
                QueryNearest(first,p,ref squared,ref surface,ref found);
                QueryNearest(second,p,ref squared,ref surface,ref found);return;
            }
            foreach(var f in n.Faces){
                var t=_triangles[f];if(DistanceBox(p,t.Min,t.Max)>squared)continue;
                var q=Closest(p,t.A,t.B,t.C);var d=NVector.DistanceSquared(p,q);
                if(d<=squared){squared=d;surface=q;found=true;}
            }
        }
        private bool Query(Node n,NVector p,float squared,ref NVector surface)
        {
            if(n==null||DistanceBox(p,n.Min,n.Max)>squared)return false;
            if(n.Faces==null)return Query(n.L,p,squared,ref surface)||Query(n.R,p,squared,ref surface);
            foreach(var f in n.Faces){var t=_triangles[f];if(DistanceBox(p,t.Min,t.Max)>squared)continue;var q=Closest(p,t.A,t.B,t.C);if(NVector.DistanceSquared(p,q)<=squared){surface=q;return true;}}
            return false;
        }
        private static NVector Closest(NVector p,NVector a,NVector b,NVector c)
        {
            var ab=b-a;var ac=c-a;var ap=p-a;var d1=NVector.Dot(ab,ap);var d2=NVector.Dot(ac,ap);if(d1<=0&&d2<=0)return a;
            var bp=p-b;var d3=NVector.Dot(ab,bp);var d4=NVector.Dot(ac,bp);if(d3>=0&&d4<=d3)return b;
            var vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/(d1-d3));
            var cp=p-c;var d5=NVector.Dot(ab,cp);var d6=NVector.Dot(ac,cp);if(d6>=0&&d5<=d6)return c;
            var vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/(d2-d6));
            var va=d3*d6-d5*d4;if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
            var sum=va+vb+vc;if(MathF.Abs(sum)<1e-20f)return a;return a+ab*(vb/sum)+ac*(vc/sum);
        }
    }
    private static NVector NV(Vector3 v)=>new(v.x,v.y,v.z);
    private static Vector3 UV(NVector v)=>new(v.X,v.Y,v.Z);
    private static NMatrix NM(Matrix4x4 m)=>new(m.m00,m.m10,m.m20,m.m30,m.m01,m.m11,m.m21,m.m31,m.m02,m.m12,m.m22,m.m32,m.m03,m.m13,m.m23,m.m33);
    private bool TryP5IndexedSupportContact(PhysicalHandGrabState hand,P5RifleSupport support,out Vector3 contact)
        =>TryP5IndexedContact(hand,support,out contact,PhysicalGrabSurfaceTolerance,PhysicalGrabMinimumContactSamples,PhysicalGrabMinimumContactSpan);
    private bool TryP5MechanismContact(PhysicalHandGrabState hand,P5RifleSupport support,out Vector3 contact)
        =>TryP5IndexedContact(hand,support,out contact,.012f,2,.006f);
    private bool TryP5IndexedContact(PhysicalHandGrabState hand,P5RifleSupport support,out Vector3 contact,float tolerance,int minimumSamples,float minimumSpan)
    {
        contact=default;
        var visual=_motionHandVisuals?.FirstOrDefault(v=>v!=null&&v.Right==hand.Right);
        if(visual?.PoseRenderer==null||support?.ContactTriangles==null||support.Visual==null)return false;
        support.ContactIndex??=new P5SurfaceIndex(support.ContactTriangles);
        // Baked hand geometry is evaluated only at an actual acquisition edge,
        // using all rendered points just as184. It is never rebuilt per frame.
        var mesh=new Mesh();
        try{
            visual.PoseRenderer.BakeMesh(mesh,false);
            if(mesh.vertexCount>20000)return false;
            var vertices=mesh.vertices;var rendered=new bool[vertices.Length];foreach(var i in mesh.triangles)if((uint)i<rendered.Length)rendered[i]=true;
            var toWorld=NM(visual.PoseRenderer.transform.localToWorldMatrix);var toLocal=NM(support.Visual.worldToLocalMatrix);var toSurfaceWorld=NM(support.Visual.localToWorldMatrix);
            var scale=support.Visual.lossyScale;var min=MathF.Min(MathF.Abs(scale.x),MathF.Min(MathF.Abs(scale.y),MathF.Abs(scale.z)));if(min<.00001f)return false;
            var count=0;var first=default(NVector);
            for(var i=0;i<vertices.Length;i++){
                if(!rendered[i])continue;var world=NVector.Transform(NV(vertices[i]),toWorld);var local=NVector.Transform(world,toLocal);
                if(!support.ContactIndex.Contact(local,tolerance/min,out var point))continue;
                var surface=NVector.Transform(point,toSurfaceWorld);
                if(NVector.DistanceSquared(surface,world)>tolerance*tolerance)continue;
                if(count++==0){first=world;contact=UV(surface);}
                if(count>=minimumSamples&&NVector.DistanceSquared(first,world)>=minimumSpan*minimumSpan)return true;
            }
            return false;
        }finally{UnityEngine.Object.Destroy(mesh);}
    }
    private bool TryP5IndexedPalmContact(PhysicalHandGrabState hand,P5RifleSupport support,out Vector3 contact)
    {
        contact=default;
        if(support?.Primary?.NativeEquippedItem?.m_GunItem?.m_GunType==Il2Cpp.GunType.Rifle||!IsP5SupportedGunHand(support?.Primary))return false;
        var primary=_motionHandVisuals.FirstOrDefault(v=>v.Right==support.Primary.Right&&v.HandObject?.activeInHierarchy==true);
        var secondary=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
        if(primary?.PoseRenderer==null||secondary?.PoseRenderer==null||primary.OpenVertices==null||primary.FistFrames?.Length<2||primary.IndexFrames?.Length<2)return false;
        var bounds=primary.PoseRenderer.bounds;bounds.Expand(PhysicalGrabSurfaceTolerance*2f);if(!bounds.Intersects(secondary.PoseRenderer.bounds))return false;
        var pm=new Mesh();var sm=new Mesh();
        try{
            primary.PoseRenderer.BakeMesh(pm,false);secondary.PoseRenderer.BakeMesh(sm,false);
            if(pm.vertexCount>20000||sm.vertexCount>20000||pm.vertexCount!=primary.OpenVertices.Length)return false;
            var pp=pm.vertices;var sp=sm.vertices;var pi=pm.triangles;
            var fist=primary.FistFrames[^1];var index=primary.IndexFrames[^1];
            bool Digit(int n)=>NVector.DistanceSquared(NV(fist[n]),NV(primary.OpenVertices[n]))>.000025f&&NVector.DistanceSquared(NV(index[n]),NV(primary.OpenVertices[n]))<=.000025f;
            var emission=support.Primary.NativeWeapon?.m_BulletEmissionPoint?.transform;
            var source=support.Primary.NativeSourceProp;
            if(emission==null||source==null||support.ContactTriangles?.Length==0)return false;
            var up=NV(source.InverseTransformDirection(emission.up).normalized);
            float upper=float.NegativeInfinity;
            foreach(var t in support.ContactTriangles)upper=MathF.Max(upper,MathF.Max(NVector.Dot(up,NV(t.A)),MathF.Max(NVector.Dot(up,NV(t.B)),NVector.Dot(up,NV(t.C)))));
            var toSupport=NM(support.Visual.worldToLocalMatrix*primary.PoseRenderer.transform.localToWorldMatrix);
            bool Lower(int n)=>NVector.Dot(up,NVector.Transform(NV(pp[n]),toSupport))<=upper;
            var faces=new List<P5SupportTriangle>();
            for(var i=0;i+2<pi.Length;i+=3){var a=pi[i];var b=pi[i+1];var c=pi[i+2];if(Digit(a)&&Digit(b)&&Digit(c)&&Lower(a)&&Lower(b)&&Lower(c))faces.Add(new P5SupportTriangle{A=pp[a],B=pp[b],C=pp[c]});}
            if(faces.Count==0)return false;var search=new P5SurfaceIndex(faces.ToArray());
            var toWorld=NM(secondary.PoseRenderer.transform.localToWorldMatrix);var primaryWorld=NM(primary.PoseRenderer.transform.localToWorldMatrix);var inverse=NM(primary.PoseRenderer.transform.worldToLocalMatrix);
            var scale=primary.PoseRenderer.transform.lossyScale;var min=MathF.Min(MathF.Abs(scale.x),MathF.Min(MathF.Abs(scale.y),MathF.Abs(scale.z)));if(min<.00001f)return false;
            var rendered=new bool[sp.Length];foreach(var n in sm.triangles)if((uint)n<rendered.Length)rendered[n]=true;var count=0;var first=default(NVector);
            for(var i=0;i<sp.Length;i++){if(!rendered[i])continue;var world=NVector.Transform(NV(sp[i]),toWorld);var local=NVector.Transform(world,inverse);if(!search.Contact(local,PhysicalGrabSurfaceTolerance/min,out var point))continue;var surface=NVector.Transform(point,primaryWorld);if(NVector.DistanceSquared(world,surface)>PhysicalGrabSurfaceTolerance*PhysicalGrabSurfaceTolerance)continue;if(count++==0){first=world;contact=UV(surface);}if(count>=PhysicalGrabMinimumContactSamples&&NVector.DistanceSquared(world,first)>=PhysicalGrabMinimumContactSpan*PhysicalGrabMinimumContactSpan)return true;}
            return false;
        }finally{UnityEngine.Object.Destroy(pm);UnityEngine.Object.Destroy(sm);}
    }
}
