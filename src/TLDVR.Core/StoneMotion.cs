using System.Numerics;
namespace TLDVR.Core;

// Grip poses are tracking-space samples. Ignore duplicate positions between
// tracking updates, and measure elapsed time instead of counting Unity frames.
internal sealed class StoneMotion
{
    private readonly Vector3[] points=new Vector3[32];
    private readonly float[] times=new float[32];
    private int count,head;
    internal void Clear(){count=head=0;}
    internal void Add(Vector3 position,float now)
    {
        if(!float.IsFinite(position.LengthSquared()) || !float.IsFinite(now)){Clear();return;}
        if(count>0){
            float delta=now-times[head];
            float move=Vector3.DistanceSquared(points[head],position);
            if(delta<0 || delta>.14f || move>.36f)Clear();
            else if(move<.00000025f || delta<.001f)return;
        }
        head=(head+1)%points.Length;
        points[head]=position;
        times[head]=now;
        if(count<points.Length)count++;
    }
    // While deliberately sighting, the stroke confirms intent, not strength.
    // Two distinct forward segments are required even at low tracking rates.
    internal bool ConfirmAim(float now,Vector3 direction)
    {
        if(count<3 || now<times[head] || now-times[head]>.08f || !float.IsFinite(now))return false;
        int previous=(head-1+points.Length)%points.Length;
        var last=points[head]-points[previous];
        if(Vector3.Dot(last,direction)<=0)return false;
        for(int i=2;i<count;i++){
            int old=(head-i+points.Length)%points.Length;
            float dt=times[head]-times[old];
            if(dt>.24f)return false;
            var stroke=points[head]-points[old];
            float distance=stroke.Length();
            if(distance<.08f || dt<.035f)continue;
            return Vector3.Dot(points[previous]-points[old],direction)>0 &&
                StoneGesture.ForwardStroke(distance/dt,Vector3.Dot(stroke,direction)/distance);
        }
        return false;
    }
    internal Vector3 Release(float now)
    {
        if(count<3 || now<times[head] || now-times[head]>.075f)return default;
        // An intentional stroke must span at least two tracking updates.
        // Prefer a short window to preserve direction through the release.
        for(int i=2;i<count;i++){
            int old=(head-i+points.Length)%points.Length;
            float dt=times[head]-times[old];
            if(dt<.055f)continue;
            if(dt>.115f)return default;
            var stroke=points[head]-points[old];
            float speed=stroke.Length()/dt;
            if(speed<1.15f || speed>13f)return default;
            var recent=points[head]-points[(head+points.Length-1)%points.Length];
            if(Vector3.Dot(recent,stroke)<0 && recent.LengthSquared()>.0001f)return default;
            return stroke/dt;
        }
        return default;
    }
}

// Eye-relative height works seated and standing. Separate entry and exit
// thresholds let the free hand move through the aim without flicker.
internal struct StoneGesture
{
    internal static bool ForwardStroke(float speed,float cosine) =>
        speed>=.68f && speed<=13f && cosine>=.5f && cosine<=1.001f;
    private bool active,right;
    private float last;
    internal bool Advance(bool side,float forward,float height,float lateral,float alignment,float now)
    {
        if(!float.IsFinite(forward+height+lateral+alignment+now) || now<last || now-last>.18f || side!=right)
            this=default;
        right=side;last=now;
        if(!float.IsFinite(forward+height+lateral+alignment+now) || forward<(active ? .24f:.33f) ||
            height<-.27f || height>.48f ||
            MathF.Abs(lateral)>(active ? .43f:.33f) || alignment<(active ? .56f:.70f)){
            active=false;
            return false;
        }
        
        return active=true;
    }
}
