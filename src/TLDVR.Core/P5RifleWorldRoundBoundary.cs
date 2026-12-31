using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool _p5RifleWorldRoundHookAttempted,_p5RifleWorldRoundFaultLogged;

    private void TryInstallP5RifleWorldRoundBoundary()
    {
        if(_p5RifleWorldRoundHookAttempted)return;
        _p5RifleWorldRoundHookAttempted=true;
        try{
            // Installed2.60 GearItem.InitializeInteraction(), RVA872550, is the
            // native eligibility boundary used after a real world spawn/drop.
            // Newly created rounds otherwise miss scene-admission normalization
            // and reach the physical contact gate at188mm rather than94mm.
#if !WINTERMUTE
            _harmony.Patch(typeof(GearItem).GetMethod("InitializeInteraction",Type.EmptyTypes),
#else
            _harmony.Patch(typeof(GearItem).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,Type.EmptyTypes,null),
#endif
                postfix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5RifleWorldRoundInitialized),BindingFlags.Static|BindingFlags.NonPublic)));
            LoggerInstance.Msg("P5-AMMO-WORLD native-initialize-boundary installed=True existingProfile=True contactThresholdWrites=False");
        }catch(Exception e){P5RifleWorldRoundFault(e);}
    }

    // A loose hunting rifle must have its calibrated dimensions before
    // hands or the pickup solver can see it. Use both existing admission
    // points, including gear created after the scene has been bound.
    private bool IsLooseWorldRifle(GearItem gear)
    {
        if (gear == null || gear.m_GunItem?.m_GunType != GunType.Rifle ||
            gear.m_InPlayerInventory || gear.IsInsideContainer() || gear.IsDummy() ||
            gear == _leftPhysicalGrab?.HeldItem || gear == _rightPhysicalGrab?.HeldItem ||
            gear == _leftPhysicalGrab?.NativeEquippedItem || gear == _rightPhysicalGrab?.NativeEquippedItem ||
            GripProfiles.Resolve(gear.name).Kind != GripProfileKind.Rifle) return false;
        var player = GameManager.GetPlayerObject();
        return player != null && !gear.transform.IsChildOf(player.transform);
    }

    private static void P5RifleWorldRoundInitialized(GearItem __instance)
    {
        var c=Instance;
        if(c?._sessionStarted!=true)return;
        try{
            if(__instance == null || !__instance.gameObject.activeInHierarchy
                ||!__instance.gameObject.scene.IsValid())return;
            if (c.IsLooseWorldRifle(__instance))
            {
                c.NormalizeVrWorldGearScale(__instance);
                return;
            }
            if (!IsP5RifleSingleWorldGear(__instance)) return;
            if(c._leftPhysicalGrab?.HeldItem==__instance||c._rightPhysicalGrab?.HeldItem==__instance)return;
            var player=GameManager.GetPlayerObject();
            if(player==null||__instance.transform.IsChildOf(player.transform))return;
            // Reuse the unchanged specific half-scale profile and its existing
            // idempotent cache. No ordinary Gear, held/native inventory round,
            // native quantity, collider, eligibility or ownership is changed.
            c.NormalizeVrWorldGearScale(__instance);
        }catch(Exception e){c.P5RifleWorldRoundFault(e);}
    }

    private void P5RifleWorldRoundFault(Exception e)
    {
        if(_p5RifleWorldRoundFaultLogged)return;
        _p5RifleWorldRoundFaultLogged=true;
        LoggerInstance.Warning($"P5-AMMO-WORLD optional boundary unavailable: {e.GetType().Name}:{e.Message}");
    }
}
