using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Cache one visible pickup renderer when selection changes. The label
    // and its clearance can move towards the viewer without lifting the dot.
    private Renderer pickupSurface;
    private void CachePickupSurface(GameObject target)
    {
        pickupSurface=null;
        if(woodReticle || !target || !target.GetComponent<GearItem>())return;
        float largest=0;
        foreach(var part in target.GetComponentsInChildren<Renderer>(false)){
            if(!part || !part.enabled || part.forceRenderingOff || !IsPhysicalContactVisualRenderer(part))continue;
            var size=part.bounds.size;
            if(size.x>.36f || size.y>.36f || size.z>.36f){pickupSurface=null;return;}
            if(size.sqrMagnitude<=largest)continue;
            largest=size.sqrMagnitude;
            pickupSurface=part;
        }
    }

    private Vector3 PickupReticlePoint(Transform holder,Vector3 eye)
    {
        if(pickupSurface && pickupSurface.enabled && pickupSurface.gameObject.activeInHierarchy){
            var box=pickupSurface.bounds;
            var toward=eye-box.center;
            if(toward.sqrMagnitude>.01f){
                toward.Normalize();
                if(box.IntersectRay(new Ray(eye,-toward),out var d) && d>.04f)
                    return holder.InverseTransformPoint(eye-toward*(d-.004f));
            }
        }
        return woodReticle ? Vector3.zero : new Vector3(0f,36f,0f);
    }

    private Transform hoverLabelOwner;
    private UISprite hoverBackdrop;
    private UILabel[] hoverLabels;
    private Collider[] hoverLabelSurfaces;
    private int hoverLabelTarget;
    private float hoverLabelLift,nextHoverLabelProbe;
    private bool containerClearance;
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
                hoverBackdrop=InterfaceManager.GetPanel<Panel_HUD>()?.m_HoverTextBG;
                hoverLabels=_hoverText.GetComponentsInChildren<UILabel>(true).ToArray();
                hoverLabelTarget=0;
            }
            // The dot/ring own the surface anchor. Bring the entire native
            // caption (including the background) 11 units closer as one group.
            // Wood already has a zero offset. Leave the ice layout untouched.
            float rise=woodReticle ? 0f : 11f;
            // Taller cooking prompts have a second line. Keep the top of
            // their native background below the dot even on a text change.
            if(visible && rise>0f){
                var backdrop=hoverBackdrop;
                if(backdrop && backdrop.isActiveAndEnabled)
                    rise=Mathf.Clamp(32f-.5f*backdrop.height,0f,rise);
            }
            var offset=Vector3.up*rise;
            if(_hoverText.localPosition!=offset)_hoverText.localPosition=offset;
            if(_hoverText.localScale!=Vector3.one)_hoverText.localScale=Vector3.one;
            float distance=Vector3.Distance(holder.position,eye);
            if(distance<.16f || !float.IsFinite(distance))return 0f;
            if(hoverLabelTarget!=id){
                hoverLabelTarget=id;
#if !WINTERMUTE
                containerClearance=_hoverTarget.GetComponentInParent<Container>()!=null || _hoverTarget.GetComponent<ContainerInteraction>()!=null;
#else
                containerClearance=_hoverTarget.GetComponentInParent<Container>()!=null;
#endif
                hoverLabelSurfaces=_hoverTarget.GetComponentsInChildren<Collider>(false)
                    .Where(x=>x && x.enabled && !x.isTrigger && !IsAuxiliaryGearCollider(x)).ToArray();
                nextHoverLabelProbe=0;
            }
            var now=Time.unscaledTime;
            bool labelChanged=visible!=hoverLabelWasVisible || !string.Equals(hoverLabelText,_lastNativeHoverText,StringComparison.Ordinal);
            bool refresh=labelChanged || nextHoverLabelProbe==0;
            if(refresh || (now>=nextHoverLabelProbe &&
               ((eye-hoverLabelEye).sqrMagnitude>.000225f ||
                (holder.position-hoverLabelAnchor).sqrMagnitude>.0001f)))
            {
                nextHoverLabelProbe=now+.10f;
                hoverLabelEye=eye;
                hoverLabelAnchor=holder.position;
                hoverLabelText=_lastNativeHoverText;
                hoverLabelWasVisible=visible;
                hoverLabelLift=0;
                if(refresh && visible && pickupSurface){
                    // The native panel can populate its text while the parent
                    // is still hidden. Refresh both widgets on the first visible
                    // frame, before measuring their world corners.
                    var hud=InterfaceManager.GetPanel<Panel_HUD>();
                    if(hud && hud.m_HoverTextObject==_hoverText.gameObject){
                        var name=hud.m_Label_ObjectName;
                        if(name && name.isActiveAndEnabled){
                            name.ProcessText();
                            name.MarkAsChanged();
                        }
                        var bg=hud.m_HoverTextBG;
                        if(bg && bg.isActiveAndEnabled)bg.MarkAsChanged();
                    }
                }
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
                if(containerClearance){
                    // The native fill and ring sit 36 UI units above the
                    // anchor. Check the ring edges even with no visible text.
                    Sample(holder.TransformPoint(new Vector3(-43,36,0)));
                    Sample(holder.TransformPoint(new Vector3(43,36,0)));
                    Sample(holder.TransformPoint(new Vector3(0,-7,0)));
                    Sample(holder.TransformPoint(new Vector3(0,79,0)));
                }
                if(visible)foreach(var label in hoverLabels){
                    if(!label || !label.isActiveAndEnabled || string.IsNullOrWhiteSpace(label.text))continue;
                    var corners=label.worldCorners;
                    if(corners==null || corners.Length!=4)continue;
                    for(int i=0;i<9;i++)
                        Sample(Vector3.Lerp(Vector3.Lerp(corners[0],corners[1],(i%3)*.5f),
                            Vector3.Lerp(corners[3],corners[2],(i%3)*.5f),(i/3)*.5f));
                }
            }
            float lift=hoverLabelLift+(containerClearance?.052f:visible?.009f:0f);
            if(visible && pickupSurface && pickupSurface.enabled){
                var b=pickupSurface.bounds;
                var dir=(holder.position-eye)/distance;
                var ext=b.extents;
                float depth=Mathf.Abs(dir.x)*ext.x+Mathf.Abs(dir.y)*ext.y+Mathf.Abs(dir.z)*ext.z;
                float front=Vector3.Dot(b.center-eye,dir)-depth;
                lift=Mathf.Max(lift,distance-front+.009f);
            }
            lift=Mathf.Clamp(lift,0f,Mathf.Max(0f,distance-.12f));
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
