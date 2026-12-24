using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly TurnPivot trialTurnPivot = new();
    private int trialStickLookFrame = -1;
    private int trialPivotSpace = -1;
    private int trialPivotSource;
    private Vector3 trialPivotShift, lastPivotFoot;
    private bool hadPivotFoot;

    private Vector3 TrialPivotShift => trialEnabled && !trialFault ? trialPivotShift : Vector3.zero;

    private void ApplyTrialTurnPivot(Camera source, Camera output, float nativeYaw, ref Vector3 roomHead,
        Vector3 nativeCameraArm, ref Vector3 basePosition)
    {
        if (!trialEnabled || trialFault)
            return;

        if (source == _worldCamera && output == _xrWorldCamera)
        {
            int sourceId = source.GetInstanceID();
            if (trialPivotSpace != _p5AppSpaceGeneration || trialPivotSource != sourceId)
            {
                ResetTrialTurnPivot();
                trialPivotSpace = _p5AppSpaceGeneration;
                trialPivotSource = sourceId;
            }

            bool turn = trialStickLookFrame >= 0 && Time.frameCount - trialStickLookFrame <= 2 && !_menuWasOpen && !_inspectModeActive;
            var point = ReviewGeometry.TurnPoint(
                new System.Numerics.Vector2(roomHead.x,roomHead.z),
                new System.Numerics.Vector2(nativeCameraArm.x,nativeCameraArm.z));
            var player=Il2Cpp.GameManager.GetPlayerTransform();
            var foot=player?player.position:basePosition;
            float walk=hadPivotFoot ? Vector3.ProjectOnPlane(foot-lastPivotFoot,Vector3.up).magnitude:0f;
            if(walk>1.5f)trialTurnPivot.Reset();
            lastPivotFoot=foot;hadPivotFoot=player;
            var shift = trialTurnPivot.Update(nativeYaw,point,turn,walk);
            var step = TurnPivot.NeutralStep(new System.Numerics.Vector2(roomHead.x,roomHead.z),walk,
                !turn && _sessionFocused && _leftControllerTracked && _leftControllerStick.sqrMagnitude > .09f &&
                !_menuWasOpen && !_inspectModeActive && !HasEncounterControl &&
                Mathf.Abs(roomHead.y) < .14f && shift.LengthSquared() < .0001f &&
                Mathf.Abs(source.transform.forward.y) < .55f &&
                (!_xrWorldCamera || Mathf.Abs(_xrWorldCamera.transform.forward.y)<.48f));
            if (step != System.Numerics.Vector2.Zero)
            {
                var advance = new Vector3(step.X,0f,step.Y);
                _trackingOriginPosition += _trackingOriginRotation * advance;
                roomHead -= advance;
            }
            trialPivotShift = new Vector3(shift.X, 0f, shift.Y);
        }

        if (output == _xrWorldCamera || output == _xrWeaponCamera || output == _globalRtCamera)
            basePosition += trialPivotShift;
    }

    private void ResetTrialTurnPivot()
    {
        trialTurnPivot.Reset();
        trialPivotShift = Vector3.zero;hadPivotFoot=false;
        trialPivotSpace = -1;
        trialPivotSource = 0;
    }
}
