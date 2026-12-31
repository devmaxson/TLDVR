using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // On the affected desktop the window was unfocused while XR still had
    // focus. Keep Unity eligible to present across a native panel handover.
    // Never force foreground, change the OpenXR state or persist a preference.
    private bool journalFocusOwned;
    private float journalFocusUntil;
    private void JournalFocus(bool opening)
    {
        try {
            if(opening && !Application.runInBackground){
                Application.runInBackground=true;
                journalFocusOwned=true;
                SupportNote("journal: background rendering requested");
            }
            if(journalFocusOwned)journalFocusUntil=Time.realtimeSinceStartup+(opening?12f:1f);
        }catch{}
    }

    private void CheckJournalFocus()
    {
        try {
            if(_sessionStarted && _sessionFocused && !_titleActive && !_p5LoadingPresentationActive &&
               Time.realtimeSinceStartup<journalFocusUntil)return;
            ReleaseJournalFocus();
        }catch{ReleaseJournalFocus();}
    }

    private void ReleaseJournalFocus()
    {
        if(!journalFocusOwned)return;
        try{if(Application.runInBackground)Application.runInBackground=false;}catch{}
        journalFocusOwned=false;
    }

    // Private diagnostic window. Only frame numbers leave memory. No screen
    // files, pixel values, coordinates or synchronous readbacks.
    private readonly bool inspectJournalFrames=Environment.GetEnvironmentVariable("TLDVR_JOURNAL_CHECK") switch {
        "1"=>true,
        null=>Environment.GetEnvironmentVariable("TLDVR_EVIDENCE_CLASS")=="HUMAN-HMD" &&
              !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TLDVR_RUN_ARCHIVE")),
        _=>false
    };
    private const int JournalSampleLimit=160;
    private int journalEpoch, journalBudget=JournalSampleLimit;
    private int journalEntry;
    private bool journalLimitReported;
    private float journalUntil, journalMarkerUntil, journalTraceUntil, nextTrace;
    private int lastEndOfFrame=-1, lastCompletedRead=-1, journalMarkers, traceLines=128;
    private bool journalKeysAvailable=true;
    private void CheckJournalOutput()
    {
        try {
            if(!_sessionStarted || _titleActive)return;
            if(journalKeysAvailable){
                try {if(Input.GetKeyDown(KeyCode.F8))MarkJournalOutput();}
                catch {journalKeysAvailable=false;}
            }
            float now=Time.realtimeSinceStartup;
            if(now>=journalTraceUntil || now<nextTrace || traceLines<=0)return;
            nextTrace=now+1;
            traceLines--;
            string mask=(_worldCamera && _xrWorldCamera)
                ? $" sourceMask={_worldCamera.cullingMask} drawnMask={_xrWorldCamera.cullingMask} srcClear={(int)_worldCamera.clearFlags} xrClear={(int)_xrWorldCamera.clearFlags}" : "";
            FrameNote($"journal output update={Time.frameCount} world={_p5WorldPostFrame} eof={lastEndOfFrame} read={lastCompletedRead} active={watchingJournal} remaining={journalBudget} focus={_sessionFocused}/{Application.isFocused}{mask} xr={JournalSubmission.Summary}");
        }catch { /* Independent of Unity's end-of-frame coroutine. */ }
    }

    private void MarkJournalOutput()
    {
        if(!inspectJournalFrames || !_sessionStarted || !_sessionFocused || _titleActive || journalMarkers>=3)return;
        try {
            float now=Time.realtimeSinceStartup;
            if(now<journalMarkerUntil)return;
            ++journalMarkers;
            journalMarkerUntil=now+9;
            journalBudget+=32;
            journalLimitReported=false;
            traceLines+=12;
            FrameNote($"journal marker={journalMarkers} frame={Time.frameCount} xr={JournalSubmission.Summary}");
            WatchJournal(true);
        }catch{}
    }
    private bool watchingJournal;
    private int journalSampleStart;
    private void StopJournalWatch()
    {
        ReleaseJournalFocus();
#if !WINTERMUTE
        pendingMapClick=null;
#endif
        mapWorldId=0;
        mapSurfaceActive=false;
        journalGuardThrough=mapReturnThrough=-1;
        RestoreStatusClock();
        ReleaseClassicDot();
        ReleaseClassicArms();
        ReleaseCaption(true);
        journalTraceUntil=journalMarkerUntil=0;
        lastEndOfFrame=lastCompletedRead=-1;
        journalEpoch++;
        watchingJournal=false;
    }

    private void WatchJournal(bool opening)
    {
        if(!inspectJournalFrames)return;
        try {
            float now=Time.realtimeSinceStartup;
            journalUntil=Math.Max(journalMarkerUntil,now+(opening?9f:3f));
            if(now>=journalTraceUntil)nextTrace=0;
            journalTraceUntil=journalUntil+.5f;
            if(journalBudget<=0){
                if(!journalLimitReported){
                    journalLimitReported=true;
                    FrameNote($"journal: sample limit reached frame={Time.frameCount}");
                }
                return;
            }
            if(opening)++journalEntry;
            if(!SystemInfo.supportsAsyncGPUReadback){FrameNote("journal: async unavailable");journalBudget=0;return;}
            if(journalBudget==JournalSampleLimit && !watchingJournal)FrameNote("journal: image window armed");
            if(watchingJournal)return;
            journalSampleStart=Time.frameCount;
            watchingJournal=true;
            MelonLoader.MelonCoroutines.Start(JournalSamples(++journalEpoch));
        }catch{watchingJournal=false;}
    }

    private void FrameNote(string text)
    {
        SupportNote(text);
        // The isolated harness can terminate before SupportHistory flushes.
        try{LoggerInstance.Msg(text);}catch{}
    }

    private sealed class JournalSample
    {
        const int W=64,H=36;
        RenderTexture small;
        AsyncGPUReadbackRequest ticket;
        readonly byte[] pixels=new byte[W*H*4];
        bool pending, seen;
        int sourceFrame, lastChanged=-1, lastRead=-1, failed;
        internal string Summary=>$"{lastChanged}/{lastRead}/{failed}"+(pending?"?":"");
        internal int ReadFrame=>lastRead;
        internal int EdgeChanged {get; private set;}=-1;
        internal void Schedule(RenderTexture source,int frame)
        {
            if(pending)return;
            if(!source || !source.IsCreated() || source.dimension!=TextureDimension.Tex2D){
                failed++;return;
            }
            var old=RenderTexture.active;
            try {
                if(!small){
                    small=new RenderTexture(W,H,0,RenderTextureFormat.ARGB32){name="TLDVR-Frame-Check"};
                    if(!small.Create())throw new InvalidOperationException();
                }
                Graphics.Blit(source,small);
                ticket=AsyncGPUReadback.Request(small,0,null);
                sourceFrame=frame;
                pending=true;
            }catch{failed++;}finally{RenderTexture.active=old;}
        }
        internal bool Poll()
        {
            if(!pending)return true;
            try {
                if(!ticket.done)return false;
                pending=false;
                if(ticket.hasError || ticket.GetLayerDataSize()!=pixels.Length){failed++;return true;}
                var data=ticket.GetDataRaw(0);
                if(data==IntPtr.Zero){failed++;return true;}
                unsafe {
                    var bytes=new ReadOnlySpan<byte>((void*)data,pixels.Length);
                    if(!seen || !bytes.SequenceEqual(pixels)){
                        // A moving menu can conceal a frozen background in the
                        // full-frame counter. Compare the first/last four rows
                        // of the same read as well. A static edge alone is valid.
                        const int strip=W*4*4;
                        if(!seen || !bytes[..strip].SequenceEqual(pixels.AsSpan(0,strip)) ||
                           !bytes[^strip..].SequenceEqual(pixels.AsSpan(pixels.Length-strip)))
                            EdgeChanged=sourceFrame;
                        bytes.CopyTo(pixels);lastChanged=sourceFrame;
                    }
                }
                seen=true;
                lastRead=sourceFrame;
            }catch{pending=false;failed++;}
            return true;
        }
        internal void Close(){if(small)UnityEngine.Object.Destroy(small);}
    }

    private IEnumerator JournalSamples(int generation)
    {
        var channels=new[]{new JournalSample(),new JournalSample(),new JournalSample(),new JournalSample()};
        var end=new WaitForEndOfFrame();
        int n=0,tail=0,entry=-1,burst=0;
        float next=0,report=0,maxTurn=0;
        var origin=Quaternion.identity;
        RenderTexture mirror=null;
        string Result()=> $"journal pixels changed/read/missed start={journalSampleStart} n={n} turnDeg={maxTurn:F1} menu={channels[0].Summary} left={channels[1].Summary} right={channels[2].Summary} mirror={channels[3].Summary} edgeLRM={channels[1].EdgeChanged}/{channels[2].EdgeChanged}/{channels[3].EdgeChanged}";
        try {
            while(generation==journalEpoch){
                yield return end;
                if(generation!=journalEpoch)break;
                try {
                    lastEndOfFrame=Time.frameCount;
                    bool ready=true;
                    foreach(var channel in channels)ready &= channel.Poll();
                    float now=Time.realtimeSinceStartup;
                    if(now>=journalUntil || journalBudget==0 || !_sessionFocused || !_sessionStarted || !_xrWorldCamera){
                        if(ready || ++tail>5)break;
                        continue;
                    }
                    if(now>=report && n>0){FrameNote(Result());report=now+1;}
                    lastCompletedRead=channels[3].ReadFrame;
                    // Re-arm the short burst for each new entry, including
                    // rapid re-openings inside an existing measurement window.
                    // Reserve samples for later transitions during long reads.
                    if(entry!=journalEntry){
                        entry=journalEntry;
                        burst=4;
                        next=0;
                    }
                    if(now<next)continue;
                    int frame=Time.frameCount;
                    next=now+(burst>0?.07f:.70f);
                    if(burst>0)--burst;
                    var rotation=_xrWorldCamera.transform.rotation;
                    if(n==0)origin=rotation;
                    maxTurn=Math.Max(maxTurn,Quaternion.Angle(rotation,origin));
                    ++n;--journalBudget;
                    channels[0].Schedule(_menuTexture,frame);
                    // A single instanced array or a shared double-wide pass
                    // cannot be counted as two independent eye measurements.
                    RenderTexture left=null,right=null;
                    try{
                        if(_display!=null && _display.running && _display.GetRenderPassCount()==2){
                            left=_display.GetRenderTextureForRenderPass(0);
                            right=_display.GetRenderTextureForRenderPass(1);
                        }
                    }catch{}
                    channels[1].Schedule(left!=right?left:null,frame);
                    channels[2].Schedule(left!=right?right:null,frame);
                    RenderTexture desktop=null;
                    try{
                        if(!mirror && Screen.width>0 && Screen.height>0 && (long)Screen.width*Screen.height<=9000000){
                            mirror=new RenderTexture(Screen.width,Screen.height,0,RenderTextureFormat.ARGB32);
                            mirror.Create();
                        }
                        if(mirror && mirror.IsCreated() && mirror.width==Screen.width && mirror.height==Screen.height){
                            ScreenCapture.CaptureScreenshotIntoRenderTexture(mirror);
                            desktop=mirror;
                        }
                    }catch{}
                    channels[3].Schedule(desktop,frame);
                }catch{FrameNote("journal pixels unavailable");break;}
            }
        }finally{
            if(generation==journalEpoch){watchingJournal=false;FrameNote(Result());}
            try{foreach(var channel in channels)channel.Close();if(mirror)UnityEngine.Object.Destroy(mirror);}catch{}
        }
    }
}
