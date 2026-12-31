using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Original first-person hands use WeaponCamera's near plane (0.01 in TLD2.60).
    // They now retain that original complete arrangement in the world render.
    // Use the same projection for a bow pulled to the cheek.
    // Avoid moving the hands or adding a second projection.
    private Camera _p5OriginalGripNearOwner;
    private float _p5OriginalGripWorldNear,_p5OriginalGripAppliedNear;
    private float GetP5OriginalGripReferenceNear(float fallback)
    {
        return _p5OriginalGripNearOwner!=null && _p5OriginalGripNearOwner==_worldCamera
            && float.IsFinite(_p5OriginalGripWorldNear) && _p5OriginalGripWorldNear>0
            ? _p5OriginalGripWorldNear : fallback;
    }
    private void RestoreP5OriginalGripRenderNear()
    {
        var owner=_p5OriginalGripNearOwner;
        _p5OriginalGripNearOwner=null;
        if(owner!=null && Mathf.Approximately(owner.nearClipPlane,_p5OriginalGripAppliedNear))
            owner.nearClipPlane=_p5OriginalGripWorldNear;
    }
    private static bool IsP5HeldBow(PhysicalHandGrabState hand)
    {
        return hand?.NativeVisualBound==true && !hand.NativeReleasePending
            && IsBowGear(hand.NativeEquippedItem)
            && Il2Cpp.GameManager.GetPlayerManagerComponent()?.m_ItemInHands==hand.NativeEquippedItem;
    }
    private void UpdateP5OriginalGripRenderNear()
    {
        bool held=IsP5SupportedGunHand(_leftPhysicalGrab)||IsP5SupportedGunHand(_rightPhysicalGrab)
            || IsP5HeldBow(_leftPhysicalGrab) || IsP5HeldBow(_rightPhysicalGrab)
            || (trialEnabled && !trialFault && trialRig?.FullBody==true);
        // Both encounter modes retain the selected body and tracking.
        // Keep the same first-person near plane while the native animation
        // controls the camera. Release via the usual source-owner checks.
        bool closeView = GetNativeStruggleView() != null && _encounterAttached;
        if((!held && !closeView) || _worldCamera==null || _weaponCamera==null){RestoreP5OriginalGripRenderNear();return;}
        float weaponNear=_weaponCamera.nearClipPlane,current=_worldCamera.nearClipPlane;
        if(!float.IsFinite(weaponNear)||weaponNear<=0||!float.IsFinite(current)||current<=0){RestoreP5OriginalGripRenderNear();return;}
        if(_p5OriginalGripNearOwner!=_worldCamera){
            RestoreP5OriginalGripRenderNear();
            _p5OriginalGripNearOwner=_worldCamera;_p5OriginalGripWorldNear=current;
            _p5OriginalGripAppliedNear=current;
        }
        // If native gameplay changed the source projection, retain its new value
        // rather than restoring an obsolete scene/state value on release.
        if(!Mathf.Approximately(current,_p5OriginalGripAppliedNear))_p5OriginalGripWorldNear=current;
        _p5OriginalGripAppliedNear=Mathf.Min(_p5OriginalGripWorldNear,weaponNear);
        _worldCamera.nearClipPlane=_p5OriginalGripAppliedNear;
        // Native final composite MatchWorldCamera reads this source camera.
        // Its output and the fallback XR camera therefore share one projection.
        if(_xrWorldCamera!=null)_xrWorldCamera.nearClipPlane=_p5OriginalGripAppliedNear;
    }

    private sealed class P5HandSkinSource
    {
        public sealed class Node
        {public string Name;public int Parent;public Vector3 Position,Scale;public Quaternion Rotation;}
        public SkinnedMeshRenderer Source,OriginalSource;public int VertexCount;
        public bool NeutralSource;public string NeutralAsset;
        public bool NativeGripFrame;public string NativeScaleReference;
        public bool ManipulationTemplateFaulted,ManipulationNeutralValidated;
        public Dictionary<string,int> AuthoredNames;public Matrix4x4[] AuthoredRest;
        public bool AuthoredPalmFaulted;
        public bool[] Kept;public Matrix4x4 RestToHand;
        public Vector3 GeometryCentre;public Quaternion InverseHandRotation;public float GeometryScale;
        public Node[] Nodes;public int[] Palette;
    }
    private sealed class P5ArticulatedHandSkin
    {
        public GameObject Root;public Transform Normalizer;public Mesh Mesh;public SkinnedMeshRenderer Renderer;
        public Transform[] Nodes,Palette,StoneThumb;public P5HandSkinSource.Node[] SourceNodes;
        public Transform[] CapBones;public int[] CapRing;
        public Vector3[] Rest;public BoneWeight[] Weights;public Matrix4x4[] Bind,Skin;
        public int NativeCount;public bool Faulted;public float BaselineError;
        public Mesh NativeProbeMesh;public Il2CppSystem.Collections.Generic.List<Vector3> NativeProbeVertices;public bool NativeProbeWarned;
        public Dictionary<string,int> AuthoredNames;public Matrix4x4[] AuthoredRest;
        public bool[] AuthoredTargetWristBranch;
        public string AuthoredClip,AuthoredWeaponClip;public bool AuthoredMirrored,AuthoredRightSource;
        public int AuthoredFrame=-1;public float AuthoredWristTrackingError;
        public int[] RifleRightBareTangencyNodes;
        public string NativePrimaryGripAdaptation;public int NativePrimaryGripAdaptationFrame=-1;
        public float AuthoredSourceNormalizedTime;public bool AuthoredMechanicalClosing;
        public string NativeManipulationRole;public int NativeManipulationFrame=-1;
        public P5AuthoredGunPose AuthoredCoveragePose;
        public bool AuthoredTracksWristOrientation;public float AuthoredIndexBlend=1;
        public bool AuthoredWeaponRelative;public float AuthoredSourceScale,AuthoredSourceWristError;
        public bool PalmarContactAttempted,PalmarContactActive;public int PalmarContactShape=-1;public Vector3[] PalmarContactDelta;
    }
    private P5HandSkinSource CaptureP5HandSkinSource(Renderer renderer,bool[] kept,
        Quaternion inverseHandRotation,Vector3 centre,float scale)
    {
        try{
            var source=GetMotionSkinnedRenderer(renderer);var mesh=source?.sharedMesh;
            if(mesh==null||mesh.vertexCount!=kept.Length||mesh.vertexCount>20000)return null;
            var nodes=new List<P5HandSkinSource.Node>();var map=new Dictionary<int,int>();
            int Add(Transform t,int depth=0){
                if(t==null)return -1;int id=t.GetInstanceID();if(map.TryGetValue(id,out int found))return found;
                if(depth>=64||nodes.Count>=256)throw new InvalidOperationException("Native hand skeleton outside bounded source");
                int parent=Add(t.parent,depth+1);int index=nodes.Count;
                nodes.Add(new P5HandSkinSource.Node{Name=t.name,Parent=parent,Position=t.localPosition,Rotation=t.localRotation,Scale=t.localScale});map.Add(id,index);return index;
            }
            var palette=source.bones.Select(t=>Add(t)).ToArray();
            if(palette.Length==0||palette.Any(i=>i<0))return null;
            var normalize=Matrix4x4.TRS(inverseHandRotation*(-centre)*scale,inverseHandRotation,Vector3.one*scale);
            var neutral=P5NeutralSource(renderer);
            return new P5HandSkinSource{Source=source,OriginalSource=neutral?.Original??source,NeutralSource=neutral!=null,NeutralAsset=neutral?.Asset,
                VertexCount=mesh.vertexCount,Kept=(bool[])kept.Clone(),
                RestToHand=normalize*source.transform.localToWorldMatrix,GeometryCentre=centre,
                InverseHandRotation=inverseHandRotation,GeometryScale=scale,Nodes=nodes.ToArray(),Palette=palette};
        }catch(Exception e){LoggerInstance.Warning($"P5-HAND-SKIN source unavailable; existing poses retained: {e.GetType().Name}:{e.Message}");return null;}
    }
    private static byte[] ReadP5NativeSkinStream(Mesh mesh,int stream)
    {
        var buffer=mesh.GetVertexBuffer(stream);
        if(buffer==null)throw new InvalidOperationException("Native hand GPU stream unavailable");
        try{
            long bytes=(long)buffer.count*buffer.stride;
            if(!buffer.IsValid()||bytes<=0||bytes>2*1024*1024||bytes%4!=0)throw new InvalidOperationException("Native hand stream outside bounded read");
            var words=new Il2CppStructArray<uint>(bytes/4);
            // Exact installed2.60 interop bridge, qualified by hidden native
            // replay. GetData's generated Object.GetType bridge is unavailable.
            buffer.InternalGetData(new Il2CppSystem.Array(words.Pointer),0,0,words.Length,sizeof(uint));
            var result=new byte[bytes];Buffer.BlockCopy(words.ToArray(),0,result,0,result.Length);return result;
        }finally{buffer.Dispose();}
    }
    private P5ArticulatedHandSkin BuildP5ArticulatedHandSkin(MotionHandVisual visual)
    {
        var source=visual.SkinSource;var raw=source?.Source?.sharedMesh;
        if(raw==null||raw.vertexCount!=source.VertexCount)return null;
        GameObject root=null;Mesh mesh=null;
        try{
            var cache=new Dictionary<int,byte[]>();
            var layout=new Dictionary<VertexAttribute,(byte[] Bytes,int Offset,int Stride)>();
            foreach(var attr in new[]{VertexAttribute.Position,VertexAttribute.Normal,VertexAttribute.BlendWeight,VertexAttribute.BlendIndices}){
                var format=attr==VertexAttribute.BlendIndices?VertexAttributeFormat.UInt32:VertexAttributeFormat.Float32;
                int dimension=attr==VertexAttribute.Position||attr==VertexAttribute.Normal?3:4;
                if(!raw.HasVertexAttribute(attr)||raw.GetVertexAttributeFormat(attr)!=format||raw.GetVertexAttributeDimension(attr)!=dimension)
                    throw new InvalidOperationException("Unqualified native hand attribute layout");
                int stream=raw.GetVertexAttributeStream(attr),stride=raw.GetVertexBufferStride(stream),offset=raw.GetVertexAttributeOffset(attr);
                if(!cache.TryGetValue(stream,out var bytes)){bytes=ReadP5NativeSkinStream(raw,stream);cache.Add(stream,bytes);}
                if(offset<0||offset+dimension*4>stride||bytes.Length<(long)stride*raw.vertexCount)throw new InvalidOperationException("Invalid native hand stream bounds");
                layout.Add(attr,(bytes,offset,stride));
            }
            float F(VertexAttribute a,int v,int c){var d=layout[a];return BitConverter.ToSingle(d.Bytes,d.Offset+v*d.Stride+c*4);}
            int I(int v,int c){var d=layout[VertexAttribute.BlendIndices];return checked((int)BitConverter.ToUInt32(d.Bytes,d.Offset+v*d.Stride+c*4));}
            int count=visual.OpenVertices.Length,native=source.VertexCount,identity=source.Palette.Length;
            var rest=new Vector3[count];var normals=visual.LegacyMesh.normals.ToArray();var weights=new BoneWeight[count];
            var normalMatrix=source.RestToHand.inverse.transpose;
            for(int v=0;v<native;v++){
                if(!source.Kept[v]){weights[v]=new BoneWeight{boneIndex0=identity,weight0=1};continue;}
                var p=new Vector3(F(VertexAttribute.Position,v,0),F(VertexAttribute.Position,v,1),F(VertexAttribute.Position,v,2));
                var n=new Vector3(F(VertexAttribute.Normal,v,0),F(VertexAttribute.Normal,v,1),F(VertexAttribute.Normal,v,2));
                if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))throw new InvalidOperationException("Nonfinite native rest position");
                rest[v]=source.RestToHand.MultiplyPoint3x4(p);normals[v]=normalMatrix.MultiplyVector(n).normalized;
                var ids=new[]{I(v,0),I(v,1),I(v,2),I(v,3)};var ww=new[]{F(VertexAttribute.BlendWeight,v,0),F(VertexAttribute.BlendWeight,v,1),F(VertexAttribute.BlendWeight,v,2),F(VertexAttribute.BlendWeight,v,3)};
                if(ids.Any(i=>i<0||i>=identity)||ww.Any(w=>!float.IsFinite(w)||w<0)||Mathf.Abs(ww.Sum()-1)>2e-7f)throw new InvalidOperationException("Invalid native hand palette weights");
                weights[v]=new BoneWeight{boneIndex0=ids[0],boneIndex1=ids[1],boneIndex2=ids[2],boneIndex3=ids[3],weight0=ww[0],weight1=ww[1],weight2=ww[2],weight3=ww[3]};
            }
            var closure=visual.WristClosure;int capCount=count-native;
            if(count>native){
                if(closure?.OriginalVertices!=native||capCount!=closure.CapVertexCount)throw new InvalidOperationException("Unknown native wrist closure layout");
                // Preserve the existing exact closure definition: each duplicate
                // follows its real native ring vertex, centre=their mean, common
                // cap normal=the oriented deformed boundary normal. Owned helper
                // bones express that without full-mesh uploads or fake weights.
                for(int i=0;i<capCount;i++){
                    // Duplicate boundary vertices must use the EXACT original
                    // rest/weights: separate world-position helper bones lost
                    //0.12mm at2km and opened a positively identified UV seam.
                    if(i<closure.Ring.Length){int original=closure.Ring[i];rest[native+i]=rest[original];weights[native+i]=weights[original];}
                    else{rest[native+i]=Vector3.zero;weights[native+i]=new BoneWeight{boneIndex0=identity+1+i,weight0=1};}
                }
            }
            var originalBind=raw.bindposes;if(originalBind.Length!=identity)throw new InvalidOperationException("Native hand bind palette mismatch");
            var bind=new Matrix4x4[identity+1+capCount];var inverse=source.RestToHand.inverse;
            for(int b=0;b<identity;b++)bind[b]=originalBind[b]*inverse;
            for(int b=identity;b<bind.Length;b++)bind[b]=Matrix4x4.identity;
            root=new GameObject("TLDVR-Native-Articulated-Hand"){hideFlags=HideFlags.HideAndDontSave,layer=MotionHandsLayer};
            // Prove the owned rest graph in its small local coordinate frame.
            // At native outdoor positions around1.4km, parenting first caused
            // world-matrix cancellation (~0.18mm) to trip the unchanged10um
            // structural check and permanently select the legacy fallback.
            // The renderer remains disabled until its real hand pose is ready.
            var normalizer=new GameObject("Native-Skeleton-Frame"){hideFlags=HideFlags.HideAndDontSave};normalizer.transform.SetParent(root.transform,false);
            normalizer.transform.localPosition=source.InverseHandRotation*(-source.GeometryCentre)*source.GeometryScale;
            normalizer.transform.localRotation=source.InverseHandRotation;normalizer.transform.localScale=Vector3.one*source.GeometryScale;
            var nodes=new Transform[source.Nodes.Length];
            for(int i=0;i<nodes.Length;i++){
                var node=source.Nodes[i];var go=new GameObject("Native-"+node.Name){hideFlags=HideFlags.HideAndDontSave};
                nodes[i]=go.transform;nodes[i].SetParent(node.Parent<0?normalizer.transform:nodes[node.Parent],false);
                nodes[i].localPosition=node.Position;nodes[i].localRotation=node.Rotation;nodes[i].localScale=node.Scale;
            }
            var caps=new Transform[capCount];
            for(int i=0;i<capCount;i++){
                var go=new GameObject("Native-Wrist-Closure-"+i){hideFlags=HideFlags.HideAndDontSave};caps[i]=go.transform;
                caps[i].SetParent(root.transform,false);caps[i].localPosition=visual.OpenVertices[native+i];
            }
            var palette=source.Palette.Select(i=>nodes[i]).Concat(new[]{root.transform}).Concat(caps).ToArray();
            mesh=UnityEngine.Object.Instantiate(visual.LegacyMesh);mesh.name="TLDVR-Original-Native-Hand-Skin";mesh.ClearBlendShapes();
            closure?.SetClosed(mesh, true);
            mesh.vertices=new Il2CppStructArray<Vector3>(rest);mesh.normals=new Il2CppStructArray<Vector3>(normals);
            mesh.boneWeights=new Il2CppStructArray<BoneWeight>(weights);mesh.bindposes=new Il2CppStructArray<Matrix4x4>(bind);
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*.5f);
            var renderer=root.AddComponent<SkinnedMeshRenderer>();renderer.sharedMesh=mesh;renderer.bones=new Il2CppReferenceArray<Transform>(palette);
            renderer.rootBone=root.transform;renderer.sharedMaterials=visual.LegacyPoseRenderer.sharedMaterials;
            renderer.shadowCastingMode=visual.LegacyPoseRenderer.shadowCastingMode;renderer.receiveShadows=visual.LegacyPoseRenderer.receiveShadows;
            renderer.localBounds=mesh.bounds;renderer.forceMatrixRecalculationPerRender = true;
            renderer.updateWhenOffscreen=true;renderer.enabled=false;
            var check=new Mesh();float error=0;
            try{renderer.BakeMesh(check,false);var actual=check.vertices;if(actual.Length!=count)throw new InvalidOperationException("Native articulated hand topology changed");
                for(int i=0;i<count;i++)error=Mathf.Max(error,(actual[i]-visual.OpenVertices[i]).magnitude);}
            finally{UnityEngine.Object.Destroy(check);}
            if(error>1e-5f)throw new InvalidOperationException($"Native hand normalization replay differs {error:G6}m");
            root.transform.SetParent(visual.HandObject.transform,false);
            _standaloneHandMeshes.Add(mesh);
            LoggerInstance.Msg($"P5-HAND-SKIN created right={visual.Right} nativeVertices={native} nodes={nodes.Length} baselineError={error:G6} calibrationUnchanged=True");
            return new P5ArticulatedHandSkin{Root=root,Normalizer=normalizer.transform,Mesh=mesh,Renderer=renderer,Nodes=nodes,Palette=palette,SourceNodes=source.Nodes,
                Rest=rest,Weights=weights,Bind=bind,Skin=new Matrix4x4[bind.Length],NativeCount=native,BaselineError=error,
                CapBones=caps,CapRing=closure?.Ring};
        }catch(Exception e){if(root!=null)UnityEngine.Object.Destroy(root);if(mesh!=null)UnityEngine.Object.Destroy(mesh);
            LoggerInstance.Warning($"P5-HAND-SKIN build unavailable; existing poses retained: {e.GetType().Name}:{e.Message}");return null;}
    }
    private bool P5UsesArticulatedGunSkin(MotionHandVisual visual)
    {
        var hand=EncounterHand(visual.Right);
        if(_p5WristCalibrationActive||_calibrationHand!=null&&!P5OriginalGunItemCalibration(hand))return false;
        if(HoldsSeatedStone(hand) || (stoneOwner!=null && StonePoseOwner(stoneOwner)))return true;
        if(WaterCanBinding(visual)!=null)return true;
        if(BoxPose(visual)!=null)return true;
        if(HasP5CustomGunHandPose(hand))return false;
        return (HasVisualGun(hand)||IsP5OriginalUtilityHand(hand))||ShowSupportHand(hand)
            ||TryP5NativeMechanicalOwner(hand,out _)
            ||(P5NativeManipulationRole(hand)!=P5NativeManipulationKind.None
                &&!(UsesP5SmallAmmoGrip(hand?.HeldItem)&&visual.SkinSource?.ManipulationTemplateFaulted==true));
    }
    private bool UpdateP5ArticulatedGunSkin(MotionHandVisual visual,float grip,float index,float thumb,float readiness)
    {
        bool desired=P5UsesArticulatedGunSkin(visual)&&thumb>=0&&readiness<.0001f;
        if(desired&&!visual.ArticulatedAttempted){visual.ArticulatedAttempted=true;visual.Articulated=BuildP5ArticulatedHandSkin(visual);}
        var skin=visual.Articulated;
        if(!desired||skin==null||skin.Faulted){
            if(visual.ArticulatedActive){skin.Renderer.enabled=false;visual.LegacyPoseRenderer.enabled=true;visual.ArticulatedActive=false;}
            return false;
        }
        try{
            skin.Normalizer.localScale=Vector3.one*visual.SkinSource.GeometryScale;
            var manipulation=P5NativeManipulationRole(visual.Right?_rightPhysicalGrab:_leftPhysicalGrab);
            if(manipulation is P5NativeManipulationKind.Extractor or P5NativeManipulationKind.ExtractorApproach){
                // A rod press uses the existing native OPEN finger endpoints.
                // Keeping a fist around the other fingers folded Basic_F onto
                // itself. Wrist/index/thumb/controller/item frames stay intact.
                // Joined mittens already consume index0 for every finger.
                grip=0f;index=0f;
            }
            bool authored=ApplyP5AuthoredGunAnatomy(visual,skin,index);
            skin.NativeManipulationRole=null;skin.NativeManipulationFrame=-1;
            if(!authored){
                // A previous authored role set WORLD bone positions. Restore
                // original local positions as well as rotations on generic
                // entry; never carry cylinder/support offsets into a cartridge.
                skin.AuthoredClip=null;skin.AuthoredWeaponClip=null;skin.AuthoredFrame=-1;
                skin.AuthoredMirrored=false;skin.AuthoredRightSource=false;skin.AuthoredTracksWristOrientation=false;
                skin.AuthoredWristTrackingError=0;skin.AuthoredSourceNormalizedTime=0;skin.AuthoredMechanicalClosing=false;
                skin.AuthoredIndexBlend=0;skin.AuthoredCoveragePose=null;
                skin.AuthoredWeaponRelative=false;skin.AuthoredSourceScale=0;skin.AuthoredSourceWristError=0;
                skin.NativeManipulationRole=P5NativeManipulationName(P5NativeManipulationRole(visual.Right?_rightPhysicalGrab:_leftPhysicalGrab));
                skin.NativeManipulationFrame=Time.frameCount;
            }
            for(int i=0;!authored&&i<skin.Nodes.Length;i++){
                var node=skin.SourceNodes[i];Quaternion delta;float value;
                skin.Nodes[i].SetLocalPositionAndRotation(node.Position,node.Rotation);
                if(TryGetHandPoseRotation(node.Name,MotionHandPoseKind.Thumb,visual.NativeJoinedFingers,out delta))value=thumb;
                else if(TryGetHandPoseRotation(node.Name,MotionHandPoseKind.Index,visual.NativeJoinedFingers,out delta))value=index;
                else if(TryGetHandPoseRotation(node.Name,MotionHandPoseKind.Fist,visual.NativeJoinedFingers,out delta))value=grip;
                else continue;
                skin.Nodes[i].localRotation=node.Rotation*Quaternion.Slerp(Quaternion.identity,delta,Mathf.Clamp01(value));
            }
            if(HoldsSeatedStone(EncounterHand(visual.Right)))FitStoneFingers(visual,skin,stoneBlend);
            if(!authored && WaterCanBinding(visual) is {} can)FitWaterCan(visual,skin,can);
#if !WINTERMUTE
            else if(!authored && AnimalBinding(visual) is {} fit)FitWaterCan(visual,skin,fit);
#endif
            UpdateP5NativePalmarContact(visual,skin,authored&&!skin.AuthoredWeaponRelative);
            var inverse=skin.Renderer.transform.worldToLocalMatrix;
            for(int b=0;b<skin.Palette.Length;b++)skin.Skin[b]=inverse*skin.Palette[b].localToWorldMatrix*skin.Bind[b];
            Vector3 Vertex(int i){var w=skin.Weights[i];var p=skin.Rest[i]+(skin.PalmarContactActive?skin.PalmarContactDelta[i]:Vector3.zero);
                return skin.Skin[w.boneIndex0].MultiplyPoint3x4(p)*w.weight0+skin.Skin[w.boneIndex1].MultiplyPoint3x4(p)*w.weight1
                    +skin.Skin[w.boneIndex2].MultiplyPoint3x4(p)*w.weight2+skin.Skin[w.boneIndex3].MultiplyPoint3x4(p)*w.weight3;}
            if(skin.CapBones.Length>0){
                var centre=Vector3.zero;
                for(int i=0;i<skin.CapRing.Length;i++){var point=Vertex(skin.CapRing[i]);skin.CapBones[i].localPosition=point;centre+=point;}
                centre/=skin.CapRing.Length;skin.CapBones[^1].localPosition=centre;
                var normal=Vector3.zero;
                for(int i=0;i<skin.CapRing.Length;i++)normal+=Vector3.Cross(skin.CapBones[i].localPosition-centre,skin.CapBones[(i+1)%skin.CapRing.Length].localPosition-centre);
                normal.Normalize();if(Vector3.Dot(normal,visual.WristClosure.Normal)<0)normal=-normal;
                var radius = visual.WristClosure.RoundedBareRadius;
                if (radius > 0f)
                {
                    int count = skin.CapRing.Length;
                    for (int i = 0; i < count; i++)
                    {
                        ResolveRoundedWristRows(skin.CapBones[i].localPosition, centre, normal, radius,
                            out var bevel, out var inner);
                        skin.CapBones[count + i].localPosition = bevel;
                        skin.CapBones[2 * count + i].localPosition = inner;
                    }
                    skin.CapBones[^1].localPosition = centre + normal * (radius * .46f);
                }
                else skin.CapBones[^1].localPosition -= normal * visual.WristClosure.LeatherRecess;
                var rotation=Quaternion.FromToRotation(visual.WristClosure.Normal,normal);
                for(int i=0;i<skin.CapBones.Length;i++){
                    skin.CapBones[i].localRotation=rotation;
                    skin.Skin[skin.Palette.Length-skin.CapBones.Length+i]=Matrix4x4.TRS(skin.CapBones[i].localPosition,rotation,Vector3.one);
                }
            }
            bool nativeSamples=false;
            var world=skin.Renderer.transform.position;
            float magnitude=Mathf.Max(Mathf.Abs(world.x),Mathf.Max(Mathf.Abs(world.y),Mathf.Abs(world.z)));
            // Float world spacing itself exceeds the existing10um guard here.
            // Matrix reassociation does not reproduce native skinning (52).
            // Cache native buffers; measured53 p95<0.064ms, no frame allocation.
            if(System.MathF.BitIncrement(magnitude)-magnitude>1e-5f){
                try{
                    if(skin.NativeProbeMesh==null){
                        skin.NativeProbeMesh=new Mesh{name="TLDVR-Native-Contact-Skin",hideFlags=HideFlags.HideAndDontSave};
                        _standaloneHandMeshes.Add(skin.NativeProbeMesh);
                        skin.NativeProbeVertices=new Il2CppSystem.Collections.Generic.List<Vector3>(skin.Mesh.vertexCount);
                    }
                    skin.Renderer.BakeMesh(skin.NativeProbeMesh);skin.NativeProbeMesh.GetVertices(skin.NativeProbeVertices);
                    if(skin.NativeProbeVertices.Count!=visual.WorkingVertices.Length)throw new InvalidOperationException("Native contact skin topology mismatch");
                    foreach(int i in visual.ContactVertexIndices)visual.WorkingVertices[i]=skin.NativeProbeVertices[i];
                    nativeSamples=true;
                }catch(Exception e){
                    // Sampling failure retains prior probes and the actual hand;
                    // it never faults rendering/camera/controller/lifecycle.
                    if(!skin.NativeProbeWarned){skin.NativeProbeWarned=true;try{LoggerInstance.Warning("P5 native contact sample unavailable; existing probes retained: "+e.GetType().Name);}catch{}}
                }
            }
            if(!nativeSamples)foreach(int i in visual.ContactVertexIndices)visual.WorkingVertices[i]=Vertex(i);
            skin.Renderer.enabled=true;visual.LegacyPoseRenderer.enabled=false;visual.ArticulatedActive=true;return true;
        }catch(Exception e){skin.Faulted=true;skin.Renderer.enabled=false;visual.LegacyPoseRenderer.enabled=true;visual.ArticulatedActive=false;
            LoggerInstance.Warning($"P5-HAND-SKIN pose unavailable; existing hands retained: {e.GetType().Name}:{e.Message}");return false;}
    }
}
