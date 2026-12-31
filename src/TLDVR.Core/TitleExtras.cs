using Il2Cpp;
using UnityEngine;
#if !WINTERMUTE
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
#endif
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TLDVR.FullBodyTrial;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    Material _veil;
    MeshRenderer _veilRenderer;
    bool _titleOutside,_titleHit,_titleHandFault,_titleAudioFault,_hadTitleHands;
    float _edgeAmount;
    private static void ConfigureBeam(Material mat,LineRenderer line)
    {
        if(!TitleRoom.PresentationShader)return;
        mat.SetFloat("_Kind",22);
        mat.SetFloat("_Test",8);
        mat.SetVector("_Origin",Vector4.zero);
        mat.SetFloat("_Src",5);
        mat.SetFloat("_Dst",10);
        mat.SetFloat("_Write",0);
        mat.SetFloat("_Faces",0);
        mat.renderQueue=3160;
        line.startWidth=line.endWidth=.064f;
    }

    private static void MarkBeam(LineRenderer line,bool hit,bool title)
    {
        if(!TitleRoom.PresentationShader || !line.enabled)return;
        var length=Vector3.Distance(line.GetPosition(0),line.GetPosition(1));
        line.sharedMaterial.SetVector("_Surface",new Vector4(length,hit?1:0,title?0:1,0));
    }

    private Material TitleEffect(int kind,int queue)
    {
        var m=new Material(TitleRoom.PresentationShader);
        _titleOwned.Add(m);
        m.SetFloat("_Kind",kind);
        m.SetFloat("_Src",5);m.SetFloat("_Dst",10);
        m.SetFloat("_Write",0);
        m.renderQueue=queue;
        return m;
    }

    private void PrepareTitleExtras()
    {
        if(TitleRoom.PresentationShader)
        {
            _veil=TitleEffect(24,4999);
            _veil.SetFloat("_Test",8);
            _veil.SetFloat("_Faces",0);
            var q=GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name="TLDVR-Shelter-Limit";
            q.layer=VrUiLayer;
            q.transform.SetParent(_titleEye.transform,false);
            q.transform.localPosition=Vector3.forward*.14f;
            Object.Destroy(q.GetComponent<Collider>());
            _veilRenderer=q.GetComponent<MeshRenderer>();
            _veilRenderer.sharedMaterial=_veil;
            _veilRenderer.enabled=false;
        }
    }

    // No stick locomotion, teleport or automatic head turn. All poses remain
    // tracked one-to-one, even while the shelter is fully obscured.
    private void UpdateTitleExtras()
    {
        if(!_titleAligned)return;
        var p=_titleEye.transform.localPosition-Vector3.up*HubTrackingHeightOffset;
        float range=Mathf.Sqrt(p.x*p.x+p.z*p.z);
        _edgeAmount=Mathf.SmoothStep(0,1,Mathf.Max((range-.48f)/.32f,Mathf.Max((-p.y-1.19f)/.23f,(p.y-1.04f)/.22f)));
        bool outside=_edgeAmount>=.95f;
        if(outside!=_titleOutside)
        {
            _titleOutside=outside;
            ResetP5MenuInputForFocus();
            ResetMenuPointerSmoothing();
            _p5MenuRequiresNeutral=true;
        }
        if(_veilRenderer)
        {
            _veilRenderer.enabled=_edgeAmount>0;
            if(_edgeAmount>0)_veil.SetVector("_Surface",new Vector4(_edgeAmount,0,0,0));
        }
        if(_art!=null && _art.Anchor)
        {
            if(_art.Anchor.gameObject.activeSelf==_titleOutside)_art.Anchor.gameObject.SetActive(!_titleOutside);
            if(!viewOnly && !_titleHandFault && TitleRoom.PresentationShader)
            {
                try { TickTitleHands(); UpdateHubAvatar(); }
                catch(Exception e)
                {
                    _titleHandFault=true;
                    foreach(var hand in titleHands)if(hand)hand.SetActive(false);
                    LoggerInstance.Warning("VR-TITLE hands unavailable "+e);
                }
            }
            if(!_titleAudioFault && !_art.Empty)
            {
                try { TickTitleAudio(); }
                catch(Exception e)
                {
                    _titleAudioFault=true;
                    StopTitleAudio();
                    LoggerInstance.Warning("VR-TITLE sound unavailable "+e);
                }
            }
        }
    }

    private void ClearTitleExtras()
    {
        StopTitleAudio();
#if !WINTERMUTE
        try
        {
            if(titleSource!=null && titleSource.IsValid())
            {
                Addressables.Release<GameObject>(titleSource);
                LoggerInstance.Msg("VR-TITLE hand source released");
            }
        }
        catch(Exception e){LoggerInstance.Warning("VR-TITLE hand release "+e.Message);}
        titleSource=default;
#endif
#if WINTERMUTE
        legacyHandLookup=false;
#endif
        titleHands[0]=titleHands[1]=null;
        _hadTitleHands=_titleOutside=_titleHandFault=_titleAudioFault=_titleHit=false;
        _edgeAmount=0;_veil=null;_veilRenderer=null;
    }

