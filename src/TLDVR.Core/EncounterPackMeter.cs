using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private Transform _packMeter;
    private Vector3 _packLocalPosition, _packLocalScale;
    private Quaternion _packLocalRotation;
    private bool _packMeterFault;
    private float _packReleaseAt;



    private void ReleasePackMeter()
    {
        if (_packMeter!=null)
        {
            _packMeter.localPosition=_packLocalPosition;
            _packMeter.localRotation=_packLocalRotation;
            _packMeter.localScale=_packLocalScale;
        }
        _packMeter=null;
        _packReleaseAt=0f;
    }

    // The animator, display preference, and actual UITexture stay with TLD.
    // Use the unfilled background as reference so depletion cannot move the bar.
    private void PlacePackMeter(Panel_HUD hud,Transform head,bool gameplay)
    {
        if (_packMeterFault) return;
        try
        {
            var owner=hud.m_MoraleMeterWidget;
            if (!gameplay || owner==null || !owner.gameObject.activeInHierarchy)
            {
                ReleasePackMeter();
                return;
            }
            // Native Visible can end before the last image. Allow the measured
            // fade, but never borrow an inactive widget on the basis of alpha.
            bool visible=hud.m_MoraleMeterState==Panel_HUD.MoraleMeterState.Visible;
            if (visible) _packReleaseAt=0f;
            else if (_packMeter==null) return;
            else if (_packReleaseAt==0f) _packReleaseAt=Time.unscaledTime+1.55f;
            else if (Time.unscaledTime>=_packReleaseAt)
            {
                ReleasePackMeter();
                return;
            }
            var back=hud.m_MoraleMeterBackground;
            var root=owner.transform;
            if (back==null || !back.transform.IsChildOf(root) || back.width<=0)
            {
                ReleasePackMeter();
                return;
            }
            bool opening=_packMeter!=root;
            if (opening)
            {
                ReleasePackMeter();
                _packMeter=root;
                _packLocalPosition=root.localPosition;
                _packLocalRotation=root.localRotation;
                _packLocalScale=root.localScale;
            }
            UpdateP5NoticeBodyFrame(head);
            // Match the notice heading so the morale bar cannot swing
            // into a damage row after the player turns their head.
            var facing=_p5NoticeBodyRotation;
            var target=_p5NoticeBodyOrigin+facing*new Vector3(0f,-.43f,1.22f);
            root.rotation=facing;
            var width=back.transform.TransformVector(Vector3.right*back.width).magnitude;
            if (!float.IsFinite(width) || width<.001f) {ReleasePackMeter();return;}
            var scale=.325f/width;
            if (Mathf.Abs(scale-1f)>.001f) root.localScale*=scale;
            var corners=back.worldCorners;
            root.position+=target-(corners[0]+corners[2])*.5f;
        }
        catch(System.Exception error)
        {
            _packMeterFault=true;
            ReleasePackMeter();
            LoggerInstance.Warning("Native pack display fallback. "+error.Message);
        }
    }
}
