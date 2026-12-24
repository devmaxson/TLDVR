using System;
namespace TLDVR.Core;

// Pure state machine. A pickup is committed by the normal hand owner, never
// by hover, input alone or the launcher. Every entry is offered at most once.
internal sealed class F8DropCycle
{
    private readonly bool[] seen;
    internal int Index = -1, Count, Held, Dropped;
    private double since = -1;
    private bool landed;
    internal bool Landed=>landed;
    internal F8DropCycle(int length) { seen=new bool[length]; }
    internal void Own(int index,int id) {
        if(id==0 || index<0 || index>=seen.Length)return;
        Index=index; Held=id; Dropped=0; since=-1; landed=false;
        if(!seen[index]){seen[index]=true;Count++;}
    }
    internal void Rebind(int from,int to) {
        if(from!=0 && Held==from && to!=0)Held=to;
    }
    internal void Release(int from,int actual) {
        if(from==0 || Held!=from || actual==0)return;
        Held=0; Dropped=actual; since=-1; landed=false;
    }
    internal int Next(double now, bool supported, bool free) {
        // A settled item and a sliding item have both reached the ground.
        // Only a new pickup clears contact. Occupied hands restart the delay.
        if(Dropped==0)return -1;
        landed|=supported;
        if(!landed || !free) { since=-1; return -1; }
        if(since<0 || now<since)since=now;
        if(now-since<.18)return -1;
        Dropped=0;
        for(int i=1;i<=seen.Length;i++) {
            int k=(Index+i)%seen.Length;
            if(!seen[k])return k;
        }
        return -1;
    }
}
