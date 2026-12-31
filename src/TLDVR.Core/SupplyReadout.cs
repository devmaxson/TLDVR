using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Survival must work outside the private launcher too. Office supplies,
    // save preparation and test scenes have separate, opt-in guards.
#if WINTERMUTE || STORY
    private readonly bool handTrial=Environment.GetEnvironmentVariable("TLDVR_HAND_TRIAL")=="1";
#else
    private readonly bool handTrial=Environment.GetEnvironmentVariable("TLDVR_HAND_TRIAL")!="0";
#endif
    private float ammoPeek;
    private int shownReserve=-1;

    private void HideAmmoCount()
    {
        if(_p5WeaponAmmo?.Root && _p5WeaponAmmo.Root.activeSelf)_p5WeaponAmmo.Root.SetActive(false);
        ammoPeek=0;
        shownReserve=-1;
    }

    private void ShowAmmoCount()
    {
        var p=_p5AmmoPouch;
        if(!handTrial || !_sessionFocused || !_xrWorldCamera || !_p5SpatialNativeHud ||
            p==null || !p.BodyFrameValid || !p.Gun || _menuWasOpen || _inspectModeActive ||
            _p5LoadingPresentationActive || _calibrationHand!=null || _titleActive ||
            p.Primary?.NativeEquippedItem!=p.Gun || Time.timeScale<=0f){
            HideAmmoCount();
            return;
        }
        var eye=_xrWorldCamera.transform;
        var delta=p.BodyPosition-eye.position;
        // A reserve count belongs on the supply side, and should not follow
        // a turn of the head. Hide it on the horizon and while aiming.
        float face=Vector3.Dot(eye.forward,delta.normalized);
        float pitch=DistanceReach.Blend(-eye.forward.y-.29f,.30f);
        float alpha=DistanceReach.Blend(face-.57f,.30f)*pitch;
        ammoPeek=Mathf.MoveTowards(ammoPeek,alpha,Time.unscaledDeltaTime*7);
        if(ammoPeek<.005f || delta.sqrMagnitude<.033f){
            HideAmmoCount();return;
        }
        if(_p5WeaponAmmo?.Root==null){
            _p5WeaponAmmo=CreateP5HudText("TLDVR-Reserve",156,60,44,_p5SpatialNativeHud.m_Label_Message);
            if(_p5WeaponAmmo==null)return;
            shownReserve=-1;
        }
        var root=_p5WeaponAmmo.Root;
        var label=_p5WeaponAmmo.Label;
        var facing=Quaternion.LookRotation(delta.normalized,eye.up);
        var at=p.BodyPosition+facing*new Vector3(0,.083f,-.009f);
        root.transform.SetPositionAndRotation(at,facing);
        root.transform.localScale=Vector3.one*.00087f;
        if(shownReserve!=p.Available){
            shownReserve=p.Available;
            label.text=shownReserve.ToString();
            label.color=shownReserve>0?new Color(.98f,.95f,.84f):new Color(1f,.50f,.32f);
        }
        label.alpha=ammoPeek;
        if(!root.activeSelf)root.SetActive(true);
    }
}
