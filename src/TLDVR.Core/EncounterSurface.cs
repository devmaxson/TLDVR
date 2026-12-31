using System;
using System.Collections.Generic;
using UnityEngine;
using Il2Cpp;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One temporary display offset for all parts of an attached animal.
    // Leave the actual bones, AI and source assets in the original animation.
    private sealed class ContactSurface
    {
        internal Renderer Source;
        internal SkinnedMeshRenderer Skin;
        internal MeshRenderer Draw;
        internal Mesh Dynamic;
        internal GameObject Display;
        internal bool Hidden;

        internal void Restore()
        {
            if(Source!=null && Hidden)Source.forceRenderingOff=false;
            if(Draw!=null)Draw.enabled=false;
            Hidden=false;
        }
    }

    private readonly List<ContactSurface> _floorSurfaces=new();
    private BaseAi _floorActor;
    private Transform _rearA,_rearB,_frontA,_frontB;
    private bool _floorFault;
    private Vector3 _lastDisplayShift;
    private int _floorFrame=-1;
    private float _surfaceReadyAt;
    private int _surfaceRebinds;
    private bool _stanceReady;
    private float _stanceGround;
    private BearLanding _landing;
    private Vector3 _stanceFacing;
    private ContactSurface _contactBody;
    private Transform _biteJoint,_headJoint;
    private Il2CppSystem.Collections.Generic.List<Vector3> _surfacePoints;
    private float _clearance, _supportOffset;
    private Vector3 _stanceOrigin;

    // A close paw must not translate all four feet, the torso and the head.
    // Work on this frame's temporary display copy only. Leave both the
    // animated source and everything outside binocular near space untouched.
    private static float EyeClearance(Vector3 q)
    {
        if(q.z>=.285f || q.z<-.65f)return 0;
        float side=Mathf.Max(0,Mathf.Abs(q.x)-.048f);
        float r2=side*side+q.y*q.y;
        if(r2>=.235225f)return 0;
        float radial=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.12f,.485f,Mathf.Sqrt(r2)));
        float near=.285f-q.z;
        return near*near/(near+.14f)*radial;
    }
    private Vector3 protectedForward;
    private void ProtectEyeSpace(Vector3 offset,Vector3 forward)
    {
        _clearance=0;
        protectedForward=forward;
        if(_surfacePoints==null || !_xrWorldCamera)return;
        WarpDisplayPart(_contactBody,_surfacePoints,offset,forward);
    }

    private void WarpDisplayPart(ContactSurface surface,Il2CppSystem.Collections.Generic.List<Vector3> samples,Vector3 offset,Vector3 forward)
    {
        var source=surface.Source.transform;
        var toEye=Matrix4x4.TRS(_xrWorldCamera.transform.position-offset,
            Quaternion.LookRotation(forward),Vector3.one).inverse*source.localToWorldMatrix;
        var depthAxis=source.worldToLocalMatrix.MultiplyVector(forward);
        var points=((Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>)samples._items).AsSpan().Slice(0,samples.Count);
        bool changed=false;
        for(int i=0;i<points.Length;i++)
        {
            float correction=EyeClearance(toEye.MultiplyPoint3x4(points[i]));
            if(correction<=0)continue;
            changed=true;
            points[i]+=depthAxis*correction;
            _clearance=Mathf.Max(_clearance,correction);
        }
        if(changed)surface.Dynamic.SetVertices(samples);
    }

    // The animation travels inside a stationary actor. Support depends on
    // individual soles, not the position of the actor or its moving head.
    private struct FootHold
    {
        public Vector3 centre, correction;
        private Vector3 planted;
        private float time;
        private bool held;
        public void Follow(Vector3 foot,float floor,float dt)
        {
            centre=foot;
            float height=foot.y-floor;
            float u=Mathf.Clamp(dt,0,.045f);
            if(height>.224f){time=0;held=false;}
            else if(!held)
            {
                if(height<.146f)time+=u;else time=0;
                if(time>.055f){held=true;planted=foot+correction;}
            }
            var target=Vector3.zero;
            if(held)
            {
                var slip=Vector3.ProjectOnPlane(planted-foot,Vector3.up);
                target=Vector3.ClampMagnitude(slip,.316f);
                if(slip.sqrMagnitude>.316f*.316f)planted=foot+target;
            }
            correction=Vector3.MoveTowards(correction,target,u*(held?2.45f:1.75f));
        }

        public float Weight(Vector3 p)
        {
            // The rig moves these vertices with the leg. Fade up the
            // limb, even when the head is passing directly above the foot.
            return 1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.21f,.60f,(p-centre).magnitude));
        }
    }

    private readonly FootHold[] _soles=new FootHold[4];
    // Bounded simulator readback of sole centres, in world metres.
    private readonly Vector3[] rawFeet=new Vector3[4],stanceFeet=new Vector3[4];
    private Vector3 haunch;
    private bool bearStretch;
    private void PlantBearFeet(Vector3 shift,float dt)
    {
        if(!_rearA || !_rearB || !_frontA || !_frontB || _surfacePoints==null || !_contactBody.Source)return;
        float ground=_floorActor.transform.position.y;
        _faceSkin??=_contactBody.Source.name;
        if(_surfacePoints.Count!=4383 || _faceSkin!="bear:mesh_bear")return;
        var source=_contactBody.Source.transform;
        var local=source.worldToLocalMatrix;
        var world=source.localToWorldMatrix;
        var points=((Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>)_surfacePoints._items).AsSpan().Slice(0,_surfacePoints.Count);
        rawFeet[0]=_rearA.position;rawFeet[1]=_rearB.position;
        rawFeet[2]=_frontA.position;rawFeet[3]=_frontB.position;
        // The maul clip translates both supporting legs together, first away
        // and then towards the player. Absorb that common movement across the
        // hindquarters before planting each paw. Leave the head, jaw and forelegs
        // on the authored path. No root writes or controller-driven corrections.
        Vector3 rear=(rawFeet[0]+rawFeet[1])*.5f+shift;
        var axis=_stanceFacing;
        // The last running step overextends each rear leg at a different
        // time. Use each leg's own excursion and interpolate across the
        // spine. A planted paw must not move when only its partner lifts.
        var origin=_floorActor.transform.position;
        var across=Vector3.Cross(Vector3.up,axis);
        float ax=Vector3.Dot(rawFeet[0]-origin,across);
        float bx=Vector3.Dot(rawFeet[1]-origin,across);
        float az=Vector3.Dot(rawFeet[0]-origin,axis);
        float bz=Vector3.Dot(rawFeet[1]-origin,axis);
        bearStretch=(az+bz)>2.76f;
        float Excess(float z)=>Mathf.Clamp(z-1.17f,0f,1.10f);
        float a=Excess(az),b=Excess(bz);
        Vector3 Settle(Vector3 p){
            if(a+b<.00001f)return Vector3.zero;
            var q=p-origin;
            float side=Mathf.Abs(bx-ax)<.20f?.5f:Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(ax,bx,Vector3.Dot(q,across)));
            float ramp=Mathf.InverseLerp(-.41f,Mathf.Max(.76f,Mathf.Lerp(az,bz,side)-.14f),Vector3.Dot(q,axis));
            return axis*(Mathf.Lerp(a,b,side)*Mathf.SmoothStep(0,1,ramp));
        }
        rear-=(Settle(rawFeet[0])+Settle(rawFeet[1]))*.5f;
        if(Mathf.Max(rawFeet[0].y,rawFeet[1].y)+shift.y-ground<.206f){
            var drift=Vector3.ProjectOnPlane(_stanceOrigin+axis*2.75f-rear,Vector3.up);
            haunch=Vector3.MoveTowards(haunch,Vector3.ClampMagnitude(drift,.365f),Mathf.Min(.045f,dt)*1.46f);
        }
        // Blend over the length of the spine, with a plateau for the hind legs.
        // Weights always refer to the unmodified, freshly sampled pose.
        float Weight(Vector3 p)=>Mathf.SmoothStep(0f,1f,
            Mathf.InverseLerp(-1.72f,-.21f,Vector3.Dot(p+shift-rear,axis)));
        if(a+b>.00001f){
            for(int i=0;i<points.Length;i++){
                var p=world.MultiplyPoint3x4(points[i]);
                points[i]-=local.MultiplyVector(Settle(p));
            }
        }
        if(haunch.sqrMagnitude>.000001f){
            var step=local.MultiplyVector(haunch);
            for(int i=0;i<points.Length;i++)points[i]+=step*Weight(world.MultiplyPoint3x4(points[i]));
        }
        for(int paw=0;paw<4;paw++){
            var foot=rawFeet[paw]-Settle(rawFeet[paw]);
            _soles[paw].Follow(foot+shift+haunch*Weight(foot),ground,dt);
            stanceFeet[paw]=_soles[paw].centre+_soles[paw].correction;
        }
        // Vertex blocks of the four limbs on this skin only. Confirmed
        // against the same four paw transforms in different animation poses.
        // Never switch limbs by proximity or let the muzzle release a foot.
        for(int j=0;j<4;j++)
        {
            var sole=_soles[j];
            if(sole.correction.sqrMagnitude<.0000001f)continue;
            int start=j switch { 0=>3160, 1=>1738, 2=>2773, _=>1351 };
            int end=start+(j<2?406:387);
            Vector3 correction=local.MultiplyVector(sole.correction);
            for(int i=start;i<end;i++)
            {
                var point=world.MultiplyPoint3x4(points[i])+shift;
                points[i]+=correction*sole.Weight(point);
            }
        }
        _contactBody.Dynamic.SetVertices(_surfacePoints);
    }

    private Vector3 BearStance(float drop)
    {
        var delta=Vector3.ProjectOnPlane(_floorActor.transform.position-_p0LateWorldBasePosition,Vector3.up);
        if(!_stanceReady)
        {
            _stanceGround=drop;
            _stanceOrigin=_p0LateWorldBasePosition;
            _stanceFacing=delta.sqrMagnitude>.0001f ? delta.normalized : Quaternion.Euler(0f,_fallYaw,0f)*Vector3.forward;
            _stanceReady=true;
        }
        var face=_stanceFacing;
        float dt=Mathf.Min(.06f,Time.unscaledDeltaTime);
        float depth=_landing.Offset(delta.magnitude,Time.unscaledDeltaTime);
        _stanceGround=Mathf.MoveTowards(_stanceGround,drop,dt*3.4f);
        var stance=face*depth-Vector3.up*_stanceGround;
        var mouth=_floorActor.m_GameObject_Mouth;
        if(mouth && _frontA && _frontB && _encounterAttached)
        {
            float Depth(Vector3 p)=>Vector3.Dot(p+stance-_stanceOrigin,face);
            var point=mouth.transform.position;
            _supportOffset=_landing.Support(Depth(point),point.y+stance.y-_floorActor.transform.position.y-.51f,
                Depth(_frontA.position),Depth(_frontB.position),dt);
            stance-=face*_supportOffset;
        }
        PlantBearFeet(stance,dt);
        ProtectEyeSpace(stance,face);
        return stance;
    }

    private void ReleaseAnimalSurface()
    {
        foreach(var part in _floorSurfaces)
        {
            try
            {
                part.Restore();
                if(part.Display!=null)Object.Destroy(part.Display);
                if(part.Dynamic!=null)Object.Destroy(part.Dynamic);
            }
            catch(Exception e){LoggerInstance.Warning("Encounter visual release. "+e.Message);}
        }
        _floorSurfaces.Clear();
        System.Array.Clear(_soles,0,_soles.Length);haunch=Vector3.zero;bearStretch=false;
        _floorActor=null;_cougarApproach=false;
        _stanceReady=false;_supportOffset=0;_closeTime=0;_bridging=false;_entryUntil=0;_braceLatched=false;_armReturn=0;_landing=default;_clearance=0;_contactBody=null;_surfacePoints=null;
        _biteJoint=_headJoint=null;_armBlend=0;_faceSkin=null;_lipValid=false;
        _lastDisplayShift=Vector3.zero;
        _rearA=_rearB=_frontA=_frontB=null;
    }

    private void BindSurface(Renderer source,SkinnedMeshRenderer skin,Mesh mesh)
    {
        if(!source || !source.enabled || source.forceRenderingOff || !mesh)return;
        var part=new ContactSurface{Source=source, Skin=skin};
        _floorSurfaces.Add(part);
        var obj=part.Display=new GameObject("TLDVR Ground Contact") {layer=source.gameObject.layer,hideFlags=HideFlags.DontSave};
        obj.transform.SetParent(source.transform,false);
        var draw=part.Draw=obj.AddComponent<MeshRenderer>();
        draw.enabled=false;
        if(skin!=null)
        {
            mesh=part.Dynamic=new Mesh {name="TLDVR active encounter surface",hideFlags=HideFlags.DontSave};
            mesh.MarkDynamic();
        }
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        draw.sharedMaterials=source.sharedMaterials;
        draw.shadowCastingMode=source.shadowCastingMode;
        draw.receiveShadows=source.receiveShadows;
        var block=new MaterialPropertyBlock();
        source.GetPropertyBlock(block);
        draw.SetPropertyBlock(block);
    }

    private float _nextCougarCheck;
    private bool _cougarApproach, _cougarApproachFault;

    // Separate body and claw draws can show different animation samples in
    // stereo. Reuse the contact presentation at zero offset while approaching.
    // Use only the native AI registry, never search the scene for renderers.
