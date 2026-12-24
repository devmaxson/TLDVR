using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool TryResolveP5FlareGunPrimaryGrip(GearItem gear,Renderer[] renderers,out Transform grip)
    {
        grip=null;Mesh baked=null;
        try
        {
            if(gear?.m_GunItem?.m_GunType!=GunType.FlareGun)return false;
            // Actual installed FPHAnd_FlareGun_rig: the unique authored trigger
            // is skinned (338 vertices), not a MeshFilter. Reduce baked vertices
            // in its real renderer space; imported bounds/prop origin are not a
            // grip landmark. Unknown content keeps the prior source selection.
            var triggers=renderers.Where(r=>r!=null&&r.name=="mesh_Trigger").ToArray();
            if(triggers.Length!=1)return false;
            var trigger=triggers[0];var skin=GetMotionSkinnedRenderer(trigger);
            if(skin?.sharedMesh==null||skin.sharedMesh.vertexCount<8||skin.sharedMesh.vertexCount>20000)return false;
            baked=new Mesh();skin.BakeMesh(baked,false);
            var vertices=baked.vertices;if(vertices==null||vertices.Length<8)return false;
            var lo=vertices.Aggregate(Vector3.positiveInfinity,Vector3.Min);
            var hi=vertices.Aggregate(Vector3.negativeInfinity,Vector3.Max);
            var center=(lo+hi)*.5f;
            if(!float.IsFinite(center.x)||!float.IsFinite(center.y)||!float.IsFinite(center.z))return false;
            grip=trigger.transform.Find("TLDVR-FlareGunPrimaryGrip");
            if(grip==null){var reference=new GameObject("TLDVR-FlareGunPrimaryGrip");reference.hideFlags=HideFlags.HideAndDontSave;grip=reference.transform;grip.SetParent(trigger.transform,false);}
            grip.localPosition=center;grip.localRotation=Quaternion.identity;grip.localScale=Vector3.one;
            return true;
        }
        catch{grip=null;return false;}
        finally{if(baked!=null)UnityEngine.Object.Destroy(baked);}
    }
    [ThreadStatic] private static PhysicalHandGrabState _p5FlareFireOwner;
    private bool _p5FlareInstallAttempted;
    private void InstallP5FlareGunHooks()
    {
        if (_p5FlareInstallAttempted) return;
        _p5FlareInstallAttempted = true;
        try
        {
            HarmonyMethod H(string n) => new(typeof(CoreMod).GetMethod(n,BindingFlags.Static | BindingFlags.NonPublic));
            // Installed substantial distinct SpawnAndFire body instantiates at
            // startPos/startRot BEFORE native Fire initializes velocity/effects.
            _harmony.Patch(typeof(FlareGunRoundItem).GetMethod("SpawnAndFire"),                prefix: H(nameof(P5FlareSpawnPrefix)));
            _harmony.Patch(typeof(vp_FPSShooter).GetMethod("Fire"),                prefix: H(nameof(P5FlareFirePrefix)),finalizer: H(nameof(P5FlareFireFinalizer)));
        }
        catch (Exception e) { LoggerInstance.Warning($"P5-FLAREGUN installation fail-open={e.GetType().Name}:{e.Message}"); }
    }
    private static void P5FlareFirePrefix(vp_FPSShooter __instance, out PhysicalHandGrabState __state)
    {
        __state = _p5FlareFireOwner; _p5FlareFireOwner = null;
        try
        {
            var c = Instance;
            if (c?._sessionStarted != true) return;
            foreach (var h in new[] {c._rightPhysicalGrab,c._leftPhysicalGrab})
                if (h.NativeEquippedItem?.m_GunItem?.m_GunType == GunType.FlareGun
                    && h.NativeVisualBound && !h.NativeReleasePending
                    && GameManager.GetPlayerManagerComponent()?.m_ItemInHands == h.NativeEquippedItem
                    && __instance?.m_Weapon?.m_GunItem == h.NativeEquippedItem.m_GunItem)
                { _p5FlareFireOwner=h; return; }
        }
        catch { _p5FlareFireOwner=null; }
    }
    private static Exception P5FlareFireFinalizer(Exception __exception, PhysicalHandGrabState __state)
    { _p5FlareFireOwner=__state; return __exception; }
    private static void P5FlareSpawnPrefix(GameObject __0, ref Vector3 __1, ref Quaternion __2)
    {
        try
        {
            var h=_p5FlareFireOwner; var c=Instance;
            var source=h?.NativeSourceProp; var visual=h?.NativeWeaponTransform;
            var emission=h?.NativeWeapon?.m_BulletEmissionPoint?.transform;
            var shooter=c?._vrComfortFpsCamera?.CurrentShooter;
            if (h==null || __0?.GetComponent<FlareGunRoundItem>()==null
                || source==null || visual==null || emission==null || shooter?.m_Camera==null
                || shooter.m_Weapon?.m_GunItem!=h.NativeEquippedItem?.m_GunItem) return;
            var muzzle=visual.TransformPoint(source.InverseTransformPoint(emission.position));
            var barrel=visual.rotation*Quaternion.Inverse(source.rotation)*emission.rotation;
            var rotation=barrel*(Quaternion.Inverse(shooter.m_Camera.transform.rotation)*__2);
            var controller=PlayerManager.GetPlayerController();
            if (controller==null) return;
            var p=PlayerManager.MaybeAdjustShotPositionForNearShot(controller.transform.InverseTransformPoint(muzzle),muzzle,rotation*Vector3.forward);
            if (!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)
                || !float.IsFinite(rotation.x)||!float.IsFinite(rotation.y)||!float.IsFinite(rotation.z)||!float.IsFinite(rotation.w)) return;
            __1=p; __2=rotation;
            ;
        }
        catch { /* Preserve untouched native spawn on an unknown basis. */ }
    }
}
