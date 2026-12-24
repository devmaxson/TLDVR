using Il2Cpp;
using TLDVR.FullBodyTrial;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private CharacterController trialBodyCollider;
    private float trialOriginalRadius, trialWrittenRadius, trialNextCollisionRestore;
    private readonly Collider[] trialRestoreOverlap = new Collider[16];

    private void ApplyTrialBodyCollision()
    {
        try
        {
            var controller = PlayerManager.GetPlayerController();
            if (controller == trialBodyCollider) return;
            if (trialBodyCollider != null) ReleaseTrialBodyCollision();
            var player = GameManager.GetPlayerManagerComponent();
            if (controller == null || !controller.enabled || player == null || player.GetControlMode() != PlayerControlMode.Normal)
                return;
            if (controller.gameObject.name != "WorldView" || Mathf.Abs(controller.radius - .5f) > .002f)
                return;
            float radius = ArmFitMath.BodyRadius(trialRig.ShoulderSpan);
            if (controller.height <= radius * 2f) return;
            trialOriginalRadius = controller.radius;
            trialWrittenRadius = radius;
            trialBodyCollider = controller;
            trialNextCollisionRestore = 0f;
            controller.radius = radius;
            LoggerInstance.Msg($"FB156 collision avatar approach original={trialOriginalRadius:F3} current={controller.radius:F3} skin={controller.skinWidth:F3}");
        }
        catch (Exception error)
        {
            ReleaseTrialBodyCollision();
            LoggerInstance.Warning("FB157 collision fit: " + error.Message);
        }
    }

    private void RestoreTrialCollisionWhenClear()
    {
        var controller = trialBodyCollider;
        if (controller == null || !_sessionFocused || _menuWasOpen || Time.unscaledTime < trialNextCollisionRestore)
            return;
        trialNextCollisionRestore = Time.unscaledTime + .20f;
        try
        {
            if (Mathf.Abs(controller.radius - trialWrittenRadius) >= .002f)
            {
                trialBodyCollider = null;
                return;
            }
            if (TrialCapsuleClearance.CanRestore(controller, trialOriginalRadius,
                GameManager.GetPlayerObject()?.transform, trialRestoreOverlap)) ReleaseTrialBodyCollision();
        }
        catch (Exception error)
        {
            trialNextCollisionRestore = Time.unscaledTime + 2f;
            LoggerInstance.Warning("FB157 collision clearance: " + error.Message);
        }
    }

    private void ReleaseTrialBodyCollision()
    {
        var controller = trialBodyCollider;
        trialBodyCollider = null;
        try
        {
            if (controller != null && Mathf.Abs(controller.radius - trialWrittenRadius) < .002f)
                controller.radius = trialOriginalRadius;
        }
        catch (Exception error) { LoggerInstance.Warning("FB157 collision restore: " + error.Message); }
    }
}
