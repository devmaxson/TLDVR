using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool _p5StoneHooksInstalled;
    private bool _p5StoneWorldCaptureInstalled,_p5StoneBridgeActive;
    private GearItem _p5StoneBridgeWorld;

    // Only a committed, moving physical release uses native throw semantics.
    // Stow/cleanup and the protected grace/catch path do not enter here.
    // Return true once native ownership has accepted the transaction, even if
    // a later step faults: never create a second world owner through Drop.
    private bool TryReleaseP5StoneNative(GearItem gear, out GearItem world)
    {
        world = null;
        var stone = gear?.m_StoneItem;
        var pm = GameManager.GetPlayerManagerComponent();
        var animation = GameManager.GetPlayerAnimationComponent();
        if (stone == null || !stone.m_CanThrow || !_p5StoneWorldCaptureInstalled
            || pm == null || pm.m_ItemInHands != gear || pm.m_ThrownItem != null
            || animation == null || animation.m_AnimationEvent_Generic_Throw_ReleaseItem != null
            || animation.m_AnimationEvent_Generic_HiddenComplete != null
            || !animation.CanTransitionToState(PlayerAnimation.State.Throwing))
            return false;
        var accepted = false;
        _p5StoneBridgeWorld = null;
        _p5StoneBridgeActive = true;
        try
        {
            // TLD installs its real release and completion callbacks here.
            stone.Throw();
            accepted = pm.m_ThrownItem == gear
                && animation.m_AnimationEvent_Generic_Throw_ReleaseItem != null;
            if (!accepted) return false;
            // Installed Trigger_Generic_Throw (DC98A1) assigns the Stone-owned
            // completion to HiddenComplete. Stone.OnThrowComplete (872F60..3216)
            // only selects/equips the next inventory Stone; native Hidden state
            // cleanup belongs to its caller. Physical VR throws leave this hand
            // empty instead. Scope is this positively accepted throw, not normal
            // inventory equips, other throws, animation states or release physics.
            animation.m_AnimationEvent_Generic_HiddenComplete = null;
            // The real VR Grip edge, after the existing release grace, replaces
            // the flat animation's release timing, not the native transaction.
            // This native callback clears itself; a later authored event cannot
            // release the inventory item a second time.
            animation.OnAnimationEvent_Generic_Throw_ReleaseItem();
            world = _p5StoneBridgeWorld;
            if (world?.m_StoneItem?.IsThrown() != true)
                throw new InvalidOperationException("Native Stone throw accepted without a thrown world owner.");
            ;
            return true;
        }
        catch (Exception e)
        {
            // Do not swallow evidence or retry a partially consumed native item.
            accepted |= pm.m_ThrownItem == gear || _p5StoneBridgeWorld != null;
            world = _p5StoneBridgeWorld;
            LoggerInstance.Warning($"P5-STONE bridge fault={e.GetType().Name}:{e.Message} accepted={accepted} world={DescribeP5Object(world)} noSecondDrop={accepted}");
            return accepted;
        }
        finally { _p5StoneBridgeActive = false; _p5StoneBridgeWorld = null; }
    }

    private void InstallP5StoneHooks(Assembly assembly)
{ if (_p5StoneHooksInstalled || assembly == null || _harmony == null) return; _p5StoneHooksInstalled=true;
                try { var target=typeof(Il2Cpp.PlayerManager).GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Single(m=>m.Name=="ReleaseFromHands" && m.GetParameters().Length==1);
                    _harmony.Patch(target,postfix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5StoneWorldCreated),BindingFlags.Static|BindingFlags.NonPublic))); _p5StoneWorldCaptureInstalled=true; }
                catch(Exception e){LoggerInstance.Warning($"P5 native world capture unavailable={e.GetType().Name}:{e.Message}");} }    private static void P5StoneWorldCreated(GameObject __result) { try { var g=__result?.GetComponent<GearItem>(); var c=Instance;
                if(g?.m_NoiseMakerItem!=null && c?._p5NoiseBridgeActive==true)c._p5NoiseBridgeWorld=g;
                if(g?.m_StoneItem!=null && c?._p5StoneBridgeActive==true)c._p5StoneBridgeWorld=g;
                }catch(Exception e){Instance?.LoggerInstance.Warning($"P5 world capture fault={e.GetType().Name}:{e.Message}");} }}
