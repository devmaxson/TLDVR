namespace TLDVR.Core;

// Loading owns the world. Rehearse inputs here without invoking inventory,
// movement, weapon or radial actions. A grip already held on entry never counts.
internal struct TrailActions
{
    internal enum Input { Navigate, Wait, Next, Back }
    private bool ready,neutral,wasKey,wasTrigger,opened;
    private int hand,sector;
    private float fromX,fromY,started;
    internal bool Open=>opened;
    internal bool RightHand=>hand>0;
    internal int Sector=>opened?sector:-1;

    internal Input Read(int topic,bool focus,bool leftTracked,bool rightTracked,
        bool left,bool right,bool key,bool trigger,bool stickMode,float axisX,float axisY,
        float turn,float x,float y,float ly,float ry,float forward,bool atShoulder,float now)
    {
        if(!focus || (hand<0 && !leftTracked) || (hand>0 && !rightTracked) ||
           (topic==11 && !leftTracked)){
            this=default;
            return focus && topic==11 && !leftTracked?Input.Navigate:Input.Wait;
        }
        bool down=key && !wasKey,confirm=trigger && !wasTrigger;
        wasKey=key;wasTrigger=trigger;
        float stick=axisX*axisX+axisY*axisY;
        if(left && right){this=default;return Input.Wait;}
        if(!ready){
            if(!left && !right && !key && !trigger)ready=true;
            if(stick<.02f && MathF.Abs(turn)<.14f)neutral=true;
            return ready?Input.Navigate:Input.Wait;
        }
        if(topic==1 && !left && !right){
            if(stick<.02f && MathF.Abs(turn)<.14f)neutral=true;
            if(neutral && (stick>=.16f || MathF.Abs(turn)>=.4f))return Input.Next;
        }
        if(topic==11 && !left && !right){
            if(down){
                if(stickMode && opened){opened=false;return Input.Navigate;}
                opened=true;sector=-1;
                fromX=x;fromY=y;
                neutral=stick<.02f;
            }
            if(opened){
                if(stick<.02f)neutral=true;
                sector=stickMode
                    ? neutral?HandRadialSelection.FromStick(axisX,axisY,sector):-1
                    : HandRadialSelection.FromDisplacement(x-fromX,y-fromY,sector);
                if(stickMode?confirm && !down:!key){
                    if(sector>=0)return Input.Next;
                    if(!stickMode)opened=false;
                }
            }
        }
        if(hand==0 && left!=right){
            // A tap still navigates. A deliberate hold can use either hand.
            bool reach=topic==2 || (topic==6 && (left?ly:ry)>-.18f) ||
                (atShoulder && (topic==4 && left || topic==9 && right));
            if(reach){
                hand=left?-1:1;
                fromX=forward;fromY=left?ly:ry;
                started=now;
            }
        }
        if(hand!=0){
            bool held=hand<0?left:right;
            float dy=(hand<0?ly:ry)-fromY;
            if(topic==2 && now-started>=.29f || topic==6 && dy<=-.14f ||
               topic is 4 or 9 && forward-fromX>=.22f && forward>.08f)return Input.Next;
            if(held)return Input.Wait;
            if(now-started<.29f)return hand<0?Input.Back:Input.Next;
            this=default;
            return Input.Wait;
        }
        return Input.Navigate;
    }
}

// One bit per real equipment exercise. Remember completions that arrive while
// a modal or a different hint owns the screen. No inventory or UI references.
internal struct TrailProgress
{
    private int finished;
    internal void Record(int topic){
        if(topic is 3 or 5 or 7 or 8 or 9 or 10)finished|=1<<topic;
    }
    internal bool Done(int topic)=>(finished & (1<<topic))!=0;
    internal bool SelectNext(ref TrailPages pages,ref int cursor){
        while(cursor<pages.Length-1){
            pages.SelectGear(cursor++);
            if(!Done(pages.Topic))return true;
        }
        return false;
    }
}
