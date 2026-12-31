#if !STORY
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Allow only the elapsed work earned by a loaded draw. Never write the
    // harvest counter, grant items, consume durability or change Time.timeScale.
    private static bool DrawHarvest(Panel_BodyHarvest __instance)
    {
        var c=Instance;
        var view=c?.cutView;
        if(view==null || view.Panel!=__instance || view.Fault)return true;
        try{
            var hit=view.Contact;
            if(!c.handTrial || c.viewOnly || !c._sessionStarted ||
               !__instance.IsHarvesting() || !__instance.m_TimeAccelerated ||
               hit==null || !hit.Carcass || !__instance.IsCurrent(hit.Carcass) ||
               __instance.m_TotalHarvestTimeSeconds<=0f){
                EndDraw(view);
                return true;
            }
            c.SelectHarvestTool(view,__instance.GetSelectedTool());
            if(!view.Blade || !view.Selected || !(view.Selected.CurrentHP>0f)){
                EndDraw(view);return true;
            }
            return c.WorkBlade(view,hit);
        }catch(Exception e){
            view.Fault=true;
            try{EndDraw(view);}catch{}
            c.LoggerInstance.Warning("P5-CUT original timer fallback "+e.Message);
            return true;
        }
    }

    private static void EndDraw(HarvestView view)
    {
        if(view==null)return;
        view.Hide?.Close();view.Hide=null;
        if(view.Goal==0)return;
        if(view.Paused && view.Panel && view.Panel.m_TimeAccelerated && view.Panel.IsHarvesting())
            GameManager.GetTimeOfDayComponent()?.SetDayLengthScale(view.Speed);
        view.Paused=false;view.Cuts=view.Goal=0;view.Stroke=default;
        view.HasLast=false;view.Resistance=default;
    }

    private static bool SawSurface(KnifeContact hit,Vector3 first,Vector3 last,out float depth,out Vector3 normal)
    {
        depth=-1f;
        normal=hit.Normal;
        var col=hit.Surface;
        var line=last-first;
        if(line.sqrMagnitude<.0001f || Mathf.Abs(Vector3.Dot(line.normalized,normal))>.60f)return false;
        // The middle of the stroke slides past the entry point. Follow the
        // working section, rather than testing an extrapolated plane at the tip.
        var tooth=Mathf.Clamp01(Vector3.Dot(hit.Entry-first,line)/line.sqrMagnitude);
        bool hasSurface=col && col.enabled && col.gameObject.activeInHierarchy;
        for(int i=-2;i<=2;++i){
            float along=tooth+.12f*i;
            if(along<0 || along>1)continue;
            var point=first+line*along;
            if((point-hit.Entry).sqrMagnitude>.20f*.20f)continue;
            var at=hit.Entry;var n=hit.Normal;
            if(hasSurface){
                if(!col.Raycast(new Ray(point+n*.23f,-n),out var local,.46f))continue;
                at=local.point;n=local.normal;
                if(Vector3.Dot(n,hit.Normal)<.35f)continue;
            }
            float d=Vector3.Dot(at-point,n);
            if(d<=depth)continue;
            depth=d;normal=n;
        }
        return depth>-.23f;
    }

    private bool WorkBlade(HarvestView view,KnifeContact hit)
    {
        var panel=view.Panel;
        float duration=panel.m_TotalHarvestTimeSeconds;
        if(view.Goal==0){
            view.Goal=Mathf.Clamp(Mathf.CeilToInt(duration/1.35f),3,9);
            if(view.Motion==HarvestMotion.Slice)view.Hide=new HideResponse();
            view.Speed=GameManager.GetTimeOfDayComponent().GetDayLengthScale();
            LoggerInstance.Msg($"P5-CUT strokes={view.Goal} duration={duration:F2} speed={view.Speed:F4} normal={panel.m_DayLengthScaleBeforeHarvest:F4}");
        }
        bool right=hit.Hand.Right;
        if(!_sessionFocused || !(right?_rightControllerTracked:_leftControllerTracked) || !view.Blade.activeInHierarchy ||
           Time.timeScale<=0f || view.Cuts>=view.Goal){
            view.Stroke=default;view.HasLast=false;view.Resistance=default;
            view.Hide?.React(hit,hit.Entry,hit.Normal,default,0,Time.unscaledDeltaTime);
        }
        else if(view.Cuts<view.Goal){
            var blade=view.Blade.transform;
            var middle=blade.TransformPoint(view.Middle);
            var first=blade.TransformPoint(view.First);
            var last=blade.TransformPoint(view.Last);
            var normal=hit.Normal;
            var origin=hit.Entry;
            // Keep the original carcass and the patch of hide that was
            // pierced. Some TLD panels disable their colliders temporarily.
            bool valid;
            float depth;
            Vector3 tangent;
            var sample=middle;
            if(view.Motion==HarvestMotion.Saw){
                // The two ends are 35 cm apart. Neither is necessarily above the
                // same part of the hide as the teeth actually making contact.
                valid=SawSurface(hit,first,last,out depth,out normal);
                sample=Vector3.ProjectOnPlane(middle-hit.Entry,hit.Normal);
                tangent=Vector3.ProjectOnPlane(last-first,hit.Normal).normalized;
            }else{
                bool knife=view.Motion==HarvestMotion.Slice;
                if(knife)sample=last;
                valid=Vector3.Distance(origin,sample)<.30f;
                var body=hit.Surface;
                if(valid && body && body.enabled && body.gameObject.activeInHierarchy){
                    valid=body.Raycast(new Ray(sample+normal*.27f,-normal),out var local,.52f);
                    if(valid){normal=local.normal;origin=local.point;}
                }
                // The tip itself must cross the hide. A pressed handle
                // or the heel of an upward-pointing knife cannot score.
                depth=Vector3.Dot(origin-sample,normal);
                var edge=Vector3.ProjectOnPlane(last-first,normal);
                tangent=edge.normalized;
                if(knife){
                    // With the tip straight down, the spine has no projection.
                    // In that case the blade plane still gives a draw axis.
                    if(edge.sqrMagnitude<.0004f)tangent=Vector3.Cross(blade.up,normal).normalized;
                    valid &= tangent.sqrMagnitude>.5f && Vector3.Dot((last-first).normalized,normal)<=-.28f;
                    sample=Vector3.ProjectOnPlane(last-hit.Entry,hit.Normal);
                }
            }
            // The whole hand follows, so the handle stays in the fingers.
            // Resist side slip more than a pull along the cutting edge.
            var force=Vector3.zero;
            var traction=Vector3.zero;
            float dt=Time.unscaledDeltaTime;
            if(valid && view.HasLast && dt>.001f && dt<.085f && depth>.002f && depth<.159f){
                var slide=Vector3.ProjectOnPlane((middle-view.PreviousMiddle)/dt,normal);
                var along=Vector3.Dot(slide,tangent)*tangent;
                traction=along;
                var drag=Vector3.ClampMagnitude(.011f*along+.026f*(slide-along),.012f);
                force=Vector3.ClampMagnitude(normal*Mathf.Max(0,depth-.037f)*.45f-drag,.019f);
            }
            view.Hide?.React(hit,last,normal,traction,valid && depth<.159f?depth:0,dt);
            view.PreviousMiddle=middle;view.HasLast=valid;
            view.Resistance=Vector3.Lerp(view.Resistance,force,1-Mathf.Exp(-36*dt));
            bool loaded=view.Stroke.Loaded;
            if(view.Stroke.Sample(valid,ToNumerics(sample),ToNumerics(tangent),depth,Time.unscaledTime,view.Motion)){
                ++view.Cuts;
                LoggerInstance.Msg($"P5-CUT draw={view.Cuts} depth={depth:F3} progress={panel.m_HarvestTimeSeconds:F2}");
                PulseControllerHaptics(right,view.Motion==HarvestMotion.Chop?.41f:.26f,.038f);
            }else if(!loaded && view.Stroke.Loaded)PulseControllerHaptics(right,.16f,.028f);
        }
        bool wait=view.Cuts<view.Goal && panel.m_HarvestTimeSeconds>=duration*view.Cuts/view.Goal;
        if(wait!=view.Paused){
            GameManager.GetTimeOfDayComponent().SetDayLengthScale(wait?panel.m_DayLengthScaleBeforeHarvest:view.Speed);
            view.Paused=wait;
        }
        return !wait;
    }
}
#endif
