using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly MotionHandVisual[] trialOpenCuffs = new MotionHandVisual[2];

    private void ShowTrialHandOpening(int side, MotionHandVisual next)
    {
        var previous = trialOpenCuffs[side];
        if (ReferenceEquals(previous, next)) return;
        previous?.WristClosure?.SetClosed(previous.LegacyMesh, true);
        trialOpenCuffs[side] = null;
        if (next?.WristClosure?.OpenTriangles == null || next.PoseRenderer != next.LegacyPoseRenderer) return;
        next.WristClosure.SetClosed(next.LegacyMesh, false);
        trialOpenCuffs[side] = next;
    }

    private Vector3[] TrialHandOpening(MotionHandVisual hand)
    {
        if (hand == null || !hand.HasNativePalmFrame || !hand.HasNativeWrist) return null;
        if (hand.TrialOpeningMeasured) return hand.TrialOpening;
        hand.TrialOpeningMeasured = true;
        try
        {
            if (hand.WristClosure is { Ring: not null } cut)
            {
                BindTrialOpening(hand, cut.Ring.Select(i =>
                    new PoseAgreement.CuffSample(i, i, i, System.Numerics.Vector3.UnitX)).ToArray());
                return hand.TrialOpening;
            }

            // Some native gloves have a closed cuff. Slice their actual surface
            // close to the anatomical wrist instead of inventing an opening point.
            var vertices = Array.ConvertAll(hand.OpenVertices, NV);
            var triangles = hand.Mesh.triangles.ToArray();
            foreach (float offset in new[] { -.024f, -.014f, -.004f, .006f, .016f })
            {
                var centre = hand.NativeWristLocal + hand.NativePalmAlong * offset;
                var section = PoseAgreement.SliceHand(vertices, triangles, NV(centre), NV(hand.NativePalmAlong), NV(hand.NativePalmAcross));
                if (section == null) continue;
                BindTrialOpening(hand, section);
                return hand.TrialOpening;
            }
        }
        catch (Exception error)
        {
            LoggerInstance.Warning($"FB160 hand seam: {error.Message}");
        }
        return null;
    }

    private static void BindTrialOpening(MotionHandVisual hand, PoseAgreement.CuffSample[] samples)
    {
        hand.TrialOpeningSamples = samples;
        hand.TrialOpening = new Vector3[samples.Length];
        ResolveTrialOpening(hand, index => hand.OpenVertices[index]);
        var uv = hand.Mesh.uv;
        var sample = samples[0];
        if (uv != null && uv.Length == hand.OpenVertices.Length)
            hand.TrialOpeningUV = uv[sample.A] * sample.Weight.X + uv[sample.B] * sample.Weight.Y
                + uv[sample.C] * sample.Weight.Z;
    }

    private static void ResolveTrialOpening(MotionHandVisual hand, Func<int, Vector3> vertex)
    {
        var samples = hand.TrialOpeningSamples;
        for (int i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            var point = vertex(sample.A) * sample.Weight.X;
            if (sample.Weight.Y > 0f) point += vertex(sample.B) * sample.Weight.Y;
            if (sample.Weight.Z > 0f) point += vertex(sample.C) * sample.Weight.Z;
            hand.TrialOpening[i] = point;
        }
    }
}
