#if !WINTERMUTE
using UnityEngine;
namespace TLDVR.Core;

// Sample the skin at pickup, once. Optimised world rigs don't expose all
// joints. The separate held prop also has a different pivot and topology.
internal struct WildlifeContact
{
    internal WildlifeGrip Zone;
    internal int Side;
    internal Vector3 World,Forward;
    internal bool Measured;
    private static readonly int[] BirdA={903,964,1511,545,206,255,1182,1231};
    private static readonly int[] BirdB={903,964,543,1539,206,365,1203,1362};

    // Only on a Grip edge, outside the ordinary reach. Large audio
    // volumes can report a target even when no limb is near the hand.
    internal static bool AtLimb(Il2Cpp.BaseAi actor,Vector3 palm,out Vector3 point)
    {
        point=default;
        if(!actor || (actor.transform.position-palm).sqrMagnitude>.81f)return false;
        Mesh temporary=null;
        try{
            foreach(var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(false)){
                if(!skin || !skin.enabled || skin.forceRenderingOff || !skin.sharedMesh ||
                    skin.sharedMesh.name is not ("rabbit:mesh_rabbit" or "Ptarmigan_001_Body"))continue;
                temporary=new Mesh{hideFlags=HideFlags.HideAndDontSave};
                skin.BakeMesh(temporary,false);
                if(!Read(skin,temporary,palm,out var site) || site.Zone==WildlifeGrip.Body)return false;
                point=site.World;return (point-palm).sqrMagnitude<=.081f*.081f;
            }
        }catch{return false;}
        finally{if(temporary)UnityEngine.Object.Destroy(temporary);}
        return false;
    }

    internal static bool Read(SkinnedMeshRenderer skin,Mesh bake,Vector3 palm,out WildlifeContact contact)
    {
        contact=default;
        var source=skin.sharedMesh;
        if(!source || source.vertexCount!=bake.vertexCount)return false;
        int n=source.vertexCount;
        var transform=skin.transform;
        var key=source.name;
        Vector3 back,head;
        WildlifeGrip zone=WildlifeGrip.Body;
        Vector3 selected=default;
        float best=.081f*.081f;
        int side=0;
        void Try(Vector3 point,WildlifeGrip label,int sign){
            float d=(point-palm).sqrMagnitude;
            if(d>=best)return;
            best=d;side=sign;zone=label;selected=point;
        }
        if(key=="rabbit:mesh_rabbit" && source.isReadable && n is >1000 and <20000){
            Vector3[] bind=source.vertices,world=bake.vertices;
            int dorsal=-1,nose=-1;
            float closest=float.MaxValue,front=float.MaxValue;
            var local=transform.InverseTransformPoint(palm);
            int limb=-1,torso=-1,face=-1;
            float faceGap=float.MaxValue;
            float bodyGap=float.MaxValue;
            float distance=float.MaxValue;
            for(int i=0;i<n;++i){
                var a=bind[i];
                float d=(a-new Vector3(0,.237f,0)).sqrMagnitude;
                if(d<closest){closest=d;dorsal=i;}
                d=(a-new Vector3(0,.255f,.165f)).sqrMagnitude;
                if(d<front){front=d;nose=i;}
                d=(world[i]-local).sqrMagnitude;
                // Test the *posed surface* of the cheek, crown and muzzle.
                // A single landmark on the far cheek can be several cm behind
                // the near side and made a perfectly valid grab hit the back.
                if(a.y>=.172f && a.y<=.319f && a.z>=.126f){
                    if(d<faceGap){faceGap=d;face=i;}
                    continue;
                }
                // The first loop above the front paw is already at 56–74 mm
                // on both rabbit bodies. Keep the arm up to that loop in the
                // leg zone while excluding the medial belly and chest.
                bool frontAnkle=a.y<=.075f && a.z>.085f && Mathf.Abs(a.x)>.011f;
                if(a.y<=.319f && a.y>.055f && !frontAnkle){
                    if(d<bodyGap){bodyGap=d;torso=i;}
                    continue;
                }
                if(d<distance){distance=d;limb=i;}
            }
            if(dorsal<0 || nose<0 || closest>.0025f || front>.0025f)return false;
            back=transform.TransformPoint(world[dorsal]);head=transform.TransformPoint(world[nose]);
            if(face>=0 && faceGap<=bodyGap && faceGap<=distance)
                Try(transform.TransformPoint(world[face]),WildlifeGrip.Head,0);
            if(torso>=0 && bodyGap<distance && bodyGap<faceGap)best=0;
            if(limb>=0){
                var p=bind[limb];
                Try(transform.TransformPoint(world[limb]),p.y>.319f?WildlifeGrip.Ears:
                    p.z>.055f?WildlifeGrip.Forepaw:WildlifeGrip.Hindpaw,p.x>0?1:-1);
            }
        }else if(key=="Ptarmigan_001_Body" && n is 2288 or 2330){
            // The two shipping bird bodies are non-readable. Landmark
            // pairs measured on their bind poses, never on a wing or tail.
            var ids=n==2288?BirdA:BirdB;
            Vector3[] v=bake.vertices;
            Vector3 Pair(int i)=>transform.TransformPoint((v[ids[i]]+v[ids[i+1]])*.5f);
            back=Pair(0);head=Pair(2);
            Try(Pair(4),WildlifeGrip.Foot,1);Try(Pair(6),WildlifeGrip.Foot,-1);
        }else return false;
        if((palm-head).sqrMagnitude<.061f*.061f)Try(head,WildlifeGrip.Head,0);
        var dir=head-back;
        if(dir.sqrMagnitude is <.0025f or >.16f)return false;
        if(zone==WildlifeGrip.Body || (back-palm).sqrMagnitude<best){
            zone=WildlifeGrip.Body;side=0;selected=back;
        }
        contact=new WildlifeContact{Zone=zone,Side=side,World=selected,Forward=dir,Measured=true};
        return true;
    }
}
#endif
