using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private static Vector3 RingAt(Vector3[] ring, float[] distances, float around)
    {
        int segment = 0;
        while (segment + 1 < ring.Length && distances[segment + 1] <= around) segment++;
        float t = Mathf.InverseLerp(distances[segment], distances[segment + 1], around);
        return Vector3.Lerp(ring[segment], ring[(segment + 1) % ring.Length], t);
    }

    private static void JoinWristRows(List<int> faces, int[] arm, int[] hand, float[] a, float[] b)
    {
        void Face(int x, int y, int z)
        {
            faces.Add(x); faces.Add(y); faces.Add(z);
            faces.Add(x); faces.Add(z); faces.Add(y);
        }
        int armEnd = arm.Length - 1, handEnd = hand.Length - 1;
        for (int i = 0, j = 0; i < armEnd || j < handEnd;)
        {
            if (i < armEnd && (j == handEnd || a[i + 1] <= b[j + 1]))
            {
                Face(arm[i], arm[i + 1], hand[j]);
                i++;
            }
            else
            {
                Face(arm[i], hand[j + 1], hand[j]);
                j++;
            }
        }
    }

    private sealed class WristBend
    {
        internal static readonly float[] Stations = { .36f, .70f };
        private readonly Transform arm, hand;
        private readonly Vector3 armCentre, handCentre;
        private readonly Quaternion armFrame, handFrame;
        private Transform[] joints;

        internal WristBend(Transform arm, Transform hand, Vector3 armWorld, Vector3 handWorld,
            Quaternion armRotation, Quaternion handRotation)
        {
            this.arm = arm;
            this.hand = hand;
            armCentre = arm.InverseTransformPoint(armWorld);
            handCentre = hand.InverseTransformPoint(handWorld);
            armFrame = Quaternion.Inverse(arm.rotation) * armRotation;
            handFrame = Quaternion.Inverse(hand.rotation) * handRotation;
        }

        internal Transform[] Create(Transform parent, int layer, string side)
        {
            joints = new Transform[Stations.Length];
            for (int i = 0; i < joints.Length; i++)
                joints[i] = MeshValues.Child("Wrist bend " + side + " " + i, parent, layer).transform;
            Pose();
            return joints;
        }

        internal void Pose()
        {
            var a = arm.TransformPoint(armCentre);
            var b = hand.TransformPoint(handCentre);
            var from = arm.rotation * armFrame;
            var to = hand.rotation * handFrame;
            var armAxis = from * Vector3.forward;
            var handAxis = to * Vector3.forward;
            float length = Vector3.Distance(a, b);
            float lever = length * .32f;
            var p = a + armAxis * lever;
            var q = b - handAxis * lever;
            float turn = .5f * (1f - Vector3.Dot(armAxis, handAxis));
            for (int i = 0; i < joints.Length; i++)
            {
                float t = Stations[i], u = 1f - t;
                var curve = u * u * u * a + 3f * u * u * t * p + 3f * u * t * t * q + t * t * t * b;
                var chord = Vector3.Lerp(a, b, t);
                var centre = chord + Vector3.ClampMagnitude(curve - chord, .0035f);
                var tangent = u * u * (p - a) + 2f * u * t * (q - p) + t * t * (b - q);
                var orientation = Quaternion.Slerp(from, to, t);
                if (tangent.sqrMagnitude > 1e-8f)
                {
                    var correction = Quaternion.FromToRotation(orientation * Vector3.forward, tangent);
                    orientation = Quaternion.Slerp(Quaternion.identity, correction, .45f) * orientation;
                }
                joints[i].SetPositionAndRotation(centre, orientation);
                // Preserve the narrowing a directly skinned cross-section has
                // at a bend. A rigid rotated ring otherwise balloons at 90 degrees.
                float radius = Mathf.Max(.69f, Mathf.Sqrt(Mathf.Max(0f, 1f - 3.6f * t * u * turn)));
                joints[i].localScale = new Vector3(radius, radius, 1f);
            }
        }
    }
}
