using UnityEngine;
namespace TLDVR.Core;

// A hand-sized canvas pack built from rounded panel rings. The cloth, piping,
// buckles and stitched bindings share a single unlit mesh. No physics owner.
internal sealed class SatchelCanvas
{
    private readonly List<Vector3> pos=new();
    private readonly List<Vector2> uv=new();
    private readonly List<Color> colors=new();
    private readonly List<int> indices=new();

    internal Mesh Build(bool heldRight)
    {
        Color cloth=new(.186f,.257f,.26f),edge=new(.083f,.131f,.149f),flap=new(.29f,.348f,.322f);
        Color hide=new(.42f,.226f,.123f),metal=new(.68f,.584f,.39f),rope=new(.63f,.58f,.441f);
        float side=heldRight?1:-1;
        Panel(0,-.021f,.076f,.364f,.475f,.14f,.053f,.022f,cloth);
        Panel(0,-.018f,.012f,.352f,.462f,.037f,.047f,.012f,edge);
        Panel(0,-.017f,.001f,.342f,.452f,.024f,.041f,.009f,cloth);
        Panel(0,0,-.011f,.299f,.302f,.013f,.02f,.004f,edge);
        Panel(0,0,-.017f,.291f,.294f,.009f,.018f,.004f,flap);
        Panel(0,-.19f,-.004f,.30f,.065f,.037f,.017f,.008f,edge);
        Panel(0,.177f,-.004f,.303f,.049f,.035f,.015f,.008f,hide);
        // Rolled lid and web loop.
        Panel(0,.219f,.04f,.359f,.044f,.122f,.021f,.017f,flap);
        Panel(0,.264f,.069f,.112f,.016f,.026f,.007f,.006f,hide);
        for(int i=-1;i<=1;i+=2){
            float x=i*.160f;
            Panel(i*.049f,.249f,.069f,.015f,.04f,.026f,.007f,.006f,hide);
            Panel(i*.115f,.217f,.032f,.024f,.058f,.128f,.007f,.006f,edge);
            Panel(i*.115f,.209f,-.034f,.028f,.018f,.008f,.004f,.002f,metal);
            Panel(i*.115f,.209f,-.039f,.021f,.011f,.004f,.002f,.001f,edge);
            Panel(x,0,-.010f,.012f,.317f,.009f,.005f,.003f,edge);
            Panel(i*.182f,-.105f,.057f,.031f,.179f,.116f,.015f,.012f,edge);
            Panel(i*.184f,-.124f,.043f,.035f,.132f,.109f,.014f,.011f,flap);
            Panel(i*.184f,-.06f,.036f,.039f,.026f,.12f,.011f,.008f,hide);
            for(int j=0;j<21;j++)Panel(x,j*.014f-.14f,-.015f,.0015f,.007f,.001f,.0006f,.0003f,rope);
            for(int j=0;j<19;j++)Panel(j*.014f-.126f,i*.142f,-.022f,.007f,.0015f,.001f,.0006f,.0003f,rope);
        }
        // Open side handle at the actual grip anchor, away from pockets.
        Panel(side*.238f,.117f,.031f,.03f,.156f,.04f,.014f,.012f,hide);
        for(int j=-1;j<=1;j+=2){
            Panel(side*.205f,.117f+j*.07f,.031f,.088f,.024f,.036f,.011f,.009f,edge);
            Panel(side*.235f,.117f+j*.07f,.009f,.012f,.012f,.008f,.006f,.002f,metal);
        }
        var mesh=new Mesh{name="Canvas and leather"};
        mesh.vertices=pos.ToArray();
        mesh.uv=uv.ToArray();
        mesh.colors=colors.ToArray();
        mesh.triangles=indices.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void Panel(float x,float y,float z,float w,float h,float depth,float radius,float bevel,Color color)
    {
        const int steps=5;
        int n=steps*4,start=pos.Count;
        for(int k=0;k<4;k++){
            float inset=k==0||k==3?bevel:0;
            float dx=w*.5f-radius,dy=h*.5f-radius;
            float fz=z+(k switch {0=>-depth*.5f,1=>-depth*.5f+bevel,2=>depth*.5f-bevel,_=>depth*.5f});
            for(int j=0;j<n;j++){
                int corner=j/steps;
                float angle=(corner+(j%steps)/(steps-1f))*MathF.PI*.5f;
                float a=x+(corner is 0 or 3?dx:-dx)+(radius-inset)*MathF.Cos(angle);
                float b=y+(corner<=1?dy:-dy)+(radius-inset)*MathF.Sin(angle);
                pos.Add(new Vector3(a,b,fz));colors.Add(color);
                uv.Add(new Vector2(a+fz*.36f,b+fz*.58f));
                if(k==0)continue;
                int a0=start+(k-1)*n+j,a1=start+(k-1)*n+(j+1)%n;
                indices.Add(a0);indices.Add(a1);indices.Add(a0+n);
                indices.Add(a0+n);indices.Add(a1);indices.Add(a1+n);
            }
        }
        for(int j=1;j<n-1;j++){
            indices.Add(start);indices.Add(start+j+1);indices.Add(start+j);
            indices.Add(start+3*n);indices.Add(start+3*n+j);indices.Add(start+3*n+j+1);
        }
    }
}
