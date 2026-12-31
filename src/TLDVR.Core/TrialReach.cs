using System;
using System.Collections.Generic;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class TrialStickSurface
    {
        internal GearItem Gear;
        internal P5SurfaceIndex Surface;
        internal Collider[] Solids;
        internal Vector3 Centre, Axis;
    }

    private readonly Dictionary<int, TrialStickSurface> trialStickSurfaces = new();
    private readonly float[] trialNextGripNote = new float[2];
    private const float TrialStickTolerance = .010f;

    private bool TryTrialStickContact(GearItem gear, MotionHandVisual visual, Bounds visible,
        out Vector3 point, out float distance, out int samples, out float span, bool transfer=false)
    {
        point = default;
        distance = float.PositiveInfinity;
        samples = 0;
        span = 0;
        if (gear == null || visual?.HandObject == null || PrecisionRound(gear)) return false;
        var grip = visual.Right ? _rightGripButton : _leftGripButton;
        var hand = visual.Right ? _rightPhysicalGrab : _leftPhysicalGrab;
        int id = SafeInstanceId(gear);
        if (!grip.Held || (!transfer && hand.GripIntentUntil < Time.realtimeSinceStartup && hand.ContactGripItemId != id))
            return false;
        if(transfer) { /* held meshes remain valid even if TLD disabled the colliders */ }
        else if (SafeGearName(gear, null) == "GEAR_Stick")
        {
            if (!trialEnabled || trialFault) return false;
        }
        else if (!CanGripLooseSurface(gear) && !FreeEdgePickup(gear) && !KeepTouchedPose(gear,hand,GripProfiles.Resolve(gear.name))) return false;

        try
        {
            var handSpace = visual.HandObject.transform;
            var gearSpace = gear.transform;
            var scale = gearSpace.lossyScale;
            float step = Mathf.Min(Mathf.Abs(scale.x), Mathf.Min(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            if (step < .0001f) return false;

            var closestCandidate = visible.ClosestPoint(handSpace.position);
            if ((closestCandidate - handSpace.position).sqrMagnitude > .19f * .19f) return false;

            var entry = CachedGripSurface(gear, id);
            // For non-readable models (including both train levers), reuse only
            // the actual solid shapes, never the object's root or its padded AABB.
            if (entry.Surface == null && !transfer) return false;
            if (entry.Surface == null && entry.Solids == null) {
                var solids = new List<Collider>();
                foreach (var shape in gear.GetComponentsInChildren<Collider>(false))
                    if (shape && !shape.isTrigger && !IsAuxiliaryGearCollider(shape) &&
                        IsDynamicRigidbodyCompatibleCollider(shape)) solids.Add(shape);
                entry.Solids=solids.ToArray();
            }

            var handToWorld=handSpace.localToWorldMatrix;
            var worldToGear=gearSpace.worldToLocalMatrix;
            var gearToWorld=gearSpace.localToWorldMatrix;
            var first = Vector3.zero;
            foreach (int index in visual.ContactVertexIndices)
            {
                if ((uint)index >= visual.WorkingVertices.Length) continue;
                var handPoint = handToWorld.MultiplyPoint3x4(visual.WorkingVertices[index]);
                if (visible.SqrDistance(handPoint) > TrialStickTolerance * TrialStickTolerance) continue;
                float delta;
                if (entry.Surface!=null) {
                    if(!entry.Surface.Nearest(NV(worldToGear.MultiplyPoint3x4(handPoint)),
                        TrialStickTolerance / step, out var surface)) continue;
                    delta=Vector3.Distance(gearToWorld.MultiplyPoint3x4(UV(surface)), handPoint);
                    if (delta > TrialStickTolerance) continue;
                } else {
                    delta=float.PositiveInfinity;
                    foreach(var solid in entry.Solids) {
                        if(!solid || !solid.gameObject.activeInHierarchy)continue;
                        var t=solid.transform;
                        var near=Physics.ClosestPoint(handPoint,solid,t.position,t.rotation);
                        delta=Mathf.Min(delta,Vector3.Distance(near,handPoint));
                    }
                    if(delta>.005f)continue;
                }
                if (delta < distance) { distance = delta; point = handPoint; }
                if (samples++ == 0) first = handPoint;
                else span = Mathf.Max(span, Vector3.Distance(first, handPoint));
            }

            return ThinPickup(gear.name) ? samples >= 2 && span >= .005f :
                samples >= PhysicalGrabMinimumContactSamples && span >= PhysicalGrabMinimumContactSpan;
        }
        catch
        {
            // Unavailable render data leaves the established collider fallback in charge.
            samples = 0;
            span = 0;
            return false;
        }
    }


    private TrialStickSurface CachedGripSurface(GearItem gear, int id)
    {
        if (trialStickSurfaces.TryGetValue(id, out var entry) && entry.Gear == gear) return entry;
        if (trialStickSurfaces.Count >= 16) trialStickSurfaces.Clear();
        entry = new TrialStickSurface { Gear = gear };
        entry.Surface = BuildWoodSurface(gear.transform, out entry.Centre, out entry.Axis);
        trialStickSurfaces[id] = entry;
        return entry;
    }

    private bool TrySeatTrialStick(PhysicalHandGrabState hand, Transform anchor, GearItem gear)
    {
        if (!trialEnabled || !trialFull || trialFault || SafeGearName(gear, null) != "GEAR_Stick"
            || GetGripCalibrationPose(gear, hand.Right, false) != null) return false;
        var visual = _motionHandVisuals.Find(item => item.Right == hand.Right && item.HasNativePalmFrame
            && IsGameObjectActive(item.HandObject));
        if (visual == null) return false;
        int id = SafeInstanceId(gear);
        var source = CachedGripSurface(gear, id);
        if (source.Surface == null || source.Axis.sqrMagnitude < .5f) return false;
        var attached = visual.HandObject.transform;
        var frame = gear.transform;
        var palm = GripProfiles.Resolve(gear.name, false).PalmPosition(hand.Right);
        var originalAxis = frame.TransformVector(source.Axis).normalized;
        var fingerAxis = attached.TransformDirection(visual.NativePalmAcross).normalized;
        if (Vector3.Dot(originalAxis, fingerAxis) < 0f) fingerAxis = -fingerAxis;
        var localHand = frame.InverseTransformPoint(anchor.TransformPoint(palm));
        var station = source.Centre + source.Axis * Mathf.Clamp(Vector3.Dot(localHand - source.Centre, source.Axis), -.12f, .12f);
        var rotation = Quaternion.FromToRotation(originalAxis, fingerAxis) * frame.rotation;
        var inverse = Quaternion.Inverse(anchor.rotation);
        hand.RotationOffset = inverse * rotation;
        hand.PositionOffset = palm - inverse * (rotation * Vector3.Scale(station, frame.lossyScale));
        if (trialStickSeats++ < 12)
            LoggerInstance.Msg($"FB178 stick right={hand.Right} before={Vector3.Angle(originalAxis, fingerAxis):F1} axis={fingerAxis} station={station}");
        return true;
    }

    private int trialStickSeats;

    // Identify natural harvest wood by its native interaction and yield.
    // The branch uses a trigger. The fallen limb has a long solid collider.
    private static bool HarvestWood(BreakDown wood)
    {
#if !WINTERMUTE
        if(!wood || !wood.isActiveAndEnabled || !wood.IsEnabled || wood.EditModeDestroyOnly ||
           wood.m_CorpseRemoval || !wood.CanInteract) return false;
#else
        if(!wood || !wood.CanInteract)return false;
#endif
        string key=wood.name;
        if(!key.StartsWith("INTERACTIVE_Branch",StringComparison.OrdinalIgnoreCase) &&
           !key.StartsWith("INTERACTIVE_Limb",StringComparison.OrdinalIgnoreCase))return false;
        var yieldItems=wood.m_YieldObject;
        if(yieldItems==null)return false;
        foreach(var item in yieldItems)
            if(item && item.name is ("GEAR_Softwood" or "GEAR_Hardwood" or "GEAR_Stick"))return true;
        return false;
    }

    private bool woodReticle;
    private Transform touchingWood;
    private Vector3 previousWoodTouch;

    private bool TryWoodPoint(GameObject obj,Vector3 eye,out Vector3 location,out Collider picked)
    {
        location=default;
        picked=null;
        if(obj.name=="GEAR_Stick" && obj.GetComponent<GearItem>() is {} gear && gear &&
           TryGetGearWorldVisualBounds(gear,out var visible))
        {
            location=visible.center;
            var surface=CachedGripSurface(gear,SafeInstanceId(gear)).Surface;
            if(surface!=null && surface.Nearest(NV(gear.transform.InverseTransformPoint(location)),1f,out var p))
                location=gear.transform.TransformPoint(UV(p));
            return true;
        }
        if(!HarvestWood(obj.GetComponent<BreakDown>()))return false;
        var hand=obj==_rightHandInteractionTarget && (obj!=_leftHandInteractionTarget || _activeWorldInteractionRight)
            ? _rightControllerAnchor : obj==_leftHandInteractionTarget ? _leftControllerAnchor : null;
        var ray=new Ray(eye,_xrWorldCamera?_xrWorldCamera.transform.forward:Vector3.forward);
        float best=float.PositiveInfinity;
        foreach(var part in obj.GetComponentsInChildren<Collider>(false))
        {
            if(!part || !part.enabled)continue;
            var centre=part.bounds.center;
            Vector3 spot;
            if(hand){
                var toward=hand.position-eye;
                spot=part.Raycast(new Ray(eye,toward.normalized),out var hit,toward.magnitude+.14f) ?
                    hit.point : GetSupportedColliderClosestPoint(part,hand.position);
            }else if(part.Raycast(ray,out var aim,3f))spot=aim.point;
            else{
                var toward=centre-eye;
                spot=part.Raycast(new Ray(eye,toward.normalized),out var mid,toward.magnitude+.1f) ?
                    mid.point : centre;
            }
            float d=(spot-(hand?hand.position:eye)).sqrMagnitude;
            if(d>=best)continue;
            best=d;location=spot;picked=part;
        }
        if(!picked)return false;
        // The native branch trigger is padded. Project the indicator onto
        // the wood triangles where the installed model exposes a readable mesh.
        var id=obj.GetInstanceID();
        if(!_woodSurfaces.TryGetValue(id,out var cached) || cached.owner!=obj)
        {
            if(_woodSurfaces.Count>=12)_woodSurfaces.Clear();
            cached=(obj,BuildWoodSurface(obj.transform,out _,out _));
            _woodSurfaces[id]=cached;
        }
        if(cached.index!=null && cached.index.Nearest(NV(obj.transform.InverseTransformPoint(location)),2f,out var near))
            location=obj.transform.TransformPoint(UV(near));
        else if(picked.isTrigger)
        {
            var box=picked.TryCast<BoxCollider>();
            if(box){
                var local=box.transform.InverseTransformPoint(location)-box.center;
                var extent=box.size;
                if(extent.x>extent.y && extent.x>extent.z){local.y=0;local.z=0;}
                else if(extent.z>extent.y){local.x=0;local.y=0;}
                else{local.x=0;local.z=0;}
                location=box.transform.TransformPoint(box.center+local);
            }
        }
        return true;
    }
    private readonly Dictionary<int,(GameObject owner,P5SurfaceIndex index)> _woodSurfaces=new();

    private P5SurfaceIndex BuildWoodSurface(Transform gear, out Vector3 centre, out Vector3 axis)
    {
        centre = default;
        axis = default;
        var triangles = new List<P5SupportTriangle>();
        foreach (var filter in gear.GetComponentsInChildren<MeshFilter>(false))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            var mesh = filter.sharedMesh;
            if (renderer == null || !renderer.enabled || mesh?.isReadable != true) continue;
            if (mesh.vertexCount > 6000 || triangles.Count > 5000) return null;
            var transform = gear.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            var indices = mesh.triangles;
            if (triangles.Count + indices.Length / 3 > 5000) return null;
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                var a = transform.MultiplyPoint3x4(vertices[indices[i]]);
                var b = transform.MultiplyPoint3x4(vertices[indices[i + 1]]);
                var c = transform.MultiplyPoint3x4(vertices[indices[i + 2]]);
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b);
                bounds.Encapsulate(c);
                triangles.Add(new P5SupportTriangle { A = a, B = b, C = c, Bounds = bounds });
            }
        }

        if (triangles.Count == 0) return null;
        foreach (var triangle in triangles) centre += triangle.A + triangle.B + triangle.C;
        centre /= 3 * triangles.Count;
        foreach (var triangle in triangles)
            if ((triangle.A - centre).sqrMagnitude > axis.sqrMagnitude) axis = triangle.A - centre;
        axis.Normalize();
        // Power iteration on the actual installed branch geometry, once per item.
        for (int pass = 0; pass < 5; pass++)
        {
            var next = Vector3.zero;
            foreach (var triangle in triangles)
            {
                var a = triangle.A - centre;
                var b = triangle.B - centre;
                var c = triangle.C - centre;
                next += a * Vector3.Dot(a, axis) + b * Vector3.Dot(b, axis) + c * Vector3.Dot(c, axis);
            }
            if (next.sqrMagnitude <= 1e-12f) break;
            axis = next.normalized;
        }
        return new P5SurfaceIndex(triangles.ToArray());
    }

    private void RecordTrialGripEdge(PhysicalHandGrabState hand, Transform anchor, GearItem candidate)
    {
        int side = hand.Right ? 1 : 0;
        float now = Time.unscaledTime;
        if (now < trialNextGripNote[side]) return;
        trialNextGripNote[side] = now + .9f;
        var visual = _motionHandVisuals.Find(item => item.Right == hand.Right && IsGameObjectActive(item.HandObject));
        float lowest = anchor.position.y;
        if (visual?.HandObject != null)
        {
            var basis = visual.HandObject.transform.localToWorldMatrix;
            foreach (int index in visual.ContactVertexIndices)
                if ((uint)index < visual.WorkingVertices.Length)
                    lowest = Mathf.Min(lowest, basis.MultiplyPoint3x4(visual.WorkingVertices[index]).y);
        }
        float gap = float.NaN;
        if (Physics.Raycast(anchor.position + Vector3.up * .07f, Vector3.down, out var hit, .55f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            gap = lowest - hit.point.y;
        string clearance = float.IsFinite(gap) ? gap.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) : "unmeasured";
        LoggerInstance.Msg($"FB155 grip hand={side} candidate={SafeGearName(candidate, null)} touch={hand.TouchingItemId} clearance={clearance}");
    }

    private CharacterController trialGroundController;
    private int trialGroundPlayer, trialGroundGeneration;
    private float trialGroundNext, trialGroundBias, trialGroundGoal;
    private int trialGroundFrame = -1;
    private bool trialGroundMeasured;
    private Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> trialGroundHits;
    private float trialMeasureNext;
    private Vector3 trialPositionAtMeasure;
    private int trialObstacleSamples, trialArmSamples;

    private void RecordTrialBodyGeometry(Transform player)
    {
        float now = Time.unscaledTime;
        if (now < trialMeasureNext || !TrialGameplayInput()) return;
        bool havePrevious = trialMeasureNext > 0;
        trialMeasureNext = now + .35f;
        var pos = player.position;
        float movement = Vector3.ProjectOnPlane(pos - trialPositionAtMeasure, Vector3.up).magnitude;
        trialPositionAtMeasure = pos;

        var controller = trialGroundController;
        if (havePrevious && controller?.isGrounded == true && trialObstacleSamples < 12
            && _leftControllerStick.y > .7f && movement < .035f)
        {
            var center = controller.bounds.center;
            var forward = Vector3.ProjectOnPlane(_xrWorldCamera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude > .5f && Physics.Raycast(center, forward, out var hit, 1.1f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider != null && hit.collider != controller && !hit.collider.transform.IsChildOf(player))
            {
                trialObstacleSamples++;
                var radius = controller.radius * Mathf.Max(Mathf.Abs(controller.transform.lossyScale.x),
                    Mathf.Abs(controller.transform.lossyScale.z));
                LoggerInstance.Msg($"FB155 obstacle collider={hit.collider.GetType().Name} name={hit.collider.name} ray={hit.distance:F3} radius={radius:F3} skin={controller.skinWidth:F3} advance={movement:F3}");
            }
        }

        if (trialArmSamples >= 12 || !_leftControllerTracked || !_rightControllerTracked
            || _leftControllerAnchor == null || _rightControllerAnchor == null) return;
        var left = _leftControllerAnchor.position;
        var right = _rightControllerAnchor.position;
        var span = Vector3.Distance(left, right);
        if (span < 1.08f || Mathf.Abs(left.y - right.y) > .11f) return;
        trialArmSamples++;
        var shoulders = new[] { trialRig.Joint(2), trialRig.Joint(5) };
        var elbows = new[] { trialRig.Joint(3), trialRig.Joint(6) };
        var hands = trialWardrobe.Actor.hands;
        var lw = trialRig.Joint(hands[0].wrist).position;
        var rw = trialRig.Joint(hands[1].wrist).position;
        var l = Vector3.Angle(elbows[0].position - shoulders[0].position, lw - elbows[0].position);
        var r = Vector3.Angle(elbows[1].position - shoulders[1].position, rw - elbows[1].position);
        LoggerInstance.Msg($"FB155 arms controllers={span:F3} shoulders={Vector3.Distance(shoulders[0].position, shoulders[1].position):F3} eyeAboveShoulder={( _xrWorldCamera.transform.position.y - (shoulders[0].position.y + shoulders[1].position.y) * .5f):F3} elbowFlex={l:F1}/{r:F1} reachError={trialRig.ReachError:F3}");
    }

    private Vector3 TrialVisualFooting(Transform player)
    {
        RefreshTrialSupportFloor(player);
        return player.position + Vector3.up * trialGroundBias;
    }

    // Shared by both view tracking and visual footing. Respect the native
    // capsule for movement and sample only its nearby walkable support.
    private void RefreshTrialSupportFloor(Transform player)
    {
        if (player == null || trialGroundFrame == Time.frameCount) return;
        trialGroundFrame = Time.frameCount;
        int id = player.GetInstanceID();
        if (id != trialGroundPlayer || trialGroundGeneration != _p5AppSpaceGeneration)
        {
            trialGroundPlayer = id;
            trialGroundGeneration = _p5AppSpaceGeneration;
            trialGroundController = PlayerManager.GetPlayerController();
            trialGroundNext = 0f;
            trialGroundBias = trialGroundGoal = 0f;
            trialGroundMeasured = false;
        }
        if (trialGroundController?.isGrounded != true)
        {
            trialGroundMeasured = false;
            return;
        }
        var pos = player.position;
        if (Time.unscaledTime >= trialGroundNext)
        {
            trialGroundNext = Time.unscaledTime + .10f;
            trialGroundGoal = 0f;
            var centre = trialGroundController.bounds.center;
            var check = new Vector3(centre.x, pos.y, centre.z);
            var hits = trialGroundHits ??= new(12);
            int count = Physics.RaycastNonAlloc(check + Vector3.up * .25f, Vector3.down,
                hits, .60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float ground = float.NegativeInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = hits[i];
                var collider = hit.collider;
                if (collider == null || collider == trialGroundController || collider.transform.IsChildOf(player)
                    || hit.normal.y < .87f || Mathf.Abs(hit.point.y - pos.y) > .16f
                    || collider.GetComponentInParent<GearItem>() != null) continue;
                ground = Mathf.Max(ground, hit.point.y);
            }
            trialGroundMeasured = float.IsFinite(ground);
            if (trialGroundMeasured) trialGroundGoal = ground - pos.y;
        }
        trialGroundBias = Mathf.MoveTowards(trialGroundBias, trialGroundGoal, .75f * Time.unscaledDeltaTime);
    }
}
