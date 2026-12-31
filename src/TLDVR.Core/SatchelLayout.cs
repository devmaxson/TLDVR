namespace TLDVR.Core;

internal static class SatchelLayout
{
    internal const int Cells=9;
    internal const float Pitch=.09f;
    internal const int Back=9,Next=10,Auto=11,Left=12,Right=13,Total=14;
    internal static bool Rail(int i)=>i==Left || i==Right;
    internal static bool PageKey(int i)=>i==Back || i==Next;

    // A rail remains empty when a weapon is in the user's hand. Auto
    // returns that weapon to its own rail if possible, then tries a free
    // rail. Never take a position occupied by another weapon.
    internal static int ReturnRail(int key,int source,bool leftFree,bool rightFree)
    {
        if(key==Auto){
            if(source==Right && rightFree)return Right;
            if(leftFree)return Left;
            return rightFree?Right:-1;
        }
        return (key==Left && leftFree || key==Right && rightFree)?key:-1;
    }

    internal static int Pages(int items)=>Math.Max(1,1+(items-1)/Cells);
    internal static int Page(int position,int items)=>Math.Clamp(position,0,Pages(items)-1);
    internal static float X(int index)=>index switch { Back=>-.12f,Next=>.12f,Auto=>0f,Left=>-.21f,Right=>.21f,_=>(index%3-1)*Pitch };
    internal static float Y(int index)=>PageKey(index)?-.19f:index==Auto?.168f:Rail(index)?0:(1-index/3)*Pitch;
    internal static int Find(float x,float y,float z,int last)
    {
        if(!float.IsFinite(x+y+z))return -1;
        if(Math.Abs(x)>.145f && z is >=-.114f and <=.155f){
            int rail=x<0?Left:Right;
            float dx=x-X(rail),dy=Math.Max(0,Math.Abs(y)-.081f);
            float r=last==rail?.071f:.0625f;
            if(dx*dx+dy*dy<=r*r)return rail;
        }
        if(z<-.114f || z>.039f)return -1;
        for(int i=0;i<Total;i++){
            float dx=x-X(i),dy=y-Y(i);
            if(Rail(i))continue;
            if(i==Auto)dx=Math.Max(0,Math.Abs(dx)-.042f);
            float threshold=(i==last)?.043f:.034f;
            if(dx*dx+dy*dy<=threshold*threshold)return i;
        }
        return -1;
    }

    // Direction and location are relative to the head projected onto the
    // horizon. The grip must start behind the same shoulder as the hand.
    internal static bool Shoulder(bool right,float lateral,float height,float forward)
        =>(right?lateral:-lateral) is >=.078f and <=.415f &&
          height is >=-.29f and <=.125f && forward is >=-.40f and <=-.052f;
}
