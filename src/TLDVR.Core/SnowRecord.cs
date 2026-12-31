#if !WINTERMUTE
namespace TLDVR.Core;

// No native objects or save data. Amount is unmelted snow in litres.
internal sealed class SnowRecord
{
    public string Slot {get;set;}
    public uint Game {get;set;}
    public long Stamp {get;set;}
    public string Scene {get;set;}
    public string Guid {get;set;}
    public string Kind {get;set;}
    public float X {get;set;}
    public float Y {get;set;}
    public float Z {get;set;}
    public float Amount {get;set;}
    public bool Fits(string slot,uint game,long stamp,string scene,string guid,string kind,
        float x,float y,float z,float capacity)
    {
        if(string.IsNullOrEmpty(slot) || string.IsNullOrEmpty(scene) ||
            string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(guid) || stamp<=0 ||
            slot!=Slot || game!=Game || stamp!=Stamp || scene!=Scene || guid!=Guid || kind!=Kind ||
            !float.IsFinite(Amount+capacity) || Amount<=0 || Amount>capacity)return false;
        float dx=X-x,dy=Y-y,dz=Z-z;
        return dx*dx+dy*dy+dz*dz<=.04f*.04f;
    }

    // A snapshot only replaces its own scene. Carry the other scenes forward
    // only when the old slot identity and timestamp still match exactly.
    internal static List<SnowRecord> Next(List<SnowRecord> previous,List<SnowRecord> sceneRows,
        string slot,uint game,long oldStamp,long stamp,string scene)
    {
        var next=new List<SnowRecord>();
        foreach(var p in previous){
            if(p==null || p.Slot!=slot || p.Game!=game || p.Stamp!=oldStamp || p.Scene==scene)continue;
            next.Add(p);
        }
        next.AddRange(sceneRows);
        if(next.Count>64)throw new InvalidDataException("Too many snow records");
        foreach(var row in next)row.Stamp=stamp;
        return next;
    }
}
#endif
