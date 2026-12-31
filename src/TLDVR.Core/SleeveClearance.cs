using UnityEngine;
namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    // One read per active outfit mesh, only on the first actual wrap. Skin()
    // builds its bindposes from rest in these coordinates. Nothing gets baked,
    // moved or written to the body, sleeves, gloves or authored weights.
    private readonly Dictionary<int,float[]> wrapEnvelopes=new();
    internal float SleeveClearance(int side,float start,float estimate,float[] contour)
    {
        Array.Clear(contour,0,contour.Length);
        if(!surfaces)return estimate;
        float outer=0;
        var wrists=new[]{rest[data.hands[0].wrist],rest[data.hands[1].wrist]};
        var axes=new[]{-RestAxis(0),-RestAxis(1)};
        foreach(var skin in surfaces.GetComponentsInChildren<SkinnedMeshRenderer>(false)){
            if(!skin || !skin.enabled || skin.forceRenderingOff)continue;
            var mesh=skin.sharedMesh;
            if(!mesh || !mesh.isReadable || mesh.vertexCount>120000)continue;
            int id=mesh.GetInstanceID();
            if(!wrapEnvelopes.TryGetValue(id,out var profile)){
                profile=new float[48];
                foreach(var pos in mesh.vertices.ToArray()){
                    for(int n=0;n<2;n++){
                        var delta=pos-wrists[n];
                        if(delta.sqrMagnitude>.063f)continue;
                        var along=axes[n];
                        float d=Vector3.Dot(delta,along);
                        if(d<0 || d>=.24f)continue;
                        float r2=(delta-along*d).sqrMagnitude;
                        if(r2>.010f)continue;
                        int bin=n*24+Mathf.Min(23,(int)(d*100));
                        if(profile[bin]<r2)profile[bin]=r2;
                    }
                }
                if(wrapEnvelopes.Count>=96)wrapEnvelopes.Clear();
                wrapEnvelopes.Add(id,profile);
            }
            for(int i=0;i<24;i++)contour[i]=Mathf.Max(contour[i],profile[side*24+i]);
        }
        // Separate rings along the arm. A bulky cuff should not determine
        // the diameter of all three turns. Interpolate sparse mesh bands.
        for(int i=0;i<24;i++){
            int a=i,b=i;
            while(a>0 && contour[a]==0)a--;
            while(b<23 && contour[b]==0)b++;
            if(contour[a]==0)a=b;
            if(contour[b]==0)b=a;
            float radius=contour[a]<=0?estimate:Mathf.Lerp(Mathf.Sqrt(contour[a]),Mathf.Sqrt(contour[b]),
                (float)(i-a)/Math.Max(1,b-a))+.0015f;
            contour[i+24]=Mathf.Clamp(radius,.032f,.098f);
        }
        for(int i=0;i<24;i++){
            contour[i]=Mathf.Max(contour[i+24],.5f*(contour[Math.Max(24,i+23)]+contour[Math.Min(47,i+25)]));
            if(i==Mathf.Clamp((int)(start*100),0,23))outer=contour[i];
        }
        return outer>0?outer:estimate;
    }
}
