namespace TLDVR.Core;

// Loading owns the world. Rehearse inputs here without invoking inventory,
// movement, weapon or radial actions. A grip already held on entry never counts.
internal struct TrailActions
{
    internal enum Input { Wait, Completed }
    private bool ready,neutral,wasKey,wasTrigger,opened,moved,turned;
    private int hand,sector;
    private float fromX,fromY,started;
    private bool pulled,wasGrip;
    private float frontSince;
    internal bool Drawn=>pulled;
    internal bool Grasped=>hand!=0;
    internal bool Open=>opened;
    internal bool Walked=>moved;
    internal bool Turned=>turned;
    internal bool RightHand=>hand>0;
    internal int Sector=>opened?sector:-1;

    internal Input Read(int topic,bool focus,bool leftTracked,bool rightTracked,
        bool left,bool right,bool key,bool trigger,bool stickMode,float axisX,float axisY,
        float turn,float x,float y,float ly,float ry,float now,
        float lx=0,float lz=0,float rx=0,float rz=0,bool needsTrigger=false)
    {
        if(!focus || (hand<0 && !leftTracked) || (hand>0 && !rightTracked) ||
           (topic is 4 or 11 && !leftTracked) || (topic==10 && !leftTracked && !rightTracked) || (topic==9 && !rightTracked)){
            this=default;
            return Input.Wait;
        }
        bool down=key && !wasKey,confirm=trigger && !wasTrigger;
        wasKey=key;wasTrigger=trigger;
        float stick=axisX*axisX+axisY*axisY;
        if((left && right) || (topic==11 && (left || right))){this=default;return Input.Wait;}
        if(!ready){
            if(!left && !right && !key && !trigger)ready=true;
            if(stick<.02f && MathF.Abs(turn)<.14f)neutral=true;
            return Input.Wait;
        }
        if(topic==1 && !left && !right){
            if(stick<.02f && MathF.Abs(turn)<.14f)neutral=true;
            moved|=neutral && leftTracked && stick>=.16f;
            turned|=neutral && rightTracked && MathF.Abs(turn)>=.4f;
            if(moved && turned)return Input.Completed;
        }
        if(topic==11 && !left && !right){
            if(down){
                if(stickMode && opened){opened=false;return Input.Wait;}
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
                    if(sector>=0)return Input.Completed;
                    if(!stickMode)opened=false;
                }
            }
        }
        if(topic is 4 or 9 or 10){
            bool rightSide=topic==9 || (topic==10 && (hand!=0?hand>0:right));
            if(topic==10 && (rightSide?!rightTracked:!leftTracked))return Input.Wait;
            float dx=rightSide?rx:lx,dy=rightSide?ry:ly,dz=rightSide?rz:lz;
            bool grip=rightSide?right:left;
            bool fresh=grip && !wasGrip;
            wasGrip=left || right;
            bool inside=topic switch{
                4=>SatchelLayout.Shoulder(false,dx,dy,dz),
                9=>dx is >.085f and <.46f && dy is >-.36f and <.2f && dz is >-.52f and <-.035f,
                _=>dx is >-.38f and <-.04f && dy is >-.54f and <-.1f && dz is >.025f and <.325f
            };
            if(!grip){
                bool stored=hand!=0 && pulled && inside;
                hand=0;pulled=false;frontSince=-1;
                return stored?Input.Completed:Input.Wait;
            }
            if(fresh && inside && (!needsTrigger || trigger)){
                hand=rightSide?1:-1;frontSince=-1;
            }
            if(hand==0)return Input.Wait;
            // Match the pack reveal plane and require one continuous grip.
            if(dz>(topic==10?.35f:.13f) && dx*dx+dy*dy+dz*dz>.061f){
                if(frontSince<0)frontSince=now;
                if(now-frontSince>=.14f)pulled=true;
            }else frontSince=-1;
            return topic==4 && pulled?Input.Completed:Input.Wait;
        }
        if(hand==0 && left!=right){
            if(topic==2 && (left?leftTracked:rightTracked)){
                hand=left?-1:1;
                started=now;
            }
        }
        if(hand!=0){
            if(!(hand<0?left:right)){
                hand=0;
                if(left || right)ready=false;
                return Input.Wait;
            }
            if(topic==2 && now-started>=.29f)
                return Input.Completed;
        }
        return Input.Wait;
    }
}
