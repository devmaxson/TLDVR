using System;
using System.Numerics;

namespace TLDVR.Core;

// Accumulates the world-space translation needed to turn around the current HMD.
// Native heading still supplies the artificial yaw. Physical yaw never changes it.
internal sealed class TurnPivot
{
    private bool anchored;
    private float yaw;
    // Keep the entire turn arc. Projecting each individual step back into
    // the collision radius loses part of the arc, even on a stationary 360.
    private Vector2 arc;
    private const float CollisionLimit = .265f;

    public Vector2 Update(float nativeYaw, Vector2 roomHead, bool stickTurn,float walk=0f)
    {
        if (anchored && stickTurn)
        {
            // A half turn can span the full diameter of the tracked head's
            // orbit, in addition to the correction already visible at entry.
            // A fixed internal radius truncated that chord after a real step
            // to the side. Only the displayed offset is the collision guard.
            float diameter = 2f * roomHead.Length();
            arc = Limit(arc + (Rotate(yaw, roomHead) - Rotate(nativeYaw, roomHead)),
                        diameter + CollisionLimit);
        }

        yaw = nativeYaw;
        anchored = true;
        var shown = Limit(arc, CollisionLimit);
        // No recovery on rendering jitter, reprojection or idle frames.
        // On real locomotion discard only the unseen part, then recover the
        // visible correction at the previous rate. Never pay back hidden drift.
        if (!stickTurn && walk > .00001f)
        {
            float length = shown.Length();
            arc = length > .00001f
                ? shown * (MathF.Max(0f, length - MathF.Min(.016f, walk * .19f)) / length)
                : Vector2.Zero;
            return arc;
        }
        return shown;
    }

    // A reference-space change can sample a leaned head as neutral. A
    // completed turn fixes yaw drift, but leaves this translation unchanged.
    // Reconcile only on actual, deliberate, level locomotion. Never on idle,
    // a head turn, a blocked stick or a teleport.
    internal static Vector2 NeutralStep(Vector2 head, float walk, bool permitted)
    {
        if (!permitted || walk <= .00001f || walk > .18f) return Vector2.Zero;
        float len = head.Length();
        if (!float.IsFinite(len) || len <= .09f) return Vector2.Zero;
        return head * (MathF.Min(len - .09f, MathF.Min(.007f, .14f * walk)) / len);
    }

    public void Reset()
    {
        anchored = false;
        arc = Vector2.Zero;
    }

    private static Vector2 Limit(Vector2 value, float maximum) =>
        value.LengthSquared() <= maximum * maximum ? value : Vector2.Normalize(value) * maximum;

    private static Vector2 Rotate(float degrees, Vector2 xz)
    {
        float radians = degrees * (MathF.PI / 180f);
        float s = MathF.Sin(radians);
        float c = MathF.Cos(radians);
        return new Vector2(c * xz.X + s * xz.Y, c * xz.Y - s * xz.X);
    }
}
