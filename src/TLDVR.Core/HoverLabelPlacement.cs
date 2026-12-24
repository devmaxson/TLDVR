using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private Transform hoverLabelOwner;
    private UILabel[] hoverLabels;
    private Collider[] hoverLabelSurfaces;
    private int hoverLabelTarget;
    private float hoverLabelLift,nextHoverLabelProbe;
    private Vector3 hoverLabelEye,hoverLabelAnchor;
    private string hoverLabelText;
    private bool hoverLabelWasVisible;

    // Calculate a common clearance for the complete interaction indicator.
    // The original depth-tested material still respects body/hand occlusion.
    private float PlaceHoverLabel(Transform holder,Vector3 eye,int id,bool visible)
    {
        if(!_hoverText || !holder)return 0f;
        // The fishing hole has a native interaction volume above its visible
        // snow imprint. It is not a solid foreground surface. Raycasting that
        // volume moved the entire label/reticle nearly a metre towards the
        // viewer, separating its binocular depth from the actual hole.
        if(holeCaption){
            hoverLabelTarget=0;
            hoverLabelLift=0f;
            nextHoverLabelProbe=0f;
            if(_hoverText.localPosition!=Vector3.zero)_hoverText.localPosition=Vector3.zero;
            if(_hoverText.localScale!=Vector3.one)_hoverText.localScale=Vector3.one;
            return 0f;
        }
        try{
            if(_hoverText!=hoverLabelOwner){
                hoverLabelOwner=_hoverText;
                hoverLabels=_hoverText.GetComponentsInChildren<UILabel>(true).ToArray();
                hoverLabelTarget=0;
            }
            float distance=Vector3.Distance(holder.position,eye);
            if(distance<.16f || !float.IsFinite(distance))return 0f;
            if(hoverLabelTarget!=id){
                hoverLabelTarget=id;
                hoverLabelSurfaces=_hoverTarget.GetComponentsInChildren<Collider>(false)
                    .Where(x=>x && x.enabled && !x.isTrigger && !IsAuxiliaryGearCollider(x)).ToArray();
                nextHoverLabelProbe=0;
            }
            var now=Time.unscaledTime;
            bool labelChanged=visible!=hoverLabelWasVisible || !string.Equals(hoverLabelText,_lastNativeHoverText,StringComparison.Ordinal);
            if(now>=nextHoverLabelProbe &&
               (labelChanged || (eye-hoverLabelEye).sqrMagnitude>.000225f ||
                (holder.position-hoverLabelAnchor).sqrMagnitude>.0001f || nextHoverLabelProbe==0))
            {
                nextHoverLabelProbe=now+.10f;
                hoverLabelEye=eye;
                hoverLabelAnchor=holder.position;
                hoverLabelText=_lastNativeHoverText;
                hoverLabelWasVisible=visible;
                _hoverText.localPosition=Vector3.zero;
                _hoverText.localScale=Vector3.one;
                hoverLabelLift=0;
                void Sample(Vector3 point){
                    var toward=point-eye;
                    float length=toward.magnitude;
                    if(length<.01f || !float.IsFinite(length))return;
                    var ray=new Ray(eye,toward/length);
                    foreach(var surface in hoverLabelSurfaces){
                        if(!surface || !surface.enabled || !surface.gameObject.activeInHierarchy)continue;
                        if(surface.Raycast(ray,out var hit,length) && hit.distance>0)
                            hoverLabelLift=Mathf.Max(hoverLabelLift,distance*(1f-hit.distance/length)+.006f);
                    }
                }
                Sample(holder.position);
                if(visible)foreach(var label in hoverLabels){
                    if(!label || !label.isActiveAndEnabled || string.IsNullOrWhiteSpace(label.text))continue;
                    var corners=label.worldCorners;
                    if(corners==null || corners.Length!=4)continue;
                    for(int i=0;i<9;i++)
                        Sample(Vector3.Lerp(Vector3.Lerp(corners[0],corners[1],(i%3)*.5f),
                            Vector3.Lerp(corners[3],corners[2],(i%3)*.5f),(i/3)*.5f));
                }
            }
            float lift=Mathf.Clamp(hoverLabelLift,0f,Mathf.Max(0f,distance-.18f));
            if(_hoverText.localPosition!=Vector3.zero)_hoverText.localPosition=Vector3.zero;
            if(_hoverText.localScale!=Vector3.one)_hoverText.localScale=Vector3.one;
            return lift;
        }catch(Exception){
            // A changing panel or destroyed native shape cannot block input.
            hoverLabelTarget=0;
            hoverLabelLift=0;
            nextHoverLabelProbe=0;
            if(_hoverText){
                _hoverText.localPosition=Vector3.zero;
                _hoverText.localScale=Vector3.one;
            }
            return 0f;
        }
    }
}
