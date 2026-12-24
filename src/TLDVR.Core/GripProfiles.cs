using UnityEngine;

namespace TLDVR.Core;

internal enum GripProfileKind
{
    Generic,
    Knife,
    Hatchet,
    Flashlight,
    SprayCan,
    Bow,
    Revolver,
    Lantern,
    Hammer,
    Hacksaw,
    Prybar,
    Flare,
    Rifle,
    DirectTool
}

/// <summary>
/// Final, data-driven attachment contract for one TLD item family.  Gameplay
/// code only consumes these semantic values; it never accumulates name-specific
/// Euler fixes in the grab/release paths.
/// </summary>
internal sealed class GripProfile
{
    public GripProfileKind Kind { get; init; }
    public string Key { get; init; } = "generic";
    public string[] GearNames { get; init; } = Array.Empty<string>();
    public bool CanonicalWorldGrip { get; init; }
    public bool ReverseResolvedLongAxis { get; init; }
    public bool ReverseResolvedFunctionalForward { get; init; }
    public float GripFromRear { get; init; } = 0.48f;
    public float ForwardPitchDegrees { get; init; }
    public float RollAroundGripDegrees { get; init; }
    public float RightPalmForward { get; init; } = 0.018f;
    public float LeftPalmForward { get; init; } = 0.06f;
    public float RightPalmUp { get; init; }
    public float LeftPalmUp { get; init; }
    public float RightPalmRight { get; init; }
    public float LeftPalmRight { get; init; }
    public bool FixedControllerRotation { get; init; }
    public Quaternion RightControllerRotation { get; init; } = Quaternion.identity;
    public Quaternion LeftControllerRotation { get; init; } = Quaternion.identity;
    public float MaximumHandClosure { get; init; } = 0.62f;
    public bool RecenterNativeVisual { get; init; }
    public bool PreservePhysicalPoseOnNativeActivation { get; init; }
    public Vector3 RightNativePosition { get; init; }
    public Vector3 LeftNativePosition { get; init; }
    public float NativeForwardPitchDegrees { get; init; }
    public float NativeHandForwardPitchDegrees { get; init; }
    public float NativeHandRotationResponse { get; init; }
    public float NativeActivationYawDegrees { get; init; }
    public float NativeNormalGripDegrees { get; init; }
    public float NativeAlternateGripDegrees { get; init; }
    public Vector3 NativeAlternateGripAxis { get; init; } = Vector3.right;
    public float NativeAlternateGripResponse { get; init; }
    public float NativeAlternateHandForwardPitchDegrees { get; init; }
    public Vector3 RightNativeControllerPosition { get; init; }
    public Vector3 LeftNativeControllerPosition { get; init; }
    public bool HasNativeAlternateControllerPosition { get; init; }
    public Vector3 RightNativeAlternateControllerPosition { get; init; }
    public Vector3 LeftNativeAlternateControllerPosition { get; init; }
    public float NativeWorldVerticalOffset { get; init; }
    public Quaternion RightNativeDropRotationCorrection { get; init; } = Quaternion.identity;
    public Quaternion LeftNativeDropRotationCorrection { get; init; } = Quaternion.identity;
    public bool NormalizeNativeVisualToWorldSize { get; init; }
    public int NativeVisualUniformScaleAxis { get; init; } = -1;
    public bool NormalizeNativeVisualNonUniform { get; init; }
    public bool NormalizeNativeVisualByVolume { get; init; }
    public bool NormalizeNativeVisualByBodyLength { get; init; }
    public bool UseWorldVisualForNative { get; init; }
    public bool MirrorNativeVisualForLeftHand { get; init; }
    public bool KeepNativeVisualWorldUpright { get; init; }
    public float NativeRotationSmoothingResponse { get; init; }
    // Tester-authored controller-local fine calibration. Keeping this separate
    // from the semantic grip anchor allows genuinely independent left/right
    // corrections despite TLD's asymmetric authored hand and prop bases.
    public Vector3 RightGripCalibrationPosition { get; init; }
    public Vector3 LeftGripCalibrationPosition { get; init; }
    public Vector3 RightGripCalibrationEuler { get; init; }
    public Vector3 LeftGripCalibrationEuler { get; init; }
    public bool HasAlternateGripCalibration { get; init; }
    public Vector3 RightAlternateGripCalibrationPosition { get; init; }
    public Vector3 LeftAlternateGripCalibrationPosition { get; init; }
    public Vector3 RightAlternateGripCalibrationEuler { get; init; }
    public Vector3 LeftAlternateGripCalibrationEuler { get; init; }
    // A deliberately per-profile world scale.  Most TLD props remain untouched;
    // this exists for the rare prefab whose dropped mesh is visibly larger than
    // its approved held representation.
    public float WorldVisualScale { get; init; } = 1f;
    public float WorldVisualHorizontalScale { get; init; } = 1f;
    public float ReleasedLinearDragOverride { get; init; } = -1f;
    public Vector3 RightHandPoseEuler { get; init; }
    public Vector3 LeftHandPoseEuler { get; init; }
    public float HandClosureAdjustment { get; init; }

