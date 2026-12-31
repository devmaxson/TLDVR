using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool _p5NoiseHooks;
    private bool _p5NoiseBridgeActive;
    private GearItem _p5NoiseBridgeWorld;
    private PhysicalHandGrabState _p5NoiseConsumedHand;

    private void CompleteP5ConsumedNoisemakerPresentation(PhysicalHandGrabState hand)
    {
        if (hand != _p5NoiseConsumedHand || hand == null || hand.NativeEquippedItem != null) return;
        // Native ProcessItemInHandDetonated owns burn injury, inventory removal
        // and destruction. A destroyed Unity Gear compares null, so the normal
        // live-owner synchronizer cannot clear its detached wrapper.
        _p5NoiseConsumedHand = null;
        ClearNativeVisualBinding(hand);
    }

    private static void P5NoiseDetonationPostfix(NoiseMakerItem __instance)
    {
        var core = Instance;
        try
        {
            var gear = __instance?.m_GearItem;
            if (core?._sessionStarted != true || gear == null || __instance.m_Thrown
                || __instance.m_State != NoiseMakerState.Detonate
                || GameManager.GetPlayerManagerComponent()?.m_ItemInHands != gear) return;
            var hand = core._rightPhysicalGrab.NativeEquippedItem == gear ? core._rightPhysicalGrab :
                core._leftPhysicalGrab.NativeEquippedItem == gear ? core._leftPhysicalGrab : null;
            if (hand?.NativeVisualBound != true || hand.NativeWeaponTransform == null
                || core._p5NoiseConsumedHand == hand) return;
            core._p5NoiseConsumedHand = hand;
            var effects = hand.NativeNoisePresentationEffects;
            var authored = __instance.m_Effects?.m_DetonateFX;
            if (effects?.m_DetonateFX == null || authored == null) return;
            var position = authored.transform.position;
            var rotation = authored.transform.rotation;
            // TLD's hidden world effects Update exits, and native BurnOut
            // destroys the Gear before the Cine Update can consume state3.
            // Complete only the missing authored in-hand presentation event.
            // One event-bound instance difference identifies the genuine clone;
            // no frame scan, replacement explosion, damage or burn clock.
            var before = Resources.FindObjectsOfTypeAll<ParticleSystem>()
                .Where(p => p != null).Select(p => p.GetInstanceID()).ToHashSet();
            effects.PlayDetonateInHand();
            var created = Resources.FindObjectsOfTypeAll<ParticleSystem>()
                .Where(p => p != null && !before.Contains(p.GetInstanceID())
                    && p.name == effects.m_DetonateFX.name + "(Clone)").ToArray();
            if (created.Length != 1) return; // Unknown authored identity fails open.
            var effect = created[0];
            effect.transform.SetPositionAndRotation(position,rotation);
            foreach (var t in effect.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = MotionHandsLayer;
            core.LoggerInstance.Msg($"P5-NOISE native-held-detonation-presentation hand={(hand.Right ? "right" : "left")} gear={SafeInstanceId(gear)} effect={SafeInstanceId(effect)} nativeClone=True");
        }
        catch (Exception e) { core?.LoggerInstance.Warning($"P5-NOISE held completion presentation fail-open={e.GetType().Name}:{e.Message}"); }
    }

    private static void InitializeP5ReleasedNoiseInteraction(GearItem gear)
    {
        // Genuine162 Fresh native Drop -> physical opposite-hand regrab:
        // seven real contacts,138.7mm span, all ordinary loose-Gear guards pass,
        // but native inventory interaction cache remains CanInteract=false.
        // TLD's selector would initialize IInteraction on entering this world
        // owner. Complete that exact native boundary, no permission override.
        if(gear?.m_NoiseMakerItem==null || gear.m_NoiseMakerItem.m_State!=NoiseMakerState.Fresh
            || gear.CanInteract || gear.NonInteractive || gear.m_InPlayerInventory
            || !gear.gameObject.activeInHierarchy || gear.IsInsideContainer()
            || gear.IsAttachedToPlacePoint() || gear.IsDummy()
            || gear.transform.IsChildOf(GameManager.GetPlayerObject().transform)) return;
#if !WINTERMUTE
        try{gear.InitializeInteraction();}catch{/* Unknown native owner keeps normal eligibility. */}
#endif
    }

    private static bool TryGetP5NoiseVisibleActivationCenter(GearItem gear, out Vector3 center)
    {
        center = default;
        if (gear?.m_NoiseMakerItem == null) return false;
        Mesh baked = null;
        try
        {
            var renderer = gear.GetComponentsInChildren<Renderer>(true)
                .SingleOrDefault(r => r != null && r.name == "MDL_noisemaker_geo");
            if (renderer == null) return false;
            var skin = GetMotionSkinnedRenderer(renderer);
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (skin?.sharedMesh != null)
            {
                if (skin.sharedMesh.vertexCount > 20000) return false;
                baked = new Mesh();
                skin.BakeMesh(baked, false);
                // Match CreateDetachedNativeWeaponVisual's actual vertex bounds,
                // not BakeMesh's retained declared/bind-pose bounds. The matched
                // control measured a 2.7cm center error with the latter.
                baked.RecalculateBounds();
                mesh = baked;
            }
            if (mesh == null || mesh.vertexCount == 0) return false;
            // Same baked visible body used by the detached clone. Shared bind-
            // pose bounds included a different center (measured ~7cm jump).
            // No FX bounds, gameplay writes, calibration or guessed translation.
            center = renderer.transform.TransformPoint(mesh.bounds.center);
            return float.IsFinite(center.x) && float.IsFinite(center.y) && float.IsFinite(center.z);
        }
        catch { return false; }
        finally { if (baked != null) UnityEngine.Object.Destroy(baked); }
    }

    private void CaptureP5NoiseCinematicMesh(PhysicalHandGrabState hand)
    {
        if (hand?.NativeEquippedItem?.m_NoiseMakerItem == null
            || hand.NativeDetachedWeaponRoot == null) return;
        var rig = GameManager.GetVpFPSCamera()?.transform.root;
        if (rig == null) return;
        // Bind-boundary lookup only. The installed cinematic is outside the
        // selected WorldView/FirstPersonWeapon slot. Its authored ignition
        // animation stays active; only the proved duplicate rigid mesh joins
        // the existing reversible renderer suppression contract. Never FX.
        foreach (var candidate in rig.GetComponentsInChildren<Transform>(true))
        {
            if (candidate == null || candidate.name != "FPH_NoiseMaker(Clone)") continue;
            // Qualified159 frame6135: this native Cine owner's Wick plays,
            // whereas the hidden Gear's World effects do not. Installed Update
            // uses ItemInHands when its serialized Gear is absent. Keep this
            // real owner/timing; do not start a second World particle system.
            var owners = candidate.GetComponentsInChildren<NoiseMakerEffects>(true)
                .Where(e => e != null && e.m_GearItem == null
                    && e.m_WickFXRoot != null && e.m_WickFX != null).ToArray();
            if (owners.Length == 1) hand.NativeNoisePresentationEffects = owners[0];
            foreach (var renderer in candidate.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || renderer.name != "MDL_noisemaker_geo"
                    || !HasRenderableMesh(renderer)
                    || hand.NativeOriginalWeaponRenderers.Contains(renderer)) continue;
                hand.NativeOriginalWeaponRendererStates.Add(new MotionRendererState(renderer));
                hand.NativeOriginalWeaponRenderers.Add(renderer);
            }
        }
    }

    private bool TryReleaseP5NoiseNative(GearItem gear, out GearItem world)
    {
        world=null;
        var n=gear?.m_NoiseMakerItem;
        var pm=GameManager.GetPlayerManagerComponent();
        var a=GameManager.GetPlayerAnimationComponent();
        if(n==null || n.m_State!=NoiseMakerState.WickLit || !n.m_CanThrow
            || !_p5StoneWorldCaptureInstalled || pm?.m_ItemInHands!=gear
            || pm.m_ThrownItem!=null || a==null
            || a.m_AnimationEvent_Generic_Throw_ReleaseItem!=null
            || !a.CanTransitionToState(PlayerAnimation.State.Throwing)) return false;
        var accepted=false;
        _p5NoiseBridgeWorld=null;_p5NoiseBridgeActive=true;
        try
        {
            // Native lit Toggle owns PM.Throw and its HandleOnThrown completion.
            n.Toggle();
            accepted=pm.m_ThrownItem==gear && a.m_AnimationEvent_Generic_Throw_ReleaseItem!=null;
            if(!accepted)return false;
            // Installed PrepareForThrow is the native m_Thrown setter. Run it
            // before the world copy, not a new VR collision or explosion rule.
            n.PrepareForThrow();
            ;
            a.OnAnimationEvent_Generic_Throw_ReleaseItem();
            world=_p5NoiseBridgeWorld;
            if(world?.m_NoiseMakerItem?.m_Thrown!=true)
                throw new InvalidOperationException("Native Noisemaker throw lacks thrown world owner.");
            ;return true;
        }
        catch(Exception e)
        {
            accepted|=pm.m_ThrownItem==gear || _p5NoiseBridgeWorld!=null;
            world=_p5NoiseBridgeWorld;
            LoggerInstance.Warning($"P5-NOISE bridge fault={e.GetType().Name}:{e.Message} accepted={accepted} noSecondDrop={accepted}");
            return accepted;
        }
        finally{_p5NoiseBridgeActive=false;_p5NoiseBridgeWorld=null;}
    }

    private void AttachP5NoiseEffects(PhysicalHandGrabState hand)
    {
        var gear=hand?.NativeEquippedItem;var n=gear?.m_NoiseMakerItem;
        var root=hand?.NativeDetachedWeaponRoot;
        if(n?.m_Effects==null || root==null)return;
        try
        {
            var fuseSource=n.m_Effects.m_FuseRenderer;
            if(fuseSource!=null && hand.NativeNoiseFuseRenderer==null)
            {
                var meshes=root.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r=>r.name.EndsWith("-"+fuseSource.name,StringComparison.Ordinal)).ToArray();
                if(meshes.Length==1){hand.NativeNoiseFuseRenderer=meshes[0];hand.NativeNoiseFuseBlock=new MaterialPropertyBlock();}
            }
            foreach(var effect in new[]{n.m_Effects.m_WickFX?.transform,n.m_Effects.m_DetonateFX?.transform})
            {
                if(effect==null || effect.IsChildOf(root.transform))continue;
                var p=gear.transform.InverseTransformPoint(effect.position);
                var q=Quaternion.Inverse(gear.transform.rotation)*effect.rotation;
                var s=DivideScale(effect.lossyScale,gear.transform.lossyScale);
                var state=new NativeEffectTransformState(effect);
                effect.SetParent(root.transform,false);effect.localPosition=p;effect.localRotation=q;effect.localScale=s;
                hand.NativeOriginalWeaponEffectTransformStates.Add(state);
            }
            // TLD hides these world FX for its FPS representation. The real native
            // particles now belong to the detached VR prop; native state/fuse and
            // NoiseMakerEffects still decide Play/Stop, not a fabricated effect.
            n.HideEffects(false);
            var nativeWick = hand.NativeNoisePresentationEffects?.m_WickFXRoot;
            var authoredWorldWick = n.m_Effects.m_WickFXRoot;
            if (nativeWick != null && authoredWorldWick != null
                && !nativeWick.IsChildOf(root.transform))
            {
                var state = new NativeEffectTransformState(nativeWick);
                var nativeScale = DivideScale(nativeWick.lossyScale,root.transform.lossyScale);
                nativeWick.SetParent(root.transform,false);
                nativeWick.localPosition = authoredWorldWick.localPosition;
                nativeWick.localRotation = authoredWorldWick.localRotation;
                nativeWick.localScale = nativeScale;
                hand.NativeOriginalWeaponEffectTransformStates.Add(state);
            }
        }
        catch(Exception e){LoggerInstance.Warning($"P5-NOISE effect binding fault={e.GetType().Name}:{e.Message}");}
    }
    private static void AlignP5NoiseWick(PhysicalHandGrabState hand)
    {
        var gear = hand?.NativeEquippedItem;
        var noise = gear?.m_NoiseMakerItem;
        var effects = noise?.m_Effects;
        var root = hand?.NativeDetachedWeaponRoot;
        var wick = effects?.m_WickFXRoot;
        if (noise == null || noise.m_State != NoiseMakerState.WickLit
            || root == null || wick == null || !wick.IsChildOf(root.transform)) return;
        // Installed NoiseMakerEffects.Update (2.55 RVA 7B0153..7B0165) uses
        // 1-normalized native wick time and the authored joint chain. The
        // physical-world control proves the detached effect otherwise retains
        // its prefab offset (-.354m), outside the actual ~.2m visible body.
        // Translate that native authored point into this generation's baked
        // world-visual basis. No offset, new particle, clock or ignition state.
        var authored = effects.GetInterpolatedPointAlongWick(
            1f - noise.GetNormalizedWickTimeLeft());
        wick.localPosition = effects.transform.InverseTransformPoint(authored);
        // The substantial native Update still owns Play/Stop, fuse time and
        // source animation. Only rebase its proved active emitter after its
        // source-space position writer, to the same real Gear Wick point.
        var nativeWick = hand.NativeNoisePresentationEffects?.m_WickFXRoot;
        if (nativeWick != null && nativeWick.IsChildOf(root.transform))
            nativeWick.localPosition = wick.localPosition;
        // Installed native Update RVA7AFA90 exits for its hidden World Gear.
        // WickLit branch7B0093 uses1-normalized wick time and authored strength1,
        // then calls UpdateFuseBurnEffect at7B004F. Detached renderer was proved
        // BurnPosition/Strength=0 while that native Cine branch was nonzero.
        // Run the exact World-mesh authored burn writer and copy its real block
        // to this generation's paired baked mesh, not a custom shader/material.
        var fuse=hand.NativeNoiseFuseRenderer;
        var block=hand.NativeNoiseFuseBlock;
        if(fuse!=null && block!=null && effects.m_FuseRenderer!=null)
        {
            effects.UpdateFuseBurnEffect(1f-noise.GetNormalizedWickTimeLeft(),1f);
            effects.m_FuseRenderer.GetPropertyBlock(block);
            fuse.SetPropertyBlock(block);
        }
    }

    private static void P5NoiseHidePrefix(NoiseMakerItem __instance,ref bool __0)
    {
        try {
            var core=Instance;if(core==null)return;
            var gear=__instance?.m_GearItem;
            var hand=core._rightPhysicalGrab.NativeEquippedItem==gear?core._rightPhysicalGrab:
                core._leftPhysicalGrab.NativeEquippedItem==gear?core._leftPhysicalGrab:null;
            if(hand?.NativeVisualBound==true)__0=false;
        } catch { /* Optional native presentation guard must not interrupt input. */ }
    }

    private void InstallP5NoisemakerHooks(Assembly assembly)
{ if(_p5NoiseHooks || assembly==null || _harmony==null)return; _p5NoiseHooks=true;
                try{_harmony.Patch(typeof(NoiseMakerItem).GetMethod("HideEffects"),prefix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5NoiseHidePrefix),BindingFlags.Static|BindingFlags.NonPublic)));}
                catch(Exception e){LoggerInstance.Warning($"P5 native Noisemaker effects guard unavailable={e.GetType().Name}:{e.Message}");}
                try{_harmony.Patch(typeof(NoiseMakerItem).GetMethod("PerformDetonation"),postfix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5NoiseDetonationPostfix),BindingFlags.Static|BindingFlags.NonPublic)));}
                catch(Exception e){LoggerInstance.Warning($"P5 native Noisemaker effects guard unavailable={e.GetType().Name}:{e.Message}");} }}
