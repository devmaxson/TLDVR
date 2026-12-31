#if !WINTERMUTE
using System.Numerics;
namespace TLDVR.Core;
internal enum WildlifeGrip { Body, Ears, Forepaw, Hindpaw, Foot, Head }

// Bind-space deformation of the detached prop only. Coordinates in metres.
// +Z is the nose. Keep coincident seams of separate renderers coincident.
internal readonly struct WildlifeDrape
{
    internal readonly WildlifeGrip Grip;
    internal readonly bool Bird;
    private readonly float load,split;
    internal WildlifeDrape(WildlifeGrip grip,bool bird,float tension,float spread){
        Grip=grip;Bird=bird;
        load=Math.Clamp(tension,0f,1f);split=Math.Clamp(spread,0f,1f);
    }
    private static float Ease(float a,float b,float x){
        float t=Math.Clamp((x-a)/(b-a),0,1);return t*t*(3-2*t);
    }

    // Squeeze paired appendages from the outside, without collapsing
    // either leg or welding the tips together. Ease off towards the joint.
    internal Vector3 Gather(Vector3 p){
        float x=MathF.Abs(p.X);
        float side=MathF.Sign(p.X);
        if(Grip==WildlifeGrip.Body){
            float depth=Bird?.19f:.237f;
            float radius=Bird?.042f:.056f;
            float h=Ease(depth-.061f,depth-.006f,p.Y);
            float neck=1-Ease(.029f,Bird?.072f:.112f,MathF.Abs(p.Z));
            float ridge=h*neck*load;
            // The pinch forms a narrow crest between the fingers and thumb.
            // Draw material in from the shoulders of the fold, leave the
            // sides of the chest and the skeleton at their original scale.
            float fold=1-Ease(.005f,radius,x);
            p.X*=1-.49f*ridge*fold;
            p.Y+=(Bird?.035f:.048f)*ridge*fold;
        }
        if(!Bird && p.Y>.307f && p.Z>.097f){
            float w=Ease(.307f,.361f,p.Y)*(1-Ease(.19f,.222f,p.Z))*load;
            if(Grip==WildlifeGrip.Ears){
                p.X-=side*MathF.Min(.024f,x*.53f)*w;
                p.Z+=(.166f-p.Z)*.41f*w;
                p.Y+=.009f*w;
            }else{
                p.X+=side*.014f*split*w;
                p.Z-=.008f*split*w;
            }
        }
        if(Grip is WildlifeGrip.Hindpaw or WildlifeGrip.Forepaw or WildlifeGrip.Foot){
            // Pinch at the hock, while leaving the toes below the little finger.
            float w=1-Ease(Bird?.039f:.051f,Bird?.09f:.103f,p.Y);
            if(!Bird){
                float front=Ease(.008f,.063f,p.Z);
                w*=Grip==WildlifeGrip.Hindpaw?1-front:front;
            }
            float squeeze=Grip==WildlifeGrip.Hindpaw?.037f:Grip==WildlifeGrip.Foot?.016f:.015f;
            w*=load;
            p.X-=side*MathF.Min(squeeze,x*.77f)*w;
            p.Y-=(Bird?.006f:.009f)*w;
            float bend=1-Ease(.006f,Bird?.035f:.046f,p.Y);
            p.Z+=bend*w*(Bird?.013f:.017f);
        }
        return p;
    }
    // Each joint is solved once in bind space. Carry the skin, normals
    // and eyes through the same bend. Never scale the snout or toes.
    internal readonly struct Gravity
    {
        private readonly Quaternion fore, hind, neck, left, right, toeFront, toeRear;
        private readonly bool bird;
        private readonly WildlifeGrip grip;
        internal Gravity(WildlifeDrape pose,Vector3 down,float beat,float rest){
            bird=pose.Bird;grip=pose.Grip;
            var tension=pose.load;
            Quaternion Turn(Vector3 from,Vector3 toward,float cap,float follow=.78f){
                var a=Vector3.Normalize(from);var b=Vector3.Normalize(toward);
                float angle=MathF.Acos(Math.Clamp(Vector3.Dot(a,b),-1f,1f));
                var axis=Vector3.Cross(a,b);
                if(axis.LengthSquared()<1e-8f)return Quaternion.Identity;
                return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis),tension*MathF.Min(cap,angle*follow));
            }
            // Compensate the spine bend at the free knee. At the ankle,
            // rotate the projecting foot as well as the straight shin.
            var legs=down;
            if(grip is WildlifeGrip.Ears or WildlifeGrip.Head)
                legs=Vector3.Transform(down,Quaternion.CreateFromAxisAngle(Vector3.UnitX,.30f*tension));
            fore=Turn(new(0,-1,.27f),legs+new Vector3(0,0,.05f+beat*.09f),1.29f+beat*.06f);
            // Hanging by the front hocks reverses the hind shin. Solve the knee
            // first, then apply only the residual angle at the ankle. A cap for
            // an upright shin would leave the long back foot nearly horizontal.
            bool inverted=!bird && grip==WildlifeGrip.Forepaw;
            hind=Turn(new(0,-1,-.07f),legs+new Vector3(0,0,-.04f-beat*.035f),
                inverted?1.98f-beat*.05f:1.31f-beat*.08f,inverted?.94f:.78f);
            var toward=Vector3.Transform(legs,Quaternion.Inverse(fore));
            toeFront=bird && grip==WildlifeGrip.Head
                ?Turn(new(0,-.18f,1),toward,1.52f,.92f)
                :Turn(new(0,-.45f,1),toward,.66f);
            toeRear=Turn(new(0,-.31f,1),Vector3.Transform(legs,Quaternion.Inverse(hind)),inverted?1.54f:.95f,inverted?.93f:.78f);
            neck=Turn(new(0,.54f,1),down+new Vector3(0,0,.06f),.48f);
            float extension=.72f+.11f*beat+rest*.21f;
            right=Turn(new(.22f,-.18f,-1),down+new Vector3(.38f+.075f*beat,.075f*beat,0),extension);
            left=Turn(new(-.22f,-.18f,-1),down+new Vector3(-.38f-.075f*beat,.075f*beat,0),extension);
        }
        internal Vector3 Bend(Vector3 original,Vector3 p,ref Vector3 n,float wing=0){
            float w;Vector3 joint;Quaternion rotation;float side=original.X<0?-1:1;
            if(bird && wing>0){
                joint=new(side*.053f,.144f,.017f);
                rotation=side>0?right:left;w=wing;
            }else if(!bird && grip==WildlifeGrip.Forepaw && original.Y>.117f && original.Z>.039f){
                joint=new(0,.185f,.095f);rotation=neck;
                w=Ease(.039f,.115f,original.Z)*Ease(.117f,.178f,original.Y);
            }else if(bird){
                if(grip==WildlifeGrip.Foot || original.Y>=.082f)return p;
                // The toes project forward below the hock. Turn the sole first,
                // leaving the gripped feet, belly and tail feathers alone.
                if(grip==WildlifeGrip.Head && original.Y<.042f && original.Z>.06f){
                    float amount=(1-Ease(.014f,.042f,original.Y))*Ease(.060f,.077f,original.Z);
                    var ankle=new Vector3(side*.022f,.012f,.060f);
                    var bend=Quaternion.Slerp(Quaternion.Identity,toeFront,amount);
                    p=ankle+Vector3.Transform(p-ankle,bend);
                    n=Vector3.Transform(n,bend);
                }
                joint=new(side*.021f,.078f,.044f);rotation=fore;
                w=(1-Ease(.044f,.082f,original.Y))*Ease(-.016f,.021f,original.Z);
            }else{
                if(original.Y>=.105f)return p;
                bool front=original.Z>.044f;
                if(grip==(front?WildlifeGrip.Forepaw:WildlifeGrip.Hindpaw))return p;
                joint=front?new(side*.032f,.097f,.116f):new(side*.049f,.089f,-.108f);
                rotation=front?fore:hind;
                var ankle=front?new Vector3(side*.032f,.029f,.135f):new Vector3(side*.049f,.026f,-.127f);
                float toes=(1-Ease(.022f,.048f,original.Y))*Ease(-.004f,.027f,original.Z-ankle.Z);
                if(toes>0){
                    var toe=Quaternion.Slerp(Quaternion.Identity,front?toeFront:toeRear,toes);
                    p=ankle+Vector3.Transform(p-ankle,toe);
                    n=Vector3.Transform(n,toe);
                }
                w=(1-Ease(.049f,.105f,original.Y))*(front?Ease(.044f,.084f,original.Z):1-Ease(-.04f,.044f,original.Z));
            }
            if(w<=0)return p;
            var q=w>=1?rotation:Quaternion.Slerp(Quaternion.Identity,rotation,w);
            n=Vector3.Transform(n,q);
            return joint+Vector3.Transform(p-joint,q);
        }
    }

    // Rotate the ends individually. The lower edge of the belly is
    // allowed to compress less than the spine as weight comes on.
    internal Vector3 Hang(Vector3 p,ref Vector3 n){
        float angle=0, cz=0, cy=Bird?.137f:.163f;
        if(Grip==WildlifeGrip.Body){
            float z=p.Z;
            angle=(z>=0 ? (Bird?.48f:.58f) : (Bird?-.32f:-.39f))*
                Ease(.015f,Bird?.096f:.12f,MathF.Abs(z));
            if(!Bird)angle*=.7f+.30f*Ease(.025f,.14f,p.Y);
        }else if(Grip==WildlifeGrip.Head){
            cz=Bird?.107f:.144f;cy=Bird?.176f:.218f;
            angle=-.31f*(1-Ease(.018f,cz,p.Z));
        }else if(Grip==WildlifeGrip.Ears){
            cz=.127f;cy=.213f;
            angle=-.32f*(1-Ease(.015f,.119f,p.Z)*Ease(.115f,.192f,p.Y));
        }else{
            cz=Bird?.07f:Grip==WildlifeGrip.Forepaw?.155f:-.082f;
            cy=.075f;
            angle=(Bird?.19f:Grip==WildlifeGrip.Forepaw?.29f:-.26f)*Ease(.048f,.15f,p.Y);
        }
        if(angle==0)return p;
        angle*=load;
        float c=MathF.Cos(angle),s=MathF.Sin(angle);
        float y=p.Y-cy,z0=p.Z-cz;
        p.Y=cy+c*y-s*z0;p.Z=cz+s*y+c*z0;
        float ny=n.Y;n.Y=c*ny-s*n.Z;n.Z=c*n.Z+s*ny;
        return p;
    }
}
#endif
