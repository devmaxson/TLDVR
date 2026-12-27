namespace TLDVR.Core;

// A missing action sample is not a button release. Require a real neutral
// sample at startup, after focus changes and after tracking loss.
internal struct PauseButton
{
    private bool armed, down;
    private int generation;
    private float nextPress;
    internal bool Read(bool focused, int focus, bool readable, bool pressed, float now)
    {
        if(!focused || !readable || focus!=generation){
            generation=focus;
            down=armed=false;
        }
        if(!focused || !readable)return false;
        if(!pressed){armed=true;return down=false;}
        if(!armed)return down;
        armed=false;
        if(now<nextPress)return false;
        nextPress=now+.36f;
        return down=true;
    }
}

internal struct PauseHold
{
    private bool armed;
    private float start;
    internal bool Advance(bool allowed,bool held,bool edge,float time)
    {
        if(!allowed || !held){armed=false;return false;}
        if(edge){armed=true;start=time;return false;}
        if(!armed || time-start<.8f)return false;
        armed=false;
        return true;
    }
}
