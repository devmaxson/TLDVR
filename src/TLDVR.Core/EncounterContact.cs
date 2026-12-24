using System;
using UnityEngine;
using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private float _armBlend;
    private bool _boundRight;
    private Vector3 _shownJoint, _shownWrist, _contextForward;
    private Bounds _contactBounds;
    private Vector3 _gripA,_gripB;
    private bool _gripSegmentValid;
    // Sample both transforms in the same LateUpdate, when the final utility
    // alignment has actually been applied. OnUpdate's controller anchor can
    // already contain a newer XR pose than the visible object.
    private void CacheContactSegment(Transform anchor)
    {
        var ext=_contactBounds.extents;
        var size=Vector3.Scale(ext,Abs(_defenseView.lossyScale));
        var axis=size.x>size.z && size.x>size.y?Vector3.right*ext.x:size.y>size.z?Vector3.up*ext.y:Vector3.forward*ext.z;
        var inverse=Quaternion.Inverse(anchor.rotation);
        _gripA=inverse*(_defenseView.TransformPoint(_contactBounds.center+axis)-anchor.position);
        _gripB=inverse*(_defenseView.TransformPoint(_contactBounds.center-axis)-anchor.position);
        _gripSegmentValid=true;
    }
    private int _missCount, _contextMiss;
    private EncounterStroke _motionContact;
    private SurfaceCycle _clearCycle;
    private int _surfaceEnters, _blockedInside, _surfaceState;

    private Vector3 _lipCentre, _lipAxis, _placedWrist;
    private float _mouthGap;
    private bool _lipValid;
    private string _faceSkin;

    // These are paired surface landmarks on the skinned Survival 2.61 mesh.
    // The optimized wolf renderer exposes zero bones. Follow both animated
    // lips without posing the animal or looking up transforms every frame.
    private bool MouthFrame(Vector3 shift,out Vector3 centre,out Vector3 axis)
    {
        centre=axis=default;
        if(_contactBody?.Source==null || _surfacePoints==null)return false;
        int n=_surfacePoints.Count;
        if(_faceSkin==null)_faceSkin=_contactBody.Source.name;
        var source=_contactBody.Source.transform.localToWorldMatrix;
        Vector3 At(int i)=>source.MultiplyPoint3x4(_surfacePoints[i])+shift;
        Vector3 a,b,c,d,tip;
        if(_fallWolf && n==7976 && _faceSkin=="WOLF:mesh_body")
        {
            a=At(5193); b=At(5640); c=At(4980); d=At(5526); tip=At(5240);
        }
        else if(_fallBear && n==4383 && _faceSkin=="bear:mesh_bear")
        {
            a=At(132);b=At(54);c=At(663);d=At(535);tip=At(131);
        }
        else if(_fallFeline && n==7135 && _faceSkin=="Cougar:model:CougarABody")
        {
            a=At(1099);b=At(1046);c=At(6188);d=At(5244);tip=At(837);
        }
        else return false;
        var across=b-a;
        float width=across.magnitude;
        var upper=(a+b)*.5f;
        var lower=(c+d)*.5f;
        _mouthGap=(upper-lower).magnitude;
        if(!(width>.036f && width<.175f && _mouthGap<.265f &&
             Vector3.Dot(across,d-c)>.001f && (tip-upper).sqrMagnitude<.045f))return false;
        axis=across/width;
        centre=(upper+lower)*.5f+(tip-upper)*.115f;
        return true;
    }

    // A close pass may briefly displace the nearer forearm. The upright
    // animation, long swings and the state machine stay entirely native.
    private float _closeTime;
    private bool _braceLatched;
    private readonly System.Random _contactSide = new System.Random();
    private float _entryUntil;
    private bool _bridging;
    private float _armReturn;

    private void ChooseBrace(float side)
    {
        _boundRight=EncounterEntry.Right(side,_contactSide.NextDouble());
    }

    private void BridgeChoice(ref Vector3 offset,bool exiting)
    {
        if(exiting || !_fallWolf || !_encounterAttached)return;
        if(_choiceShown)
        {
            _entryUntil=Time.unscaledTime+.68f;
            _bridging=true;
            return;
        }
        if(!_bridging)return;
        if(Time.unscaledTime>=_entryUntil){_bridging=false;return;}
        var from=_lastDisplayShift;
        float dt=Mathf.Clamp(Time.unscaledDeltaTime,0,.042f);
        var desired=offset;
        offset=Vector3.MoveTowards(from,desired,dt*1.1f);
        // Keep the arm on the very same surface as the binocular draw.
        var correction=offset-desired;
        if(_lipValid && _armBlend>0 && correction.sqrMagnitude>0)
        {
            _shownJoint+=correction;_lipCentre+=correction;_shownWrist+=correction;
        }
        if(_armBlend>=1 && correction.sqrMagnitude<.000004f)_bridging=false;
    }

    private void BearBrace(Vector3 shift,float lift)
    {
        var basis=Quaternion.Euler(0,_fallYaw,0);
        var origin=_p0LateWorldBasePosition;
        bool valid=MouthFrame(shift,out var mouth,out var edge);
        var v=Quaternion.Inverse(basis)*(mouth-origin);
        var dt=Mathf.Min(.042f,Time.unscaledDeltaTime);
        bool inRange=valid && _encounterAttached && lift<.8f && !bearStretch &&
            v.z>.095f && v.z<(_braceLatched?.68f:.565f) &&
            v.y<(_braceLatched?.045f:-.052f) && v.y>-.49f &&
            Mathf.Abs(v.x)<.32f && v.sqrMagnitude<(_braceLatched?.50f:.36f);
        _armReturn=Mathf.Max(0,_armReturn-dt);
        if(!inRange)
        {
            if(_braceLatched)_armReturn=.22f;
            _closeTime=0;
            _braceLatched=false;
        }
        else if(!_braceLatched && _armBlend==0 && _armReturn<=0)
        {
            _closeTime+=dt;
            if(_closeTime>.048f)
            {
                ChooseBrace(v.x);
                _braceLatched=true;
            }
        }
        _armBlend=Mathf.MoveTowards(_armBlend,_braceLatched?1f:0f,dt*(_braceLatched?6.2f:6f));
        if(!_braceLatched)return;
        _lipCentre=mouth;
        _lipAxis=Vector3.Dot(edge,basis*Vector3.right)<0f?-edge:edge;
        _lipValid=true;
        _shownJoint=mouth;
        _shownWrist=mouth+(_boundRight?-1f:1f)*.09f*_lipAxis;
    }

    private void AdjustArmContact(ref Vector3 shift,bool exiting)
    {
        if(!_xrWorldCamera)return;
        var basis=Quaternion.Euler(0,_fallYaw,0);
        var origin=_p0LateWorldBasePosition;
        var head=_headJoint ? _headJoint : _biteJoint;
        bool active=!exiting && _encounterAttached && !_choiceShown && head && _floorActor &&
            _floorActor.m_CurrentMode==AiMode.Struggle &&
            (_fallFeline || _p5SpatialNativeHud?.m_StruggleWidget?.activeInHierarchy==true ||
                (_armBlend>0 && Time.unscaledTime<_contextUntil));
        var raw=head ? head.position+shift : origin;
        var local=Quaternion.Inverse(basis)*(raw-origin);
        if(_fallFeline)active &= local.z<.68f && Mathf.Abs(local.x)<.38f && Mathf.Abs(local.y)<.42f;
        else active &= local.sqrMagnitude<1.6f;
        if(active && _fallFeline)
        {
            // The cat can throw its head high across the opposite eye
            // while its skull pivot is still on the captured side. Let
            // the arm slip free there instead of stretching it through
            // the face. Keep the last safe contact during the release.
            active=local.z>.18f && local.y<.34f && (_armBlend>.001f || _armReturn<=0f);
            if(active && MouthFrame(shift,out var bite,out var across))
            {
                var inView=Quaternion.Inverse(basis)*(bite-origin);
                if(_armBlend<.001f)ChooseBrace(inView.x);
                float handed=_boundRight?1f:-1f;
                float inward=Mathf.Abs(Vector3.Dot(across,basis*Vector3.right))*.067f;
                float reachAcross=inView.x*handed-inward;
                active=inView.z>.12f && inView.y<.18f && reachAcross>-.17f &&
                    (reachAcross>-.07f || inView.y<-.105f);
            }
            else active=false;
        }
        else if(active)_boundRight=!_selectionRight;
        if(_fallFeline)_armReturn=(!active && _armBlend>0)?.16f:Mathf.Max(0,_armReturn-Time.unscaledDeltaTime);
        _armBlend=Mathf.MoveTowards(_armBlend,active?1f:0f,EncounterEntry.Step(Time.unscaledDeltaTime));
        if(!active)return;
        float side=_boundRight?1:-1;
        var desired=origin+basis*new Vector3(side*.139f,-.076f,_fallWolf?.256f:.324f);
        if(!_fallFeline)
        {
            // Leave room for the original head movement. Reposition the
            // attacking surface only outside the comfortable reach window.
            var delta=desired-raw;
            // The body already arrived during the leap. Do not pull it onto
            // the controller when the menu disappears. Allow small head sway.
            var forward=basis*Vector3.forward;
            var z=Vector3.Dot(delta,forward);
            delta-=forward*(z-Mathf.Clamp(z,-.032f,.037f));
            shift+=Vector3.ClampMagnitude(delta,.245f)*(.70f*_armBlend);
        }
        _shownJoint=head.position+shift;
        _lipValid=MouthFrame(shift,out var mouth,out var edge);
        if(!_lipValid)
        {
            // Unqualified LOD or different rig. Do not bind to a skull pivot.
            _armBlend=0f;
            return;
        }
        _lipCentre=mouth;_lipAxis=edge;
        if(Vector3.Dot(edge,basis*Vector3.right)<0f)_lipAxis=-edge;
        var outwards=-side*_lipAxis;
        // The wrist sits just past the teeth. The forearm crosses the lips
        // while the hand remains outside on the far side in either mode.
        _shownWrist=_lipCentre+outwards*.067f;
    }

    private void PlaceCapturedHand(Transform hand,MotionHandVisual skin,bool right,Quaternion offset)
    {
        if(skin==null || !skin.HasNativeWrist || !_floorActor || !_lipValid)return;
        var basis=Quaternion.Euler(0,_fallYaw,0);
        var outwards=(right?-1f:1f)*_lipAxis;
        var along=(outwards+basis*new Vector3(0,-.17f,.25f)).normalized;
        var normal=Vector3.ProjectOnPlane(basis*new Vector3(0,-.84f,-.54f),along);
        var rot=skin.HasNativePalmFrame && normal.sqrMagnitude>.04f ?
            Quaternion.LookRotation(along,normal)*Quaternion.Inverse(Quaternion.LookRotation(skin.NativePalmAlong,skin.NativePalmNormal))
            : Quaternion.Euler(4,_fallYaw+(right?-68:68),0)*offset;
        var wrist=Vector3.Lerp(hand.TransformPoint(skin.NativeWristLocal),_shownWrist,_armBlend);
        hand.rotation=Quaternion.Slerp(hand.rotation,rot,_armBlend);
        hand.position+=wrist-hand.TransformPoint(skin.NativeWristLocal);
        _placedWrist=hand.TransformPoint(skin.NativeWristLocal);
    }

    // Only the current displayed mesh can accept an input, never a hidden AI
    // collider or a nearby animal. Work in a common coordinate system for
    // both eyes and use the exact same display offset as the draw pass.
    private bool TouchSurface(Vector3 start,Vector3 end,float radius)
        => SurfaceRange(start,end,radius)==0;

    // 0 contact, 1 hysteresis band, 2 clear. Missing data can never re-arm.
    private int SurfaceRange(Vector3 start,Vector3 end,float radius)
    {
        if(_contactBody==null || !_contactBody.Source || _surfacePoints==null ||
           _floorActor==null || _floorActor!=_fallOwner?.m_PartnerBaseAi ||
           _floorActor.m_CurrentMode!=AiMode.Struggle || Time.frameCount-_floorFrame>2 || _surfacePoints.Count==0)return -1;
        int range=2;
        float release=(radius+.035f)*(radius+.035f);
        Vector3 segment=end-start;
        float inv=1f/Mathf.Max(.000001f,segment.sqrMagnitude);
        var toWorld=_contactBody.Source.transform.localToWorldMatrix;
        var points=((Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>)_surfacePoints._items).AsSpan().Slice(0,_surfacePoints.Count);
        foreach(var v in points)
        {
            Vector3 delta=toWorld.MultiplyPoint3x4(v)+_lastDisplayShift-start;
            float t=Mathf.Clamp01(Vector3.Dot(delta,segment)*inv);
            float d=(delta-t*segment).sqrMagnitude;
            if(d<radius*radius)return 0;
            if(d<release)range=1;
        }
        return range;
    }

    private float _entrySampleUntil, _sweepAt;
    private Vector3 _previousTip,_previousStart,_previousSeat;
    private bool _sweepRight;
    private float nextWolfSound;
    private bool GestureContact()
    {
        bool right=_selectionRight;
        var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
        bool tracking=right?_rightControllerTracked:_leftControllerTracked;
        if((pickedChoice && settleChoice<1f) || !tracking || !anchor || !_encounterAttached || _p5SpatialNativeHud?.m_StruggleWidget?.activeInHierarchy!=true
            || _blinkMaterial && _blinkQuad && _blinkQuad.activeInHierarchy && _blinkMaterial.color.a>.97f)
        { _motionContact=default;_clearCycle=default;_sweepAt=0;_entrySampleUntil=0;return false; }
        var pos=right?_rightControllerLocalPosition:_leftControllerLocalPosition;
        var rot=right?_rightControllerLocalRotation:_leftControllerLocalRotation;
        bool tool=_defenseHand?.HeldItem!=null && _defenseView && _gripSegmentValid;
        var end=_gripA.sqrMagnitude>_gripB.sqrMagnitude?_gripA:_gripB;
        // Count rotation of a chopping tool as motion at the striking end.
        var p=pos+rot*(tool?Vector3.ClampMagnitude(end,.32f):Vector3.forward*.098f);
        var sample=new System.Numerics.Vector3(p.x,p.y,p.z);
        bool movement=_motionContact.Poll(true,sample,Time.unscaledTime,true);
        // Estimate the world pose from the current input before LateUpdate.
        var world=_p0LateWorldBaseRotation*Quaternion.Inverse(_trackingOriginRotation);
        // Use the contacting head's horizontal position and the visible
        // neck behind it. Clamp the height so a head toss cannot reverse
        // the intended direction of a downward movement mid-sweep.
        var target=_shownJoint;
        target.y=Mathf.Min(target.y,_p0LateWorldBasePosition.y-.055f);
        target+=Quaternion.Euler(0,_fallYaw,0)*Vector3.forward*.145f;
        var localTarget=_trackingOriginPosition+Quaternion.Inverse(world)*(target-_p0LateWorldBasePosition);
        var seat=_p0LateWorldBasePosition+world*(pos-_trackingOriginPosition);
        var orient=world*rot;
        var tip=seat+orient*Vector3.forward*.102f;
        var start=seat;
        float width=_fallWolf?.110f:.092f;
        if(_defenseHand?.HeldItem!=null && _defenseView)
        {
            if(!_gripSegmentValid){_clearCycle=default;return false;}
            start=seat+orient*_gripA;
            tip=seat+orient*_gripB;
            width=_fallWolf?.102f:.068f;
        }
        int range=SurfaceRange(start,tip,width);
        if(tool && range>0)range=Mathf.Min(range,SurfaceRange(seat,seat+orient*Vector3.forward*.095f,.074f));
        // Test a fast inbound stroke between two measured poses. A withdrawal
        // still needs real separation and can never generate an extra tap.
        var dt=Time.unscaledTime-_sweepAt;
        if(range>0 && _sweepRight==right && _sweepAt>0 && dt>0 && dt<(_fallWolf?.115f:.085f) &&
           (seat-_previousSeat).sqrMagnitude<.34f*.34f &&
           _motionContact.Approaches(new(localTarget.x,localTarget.y,localTarget.z))){
            if(TouchSurface(_previousTip,tip,width) || TouchSurface(_previousStart,start,width) ||
               (tool && (TouchSurface(_previousSeat,seat,.077f) ||
               TouchSurface((_previousStart+_previousTip)*.5f,(start+tip)*.5f,width))))range=0;
        }
        _sweepAt=Time.unscaledTime;_previousSeat=seat;_previousTip=tip;_previousStart=start;_sweepRight=right;
        _surfaceState=range;
        if(range<0){_clearCycle=default;return false;}
        // Include the sweep between the middle of the shaft and its
        // ends. A fast chop can traverse the surface between two XR polls.
        bool entered=_clearCycle.Enter(sample,Time.unscaledTime,range==2,range==0);
        if(entered){_surfaceEnters++;_entrySampleUntil=Time.unscaledTime+(tool?.125f:.085f);}
        else if(range==2 || (range!=0 && !tool))_entrySampleUntil=0;
        if(!movement || !_motionContact.Approaches(new(localTarget.x,localTarget.y,localTarget.z)))return false;
        if(!entered && _entrySampleUntil<=Time.unscaledTime){if(range==0)_blockedInside++;else _missCount++;return false;}
        _entrySampleUntil=0;
        _motionContact.Consumed();
        if(_fallWolf && _fallOwner?.m_PartnerBaseAi && Time.unscaledTime>=nextWolfSound){
            nextWolfSound=Time.unscaledTime+.54f;
            try{GameAudioManager.PlaySound("Play_WolfHit",_fallOwner.m_PartnerBaseAi.gameObject);}catch{}
        }
        PulseControllerHaptics(right,.26f,.038f);
        if(right)_gestureRight++;else _gestureLeft++;
        return true;
    }

    private bool ContextContact()
    {
        if(!_defenseView || !_defenseView.gameObject.activeInHierarchy || !_encounterAttached ||
           _blinkQuad && _blinkQuad.activeInHierarchy && _blinkMaterial.color.a>.95f)return false;
        var point=_defenseView.TransformPoint(_answerPoint);
        var axis=_defenseView.TransformDirection(_contextForward);
        bool hit=axis.sqrMagnitude>.8f && TouchSurface(point-axis*.055f,point+axis*1.65f,.036f);
        if(!hit)_contextMiss++;
        return hit;
    }
}