#if !WINTERMUTE
    private BaseAi NearbyCougar()
    {
        if(_cougarApproachFault || !_sessionFocused || !_xrWorldCamera)return null;
        var centre=_xrWorldCamera.transform.position;
        if(_cougarApproach && _floorActor && _floorActor.gameObject.activeInHierarchy &&
            _floorActor.m_CurrentHP>0 && (_floorActor.transform.position-centre).sqrMagnitude<144f)
            return _floorActor;
        if(Time.unscaledTime<_nextCougarCheck)return null;
        _nextCougarCheck=Time.unscaledTime+.36f;
        var all=BaseAiManager.m_BaseAis;
        if(all==null)return null;
        for(int i=0,n=all.Count;i<n;i++){
            var a=all[i];
            if(a && a.Cougar && a.m_CurrentHP>0 && a.gameObject.activeInHierarchy &&
               (a.transform.position-centre).sqrMagnitude<100f)return a;
        }
        return null;
    }
#endif

    private void GroundAnimalSurface()
    {
        if(_floorFault || _floorFrame==Time.frameCount)return;
        _floorFrame=Time.frameCount;
        bool independent=false;
        try
        {
            var a=_fallOwner?.m_PartnerBaseAi;
            // The partner can enter its close animation before the smoothed
            // VR lens has descended. Keep this early clearance visual only.
#if !WINTERMUTE
            bool bear=a!=null && a.Bear!=null;
#else
            bool bear=a!=null && a.m_AiBear!=null;
#endif
            float lift=bear && _xrWorldCamera!=null ?
                _xrWorldCamera.transform.position.y-a.transform.position.y : 0f;
            float space=bear ? .59f*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.96f,1.53f,lift)):0f;
            bool exiting=a!=null && a==_floorActor && _fallWolf && a.m_CurrentMode!=AiMode.Struggle
                && _lastDisplayShift.sqrMagnitude>.0001f;
            if(!exiting && (a==null || a.m_CurrentMode!=AiMode.Struggle ||
                (!_encounterAttached && space<.01f && !_fallWolf && !_fallMoose && !_fallFeline)))
            {
#if !WINTERMUTE
                independent=true;
                a=NearbyCougar();
                if(!a || a.m_CurrentMode==AiMode.Struggle){
                    if(_floorActor!=null || _floorSurfaces.Count!=0)ReleaseAnimalSurface();
                    return;
                }
#else
                if(_floorActor!=null || _floorSurfaces.Count!=0)ReleaseAnimalSurface();
                return;
#endif
            }
            // If the attack comes from behind the first frame can still have
            // the offscreen LOD disabled. Rebind once the native skin appears.
            bool actorChanged=a!=_floorActor;
            if(actorChanged){_surfaceRebinds=0;_surfaceReadyAt=0;}
            bool stalled=!independent && !actorChanged && (_contactBody?.Skin==null ||
                !_contactBody.Skin.enabled || !_contactBody.Skin.gameObject.activeInHierarchy);
            if(actorChanged || (independent && !_cougarApproach) ||
                (stalled && _surfaceRebinds<12 && Time.unscaledTime>=_surfaceReadyAt))
            {
                ReleaseAnimalSurface();
                _floorActor=a;
                _surfaceReadyAt=Time.unscaledTime+.126f;_surfaceRebinds++;
                var backL=a.m_BackLeftBone;var backR=a.m_BackRightBone;
                var frontL=a.m_FrontLeftBone;var frontR=a.m_FrontRightBone;
                foreach(var t in a.GetComponentsInChildren<Transform>(true))
                {
                    var n=t.name;
                    if(n.IndexOf("jaw",StringComparison.OrdinalIgnoreCase)>=0 && !_biteJoint)_biteJoint=t;
                    if(n.IndexOf("head",StringComparison.OrdinalIgnoreCase)>=0 && !_headJoint)_headJoint=t;
                    if(n==backL)_rearA=t;
                    if(n==backR)_rearB=t;
                    if(n==frontL)_frontA=t;
                    if(n==frontR)_frontB=t;
                }
                
                // Snapshot both lists before creating any temporary renderers.
                var fixedParts=a.GetComponentsInChildren<MeshRenderer>(false);
                var skinned=a.GetComponentsInChildren<SkinnedMeshRenderer>(false);
                foreach(var r in skinned)BindSurface(r,r,r.sharedMesh);
                foreach(var r in fixedParts)BindSurface(r,null,r.GetComponent<MeshFilter>()?.sharedMesh);
                foreach(var part in _floorSurfaces)
                    if(part.Skin && (_contactBody==null || part.Skin.sharedMesh.vertexCount>_contactBody.Skin.sharedMesh.vertexCount))_contactBody=part;
                if(_contactBody!=null)_surfacePoints=new Il2CppSystem.Collections.Generic.List<Vector3>(_contactBody.Skin.sharedMesh.vertexCount);
            }
            _cougarApproach=independent;
            if(_floorSurfaces.Count==0)return;
            if(independent){
                if(_contactBody?.Skin==null || _contactBody.Skin.name!="Cougar:model:CougarABody" ||
                   _contactBody.Skin.sharedMesh.vertexCount!=7135)return;
                _contactBody.Skin.BakeMesh(_contactBody.Dynamic,false);
                DrawAnimalParts(Vector3.zero,true);
                return;
            }
            float drop=0;