#if !WINTERMUTE
    private AsyncOperationHandle<GameObject> titleSource;
#endif
#if WINTERMUTE
    private bool legacyHandLookup;
#endif
    readonly GameObject[] titleHands=new GameObject[2];
    readonly Vector3[] fingerTip=new Vector3[2];
    private void TickTitleHands()
    {
        if(!_hadTitleHands)
        {
#if !WINTERMUTE
            if(titleSource==null || !titleSource.IsValid())
            {
                titleSource=Addressables.LoadAssetAsync<GameObject>("Assets/ArtAssets/Characters/FP_Rig/Clothes/Hands/FPH_BareHands_M.prefab");
                return;
            }
            if(!titleSource.IsDone)return;
            FitTitleHands(titleSource.Result);
#else
            // Use only an already loaded matching bundle from this process.
            // If absent the menu ray remains usable without the cosmetic rig.
            if(!legacyHandLookup){
                legacyHandLookup=true;
                var all=AssetBundle.GetAllLoadedAssetBundles().Cast<Il2CppSystem.Collections.IEnumerable>().GetEnumerator();
                while(all.MoveNext()){
                    var bundle=all.Current.TryCast<AssetBundle>();
                    if(!bundle || bundle.isStreamedSceneAssetBundle)continue;
                    var path=bundle.GetAllAssetNames().FirstOrDefault(n=>n.EndsWith("/fph_barehands_m.prefab",StringComparison.OrdinalIgnoreCase));
                    if(path==null)continue;
                    var prefab=bundle.LoadAsset(path)?.TryCast<GameObject>();
                    if(prefab){FitTitleHands(prefab);break;}
                }
            }
            if(!titleHands[0] || !titleHands[1])return;
#endif
            _hadTitleHands=true;
        }
        for(int i=0;i<2;++i)
        {
            var h=titleHands[i];
            if(!_sessionFocused || _titleOutside || !TryReadControllerPose(i==1?_rightControllerDeviceId:_leftControllerDeviceId,out var p,out var q))
            { if(h.activeSelf)h.SetActive(false);continue; }
            if(!h.activeSelf)h.SetActive(true);
            h.transform.localPosition=TitleTrackingPoint(p);
            h.transform.localRotation=_titleAxes*q*(i==1?RightHandGripRotationOffset:LeftHandGripRotationOffset);
            if(_rightControllerRay.enabled && _pointLeft==(i==0))
            {
                var start=_rightControllerAimAnchor.position;
                _rightControllerRay.SetPosition(0,start);
                
                MarkBeam(_rightControllerRay,_titleHit,true);
            }
        }
    }

    // Use the same enclosed wrist, prop-point reference, native bones, hand
    // scale and finger arcs as the standalone player. No save avatar exists yet.
    private void FitTitleHands(GameObject prefab)
    {
        var src=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var graph=new GameObject("TLDVR-Menu-Neutral");
        var mesh=new Mesh();
        try
        {
            var nodes=new Dictionary<int,Transform>();
            void Copy(Transform original,Transform parent)
            {
                if(nodes.Count>=256)throw new InvalidOperationException("Unexpected hand rig");
                var t=new GameObject(original.name).transform;
                t.SetParent(parent,false);
                t.localPosition=original.localPosition;t.localRotation=original.localRotation;t.localScale=original.localScale;
                nodes.Add(original.GetInstanceID(),t);
                // Start at the prefab's native rest angles, as in P5NeutralHandSource.
                for(int j=0;j<original.childCount;j++)Copy(original.GetChild(j),t);
            }
            Copy(prefab.transform,graph.transform);
            var temp=nodes[src.transform.GetInstanceID()].gameObject.AddComponent<SkinnedMeshRenderer>();
            temp.enabled=false;
            temp.sharedMesh=src.sharedMesh;
            temp.bones=new Il2CppReferenceArray<Transform>(src.bones.Select(t=>nodes[t.GetInstanceID()]).ToArray());
            temp.rootBone=nodes[src.rootBone.GetInstanceID()];
            temp.BakeMesh(mesh);
            var verts=mesh.vertices.ToArray();
            var surfaces=src.sharedMaterials;
            var materials=surfaces.Select(source=>{
                var m=new Material(TitleRoom.PresentationShader){mainTexture=source.GetTexture("_MainTex")};
                m.SetFloat("_Kind",23);
                _titleOwned.Add(m);
                return m;
            }).ToArray();
            var palms=new[]{nodes.Values.Single(t=>t.name=="left_prop_point"),nodes.Values.Single(t=>t.name=="right_prop_point")};
            for(int i=0;i<2;i++)
            {
                var palm=palms[i];var other=palms[1-i];
                float scale=i==1?1.0748768f:1.0693021f;
                Vector3 Local(Vector3 p)=>Quaternion.Inverse(palm.rotation)*(p-palm.position)*scale;
                var side=Object.Instantiate(mesh);_titleOwned.Add(side);
                var v=new Vector3[verts.Length];var keep=new bool[verts.Length];
                for(int k=0;k<v.Length;k++)
                {
                    var q=temp.transform.TransformPoint(verts[k]);
                    keep[k]=(q-palm.position).sqrMagnitude<(q-other.position).sqrMagnitude;
                    if(keep[k])v[k]=Local(q);
                }
                side.vertices=new Il2CppStructArray<Vector3>(v);
                CopyStandaloneNormals(mesh,side,temp.transform,palm);
                for(int j=0;j<side.subMeshCount;j++)
                {
                    var ix=mesh.GetTriangles(j);
                    var tri=new List<int>();
                    for(int k=0;k+2<ix.Length;k+=3)
                        if(keep[ix[k]] && keep[ix[k+1]] && keep[ix[k+2]])
                        {tri.Add(ix[k]);tri.Add(ix[k+1]);tri.Add(ix[k+2]);}
                    side.SetTriangles(new Il2CppStructArray<int>(tri.ToArray()),j,false);
                }
                var wrist=palm;
                while(wrist && !wrist.name.EndsWith("WristJoint"))wrist=wrist.parent;
                P5WristClosure closure=null;
                if(wrist)
                {
                    Vector3[][] a=null,b=null,c=null,d=null,e=null,f=null;
                    closure=CloseP5NativeHandWrist(side,Local(wrist.position),0,-1,true,ref v,ref a,ref b,ref c,ref d,ref e,ref f);
                }
                var tip=nodes.Values.Where(t=>t.name.Contains("HandIndex") &&
                    (t.position-palm.position).sqrMagnitude<(t.position-other.position).sqrMagnitude)
                    .OrderByDescending(t=>(t.position-palm.position).sqrMagnitude).First();
                var dir=Local(tip.position);
                var axis=Local(tip.position)-Local(tip.parent.position);
                fingerTip[i]=v.Where(x=>(x-dir).sqrMagnitude<.0016f).OrderByDescending(x=>Vector3.Dot(x-dir,axis)).First();
                side.RecalculateBounds();
                var bounds=side.bounds;bounds.Expand(.12f);side.bounds=bounds;
                var go=titleHands[i]=TitleObject(i==0?"TLDVR-Menu-Left":"TLDVR-Menu-Right");
                var draw=go.AddComponent<SkinnedMeshRenderer>();draw.sharedMaterials=materials;
                var baseNormals=side.normals.ToArray();
                Vector3[][] Delta(int group){
                    // Bake the same joint rotations and 1/24 intervals as gameplay.
                    // Only the reachable part of the unarmed curve is needed here.
                    float max=group==0?.62f:group==1?P5MaximumTriggerPose:.20f;
                    int steps=Mathf.CeilToInt(max*MotionHandPoseSampleCount);
                    var frames=new Vector3[steps+1][];
                    frames[0]=new Vector3[v.Length];
                    var changes=new List<(Transform bone,Quaternion rest,Quaternion curl)>();
                    foreach(var joint in nodes.Values){
                        int part=joint.name.Contains("HandIndex")?1:joint.name.Contains("Thumb")?2:0;
                        if(part!=group)continue;
                        var kind=group==2?MotionHandPoseKind.Thumb:MotionHandPoseKind.Fist;
                        if(TryGetHandPoseRotation(joint.name,kind,false,out var amount))
                            changes.Add((joint,joint.localRotation,amount));
                    }
                    var toWorld=temp.transform.localToWorldMatrix;
                    var pivot=palm.position;
                    var inverse=Quaternion.Inverse(palm.rotation);
                    var directions=inverse*temp.transform.rotation;
                    string shape=$"TLDVR.HubFinger{group}";
                    for(int step=1;step<=steps;step++){
                        float value=(float)step/MotionHandPoseSampleCount;
                        foreach(var (bone,rest,curl) in changes)
                            bone.localRotation=rest*Quaternion.Slerp(Quaternion.identity,curl,value);
                        temp.BakeMesh(mesh);
                        var sample=mesh.vertices.ToArray();
                        var normals=mesh.normals.ToArray();
                        var delta=frames[step]=new Vector3[v.Length];
                        var deltaNormals=new Vector3[v.Length];
                        for(int j=0;j<verts.Length;j++)if(keep[j]){
                            delta[j]=inverse*(toWorld.MultiplyPoint3x4(sample[j])-pivot)*scale-v[j];
                            deltaNormals[j]=(directions*normals[j]).normalized-baseNormals[j];
                        }
                        AddMotionHandSingleBlendShape(side,shape,delta,deltaNormals,value*100f);
                    }
                    foreach(var (bone,rest,_) in changes)bone.localRotation=rest;
                    return frames;
                }
                var finger=new HubFingers{Draw=draw,Open=v,Grip=Delta(0),Index=Delta(1),Thumb=Delta(2)};
                side.bindposes=new Il2CppStructArray<Matrix4x4>(new[]{Matrix4x4.identity});
                var weights=new Il2CppStructArray<BoneWeight>(side.vertexCount);
                for(int j=0;j<weights.Length;j++)weights[j]=new BoneWeight{boneIndex0=0,weight0=1f};
                side.boneWeights=weights;
                draw.sharedMesh=side;
                draw.bones=new Il2CppReferenceArray<Transform>(new[]{go.transform});
                draw.rootBone=go.transform;
                draw.localBounds=bounds;
                draw.updateWhenOffscreen=true;
                if(closure!=null && wrist)
                {
                    var knuckles=wrist.GetComponentsInChildren<Transform>(true).Where(t=>
                        t.name.EndsWith("HandIndex1")||t.name.EndsWith("HandMiddle1")||
                        t.name.EndsWith("HandRing1")||t.name.EndsWith("HandPinky1")).ToArray();
                    if(knuckles.Length==4)
                    {
                        var joint=Local(wrist.position);
                        var along=(Local(knuckles.Aggregate(Vector3.zero,(sum,t)=>sum+t.position)*.25f)-joint).normalized;
                        finger.Wrist=new TrialRig.NativeWrist(draw,joint,along,true,closure.Submesh,
                            closure.OpenTriangles?.ToArray(),closure.Ring,closure.InteriorJoinRing,
                            AnatomySubmesh:closure.AnatomySubmesh,OriginalHandAsset:"FPH_BareHands_M.prefab",
                            StandaloneLiningSubmesh:closure.StandaloneLiningSubmesh,
                            OriginalAnatomyTriangles:closure.OriginalAnatomyTriangles?.ToArray());
                    }
                }
                hubFingers[i]=finger;
                temp.BakeMesh(mesh);
                LoggerInstance.Msg($"VR-TITLE hand={i} size={side.bounds.size:F3} tip={fingerTip[i]:F3} map={materials[0].mainTexture?.name}");
            }
        }
        finally { Object.Destroy(mesh);Object.Destroy(graph); }
    }

    private readonly GameObject[] ambience=new GameObject[2];
    private readonly uint[] voices=new uint[2];
    private AkAudioListener titleListener;
    private float verifySound, nextAudio;
    private bool audioStarted, searchedForListener;
    private int titleAudioRetries;
    private void RetryTitleAudio(float now,string reason)
    {
        int attempt=titleAudioRetries+1;
        bool searched=searchedForListener;
        StopTitleAudio();
        titleAudioRetries=attempt;
        searchedForListener=searched;
        nextAudio=now+Mathf.Min(2f,.4f*attempt);
        _titleAudioFault=attempt>=6;
        if(attempt==1 || _titleAudioFault)
            LoggerInstance.Warning($"VR-TITLE sound startup {reason} attempt={attempt}");
    }
    private void TickTitleAudio()
    {
        float now=Time.realtimeSinceStartup;
        if(now<nextAudio)return;
        if(!titleListener || !titleListener.isActiveAndEnabled)
        {
            if(audioStarted)StopTitleAudio();
            // The title room may precede the first native listener by several
            // seconds. Waiting for the scene is not a failed playback attempt.
            nextAudio=now+.12f;
            if(!GameManager.IsMainMenuActive())return;
            titleListener=_p5AudioListeners.Values.FirstOrDefault(x=>x && x.isActiveAndEnabled && x.isDefaultListener);
            // The main menu can become active before the native listener.
            // One fallback search, then use the existing OnEnable registrations.
            if(!titleListener && !searchedForListener){
                searchedForListener=true;
                titleListener=Object.FindObjectsOfType<AkAudioListener>().FirstOrDefault(x=>x && x.isActiveAndEnabled && x.isDefaultListener);
            }
            if(!titleListener)return;
        }
        if(!audioStarted && !AkSoundEngine.IsInitialized()){nextAudio=now+.2f;return;}
        nextAudio=now+.032f;
        bool cave=_art.CaveSelected;
        for(int i=0;i<2;++i)
        {
            if(!ambience[i])
            {
                ambience[i]=TitleObject(i==0?"TLDVR-Embers":"TLDVR-Wind");
                var registered=AkSoundEngine.RegisterGameObj(ambience[i]);
                LoggerInstance.Msg($"VR-TITLE sound emitter={i} register={registered}");
            }
            var local=cave?(i==0?new Vector3(-.56f,-1,1.51f):new Vector3(4.3f,.2f,6.1f)):
                (i==0?new Vector3(1.46f,.53f,2.68f):new Vector3(2.51f,1.83f,-1.77f));
            var relative=_titleEye.transform.InverseTransformPoint(_art.Anchor.TransformPoint(local));
            var listener=titleListener.transform;
            // Put only these two temporary game objects in native listener space.
            // Never replace a listener, adjust the mix, start weather or change time.
            ambience[i].transform.position=listener.position+listener.rotation*relative;
            AkSoundEngine.SetObjectPosition(ambience[i],ambience[i].transform);
            if(!audioStarted)
            {
                var evt=i==0?(cave?"Play_SndFireLoopBlend":"Play_SndFireLoopBlendStove"):
                    (cave?"Play_CanyonWindLoop1":"Play_WindowRattlesLightLoop");
                if(i==0)AkSoundEngine.SetRTPCValue("FireBlendState",.75f,AkSoundEngine.GetAkGameObjectID(ambience[i]));
                voices[i]=AkSoundEngine.PostEvent(evt,ambience[i]);
                LoggerInstance.Msg($"VR-TITLE sound start={evt} play={voices[i]} listener={listener.name}");
            }
        }
        if(!audioStarted){
            if(voices[0]==0 || voices[1]==0){RetryTitleAudio(now,"event not started");return;}
            audioStarted=true;verifySound=now+1.24f;
        }
        if(verifySound>0 && now>=verifySound)
        {
            verifySound=0;
            var fire=AkSoundEngine.GetEventIDFromPlayingID(voices[0]);
            var wind=AkSoundEngine.GetEventIDFromPlayingID(voices[1]);
            LoggerInstance.Msg($"VR-TITLE sound events={fire}+{wind}");
            if(fire==0 && wind==0)RetryTitleAudio(now,"both voices ended during startup");
        }
    }

    private void StopTitleAudio()
    {
        for(int i=0;i<2;++i)
        {
            if(voices[i]!=0)
            {
                try { AkSoundEngine.StopPlayingID(voices[i],110);LoggerInstance.Msg($"VR-TITLE sound stop={voices[i]}"); }
                catch(Exception e){LoggerInstance.Warning("VR-TITLE sound stop issue "+e.Message);}
            }
            if(ambience[i])
            {
                try { AkSoundEngine.UnregisterGameObj(ambience[i]); } catch(Exception) {}
                Object.Destroy(ambience[i]);
            }
            voices[i]=0;ambience[i]=null;
        }
        titleListener=null;audioStarted=searchedForListener=false;titleAudioRetries=0;verifySound=nextAudio=0;
    }
}
