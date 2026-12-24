using UnityEngine;
using UnityEngine.XR;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private int trialHeadingSpace = -1, trialHeadingFrame = -1, trialHeadingPlayer;
    private int trialTurnEvidenceCount;
    private bool trialFastTurn;
    private float trialTorsoYaw, trialStableLookYaw, trialStableLookSince, trialTorsoSpeed, trialTurnTarget;

    private Vector3 TrialBodyForward(Transform player)
    {
        var worldYaw = _p0LateWorldBaseFrame >= Time.frameCount - 1
            ? _p0LateWorldBaseRotation : Quaternion.Euler(0f, player.eulerAngles.y, 0f);
        if (trialHeadingFrame == Time.frameCount)
            return worldYaw * Quaternion.Euler(0, trialTorsoYaw, 0) * Vector3.forward;

        trialHeadingFrame = Time.frameCount;
        var stageFromTracking = Quaternion.Inverse(_trackingOriginRotation);
        var tracking = stageFromTracking * InputTracking.GetLocalRotation(XRNode.CenterEye);
        if (!TryP5HorizontalYaw(tracking * Vector3.forward, out float headYaw)
            && !TryP5HorizontalYaw(Vector3.Cross(tracking * Vector3.right, Vector3.up), out headYaw))
            return worldYaw * Quaternion.Euler(0, trialTorsoYaw, 0) * Vector3.forward;

        float now = Time.unscaledTime;
        int playerId = player.GetInstanceID();
        if (trialHeadingSpace != _p5AppSpaceGeneration || trialHeadingPlayer != playerId)
        {
            trialHeadingSpace = _p5AppSpaceGeneration;
            trialHeadingPlayer = playerId;
            trialTorsoYaw = trialStableLookYaw = headYaw;
            trialStableLookSince = now;
            trialTurnTarget = headYaw;
            trialFastTurn = false;
            trialTorsoSpeed = 0f;
        }
        if (Mathf.Abs(Mathf.DeltaAngle(trialStableLookYaw, headYaw)) > 7f)
        {
            trialStableLookYaw = headYaw;
            trialStableLookSince = now;
        }

        float error = Mathf.DeltaAngle(trialTorsoYaw, headYaw);
        float magnitude = Mathf.Abs(error);
        bool forwardWalk = _leftControllerTracked && _leftControllerStick.y > .29f
            && Mathf.Abs(_leftControllerStick.x) < _leftControllerStick.y && TrialGameplayInput();
        bool inspectingArm = !forwardWalk && TrialLookingAlongArm(stageFromTracking, tracking, error);
        if (inspectingArm) trialStableLookSince = now;
        // Latch a destination, independent of subsequent head motion. A turn
        // that has started must not subscribe the chest to every new gaze.
        float dwell = now - trialStableLookSince;
        float targetError = Mathf.DeltaAngle(trialTurnTarget, headYaw);
        bool largeTurn = Mathf.Abs(targetError) >= 62f && magnitude >= 50f;
        bool walkingHome = forwardWalk && Mathf.Abs(Mathf.DeltaAngle(headYaw, 0f)) <= 8f;
        bool sustained = dwell >= (forwardWalk ? .70f : 1.35f)
            && Mathf.Abs(targetError) >= (forwardWalk ? 10f : 18f);
        if (!inspectingArm && (largeTurn || walkingHome || sustained))
        {
            var destination = walkingHome ? 0f : headYaw;
            bool destinationChanged = Mathf.Abs(Mathf.DeltaAngle(trialTurnTarget, destination)) > 1f;
            trialTurnTarget = destination;
            trialFastTurn = largeTurn || walkingHome;
            if (destinationChanged && magnitude > 9f && trialTurnEvidenceCount++ < 20)
                LoggerInstance.Msg($"FB196 heading target={trialTurnTarget:F1} torso={trialTorsoYaw:F1} walk={forwardWalk} large={largeTurn}");
        }
        // A very large physical turn keeps the neckline behind the eyes.
        // Ordinary sideways glances leave the last torso destination alone.
        trialTorsoYaw = TrialMotionPolicy.StepTorso(trialTorsoYaw, trialTurnTarget,
            ref trialTorsoSpeed, Time.unscaledDeltaTime, trialFastTurn);
        return worldYaw * Quaternion.Euler(0, trialTorsoYaw, 0) * Vector3.forward;
    }

    private bool TrialLookingAlongArm(Quaternion stageFromTracking, Quaternion view, float headTurn)
    {
        if (_leftControllerStick.sqrMagnitude > .09f) return false;
        // Compare both poses in tracking space. The world anchor can lag the
        // view during the late camera reprojection in the turn's first frame.
        var eyeLocal = InputTracking.GetLocalPosition(XRNode.CenterEye);
        var left = stageFromTracking * (_leftControllerLocalPosition - eyeLocal);
        var right = stageFromTracking * (_rightControllerLocalPosition - eyeLocal);
        // Wrist HUD inspection includes a bent elbow close to the torso.
        if (_leftControllerTracked && left.sqrMagnitude > .18f*.18f &&
            left.sqrMagnitude < .85f*.85f && Vector3.Dot(view*Vector3.forward,left.normalized) > .90f)
            return true;
        var torsoRight = Quaternion.Euler(0, trialTorsoYaw, 0) * Vector3.right;
        static bool SideExtension(Vector3 reach, Vector3 outward)
        {
            reach.y = 0f;
            return Vector3.Dot(reach, outward) >= .36f && Vector3.Dot(reach.normalized, outward) >= .79f;
        }
        // In a two-arm lateral pose, keep the shoulder frame fixed as the
        // player looks between the arms. Otherwise several short pauses can
        // step the torso sideways before the player reaches the hand itself.
        if (Mathf.Abs(headTurn) < 105f && _leftControllerTracked && _rightControllerTracked
            && Mathf.Abs(left.y - right.y) < .24f
            && SideExtension(left, -torsoRight) && SideExtension(right, torsoRight)) return true;

        if (Mathf.Abs(headTurn) < 22f) return false;
        bool rightSide = headTurn > 0;
        if (!(rightSide ? _rightControllerTracked : _leftControllerTracked)) return false;
        var reach = rightSide ? right : left;
        var side = rightSide ? torsoRight : -torsoRight;
        if (Vector3.Dot(reach, side) < .24f || reach.sqrMagnitude < .35f * .35f)
            return false;
        // A look toward an extended arm may naturally hit the elbow. Use
        // the eye-to-wrist cone and leave ordinary turns to the heading solver.
        var look = view * Vector3.forward;
        if (Vector3.Dot(look, reach.normalized) <= .84f) return false;
        if (!(rightSide ? _leftControllerTracked : _rightControllerTracked)) return true;
        var otherReach = rightSide ? left : right;
        return otherReach.sqrMagnitude < .30f * .30f || Vector3.Dot(look, otherReach.normalized) < .74f;
    }
}
