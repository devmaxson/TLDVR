using UnityEngine;
using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One monotonically advancing phase for arrival, independent of headset movement.
    // The animation continues to run at the original rate, including the slow picker.
    private float _arrivalSeconds, _arrivalAdvance, _arrivalDistance, _arrivalRoot;
    private bool _arrivalTouched, _arrivalSet;
    private Vector3 _arrivalFace, _runVector, _leapOffset, _reachBias;
    private float _eyeBeforeFall, _arrivalBegan;

    private void ResetApproach()
    {
        _arrivalSet=_arrivalTouched=false;
        _arrivalSeconds=_arrivalAdvance=0;
        _arrivalDistance=20;
        _eyeBeforeFall=_fallDisplacement.y;
        _arrivalBegan=Time.unscaledTime;
    }

    private Vector3 OpeningPose(Vector3 offset)
    {
        if(_contactBody?.Source==null || _surfacePoints==null || _surfacePoints.Count==0){_arrivalTouched=true;return offset;}
        if(!_arrivalSet)
        {
            var approach=Vector3.ProjectOnPlane(_floorActor.transform.position-_p0LateWorldBasePosition,Vector3.up);
            _arrivalRoot=approach.magnitude;
            if(_arrivalRoot<.15f || _arrivalRoot>6f){_arrivalTouched=true;return offset;}
            _arrivalFace=approach/_arrivalRoot;
            _runVector=approach;
            _leapOffset=Vector3.zero;
            if(_fallWolf && MouthFrame(Vector3.zero,out var lips,out _))
            {
                var spine=_floorActor.transform.position-lips;
                var axis=EncounterEntry.LandingAxis(new(_arrivalFace.x,_arrivalFace.z),new(spine.x,spine.z));
                _arrivalFace=new Vector3(axis.X,0f,axis.Y);
            }
            var forward=Quaternion.Euler(0,_fallYaw,0)*Vector3.forward;
            var bias=EncounterEntry.ContactReach(new(_arrivalFace.x,_arrivalFace.z),new(forward.x,forward.z));
            _reachBias=new Vector3(bias.X,0,bias.Y);
            _arrivalSet=true;
        }
        float dt=Mathf.Clamp(Time.unscaledDeltaTime,0,.042f);
        _arrivalSeconds+=dt;
        var face=_arrivalFace;
        float nominal=_fallMoose?1.08f:_fallWolf?1.377f:.845f;
        float travel=Mathf.Clamp(_arrivalRoot-nominal,0f,2.50f);
        float speed=_fallMoose?6.1f:_fallFeline?5.7f:4.45f;
        if(_fallWolf)
        {
            // Complete the leap through slow motion. Selection never changes
            // this longitudinal target. The wrist follows the remaining arc.
            float ramp=EncounterEntry.Reach(_arrivalSeconds);
            var destination=face*(nominal+1.445f-ramp)+_reachBias-_runVector;
            _leapOffset=Vector3.MoveTowards(_leapOffset,destination,speed*dt);
        }
        if(_arrivalSeconds<1.78f && (!_fallWolf || !_arrivalTouched))
        {
            // Distances to a fixed standing body column. Ignore low feet
            // and off-axis antler tips when deciding when the body is hit.
            var origin=_p0LateWorldBasePosition;
            origin.y=_floorActor.transform.position.y;
            if(_fallWolf)origin-=_leapOffset;
            var basis=Matrix4x4.TRS(origin-Vector3.up*offset.y,
                Quaternion.LookRotation(face),Vector3.one).inverse*_contactBody.Source.transform.localToWorldMatrix;
            var coords=((Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>)_surfacePoints._items).AsSpan().Slice(0,_surfacePoints.Count);
            float front=20;
            for(int i=0;i<coords.Length;i++)
            {
                var point=basis.MultiplyPoint3x4(coords[i]);
                if(point.y<(_fallWolf?Mathf.Max(.34f,_eyeBeforeFall-.85f):.34f) || point.y>2.65f || Mathf.Abs(point.x)>.85f)continue;
                float lateral=Mathf.Max(0,Mathf.Abs(point.x)-.24f);
                front=Mathf.Min(front,point.z+.6f*lateral+.45f*Mathf.Max(0,point.y-_eyeBeforeFall));
            }
            if(_fallWolf)_arrivalDistance=front;
            else if(front<10)
            {
                float target=Mathf.Clamp(front-.25f,0f,travel+(_fallMoose?.14f:.19f));
                float early=1-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(_fallMoose?.98f:.54f,1.77f,_arrivalSeconds));
                travel=Mathf.Lerp(travel,target,early);
                if(_fallFeline)
                {
                    // Starting the paired clip may reset the artist's approach
                    // by over two metres. Match the *visible* front, not the
                    // root that the engine already placed at the player.
                    float t=Mathf.Clamp01(_arrivalSeconds/.68f);
                    float depth=.265f+1.50f*(1-t)*(1-t);
                    float chase=Mathf.Clamp(front-depth,0f,2.95f);
                    float blend=1-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.65f,1.42f,_arrivalSeconds));
                    travel=Mathf.Lerp(travel,chase,blend);
                    if(_arrivalSeconds<.70f)_arrivalAdvance=travel;
                }
                _arrivalDistance=front;
            }
        }
        // After the initial approach do not move the animal back and forth
        // in response to head bob. Allow clearance during the first sweep.
        float maxSpeed=travel<_arrivalAdvance?1.55f:speed;
        _arrivalAdvance=Mathf.MoveTowards(_arrivalAdvance,travel,dt*maxSpeed);
        float remaining=_arrivalDistance-(_fallWolf?0f:_arrivalAdvance);
        // On the long, slowed leap the native fall starts a metre before
        // contact. Follow the visible chest and the forepaws instead.
        if((_fallWolf ? _arrivalSeconds>=.45f && remaining<.54f : remaining<.54f) ||
           _arrivalSeconds>(_fallWolf?1.72f:_fallMoose?.44f:.57f))_arrivalTouched=true;
        var placed=(_fallWolf?_leapOffset:-face*_arrivalAdvance)+Vector3.up*offset.y;
        if(!_fallWolf && _arrivalSeconds<2.1f)ProtectEyeSpace(placed,face);
        return placed;
    }
}
