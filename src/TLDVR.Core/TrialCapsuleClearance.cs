using UnityEngine;

namespace TLDVR.Core
{
    internal static class TrialCapsuleClearance
    {
        internal static bool CanRestore(CharacterController controller, float originalRadius,
            Transform ownRoot, Collider[] overlaps)
        {
            if (!controller.enabled || controller.height < originalRadius * 2f) return false;
            var t = controller.transform;
            var scale = t.lossyScale;
            var centre = t.TransformPoint(controller.center);
            float radius = originalRadius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfHeight = .5f * controller.height * Mathf.Abs(scale.y);
            float segment = Mathf.Max(0f, halfHeight - radius);
            float skin = controller.skinWidth;
            // Allow floor contact already supported by the lower skin shell.
            var bottom = centre - t.up * Mathf.Max(0f, segment - skin - .005f);
            var top = centre + t.up * segment;
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius + skin,
                overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count >= overlaps.Length) return false;
            int ownLayer = controller.gameObject.layer;
            for (int i = 0; i < count; i++)
            {
                var hit = overlaps[i];
                if (hit == null || hit == controller || (ownRoot != null && hit.transform.IsChildOf(ownRoot))
                    || Physics.GetIgnoreLayerCollision(ownLayer, hit.gameObject.layer)
                    || Physics.GetIgnoreCollision(controller, hit)) continue;
                return false;
            }
            return true;
        }
    }
}