    public bool Matches(string itemName)
    {
        return GearNames.Contains(itemName, StringComparer.OrdinalIgnoreCase);
    }

    public Vector3 NativePosition(bool right) => right
        ? RightNativePosition
        : LeftNativePosition;

    public Vector3 NativeControllerPosition(bool right, float alternateBlend = 0f)
    {
        var normal = right
            ? RightNativeControllerPosition
            : LeftNativeControllerPosition;
        if (!HasNativeAlternateControllerPosition)
        {
            return normal;
        }
        var alternate = right
            ? RightNativeAlternateControllerPosition
            : LeftNativeAlternateControllerPosition;
        return Vector3.Lerp(normal, alternate, Mathf.Clamp01(alternateBlend));
    }

    public Quaternion NativeDropRotationCorrection(bool right) => right
        ? RightNativeDropRotationCorrection
        : LeftNativeDropRotationCorrection;

    public Vector3 GripCalibrationPosition(bool right, float alternateBlend = 0f)
    {
        var normal = right
            ? RightGripCalibrationPosition
            : LeftGripCalibrationPosition;
        if (!HasAlternateGripCalibration)
        {
            return normal;
        }
        var alternate = right
            ? RightAlternateGripCalibrationPosition
            : LeftAlternateGripCalibrationPosition;
        return Vector3.Lerp(normal, alternate, Mathf.Clamp01(alternateBlend));
    }

    public Quaternion GripCalibrationRotation(bool right, float alternateBlend = 0f)
    {
        var normalEuler = right
            ? RightGripCalibrationEuler
            : LeftGripCalibrationEuler;
        var normal = Quaternion.Euler(normalEuler);
        if (!HasAlternateGripCalibration)
        {
            return normal;
        }
        var alternateEuler = right
            ? RightAlternateGripCalibrationEuler
            : LeftAlternateGripCalibrationEuler;
        return Quaternion.Slerp(
            normal,
            Quaternion.Euler(alternateEuler),
            Mathf.Clamp01(alternateBlend));
    }

    public Vector3 PalmPosition(bool right) => new(
        right ? RightPalmRight : LeftPalmRight,
        right ? RightPalmUp : LeftPalmUp,
        right ? RightPalmForward : LeftPalmForward);

    public Quaternion ControllerRotation(bool right) => right
        ? RightControllerRotation
        : LeftControllerRotation;

    public Quaternion HandPoseRotation(bool right) => Quaternion.Euler(
        right ? RightHandPoseEuler : LeftHandPoseEuler);
}

internal static class GripProfiles
{
    private static readonly GripProfile Generic = new()
    {
        Kind = GripProfileKind.Generic,
        Key = "generic"
    };

    private static readonly GripProfile DirectTool = new()
    {
        Kind = GripProfileKind.DirectTool,
        Key = "direct-tool",
        CanonicalWorldGrip = true,
        GripFromRear = 0.58f,
        ForwardPitchDegrees = 29f
    };

