namespace TLDVR.Core;

// Require sustained contact with one fire. A rejected request may retry
// once, never every frame. Re-arm only after leaving the flame.
internal struct TorchContact
{
    private int item, fire, attempts;
    private bool right;
    private float since,last,attemptAt;
    internal bool Try(int gear,int source,bool hand,float now,bool ready)
    {
        if(item!=gear || right!=hand || fire!=source || now<last){
            item=gear;fire=source;right=hand;since=now;attempts=0;
        }
        if(now-last>.35f)since=now;
        last=now;
        if(!ready || now-since<.105f || attempts>=2 || (attempts!=0 && now-attemptAt<.6f))return false;
        attemptAt=now;
        attempts++;
        return true;
    }
}
