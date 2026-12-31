namespace TLDVR.Core;

// Relative controller travel in the native walking plane. The caller owns
// the contact and the game owns locomotion, friction, terrain and collision.
internal struct SurfaceStroke
{
    internal bool Attached {get;private set;}
    private float filteredX,filteredZ;
    internal float X {get;private set;}
    internal float Z {get;private set;}
    private float oldX,oldZ,startX,startZ,quiet;
    private bool moving;
    // Keep the point in the palm still, to the extent allowed by the
    // real motor. Compare the stroke with travelled distance along its
    // current direction only. Never pay back old motion while at rest.
    internal void MatchTravel(float palmX,float palmZ,float travelX,float travelZ)
    {
        if(!Attached || !moving || quiet>0)return;
        float speed=MathF.Sqrt(X*X+Z*Z);
        if(speed<.015f)return;
        float lag=((palmX-travelX)*X+(palmZ-travelZ)*Z)/speed;
        if(!float.IsFinite(lag)){this=default;return;}
        float assist=Math.Clamp((lag-.015f)/.12f,0f,1f);
        float brake=Math.Clamp(1f+lag/.038f,0f,1f);
        float input=(speed+(.94f-speed)*assist)*brake;
        X*=input/speed;Z*=input/speed;
    }
    internal void Update(bool down,bool held,float x,float z,float dt)
    {
        if(!held || !float.IsFinite(x+z+dt) || dt<=0 || dt>.115f){this=default;return;}
        if(down){
            this=default;
            startX=oldX=x;startZ=oldZ=z;Attached=true;return;
        }
        if(!Attached)return;
        float dx=oldX-x,dz=oldZ-z;
        float ax=startX-x,az=startZ-z;
        float span=ax*ax+az*az;
        float distance=MathF.Sqrt(dx*dx+dz*dz);
        if(span>.60f*.60f || distance>.018f+dt*2.85f){this=default;return;}
        oldX=x;oldZ=z;
        // Don't move the player while fingers settle. Limit a single
        // physical stroke and discard any unserved travel after a stop.
        if(!moving && span<.019f*.019f)return;
        moving=true;
        float speed=distance/dt;
        if(speed<.037f){
            quiet+=dt;
            dx=dz=0;
            if(quiet>=.068f){
                moving=false;X=Z=filteredX=filteredZ=0;quiet=0;
                startX=x;startZ=z;
                return;
            }
        }else quiet=0;
        float gain=1f/MathF.Max(1.38f,speed/.64f);
        float blend=1f-MathF.Exp(-dt/.033f);
        filteredX+=(gain*dx/dt-filteredX)*blend;
        filteredZ+=(gain*dz/dt-filteredZ)*blend;
        X=filteredX;Z=filteredZ;
    }
}
