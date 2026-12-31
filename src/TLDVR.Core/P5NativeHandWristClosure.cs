using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5WristClosure
    {
        public int OriginalVertices,CapStart,Submesh,AnatomySubmesh;
        public float LeatherRecess;
        public float RoundedBareRadius;
        public int CapVertexCount => Ring.Length * (RoundedBareRadius > 0f ? 3 : 1) + 1;
        public int[] Ring, InteriorJoinRing;
        public Vector3 Centre,Normal;
        public Il2CppStructArray<int> OpenTriangles, ClosedTriangles;
        public int StandaloneLiningSubmesh = -1;
        public Il2CppStructArray<int> OriginalAnatomyTriangles, LinedAnatomyTriangles, LiningTriangles;
        private static readonly Il2CppStructArray<int> NoTriangles = new(0);

        public void SetClosed(Mesh mesh, bool closed)
        {
            var triangles = closed ? ClosedTriangles : OpenTriangles;
            if (mesh != null && triangles != null) mesh.SetTriangles(triangles, Submesh, false);
            if (mesh == null || StandaloneLiningSubmesh < 0) return;
            mesh.SetTriangles(closed ? LinedAnatomyTriangles : OriginalAnatomyTriangles, AnatomySubmesh, false);
            mesh.SetTriangles(closed ? LiningTriangles : NoTriangles, StandaloneLiningSubmesh, false);
        }
    }

    private readonly Dictionary<int, Material> standaloneWristLiningMaterials = new();

    private void ApplyStandaloneWristLining(Renderer renderer, Mesh mesh, string sourceAsset,
        P5WristClosure closure, Vector3[] neutral)
    {
        if (closure is not { LeatherRecess: > 0f, AnatomySubmesh: >= 0 } || sourceAsset == null
            || !(sourceAsset.EndsWith("/FPH_BasicGloves_F.prefab", StringComparison.OrdinalIgnoreCase)
                || sourceAsset.EndsWith("/FPH_BasicGloves_M.prefab", StringComparison.OrdinalIgnoreCase))) return;

        int slot = mesh.subMeshCount;
        var materials = renderer.sharedMaterials.ToArray();
        if (materials.Length != slot || closure.AnatomySubmesh >= slot) return;
        var skin = materials[closure.AnatomySubmesh];
        if (skin == null) return;
        string colour = skin.HasProperty("_Color") ? "_Color" : skin.HasProperty("_BaseColor") ? "_BaseColor" : null;
        if (colour == null) return;

        var original = mesh.GetTriangles(closure.AnatomySubmesh);
        try
        {
            var lining = new List<int>();
            var anatomy = new List<int>();
            bool AtWrist(int vertex)
            {
                var radial = neutral[vertex] - closure.Centre;
                float depth = Vector3.Dot(radial, closure.Normal);
                // This shallow band contains the original skin behind the glove cuff.
                // It excludes the exposed palm, thumb and knuckles.
                return depth >= -.022f && (radial - closure.Normal * depth).sqrMagnitude <= .052f * .052f;
            }
            var faces = original.AsSpan();
            for (int i = 0; i + 2 < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                var destination = AtWrist(a) && AtWrist(b) && AtWrist(c) ? lining : anatomy;
                destination.Add(a);
                destination.Add(b);
                destination.Add(c);
            }
            if (lining.Count == 0 || lining.Count >= anatomy.Count) return;

            int id = skin.GetInstanceID();
            if (!standaloneWristLiningMaterials.TryGetValue(id, out var fabric) || fabric == null)
            {
                fabric = new Material(skin) { name = "TLDVR standalone glove wrist lining" };
                var tint = skin.GetColor(colour);
                fabric.SetColor(colour, new Color(tint.r * .29f, tint.g * .23f, tint.b * .22f, tint.a));
                standaloneWristLiningMaterials[id] = fabric;
            }

            closure.OriginalAnatomyTriangles = original;
            closure.LinedAnatomyTriangles = new Il2CppStructArray<int>(anatomy.ToArray());
            closure.LiningTriangles = new Il2CppStructArray<int>(lining.ToArray());
            closure.StandaloneLiningSubmesh = slot;
            mesh.subMeshCount = slot + 1;
            renderer.sharedMaterials = new Il2CppReferenceArray<Material>(materials.Append(fabric).ToArray());
            closure.SetClosed(mesh, true);
            LoggerInstance.Msg($"TLDVR wrist lining source={sourceAsset} faces={lining.Count / 3}");
        }
        catch (Exception error)
        {
            closure.StandaloneLiningSubmesh = -1;
            closure.OriginalAnatomyTriangles = null;
            mesh.SetTriangles(original, closure.AnatomySubmesh, false);
            mesh.subMeshCount = slot;
            renderer.sharedMaterials = new Il2CppReferenceArray<Material>(materials);
            LoggerInstance.Warning($"TLDVR wrist lining retained original material: {error.Message}");
        }
    }
    private P5WristClosure CloseP5NativeHandWrist(Mesh mesh,Vector3 wrist,int skinPart,int leatherPart,bool roundedBare,
        ref Vector3[] open,ref Vector3[][] fist,ref Vector3[][] index,ref Vector3[][] thumb,
        ref Vector3[][] fistNormals,ref Vector3[][] indexNormals,ref Vector3[][] thumbNormals)
    {
        // One creation-time addition to the owned split mesh. Original native
        // vertices, UVs, triangles, pose arcs and physical contact indices stay
        // untouched. No Blender/source asset edit, collider or frame-time rebuild.
        var oldCount = open.Length;
        var inner = FindP5HandWristBoundary(open, mesh.triangles.ToArray(), wrist);
        var ring = skinPart >= 0
            ? FindP5HandWristBoundary(open, mesh.GetTriangles(skinPart).ToArray(), wrist, anatomical: true) ?? inner
            : inner;
        if(ring==null){LoggerInstance.Warning($"P5-HAND-WRIST no qualified closed boundary on {mesh.name}; established hands retained");return null;}
        var original=open;var centre=Vector3.zero;foreach(var i in ring)centre+=original[i];centre/=ring.Length;
        var handCentre=Vector3.zero;var active=0;
        foreach(var p in original)if(p.sqrMagnitude>1e-10f){handCentre+=p;active++;}
        handCentre/=Math.Max(1,active);
        Vector3 Normal(Vector3[] points){var c=Vector3.zero;foreach(var i in ring)c+=points[i];c/=ring.Length;var n=Vector3.zero;
            for(var i=0;i<ring.Length;i++)n+=Vector3.Cross(points[ring[i]]-c,points[ring[(i+1)%ring.Length]]-c);
            if (trialEnabled && n.sqrMagnitude < 1e-10f) n = c - handCentre;
            n.Normalize();if(Vector3.Dot(n,centre-handCentre)<0)n=-n;return n;}
        var normal=Normal(original);
        var submesh=-1;var uvIndex=ring[0];
        var rim = trialEnabled ? ring.Select(i => WristVertexKey(original[i])).ToHashSet() : null;
        bool OnRim(int index) => trialEnabled ? rim.Contains(WristVertexKey(original[index])) : ring.Contains(index);
        var interior = Vector2.zero;
        int bestMaterialScore = 0;
        var sourceUV = mesh.uv.ToArray();
        for (int section = 0; section < mesh.subMeshCount; section++)
        {
            var indices = mesh.GetTriangles(section).ToArray();
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                int onRim = (OnRim(a) ? 1 : 0) + (OnRim(b) ? 1 : 0) + (OnRim(c) ? 1 : 0);
                if (onRim == 0) continue;
                int score = onRim + (section == skinPart ? 4 : 0);
                if (score <= bestMaterialScore) continue;
                submesh = section;
                uvIndex = a;
                if (!trialEnabled) break;
                bestMaterialScore = score;
                if (sourceUV.Length == oldCount) interior = (sourceUV[a] + sourceUV[b] + sourceUV[c]) / 3f;
            }
            if (!trialEnabled && submesh >= 0) break;
        }
        if (submesh < 0 || normal.sqrMagnitude < .5f)
        {
            if (trialEnabled) LoggerInstance.Warning($"FB202 wrist cap skipped for {mesh.name}: submesh={submesh}, normal={normal}");
            return null;
        }
        int anatomySubmesh = submesh;
        var leatherUV = Vector2.zero;
        float leatherRecess = 0f;
        if (trialEnabled && leatherPart >= 0 && skinPart >= 0 && submesh == skinPart && sourceUV.Length == oldCount)
        {
            // Line the synthetic opening with the glove's own material sampled
            // at its nearest genuine cuff triangle. Keep the anatomical ring.
            var leatherTriangles = mesh.GetTriangles(leatherPart).AsSpan();
            float distance = float.PositiveInfinity;
            for (int i = 0; i + 2 < leatherTriangles.Length; i += 3)
            {
                int a = leatherTriangles[i], b = leatherTriangles[i + 1], c = leatherTriangles[i + 2];
                float candidate = ((original[a] + original[b] + original[c]) / 3f - centre).sqrMagnitude;
                if (candidate >= distance) continue;
                distance = candidate;
                leatherUV = (sourceUV[a] + sourceUV[b] + sourceUV[c]) / 3f;
            }
            if (float.IsFinite(distance))
            {
                submesh = leatherPart;
                leatherRecess = .012f;
            }
        }
        // The bare cap is private to the separated hand. Its first row keeps
        // exact source vertex positions for the welded seam. Two inward rows
        // turn the cut into a short rounded wrist termination.
        roundedBare &= leatherRecess == 0f && submesh == skinPart;