    private static readonly GripProfile[] Profiles =
    {
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "generic",
            GearNames = new[] { "GEAR_Stone" },
            NormalizeNativeVisualToWorldSize = true,
            NormalizeNativeVisualByVolume = true,
            // Fit the compact original solid at the bent thumb and index pads.
            // The original detached prop frames differ between the two hands.
            RightNativePosition = new Vector3(-.042f, .020f, .050f),
            LeftNativePosition = new Vector3(.024f, .036f, .032f),
            MaximumHandClosure = .32f
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            // Preserve the existing generic:GEAR_Torch calibration keys.
            Key = "generic",
            GearNames = new[] { "GEAR_Torch" },
            ReleasedLinearDragOverride = 0f,
            // Actual native solid body length, not FPS/world axis labels.
            NormalizeNativeVisualToWorldSize = true,
            NormalizeNativeVisualByBodyLength = true
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "noisemaker",
            GearNames = new[] { "GEAR_NoiseMaker" },
            // HUMAN184 and matching194 stereo: copying the floor quaternion
            // left the body world-aligned in both hands. Use the real fuse end
            // as semantic grip-up; keep native activation pose continuity.
            CanonicalWorldGrip = true,
            // Installed FPH_NoiseMaker selects an inactive Cine prop and supplies
            // no renderable VR mesh. Reuse the coherent native Gear geometry,
            // not the unrelated cinematic skeleton. The measured cylindrical
            // body supplies the can grip, preserving the original world size.
             UseWorldVisualForNative = true,
             RecenterNativeVisual = true,
             // HUMAN143 + genuine native-scatter control: the first Trigger
             // replaces a physical World hold with native equip. The same mesh
             // must retain its visible pose, not switch to Generic native axes.
             PreservePhysicalPoseOnNativeActivation = true
        },
        new()
        {
            Kind = GripProfileKind.Knife,
            Key = "knife",
            GearNames = new[] { "GEAR_CougarClawKnife", "GEAR_Knife", "GEAR_KnifeImprovised", "GEAR_SurvivalKnife" },
            CanonicalWorldGrip = true,
            // The sampled TLD knife mesh resolves its broad blade as the rear end.
            // Semantically the blade is the functional/front end and the handle is
            // the attachment end, independent of how the dropped prefab is rotated.
            ReverseResolvedLongAxis = true,
            GripFromRear = 0.90f,
            ForwardPitchDegrees = 29f,
            // The geometry resolver already identifies blade and handle. The old
            // extra half-turn put the cutting face on the wrong side while leaving
            // the now-correct inclination untouched.
            RollAroundGripDegrees = 0f,
            // This is the controller-local pose the user validated before the
            // geometry resolver later flipped the same knife. Keep it invariant
            // across floor orientation, hand-off and scene reloads.
            FixedControllerRotation = true,
            RightControllerRotation = Quaternion.Euler(306f, 172f, 90f),
            LeftControllerRotation = Quaternion.Euler(306f, 172f, 90f),
            RightPalmForward = 0.003f,
            LeftPalmForward = 0.003f,
            RightPalmUp = -0.026f,
            LeftPalmUp = -0.026f
        },
        new()
        {
            Kind = GripProfileKind.Hatchet,
            Key = "hatchet",
            GearNames = new[] { "GEAR_Hatchet", "GEAR_HatchetImprovised" },
            CanonicalWorldGrip = true,
            GripFromRear = 0.72f,
            ForwardPitchDegrees = 29f,
            RollAroundGripDegrees = 0f,
            FixedControllerRotation = true,
            // Start from the previously correct inclination, then apply the full
            // local-X half turn requested for the hatchet cutting face. This is not
            // the erroneous +90-degree handle-axis roll from v0.37.5.
            RightControllerRotation = Quaternion.Euler(306f, 172f, 90f)
                * Quaternion.AngleAxis(180f, Vector3.right),
            LeftControllerRotation = Quaternion.Euler(306f, 172f, 90f)
                * Quaternion.AngleAxis(180f, Vector3.right),
            RightPalmForward = 0.022f,
            LeftPalmForward = 0.022f,
            RightPalmUp = -0.045f,
            LeftPalmUp = -0.045f,
            RightGripCalibrationPosition = new Vector3(0f, -0.045f, -0.040f),
            LeftGripCalibrationPosition = new Vector3(0f, -0.045f, -0.040f),
            RightGripCalibrationEuler = new Vector3(-6f, -6f, 0f),
            LeftGripCalibrationEuler = new Vector3(-6f, 6f, 0f)
        },
        new()
        {
            Kind = GripProfileKind.Hammer,
            Key = "heavy-hammer",
            GearNames = new[] { "GEAR_Hammer" },
            CanonicalWorldGrip = true,
            GripFromRear = 0.64f,
            ForwardPitchDegrees = 29f,
            // The generic tool profile placed the hammer roughly ten centimetres
            // above and to the outside of the right palm. Keep its geometry-derived
            // handle axis, but move the actual grip point into the hand.
            RightPalmForward = 0f,
            LeftPalmForward = 0.04f,
            RightPalmUp = -0.25f,
            LeftPalmUp = -0.25f,
            RightPalmRight = 0.04f,
            LeftPalmRight = 0.04f,
            MaximumHandClosure = 0.58f
        },
        new()
        {
            Kind = GripProfileKind.Hacksaw,
            Key = "hacksaw",
            GearNames = new[] { "GEAR_Hacksaw" },
            CanonicalWorldGrip = true,
            GripFromRear = 0.50f,
            ForwardPitchDegrees = 29f,
            // The authored root is far above the grip collider. Resolve the handle
            // semantically, then lower it without inheriting the floor orientation.
            RightPalmForward = -0.082f,
            LeftPalmForward = -0.04f,
            RightPalmUp = -0.42f,
            LeftPalmUp = -0.42f,
            MaximumHandClosure = 0.55f
        },
        new()
        {
            Kind = GripProfileKind.Prybar,
            Key = "prybar",
            GearNames = new[] { "GEAR_Prybar" },
            CanonicalWorldGrip = true,
            GripFromRear = 0.70f,
            ForwardPitchDegrees = 29f,
            RightPalmForward = 0.005f,
            LeftPalmForward = 0.045f,
            RightPalmUp = -0.025f,
            LeftPalmUp = -0.025f,
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Flashlight,
            Key = "flashlight",
            GearNames = new[] { "GEAR_Flashlight", "GEAR_Flashlight_LongLasting" },
            CanonicalWorldGrip = true,
            GripFromRear = 0.18f,
            ForwardPitchDegrees = 29f,
            LeftPalmForward = 0.020f,
            RecenterNativeVisual = true,
            PreservePhysicalPoseOnNativeActivation = true,
            RightNativePosition = new Vector3(0f, 0f, 0.025f),
            LeftNativePosition = new Vector3(0f, 0f, 0.06f),
            NativeForwardPitchDegrees = 29f,
            // The authored first-person flashlight basis is yaw-reversed relative
            // to its world mesh. PreservePhysicalPose maps centres correctly; this
            // semantic half-turn keeps the lamp pointing where it pointed pre-Trigger.
            NativeActivationYawDegrees = 180f,
            // In its normal grip the hand follows the forward-pointing flashlight
            // instead of forcing the player to bend the real wrist down. Trigger
            // turns the lamp end-for-end into the alternate over-shoulder grip; the
            // hand then returns to the controller's original authored alignment.
            // Keep most of the ergonomic forward hold without forcing the visual
            // wrist through a full 90-degree snap as soon as Grip is pressed.
            NativeHandForwardPitchDegrees = 62f,
            NativeHandRotationResponse = 8f,
            // The prop keeps its approved forward-pointing endpoint while the hand
            // uses the softer 62-degree comfort pose above. The remaining angle is
            // an intentional in-palm grip offset, not another wrist snap.
            // AlternateGripDegrees is absolute, so the approved over-shoulder pose
            // remains at 180 degrees instead of becoming 270.
            NativeNormalGripDegrees = 90f,
            NativeAlternateGripDegrees = 180f,
            NativeAlternateGripAxis = Vector3.right,
            NativeAlternateGripResponse = 12f,
            NativeAlternateHandForwardPitchDegrees = 0f,
            // Lower only the prop. The tracked hand must remain exactly on the
            // controller in both flashlight orientations.
            RightNativeControllerPosition = new Vector3(0f, -0.06f, 0f),
            LeftNativeControllerPosition = new Vector3(0f, -0.06f, 0f),
            HasNativeAlternateControllerPosition = true,
            RightNativeAlternateControllerPosition = new Vector3(0f, -0.06f, -0.02f),
            LeftNativeAlternateControllerPosition = new Vector3(0f, -0.06f, -0.02f),
            // The detached first-person basis is end-for-end reversed relative to
            // the world flashlight. Correct that only for the released world prop;
            // the validated held pose and TLD-owned light effects remain untouched.
            RightNativeDropRotationCorrection = Quaternion.AngleAxis(180f, Vector3.right),
            LeftNativeDropRotationCorrection = Quaternion.AngleAxis(180f, Vector3.right),
            // Two independently approved tester states.  These interpolate with
            // the existing smooth 180-degree grip transition instead of one state
            // overwriting the other in the calibration dictionary.
            RightGripCalibrationPosition = new Vector3(0.010f, -0.005f, -0.030f),
            LeftGripCalibrationPosition = new Vector3(0.005f, 0.005f, -0.030f),
            RightGripCalibrationEuler = new Vector3(6f, -2f, 0f),
            LeftGripCalibrationEuler = new Vector3(6f, 0f, 0f),
            HasAlternateGripCalibration = true,
            RightAlternateGripCalibrationPosition = new Vector3(0.010f, 0.050f, -0.015f),
            LeftAlternateGripCalibrationPosition = new Vector3(0f, 0.050f, -0.015f),
            RightAlternateGripCalibrationEuler = new Vector3(6f, 4f, 0f),
            LeftAlternateGripCalibrationEuler = new Vector3(6f, -10f, 0f),
            // Earlier diagnostics measured the loose prop at about 10% larger on
            // its long axis than the held mesh.  Normalize only this item family.
            WorldVisualScale = 0.91f,
            MaximumHandClosure = 0.52f
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "signal-round",
            GearNames = new[] { "GEAR_FlareGunAmmoSingle" },
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "flare-gun",
            GearNames = new[] { "GEAR_FlareGun" },
            // Positively identified GunType/source geometry, not handheld flare.
            // Use the authored primary trigger anchor. No flare:* calibration,
            // handheld flare pitch or palm displacement applies to this gun.
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Flare,
            Key = "flare",
            GearNames = new[] { "GEAR_FlareA", "GEAR_BlueFlare" },
            CanonicalWorldGrip = true,
            GripFromRear = 0.78f,
            ForwardPitchDegrees = 29f,
            RightNativePosition = new Vector3(0f, 0f, 0.02f),
            LeftNativePosition = new Vector3(0f, 0f, 0.055f),
            // Controller-local displacement remains rigid while the wrist rolls.
            // The old world-Y offset was the last copy of the bow/flashlight-style
            // wobble bug and made the flare slide through the palm.
            RightNativeControllerPosition = new Vector3(0f, -0.035f, 0f),
            LeftNativeControllerPosition = new Vector3(0f, -0.035f, 0f),
            NativeForwardPitchDegrees = 29f,
            // Final right-hand calibration from the latest test, mirrored into
            // the left controller's semantic frame rather than copied verbatim.
            RightGripCalibrationPosition = new Vector3(0.005f, -0.015f, -0.050f),
            LeftGripCalibrationPosition = new Vector3(-0.005f, -0.015f, -0.050f),
            RightGripCalibrationEuler = new Vector3(0f, 0f, -2f),
            LeftGripCalibrationEuler = new Vector3(0f, 0f, 2f),
            ReleasedLinearDragOverride = 0f,
            MaximumHandClosure = 0.50f
        },
        new()
        {
            Kind = GripProfileKind.SprayCan,
            Key = "spray-can",
            GearNames = new[] { "GEAR_SprayPaintCan", "GEAR_SprayPaintCanGlyphA" },
            CanonicalWorldGrip = true,
            ReverseResolvedLongAxis = true,
            GripFromRear = 0f,
            ForwardPitchDegrees = 29f,
            RecenterNativeVisual = true,
            PreservePhysicalPoseOnNativeActivation = true,
            FixedControllerRotation = true,
            // The cylinder bounds cannot identify the radial nozzle direction.
            // Pin the world grip to the tester-validated orientation instead of
            // inheriting whichever roll the can had on the ground.
            RightControllerRotation = Quaternion.Euler(0f, 82f, 54f),
            LeftControllerRotation = Quaternion.Euler(0f, 82f, 54f),
            LeftPalmForward = 0.038f,
            RightNativePosition = new Vector3(0f, -0.11f, 0.025f),
            LeftNativePosition = new Vector3(0f, -0.11f, 0.075f),
            NativeForwardPitchDegrees = 29f,
            // The active spray mesh's nozzle points to the controller's right.
            // Turn it around the upright can axis; rolling around local X tipped
            // the entire can sideways in v0.37.8.
            NativeActivationYawDegrees = -90f,
            MaximumHandClosure = 0.20f
        },
        new()
        {
            Kind = GripProfileKind.Bow,
            Key = "bow",
            GearNames = new[] { "GEAR_Bow", "GEAR_Bow_Bushcraft", "GEAR_Bow_Manufactured", "GEAR_Bow_Woodwrights" },
            // When TLD's single first-person slot belongs to the other hand, keep
            // the real world bow locked by its central handle instead of preserving
            // whichever contact angle it happened to have on the floor.
            CanonicalWorldGrip = true,
            GripFromRear = 0f,
            ForwardPitchDegrees = 34f,
            RightPalmForward = 0.08f,
            LeftPalmForward = 0.115f,
            RightPalmUp = -0.055f,
            LeftPalmUp = -0.055f,
            RightNativePosition = new Vector3(0f, -0.055f, 0.08f),
            LeftNativePosition = new Vector3(0f, -0.055f, 0.115f),
            // Perceptual corrections belong to controller space. Applying them in
            // the already-pitched item basis made the requested down/forward move
            // appear unchanged in the headset.
            // Keep every bow translation in controller space. The old separate
            // world-Y correction changed relative to the palm as the wrist rolled,
            // making the long bow appear to rotate farther than the hand.
            RightNativeControllerPosition = new Vector3(-0.005f, -0.05f, -0.02f),
            LeftNativeControllerPosition = new Vector3(0.005f, -0.05f, -0.02f),
            // The left-hand result was the explicitly approved reference. Reflect
            // its lateral tilt into the right semantic controller frame rather
            // than preserving tiny independently eye-tuned differences.
            RightGripCalibrationPosition = new Vector3(0f, 0.015f, -0.010f),
            LeftGripCalibrationPosition = new Vector3(0f, 0.015f, -0.010f),
            RightGripCalibrationEuler = new Vector3(0f, 0f, 4f),
            LeftGripCalibrationEuler = new Vector3(0f, 0f, -4f),
            RightNativeDropRotationCorrection = Quaternion.AngleAxis(180f, Vector3.right),
            LeftNativeDropRotationCorrection = Quaternion.AngleAxis(180f, Vector3.right),
            NativeForwardPitchDegrees = 34f,
            // Do not phase-shift a long prop away from the tracked controller.
            // Filtering only the bow's rotation while its position stayed live
            // created the visible rubber/wobble motion at both tips.
            NativeRotationSmoothingResponse = 0f,
            MaximumHandClosure = 0.54f
        },
        // A genuine empty case is ordinary physical Gear. Its name must not
        // select the firearm's fine correction or shared F8 calibration key.
        // Preserve the established closure and native meshes; Rifle parity
        // below follows its separately measured original FPH representation.
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "revolver-spent-casing",
            GearNames = new[] { "GEAR_RevolverAmmoCasing" },
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "rifle-spent-casing",
            GearNames = new[] { "GEAR_RifleAmmoCasing" },
            // Ten actual both-side/model cases: native world119.505mm versus
            // unchanged FPH shell85.099mm on each mesh intrinsic long axis.
            // Preserve original case proportions; no gun or live-round resize.
            WorldVisualScale = 0.71209952f,
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "revolver-ammunition",
            GearNames = new[] { "GEAR_RevolverAmmoSingle" },
            // A cartridge must not inherit the gun's8-degree/20mm grip correction
            // or its shared F8 firearm key. Existing gun calibration is untouched.
            MaximumHandClosure = .56f
        },
        new()
        {
            Kind = GripProfileKind.Revolver,
            Key = "revolver",
            GearNames = new[] { "GEAR_Revolver", "GEAR_RevolverFancy", "GEAR_RevolverGreen", "GEAR_RevolverStubNosed" },
            RightNativePosition = Vector3.zero,
            LeftNativePosition = new Vector3(0f, 0f, 0.075f),
            NativeForwardPitchDegrees = 29f,
            RightGripCalibrationPosition = new Vector3(0f, 0f, 0.020f),
            LeftGripCalibrationPosition = new Vector3(0f, 0f, 0.020f),
            RightGripCalibrationEuler = new Vector3(8f, 0f, 0f),
            LeftGripCalibrationEuler = new Vector3(8f, 0f, 0f),
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Generic,
            Key = "rifle-ammunition",
            GearNames = new[] { "GEAR_RifleAmmoSingle" },
            // HUMAN256 native world round is188mm; the installed receiver round
            // on the unchanged accepted Rifle is94mm. Use the existing specific
            // world/held parity contract, not a weapon scale or prefab mutation.
            WorldVisualScale = 0.5f,
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Rifle,
            Key = "rifle",
            GearNames = new[] { "GEAR_Rifle", "GEAR_Rifle_Barbs", "GEAR_Rifle_Curators", "GEAR_Rifle_Trader", "GEAR_Rifle_Vaughns" },
            // The detached barrel now measures 1.18 m after the rig conversion.
            // Live 5030A3A1 applied the old loose prop's 1.51 m again to the arms.
            WorldVisualScale = 1.18f/1.514f,
            NativeForwardPitchDegrees = 7f,
            MaximumHandClosure = 0.56f
        },
        new()
        {
            Kind = GripProfileKind.Lantern,
            Key = "storm-lantern",
            GearNames = new[] { "GEAR_KeroseneLampB", "GEAR_KeroseneLamp_Spelunkers" },
            // Meet the two authored TLD representations in the middle: the loose
            // lantern was perceptually a little too large while the equipped prop
            // was a little too small. World normalization happens first, then the
            // detached equipped mesh is matched to this exact resulting size.
            WorldVisualScale = 0.975f,
            // The loose prefab is still perceptually wider than the approved held
            // representation. Narrow only its two horizontal axes by about 1 cm;
            // height and the already approved held lantern remain unchanged.
            WorldVisualHorizontalScale = 0.95f,
            NormalizeNativeVisualToWorldSize = true,
            // The duplicate equipped glass renderer is filtered before measuring,
            // so volume is now stable. Height-only matching left the hand lantern
            // visibly too narrow/small even though both heights were equal. A single
            // uniform volume factor enlarges the held model while retaining its
            // authored proportions and matches the slightly reduced world model
            // perceptually rather than on just one axis.
            NormalizeNativeVisualByVolume = true,
            // Use the actual equipped first-person lantern state.
            UseWorldVisualForNative = false,
            // The equipped model is authored around TLD's hand prop point, so its
            // top handle is already the attachment point. Never rotate or displace
            // the tracked hand to compensate for the old dropped-world-model pivot.
            // A lantern suspended from its top handle stays upright under gravity;
            // it must not inherit the controller's 90-degree palm rotation.
            KeepNativeVisualWorldUpright = true,
            // The loose lantern can be approached from either of its two broad
            // sides. Preserve that binary side choice when it enters the hand;
            // do not copy arbitrary floor roll/pitch into the equipped prop.
            NativeNormalGripDegrees = 0f,
            NativeAlternateGripDegrees = 180f,
            NativeAlternateGripAxis = Vector3.up,
            NativeAlternateGripResponse = 0f,
            // The detached equipped lantern is already at the visually correct
            // upright pose. Releasing it from that exact pose must not add the old
            // world-model 180-degree correction; that was the visible flip reported
            // for both hands after an otherwise-correct pickup.
            RightNativeDropRotationCorrection = Quaternion.identity,
            LeftNativeDropRotationCorrection = Quaternion.identity,
            MaximumHandClosure = 0.46f
        }
    };

    public static GripProfile Resolve(string itemName, bool directToolFallback = false)
    {
        itemName ??= string.Empty;
        const string cloneSuffix = "(Clone)";
        if (itemName.EndsWith(cloneSuffix, StringComparison.Ordinal))
            itemName = itemName[..^cloneSuffix.Length];
        return Profiles.FirstOrDefault(profile => profile.Matches(itemName))
            ?? (directToolFallback ? DirectTool : Generic);
    }
}
