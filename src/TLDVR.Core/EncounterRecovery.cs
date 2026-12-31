using System;
using UnityEngine;
using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private PlayerStruggle _fallOwner;
    private Transform _fallParent;
    private float _fallYaw;
    private int _fallPoseFrame=-1;
    private bool _encounterFacing;
    private float _mooseHeight;
    private float _gameYawOffset;
    private bool recoveryLow;
    private int recoveryPlayer;
    private float recoveryDeadline;
    private void FinishLowRecovery()
    {
        if(!recoveryLow)return;
        recoveryLow=false;
        var pm=GameManager.GetPlayerManagerComponent();
#if !WINTERMUTE
        if(!_sessionFocused || pm==null || _fallOwner==null || _fallOwner.IsPlayerDeadOrDying())return;
#else
        if(!_sessionFocused || pm==null || _fallOwner==null || pm.PlayerIsDead())return;
#endif
        recoveryPlayer=pm.GetInstanceID();
        recoveryDeadline=Time.unscaledTime+3f;
    }

    // The animation and reach arc face the attacker. The tracking base
    // additionally cancels only the yaw already contributed by the physical
    // head at entry. Later physical yaw, pitch and roll stay completely live.
    private float _entryTurn, _trackingFallYaw;

    private void FaceEncounter(PlayerStruggle owner)
    {
        _entryTurn=0;
        _trackingFallYaw=_fallYaw=_p0LateWorldBaseRotation.eulerAngles.y;
        if(!_sessionFocused || !_trackingOriginCaptured || !_xrWorldCamera ||
           !TryGetPresentationHeadPose(out _,out var head))return;
        Vector3 flat=Vector3.ProjectOnPlane(Quaternion.Inverse(_trackingOriginRotation)*head*Vector3.forward,Vector3.up);
        var approach=Vector3.ProjectOnPlane(owner.m_PartnerBaseAi.transform.position-_p0LateWorldBasePosition,Vector3.up);
        if(approach.sqrMagnitude<.0225f || approach.sqrMagnitude>36f || flat.sqrMagnitude<.04f)return;
        float physical=Quaternion.LookRotation(flat,Vector3.up).eulerAngles.y;
        float axis=Quaternion.LookRotation(approach,Vector3.up).eulerAngles.y;
        float view=_fallYaw+physical;
        float delta=Mathf.DeltaAngle(view,axis);
        _entryTurn=EncounterEntry.Snap(delta);
        _trackingFallYaw+=_entryTurn;
        _fallYaw=view+_entryTurn;
        if(_entryTurn==0)return;
        _p5NoticeBodyFrameValid=false;
        _struggleDisplayRotation=Quaternion.Euler(0,_fallYaw,0);
        LoggerInstance.Msg($"Encounter entry yaw change={_entryTurn:F1}, tracking={_trackingFallYaw:F1}, scene={_fallYaw:F1}");
    }

    // Keep a single tracking reference across the native cinematic and recovery.
    // Rebase once against the first gameplay camera. Stick deltas and physical
    // head motion still pass through. Never turn the player or the AI.
    private float EncounterYaw(float worldYaw,bool gameplay)
    {
        if(_encounterFacing)
        {
            if(!gameplay)return _trackingFallYaw;
            _gameYawOffset=Mathf.DeltaAngle(worldYaw,_trackingFallYaw);
            _encounterFacing=false;
        }
        return worldYaw+_gameYawOffset;
    }
    private Vector3 _fallDisplacement, _encounterDisplayOffset;
    private bool _fallFeline, _fallWolf, _fallBear, _fallMoose;

    private void ObserveFall(PlayerStruggle owner)
    {
        var parent=_struggleView?.parent;
        if(parent==null || owner.m_PartnerBaseAi==null)return;
        if(_fallOwner==owner && _fallParent==parent)return;
        if(_fallOwner!=owner){recoveryLow=false;recoveryPlayer=0;ClearReturnItem();_dazedHere=false;_acknowledged=false;}
        _fallOwner=owner;
        _fallParent=parent;
        if(!_encounterFacing)
        {
            FaceEncounter(owner);
            _selectionRight=true;
            _motionContact=default;
            _clearCycle=default;
        }
        _encounterFacing=true;
        _encounterDisplayOffset=Vector3.zero;
#if !WINTERMUTE
        _fallFeline=owner.InStruggleWithCougar();
#else
        _fallFeline=false; // Cougar encounters do not exist in this build.
#endif
        _fallWolf=owner.InStruggleWIthWolf();
        _fallBear=owner.InStruggleWIthBear();
        _fallMoose=owner.InStruggleWithMoose();
        _fallDisplacement=parent.InverseTransformVector(_p0LateWorldBasePosition-parent.position);
        _fallDisplacement.y=Mathf.Clamp(_fallDisplacement.y,.55f,1.9f);
        _mooseHeight=_fallDisplacement.y;
        ResetApproach();
        _fallDisplacement.x=0;_fallDisplacement.z=0;
        _fallPoseFrame=-1;
    }

    // One filter per game frame for both eyes, hands and layers. Work in the
    // player's local frame so player movement and room-scale tracking stay 1:1.
    private void LimitFallCamera(Vector3 player,Quaternion basis, ref Vector3 lens)
    {
        if(_fallOwner==null || _fallParent==null)return;
        if(_fallPoseFrame!=Time.frameCount)
        {
            _fallPoseFrame=Time.frameCount;
            var target=Quaternion.Inverse(basis)*(lens-player);
            target.x=Mathf.Clamp(target.x,-.075f,.075f);
            // Once the game has actually taken the player through a daze,
            // leave them at the crouch endpoint. Never skip native wound,
            // time, item or mission callbacks or call GetUpAnimationComplete.
            if(_dazedHere || _fallOwner.m_HasStartedAcceleratingTimeWhileStunned ||
                    ((_fallWolf || _fallMoose || _fallBear || _fallFeline) && _fallOwner.m_StruggleCameraMode is StruggleCameraMode.GetupDelay or StruggleCameraMode.ReturnToStart))
                recoveryLow=true;
            float reach=_fallFeline?1.93f:_fallWolf?1.41f:_fallMoose?1.73f:.48f;
            // Close the distance during the slow approach. The renderer
            // also bounds the last step when the player chooses early.
            if(_fallFeline && _encounterAttached)
            {
                if(_fallOwner.m_PartnerBaseAi?.m_CurrentMode==AiMode.Struggle)
                {target.y-=.72f;target.z+=.18f;}
                else if(CameraFade.CurrentAlpha>.98f)
                    target.y=Mathf.Min(target.y,_fallDisplacement.y);
            }
            // The first moose sweep crosses the high eye before the player
            // reaches the ground. Approach only as the filtered eye descends.
            if(_fallMoose && _encounterAttached && _fallOwner.m_PartnerBaseAi?.m_CurrentMode==AiMode.Struggle)
            {
                // The native eye bobs back up before the second sweep.
                // Keep tracked head movement separate. Only suppress this
                // scripted reversal, releasing at the actor's original exit.
                _mooseHeight=Mathf.Min(_mooseHeight,target.y);
                target.y=_mooseHeight;
                target.x=0;
                reach=Mathf.Lerp(.91f,reach,Mathf.SmoothStep(0f,1f,
                    Mathf.InverseLerp(.82f,.51f,_fallDisplacement.y)));
            }
            if(!_arrivalTouched && !_floorFault && Time.unscaledTime-_arrivalBegan<2.1f && (_fallMoose || _fallWolf || _fallFeline) &&
               _fallOwner.m_PartnerBaseAi?.m_CurrentMode==AiMode.Struggle)
                target.y=_eyeBeforeFall;
            target.z=Mathf.Clamp(target.z,_fallBear?-.34f:-.12f,reach);
            if(_fallBear && _encounterAttached)target.z=Mathf.Min(.12f,target.z);
            if(recoveryLow)target.y=Mathf.Min(target.y,.94f);
            var step=Mathf.Min(Time.unscaledDeltaTime,.07f);
            float amount=1f-Mathf.Exp(-step*11f);
            _fallDisplacement.x=Mathf.Lerp(_fallDisplacement.x,target.x,amount);
            _fallDisplacement.y=Mathf.MoveTowards(_fallDisplacement.y,Mathf.Lerp(_fallDisplacement.y,
                Mathf.Clamp(target.y,.49f,1.94f),amount),step*(_fallMoose?1.69f:_fallWolf && _choiceShown?1.04f:2.35f));
            _fallDisplacement.z=Mathf.MoveTowards(_fallDisplacement.z,Mathf.Lerp(_fallDisplacement.z,target.z,amount),step*2.35f);
        }
        // Keep feet and room scale at the gameplay origin. Apply only the
        // vertical fall to the eye. Transfer the horizontal staging to the
        // partner's renderers, never its root, colliders or navigation.
        var staged=basis*_fallDisplacement;
        _encounterDisplayOffset=-Vector3.ProjectOnPlane(staged,Vector3.up);
        lens=player+Vector3.up*staged.y;
    }
}
