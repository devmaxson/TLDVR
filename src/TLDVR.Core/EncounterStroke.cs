using System;
using System.Numerics;
namespace TLDVR.Core;

// Presentation only. One phase for either eye. No game random numbers.
internal static class EncounterEntry
{
    // Compensate for full physical cycles instead of a short key stroke.
    // These are multipliers on the live game values, never absolute progress.
    // Keep a frontal approach unchanged. Side or rear arrival turns the
    // virtual origin exactly once, with both eyes covered.
    internal static float Snap(float delta)=>float.IsFinite(delta) && MathF.Abs(delta)>12f?delta:0f;
    internal const float GainScale=2.35f, DecayScale=.32f;

    // A long rendering frame must not complete the entire arm transition.
    internal static float Step(float dt)=>Math.Clamp(dt,0f,.042f)*5.8f;
    internal static float Reach(float seconds)
    {
        float t=Math.Clamp((seconds-.23f)/1.88f,0f,1f);
        return 1.205f+.24f*t*t*(3-2*t);
    }
    // The approach can curve around another actor. The paired animation
    // starts in its own frame. Keep the two directions separate.
    internal static Vector2 LandingAxis(Vector2 approach, Vector2 muzzleToRoot)
    {
        if(!float.IsFinite(muzzleToRoot.LengthSquared()) ||
           muzzleToRoot.LengthSquared()<.36f || muzzleToRoot.LengthSquared()>2.56f)return approach;
        var axis=Vector2.Normalize(muzzleToRoot);
        float blend=Math.Clamp((.99f-Vector2.Dot(approach,axis))/.035f,0f,1f);
        return Vector2.Normalize(Vector2.Lerp(approach,axis,blend));
    }
    internal static Vector2 ContactReach(Vector2 axis,Vector2 view)
    {
        // Keep the 1.055 m animated body on its own heading. Centre only
        // the additional 48 cm of reach in the open part of the choice arc.
        // Leave rear attacks alone, without swinging them through the eyes.
        float blend=Math.Clamp((Vector2.Dot(axis,view)-.2f)/.48f,0f,1f);
        // On a diagonal the near cheek and ear occupy the inner side
        // of the arc. Reserve the same space through contact, not just
        // while the player is still choosing.
        float side=Math.Clamp((.96f-Vector2.Dot(axis,view))/.21f,0f,1f);
        return ((view-axis)*.48f+view*(.078f*side))*blend;
    }
    internal static bool Right(float side,double sample)
    {
        // Either arm is viable near centre. Avoid reaching through the face.
        return side>=.15f || (side>-.15f && sample<.5+side*2);
    }
}

// The contact debounce is separate from the motion recognizer. An idle
// timeout or direction reversal inside the contact zone cannot rearm it.
internal struct SurfaceCycle
{
    private bool armed, sampled;
    private Vector3 previous;
    private float last;
    public bool Enter(Vector3 hand,float time,bool clear,bool touching)
    {
        if(!float.IsFinite(hand.LengthSquared()) || !float.IsFinite(time)){this=default;return false;}
        bool contiguous=sampled && time>=last && time-last<=.14f;
        float step=Vector3.DistanceSquared(previous,hand);
        if(!contiguous)armed=false;
        previous=hand;sampled=true;last=time;
        if(clear)
        {
            armed=true;
            return false;
        }
        if(!touching)return false;
        // A grazing first sample may be just below 2 mm at 90 Hz.
        // Consume only an entry. Motion still needs the entire inbound
        // stroke, a fresh surface exit and the separate withdrawal test.
        bool entered=armed && contiguous && step>.00000025f;
        armed=false;
        return entered;
    }
}

