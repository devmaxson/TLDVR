using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private P5HudText PackLabel(FieldPack p,Vector3 position,int width,float size)
    {
        var label=CreateP5HudText("TLDVR-SewnLabel",width,96,39);
        if(label?.Root==null)return null;
        var t=label.Root.transform;
        t.SetParent(p.Bag.transform,false);
        t.localPosition=position;
        t.localScale=Vector3.one*size;
        return label;
    }

    private static Mesh PackOutline(int index)
    {
        var mesh=new Mesh{name="Pack edging"};
        if(SatchelLayout.PageKey(index)){
            float sign=index==9?-1:1;
            mesh.vertices=new Vector3[]{new(-sign*.31f,-.41f,0),new(sign*.34f,0,0),new(-sign*.31f,.41f,0),new(-sign*.16f,0,0)};
            mesh.triangles=new int[]{0,1,3,3,1,2};
            return mesh;
        }
        bool tall=SatchelLayout.Rail(index);
        bool slot=index<9;
        const int half=24,N=2*(half+1);
        var pts=new Vector3[2*N];var tri=new int[N*6];
        for(int i=0;i<N;i++){
            int side=i/(half+1);
            float a=Mathf.PI*(side+(float)(i%(half+1))/half-.5f);
            for(int j=0;j<2;j++){
                float r=(slot?.0325f:tall?.032f:.021f)-j*(slot?.0021f:.0025f);
                float x=(side==0?1:-1)*(slot?0:tall?.083f:.044f)+r*Mathf.Cos(a),y=r*Mathf.Sin(a);
                pts[2*i+j]=tall?new Vector3(y,x,0):new Vector3(x,y,0);
            }
            int v=2*i,w=(v+2)%(N*2),o=i*6;
            tri[o]=v;tri[o+1]=w;tri[o+2]=v+1;
            tri[o+3]=v+1;tri[o+4]=w;tri[o+5]=w+1;
        }
        mesh.vertices=pts;mesh.triangles=tri;
        return mesh;
    }

    private static Vector3 PackCentre(FieldPack p,int i)=>SatchelLayout.Rail(i)?
        new Vector3(i==12?-p.RailX:p.RailX,0,p.RailZ):
        new Vector3(SatchelLayout.X(i),SatchelLayout.Y(i),-.066f);

    private static void FitRails(FieldPack p)
    {
        for(int i=12;i<=13;i++){
            var c=p.Cells[i];
            if(!c.Plate)continue;
            float side=i==12?-1:1;
            var t=c.Plate.transform;
            t.localPosition=PackCentre(p,i)+new Vector3(side*.016f,0,-.038f);
            t.localRotation=Quaternion.Euler(0,-side*66f,0);
            ShadePocket(p,c,i);
        }
    }

    private static Mesh PackMark(bool rifle)
    {
        var points=new List<Vector3>();var indices=new List<int>();
        void Strip(float x,float y,float a,float b,float w){
            int k=points.Count;
            var d=new Vector3(y-b,a-x,0).normalized*(w*.0005f);
            var u=new Vector3(x,y,-1)*.001f;var v=new Vector3(a,b,-1)*.001f;
            points.Add(u+d);points.Add(u-d);points.Add(v-d);points.Add(v+d);
            indices.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        if(rifle){
            Strip(-3,-59,-2,-27,11);Strip(-4,-30,3,-17,7);
            Strip(3,-18,3,22,9);Strip(3,19,3,62,3);Strip(-3,-8,-3,15,3);
            Strip(-3,4,0,4,3);Strip(7,-14,11,-14,3);Strip(11,-15,11,-6,3);
        }else{
            Strip(-2,-51,-7,44,5);Strip(-12,39,12,39,12);
            Strip(10,32,14,46,8);Strip(12,29,18,49,5);
        }
        return new Mesh{name="Side tools",vertices=points.ToArray(),triangles=indices.ToArray()};
    }

    private void CreatePack(FieldPack p,Shader shader)
    {
        var ink=Shader.Find("UI/Default")??Shader.Find("Sprites/Default");
        if(!ink)throw new InvalidOperationException("No transparent slot shader");
        p.Bag=new GameObject("TLDVR-FieldPack"){layer=MotionHandsLayer};
        p.Bag.SetActive(false);
        p.Fabric=new Material(shader){renderQueue=2000};
        RequestPackModel(p);
        for(int i=0;i<p.Cells.Length;i++){
            var c=p.Cells[i];
            c.Plate=GameObject.CreatePrimitive(PrimitiveType.Quad);
            c.Plate.transform.SetParent(p.Bag.transform,false);
            var col=c.Plate.GetComponent<Collider>();
            if(col){col.enabled=false;Object.Destroy(col);}
            c.Plate.layer=MotionHandsLayer;
            // The front rings share the exact depth of the model centers. At
            // arm's length even a small depth offset misaligns opposite eyes.
            c.Plate.transform.localPosition=i<9?PackCentre(p,i):
                new Vector3(SatchelLayout.X(i),SatchelLayout.Y(i),-.024f);
            if(SatchelLayout.PageKey(i))c.Plate.transform.localRotation=Quaternion.Euler(25,0,0);
            if(i==11)c.Plate.transform.localRotation=Quaternion.Euler(-14,0,0);
            var mesh=PackOutline(i);p.Outlines.Add(mesh);
            c.Plate.GetComponent<MeshFilter>().sharedMesh=mesh;
            c.Ink=new Material(ink){renderQueue=2980};
            c.Plate.GetComponent<Renderer>().sharedMaterial=c.Ink;
            if(SatchelLayout.Rail(i)){
                var glyph=c.Glyph=new GameObject("Side tool"){layer=MotionHandsLayer};
                glyph.transform.SetParent(c.Plate.transform,false);
                var symbol=PackMark(i==13);p.Outlines.Add(symbol);
                glyph.AddComponent<MeshFilter>().sharedMesh=symbol;
                glyph.AddComponent<MeshRenderer>().sharedMaterial=c.Ink;
            }
            ShadePocket(p,c,i);
        }
        FitRails(p);
        p.Focus=PackLabel(p,new Vector3(0,.168f,-.029f),345,.00034f);
        if(p.Focus?.Root)p.Focus.Root.transform.localRotation=Quaternion.Euler(-14,0,0);
        if(p.Focus?.Label){
            p.Focus.Label.supportEncoding=true;
            p.Focus.Label.fontSize=52;
        }
        p.Page=PackLabel(p,new Vector3(0,-.186f,-.043f),350,.000393f);
        if(p.Page?.Root)p.Page.Root.transform.localRotation=Quaternion.Euler(25,0,0);
        p.Load=PackLabel(p,new Vector3(0,-.209f,-.054f),520,.000345f);
        if(p.Load?.Root)p.Load.Root.transform.localRotation=Quaternion.Euler(25,0,0);
        if(p.Load?.Label)p.Load.Label.supportEncoding=true;
    }

    private static void ShadePocket(FieldPack p,PackCell c,int i)
    {
        float ease=c.Bright*c.Bright*(3-2*c.Bright);
        bool rail=SatchelLayout.Rail(i),page=SatchelLayout.PageKey(i);
        var s=rail?new Vector3(1+.16f*ease,1+.35f*ease,1):
            Vector3.one*(i<9?1+.53846f*ease:page?.052f*(1+.24f*ease):1+.09f*ease);
        c.Plate.transform.localScale=s;
        c.Ink.color=new Color(.96f,.975f,1f,Mathf.Lerp(page?.84f:rail&&c.Source?.31f:.54f,1,ease));
        if(c.View){
            float show=Mathf.SmoothStep(0,1,c.Reveal);
            c.View.transform.localScale=Vector3.one*(rail?1:Mathf.Lerp(.54f,1,show));
            // Only the focus outline changes on approach. A side weapon
            // stays clamped until Take has a committed grip.
            c.View.transform.localPosition=PackCentre(p,i)+(rail?Vector3.zero:
                Vector3.forward*(.031f*(1-show)));
        }
    }

    private void ShowPackCells(FieldPack p,float dt)
    {
        bool made=false;
        for(int i=0;i<p.Cells.Length;i++){
            var c=p.Cells[i];
            if(!made && c.Source && !c.Loaded){
                made=true;
                var center=PackCentre(p,i);
                if(!PackMiniature(p,c,center)){
                    FreePackObject(c.View);c.View=null;
                    c.Name??=PackLabel(p,new Vector3(center.x,center.y,-.028f),218,.00032f);
                    PackText(c.Name,c.Source.DisplayName);
                }
                c.Loaded=c.View || c.Name?.Root!=null;
                p.Transit.HideReceiving(c);
                ShadePocket(p,c,i);
            }
            float previous=c.Bright;
            // Quarter-second UI size curve. Preserve phase on reversal.
            c.Bright=Mathf.MoveTowards(c.Bright,i==p.Hover?1:0,dt/.25f);
            if(previous!=c.Bright || c.View && c.Reveal<1){
                c.Reveal=Math.Min(1,c.Reveal+dt*7);
                ShadePocket(p,c,i);
            }
        }
    }

    // Only shared graphics resources are referenced. Do not copy the prefab,
    // a GearItem, the other LODs, or any of the original colliders or scripts.
    private static bool PackMiniature(FieldPack p,PackCell c,Vector3 center)
    {
        return PackModel(p,c,center,c.Source.transform,false,Mathf.Abs(center.x)>.15f);
    }

    private static bool PackModel(FieldPack p,PackCell c,Vector3 center,Transform gear,bool shell,bool tall=false)
    {
        var filters=gear.GetComponentsInChildren<MeshFilter>(true);
        if(filters.Length==0 || filters.Length>48)return false;
        var best=new HashSet<int>();var lower=new HashSet<int>();
        foreach(var group in gear.GetComponentsInChildren<LODGroup>(true)){
            var lods=group.GetLODs();
            for(int i=0;i<lods.Length;i++)
                foreach(var renderer in lods[i].renderers)if(renderer)(i==0?best:lower).Add(renderer.GetInstanceID());
        }
        c.View=new GameObject("TLDVR-PackView"){layer=MotionHandsLayer};
        c.View.SetActive(false);
        c.View.transform.SetParent(p.Bag.transform,false);
        c.View.transform.localPosition=center;
        var model=new GameObject("Sample"){layer=MotionHandsLayer}.transform;
        model.SetParent(c.View.transform,false);
        var bounds=new Bounds();
        bool found=false;
        foreach(var f in filters){
            if(!f || !f.sharedMesh || !IsActiveRelativeToRoot(f.transform,gear.transform))continue;
            var renderer=f.GetComponent<MeshRenderer>();
            if(!renderer || (lower.Contains(renderer.GetInstanceID()) && !best.Contains(renderer.GetInstanceID())))continue;
            var basis=gear.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            var mesh=f.sharedMesh;
            if(mesh.vertexCount==0 || mesh.vertexCount>48000)continue;
            var b=mesh.bounds;
            var v=b.extents;
            for(int i=0;i<8;i++){
                var pt=basis.MultiplyPoint3x4(b.center+new Vector3((i&1)==0?v.x:-v.x,(i&2)==0?v.y:-v.y,(i&4)==0?v.z:-v.z));
                if(!found){bounds=new Bounds(pt,Vector3.zero);found=true;}
                else bounds.Encapsulate(pt);
            }
            var part=new GameObject("Piece"){layer=MotionHandsLayer};
            part.transform.SetParent(model,false);
            part.transform.localPosition=basis.MultiplyPoint3x4(Vector3.zero);
            part.transform.localRotation=Quaternion.Inverse(gear.transform.rotation)*f.transform.rotation;
            part.transform.localScale=basis.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var view=part.AddComponent<MeshRenderer>();
            var source=renderer.sharedMaterials;
            var materials=new Material[source.Length];
            for(int i=0;i<source.Length;i++){
                var original=source[i];
                if(!original)continue;
                int id=original.GetInstanceID();
                if(!p.Samples.TryGetValue(id,out var preview)){
                    preview=new Material(p.Fabric.shader){renderQueue=2010};
                    preview.SetFloat("_Kind",36);
                    preview.SetVector("_Surface",new Vector4(shell?1f:0f,0,0,0));
                    p.Samples.Add(id,preview);
                    foreach(var property in new[]{"_MainTex","_BaseMap","_Albedo","_DiffuseTex"}){
                        if(!original.HasProperty(property))continue;
                        var map=original.GetTexture(property);
                        if(!map)continue;
                        preview.mainTexture=map;
                        preview.mainTextureScale=original.GetTextureScale(property);
                        preview.mainTextureOffset=original.GetTextureOffset(property);
                        break;
                    }
                }
                materials[i]=preview;
            }
            view.sharedMaterials=materials;
            view.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var span=bounds.size;
        float length=Mathf.Max(span.x,Mathf.Max(span.y,span.z));
        if(!found || !float.IsFinite(length) || length<.0001f)return false;
        if(shell){
            // Preserve the model's proportions. The plane of the pockets sits
            // just beyond the foremost cloth, not through the model's centre.
            var orient=span.z>span.y && span.z>span.x?Quaternion.Euler(-90,0,0):
                span.x>span.y?Quaternion.Euler(0,0,90):Quaternion.identity;
            float size=.545f/length;
            float depth=(Mathf.Abs((orient*Vector3.right).z)*span.x+
                Mathf.Abs((orient*Vector3.up).z)*span.y+Mathf.Abs((orient*Vector3.forward).z)*span.z)*size;
            float width=(Mathf.Abs((orient*Vector3.right).x)*span.x+
                Mathf.Abs((orient*Vector3.up).x)*span.y+Mathf.Abs((orient*Vector3.forward).x)*span.z)*size;
            p.RailX=Mathf.Clamp(width*.5f+.026f,.20f,.265f);
            p.RailZ=Mathf.Clamp(depth*.44f-.02f,.045f,.141f);
            FitRails(p);
            model.localScale=Vector3.one*size;
            model.localRotation=orient;
            model.localPosition=Vector3.forward*(depth*.5f-.020f)-orient*(bounds.center*size);
            c.View.SetActive(true);
            return true;
        }
        // Fit the whole front miniature (including the cap) within the
        // 60.8 mm clear diameter. Never enlarge the model on hover.
        float scale=.0575f/span.magnitude;
        var turn=span.z>Mathf.Max(span.x,span.y)?Quaternion.Euler(0,81,22):Quaternion.Euler(13,-11,0);
        if(tall){
            // Preserve all three world axes, including native import scale.
            // Put the long axis along the pack and its broad face on the flank.
            Vector3 rootScale=gear.lossyScale;
            Vector3 ext=Vector3.Scale(span,rootScale);
            int longest=ext.y>=ext.x && ext.y>=ext.z?1:ext.z>=ext.x?2:0;
            int thin=(longest+1)%3;
            if(ext[(longest+2)%3]<ext[thin])thin=(longest+2)%3;
            Vector3 Axis(int k)=>k==0?Vector3.right:k==1?Vector3.up:Vector3.forward;
            // Align a pair of axes, not a second shortest arc (undefined at 180 degrees).
            var side=center.x<0?Vector3.left:Vector3.right;
            var basis=Quaternion.LookRotation(Vector3.Cross(Axis(thin),Axis(longest)),Axis(longest));
            turn=Quaternion.LookRotation(Vector3.Cross(side,Vector3.up),Vector3.up)*Quaternion.Inverse(basis);
            if(gear.name.StartsWith("GEAR_Hatchet",StringComparison.Ordinal)){
                if(Vector3.Dot(turn*Vector3.forward,Vector3.forward)<0)turn=Quaternion.Euler(0,180,0)*turn;
                turn=Quaternion.Euler(6,0,0)*turn;
            }
            model.localScale=rootScale;
            model.localRotation=turn;
            model.localPosition=turn*(-Vector3.Scale(bounds.center,rootScale));
            c.View.SetActive(true);
            return true;
        }
        if(gear.name.StartsWith("GEAR_Flare",StringComparison.OrdinalIgnoreCase)){
            var axis=span.x>=span.y && span.x>=span.z?Vector3.right:span.y>=span.z?Vector3.up:Vector3.forward;
            turn=Quaternion.Euler(0,0,-24)*Quaternion.FromToRotation(axis,Vector3.up);
        }
        model.localScale=Vector3.one*scale;
        model.localRotation=turn;
        model.localPosition=turn*(-bounds.center*scale);
        c.View.SetActive(true);
        return true;
    }
}
