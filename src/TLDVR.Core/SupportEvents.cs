using UnityEngine;
using Reason=TLDVR.Core.SupportHistory.Reason;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private SupportHistory support;
    private float supportNext, supportSample, supportPanelAt, supportDisplayAt;
    private int supportUiPosts, supportTexturePosts;
    private int supportLastWorld, supportLastTarget;
    private bool supportWorldSeen, supportTargetSeen;
    private string configuredRuntime="unknown";
    private bool supportWasFocused, supportWasMenu, supportWarned;
    private float supportWorldAt, supportUiAt, supportLastPause=-10;
    private int supportBursts, supportHealth=-1, supportLastHands=-1;
    private readonly List<string> activePanels=new(8);
    private string supportPanels="none";
    private int supportLastSnow,supportLastBreath;
    private float effectSummaryAt;
    private void SummarizeEffects(float now)
    {
        if(now<effectSummaryAt)return;
        effectSummaryAt=now+60f;
        int snow=suppressedSnow-supportLastSnow,breath=suppressedBreath-supportLastBreath;
        supportLastSnow=suppressedSnow;supportLastBreath=suppressedBreath;
        if(snow+breath>0)LoggerInstance.Msg($"VR effects: repeated diagnostics omitted snow={snow} breath={breath}");
    }

    private bool EffectDetail(bool snow)
    {
        if(verboseEffects || (!snow && _p5VerboseBreathFrames))return true;
        if(snow)suppressedSnow++;else suppressedBreath++;
        return false;
    }
    private int suppressedSnow,suppressedBreath;
    private bool verboseEffects => Environment.TickCount64<verboseUntil;
    private readonly long verboseUntil=Environment.GetEnvironmentVariable("TLDVR_VERBOSE_EFFECTS")=="1"?Environment.TickCount64+120000:0;

    // Data in this file must be safe to share. Never copy native log strings,
    // error messages, player-supplied names, paths, coordinates or image data.
    private void StartSupport()
    {
        try
        {
            var archive=Environment.GetEnvironmentVariable("TLDVR_RUN_ARCHIVE");
            var directory=string.IsNullOrWhiteSpace(archive)
                ? Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory,"TLDVR","Logs")
                : Path.Combine(archive,"Support");
            var assembly=typeof(CoreMod).Assembly;
            var id=assembly.ManifestModule.ModuleVersionId.ToString("N")[..12];
            var game=Application.version;
            if(game==null || game.Length>24 || game.Any(c=>!(c>='0' && c<='9' || c=='.')))game="unknown";
            try
            {
                var configured=Environment.GetEnvironmentVariable("XR_RUNTIME_JSON");
                if(string.IsNullOrWhiteSpace(configured) && OperatingSystem.IsWindows())
                    configured=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1","ActiveRuntime","") as string;
                configuredRuntime=Path.GetFileName(configured)?.ToLowerInvariant() switch
                {
                    "openxr_simulator.tldvr.json"=>"Simulator",
                    "steamxr_win64.json"=>"SteamVR",
                    "oculus_openxr_64.json"=>"Meta",
                    "virtualdesktop-openxr.json" or "virtualdesktop-openxr-64.json"=>"VDXR",
                    _=>"unknown"
                };
            }catch{configuredRuntime="unknown";}
            string key=null;
            if(string.IsNullOrWhiteSpace(archive))
            {
                key=AppDomain.CurrentDomain.GetData("TLDVR.SessionLog.Key") as string??Guid.NewGuid().ToString("N");
                AppDomain.CurrentDomain.SetData("TLDVR.SessionLog.Key",key);
            }
            support=new SupportHistory(directory,$"mod={assembly.GetName().Version.ToString(3)} build={id} game={game} configuredRuntime={configuredRuntime}",key);
            SupportNote("start");
        }
        catch{ /* Support logging cannot be a startup prerequisite. */ }
    }

    private void SupportNote(string message,Reason cause=Reason.None)
    {
        try{support?.Note(Time.frameCount,message,cause);}catch{}
    }

    private int supportSceneGeneration, supportFrames;
    private string supportEnvironment="unknown";
    private bool supportTracked, supportLossReported;
    private float supportLossAt;
    private float supportLastUpdate, supportMaxInterval, supportLastSceneTime;

    private void SupportScene()
    {
        try
        {
            // Additive and main scene loads are treated alike. Never include a
            // scene name, location identifier, save slot, position or object name.
            supportEnvironment="unknown";
            supportTracked=supportLossReported=false;
            if(support!=null)support.WatchUpdates=false;
            supportSceneGeneration++;
            supportLastSceneTime=Time.realtimeSinceStartup;
            SupportNote($"sceneLoad={supportSceneGeneration}");
            supportWorldSeen=supportTargetSeen=false;
            supportLastWorld=_p5WorldPostCount;
            supportLastTarget=supportTexturePosts;
            supportPanels="none";supportLastPause=-10;supportBursts=0;
            supportWasMenu=supportWasFocused=false;
        }catch{}
    }

    private void SupportXr(OpenXrNativeEvent value)
    {
        try
        {
            bool lost=_sessionFocused && (value==OpenXrNativeEvent.XrVisible ||
                value==OpenXrNativeEvent.XrSynchronized);
            SupportNote("xr="+value,lost?Reason.Focus:Reason.None);
        }catch{}
    }

    private void SupportInput(bool holdA)
    {
        if(inspectJournalFrames && _menuButton.PressedThisFrame && (_menuWasOpen || watchingJournal))
            MarkJournalOutput();
        if(support==null)return;
        try
        {
            if(_menuButton.PressedThisFrame)SupportNote(holdA?"pause input=hold-A":"pause input=menu");
            if(_leftPrimaryButton.PressedThisFrame)SupportNote("button=X");
            if(_leftSecondaryButton.PressedThisFrame)SupportNote("button=Y");
            if(_rightSecondaryButton.PressedThisFrame)SupportNote("button=B");
            if(!_menuWasOpen && !vrOpen && !_titleActive)return;
            if(_leftGripButton.PressedThisFrame)SupportNote("button=left-grip");
            if(_rightGripButton.PressedThisFrame)SupportNote("button=right-grip");
            if(_rightPrimaryButton.PressedThisFrame)SupportNote("button=A");
            if(_rightTriggerPressedThisFrame)SupportNote("button=trigger");
        }catch{}
    }

    private void SupportPanels(float now,bool open)
    {
        if(support==null || now<supportPanelAt && open==supportWasMenu)return;
        supportPanelAt=now+.085f;
        try
        {
            activePanels.Clear();
            if(open)
            {
                // Reuse registered transforms. No new scene search or reflection.
                foreach(var item in _vrMenuPanels)
                {
                    if(!item.Panel || !item.Panel.gameObject.activeInHierarchy)continue;
                    string name=item.Panel.name;
                    if(!VrMenuPanelNames.Contains(name))continue;
                    if(item.BasePanel is { } p && p && !p.IsEnabled())continue;
                    if(!activePanels.Contains(name))activePanels.Add(name);
                }
            }
            if(vrOpen)activePanels.Add("VR-Options");
            string next=activePanels.Count==0?(open?"other":"none"):string.Join("+",activePanels);
            if(next==supportPanels)return;
            bool burst=false;
            if(activePanels.Contains("Panel_PauseMenu")){
                supportBursts=now-supportLastPause<.75f?supportBursts+1:1;
                supportLastPause=now;
                burst=supportBursts==3;
            }
            SupportNote("panel="+supportPanels+" -> "+next,burst?Reason.Menu:Reason.None);
            supportPanels=next;
        }catch{}
    }

    private void SupportPost(Camera camera)
    {
        try
        {
            if(support!=null && camera && camera==_desktopUiCamera){
                supportUiPosts++;
                if(_menuTexture && camera.targetTexture==_menuTexture)supportTexturePosts++;
            }
        }catch{}
    }

    private void TickSupport()
    {
        if(support==null)return;
        try
        {
            if(support.Unavailable){
                if(!supportWarned){supportWarned=true;LoggerInstance.Warning("Local support report unavailable.");}
                return;
            }
            float now=Time.realtimeSinceStartup;
            float interval=supportLastUpdate>0?now-supportLastUpdate:0f;
            supportLastUpdate=now;
            supportMaxInterval=Math.Max(interval,supportMaxInterval);
            supportFrames++;
            if(now<supportNext)return;
            supportNext=now+.10f;
            bool focused=_sessionFocused && _sessionStarted && !_titleActive && !_p5LoadingPresentationActive;
            bool active=focused && supportWorldSeen && now-supportLastSceneTime>3f;
            support.WatchUpdates=active;
            if(!active || (_leftControllerTracked && _rightControllerTracked))
            {
                supportTracked=active;
                supportLossReported=false;
                supportLossAt=now;
            }
            else if(supportTracked && !supportLossReported && now-supportLossAt>=1f)
            {
                supportLossReported=true;
                SupportNote("controller tracking unavailable",Reason.Tracking);
            }
            if(interval>=.75f && active && supportWasFocused && now-supportLastSceneTime>interval+3f)
                SupportNote($"update gapMs={(int)(interval*1000)}",Reason.Gap);
            bool menu=_menuWasOpen && _menuQuad && _menuQuad.activeInHierarchy;
            bool ui=_desktopUiCamera && _desktopUiCamera.enabled;
            bool target=_menuTexture && _menuTexture.IsCreated();
            bool ray=_rightControllerRay && _rightControllerRay.enabled && _rightControllerRay.gameObject.activeInHierarchy;
            bool leftHeld=_leftPhysicalGrab.HeldItem!=null || _leftPhysicalGrab.NativeEquippedItem!=null;
            bool rightHeld=_rightPhysicalGrab.HeldItem!=null || _rightPhysicalGrab.NativeEquippedItem!=null;
            int bits=(leftHeld?2048:0)|(rightHeld?4096:0)|(_inspectModeActive?8192:0)|
                (Application.isFocused?1:0)|(_sessionFocused?2:0)|(_leftControllerTracked?4:0)|
                (_rightControllerTracked?8:0)|(menu?16:0)|(ui?32:0)|(target?64:0)|(ray?128:0)|
                (_p5MenuPointerValid?256:0)|(_sessionStarted?512:0)|(_p5MenuRequiresNeutral?1024:0);
            int hands=0;
            foreach(var hand in _motionHandVisuals)
                if(hand.HandObject && hand.HandObject.activeInHierarchy)hands|=hand.Right?2:1;
            bool periodic=now>=supportSample;
            if(bits!=supportHealth || hands!=supportLastHands || periodic)
            {
                supportHealth=bits;supportLastHands=hands;
                SupportNote($"appFocus={Application.isFocused} xrFocus={_sessionFocused} session={_sessionStarted}"
                    +$" trackedL={_leftControllerTracked} trackedR={_rightControllerTracked} handObjectL={(hands&1)!=0} handObjectR={(hands&2)!=0} holdingL={leftHeld} holdingR={rightHeld} inspect={_inspectModeActive} overlay={menu} ray={ray}"
                    +$" hit={_p5MenuPointerValid} neutralRequired={_p5MenuRequiresNeutral} uiCamera={ui} textureReady={target}");
            }
            if(periodic)
            {
                supportSample=now+1;
                SummarizeEffects(now);
                string mode=_titleActive?"title":_p5LoadingPresentationActive?"loading":_sessionStarted?"active":"inactive";
                SupportNote($"state={mode} sceneLoad={supportSceneGeneration} environment={supportEnvironment} seated={vrPrefs.Seated} updates={supportFrames} maxGapMs={(int)(supportMaxInterval*1000)}");
                supportFrames=0;
                supportMaxInterval=0;
                SupportNote($"panels={supportPanels} before={_p5BeforeRenderCount} world={_p5WorldPostCount} weapon={_p5WeaponPostCount}"
                    +$" ui={supportUiPosts} uiToMenuTarget={supportTexturePosts} paused={Time.timeScale==0}");
                if(now>=supportDisplayAt)
                {
                    supportDisplayAt=now+5;
                    // P5 statistics contain numbers or provider availability only.
                    bool fresh=!_p5DisplayStatsFault && _display!=null && _display.running &&
                        now<=_p5NextDisplayStatsAt+.25f && _p5DisplayStats.StartsWith("sampleAt:",StringComparison.Ordinal);
                    SupportNote(fresh?_p5DisplayStats:"present=unknown dropped=unknown");
                }
            }
            // Rendering to a target is a callback, not proof of changed pixels.
            if(!supportWorldSeen && _p5WorldPostCount!=supportLastWorld)
                SupportNote("boundary=first-world-callback");
            supportWorldSeen|=_p5WorldPostCount!=supportLastWorld;
            supportTargetSeen|=supportTexturePosts!=supportLastTarget;
            if(!supportWorldSeen || !focused || !supportWasFocused || _p5WorldPostCount!=supportLastWorld ||
                !_xrWorldCamera || !_xrWorldCamera.enabled || _inspectModeActive)supportWorldAt=now;
            if(!supportTargetSeen || !focused || !supportWasFocused || !menu || !supportWasMenu ||
                supportTexturePosts!=supportLastTarget)supportUiAt=now;
            if(now-supportWorldAt>=3f || now-supportUiAt>=3f)
            {
                SupportNote(now-supportWorldAt>=3f?"world callbacks stalled":"menu target callbacks stalled",Reason.Render);
                supportWorldAt=supportUiAt=now;
            }
            supportLastWorld=_p5WorldPostCount;supportLastTarget=supportTexturePosts;
            supportWasMenu=menu;supportWasFocused=focused;
        }
        catch{ /* Optional telemetry must never affect gameplay. */ }
    }
}