#if WINTERMUTE
        // Measured native split in the Hangar. There is no matching
        // Addressables prefab on this player. Keep its actual rim sample.
        bool legacyBare = trialEnabled && !roundedBare && leatherPart < 0 && submesh==0
            && ring.Length==24 && sourceUV.Length==oldCount
            && ((oldCount==3785 && mesh.name.EndsWith("TLDVR-Baked-Will_Hands(Clone)",StringComparison.Ordinal))
             || (oldCount==5885 && mesh.name.EndsWith("TLDVR-Baked-Astrid_Arms_NoRing(Clone)",StringComparison.Ordinal)))
            && P5VisibleWornHandGarment()==null;
        if(legacyBare)roundedBare=true;
#endif
        float bareRadius = roundedBare ? ring.Select(i => (original[i] - centre).magnitude)
            .OrderBy(value => value).ElementAt(ring.Length / 2) : 0f;
        int rows = bareRadius > 0f ? 3 : 1;
        var extra=ring.Length*rows+1;
        Vector3[] Positions(Vector3[] src){var dst=new Vector3[oldCount+extra];Array.Copy(src,dst,oldCount);
            var c=Vector3.zero;for(var i=0;i<ring.Length;i++){dst[oldCount+i]=src[ring[i]];c+=src[ring[i]];}dst[^1]=c/ring.Length;
            if (bareRadius > 0f) WriteRoundedWristCap(dst, oldCount, ring.Length, bareRadius, Normal(src));
            else if (trialEnabled) dst[^1] -= normal * (leatherRecess > 0f ? leatherRecess : .005f);
            return dst;}
        T[] Constant<T>(T[] src,T value){if(src==null||src.Length!=oldCount)return null;var dst=new T[oldCount+extra];Array.Copy(src,dst,oldCount);Array.Fill(dst,value,oldCount,extra);return dst;}
        Vector3[][] PositionFrames(Vector3[][] src)=>src?.Select(Positions).ToArray();
        Vector3[] WithWristNormals(Vector3[] src, Vector3[] positions, Vector3 faceNormal)
        {
            var result = Constant(src, faceNormal);
            if (result == null || bareRadius <= 0f) return result;
            var centreAtPose = Vector3.zero;
            foreach (int i in ring) centreAtPose += positions[i];
            centreAtPose /= ring.Length;
            for (int i = 0; i < ring.Length; i++)
            {
                var radial = Vector3.ProjectOnPlane(positions[ring[i]] - centreAtPose, faceNormal).normalized;
                result[oldCount + i] = src[ring[i]];
                result[oldCount + ring.Length + i] = (radial * .65f + faceNormal * .76f).normalized;
                result[oldCount + 2 * ring.Length + i] = (radial * .30f + faceNormal * .95f).normalized;
            }
            return result;
        }
        Vector3[][] NormalFrames(Vector3[][] src,Vector3[][] positions)=>src==null?null:src.Select((f,i)=>WithWristNormals(f,positions[i],Normal(positions[i]))).ToArray();
        var newFistNormals=NormalFrames(fistNormals,fist);var newIndexNormals=NormalFrames(indexNormals,index);var newThumbNormals=NormalFrames(thumbNormals,thumb);
        var uv=mesh.uv.ToArray();var uv2=mesh.uv2.ToArray();var colors=mesh.colors32.ToArray();var tangents=mesh.tangents.ToArray();
        var normals=WithWristNormals(mesh.normals.ToArray(),original,normal);
        open=Positions(original);fist=PositionFrames(fist);index=PositionFrames(index);thumb=PositionFrames(thumb);
        fistNormals=newFistNormals;indexNormals=newIndexNormals;thumbNormals=newThumbNormals;
        mesh.vertices=new Il2CppStructArray<Vector3>(open);
        if(normals!=null)mesh.normals=new Il2CppStructArray<Vector3>(normals);
        // Sample an existing wrist-adjacent skin/glove texel. Do not stretch the
        // wrapped UV seam across the opening or introduce a replacement material.
        if (uv.Length == oldCount)
        {
            var mapped = Constant(uv, leatherRecess > 0f ? leatherUV : trialEnabled ? interior : uv[uvIndex]);
#if WINTERMUTE
            if (trialEnabled && submesh == skinPart && !legacyBare)
#else
            if (trialEnabled && submesh == skinPart)
#endif
            {
                var across = Vector3.ProjectOnPlane(original[ring[0]] - centre, normal).normalized;
                var up = Vector3.Cross(normal, across);
#if WINTERMUTE
                bool astrid = TLDVR.Core.WintermutePlayer.CurrentVoice == Il2Cpp.VoicePersona.Female;
#else
                bool astrid = Il2Cpp.PlayerManager.m_VoicePersona == Il2Cpp.VoicePersona.Female;
#endif
                // Use the native atlas patch measured against the actual bare
                // wrist rim. The former patch is brighter and cooler than that rim.
                var patch = bareRadius > 0f
                    ? (astrid ? new Vector2(1664f, 1649f) : new Vector2(1765f, 462f)) / 2048f
                    : (astrid ? new Vector2(1784f, 1763f) : new Vector2(1412f, 384f)) / 2048f;
                for (int i = 0; i < ring.Length; i++)
                {
                    var offset = original[ring[i]] - centre;
                    var tx = .83f * new Vector2(Vector3.Dot(offset, across), Vector3.Dot(offset, up));
                    mapped[oldCount+i] = patch + tx;
                    if (bareRadius > 0f)
                    {
                        mapped[oldCount + ring.Length + i] = patch + .86f * tx;
                        mapped[oldCount + 2 * ring.Length + i] = patch + .48f * tx;
                    }
                }
                mapped[^1] = patch;
            }
            mesh.uv = new Il2CppStructArray<Vector2>(mapped);
        }
        if(uv2.Length==oldCount)mesh.uv2=new Il2CppStructArray<Vector2>(Constant(uv2,uv2[uvIndex]));
        if(colors.Length==oldCount)mesh.colors32=new Il2CppStructArray<Color32>(Constant(colors,colors[uvIndex]));
        if(tangents.Length==oldCount){var tangent=(original[ring[1]]-original[ring[0]]).normalized;mesh.tangents=new Il2CppStructArray<Vector4>(Constant(tangents,new Vector4(tangent.x,tangent.y,tangent.z,1)));}
        var nativeTriangles=mesh.GetTriangles(submesh);
        var triangles=nativeTriangles.ToArray().ToList();var capCentre=oldCount+rows*ring.Length;
        void Face(int a, int b, int c, bool forward)
        {
            triangles.Add(a); triangles.Add(forward ? b : c); triangles.Add(forward ? c : b);
            // A rolled wrist can expose either side of the standalone opening.
            if (trialEnabled)
            {
                triangles.Add(a); triangles.Add(forward ? c : b); triangles.Add(forward ? b : c);
            }
        }
        for(var i=0;i<ring.Length;i++){
            int j = (i + 1) % ring.Length;
            var correct=Vector3.Dot(Vector3.Cross(original[ring[i]]-centre,original[ring[j]]-centre),normal)>0;
            for (int row = 0; row < rows - 1; row++)
            {
                int a = oldCount + row * ring.Length + i;
                int b = oldCount + row * ring.Length + j;
                Face(a + ring.Length, a, b, correct);
                Face(a + ring.Length, b, b + ring.Length, correct);
            }
            Face(capCentre, oldCount + (rows - 1) * ring.Length + i, oldCount + (rows - 1) * ring.Length + j, correct);
        }
        var closedTriangles = new Il2CppStructArray<int>(triangles.ToArray());
        mesh.SetTriangles(closedTriangles,submesh,false);
        LoggerInstance.Msg($"P5-HAND-WRIST sealed mesh={mesh.name} originalVertices={oldCount} boundary={ring.Length} capStart={oldCount} submesh={submesh} nativeMaterial=True contactGeometryUnchanged=True");
        return new P5WristClosure{OriginalVertices=oldCount,CapStart=oldCount,Submesh=submesh,AnatomySubmesh=anatomySubmesh,LeatherRecess=leatherRecess,
            RoundedBareRadius=bareRadius,
            Ring=ring,InteriorJoinRing=inner,Centre=centre,Normal=normal,
            OpenTriangles=trialEnabled ? nativeTriangles : null, ClosedTriangles=trialEnabled ? closedTriangles : null};
    }

    private static void ResolveRoundedWristRows(Vector3 rim, Vector3 centre, Vector3 normal, float radius,
        out Vector3 bevel, out Vector3 inner)
    {
        var radial = rim - centre;
        bevel = centre + radial * .86f + normal * (radius * .23f);
        inner = centre + radial * .48f + normal * (radius * .43f);
    }

    private static void WriteRoundedWristCap(Vector3[] positions, int start, int count, float radius, Vector3 preferredNormal)
    {
        var centre = positions[^1];
        var normal = Vector3.zero;
        for (int i = 0; i < count; i++)
            normal += Vector3.Cross(positions[start + i] - centre, positions[start + (i + 1) % count] - centre);
        normal.Normalize();
        if (Vector3.Dot(preferredNormal, normal) < 0f) normal = -normal;
        for (int i = 0; i < count; i++)
            ResolveRoundedWristRows(positions[start + i], centre, normal, radius,
                out positions[start + count + i], out positions[start + 2 * count + i]);
        positions[^1] = centre + normal * (radius * .46f);
    }
    private static (int, int, int) WristVertexKey(Vector3 p) =>
        (Mathf.RoundToInt(p.x * 100000), Mathf.RoundToInt(p.y * 100000), Mathf.RoundToInt(p.z * 100000));

    private static int[] FindP5HandWristBoundary(Vector3[] vertices,int[] triangles,Vector3 wrist,bool anatomical=false)
    {
        // Native UV seams duplicate positions. Geometric welding is essential;
        // index-only boundaries would falsely close texture seams inside a hand.
        var unique=new Dictionary<(int,int,int),int>();var map=new int[vertices.Length];var representatives=new List<int>();
        for(var i=0;i<vertices.Length;i++){var p=vertices[i];var k=WristVertexKey(p);
            if(!unique.TryGetValue(k,out var n)){n=representatives.Count;unique[k]=n;representatives.Add(i);}map[i]=n;}
        var edges=new Dictionary<(int,int),int>();
        void Edge(int a,int b){if(a==b)return;var k=a<b?(a,b):(b,a);edges.TryGetValue(k,out var count);edges[k]=count+1;}
        for(var i=0;i+2<triangles.Length;i+=3){var a=map[triangles[i]];var b=map[triangles[i+1]];var c=map[triangles[i+2]];Edge(a,b);Edge(b,c);Edge(c,a);}
        var graph=new Dictionary<int,List<int>>();
        void Link(int a,int b){if(!graph.TryGetValue(a,out var l)){l=new List<int>(2);graph[a]=l;}l.Add(b);}
        foreach(var edge in edges)if(edge.Value==1){Link(edge.Key.Item1,edge.Key.Item2);Link(edge.Key.Item2,edge.Key.Item1);}
        var seen=new HashSet<int>();int[] best=null;var distance=.10f*.10f;
        foreach(var seed in graph.Keys){if(seen.Contains(seed))continue;var group=new List<int>();var pending=new Stack<int>();pending.Push(seed);var closed=true;
            while(pending.Count>0){var i=pending.Pop();if(!seen.Add(i))continue;group.Add(i);closed&=graph[i].Count==2;foreach(var n in graph[i])if(!seen.Contains(n))pending.Push(n);}
            if(!closed||group.Count<8||group.Count>128)continue;
            var ordered=new List<int>();var current=seed;var previous=-1;
            do{ordered.Add(representatives[current]);var next=graph[current][0]==previous?graph[current][1]:graph[current][0];previous=current;current=next;}while(current!=seed&&ordered.Count<=group.Count);
            if(current!=seed||ordered.Count!=group.Count)continue;
            var centre=Vector3.zero;foreach(var i in ordered)centre+=vertices[i];centre/=ordered.Count;
            var d=(centre-wrist).sqrMagnitude;
            var radius=ordered.Max(i=>(vertices[i]-centre).magnitude);
            if(radius<(anatomical ? .022f : .01f)||radius>(anatomical ? .064f : .075f))continue;
            if(d>=distance)continue;
            distance=d;best=ordered.ToArray();
        }
        return best;
    }
}
