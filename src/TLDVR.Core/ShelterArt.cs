using UnityEngine;
#if !WINTERMUTE
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
#endif
using UnityEngine.Rendering;

namespace TLDVR.Core;

// Only renderers on the title layer. The user's scene, inventory, and prefab
// behaviours never participate. Handles live as long as their renderers.
internal sealed class TitleRoom : IDisposable
{
    private readonly Action<string> log;
    private readonly Func<string,GameObject> spawn;
#if !WINTERMUTE
    private readonly Dictionary<string,AsyncOperationHandle<GameObject>> models=new();
    private readonly Dictionary<string,AsyncOperationHandle<Material>> materials=new();
    private readonly record struct Piece(string Name, float X,float Y,float Z,float Yaw, params string[] Finish);
    // Only the chosen room acquires references. Both use the same head anchor,
    // stereo camera, native menu surface and pointer.
    private readonly bool cave;
    internal bool CaveSelected=>cave;
    internal bool Empty {get;}
    private Piece[] Layout=>cave?Cave:Cabin;
    private const string Rock="TRN_CaveBigA2_Volcanic_Prefab", Bag="GEAR_BedRoll",
        Fire="INTERACTIVE_CampFire", Drift="FX_SnowDriftTerrain_Heavy",
        Snow="TRN_SnowClumpFlat_M", Pine="TRN_PineTreeSmall_SingleA_Prefab",
        Fir="TRN_PineTreeSmall_SingleC_Prefab", Lantern="GEAR_KeroseneLampB";
    private const string Powder="FX_SnowDriftPatch_Light", Glow="OBJ_TrailerWindow",
        FrostA="OBJ_LakeCabinWindowSnowA", FrostB="OBJ_LakeCabinWindowSnowB",
        Frost="TRN_GroundSnowPaintyA_NoDecal_Dif", Back="GLB_GlowExt_A01";
    private const float CaveHeading=166f;
    private static readonly Piece[] Cave={
        new(Rock,0,0,0,26),
        new(Bag,1.62f,-1.709f,1.51f,78),
        new(Fire,-.56f,-1.416f,1.51f,0),
        new(Lantern,2.45f,-1.656f,.92f,-24),
        new(Snow,4.92f,-2.16f,5.83f,39,"TRN_Snow_A07"),
        new(Snow,5.75f,-1.89f,6.97f,39,"TRN_Snow_A07"),
        new(Snow,7.88f,-1.96f,10.21f,39,"TRN_Snow_A07"),
        new(Pine,6.99f,-2.14f,8.85f,75),
        new(Fir,8.50f,-2.09f,8.62f,107),
        new(Fir,7.44f,-2.06f,10.06f,-39),
        new(Pine,9.25f,-2.08f,9.52f,-89),
        new(Pine,7.25f,-2.14f,12.41f,-83),
        // The entire overhang ends at 9.591 m along the mouth normal.
        // Wind travels across that normal, behind the rock and ahead of the trees.
        new(Drift,8.82f,-1.23f,6.55f,-55),
        new(Drift,8.48f,-.58f,6.91f,-55),
        new(Powder,8.79f,1.52f,6.78f,-55),
        new(Powder,8.53f,.67f,6.86f,-55),
        new(Powder,8.45f,-.21f,6.69f,-55),
        new(Powder,8.62f,-.87f,6.54f,-55)
    };
    private static readonly Piece[] Cabin={
        new("STR_LakeCabinInteriorA",0,0,0,0,"GLB_WoodWallRed_D04_Flat","GLB_WoodWallRed_D02"),
        new("OBJ_LakeCabinWindowB",2.542f,1.835f,-1.768f,0,"GLB_WoodWallNatural_C01_Flat"),
        new("OBJ_LakeCabinWindowA",2.542f,1.835f,1.685f,0,"GLB_WoodWallNatural_C01_Flat"),
        new("OBJ_LakeCabinWindowA",-2.498f,1.835f,-1.781f,180,"GLB_WoodWallNatural_C01_Flat"),
        // LakeCabinA's original glass, snow geometry and luminous backing.
        new("OBJ_LakeCabinGlassA",2.519f,1.835f,-1.776f,0,"STR_WindowGlassMix_A01_ExtAlpha"),
        new("OBJ_LakeCabinGlassA",2.519f,1.835f,1.690f,0,"STR_WindowGlassMix_A01_ExtAlpha"),
        new("OBJ_LakeCabinGlassA",-2.475f,1.835f,-1.786f,180,"STR_WindowGlassMix_A01_ExtAlpha"),
        new(FrostB,2.579f,1.610f,-1.768f,0,Frost),
        new(FrostA,2.579f,1.852f,1.685f,0,Frost),
        new(FrostA,-2.535f,1.852f,-1.781f,180,Frost),
        new(Glow,2.085f,1.835f,-1.769f,0,Back),
        new(Glow,2.085f,1.835f,1.695f,0,Back),
        new(Glow,-2.041f,1.835f,-1.791f,180,Back),
        new("OBJ_LakeCabinInteriorDoor",-2.45f,1.27f,1.08f,180,"STR_DoorWood_I01","GLB_WoodWallNatural_C01_Flat"),
        new("OBJ_WindowBlindsA_Prefab",2.37f,2.57f,-1.83f,90),
        new("OBJ_WindowBlindsE_Prefab",2.37f,2.57f,1.63f,90),
        new("OBJ_WindowBlindsD_Prefab",-2.35f,2.57f,-1.76f,-90),
        new("OBJ_TableWoodC_Prefab",2.04f,-.05f,-.01f,90),
        new("Obj_ChairWoodB_Prefab",.91f,0,-1.27f,34),
        new("OBJ_RugC_Prefab",-.17f,0,-.36f,-79.4f),
        new("OBJ_RugG_Prefab",.55f,0,-2.82f,90),
        new("INTERACTIVE_BunkBed",.53f,-.01f,-2.88f,92.4f),
        new("INTERACTIVE_PotBellyStove",1.46f,0,2.68f,32),
        new("OBJ_CushionedBenchC2_Prefab",-.76f,0,2.97f,-90),
        new("OBJ_RainbowTroutMount_Prefab",-1.53f,1.75f,-3.50f,0),
        new("OBJ_PottedPlantC_Prefab",2.13f,.682f,1.64f,-70),
        new("OBJ_LampI_Prefab",1.48f,3.01f,-3.57f,0),
        new("OBJ_LampI_Prefab",-1.48f,3.01f,-3.57f,0),
        new("OBJ_LampI_Prefab",1.48f,3.01f,3.51f,180),
        new("OBJ_LampI_Prefab",-1.48f,3.01f,3.51f,180),
        new("OBJ_LampC_Prefab",2.27f,0,-3.29f,0),
        new("Obj_BenchC_Prefab",-2.27f,-.03f,-.65f,89.4f),
        new("CONTAINER_SteamerTrunk",2.12f,0,1.60f,-90),
        new("OBJ_OldPictureFrameA_Prefab",.43f,2.68f,3.5f,180),
        new("OBJ_OldPictureFrameB_Prefab",-.42f,2.68f,3.51f,180),
        new("OBJ_PictureFrameE_Prefab",-1.67f,1.98f,3.49f,180),
        new("OBJ_PictureFrameA_Prefab",-.03f,2.9f,-3.55f,0),
        new("OBJ_BookDOpen_Prefab",1.77f,.825f,-.08f,-70),
        new("OBJ_CupA_Prefab",1.73f,.835f,-.47f,15),
        new("GEAR_KeroseneLampB",1.98f,.825f,-.69f,25),
        new("OBJ_ClockRadio_Prefab",2.20f,.825f,.55f,85)
    };

