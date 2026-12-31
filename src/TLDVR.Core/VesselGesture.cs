using System.Numerics;
namespace TLDVR.Core;

// A scrape must cover real ground in one direction. Merely touching the
// surface, walking over it or accumulating controller jitter is insufficient.
internal struct SnowStroke
{
    private bool touching,loaded,sounded,immersed;
    internal bool PlayScrape { get; private set; }
    private Vector3 origin,last,relativeStart,finish,facing;
    private float start,lastTime,travel,until,deepSince;
    private int steps;

    internal bool Advance(bool snow, Vector3 contact, Vector3 relative, float clearance, float up, float now, Vector3 opening,
        float upperLip = float.PositiveInfinity)
    {
        PlayScrape=false;
        if(!float.IsFinite(contact.LengthSquared()+relative.LengthSquared()+opening.LengthSquared()+up+clearance+now) ||
            up<-.76f){this=default;return false;}
        if(now<lastTime || now-lastTime>.30f)this=default;
        lastTime=now;
        if(loaded){
            if(now>until || Vector3.DistanceSquared(contact,finish)>.75f*.75f || clearance<-.36f){
                this=default;
                return false;
            }
            if(clearance>=.045f && up>=.35f){
                this=default;
                return true;
            }
            return false;
        }
        // A completely submerged, upward facing opening also fills on lifting.
        // Measure the highest point of the rim against the local snow plane.
        // On a slope the low lip and opening centre see different terrain
        // samples. Require full coverage and real penetration of the low
        // edge, without asking for another centimetre past the high edge.
        if(snow && up>=.55f && upperLip<=-.001f && clearance is >=-.32f and <=-.009f){
            touching=false;
            if(!immersed){immersed=true;deepSince=now;}
            else if(now-deepSince>=.04f){
                loaded=true;finish=contact;until=now+3f;PlayScrape=!sounded;
            }
            return false;
        }
        immersed=false;
        if(!snow || up>.75f || opening.LengthSquared()<.38f ||
           clearance<-.23f || clearance>.032f){this=default;return false;}
        opening=Vector3.Normalize(opening);
        if(touching && steps==0)start=now;
        if(!touching || Vector3.Dot(opening,facing)<.53f || now-start>2f || Vector3.DistanceSquared(last,contact)>.18f*.18f){
            this=default;
            touching=true;facing=opening;start=lastTime=now;origin=last=contact;relativeStart=relative;
            return false;
        }
        var delta=Vector3.Distance(last,contact);
        if(delta<(steps==0?.009f:.003f))return false;
        travel+=delta;last=contact;steps++;
        var stroke=contact-origin;
        float distance=stroke.Length();
        if(distance<.045f || distance<.56f*travel || Vector3.Dot(facing,stroke)<.52f*distance ||
            Vector3.Dot(opening,stroke)<.52f*distance)return false;
        float handTravel=Vector3.Dot(relative-relativeStart,stroke)/distance;
        if(!sounded && steps>=2 && handTravel>=.04f)PlayScrape=sounded=true;
        if(steps>=2 && now-start>=.045f && distance>=.080f && handTravel>=.046f){
            loaded=true;finish=contact;until=now+2.6f;
        }
        return false;
    }
}

// Applies equally to a carried preview of snow and to real boiled water.
// Passing the mouth or the shoulder cancels the gesture, even on the way back.
internal struct VesselTip
{
    // Keep the rear boundary in sync with the backpack entry plane.
    // The rest of the gesture depends on tilt and time, not a forward reach.
    internal static bool ClearOfBack(float handDepth,float torsoDepth) =>
        float.IsFinite(handDepth) && float.IsFinite(torsoDepth) &&
        handDepth>BackpackTarget.EntryDepth && torsoDepth>BackpackTarget.EntryDepth;

    private bool upright,armed,tipping;
    private float began,last;
    private Vector3 anchor;
    internal bool Advance(bool clear, Vector3 relative, float up,float now)
    {
        if(!clear || !float.IsFinite(relative.LengthSquared()+up+now)){this=default;return false;}
        if(now<last || now-last>.24f)this=default;
        last=now;
        if(up>.48f){
            if(!upright){upright=true;began=now;}
            if(now-began>=.14f)armed=true;
        }else upright=false;
        if(!armed || up>-.38f){tipping=false;return false;}
        if(!tipping || Vector3.DistanceSquared(anchor,relative)>.105f*.105f){
            tipping=true;began=now;anchor=relative;
            return false;
        }
        if(now-began<.36f)return false;
        this=default;
        return true;
    }
}