// Short controller stroke for the original tap poll. No direct progress,
// damage or animation calls. Tracking space excludes the scripted camera fall.
internal struct EncounterStroke
{
    private Vector3 origin;
    private float last, ready, furthest, moved;
    private Vector3 previous;
    private bool pending;
    private Vector3 axis,retreat;
    private float peak,low;
    private bool returningFromContact,retracted;
    public void Consumed()
    {
        pending=false;
        axis=Vector3.Normalize(previous-origin);
        peak=low=Vector3.Dot(previous,axis);
        retreat=previous;
        returningFromContact=true;
        retracted=false;
    }
    public bool Approaches(Vector3 point)
    {
        // Compare both endpoints against ONE visible target sample. A gap
        // can rebase tracking halfway through a sweep, but pulling the hand
        // back out must never produce a second tap.
        return Vector3.Distance(previous,point)+.008f < Vector3.Distance(origin,point);
    }
    private bool armed, returning;
    public bool Poll(bool grip, Vector3 controller, float now, bool contactTest=false)
    {
        if (!grip || !float.IsFinite(controller.LengthSquared())) { this = default; return false; }
        // Reject discontinuities *per tracking sample*. An extended arm and
        // a pistol or axe can legitimately cover >46 cm over a whole swing.
        if (!armed || now-last > .14f || now < last ||
            (contactTest && Vector3.DistanceSquared(previous,controller)>.34f*.34f))
        {
            this = new EncounterStroke { origin=controller, previous=controller, ready=now, moved=now, last=now, armed=true };
            return false;
        }
        last=now;
        // A tracking sample can resume at the midpoint of a return. Keep
        // the next real turning point, so half a stroke does not become
        // the new baseline for every subsequent full cycle.
        // After an unconfirmed miss the return may start from either end.
        // Observe reversals even while a pending extension is being tested.
        if(contactTest && !returningFromContact)
        {
            var outLeg=previous-origin;
            var incoming=controller-previous;
            if(outLeg.LengthSquared()>.046f*.046f && incoming.LengthSquared()>.000004f &&
               Vector3.Dot(outLeg,incoming)<-.6f*outLeg.Length()*incoming.Length())
            { origin=previous;ready=now;pending=returning=false; }
        }
        float travel=Vector3.Distance(origin,controller);
        if(Vector3.DistanceSquared(previous,controller)>.000002f)moved=now;
        previous=controller;
        // A different rest pose after the menu or a missed motion can rebase
        // only after a quiet pause. Resting cannot generate a pulse.
        // Expire only an unconfirmed miss. Otherwise, cycling from a new
        // origin never clears 'returning', even after the contact deadline.
        // Confirmed contact still requires a real withdrawal below.
        if(contactTest && (now-moved>.34f || (pending && returning && now-ready>.38f)))
        {
            origin=controller;returning=returningFromContact=pending=false;ready=moved=now;
            return false;
        }
        // A new physical cycle may reverse before reaching the exact old
        // origin. Rearm only after withdrawal along the completed stroke.
        if(contactTest && returningFromContact)
        {
            float along=Vector3.Dot(controller,axis);
            if(!retracted)
            {
                peak=MathF.Max(peak,along);
                if(peak-along<.074f)return false;
                low=along;retreat=controller;retracted=true;ready=now;
                return false;
            }
            if(along<low){low=along;retreat=controller;ready=now;}
            if(along-low<.022f)return false;
            origin=retreat;
            returningFromContact=returning=false;
            travel=Vector3.Distance(origin,controller);
        }
        if (travel < .048f) { returning=false; ready=now; return false; }
        if (returning)
        {
            // Keep the FB469 return gate. Once the threshold has been crossed,
            // test only new outward travel until actual surface contact.
            if(!pending || now-ready>.38f || travel<=furthest+.001f)return false;
            furthest=travel;
            return true;
        }
        if (now-ready > .32f || (!contactTest && travel > .34f))
        {
            origin=controller;
            ready=now;
            return false;
        }
        if (travel < (contactTest?.081f:.145f)) return false;
        pending=contactTest;furthest=travel;returning=true;
        return true;
    }
}
