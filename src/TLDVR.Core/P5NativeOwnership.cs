using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

// Production dependencies extracted from the optional P5 diagnostic files.
public sealed partial class CoreMod
{
    private static bool IsP5SpatialGun(GearItem gear)
    {
        try { return gear?.m_GunItem?.m_GunType is GunType.Revolver or GunType.Rifle; }
        catch { return false; }
    }

    private PhysicalHandGrabState FindP5SpatialGunHand()
    {
        foreach (var hand in new[] { _rightPhysicalGrab, _leftPhysicalGrab })
            if (IsP5SpatialGun(hand.NativeEquippedItem) && hand.NativeVisualBound
                && hand.NativeSourceProp != null && hand.NativeWeaponTransform != null
                && hand.NativeWeapon?.m_BulletEmissionPoint != null) return hand;
        return null;
    }

    private static string DescribeP5Object(UnityEngine.Object value) =>
        value == null ? "none" : $"{value.name}#{SafeInstanceId(value)}";
}