    private void Effects(GameObject source,Transform target,bool snow,bool wick=false)
    {
        // Only single leaf emitters. No light, audio, damage, scripts or
        // interactive root may become active in this presentation.
        foreach(var ps in source.GetComponentsInChildren<ParticleSystem>(true))
        {
            var node=ps.transform;
            if(node.childCount!=0) continue;
            if(snow)
            {
                if(node.name!=(target.name==Powder?"FX_SnowFlakes":"FX_SnowSheets")) continue;
            }
            else if(node.parent.name!="FX_Stage4_Full" ||
                !(node.name.StartsWith("Flame ") || node.name=="Sparkles")) continue;
            if(target.gameObject.activeInHierarchy) throw new InvalidOperationException("effects require inactive room");
            if(wick&&!node.name.StartsWith("Flame "))continue;
            var fx=UnityEngine.Object.Instantiate(ps.gameObject,target,false);
            fx.SetActive(false);
            fx.layer=target.gameObject.layer;
            foreach(var script in fx.GetComponents<MonoBehaviour>())
                if(script) UnityEngine.Object.DestroyImmediate(script);
            if(fx.GetComponents<Component>().Length!=3 || !fx.GetComponent<ParticleSystemRenderer>()) continue;
            if(snow)
            {
                bool powder=target.name==Powder;
                fx.transform.localPosition=Vector3.zero;
                fx.transform.localRotation=Quaternion.Euler(powder?12:0,0,0);
                fx.transform.localScale=powder?new Vector3(1.35f,1.92f,1.6f):Vector3.one;
                // Keep native size and color over lifetime. Supply the world lighting
                // and particles with local wind in the title scene.
                // Bound travel to the exterior in the rotating shelter's frame.
                var emitter=fx.GetComponent<ParticleSystem>();
                emitter.Stop();
                var main=emitter.main;
                main.loop=true;
                main.simulationSpace=ParticleSystemSimulationSpace.Local;
                main.scalingMode=ParticleSystemScalingMode.Shape;
                main.startLifetime=powder?1.14f:1.75f;
                main.startSpeed=powder?6.7f:4.65f;
                main.startSize=powder?.144f:2.65f;
                main.maxParticles=powder?650:120;
                if(powder)
                {
                    main.startColor=Color.white;
                }
                var wind=emitter.velocityOverLifetime;
                wind.enabled=false;
                var forces=emitter.externalForces;
                forces.enabled=false;
                var shape=emitter.shape;
                shape.shapeType=ParticleSystemShapeType.Box;
                shape.position=Vector3.zero;
                var emission=emitter.emission;
                emission.rateOverTime=powder?486f:30f;
                var map=powder?flakes.Result:drifting.Result;
                if(shader && map)
                {
                    int kind=powder?19:18;
                    if(!local.TryGetValue((0,kind),out var weather))
                    {
                        weather=new Material(shader){mainTexture=map};
                        Frame(weather);
                        Transparent(weather,kind,5,10,3000);
                        local.Add((0,kind),weather);
                    }
                    fx.GetComponent<ParticleSystemRenderer>().sharedMaterial=weather;
                }
            }
            var system=fx.GetComponent<ParticleSystem>();
            system.Stop();
            var cycle=system.main;
            // The stripped player omits Unity culling and time mode setters. Advance these isolated effects explicitly.
            if(wick){
                fx.transform.localPosition=Vector3.zero;
                cycle.scalingMode=ParticleSystemScalingMode.Hierarchy;
                cycle.simulationSpace=ParticleSystemSimulationSpace.Local;
                cycle.loop=true;
            }
            fx.SetActive(true);
            effects.Add(system);
            if(wick)return;
        }
    }

