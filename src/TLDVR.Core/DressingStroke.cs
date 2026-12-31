using System.Numerics;
namespace TLDVR.Core;

internal enum HarvestMotion { Slice, Chop, Saw }

// Contact alone never arms a cut. A knife must approach from clear air,
// penetrate the hide and travel along it before it can earn work again.
internal struct DressingStroke
{
    internal const float Pierce=.045f;
    private const float Sustain=.032f;
    private bool armed,locked,valid,clear,reverseSaw,approaching;
    private Vector3 previous,start,axis;
    private float last,path,entry,air,priorDepth,nextEntry;
    internal bool Loaded=>armed && !locked;
    internal bool Sample(bool contact,Vector3 tip,Vector3 tangent,float depth,float now,HarvestMotion kind=HarvestMotion.Slice)
    {
        if(!float.IsFinite(tip.LengthSquared()+tangent.LengthSquared()+depth+now)){
            this=default;return false;
        }
        if(valid && (now<last || now-last>.16f || Vector3.DistanceSquared(tip,previous)>.19f*.19f))
            this=default;
        float dt=now-last;
        float speed=valid && dt>.00001f?(depth-priorDepth)/dt:0;
        var delta=tip-previous;
        previous=tip;priorDepth=depth;last=now;valid=true;
        if(!contact || depth>.159f){approaching=reverseSaw=armed=clear=false;air=0;return false;}
        if(depth<-.024f){
            approaching=reverseSaw=locked=armed=false;clear=true;air=Math.Max(air,-depth);
            return false;
        }
        if(locked)return false;
        if(!armed){
            if(depth<.003f || now<nextEntry)return false;
            if(kind==HarvestMotion.Chop){
                if(!clear || air<.085f || speed<.32f){clear=false;return false;}
                nextEntry=now+.25f;locked=true;return true;
            }
            if(tangent.LengthSquared()<.12f)return false;
            if(kind!=HarvestMotion.Saw){
                if(!approaching){
                    if(!clear || air<.038f || speed<.12f){clear=false;return false;}
                    clear=false;approaching=true;entry=now;
                }
                // Do not bank any lateral distance until the point is seated.
                if(now-entry>.36f || speed<-.12f){approaching=false;return false;}
                if(depth<Pierce)return false;
                approaching=false;
            }
            start=tip;axis=Vector3.Normalize(tangent);path=0;entry=now;armed=true;
            return false;
        }
        if(depth<-.002f || kind==HarvestMotion.Slice && depth<Sustain){reverseSaw=armed=false;return false;}
        path+=delta.Length();
        float draw=Math.Abs(Vector3.Dot(tip-start,axis));
        if(kind==HarvestMotion.Saw){
            // After a stroke follow the turning point. Pushing farther in
            // the same direction is still one pass, even with hand tremor.
            float advance=Vector3.Dot(tip-start,axis);
            if(reverseSaw && advance<0){
                start=tip;path=0;entry=now;return false;
            }
            if(draw<.086f || draw<path*.68f || now-entry<.085f)return false;
            if(advance>0)axis=-axis;
            reverseSaw=true;
            start=tip;entry=now;path=0;
            return true;
        }
        if(depth<Sustain || draw<.095f || draw<path*.58f || now-entry<.10f)return false;
        nextEntry=now+.25f;locked=true;return true;
    }
}
