using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private Transform _p5RifleSightVisual;
    private Vector3 _p5RifleRearAperture;
    private Vector3 _p5RifleFrontPost;
    private bool _p5RifleSightAttempted;
    private bool _p5RiflePhysicalAim;
    private bool _p5RiflePhysicalAimPressed;
    private bool _p5RiflePhysicalAimReleased;
    private int _p5RiflePhysicalAimFrame = -1;
    private int _p5RifleAimLogBudget = 16;

    private bool ResolveP5RifleSightGeometry(PhysicalHandGrabState hand)
    {
        var visual = hand?.NativeWeaponTransform;
        if (visual != _p5RifleSightVisual)
        {
            _p5RifleSightVisual = visual;
            _p5RifleSightAttempted = false;
            _p5RifleRearAperture = _p5RifleFrontPost = default;
        }
        if (_p5RifleSightAttempted) return (_p5RifleFrontPost-_p5RifleRearAperture).sqrMagnitude > .1f;
        _p5RifleSightAttempted = true;
        if (visual == null) return false;
        var parts = visual.GetComponentsInChildren<MeshFilter>(true)
            .Where(p=>p.name.EndsWith("-mesh_rifle",StringComparison.Ordinal)
                && p.sharedMesh?.isReadable == true).ToArray();
        if (parts.Length != 1 || parts[0].sharedMesh.vertexCount != 5032) return false;
        var v = parts[0].sharedMesh.vertices;
        // Exact semantic correspondence from the installed/baked mesh and its
        // matched native source (<=0.72 micrometres). Rear: four inner aperture
        // rim corners. Front: four upper post corners. Never the helper spheres.
        var checks = new (int Index,Vector3 Point)[]
        {
            (230,new(-.0012642328f,.10938906f,.054436684f)),
            (4205,new(.0012422154f,.10932762f,.05442714f)),
            (160,new(.0012440081f,.10776708f,.05442715f)),
            (220,new(-.0013165203f,.10776415f,.05432183f)),
            (713,new(-.0022473068f,.11809372f,.75971246f)),
            (714,new(-.0022473068f,.118094f,.7538554f)),
            (724,new(.0021444347f,.11809372f,.7597124f)),
            (725,new(.0021444336f,.11809372f,.75385547f))
        };
        foreach (var check in checks)
            if ((v[check.Index]-check.Point).sqrMagnitude > .0001f*.0001f) return false;
        Vector3 Average(int start)
        {
            var point = Vector3.zero;
            for(var i=start;i<start+4;i++) point += v[checks[i].Index];
            return visual.InverseTransformPoint(parts[0].transform.TransformPoint(point*.25f));
        }
        _p5RifleRearAperture = Average(0);
        _p5RifleFrontPost = Average(4);
        LoggerInstance.Msg($"P5-RIFLE physical-sights visual={SafeInstanceId(visual)} rear={_p5RifleRearAperture.ToString("F7")} front={_p5RifleFrontPost.ToString("F7")} helperUsed=False");
        return true;
    }

    private void UpdateP5RiflePhysicalAim(PhysicalHandGrabState hand)
    {
        if (_p5RiflePhysicalAimFrame == Time.frameCount) return;
        _p5RiflePhysicalAimFrame = Time.frameCount;
        var before = _p5RiflePhysicalAim;
        var next = false;
        try
        {
            if (IsP5RifleHand(hand) && _xrWorldCamera != null && _xrWorldCamera.stereoEnabled
                && _calibrationHand == null && !IsModalWorldInteractionUiActive()
                && GameManager.GetPlayerManagerComponent()?.m_ItemInHands == hand.NativeEquippedItem
                && ResolveP5RifleSightGeometry(hand))
            {
                var visual = hand.NativeWeaponTransform;
                var rear = visual.TransformPoint(_p5RifleRearAperture);
                var front = visual.TransformPoint(_p5RifleFrontPost);
                var axis = (front-rear).normalized;
                var angle = before ? 7f : 5f;
                var lateral = before ? .030f : .020f;
                var forward = _xrWorldCamera.transform.forward;
                if (Vector3.Angle(forward,axis) <= (before ? 20f : 15f))
                {
                    bool Eye(Camera.StereoscopicEye eye)
                    {
                        var position = _xrWorldCamera.GetStereoViewMatrix(eye).inverse.MultiplyPoint(Vector3.zero);
                        if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z)) return false;
                        var delta = rear-position;
                        var behind = Vector3.Dot(delta,axis);
                        return behind >= .08f && behind <= .70f
                            && (delta-axis*behind).magnitude <= lateral
                            && Vector3.Angle(delta,axis) <= angle;
                    }
                    next = Eye(Camera.StereoscopicEye.Left) || Eye(Camera.StereoscopicEye.Right);
                }
            }
        }
        catch { next = false; }
        _p5RiflePhysicalAim = next;
        _p5RiflePhysicalAimPressed = next && !before;
        _p5RiflePhysicalAimReleased = before && !next;
        if (next != before && _p5RifleAimLogBudget-- > 0)
            LoggerInstance.Msg($"P5-RIFLE physical-aim frame={Time.frameCount} aligned={next} nativeAltFireOnly=True");
    }
}