    private readonly List<ParticleSystem> effects=new();
    private readonly List<(Transform tree,Quaternion basis)> pines=new();
    private static readonly int HubClock=Shader.PropertyToID("_TldHubClock");
    private AsyncOperationHandle<Texture2D> windowA,windowB,flakes,drifting;
    private static void Transparent(Material m,int kind,int src,int dst,int queue)
    {
        m.SetFloat("_Kind",kind);
        m.SetFloat("_Src",src);
        m.SetFloat("_Dst",dst);
        m.SetFloat("_Write",0);
        m.SetFloat("_Faces",0);
        m.renderQueue=queue;
    }
    private void Frame(Material mat)
    {
        var o=room.position;
        var axis=room.right;
        mat.SetVector("_Origin",new Vector4(o.x,o.y,o.z,0));
        mat.SetVector("_Axis",new Vector4(axis.x,axis.z,-axis.z,axis.x));
    }

    // Primary addresses, resolved by the running game's catalog.
    private static readonly Dictionary<string,string> Keys=new(){
        [Powder]="Assets/ArtAssets/FX/Enhancements/Snow_Blowing/FX_SnowDriftPatch_Light.prefab",
        [Glow]="Assets/ArtAssets/Env/Objects/OBJ_TrailerWindows/OBJ_TrailerWindow.FBX",
        [Back]="Assets/ArtAssets/Materials/Global/GLB_GlowExt_A01.mat",
        [FrostA]="Assets/ArtAssets/Env/Objects/OBJ_LakeCabinWindows/OBJ_LakeCabinWindowSnowA.fbx",
        [FrostB]="Assets/ArtAssets/Env/Objects/OBJ_LakeCabinWindows/OBJ_LakeCabinWindowSnowB.fbx",
        [Frost]="Assets/ArtAssets/Env/Terrains/Objects/Materials/TRN_GroundSnowPaintyA_NoDecal_Dif.mat",
        [Rock]="Assets/ArtAssets/Env/Terrains/Objects/TRN_CaveBigA2_Volcanic_Prefab.prefab",
        [Snow]="Assets/ArtAssets/Env/Terrains/Objects/TRN_SnowDetail_Group/TRN_SnowClumpFlat_M.FBX",
        ["TRN_Snow_A07"]="Assets/ArtAssets/Materials/Global/TRN_Snow_A07.mat",
        [Pine]="Assets/ArtAssets/Env/Trees Ambient-Occlusion/Trees_Single/TRN_PineTreeSmall_SingleA_Prefab.prefab",
        [Fir]="Assets/ArtAssets/Env/Trees Ambient-Occlusion/Trees_Single/TRN_PineTreeSmall_SingleC_Prefab.prefab",
        [Fire]=Fire,[Bag]=Bag,
        [Drift]="Assets/ArtAssets/FX/Enhancements/Snow_Blowing/FX_SnowDriftTerrain_Heavy.prefab",
        ["STR_LakeCabinInteriorA"]="Assets/ArtAssets/Env/Structures/STR_LakeCabinInteriors/STR_LakeCabinInteriorA.fbx",
        ["OBJ_LakeCabinWindowA"]="Assets/ArtAssets/Env/Objects/OBJ_LakeCabinWindows/OBJ_LakeCabinWindowA.fbx",
        ["OBJ_LakeCabinWindowB"]="Assets/ArtAssets/Env/Objects/OBJ_LakeCabinWindows/OBJ_LakeCabinWindowB.fbx",
        ["OBJ_LakeCabinGlassA"]="Assets/ArtAssets/Env/Objects/OBJ_LakeCabinWindows/OBJ_LakeCabinGlassA.fbx",
        ["OBJ_LakeCabinInteriorDoor"]="Assets/ArtAssets/Env/Structures/STR_LakeCabinInteriors/OBJ_LakeCabinInteriorDoor.fbx",
        ["OBJ_WindowBlindsA_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_InteriorDeco/OBJ_WindowBlindsA_Prefab.prefab",
        ["OBJ_WindowBlindsD_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_InteriorDeco/OBJ_WindowBlindsD_Prefab.prefab",
        ["OBJ_WindowBlindsE_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_InteriorDeco/OBJ_WindowBlindsE_Prefab.prefab",
        ["OBJ_RugC_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_Rugs/OBJ_RugC_Prefab.prefab",
        ["OBJ_RugG_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_Rugs/OBJ_RugG_Prefab.prefab",
        ["OBJ_TableWoodC_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_TableWoodC/OBJ_TableWoodC_Prefab.prefab",
        ["OBJ_RainbowTroutMount_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_InteriorDeco/OBJ_RainbowTroutMount_Prefab.prefab",
        ["OBJ_PottedPlantC_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_InteriorDeco/OBJ_PottedPlantC_Prefab.prefab",
        ["Obj_ChairWoodB_Prefab"]="Assets/ArtAssets/Env/Objects/Obj_ChairWoodB/Obj_ChairWoodB_Prefab.prefab",
        ["INTERACTIVE_BunkBed"]="Assets/Prefabs/Interactive/INTERACTIVE_BunkBed.prefab",
        ["OBJ_CushionedBenchC2_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_WoodTables/OBJ_CushionedBenchC2_Prefab.prefab",
        ["INTERACTIVE_PotBellyStove"]="Assets/Prefabs/Interactive/INTERACTIVE_PotBellyStove.prefab",
        ["OBJ_LampI_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_HouseLights/OBJ_LampI_Prefab.prefab",
        ["OBJ_LampC_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_HouseLights/OBJ_LampC_Prefab.prefab",
        ["OBJ_CupA_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_CupA/OBJ_CupA_Prefab.prefab",
        ["OBJ_BookDOpen_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_Books/OBJ_BookDOpen_Prefab.prefab",
        ["OBJ_ClockRadio_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_InteriorAppliances/OBJ_ClockRadio_Prefab.prefab",
        ["OBJ_PictureFrameE_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_PictureFrames/OBJ_PictureFrameE_Prefab.prefab",
        ["OBJ_PictureFrameA_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_PictureFrames/OBJ_PictureFrameA_Prefab.prefab",
        ["OBJ_OldPictureFrameA_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_OldFrames/OBJ_OldPictureFrameA_Prefab.prefab",
        ["OBJ_OldPictureFrameB_Prefab"]="Assets/ArtAssets/Env/Objects/OBJ_OldFrames/OBJ_OldPictureFrameB_Prefab.prefab",
        ["Obj_BenchC_Prefab"]="Assets/ArtAssets/Env/Objects/Obj_BenchC/Obj_BenchC_Prefab.prefab",
        ["CONTAINER_SteamerTrunk"]="CONTAINER_SteamerTrunk",
        ["GEAR_KeroseneLampB"]="GEAR_KeroseneLampB",
        ["GLB_WoodWallRed_D04_Flat"]="Assets/ArtAssets/Materials/Global/GLB_WoodWallRed_D04_Flat.mat",
        ["GLB_WoodWallRed_D02"]="Assets/ArtAssets/Materials/Global/GLB_WoodWallRed_D02.mat",
        ["GLB_WoodWallNatural_C01_Flat"]="Assets/ArtAssets/Materials/Global/GLB_WoodWallNatural_C01_Flat.mat",
        ["STR_WindowGlassMix_A01_ExtAlpha"]="Assets/ArtAssets/Materials/Global/STR_WindowGlassMix_A01_ExtAlpha.mat",
        ["STR_DoorWood_I01"]="Assets/ArtAssets/Materials/Global/STR_DoorWood_I01.mat",
    };
    private Transform room;
    private Light lantern;
    private int count;
    private float next,lastFx;
    private bool started,finished;

    internal TitleRoom(Func<string,GameObject> spawn,Action<string> log,bool cave,bool empty)
    {
        this.cave=cave;
        Empty=empty;
        this.spawn=spawn;
        this.log=log;
    }

    internal void Animate(float now)
    {
        if(finished)
        {
            if(!Empty)Shader.SetGlobalFloat(HubClock,now);
            if(now-lastFx>=.022f){
                float dt=Mathf.Min(.075f,now-lastFx);lastFx=now;
                foreach(var effect in effects)if(effect)effect.Simulate(dt,false,false,false);
            }
            for(int j=0;j<pines.Count;j++){
                var (tree,basis)=pines[j];
                if(tree)tree.localRotation=Quaternion.AngleAxis(2.1f+1.48f*Mathf.Sin(2.61f*now+j*.55f)+.67f*Mathf.Sin(4.1f*now+j),Vector3.forward)*basis;
            }
            if(lantern) lantern.intensity=1.86f+.06f*Mathf.Sin(now*4f)+.04f*Mathf.Sin(now*7f);
            return;
        }
        if(now<next) return;
        next=now+.06f;
        try
        {
            if(!started)
            {
                started=true;
                if(Empty){
                    finished=true;
                    room=spawn("TLDVR-Black").transform;
                    log($"room requests=0+0+0 t={now:F2}");
                    log($"Black visible renderers=0 lit=0 t={now:F2} particles=0");
                    return;
                }
                foreach(var piece in Layout)
                {
                    if(!models.ContainsKey(piece.Name))
                        models.Add(piece.Name,Addressables.LoadAssetAsync<GameObject>(Keys[piece.Name]));
                    foreach(var name in piece.Finish)
                        if(!materials.ContainsKey(name))
                            materials.Add(name,Addressables.LoadAssetAsync<Material>(Keys[name]));
                }
                if(!cave)
                {
                    models.Add(Fire,Addressables.LoadAssetAsync<GameObject>(Keys[Fire]));
                    models.Add(Pine,Addressables.LoadAssetAsync<GameObject>(Keys[Pine]));
                    drifting=Addressables.LoadAssetAsync<Texture2D>("Assets/ArtAssets/Textures/FX/FX_SnowDrift_02.tga");
                    windowA=Addressables.LoadAssetAsync<Texture2D>("Assets/ArtAssets/Textures/FX/FX_LightCookieWindow_31.tga");
                    windowB=Addressables.LoadAssetAsync<Texture2D>("Assets/ArtAssets/Textures/FX/FX_LightCookieWindow_28.tga");
                }
                else
                {
                    flakes=Addressables.LoadAssetAsync<Texture2D>("Assets/ArtAssets/Textures/FX/FX_SnowFlakeA.tga");
                    drifting=Addressables.LoadAssetAsync<Texture2D>("Assets/ArtAssets/Textures/FX/FX_SnowDrift_02.tga");
                }
                log($"room requests={models.Count}+{materials.Count}+2 t={now:F2}");
                return;
            }
            if((cave?(!flakes.IsDone || !drifting.IsDone):(!windowA.IsDone || !windowB.IsDone || !drifting.IsDone)) || models.Values.Any(h=>!h.IsDone) || materials.Values.Any(h=>!h.IsDone)) return;
            finished=true;
            room=spawn(cave?"TLDVR-Cave":"TLDVR-LakeCabin").transform;
            room.gameObject.SetActive(false);
            ReadLight();
            room.localPosition=cave?Vector3.zero:new Vector3(0,-1.58f,.43f);
            // Turn the set once about the start. Leave both XR eyes and the menu anchor alone.
            room.localRotation=Quaternion.Euler(0,cave?CaveHeading:90f,0);
            bool weatherReady=false;
            if(!cave && shader){
                try{OutsideWeather();weatherReady=true;}
                catch(Exception e){log("cabin exterior unavailable: "+e.Message);}
            }
            foreach(var piece in Layout)
            {
                if(weatherReady && piece.Name==Glow)continue;
                int before=count;
                try { Place(piece); }
                catch(Exception e) { log($"skip {piece.Name}: {e.Message}"); }
                if(count==before && piece.Name!=Drift && piece.Name!=Powder)
                {
                    log($"no mesh {piece.Name}");
                    if(before==0) return;
                }
            }
            if(cave)
            {
                try
                {
                    if(shader)
                    {
                        var sky=GameObject.CreatePrimitive(PrimitiveType.Quad);
                        sky.name="TLDVR-Sky";
                        sky.layer=room.gameObject.layer;
                        sky.transform.SetParent(room,false);
                        sky.transform.localPosition=new Vector3(15,0,18);
                        sky.transform.localRotation=Quaternion.Euler(0,40,0);
                        sky.transform.localScale=new Vector3(42,32,1);
                        UnityEngine.Object.Destroy(sky.GetComponent<Collider>());
                        var weather=new Material(shader);
                        local.Add((0,16),weather);
                        weather.SetFloat("_Kind",16);
                        Frame(weather);
                        sky.GetComponent<MeshRenderer>().sharedMaterial=weather;
                        RequestDetail(drifting.Result);
                        RequestDetail(flakes.Result);
                        // Two narrow, depth-tested layers seen through the mouth.
                        // Both are behind the outermost rock (9.591 m). Nothing is
                        // attached to the camera or painted onto the rock.
                        for(int i=0;i<2;++i)
                        {
                            var sheet=GameObject.CreatePrimitive(PrimitiveType.Quad);
                            sheet.name="TLDVR-Squall-"+i;
                            sheet.layer=sky.layer;
                            sheet.transform.SetParent(room,false);
                            var rot=Quaternion.Euler(0,35,0);
                            sheet.transform.localRotation=rot;
                            sheet.transform.localPosition=rot*new Vector3(.42f,.5f,i==0?10.44f:9.72f);
                            sheet.transform.localScale=new Vector3(8,6,1);
                            UnityEngine.Object.Destroy(sheet.GetComponent<Collider>());
                            var gust=new Material(shader){mainTexture=drifting.Result};
                            local.Add((i,25),gust);
                            Frame(gust);
                            Transparent(gust,25,5,10,3001+i);
                            gust.SetVector("_Surface",new Vector4(i,0,0,0));
                            sheet.GetComponent<MeshRenderer>().sharedMaterial=gust;
                        }
                    }

                } catch(Exception e) { log($"snow unavailable: {e}"); }
            }
            else if(!shader)
            {
                Lamp(new Vector3(0,2.5f,0),new Color(.84f,.88f,1f),1.2f,8f);
                Lamp(new Vector3(1.15f,.59f,2.23f),new Color(1f,.49f,.20f),1.7f,4f);
                lantern=Lamp(new Vector3(1.70f,1.17f,-.69f),new Color(1f,.64f,.32f),1.86f,4.6f);
            }
            room.gameObject.SetActive(true);
            foreach(var effect in effects) if(effect){effect.Simulate(.85f,false,true,false);lastFx=now;}
            log($"{(cave?"CaveBigA2":"LakeCabinA")} visible renderers={count} lit={local.Count} t={now:F2} particles={effects.Count}");
        }
        catch(Exception e)
        {
            finished=true;
            log($"room unavailable: {e}");
        }
    }

    // The title camera has no scene lightmaps. One unshadowed pass uses the
    // game's own diffuse and stove maps, never altering the source material.
#else
    // The first four episodes do not ship the Addressables catalog used
    // by the Survival cabin. Keep the existing dark menu and shared ray shader.
    private Transform room;
    internal bool Empty=>true;
    internal bool CaveSelected=>false;

    internal TitleRoom(Func<string,GameObject> spawn,Action<string> log,bool cave,bool empty)
    {
        this.spawn=spawn;
        this.log=log;
    }

    internal void Animate(float now)
    {
        if(!room)room=spawn("TLDVR-Black").transform;
    }
#endif
    private static AssetBundle lighting;
    private static string lightPath;
    private static Shader shader;
    internal static Shader PresentationShader=>shader;
    internal Transform Anchor=>room;
    internal void WarmLight()=>ReadLight();
#if !WINTERMUTE
    private readonly Dictionary<(int id,int kind),Material> local=new();
#endif

    private void ReadLight()
    {
        if(lighting || shader) return;
        try
        {
            using var stream=typeof(TitleRoom).Assembly.GetManifestResourceStream("TLDVR.WindowLight");
            if(stream==null) return;
            // Use the same on-disk bundle path as the established avatar loader.
            var path=Path.Combine(Path.GetTempPath(),"TLDVR-Lake-"+Guid.NewGuid().ToString("N")+".bundle");
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                lightPath=path;
                stream.CopyTo(file);
            }
            lighting=AssetBundle.LoadFromFile(path);
            if(!lighting) throw new InvalidOperationException("lighting bundle unavailable");
            var asset=lighting.LoadAsset("Assets/WindowLight.shader");
            if(!asset) throw new InvalidOperationException("shader unavailable");
            var candidate=asset.TryCast<Shader>();
            if(candidate && candidate.isSupported)
            {
                shader=candidate;
                shader.hideFlags=HideFlags.HideAndDontSave;
                lighting.Unload(false);
                lighting=null;
            }
            // The data is already read, remove the temporary file when unlocked.
            try { File.Delete(lightPath);lightPath=null; } catch(IOException) { }
            log($"room light={(shader?shader.name:"native")}");
        }
        catch(Exception ex) { log($"native light fallback: {ex}"); }
    }
#if !WINTERMUTE

    // The title camera is isolated from the scene's streaming cameras. Keep
    // only maps used here resident. Never replace an existing external request.
    private readonly Dictionary<int,Texture2D> requested=new();
    private void RequestDetail(Texture texture)
    {
        if(!texture) return;
        try
        {
            var map=texture.TryCast<Texture2D>();
            if(!map || !map.streamingMipmaps || map.requestedMipmapLevel>=0) return;
            int id=map.GetInstanceID();
            if(requested.ContainsKey(id)) return;
            requested.Add(id,map);
            map.requestedMipmapLevel=0;
        }
        catch(Exception ex) { log($"room texture stream: {ex.Message}"); }
    }

    private void ReleaseDetail()
    {
        int cleared=0;
        foreach(var map in requested.Values)
        {
            try
            {
                if(!map || map.requestedMipmapLevel!=0) continue;
                map.ClearRequestedMipmapLevel();
                cleared++;
            }
            catch(Exception e) { log($"release: {e.Message}"); }
        }
        if(requested.Count>0) log($"room textures released={cleared}/{requested.Count}");
        requested.Clear();
    }

    // One static mesh for every flake on both sides of the house. The vertex
    // shader moves all four corners together in room space. There are no
    // particle GameObjects, frame allocations, physics or per-eye randoms.
    private Mesh squallMesh;
    private void OutsideWeather()
    {
        const int flakesPerSide=7900;
        var rng=new System.Random(26337);
        float RandomUnit()=>(float)rng.NextDouble();
        var vertices=new Vector3[flakesPerSide*8];
        var seeds=new Vector3[vertices.Length];
        var uv=new Vector2[vertices.Length];
        var faces=new int[flakesPerSide*12];
        for(int i=0;i<flakesPerSide*2;++i){
            float d=RandomUnit();
            var centre=new Vector3((i%2==0?1f:-1f)*(3.62f+6.83f*d),
                RandomUnit()*6-1,RandomUnit()*24-12);
            var seed=new Vector3(RandomUnit()*2-1,RandomUnit()*2-1,RandomUnit()*2-1);
            int k=4*i,j=6*i;
            for(int q=0;q<4;q++){
                vertices[k+q]=centre;
                seeds[k+q]=seed;
                uv[k+q]=new Vector2(q&1,q>>1);
            }
            faces[j]=k;faces[j+1]=k+1;faces[j+2]=k+2;
            faces[j+3]=k+2;faces[j+4]=k+1;faces[j+5]=k+3;
        }
        var flurry=spawn("TLDVR-CabinSquall");
        flurry.transform.SetParent(room,false);
        squallMesh=new Mesh{name="Cabin wind",vertices=vertices,normals=seeds,uv=uv,triangles=faces};
        squallMesh.bounds=new Bounds(Vector3.up*2,new Vector3(23,8.5f,25));
        flurry.AddComponent<MeshFilter>().sharedMesh=squallMesh;
        var particles=flurry.AddComponent<MeshRenderer>();
        particles.shadowCastingMode=ShadowCastingMode.Off;
        particles.receiveShadows=false;
        var fall=new Material(shader);
        local.Add((0,26),fall);
        Frame(fall);Transparent(fall,26,5,10,3010);
        particles.sharedMaterial=fall;
        var sky=new Material(shader);
        local.Add((0,27),sky);
        Frame(sky);sky.SetFloat("_Kind",27);sky.SetFloat("_Faces",0);
        var mist=new Material(shader);
        local.Add((0,29),mist);
        Frame(mist);Transparent(mist,29,5,10,3008);
        if(drifting.Result)mist.mainTexture=drifting.Result;
        void Surround(float x,Material mat){
            var o=GameObject.CreatePrimitive(PrimitiveType.Quad);
            o.name="TLDVR-WeatherOutside";
            o.layer=room.gameObject.layer;
            var col=o.GetComponent<Collider>();
            if(col){col.enabled=false;UnityEngine.Object.Destroy(col);}
            o.transform.SetParent(room,false);
            o.transform.localPosition=new Vector3(x,1.58f,0);
            o.transform.localRotation=Quaternion.Euler(0,90,0);
            o.transform.localScale=new Vector3(39,23,1);
            var draw=o.GetComponent<MeshRenderer>();
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.receiveShadows=false;
            draw.sharedMaterial=mat;
        }
        foreach(var side in new[]{-1f,1f}){
            Surround(side*12.2f,sky);
            if(drifting.Result)Surround(side*7.26f,mist);
            if(models[Pine].Result){
                Place(new Piece(Pine,side*6.4f,-.58f,-4.5f,23));
                Place(new Piece(Pine,side*8.15f,-.81f,-2.36f,186));
                Place(new Piece(Pine,side*7.64f,-.55f,4.2f,-16));
                Place(new Piece(Pine,side*9.39f,-1.15f,7.15f,130));
            }
        }
        log($"Cabin exterior flakes={flakesPerSide*2} trees={pines.Count} spindrift={(bool)drifting.Result}");
    }

    private Material Lit(Material source,int kind)
    {
        if(!shader || !source || !source.HasProperty("_MainTex")) return source;
        var key=(source.GetInstanceID(),kind);
        if(local.TryGetValue(key,out var existing)) return existing;
        var texture=source.GetTexture("_MainTex");
        if(!texture) return source;
        RequestDetail(texture);
        if(kind==1) return source; // native transparent glass over the original frost and glow
        var mat=new Material(shader){name="Cabin "+source.name,mainTexture=texture};
        local.Add(key,mat);
        mat.mainTextureScale=source.GetTextureScale("_MainTex");
        mat.mainTextureOffset=source.GetTextureOffset("_MainTex");
        Frame(mat);
        if(!cave)
        {
            mat.SetTexture("_WindowA",windowA.Result);
            mat.SetTexture("_WindowB",windowB.Result);
        }
        mat.SetFloat("_Kind",kind);
        if(kind==2||kind==12)Transparent(mat,kind,5,10,3020);
        if(kind==13) mat.SetTexture("_DetailOverlay",drifting.Result);
        if(kind==3 && source.HasProperty("_Emissive")) mat.SetTexture("_Emissive",source.GetTexture("_Emissive"));
        if((kind==4 || kind==10) && source.HasProperty("_DetailOverlay")) mat.SetTexture("_DetailOverlay",source.GetTexture("_DetailOverlay"));
        if(kind==3) RequestDetail(mat.GetTexture("_Emissive"));
        if(kind==4 || kind==10) RequestDetail(mat.GetTexture("_DetailOverlay"));
        return mat;
    }

    private Light Lamp(Vector3 pos,Color tint,float power,float radius)
    {
        var o=spawn("TLDVR-LakeLight");
        o.transform.SetParent(room,false);
        o.transform.localPosition=pos;
        var light=o.AddComponent<Light>();
        light.type=LightType.Point;
        light.cullingMask=1<<o.layer;
        light.shadows=LightShadows.None;
        light.range=radius;
        light.color=tint;
        light.intensity=power;
        return light;
    }

    private void Place(Piece p)
    {
        var model=models[p.Name].Result;
        if(!model) return;
        var root=model.transform;
        var holder=spawn(p.Name).transform;
        holder.SetParent(room,false);
        holder.localPosition=new Vector3(p.X,p.Y,p.Z);
        holder.localRotation=Quaternion.Euler(0,p.Yaw,0);
        holder.localScale=root.localScale;
        switch(p.Name)
        {
            case Pine: case Fir:pines.Add((holder,holder.localRotation));break;
            case Rock:
                holder.localScale=Vector3.one*.37f;
                holder.localPosition=Vector3.down*1.58f-holder.localRotation*(new Vector3(-3,4.23f,7)*.37f);
                break;
            case Snow:holder.localScale=new Vector3(1.75f,1.3f,4.4f);break;
            case Glow:
                holder.localRotation*=new Quaternion(-.70710678f,0,.70710678f,0);
                holder.localScale=new Vector3(p.Z<0 && p.X>0?-1.153f:1.153f,.822f,1.153f);
                break;
            case "OBJ_LakeCabinGlassA":
                if(p.Z>0 || p.X<0) holder.localRotation*=Quaternion.Euler(180,0,0);
                break;
            case Powder:Effects(model,holder,true);return;
            case Fire:holder.localRotation=Quaternion.Euler(0,0,-12.5f);break;
            case Drift:Effects(model,holder,true);return;
        }
        var finish=p.Finish.Select(n=>materials[n].Result).ToArray();
        if(finish.Any(m=>!m)) return;
        foreach(var src in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var name=src.gameObject.name;
            if((!src.enabled && p.Name!=Snow) || name=="Cylinder" || name.Contains("Shadow") ||
                (name.Contains("LOD")&&!name.Contains("LOD0"))) continue;
            if(name=="InteriorFiller" || (p.Name==Rock && !name.StartsWith("TRN_CaveBigA2_")))continue;
            if(p.Name==Fire && name!="LitMesh" && !name.StartsWith("CampFireRock_")) continue;
            if(p.Name==Bag && name!="BedRollPlacedMesh") continue;
            var at=src.transform;
            while(at!=root && at.gameObject.activeSelf) at=at.parent;
            if(at!=root && name!="LitMesh" && name!="BedRollPlacedMesh") continue;
            var filter=src.GetComponent<MeshFilter>();
            if(!filter || !filter.sharedMesh) continue;
            var view=spawn(name);
            var t=view.transform;
            t.SetParent(holder,false);
            t.localPosition=root.InverseTransformPoint(src.transform.position);
            if(p.Name==Fire)
            {
                float lift=name switch {
                    "CampFireRock_003"=>.052f,"CampFireRock_004"=>.035f,
                    "CampFireRock_005"=>.058f,"CampFireRock_013"=>.059f,_=>0f
                };
                t.localPosition+=Vector3.up*lift;
            }
            t.localRotation=Quaternion.Inverse(root.rotation)*src.transform.rotation;
            Vector3 scale=Vector3.one;
            for(var node=src.transform;node!=root;node=node.parent)
                scale=Vector3.Scale(scale,node.localScale);
            t.localScale=scale;
            view.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
            var draw=view.AddComponent<MeshRenderer>();
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.receiveShadows=false;
            int kind=p.Name=="OBJ_LakeCabinGlassA"?1:
                name=="KeroseneLampBGlassMesh"?2:p.Name=="INTERACTIVE_PotBellyStove"?3:
                p.Name=="STR_LakeCabinInteriorA"?4:p.Name==FrostA || p.Name==FrostB?5:p.Name==Glow?6:p.Name==Pine?28:0;
            if(cave)kind=p.Name switch
            {
                Rock=>10, Fire=>11, Bag=>17, Snow=>13, Pine or Fir=>14,
                Lantern when name=="KeroseneLampBGlassMesh"=>12,_=>15
            };
            if((kind==2||kind==12)&&models[Fire].Result){
                var wick=spawn("TLDVR-LampWick").transform;
                wick.SetParent(holder,false);
                wick.localPosition=holder.InverseTransformPoint(t.TransformPoint(filter.sharedMesh.bounds.center))-Vector3.up*.034f;
                wick.localScale=Vector3.one*.175f;
                Effects(models[Fire].Result,wick,false,true);
            }
            var surfaces=finish.Length!=0?finish:src.sharedMaterials.ToArray();
            draw.sharedMaterials=surfaces;
            if(shader)
            {
                draw.sharedMaterials=surfaces.Select(m=>Lit(m,kind)).ToArray();
                if(kind==1)
                {
                    // Preserve the glass geometry. The original emissive
                    // backing would write depth before the outdoor snowfall.
                    if(!local.TryGetValue((0,1),out var daylight))
                    {
                        daylight=new Material(shader);
                        Frame(daylight);
                        Transparent(daylight,1,5,10,3100);
                        local.Add((0,1),daylight);
                    }
                    draw.sharedMaterials=surfaces.Select(_=>daylight).ToArray();
                }
            }
            count++;
        }
        if(p.Name==Fire)Effects(model,holder,false);
        if(p.Name=="INTERACTIVE_PotBellyStove"&&models[Fire].Result){
            var embers=spawn("TLDVR-Firebox").transform;
            embers.SetParent(holder,false);
            embers.localPosition=new Vector3(0,.39f,-.11f);
            embers.localScale=Vector3.one*.37f;
            Effects(models[Fire].Result,embers,false,true);
        }
    }

    private void Release<T>(AsyncOperationHandle<T> h) where T:UnityEngine.Object
    {
        try { if(h.IsValid()) Addressables.Release<T>(h); }
        catch(Exception e) { log($"release: {e.Message}"); }
    }

#endif
    internal static void CloseShader()
    {
        try { if(lighting) lighting.Unload(true); }
        catch(Exception) { }
        if(shader)UnityEngine.Object.Destroy(shader);
        shader=null;
        lighting=null;
        if(lightPath!=null)
        {
            try { File.Delete(lightPath); } catch(IOException) { }
            lightPath=null;
        }
    }

#if !WINTERMUTE
    public void Dispose()
    {
        try
        {

            if(squallMesh)UnityEngine.Object.Destroy(squallMesh);
            squallMesh=null;
            effects.Clear();
            foreach(var mat in local.Values) if(mat) UnityEngine.Object.Destroy(mat);
            local.Clear();
            // The common pointer still uses the presentation shader in gameplay.
        }
        catch(Exception e) { log($"release: {e.Message}"); }
        ReleaseDetail();
        if(Empty){log("room released=0+0+0");return;}
        if(!cave) { Release(windowA); Release(windowB); Release(drifting); }
        else { Release(flakes); Release(drifting); }
        foreach(var h in models.Values) Release(h);
        foreach(var h in materials.Values) Release(h);
        log($"room released={models.Count}+{materials.Count}+{(cave?2:3)}");
        models.Clear();
        materials.Clear();
    }
#else
    public void Dispose()
    {
        if(room)UnityEngine.Object.Destroy(room.gameObject);
        room=null;
    }
#endif
}
