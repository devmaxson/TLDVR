using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private SkinnedMeshRenderer activeDrivingCuffs;

    // The fitted garment is already pose-skinned. Anchor the connecting fabric
    // to its distal perimeter, including where the covered skin ends earlier.
    private (int[] left, int[] right) FindCoatCuffs(Mesh mesh)
    {
        var points = mesh.vertices.ToArray();
        var visible = new bool[points.Length];
        foreach (var index in mesh.triangles) visible[index] = true;
        int[] Select(int side)
        {
            const int count = 16;
            var slots = new int[count];
            Array.Fill(slots, -1);
            var stations = new float[count];
            Array.Fill(stations, float.NegativeInfinity);
            var wrist = rest[data.hands[side].wrist];
            var axis = RestAxis(side);
            var up = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;
            var across = Vector3.Cross(axis, up);
            for (int i = 0; i < points.Length; i++)
            {
                if (!visible[i]) continue;
                var delta = points[i] - wrist;
                float along = Vector3.Dot(delta, axis);
                var radial = delta - along * axis;
                if (along < -.080f || along > .055f || radial.sqrMagnitude < .025f * .025f
                    || radial.sqrMagnitude > .086f * .086f) continue;
                float angle = Mathf.Atan2(Vector3.Dot(radial, across), Vector3.Dot(radial, up));
                int slot = Mathf.FloorToInt((angle + Mathf.PI) * count / (2f * Mathf.PI)) % count;
                if (along <= stations[slot]) continue;
                slots[slot] = i;
                stations[slot] = along;
            }
            return slots.Where(i => i >= 0).ToArray();
        }
        return (Select(0), Select(1));
    }
}
