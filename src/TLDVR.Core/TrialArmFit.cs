using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private readonly Vector3[] armTarget = new Vector3[2];
    private readonly Vector3[] armPalm = new Vector3[2];
    private readonly Vector3[] spanStart = new Vector3[2];
    private float armSpanSeconds;
    private bool armSpanLearned;
    private Vector3 shoulderCorrection;

    public float ShoulderSpan => Vector3.Distance(rest[2], rest[5]);

    private float NaturalArmLength(int side)
    {
        int elbow = 3 + 3 * side;
        return Vector3.Distance(rest[elbow - 1], rest[elbow])
            + Vector3.Distance(rest[elbow], rest[data.hands[side].wrist]);
    }

    private void FitShouldersToView(Vector3 trackedHead)
    {
        if (leanSpine < 0) return;
        var reference = bones[leanSpine].TransformPoint(eye - rest[leanSpine]);
        var error = trackedHead - reference;
        var lateral = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(error, Vector3.up), .045f);
        var offset = lateral * .45f + Vector3.up * Mathf.Clamp(error.y * .45f, -.06f, .06f);
        shoulderCorrection = Vector3.Lerp(shoulderCorrection, offset,
            1f - Mathf.Exp(-10f * Mathf.Clamp(Time.unscaledDeltaTime, 0f, .05f)));
    }

    public void LearnArmSpan(bool freeAndTracked)
    {
        if (armSpanLearned) return;
        if (!freeAndTracked || !ArmExtended(0) || !ArmExtended(1))
        {
            armSpanSeconds = 0f;
            return;
        }

        var left = root.InverseTransformPoint(armTarget[0]);
        var right = root.InverseTransformPoint(armTarget[1]);
        if (armSpanSeconds == 0f || (left - spanStart[0]).sqrMagnitude > .022f * .022f
            || (right - spanStart[1]).sqrMagnitude > .022f * .022f)
        {
            armSpanSeconds = 0f;
            spanStart[0] = left;
            spanStart[1] = right;
        }
        armSpanSeconds += Mathf.Clamp(Time.unscaledDeltaTime, 0f, .05f);
        if (armSpanSeconds < .40f) return;

        float leftScale = ArmFitMath.ArmScale(Vector3.Distance(bones[2].position, armTarget[0]), NaturalArmLength(0));
        float rightScale = ArmFitMath.ArmScale(Vector3.Distance(bones[5].position, armTarget[1]), NaturalArmLength(1));
        if (Mathf.Abs(leftScale - rightScale) > .085f)
        {
            armSpanSeconds = 0f;
            return;
        }
        armGoalScale = (leftScale + rightScale) * .5f;
        armSpanLearned = true;
        Debug.Log($"FB156 arm span learned actor={wardrobe.Actor.actor} scale={armGoalScale:F3} wristSpan={Vector3.Distance(left, right):F3}");
    }

    private float armGoalScale = 1f;
    internal readonly bool[] StockArm=new bool[2];

    // Use the same supported shoulder reach in the arm solver and stock
    // envelope. Allow a reaching shoulder to advance by up to another 55 mm
    // before retreating on the fore-end. Neither arm segment changes length.
    private const float StockShoulderTravel=.055f;
    // Intersect the actual fore-end with the sphere reachable by this actor.
    // Read the unshifted clavicle from its parent to avoid feedback from IK.
    internal float StockRetreat(int side,Vector3 wrist,Vector3 axis)
    {
        if(!supportReady || wardrobe==null)return 0;
        int j=1+3*side;
        var origin=bones[j].parent.TransformPoint(rest[j]-rest[data.parents[j]])+shoulderCorrection;
        var delta=wrist-origin;
        float along=Vector3.Dot(delta,axis);
        float radius=NaturalArmLength(side)*armGoalScale*1.35f + StockShoulderTravel
            +Vector3.Distance(rest[j],rest[j+1])*.76f;
        float disc=radius*radius-delta.sqrMagnitude+along*along;
        if(along<=0f || disc<=0f)return 0;
        return Mathf.Max(0,along-Mathf.Sqrt(disc));
    }

    private bool ArmExtended(int side)
    {
        var direction = armTarget[side] - bones[2 + 3 * side].position;
        var outward = side == 0 ? -root.right : root.right;
        var along = direction.normalized;
        return ArmFitMath.IsExtended(Vector3.Dot(along, outward), Vector3.Dot(along, root.up),
            Vector3.Dot(armPalm[side], outward), direction.magnitude / NaturalArmLength(side));
    }

    private void FitArmSegments(int side, Vector3 target, Vector3 palmAlong)
    {
        if (wardrobe == null) return;
        var clavicle = 1 + side * 3;
        int shoulder = clavicle + 1, elbow = clavicle + 2, wrist = data.hands[side].wrist;
        var joint = bones[clavicle];
        joint.localPosition = rest[clavicle] - rest[data.parents[clavicle]];
        joint.position += shoulderCorrection;
        armTarget[side] = target;
        armPalm[side] = palmAlong;
        bones[elbow].localPosition = (rest[elbow] - rest[shoulder]) * armGoalScale;
        bones[wrist].localPosition = (rest[wrist] - rest[elbow]) * armGoalScale;
    }
}
