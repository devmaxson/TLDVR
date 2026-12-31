using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private P5ManualReload _p5RifleNativeCaseOwner;
    private void InstallP5RifleCasingPort()
    {
        try{
#if !WINTERMUTE
            _harmony.Patch(typeof(PlayerManager).GetMethod("InstantiateItemAtPlayersFeet",new[]{typeof(AssetReferenceGearItem),typeof(int)}),
#else
            _harmony.Patch(typeof(PlayerManager).GetMethod("InstantiateItemAtPlayersFeet",new[]{typeof(GameObject),typeof(int)}),
#endif
                prefix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5RifleNativeCaseFactory),BindingFlags.Static|BindingFlags.NonPublic)),
                postfix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5RifleNativeCaseCreated),BindingFlags.Static|BindingFlags.NonPublic)));
        }catch(Exception e){P5ManualFault(e);}
    }
#if !WINTERMUTE
    private static bool P5RifleNativeCaseFactory(PlayerManager __instance,AssetReferenceGearItem __0,ref GearItem __result)
#else
    private static bool P5RifleNativeCaseFactory(PlayerManager __instance,GameObject __0,ref GearItem __result)
#endif
    {
        var gun=__instance?.m_ItemInHands?.m_GunItem;
        if(gun?.m_GunType!=GunType.Rifle||__0==null)return true;
#if !WINTERMUTE
        var prefab=gun.m_CasingData?.PrefabReference;
        if(prefab==null||!string.Equals(prefab.AssetGUID,__0.AssetGUID,StringComparison.Ordinal))return true;
#else
        if(!gun.m_CasingPrefab || __0!=gun.m_CasingPrefab)return true;
#endif
        // Installed aimed Fire inlines HandleShellDischarge. Its exported hook
        // is therefore insufficient. Guard the exact original case asset at
        // the real native factory; other Gear and non-VR/native reload remain
        // untouched. Manual rear travel invokes the original factory once.
        if(P5RifleDischargePrefix(gun))return true;
        __result=null;
        Instance?.LoggerInstance.Msg("P5-MECHANISM deferred native Rifle case factory until physical rear travel");
        return false;
    }
    private static void P5RifleNativeCaseCreated(GearItem __result)
    {
        var c=Instance;var s=c?._p5RifleNativeCaseOwner;
        if(c?._p5ManualRifleDischarge!=true||s?.Root==null||__result?.m_AmmoCasingItem?.m_AmmoForGunType!=GunType.Rifle)return;
        try{
            var emission=s.Primary.NativeWeapon?.m_BulletEmissionPoint?.transform;var source=s.Primary.NativeSourceProp;
            if(emission==null||source==null)return;
            // Apply the existing exact-case world/held parity contract at the
            // real native factory, before port bounds and released physics.
            // Its existing cache also handles native ownership scale resets.
            c.NormalizeVrWorldGearScale(__result);
            var barrel=s.Root.TransformDirection(source.InverseTransformDirection(emission.forward));
            var right=s.Root.TransformDirection(source.InverseTransformDirection(emission.right));
            var port=s.Root.TransformPoint(s.Socket);
            if(TryGetGearLocalVisualBounds(__result,out var bounds))
                port+=right*(Vector3.Scale(bounds.extents,__result.transform.lossyScale).magnitude+.006f);
            var rotation=Quaternion.LookRotation(barrel,s.Root.up);
            __result.EnablePhysics();__result.ToggleColliders(true);
            __result.transform.SetPositionAndRotation(port,rotation);
#if !WINTERMUTE
            __result.InitializeInteraction();
#endif
            var body=__result.GetComponent<Rigidbody>();
            if(body!=null){
                body.position=port;body.rotation=rotation;body.isKinematic=false;body.useGravity=true;
                body.detectCollisions=true;body.constraints=RigidbodyConstraints.None;
                body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
                ApplyReleasedPhysicsProfile(__result,body);c.RegisterReleasedGearGuard(__result,body);body.WakeUp();
            }
            c.LoggerInstance.Msg($"P5-MECHANISM native-rifle-case-port id={SafeInstanceId(__result)} interactive={__result.CanInteract} port={port.ToString("F6")} nativeFactory=True");
        }catch(Exception e){c.P5ManualFault(e);}
    }
}
