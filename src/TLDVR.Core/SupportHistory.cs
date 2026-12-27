using System.Diagnostics;
using System.Text;

namespace TLDVR.Core;

// No Unity or MelonLoader calls on the writer thread. Callers supply only
// fixed event labels, enumerated states and numbers, never raw log messages.
internal sealed class SupportHistory : IDisposable
{
    internal const int Before = 60000, After = 10000;
    internal const string Latest = "TLDVR-Latest.log";
    internal enum Reason { None, Focus, Menu, Tracking, Gap, Stall, Render, Error }

    // Stage IDs are fixed internal literals. Never include exception messages,
    // type names supplied by plug-ins, arguments or stack traces in this file.
    internal static string StageFailure(string stage,Exception fault,bool rollback)
    {
        if(string.IsNullOrEmpty(stage) || stage.Length>60 ||
            stage.Any(c=>!(c>='a' && c<='z' || c>='0' && c<='9' || c=='-')))stage="other";
        string category=fault switch {
            NullReferenceException=>"null",
            ObjectDisposedException=>"disposed",
            InvalidOperationException=>"state",
            ArgumentException=>"argument",
            UnauthorizedAccessException=>"denied",
            IOException=>"io",
            TimeoutException=>"timeout",
            IndexOutOfRangeException=>"index",
            _=>"other"
        };
        return $"frame stage exception stage={stage} category={category} rollback={rollback}";
    }
    private readonly record struct Entry(long At, int Frame, string Data);

    // Normal traffic and exceptional conditions have separate budgets. Even
    // a burst of pointer events cannot crowd an error out of its own window.
    private const int NormalRate=24, IncidentRate=4, Capacity=72*(NormalRate+IncidentRate);
    private sealed class Window
    {
        public readonly List<Entry> Rows=new(Capacity);
        public long At, Until;
        public Reason Cause;
    }

    private readonly object gate=new();
    private readonly Queue<Entry> recent=new(Capacity);
    // Preserve different failure modes even when another event is reported
    // much later. A slow frame must not erase a controller disconnect.
    private readonly Window[] windows={new(),new(),new(),new()};
    private readonly string header;
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly object disk=new();
    private readonly string owner;
    private SupportBuffer shared;
    private bool writing,requested;
    private readonly string folder;
    private int normalCount,incidentCount;
    private long bucket=-1, discarded, flushAt=long.MaxValue, lastAt=-1;
    private bool closing;
    private volatile bool offline;
    internal volatile bool WatchUpdates;
    internal bool Unavailable => offline;

    internal SupportHistory(string location,string build,string sharedKey=null)
    {
        folder=location;
        header="TLDVR support log | "+build+"\nElapsed ms | Unity frame | event\n"
            +"Camera counters indicate callbacks only. Headset presentation is unverified.\n";
        if(location==null)return;
        owner=sharedKey??Guid.NewGuid().ToString("N");
        try { SupportBuffer.Claim(folder,owner); }
        catch { offline=true;return; }
        if(sharedKey!=null)
        {
            try { shared=new SupportBuffer(sharedKey);shared.SetHeader(header); }
            catch { CloseShared(); }
        }
    }

    private void CloseShared()
    {
        try{shared?.Dispose();}catch{}
        shared=null;
    }

    internal void Note(int frame,string message,Reason cause=Reason.None) =>
        Append(clock.ElapsedMilliseconds,frame,message,cause);

    private void Pin(long now,Reason cause)
    {
        var w=windows[cause switch
        {
            >=Reason.Stall=>0,
            Reason.Tracking=>1,
            Reason.Gap=>2,
            _=>3
        }];
        if(w.Cause!=Reason.None && (cause<w.Cause && w==windows[0] ||
            now-w.At<30000 && cause<=w.Cause))return;
        w.Rows.Clear();
        w.Rows.AddRange(recent);
        w.At=now;
        w.Until=now+After;
        w.Cause=cause;
        flushAt=Math.Min(flushAt,w.Until);
        RequestWrite();
    }