#if !WINTERMUTE
            if((bear || a.Cougar!=null) && _rearA && _rearB && _frontA && _frontB)
#else
            if(bear && _rearA && _rearB && _frontA && _frontB)
#endif
            {
                var lower=Mathf.Min(Mathf.Min(_rearA.position.y,_rearB.position.y),Mathf.Min(_frontA.position.y,_frontB.position.y));
#if !WINTERMUTE
                drop=Mathf.Clamp(lower-a.transform.position.y-(a.Cougar!=null ? .027f:.064f),0f,.96f);
#else
                drop=Mathf.Clamp(lower-a.transform.position.y-.064f,0f,.96f);
#endif
            }
            var visualOffset=_encounterDisplayOffset+Quaternion.Euler(0f,_fallYaw,0f)*Vector3.forward*space-Vector3.up*drop;
            if(_contactBody!=null && _contactBody.Skin)
            {
                _contactBody.Skin.BakeMesh(_contactBody.Dynamic,false);
                _contactBody.Dynamic.GetVertices(_surfacePoints);
            }
            if(bear)
            {
                visualOffset=BearStance(drop);
                BearBrace(visualOffset,lift);
            }
            if(!bear && !exiting && (_fallMoose || _fallWolf || _fallFeline))visualOffset=OpeningPose(visualOffset);
            if(_fallWolf && !exiting && Time.unscaledTime<_contextUntil && _armBlend>0)
                visualOffset=_contextShift;
            // Protect the downward lunge before reading the deformed lip
            // landmarks. The held wrist then follows the actual display.
            if(_fallFeline)ProtectEyeSpace(visualOffset,Quaternion.Euler(0,_fallYaw,0)*Vector3.forward);
            if(_fallWolf || _fallFeline)AdjustArmContact(ref visualOffset,exiting);
            if(_fallWolf)BridgeChoice(ref visualOffset,exiting);
            if(exiting)visualOffset=Vector3.MoveTowards(_lastDisplayShift,Vector3.zero,Time.unscaledDeltaTime*2.85f);
            else ObserveContact(a,visualOffset);
            _lastDisplayShift=visualOffset;
            DrawAnimalParts(visualOffset,(bear || _fallFeline) && _clearance>0f);
        }
        catch(Exception e)
        {
            if(independent)_cougarApproachFault=true;
            else _floorFault=true;
            ReleaseAnimalSurface();
            LoggerInstance.Warning("Encounter contact visual disabled. "+e.Message);
        }
    }

    private Il2CppSystem.Collections.Generic.List<Vector3> detailPoints;
    private void DrawAnimalParts(Vector3 visualOffset,bool drawAtOrigin)
    {
            foreach(var part in _floorSurfaces)
            {
                var source=part.Source;
                if((visualOffset.sqrMagnitude<.00001f && !drawAtOrigin) || !source || !source.enabled || !source.gameObject.activeInHierarchy)
                {
                    part.Restore();
                    continue;
                }
                if(part.Skin!=null)
                {
                    if(part!=_contactBody)part.Skin.BakeMesh(part.Dynamic,false);
                    if(part.Dynamic.vertexCount==0){part.Restore();continue;}
                }
                // The eyes and teeth are separate displays. A correction on
                // the coat alone lets them pass through the face on a dive.
                var offset=visualOffset;
                if((_fallBear || _fallFeline) && _clearance>0f && part!=_contactBody && _xrWorldCamera){
                    if(part.Skin){
                        detailPoints??=new Il2CppSystem.Collections.Generic.List<Vector3>(part.Dynamic.vertexCount);
                        part.Dynamic.GetVertices(detailPoints);
                        WarpDisplayPart(part,detailPoints,visualOffset,protectedForward);
                    }else{
                        var centre=source.bounds.center+visualOffset-_xrWorldCamera.transform.position;
                        offset+=protectedForward*EyeClearance(Quaternion.Inverse(Quaternion.LookRotation(protectedForward))*centre);
                    }
                }
                part.Draw.transform.position=source.transform.position+offset;
                part.Draw.enabled=true;
                part.Hidden=true;
                source.forceRenderingOff=true;
            }
    }
}
