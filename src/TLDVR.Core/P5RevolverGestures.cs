using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private P5ManualReload _p5RevolverGestureOwner;
    private Vector3 _p5RevolverGestureStart,_p5RevolverGestureRight;
    private float _p5RevolverGestureStartAmount,_p5RevolverGravitySince=-1;
    private bool _p5RevolverGestureArmed;
    private void UpdateP5RevolverGestures(P5ManualReload s)
    {
        if(s.Type!=GunType.Revolver)return;
        var primary=s.Primary;var controller=primary.Right?_rightControllerAnchor:_leftControllerAnchor;
        var button=primary.Right?_rightSecondaryButton:_leftSecondaryButton;
        var emission=primary.NativeWeapon?.m_BulletEmissionPoint?.transform;
        var source=primary.NativeSourceProp;
        if(controller==null||emission==null||source==null)return;
        var right=s.Root.TransformDirection(source.InverseTransformDirection(emission.right)).normalized;
        var forward=s.Root.TransformDirection(source.InverseTransformDirection(emission.forward)).normalized;
        if(_p5RevolverGestureOwner!=s){_p5RevolverGestureOwner=s;_p5RevolverGestureArmed=false;_p5RevolverGravitySince=-1;}
        if(!button.Held)_p5RevolverGestureArmed=false;
        if(button.PressedThisFrame&&s.Manipulator==null&&s.ExtractorHand==null){
            _p5RevolverGestureArmed=true;_p5RevolverGestureStart=controller.position;
            _p5RevolverGestureRight=right;_p5RevolverGestureStartAmount=s.Amount;
            PulseControllerHaptics(primary.Right,.07f,.015f);
        }
        if(_p5RevolverGestureArmed&&button.Held&&s.Manipulator==null&&s.ExtractorHand==null){
            // Deliberate primary Y/B plus lateral physical travel. Continuous
            // cylinder-path motion and end stops, not a timed toggle animation.
            float travel=Vector3.Dot(controller.position-_p5RevolverGestureStart,_p5RevolverGestureRight);
            SetP5ManualAmount(s,Mathf.Clamp01(_p5RevolverGestureStartAmount-travel/.075f),primary);
        }
        // Real gravity eligibility: open cylinder, muzzle up, no part currently
        // being manipulated. Dwell rejects a passing recoil/ordinary head turn.
        bool gravity=s.Amount>=.96f&&s.Manipulator==null&&s.ExtractorHand==null
            &&!_p5RevolverGestureArmed&&Vector3.Dot(forward,Vector3.up)>.75f
            &&s.Gear.m_GunItem.TotalCasingsInClip()>0;
        if(!gravity){_p5RevolverGravitySince=-1;return;}
        if(_p5RevolverGravitySince<0)_p5RevolverGravitySince=Time.unscaledTime;
        if(Time.unscaledTime-_p5RevolverGravitySince>=.25f){
            EjectP5NativeCylinder(s);_p5RevolverGravitySince=-1;
            PulseControllerHaptics(primary.Right,.16f,.025f);
        }
    }
}
