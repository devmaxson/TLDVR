using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One choice per successful loose-world pickup. Keep the winning mesh sample
    // and the sign, never a renderer or a world-space pose from the old hand.
    private readonly record struct WorldHold(Vector3 Point, bool Reverse, bool Under, Quaternion Relative);
    private readonly record struct PickupBlend(float Start, float Duration, Vector3 Sample, Vector3 Offset, Quaternion Rotation);

    private static bool HasWorldHold(string id) => id is "GEAR_Stick" or "GEAR_JerrycanRusty"
        or "GEAR_CookingPot" or "GEAR_ReclaimedWoodB" or "GEAR_Travois"
        or "GEAR_Softwood" or "GEAR_Hardwood" or "GEAR_Rope"
        or "GEAR_SimpleTools" or "GEAR_HighQualityTools" or "GEAR_WoodworkingTools"
        or "GEAR_RawMeatWolf" or "GEAR_CookedMeatWolf" or "GEAR_BasicShoes" or "GEAR_LeatherShoes"
        or "GEAR_Snare" or "GEAR_MooseHideBag" or "GEAR_WolfSkinCape" or "GEAR_Crampons" or "GEAR_ImprovisedCrampons"
        or "GEAR_Potato" or "GEAR_PotatoCooked" or "GEAR_CarBattery" or "GEAR_Coal" or "GEAR_StumpRemover"
        || IsReadableCover(StockBookSource(id));

    private static Vector3 OnRail(Vector3 p, Vector3 a, Vector3 b)
    {
        var d = b - a;
        return Vector3.Lerp(a, b, Vector3.Dot(p - a, d) / d.sqrMagnitude);
    }

    private static void SeatTwig(UtilityGripBinding b, Vector3 p, bool reverse)
    {
        // BranchB_LOD0. Both real branches join the trunk at one knot.
        // Project onto the nearest rail and blend its tangent near the knot.
        var knot = new Vector3(.014f, -.007f, -.045f);
        var root = new Vector3(-.059f, .002f, .350f);
        var low = new Vector3(-.047f, .004f, -.350f);
        var high = new Vector3(.101f, .049f, -.323f);
        var point = OnRail(p, knot, root);
        var toward = (root - knot).normalized;
        var tangent = toward;
        void Branch(Vector3 tip)
        {
            var next = OnRail(p, knot, tip);
            if ((p - next).sqrMagnitude >= (p - point).sqrMagnitude) return;
            point = next;
            tangent = Vector3.Lerp(toward, (knot - tip).normalized, (point - knot).magnitude / .092f).normalized;
        }
        Branch(low);
        Branch(high);
        b.ItemCentre = point;
        b.HandRotation *= Quaternion.FromToRotation(tangent, Quaternion.AngleAxis(-11f, Vector3.up) * Vector3.forward);
        if (reverse) b.HandRotation *= Quaternion.AngleAxis(180f, Vector3.Cross(tangent, Vector3.right).normalized);
        float thin = Mathf.Max(Mathf.InverseLerp(-.06f, -.245f, point.z), .72f * Mathf.InverseLerp(.21f, .34f, point.z));
        b.Channels = Vector3.Lerp(b.Channels, new Vector3(.49f, .51f, .16f), thin);
    }

    private static void SelectWorldHold(PhysicalHandGrabState hand, Vector3 hit, Quaternion originalInHand)
    {
        var b = hand.UtilityGrip;
        if (b == null || !HasContactGrip(b.Gear)) return;
        bool reverse = Vector3.Dot(originalInHand * Vector3.forward, b.HandRotation * Vector3.forward) < 0f;
        var normal = b.Gear.name == "GEAR_BookManual" ? Vector3.right : Vector3.up;
        bool under = Vector3.Dot(originalInHand * normal, b.HandRotation * normal) < 0f;
        ApplyWorldHold(hand, new WorldHold(hit, reverse, under, Quaternion.Inverse(ContactFrame(b)) * originalInHand));
    }

    // Surface grips survive a glove swap in wrist space even when the two
    // models use different historical default item rotations.
    private static Quaternion ContactFrame(UtilityGripBinding b) => CanGripLooseSurface(b.Gear)
        ? Quaternion.LookRotation(b.Hand.NativePalmAlong, b.Hand.NativePalmNormal) : b.HandRotation;

    private static void ApplyWorldHold(PhysicalHandGrabState hand, WorldHold pick)
    {
        var b = hand.UtilityGrip;
        b.Contact = pick;
        // Store approach relative to the default, so a change of glove frame
        // cannot change the selected end, twist or contact while holding.
        var original = ContactFrame(b) * pick.Relative;
        var p = pick.Point;
        if (ApplyLooseGrip(hand, b, p, original)) return;
        var halfTurn = Quaternion.AngleAxis(180f, Vector3.up);
        switch (b.Gear.name)
        {
            case "GEAR_Stick":
                SeatTwig(b, p, pick.Reverse);
                PreserveTwist(b, original, Vector3.forward, 38f);
                break;
            case "GEAR_SimpleTools":
            case "GEAR_HighQualityTools":
            case "GEAR_WoodworkingTools":
                b.ItemCentre.x += Mathf.Clamp(p.x - b.ItemCentre.x, -.013f, .013f);
                if (Quaternion.Angle(original, b.HandRotation * halfTurn) <
                    Quaternion.Angle(original, b.HandRotation)) b.HandRotation *= halfTurn;
                break;
            case "GEAR_CarBattery":
                // Let the base slide over the supporting hand. Leave enough
                // material above the whole palm even when reaching from a corner.
                b.ItemCentre = new Vector3(Mathf.Clamp(p.x, -.057f, .057f), 0f, Mathf.Clamp(p.z, -.096f, .096f));
                PreserveTwist(b, original, Vector3.up);
                break;
            case "GEAR_Potato":
            case "GEAR_PotatoCooked":
            case "GEAR_Coal":
                // The broad face has no designated front. Allow some roll
                // around its centre without turning its long end into the wrist.
                var up = Quaternion.Inverse(b.HandRotation) * b.Hand.NativePalmNormal;
                PreserveTwist(b, original, up, b.Gear.name == "GEAR_Coal" ? 23f : 35f);
                break;
            case "GEAR_StumpRemover":
                b.ItemCentre.y = Mathf.Clamp(p.y - .060f, -.012f, .065f);
                PreserveTwist(b, original, Vector3.up);
                break;
            case "GEAR_BasicShoes":
            case "GEAR_LeatherShoes":
                if (p.x > 0) b.ItemCentre = b.Gear.name == "GEAR_BasicShoes"
                    ? new Vector3(.033f, .095f, -.164f) : new Vector3(.036f, .088f, -.175f);
                b.ItemCentre.x += Mathf.Clamp(p.x - b.ItemCentre.x, -.014f, .014f);
                break;
            case "GEAR_WolfSkinCape":
                b.ItemCentre.x = Mathf.Clamp(p.x, -.055f, .055f);
                b.ItemCentre.y += .26f * Mathf.Abs(b.ItemCentre.x);
                break;
            case "GEAR_RawMeatWolf":
            case "GEAR_CookedMeatWolf":
                float width = b.Gear.name == "GEAR_RawMeatWolf" ? .066f : .056f;
                if (p.x > 0) b.Channels = new Vector3(.098f, .177f, .127f);
                bool end = Mathf.Abs(p.z) - .114f > Mathf.Abs(p.x);
                if (end)
                {
                    b.ItemCentre = new Vector3(Mathf.Clamp(p.x, -.031f, .031f), .020f, Mathf.Sign(p.z) * .160f);
                    if (p.z < 0f) b.Channels = new Vector3(.092f, .171f, .120f);
                    b.HandRotation *= Quaternion.AngleAxis(p.z < 0f ? 90f : -90f, Vector3.up);
                }
                else
                {
                    b.ItemCentre = new Vector3(p.x > 0f ? width : -width, .020f, Mathf.Clamp(p.z, -.128f, .128f));
                    if (p.x > 0f) b.HandRotation *= halfTurn;
                }
                break;
            case "GEAR_Crampons":
            case "GEAR_ImprovisedCrampons":
                b.ItemCentre.z = Mathf.Clamp(p.z, -.103f, .145f);
                if (pick.Reverse) b.HandRotation *= Quaternion.AngleAxis(180f, Vector3.right);
                break;
            case "GEAR_MooseHideBag":
                b.ItemCentre = OnRail(p, new Vector3(-.133f, .204f, .369f), new Vector3(-.118f, .394f, .296f));
                var along = new Vector3(.015f, .190f, -.073f).normalized;
                PreserveTwist(b, original, along, 32f);
                break;
            case "GEAR_Snare":
                b.ItemCentre = p.x < 0
                    ? OnRail(p, new Vector3(-.350f, .020f, -.119f), new Vector3(-.228f, .027f, -.113f))
                    : OnRail(p, new Vector3(.168f, .014f, -.153f), new Vector3(.295f, .005f, -.161f));
                b.Channels = new Vector3(.277f, .31f, .02f);
                b.HandPoint += .005f * b.Hand.NativePalmNormal;
                if (pick.Reverse)
                    b.HandRotation *= p.x < 0 ? halfTurn : Quaternion.AngleAxis(180f, Vector3.forward);
                break;
            case "GEAR_JerrycanRusty":
                if (pick.Reverse) b.HandRotation *= halfTurn;
                break;
            case "GEAR_Hardwood":
            case "GEAR_Softwood":
                b.ItemCentre = new Vector3((pick.Reverse ? -1 : 1) * b.ItemCentre.x, b.ItemCentre.y,
                    Mathf.Clamp(p.z, -.204f, .204f));
                if (pick.Reverse)
                {
                    b.HandRotation *= halfTurn;
                    b.Channels = new Vector3(0f, 0f, .21f);
                    b.HandPoint -= Mathf.Max(0f, b.ItemCentre.z) * .017f * b.Hand.NativePalmNormal;
                }
                else
                    b.HandPoint += Mathf.Min(0f, b.ItemCentre.z) * .024f * b.Hand.NativePalmNormal;
                break;
            case "GEAR_ReclaimedWoodB":
                // Clear the cross-braces on either side of the centre.
                if (p.z < -.045f) b.ItemCentre = new Vector3(.104f, .039f, -.180f);
                if (pick.Reverse) b.HandRotation *= Quaternion.AngleAxis(180f, Vector3.right);
                break;
            case "GEAR_Travois":
                // Stay on the exposed rail between the wrapped load and end ties.
                var z = p.z < .250f ? Mathf.Clamp(p.z, -.142f, .104f) : Mathf.Clamp(p.z, .425f, .793f);
                b.ItemCentre = new Vector3(-.057f, .083f - .038f * z, z);
                if (pick.Reverse) b.HandRotation *= Quaternion.AngleAxis(180f, Vector3.right);
                break;
            case "GEAR_Rope":
                // Four accessible outer runs of the coil. The second strand
                // always remains outside the fist. Scale 1.4 is applied once.
                bool far = p.z > 0, outer = p.x > 0;
                var pivot = (far, outer) switch
                {
                    (false, false) => -.059f,
                    (false, true) => .066f,
                    (true, false) => -.057f,
                    _ => .078f,
                };
                b.ItemCentre = new Vector3(pivot, .035f, (far ? 1f : -1f) * Mathf.Clamp(Mathf.Abs(p.z), .177f, .220f));
                if (outer) b.HandRotation *= Quaternion.AngleAxis(180f, Vector3.forward);
                if (pick.Reverse) b.HandRotation *= Quaternion.AngleAxis(180f, Vector3.right);
                float rise = pick.Reverse ? (outer && !far ? -.011f : far ? .014f : .009f)
                    : outer && !far ? .004f : far ? -.003f : 0f;
                b.HandPoint += rise * b.Hand.NativePalmNormal;
                break;
            case "GEAR_CookingPot":
                ChoosePotHold(b, hand.Right, p, halfTurn);
                break;
            default:
                ChooseCoverEdge(b, hand.Right, p, pick.Under);
                // Keep part of the approach angle without pushing the spine
                // through the thumb web. The manual's page normal is local X.
                PreserveTwist(b, original, b.Gear.name == "GEAR_BookManual" ? Vector3.right : Vector3.up, 22f);
                break;
        }
    }

    private static void PreserveTwist(UtilityGripBinding b, Quaternion original, Vector3 axis, float limit = 180f)
    {
        // Swing-twist decomposition at acquisition only. Keep the original
        // roll around the supported axis even for arbitrary approach angles.
        var delta = Quaternion.Inverse(b.HandRotation) * original;
        float projection = Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), axis);
        if (projection * projection + delta.w * delta.w < .00001f) return;
        float angle = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(projection, delta.w) * Mathf.Rad2Deg);
        b.HandRotation *= Quaternion.AngleAxis(Mathf.Clamp(angle, -limit, limit), axis);
    }

    private static void ChoosePotHold(UtilityGripBinding b, bool right, Vector3 p, Quaternion opposite)
    {
        var visual = b.Hand;
        var radial = new Vector3(p.x, 0, p.z);
        if (p.y < .020f)
        {
            // The open mesh still has curved digits. Support the base on
            // the pads, with the slight slope of that surface in palm space.
            b.HandRotation = Quaternion.LookRotation(visual.NativePalmAlong, visual.NativePalmNormal)
                * Quaternion.AngleAxis(-8f, Vector3.right);
            b.HandPoint = visual.NativePalmWrist + .9f * visual.NativePalmLength * visual.NativePalmAlong
                + (right ? .049f : .045f) * visual.NativePalmNormal;
            b.Channels = new Vector3(0f, 0f, right ? .214f : .248f);
            b.ItemCentre = new Vector3(0f, -.016f, -.024f);
            return;
        }
        var side = Vector3.Dot(radial.normalized, new Vector3(-.875f, 0f, -.485f));
        if (p.y > .065f && radial.sqrMagnitude > .066f * .066f && Mathf.Abs(side) < .80f)
        {
            // Thumb inside and finger pads outside. Stay clear of both loops.
            var pose = ClosedCoverReference(true, right).Pose;
            if (!visual.IsBareHand) pose = RetargetBareReference(pose, visual, right);
            var turn = Quaternion.LookRotation(radial.normalized, Vector3.up);
            b.ItemCentre = turn * new Vector3(0f, .106f, .107f);
            b.HandPoint = visual.NativePalmWrist + pose.WristOffset;
            b.HandRotation = pose.MeshRotation * Quaternion.AngleAxis(-90f, Vector3.right) * Quaternion.Inverse(turn);
            b.Channels = new Vector3(.138f, .218f, .173f);
        }
        else if (side < 0)
        {
            b.ItemCentre = opposite * b.ItemCentre;
            b.HandRotation *= opposite;
        }
    }

    private Vector3? ReceivingPalm(PhysicalHandGrabState hand)
    {
        var visual = _motionHandVisuals.FirstOrDefault(v => v.Right == hand.Right);
        if (visual?.HasNativePalmFrame != true || visual.PoseRenderer == null) return null;
        return visual.PoseRenderer.transform.TransformPoint(visual.NativePalmWrist
            + visual.NativePalmAlong * visual.NativePalmLength + visual.NativePalmNormal * .035f);
    }

    private bool TouchesHeldCover(PhysicalHandGrabState receiver, GearItem gear)
    {
        var book = StockBookSource(gear.name);
        if (!IsReadableCover(book) || ReceivingPalm(receiver) is not { } centre) return false;
        // A book held at an edge can be well outside the old controller-to-root
        // radius. Test the receiving palm against the finite page slab instead.
        var (flat, half) = PageFrame(book);
        var p = flat * gear.transform.InverseTransformPoint(centre);
        float dx = half.x - Mathf.Abs(p.x), dz = half.z - Mathf.Abs(p.z);
        float margin = .012f / book.Scale;
        if (dx < -margin || dz < -margin || Mathf.Min(dx, dz) > .066f / book.Scale) return false;
        if (book.MeshName == "IinstructionalManualMesh") return Mathf.Abs(p.y) <= half.y + margin;
        if (book.MeshName is "BookBOpenMesh" or "BookCOpenMesh")
            return Mathf.Abs(p.y - .015f - Mathf.Abs(p.x) * .115f) <= .028f;
        return p.y >= -margin && p.y <= 2f * half.y + margin;
    }

    private static (Quaternion Flat, Vector3 Half) PageFrame(StockBook book)
    {
        var flat = book.MeshName == "IinstructionalManualMesh" ? Quaternion.LookRotation(Vector3.right, Vector3.forward) : Quaternion.identity;
        var size = book.VariantSize != Vector3.zero ? book.VariantSize :
            book.Hardback ? new Vector3(.24583f, .04438f, .36123f) : new Vector3(.16501f, .01649f, .23577f);
        return (flat, flat * size * .5f);
    }

    private static bool IsReadableCover(StockBook book) => book.MeshName is "BookAMesh" or "BookBMesh" or "BookCMesh"
        or "BookBOpenMesh" or "BookCOpenMesh" or "OBJ_BookHardcover" or "OBJ_BookSoftcover"
        or "OBJ_BookHardcoverB" or "OBJ_BookMagazineB" or "OBJ_BookMagazine" or "IinstructionalManualMesh";

    private static void ChooseCoverEdge(UtilityGripBinding b, bool right, Vector3? sample, bool under)
    {
        var book = StockBookSource(b.Gear.name);
        bool manual = book.MeshName == "IinstructionalManualMesh";
        bool open = book.MeshName is "BookBOpenMesh" or "BookCOpenMesh";
        var (flat, half) = PageFrame(book);
        bool title = book.MeshName.StartsWith("OBJ_Book");
        var p = sample.HasValue ? flat * sample.Value : new Vector3(open ? .129f : 0f, 0f, title ? half.z : -half.z);
        bool lateral = half.x - Mathf.Abs(p.x) < half.z - Mathf.Abs(p.z);
        float extent = lateral ? half.x : half.z;
        float slide = lateral ? half.z : half.x;
        float sign = (lateral ? p.x : p.z) < 0f ? -1f : 1f;
        float yaw = lateral ? 90f * sign : sign > 0 ? 180f : 0f;
        float inset = (manual ? .029f : .036f) / book.Scale;
        float along = Mathf.Clamp(lateral ? p.z : p.x, .052f / book.Scale - slide, slide - .052f / book.Scale);
        if (open && !lateral)
            along = (p.x < 0 ? -1f : 1f) * Mathf.Clamp(Mathf.Abs(along), .063f, .192f);
        var q = lateral ? new Vector3(sign * (extent - inset), 0f, along)
                        : new Vector3(along, 0f, sign * (extent - inset));
        float bend = 0f;
        float curl = .012f;
        q.y = .0215f;
        switch (book.MeshName)
        {
            case "IinstructionalManualMesh": q.y = 0; curl = -.045f; break;
            case "OBJ_BookHardcoverB": q.y = .0156f; curl = .050f; break;
            case "OBJ_BookMagazineB": q.y = .0034f; curl = .139f; break;
            case "OBJ_BookMagazine": q.y = .0047f; curl = .140f; break;
            case "OBJ_BookSoftcover": q.y = .0068f; curl = .122f; break;
            case "BookBOpenMesh":
            case "BookCOpenMesh":
                q.y = .015f + Mathf.Abs(q.x) * .115f;
                bend = -Mathf.Sign(q.x) * 6.5f;
                curl = lateral ? .084f : .055f;
                break;
        }
        // Oppose the thumb across the thickness. Turn about the face normal
        // last in book space so the pinky keeps supporting the lower cover.
        float handSign = right ? 1f : -1f;
        var adjust = Quaternion.Euler(8f, 0f, 5f * handSign)
            * Quaternion.AngleAxis(-24f * handSign, Vector3.up)
            * Quaternion.AngleAxis(under ? 180f : 0f, Vector3.forward)
            * Quaternion.AngleAxis(yaw, Vector3.up)
            * Quaternion.AngleAxis(bend, Vector3.forward) * flat;
        if (sample.HasValue) b.HandRotation *= Quaternion.Inverse(b.CoverAdjustment);
        b.CoverAdjustment = adjust;
        b.HandRotation *= adjust;
        b.ItemCentre = Quaternion.Inverse(flat) * q;
        b.Channels = new Vector3(curl, curl + .082f, curl + .012f);
    }
}