    // Called with the gate held. The periodic sample is normally at least
    // once per second. Anchor at the last event *before* silence so a long
    // gap cannot evict the preceding minute when the main thread resumes.
    private void CheckSilence(long now)
    {
        var fault=windows[0];
        if(WatchUpdates && lastAt>=0 && now-lastAt>=5000 && (fault.Cause==Reason.None || fault.At!=lastAt))
            Pin(lastAt,Reason.Stall);
    }

    internal void Append(long now,int frame,string message,Reason cause=Reason.None)
    {
        if(offline || message==null || message.Length>512)return;
        lock(gate)
        {
            if(closing)return;
            now=Math.Max(now,lastAt);
            if(now/1000!=bucket){bucket=now/1000;normalCount=incidentCount=0;}
            if(cause==Reason.None ? ++normalCount>NormalRate : ++incidentCount>IncidentRate)
            { discarded++;return; }
            CheckSilence(now);
            var e=new Entry(now,frame,message);
            while(recent.Count>0 && recent.Peek().At<now-Before)recent.Dequeue();
            recent.Enqueue(e);
            lastAt=now;
            if(shared!=null)
            {
                try{shared.Add(now,frame,message);}catch{CloseShared();}
            }
            foreach(var w in windows)
                if(w.Cause!=Reason.None && now<=w.Until)w.Rows.Add(e);
            if(cause!=Reason.None)Pin(now,cause);
            if(now>=flushAt)
            {
                flushAt=long.MaxValue;
                foreach(var w in windows)
                    if(w.Until>now)flushAt=Math.Min(flushAt,w.Until);
                RequestWrite();
            }
        }
    }

    internal string Report(long now,bool final)
    {
        Entry[] tail;
        var sections=new ((Reason Cause,long At,long Until) Key,Entry[] Entries)[windows.Length];
        long lost;
        lock(gate)
        {
            if(folder==null)CheckSilence(now);
            tail=recent.ToArray();
            for(int i=0;i<windows.Length;i++)
            {
                var w=windows[i];
                sections[i]=((w.Cause,w.At,w.Until),w.Rows.ToArray());
            }
            lost=discarded;
        }
        var result=new StringBuilder();
        void Rows(Entry[] list)
        {
            foreach(var row in list)
                result.Append(row.At).Append(" | ").Append(row.Frame).Append(" | ").AppendLine(row.Data);
        }
        result.Append(header).Append("State=").Append(final?"closed":"running")
            .Append(" snapshotMs=").Append(now).Append(" limitedEvents=").Append(lost).AppendLine();
        void Section((Reason Cause,long At,long Until) key,Entry[] list)
        {
            if(key.Cause==Reason.None)return;
            string state=now<key.Until?"partial":list[^1].At<=key.At?"no-follow-up":"complete";
            result.Append("\n[").Append(key.Cause).Append(" at ").Append(key.At)
                .Append(" ms; post=").Append(state).AppendLine("]");
            Rows(list);
        }
        foreach(var section in sections)Section(section.Key,section.Entries);
        result.AppendLine("\n[Recent events]");
        Rows(tail);
        return result.ToString();
    }

    // No resident writer or timer. Coalesce only actual incidents, then let
    // the pool worker return. The game loop never waits for the disk lock.
    private void RequestWrite()
    {
        if(folder==null || closing)return;
        requested=true;
        if(writing)return;
        writing=true;
        try{if(!ThreadPool.QueueUserWorkItem(WriteIncident))writing=false;}
        catch{writing=false;}
    }

    private void WriteIncident(object state)
    {
        while(true)
        {
            lock(gate)
            {
                if(closing || !requested){writing=false;return;}
                requested=false;
            }
            lock(disk)
            {
                lock(gate){if(closing){writing=false;return;}}
                try{SupportBuffer.Save(folder,owner,Report(clock.ElapsedMilliseconds,false),false);}
                catch{ /* Exit will retry even if this snapshot failed. */ }
            }
        }
    }

    public void Dispose()
    {
        lock(gate)
        {
            if(closing)return;
            closing=true;
            CloseShared();
        }
        if(folder==null || offline)return;
        lock(disk)
        {
            try{SupportBuffer.Save(folder,owner,Report(clock.ElapsedMilliseconds,true),false);}
            catch{offline=true;}
        }
    }
}
