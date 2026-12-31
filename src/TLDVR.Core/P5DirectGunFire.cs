using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

// Native hip-fire is already an authored gun contract. A physically held Rifle
// can use that existing path during passive carry instead of remaining in Flat
// Aim (and exhausting the native aim/sway budget). Native Fire owns all shots.
public sealed partial class CoreMod
{
    private PhysicalHandGrabState _p5DirectGunHand;
    private GearItem _p5DirectGunGear;
    private Transform _p5DirectGunVisual;
    private int _p5DirectGunSampleFrame = -1;
    private GunItem _p5VrHipFireGun;
    private bool _p5VrOriginalHipFire;

    private static void P5RifleCarryUpdatePrefix(GunItem __instance, out bool __state)
    {
        __state = false;
        try
        {
            var c = Instance;
            if (c == null || c._p5VrHipFireGun != __instance || !__instance.m_AllowHipFire
                || __instance.IsAiming() || GameManager.GetPlayerAnimationComponent()?.GetState() != PlayerAnimation.State.Showing
                || !c.TryP5RiflePrimary(out var h) || h.NativeEquippedItem?.m_GunItem != __instance) return;
            // Let this genuine native Update execute its ordinary non-Aim
            // recovery branch. The temporary authored flag is restored before
            // native input/Fire: no stamina write and no Fire-result override.
            __state = true;
            __instance.m_AllowHipFire = c._p5VrOriginalHipFire;
        }
        catch { }
    }
    private static void P5RifleCarryUpdatePostfix(GunItem __instance, bool __state)
    {
        if (__state && __instance != null) __instance.m_AllowHipFire = true;
    }
    private static Exception P5RifleCarryUpdateFinalizer(GunItem __instance, bool __state, Exception __exception)
    {
        P5RifleCarryUpdatePostfix(__instance, __state);
        return __exception;
    }

    private void ClearP5DirectGunInput()
    {
        if (_p5VrHipFireGun != null) _p5VrHipFireGun.m_AllowHipFire = _p5VrOriginalHipFire;
        _p5VrHipFireGun = null;
        _p5DirectGunHand = null;
        _p5DirectGunGear = null;
        _p5DirectGunVisual = null;
    }

    private void UpdateP5DirectGunInput(MonoBehaviour context)
    {
        if (_p5DirectGunSampleFrame == Time.frameCount) return;
        _p5DirectGunSampleFrame = Time.frameCount;
        try
        {
            var pm = GameManager.GetPlayerManagerComponent();
            var animation = GameManager.GetPlayerAnimationComponent();
            var shooter = _vrComfortFpsCamera?.CurrentShooter;
            if (!TryP5RiflePrimary(out var hand) || pm == null || animation == null
                || shooter?.m_Weapon?.m_GunItem != hand.NativeEquippedItem?.m_GunItem
                || !(hand.Right ? _rightGripButton.Held : _leftGripButton.Held)
                || !InputManager.HasContext(context) || pm.IsActionInProgress
                || pm.IsCancelableActionInProgress() || pm.GetControlMode() != PlayerControlMode.Normal)
            { ClearP5DirectGunInput(); return; }

            var gear = hand.NativeEquippedItem;
            var state = animation.GetState();
            if (state != PlayerAnimation.State.Showing && state != PlayerAnimation.State.ToAiming
                && state != PlayerAnimation.State.Aiming && state != PlayerAnimation.State.Firing)
            { ClearP5DirectGunInput(); return; }
            if (state == PlayerAnimation.State.Showing
                && (!animation.IsAllowedToAim() || !shooter.m_Weapon.CanStartAiming()
                    || gear.m_GunItem.NumRoundsInClip() <= 0))
            { ClearP5DirectGunInput(); return; }

            _p5DirectGunHand = hand;
            _p5DirectGunGear = gear;
            _p5DirectGunVisual = hand.NativeWeaponTransform;
            if (gear.m_GunItem.m_GunType == GunType.Rifle)
            {
                if (_p5VrHipFireGun != gear.m_GunItem)
                {
                    if (_p5VrHipFireGun != null) _p5VrHipFireGun.m_AllowHipFire = _p5VrOriginalHipFire;
                    _p5VrHipFireGun = gear.m_GunItem;
                    _p5VrOriginalHipFire = _p5VrHipFireGun.m_AllowHipFire;
                }
                // Installed IsAllowedToFire still checks genuine equipped
                // identity/animation; native input, reload, cooldown, empty and
                // gameplay blocks remain. Never set IsAiming or a Fire result.
                _p5VrHipFireGun.m_AllowHipFire = true;
            }
        }
        catch { ClearP5DirectGunInput(); }
    }

    private bool GetP5VrFireInput(MonoBehaviour context, int edge)
    {
#if STORY
        // ProcessSelectionConfirm also queries GetFirePressed with its
        // dialogue rig. Never turn a VR gun trigger into a spoken answer.
        if(ScriptOwnsHands())return false;
#endif
#if !WINTERMUTE
        if(rescuedAnimal)return false;
#endif
        UpdateP5DirectGunInput(context);
        bool HandInput(PhysicalHandGrabState hand)
        {
            if (!UsesNativeWeaponTrigger(hand)) return false;
            if(hand.NativeEquippedItem.m_EmergencyStim!=null)
                return ForearmStimInput(hand,edge);
#if !WINTERMUTE
            if(hand.NativeEquippedItem?.m_GunItem is { } device && device.m_GunType==GunType.Camera &&
               (device.NumRoundsInClip()==0 || TrackedDeviceHand()!=hand))return false;
#endif
            if (hand.NativeEquippedItem?.m_GunItem != null
                && GameManager.GetPlayerManagerComponent()?.m_ItemInHands != hand.NativeEquippedItem) return false;
            // No deferred shot: native IsAllowedToFire still rejects real blocks.
            return edge == 0 ? hand.Right ? _rightTriggerHeld : _leftTriggerHeld
                : edge == 1 ? hand.Right ? _rightTriggerPressedThisFrame : _leftTriggerPressedThisFrame
                : hand.Right ? _rightTriggerReleasedThisFrame : _leftTriggerReleasedThisFrame;
        }
        return HandInput(_rightPhysicalGrab) || HandInput(_leftPhysicalGrab);
    }

    private void CompleteP5DirectGunFire(vp_FPSShooter shooter)
    {
        // Native Fire and physical Trigger release own completion, not a queue.
    }
}
