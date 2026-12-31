using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Borrow original native HUD render elements; do not replace them with numeric summaries.
    // No gameplay writes, new input owner,
    // colliders, hand mesh edits, scope replacement or dependency on an avatar.
    private sealed class P5HudText
    {
        public GameObject Root;
        public UILabel Label;
        public Color NativeColor=Color.white;
        public UILabel.Effect SavedEffect;
        public Color SavedColor;
        public Vector2 SavedDistance;
        public bool ScoopStyle;
        public UIWidget.Pivot NativePivot;
        public NGUIText.Alignment NativeAlignment;
    }
    private sealed class P5HudNotice
    {
        public string Text;
        public float Born,Duration,ShownAt=-1;
        public int Repeats;
        public int Priority=3;
        public int Row=-1;
        public Color? NativeColor;
        public bool WorldAnchored;
        public Vector3 WorldPosition,WorldOrigin;
        public Quaternion WorldRotation;
        public float StartAlpha=1;
        public bool Stored, Scoop;
        public float LookDown;
    }
    private sealed class P5HudWidgetLease
    {
        public UIWidget Widget;
        public bool Enabled;
    }
    private sealed class P5HudTransformLease
    {
        public Transform Transform;
        public Vector3 Position,Scale;
        public Quaternion Rotation;
        public Renderer Renderer;
        public LocationRevealText Reveal;
        public Bounds? GlyphBounds;
        public string GlyphText;
        public Transform OriginalParent;
        public int OriginalSibling;
        public GameObject WorldRoot;
public UILabel Caption;
        public UIWidget[] Widgets;
    }
    private P5NativeHudPiece _wristShelter;
    private readonly List<P5HudTransformLease> _damageSlots=new();
    private void RestoreDamageRow(int i)
    {
        var entry=_damageSlots[i];
        _damageSlots[i]=null;
        if(entry?.Transform==null)return;
        entry.Transform.localPosition=entry.Position;
        entry.Transform.localRotation=entry.Rotation;
    }
    private UILabel _damageSizeLabel;
    private UIPanel _damagePanel;
    private bool _ownDamagePanel;
    private void ReleaseDamagePanel()
    {
        if(_ownDamagePanel && _damagePanel){
            _damagePanel.enabled=false;
            UnityEngine.Object.Destroy(_damagePanel);
        }
        _damagePanel=null;
        _ownDamagePanel=false;
    }

    private UIWidget[] BindDamageRow(Transform grid,Transform row)
    {
        // Keep the original NGUI animations, fonts, sprites and native pooling.
        // Only isolate their batch so the second pass never copies a shared HUD.
        if(!_damagePanel || _damagePanel.transform!=grid){
            ReleaseDamagePanel();
            _damagePanel=grid.GetComponent<UIPanel>();
            _ownDamagePanel=!_damagePanel;
            if(_ownDamagePanel){
                _damagePanel=grid.gameObject.AddComponent(Il2CppType.Of<UIPanel>()).TryCast<UIPanel>();
                _damagePanel.depth=1090;
                _damagePanel.clipping=UIDrawCall.Clipping.None;
            }
        }
        var widgets=row.GetComponentsInChildren<UIWidget>(true).OrderBy(w=>w.depth).ToArray();
        foreach(var widget in widgets){
            if(widget.panel==_damagePanel)continue;
            widget.RemoveFromPanel();
            widget.ParentHasChanged();
            widget.CreatePanel();
            widget.Invalidate(true);
            widget.MarkAsChanged();
        }
        return widgets;
    }
    private P5HudText _p5WristHud,_p5WeaponAmmo;
    private readonly List<P5HudText> _p5NoticeLabels=new();
    private readonly List<P5HudNotice> _p5Notices=new();
    private readonly List<P5HudWidgetLease> _p5HudLeases=new();
    private readonly List<UIWidget> _p5SurvivalWidgets=new();
    private readonly List<P5HudTransformLease> _p5NoticeTransforms=new();
    private static void P5NativeLocationRevealed(){
        // A newly discovered location starts centred. Its second line uses
        // exactly the same reference even if native discovery queued both.
        if(Instance?._sessionStarted==true){
            Instance._p5NoticeBodyFrameValid=false;
            foreach(var lease in Instance._p5NoticeTransforms){lease.GlyphBounds=null;lease.GlyphText=null;}
        }
    }
    private Panel_HUD _p5SpatialNativeHud;
    private Transform _p5BoundHudSizeGroup;
    private float _p5NextHudBindingTry;
    private bool _p5SpatialHudFault,_p5NoticeHookInstalled,_p5GearNoticeHookInstalled;
    private P5NativeHudPiece _p5NativeGearNoticePiece;
    private readonly List<P5NativeHudPiece> _p5NativeMessageSources=new();
    private sealed class P5NativeHudPiece
    {
        public string Name;
        public Transform Transform;
        public Vector3 BoundsCentre;
            // Alternative centre for a duration gauge in the stock ammo widget.
            public Vector3? DurationCentre;
            public float DurationWidth;
        public Vector3? ArrowCentre;
        public float ArrowWidth;
        public UIWidget[] Widgets;
        public float Width;
        public Vector2 Offset;
        public StatusBar Bar;
        public GameObject Root;
        public Transform Source;
        public Transform SourceParent;
        public GameObject SourceDrawOwner;
        public int SourceSibling;
        public UIWidget[] SourceWidgets;
        public Transform[] SourceTransforms,CloneTransforms;
        public float NextMirror;
        public UIPanel SourcePanel,DisplayPanel;
        public bool OwnSourcePanel;
        public float SourcePanelAlpha;
    }
    private sealed class P5NativePanelLease
    {
        public UIWidget Widget;
        public UIPanel Original;
    }
    private readonly List<P5NativePanelLease> _p5NativePanels=new();

    private readonly List<P5NativeHudPiece> _p5NativeWristPieces=new();
    private P5NativeHudPiece _p5NativeAmmoPiece,_p5NativeAimPiece;
    private readonly List<P5NativeHudPiece> _p5NativeWeaponPromptPieces=new();
    private float _p5NativeShowAt;
    private bool _p5NativeSurvivalBorrowed,_p5NativeAmmoBorrowed;
    private GameObject _p5NativeWristAnchor;
    private MotionHandVisual _p5WristVisual;
    private Vector3 _p5WristHudLocal,_p5WristHudDorsal,_p5WristHudAlong;
    private bool _p5WristHudGeometry;
    private float _wristOpacity,_nextWristReveal;
    private readonly Vector3[] handReadoutForward=new Vector3[2];
    private readonly int[] handReadoutFrame={-100,-100};
    private const float HandGaugeWidth=.084f;
    // The authored 61-pixel canvas contains a very thin track. At hand
    // distance retain its endpoints, increasing only the painted thickness.
    private static void FitHandTrack(UISprite target, UISprite original, bool fill)
    {
        if(!target || !original)return;
        // These sprites keep their authored aspect on enable. Stretch
        // the display copy only, always relative to the source.
        var scale=original.transform.localScale;
        scale.y*=fill?2.05f:2.55f;
        target.transform.localScale=scale;
        if(!fill)target.color=new Color(.065f,.071f,.077f,original.color.a);
    }
    private Vector3 HandReadout(Transform head,Transform anchor,bool right)
    {
        int i=right?1:0;
        var forward=Vector3.ProjectOnPlane(anchor.position-head.position,Vector3.up);
        if(forward.sqrMagnitude<.0025f)forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
        if(forward.sqrMagnitude<1e-6f)forward=Vector3.forward;
        if(handReadoutFrame[i]!=Time.frameCount){
            var desired=forward.normalized;
            handReadoutForward[i]=(Time.frameCount-handReadoutFrame[i]>2)?desired:
                Vector3.Slerp(handReadoutForward[i],desired,1-Mathf.Exp(-16*Time.unscaledDeltaTime));
            handReadoutFrame[i]=Time.frameCount;
        }
        var dir=handReadoutForward[i];
        // A global Y offset collapses when looking down. Locate the track
        // in the hand's view plane and keep its bottom edge clear of
        // the actual cuff. Never rotate it with the forearm.
        var ray=anchor.position-head.position;
        var normal=ray.sqrMagnitude>.0001f ? ray.normalized : dir;
        var side=Vector3.Cross(Vector3.up,dir)*(right?1f:-1f);
        var up=Vector3.Cross(normal,side)*(right?1f:-1f);
        var centre=anchor.position;
        float lift=.058f;
        if(trialFull && trialRig!=null && trialRig.Root && trialRig.Root.gameObject.activeInHierarchy){
            var joint=trialRig.WristJoint(i);
            if(joint){
                var delta=joint.position-centre;
                if(delta.sqrMagnitude<.034f)
                    lift=Mathf.Max(lift,Mathf.Clamp(Vector3.Dot(delta,up)+.064f,.047f,.102f));
            }
        }
        return centre+side*.066f+up*lift;
    }

    private bool BindP5WristHudGeometry(MotionHandVisual hand)
    {
        if(ReferenceEquals(hand,_p5WristVisual))return _p5WristHudGeometry;
        _p5WristVisual=hand;_p5WristHudGeometry=false;
        if(hand?.OpenVertices==null)return false;
        var points=hand.OpenVertices;
        // Some native gloves are already closed and need no added wrist cap.
        // Their actual authored wrist bone is the anatomical anchor instead.
        var wrist=hand.WristClosure?.Centre??hand.NativeWristLocal;
        int originalVertices=hand.WristClosure?.OriginalVertices??points.Length;
        // Use this native model's authored finger arcs to find its longitudinal
        // and thumb sides. This positions optional text only: no pose, mesh,
        // contact sample, controller or calibration is modified.
        Vector3 ArticulatedCentre(Vector3[][] frames){
            var end=frames?.LastOrDefault();if(end==null||end.Length!=points.Length)return wrist;
            var sum=Vector3.zero;float weight=0;
            for(int i=0;i<originalVertices;i++){
                var w=(end[i]-points[i]).sqrMagnitude;sum+=points[i]*w;weight+=w;
            }
            return weight>1e-8f?sum/weight:wrist;
        }
        var along=ArticulatedCentre(hand.FistFrames)-wrist;
        if(along.sqrMagnitude<1e-5f)return false;along.Normalize();
        var thumb=ArticulatedCentre(hand.ThumbFrames)-wrist;
        thumb-=along*Vector3.Dot(thumb,along);
        if(thumb.sqrMagnitude<1e-5f)return false;thumb.Normalize();
        var dorsal=Vector3.Cross(along,thumb)*(hand.Right?-1:1);
        // Sample only the proximal palm, excluding fingers and the closure cap.
        float surface=float.NegativeInfinity;
        for(int i=0;i<originalVertices;i++){
            if(points[i].sqrMagnitude<1e-10f)continue; // split-out opposite side
            var d=points[i]-wrist;var distance=Vector3.Dot(d,along);
            if(distance>.015f&&distance<.055f){
                surface=Mathf.Max(surface,Vector3.Dot(d,dorsal));
            }
        }
        if(!float.IsFinite(surface)||surface<-.05f||surface>.08f)return false;
        _p5WristHudAlong=along;_p5WristHudDorsal=dorsal;
        _p5WristHudLocal=wrist+along*WristStatusLayout.Reach+dorsal*(surface+WristStatusLayout.Standoff);
        if(hand.WristClosure==null && hand.HandObject.name=="TLDVR-Left-Standalone-WorkGloves"){
            // The measured delta was in the final display axes. Convert it
            // once during binding. Personal calibration remains independent.
            var display=Quaternion.LookRotation(-dorsal,along)*Quaternion.AngleAxis(75f,Vector3.forward)
                *Quaternion.Euler(WristDefaultEuler);
            _p5WristHudLocal+=display*new Vector3(-.0493f,-.0054f,.0038f);
        }
        return _p5WristHudGeometry=true;
    }

    private void InstallP5SpatialHudEvents()
    {
        try {
            var method=AccessTools.Method(typeof(HUDMessage),"AddMessageToQueue",new[]{typeof(HUDMessage.HUDMessageInfo)});
            if(method==null)throw new MissingMethodException("Installed native HUDMessage.AddMessageToQueue");
            _harmony.Patch(method,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeNoticeQueued)));
            _p5NoticeHookInstalled=true;
            var location=AccessTools.Method(typeof(Panel_HUD),"ShowRegionReveal",new[]{typeof(string),typeof(string),typeof(bool)});
            if(location!=null)_harmony.Patch(location,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeLocationRevealed)));
var localReveal=AccessTools.Method(typeof(Panel_HUD),"ShowLocationReveal",new[]{typeof(string),typeof(string),typeof(bool)});
if(localReveal!=null)_harmony.Patch(localReveal,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeLocationRevealed)));
#if !WINTERMUTE
            var gear=AccessTools.Method(typeof(GearMessage),"AddMessageToQueue",new[]{typeof(Panel_HUD),typeof(GearMessage.GearMessageInfo),typeof(bool)});
#else
            var gear=AccessTools.Method(typeof(GearMessage),"AddMessageToQueue",new[]{typeof(GearMessage.GearMessageInfo),typeof(bool)});
#endif
            if(gear==null)throw new MissingMethodException("Installed GearMessage.AddMessageToQueue");
            _harmony.Patch(gear,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeGearNoticeQueued)));
            _p5GearNoticeHookInstalled=true;
            var fade=AccessTools.Method(typeof(HUDMessage),"AddMessageFadeIn",new[]{typeof(string),typeof(float),typeof(bool)});
            if(fade!=null)_harmony.Patch(fade,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeFadeNoticeQueued)));
        }catch(Exception e){LoggerInstance.Warning($"P5-SPATIAL-HUD notification binding unavailable: {e.Message}");}
    }
    private static void P5NativeNoticeQueued(HUDMessage.HUDMessageInfo __0)
    {
        // Copy immediately: the native queue reuses HUDMessageInfo instances.
        try {
            var owner=Instance;
            if(owner?._sessionStarted!=true||owner._p5SpatialHudFault||__0==null||string.IsNullOrWhiteSpace(__0.m_Text))return;
            var now=Time.unscaledTime;var text=__0.m_Text;
            var existing=owner._p5Notices.LastOrDefault(n=>string.Equals(n.Text,text,StringComparison.OrdinalIgnoreCase)&&(n.ShownAt<0||now-n.ShownAt<n.Duration));
            // AddMessageToQueue also sees native requeues. A message already
            // pending/visible has one presentation owner, not another row.
            if(existing!=null){existing.Repeats=Math.Max(existing.Repeats,Math.Max(1,__0.m_Instances));return;}
            owner.EnqueueP5Notice(new P5HudNotice{Text=text,Born=now,Duration=__0.m_DisplayTime>0?__0.m_DisplayTime:4f,StartAlpha=__0.m_StartAlpha,Priority=__0.m_Priority,Repeats=Math.Max(1,__0.m_Instances)});
        }catch{/* Optional presentation must never abort a native notification. */}
    }
#if !WINTERMUTE
    private static void P5NativeGearNoticeQueued(GearMessage.GearMessageInfo __1,bool __2)
#else
    private static void P5NativeGearNoticeQueued(GearMessage.GearMessageInfo __0,bool __1)
        => DisplayCampaignGearNotice(__0,__1);
    private static void DisplayCampaignGearNotice(GearMessage.GearMessageInfo __1,bool __2)
#endif
    {
        try{
            if(__1==null)return;
            var text=string.IsNullOrWhiteSpace(__1.m_HeaderText)?__1.m_Text:
                string.IsNullOrWhiteSpace(__1.m_Text)?__1.m_HeaderText:__1.m_HeaderText+"\n"+__1.m_Text;
            Instance?.QueueP5SupplementalNotice(text,__1.m_DisplayTime,__2,__1.m_Color);
        }catch{/* Native queue/audio/quick-key state must remain unaffected. */}
    }
    private static void P5NativeFadeNoticeQueued(string __0,float __1,bool __2)
    {try{Instance?.QueueP5SupplementalNotice(__0,__1,__2,null);}catch{}}
    private void QueueP5SupplementalNotice(string text,float duration,bool priority,Color? color,bool stored=false)
    {
        if(!_sessionStarted||_p5SpatialHudFault||string.IsNullOrWhiteSpace(text))return;
        var now=Time.unscaledTime;
        var same=_p5Notices.LastOrDefault(n=>string.Equals(n.Text,text,StringComparison.OrdinalIgnoreCase)&&(n.ShownAt<0||now-n.ShownAt<n.Duration));
        if(same!=null)return;
        var notice=new P5HudNotice{Stored=stored,Text=text,Born=now,Duration=duration>0?duration:4f,
            StartAlpha=color.HasValue&&color.Value.a>0?color.Value.a:1f,NativeColor=color,Priority=priority?1:3,Repeats=1};
        EnqueueP5Notice(notice);
    }
    private void EnqueueP5Notice(P5HudNotice notice)
    {
        const int capacity = 32;
        if (_p5Notices.Count >= capacity)
        {
            var now = Time.unscaledTime;
            _p5Notices.RemoveAll(n => n.ShownAt >= 0 && now - n.ShownAt >= n.Duration);
            if (_p5Notices.Count >= capacity)
            {
                // Keep every visible row. Pending rows follow the native priority order.
                var displaced = _p5Notices.FindLastIndex(n => n.ShownAt < 0 && n.Priority > notice.Priority);
                if (displaced < 0) return;
                _p5Notices.RemoveAt(displaced);
            }
        }
        var head=_xrWorldCamera?.transform;
        if(head!=null){
            var origin=head.TransformPoint(new Vector3(0,.32f,1.5f));
            notice.WorldPosition=notice.WorldOrigin=origin;notice.WorldRotation=head.rotation;notice.WorldAnchored=true;
        }
        var before=_p5Notices.FindIndex(n=>n.ShownAt<0&&n.Priority>notice.Priority);
        if(before<0)_p5Notices.Add(notice);else _p5Notices.Insert(before,notice);
    }
    private P5HudText CreateP5HudText(string name,int width,int height,int size,UILabel source=null)
    {
        source??=_p5SpatialNativeHud?.m_InspectMode_Title;
        if(source==null||(source.bitmapFont==null&&source.trueTypeFont==null))return null;
        var root=new GameObject(name);root.layer=VrUiLayer;root.hideFlags=HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(root);
        try {
            var panel=root.AddComponent(Il2CppType.Of<UIPanel>()).TryCast<UIPanel>();
            panel.depth=1100;panel.clipping=UIDrawCall.Clipping.None;
            var label=root.AddComponent(Il2CppType.Of<UILabel>()).TryCast<UILabel>();
            // Set exactly ONE native font, preserving the qualified F8 contract.
            if(source.bitmapFont!=null)label.bitmapFont=source.bitmapFont;else label.trueTypeFont=source.trueTypeFont;
            label.fontSize=size;label.width=width;label.height=height;label.maxLineCount=3;
            label.overflowMethod=UILabel.Overflow.ShrinkContent;label.pivot=UIWidget.Pivot.Center;
            label.alignment=NGUIText.Alignment.Center;label.color=new Color(.88f,.96f,1f,1f);
            label.panel=panel;panel.AddWidget(label);
            return new P5HudText{Root=root,Label=label,NativeColor=label.color};
        }catch {UnityEngine.Object.Destroy(root);throw;}
    }
    private void LeaseP5HudWidget(UIWidget widget,bool hide)
    {
        if(widget==null)return;
        P5HudWidgetLease lease=null;
        foreach(var entry in _p5HudLeases)if(entry.Widget==widget){lease=entry;break;}
        if(hide){
            if(lease==null){lease=new P5HudWidgetLease{Widget=widget,Enabled=widget.enabled};_p5HudLeases.Add(lease);}
            if(widget.enabled)widget.enabled=false; // Rendering component only; native owners keep running.
        }else if(lease!=null){widget.enabled=lease.Enabled;_p5HudLeases.Remove(lease);}
    }
    private P5NativeHudPiece _p5BuffPiece;
    private readonly P5NativeHudPiece[] worldWarnings = new P5NativeHudPiece[3];
    private void BindWarning(int i,UIWidget source,string name)
    {
        if(source==null)return;
        try{worldWarnings[i]=BindP5NativePiece(name,source.transform,Vector2.zero,.09f,null,new[]{source});}
        catch(Exception ex){ LoggerInstance.Warning(name+" kept native: "+ex.Message); }
    }
    private void PositionWarnings(Transform head, bool spatial,bool wristVisible)
    {
        for(int i=0;i<worldWarnings.Length;i++){
            var piece=worldWarnings[i];
            if(piece?.Root==null)continue;
            if(!spatial || piece.Source==null || !piece.Source.gameObject.activeInHierarchy){
                piece.Root.SetActive(false);RestoreP5NativePiece(piece);continue;
            }
            if(i<=1){
                var mount=_p5NativeWristAnchor?.transform;
                if(mount==null){piece.Root.SetActive(false);RestoreP5NativePiece(piece);continue;}
                // SourcePanel is leased at alpha zero. Inspect the native
                // state and local sprite alpha, never its leased finalAlpha.
                var burden=_p5SpatialNativeHud.m_Sprite_Encumbered;
                bool active = i==0 ? _p5SpatialNativeHud.m_ScentIndicator?.m_IndicatorValue>0
                    : burden && burden.enabled && burden.alpha>.001f;
                var load=mount.position+mount.rotation*new Vector3(i==0?WristStatusLayout.ScentX:WristStatusLayout.StatusX,
                    i==0?WristStatusLayout.ScentY:WristStatusLayout.LoadY,0);
                if(piece.DisplayPanel.alpha!=_wristOpacity)piece.DisplayPanel.alpha=_wristOpacity;
                PositionP5NativePiece(piece,load,mount.rotation,i==0?WristStatusLayout.ScentBox:WristStatusLayout.LoadBox,wristVisible && active);
                continue;
            }
            UpdateP5NoticeBodyFrame(head);
            // Eating and thin ice previously shared the centre at almost
            // identical heights. Keep the warning in a reserved left lane.
            var axes=_p5NoticeBodyRotation;
            var offset=new Vector3(-.368f,-.243f,1.14f);
            PositionP5NativePiece(piece,_p5NoticeBodyOrigin+axes*offset,axes,
                // The animator keeps ThinIceIndicator active even in a dry
                // cabin. Mirror the native warning bit, not the always-active
                // GameObject. Keep the NGUI source leased while hidden.
                i==0?.113f:.218f,
                i!=2 || GameManager.GetIceCrackingManager()?.m_ShowingWeakIceLabel==true);
        }
    }
    private readonly List<UIWidget> _consumeCancelSources=new();
    // The equipment popup reuses the gun buttons and mouse wheel when placing
    // ice holes. Only suppress drawing during the actual VR preview.
    private readonly List<UIWidget> _icePreviewHints = new();
    private bool _icePreviewHidden;
    private void UpdateIcePreviewHints(bool active)
    {
        if (!active && !_icePreviewHidden) return;
        foreach (var widget in _icePreviewHints)
            if (!active || (widget!=null && widget.enabled)) LeaseP5HudWidget(widget, active);
        _icePreviewHidden = active;
    }
    private void CacheConsumeCancel(Transform group){
        if(group==null)return;
        foreach(var w in group.GetComponentsInChildren<UIWidget>(true))if(w!=null&&!_consumeCancelSources.Contains(w))_consumeCancelSources.Add(w);
    }
    private void LeaseP5HudGroup(Component component,bool hide)
    {
        if(component==null)return;
        foreach(var widget in component.GetComponentsInChildren<UIWidget>(true))LeaseP5HudWidget(widget,hide);
    }
    private void RestoreP5HudWidgets()
    {
        foreach(var lease in _p5HudLeases){try{if(lease.Widget!=null)lease.Widget.enabled=lease.Enabled;}catch{}}
        _p5HudLeases.Clear();
    }
    private P5NativeHudPiece _struggleBarDisplay;
    private P5NativeHudPiece _struggleCaptionDisplay;
    private bool _struggleDisplayFault;
    private bool _struggleDisplayPlaced;
    private Quaternion _struggleDisplayRotation;

    private bool restoreTimedScent;
    private void ClearP5SpatialHud()
    {
        ClearWristTime();
        if (restoreTimedScent && _p5SpatialNativeHud && _p5SpatialNativeHud.m_ScentIndicator is { } scent)
            scent.m_AlwaysShowWhenAboveZero = false;
#if !WINTERMUTE
        ClearFurnishPrompt();
#endif
        restoreTimedScent = false;
        ReleaseWeightNotice();
        _consumeCancelSources.Clear();
        _icePreviewHints.Clear();
        for(int i=0;i<worldWarnings.Length;i++){DestroyP5NativePiece(worldWarnings[i]);worldWarnings[i]=null;}
        _icePreviewHidden = false;DestroyP5NativePiece(_p5BuffPiece);_p5BuffPiece=null;
        DestroyP5NativePiece(_wristShelter);_wristShelter=null;
        ReleaseEncounterOverlay();
        ReleaseDamagePanel();
        for(int i=0;i<_damageSlots.Count;i++)RestoreDamageRow(i);
        _damageSlots.Clear();_damageSizeLabel=null;
        ReleasePackMeter();
        _packMeterFault=false;
        LeaveEncounterHints();
        DestroyP5NativePiece(_encounterAction);
        _encounterAction=null;
        DestroyP5NativePiece(_struggleCaptionDisplay);
        DestroyP5NativePiece(_struggleBarDisplay);
        _struggleCaptionDisplay = null;
        _struggleBarDisplay = null;
        _struggleDisplayFault = false;
        _struggleDisplayPlaced = false;
        ClearP5LanternFuelHud();
        ClearPendingTin();
        ResetIceDisplay();
        ClearIceCatch();
#if !WINTERMUTE
        ClearRadioLine();
        ClearRadioChoices();gazeMustLeave=false;
#endif
        ClearP5MouthProgressHud();
        foreach(var message in _p5NativeMessageSources)DestroyP5NativePiece(message);
        _p5NativeMessageSources.Clear();
        foreach(var piece in _p5NativeWristPieces)DestroyP5NativePiece(piece);
        DestroyP5NativePiece(_p5NativeAmmoPiece);DestroyP5NativePiece(_p5NativeAimPiece);
        DestroyP5NativePiece(_p5NativeGearNoticePiece);_p5NativeGearNoticePiece=null;
        foreach(var piece in _p5NativeWeaponPromptPieces)DestroyP5NativePiece(piece);
        _p5NativeWeaponPromptPieces.Clear();_p5NativeAimPiece=null;
        foreach(var lease in _p5NativePanels.ToArray()){try{RestoreP5NativeWidgetPanel(lease.Widget);}catch{}}
        _p5NativePanels.Clear();
        _p5NativeWristPieces.Clear();_p5NativeAmmoPiece=null;
        _p5NativeSurvivalBorrowed=false;_p5NativeAmmoBorrowed=false;
        if(_p5NativeWristAnchor!=null)UnityEngine.Object.Destroy(_p5NativeWristAnchor);_p5NativeWristAnchor=null;
        RestoreP5HudWidgets();
        foreach(var lease in _p5NoticeTransforms){try{RestoreNoticeTransform(lease);}catch{}}
        _p5NoticeTransforms.Clear();_p5SurvivalWidgets.Clear();
        void Destroy(P5HudText text){if(text?.Root!=null)UnityEngine.Object.Destroy(text.Root);}
        Destroy(_p5WristHud);Destroy(_p5WeaponAmmo);foreach(var label in _p5NoticeLabels)Destroy(label);
        _p5WristHud=null;_p5WeaponAmmo=null;_p5NoticeLabels.Clear();_p5Notices.Clear();_p5SpatialNativeHud=null;
        if (trialHeightLabel?.Root != null) UnityEngine.Object.Destroy(trialHeightLabel.Root);
        trialHeightLabel = null;
        _p5NativeShowAt=0;_p5BoundHudSizeGroup=null;_p5NoticeBodyFrameValid=false;
        _p5WristVisual=null;_p5WristHudGeometry=false;_wristOpacity=_nextWristReveal=0;
    }
    private P5NativeHudPiece BindP5NativePiece(string name,Transform source,Vector2 offset,float width,StatusBar bar=null,UIWidget[] boundsWidgets=null)
    {
        if(source==null)return null;
        var originals=source.GetComponentsInChildren<UIWidget>(true).Where(w=>w!=null).ToArray();
        if(originals.Length==0)return null;
        var bounds=boundsWidgets??originals.Where(w=>w.TryCast<UISprite>()!=null||w.TryCast<UILabel>()!=null).ToArray();
        Vector3 min=new(float.PositiveInfinity,float.PositiveInfinity,0),max=new(float.NegativeInfinity,float.NegativeInfinity,0);
        foreach(var w in bounds)if(w!=null)foreach(var corner in w.worldCorners){var v=source.InverseTransformPoint(corner);min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
        if(!float.IsFinite(max.x-min.x)||max.x-min.x<=0)return null;
        var root=new GameObject("TLDVR-Original-"+name);root.layer=VrUiLayer;root.hideFlags=HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(root);
        try{
            var panel=root.AddComponent(Il2CppType.Of<UIPanel>()).TryCast<UIPanel>();panel.depth=1090;panel.clipping=UIDrawCall.Clipping.None;root.SetActive(false);
            // Only display components are allowed to run in the authored clone.
            // Original native gameplay/UI owners remain the sole source of state.
            var clone=UnityEngine.Object.Instantiate(source.gameObject,root.transform,false);
            clone.transform.localPosition=Vector3.zero;clone.transform.localRotation=Quaternion.identity;clone.transform.localScale=Vector3.one;
            SetLayerRecursively(clone.transform,VrUiLayer);
            foreach(var behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                if(behaviour.TryCast<UIWidget>()==null)behaviour.enabled=false;
            foreach(var collider in clone.GetComponentsInChildren<Collider>(true))collider.enabled=false;
            var widgets=clone.GetComponentsInChildren<UIWidget>(true).ToArray();
            if(widgets.Length!=originals.Length)throw new InvalidOperationException("Native HUD clone widget identity mismatch");
            foreach(var w in widgets){w.RemoveFromPanel();w.leftAnchor.target=null;w.rightAnchor.target=null;w.topAnchor.target=null;w.bottomAnchor.target=null;w.panel=panel;panel.AddWidget(w);}
            var piece=new P5NativeHudPiece{Name=name,Root=root,DisplayPanel=panel,Source=source,Transform=root.transform,BoundsCentre=(min+max)*.5f,Width=max.x-min.x,
                Widgets=widgets,SourceWidgets=originals,Offset=offset,Bar=bar,SourceTransforms=source.GetComponentsInChildren<Transform>(true).ToArray(),CloneTransforms=clone.GetComponentsInChildren<Transform>(true).ToArray()};
            clone.SetActive(true);root.SetActive(false);return piece;
        }catch{UnityEngine.Object.Destroy(root);throw;}
    }
    private void BindP5NativeSourcePanel(P5NativeHudPiece piece)
    {
        // NGUI owns drawcalls through the nearest actual ancestor panel.
        // Merely writing widget.panel leaves old native drawcall ownership live.
        foreach(var widget in piece.SourceWidgets){
            _p5NativePanels.Add(new P5NativePanelLease{Widget=widget,Original=widget.panel});
            widget.RemoveFromPanel();
        }
        var renderOwner=piece.Source;
        if(piece.Source.GetComponent<UIWidget>()!=null){
            // Native30: a panel on the SAME object as UILabel has alpha0,
            // but UILabel.finalAlpha1: UIRect.parent excludes its own object.
            // Give the original widget root a true private draw ancestor while all
            // original UI/controller references and local layout stay valid.
            piece.SourceParent=piece.Source.parent;piece.SourceSibling=piece.Source.GetSiblingIndex();
            piece.SourceDrawOwner=new GameObject("TLDVR-Native-Notice-DrawOwner");
            piece.SourceDrawOwner.layer=piece.Source.gameObject.layer;piece.SourceDrawOwner.hideFlags=HideFlags.HideAndDontSave;
            piece.SourceDrawOwner.transform.SetParent(piece.SourceParent,false);
            piece.Source.SetParent(piece.SourceDrawOwner.transform,false);
            renderOwner=piece.SourceDrawOwner.transform;
            piece.SourceWidgets[0].ParentHasChanged();
        }
        if(piece.Name=="Ammunition"&&piece.SourceDrawOwner==null){
            // Native30: ShowAmmoForTime animates AmmoWidget's own panel back
            // to alpha1. Lease the actual unanimated drawing ancestor instead.
            // Exact installed native hierarchy verified in native34. Do not
            // infer its rendering ancestor from early type-cast availability.
            renderOwner=piece.Source.Find("BottomRight");
            if(renderOwner==null)throw new InvalidOperationException("Native AmmoWidget/BottomRight drawing owner missing");
        }
        piece.SourcePanel=renderOwner.GetComponent<UIPanel>();
        piece.OwnSourcePanel=piece.SourcePanel==null;
        if(piece.SourcePanel==null){
            piece.SourcePanel=renderOwner.gameObject.AddComponent(Il2CppType.Of<UIPanel>()).TryCast<UIPanel>();
            var original=_p5NativePanels.First(l=>l.Widget==piece.SourceWidgets[0]).Original;
            if(original!=null)piece.SourcePanel.depth=original.depth;
            piece.SourcePanel.clipping=UIDrawCall.Clipping.None;
        }
        piece.SourcePanelAlpha=piece.SourcePanel.alpha;piece.SourcePanel.alpha=0;
        LoggerInstance.Msg($"P5-UI-DRAW leased name={piece.Name} source={piece.Source.name} ancestor={renderOwner.name} widgets={piece.SourceWidgets.Length}");
        foreach(var widget in piece.SourceWidgets){widget.ParentHasChanged();widget.CreatePanel();widget.Invalidate(true);widget.MarkAsChanged();}
    }
    private void RestoreP5NativeWidgetPanel(UIWidget widget)
    {
        var lease=_p5NativePanels.FirstOrDefault(l=>l.Widget==widget);if(lease==null)return;
        if(widget!=null){widget.RemoveFromPanel();widget.panel=lease.Original;if(lease.Original!=null)lease.Original.AddWidget(widget);widget.Invalidate(true);widget.MarkAsChanged();}
        _p5NativePanels.Remove(lease);
    }
    private void RestoreP5NativePiece(P5NativeHudPiece piece)
    {
        if(piece==null)return;
        if(piece.Root!=null)piece.Root.SetActive(false);
        if(piece.SourcePanel!=null)piece.SourcePanel.alpha=piece.SourcePanelAlpha;
    }
    private void DestroyP5NativePiece(P5NativeHudPiece piece)
    {
        RestoreP5NativePiece(piece);
        if(piece?.SourcePanel!=null&&piece.OwnSourcePanel){piece.SourcePanel.enabled=false;UnityEngine.Object.Destroy(piece.SourcePanel);}
        if(piece?.SourceDrawOwner!=null){
            if(piece.Source!=null){piece.Source.SetParent(piece.SourceParent,false);piece.Source.SetSiblingIndex(piece.SourceSibling);}
            foreach(var widget in piece.SourceWidgets)if(widget!=null)widget.ParentHasChanged();
            UnityEngine.Object.Destroy(piece.SourceDrawOwner);piece.SourceDrawOwner=null;
        }
        if(piece?.SourceWidgets!=null)foreach(var w in piece.SourceWidgets)RestoreP5NativeWidgetPanel(w);
        if(piece?.Root!=null)UnityEngine.Object.Destroy(piece.Root);
    }
    private void PositionP5NativePiece(P5NativeHudPiece piece,Vector3 position,Quaternion rotation,float width,bool visible,bool useDuration=false,bool arrows=false,bool allowInactiveSource=false)
    {
        if(piece?.Root==null||piece.Source==null)return;
        if(piece.SourcePanel==null)BindP5NativeSourcePanel(piece);
        if(piece.SourcePanel.alpha!=0)piece.SourcePanel.alpha=0;
        // Mirror only items the player can see. Keep suppressing the native
        // source, then refresh immediately on the first visible frame.
        if(!visible || (!allowInactiveSource && !piece.Source.gameObject.activeInHierarchy)){
            if(piece.Root.activeSelf)piece.Root.SetActive(false);
            piece.NextMirror=0;
            return;
        }
        if(Time.unscaledTime>=piece.NextMirror){
            piece.NextMirror=Time.unscaledTime+.08f;
            // The native outer sprite can be the 40-unit heart alone.
            // Include the complete background of the horizontal track.
            // Never use the filled fraction as the measure of maximum health.
            if(piece.Name=="Condition" && piece.Bar!=null){
                float left=float.MaxValue,right=float.MinValue;
                foreach(var source in piece.SourceWidgets){
                    if(!source || source.TryCast<UISprite>() is not { } edge)continue;
                    if(edge!=piece.Bar.m_OuterBoxSprite && edge!=piece.Bar.m_FillSprite &&
                        !(edge.name=="Background" && edge.width>edge.height*2))continue;
                    var corners=edge.worldCorners;
                    var a0=piece.Source.InverseTransformPoint(corners[0]);
                    var a2=piece.Source.InverseTransformPoint(corners[2]);
                    left=Mathf.Min(left,Mathf.Min(a0.x,a2.x));
                    right=Mathf.Max(right,Mathf.Max(a0.x,a2.x));
                }
                if(float.IsFinite(right-left) && right>left){
                    piece.Width=right-left;
                    piece.BoundsCentre.x=(left+right)*.5f;
                }
            }
            if(arrows) {
                // Inactive cartridge slots remain in the native array when
                // the bow uses only its type sprite and reserve number.
                var lo=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
                var hi=-lo;
                foreach(var src in piece.SourceWidgets) {
                    if(!src || !src.isActiveAndEnabled || src.alpha<.01f ||
                       (!src.TryCast<UILabel>() && !src.TryCast<UISprite>()))continue;
                    var corners=src.worldCorners;
                    if(corners==null)continue;
                    for(int k=0;k<corners.Length;k++) {
                        var point=piece.Source.InverseTransformPoint(corners[k]);
                        lo=Vector3.Min(lo,point);hi=Vector3.Max(hi,point);
                    }
                }
                if(hi.x>lo.x+.01f && float.IsFinite(hi.x-lo.x)) {
                    piece.ArrowCentre=(hi+lo)*.5f;
                    piece.ArrowWidth=Mathf.Max(piece.Width*.55f,hi.x-lo.x);
                }
            }
            for(int i=1;i<piece.SourceTransforms.Length;i++){
                var a=piece.SourceTransforms[i];var b=piece.CloneTransforms[i];if(a==null||b==null)continue;
                b.localPosition=a.localPosition;b.localRotation=a.localRotation;b.localScale=a.localScale;b.gameObject.SetActive(a.gameObject.activeSelf);
            }
            for(int i=0;i<piece.SourceWidgets.Length;i++){
                var source=piece.SourceWidgets[i];var target=piece.Widgets[i];if(source==null||target==null)continue;
                target.enabled=source.enabled;target.color=source.color;target.width=source.width;target.height=source.height;
                var a=source.TryCast<UISprite>();var b=target.TryCast<UISprite>();
                if(a!=null&&b!=null){b.spriteName=a.spriteName;b.fillAmount=a.fillAmount;b.invert=a.invert;b.flip=a.flip;
                    if(piece==_p5NativeMouthProgressPiece && windingTreatment!=IntPtr.Zero &&
                       mealCallback==windingTreatment && mealPanel && mealPanel.m_Slider &&
                       mealPanel.m_Slider.foregroundWidget==source)
                        b.fillAmount=Mathf.Lerp(WrapShare,1f,a.fillAmount);
                    if(piece==iceProgress && piece.Name=="Harvest progress"){
                        b.type=a.type;b.fillDirection=a.fillDirection;b.drawRegion=a.drawRegion;
                        // The native partial whiteGlow sits above both ring sprites.
                        // It looks like a second progress edge in the stereo copy.
                        if(a.spriteName=="whiteGlow" && a.name=="Glow")b.enabled=false;
                    }
                    if(useDuration && a.spriteName=="progressbar_horizontal1")FitHandTrack(b,a,true);
                    if(useDuration && a.spriteName=="progressbar_horizontal2")FitHandTrack(b,a,false);
                }
                var label=source.TryCast<UILabel>();var copy=target.TryCast<UILabel>();if(label!=null&&copy!=null){
                    copy.text=arrows && arrowHudWidget && label==arrowHudWidget && int.TryParse(label.text,out _)
                        ? arrowHudText : label.text;
                    // Bench action text is much smaller than the original
                    // wheel. Enlarge only the mirrored label at refresh.
                    if(piece==iceProgress){
                        float enlargement=iceHandler==IntPtr.Zero?1.36f:1f;
                        int resolution=label.trueTypeFont?Mathf.Max(32,label.fontSize):label.fontSize;
                        if(resolution>0 && label.fontSize>0){
                            float factor=(float)resolution/label.fontSize;
                            copy.fontSize=resolution;
                            copy.width=Mathf.RoundToInt(label.width*factor);
                            copy.height=Mathf.RoundToInt(label.height*factor);
                            copy.transform.localScale=label.transform.localScale*(enlargement/factor);
                        }
                    }
                }
            }
        }
        float scale=width/(arrows && piece.ArrowWidth>.01f ? piece.ArrowWidth : useDuration && piece.DurationWidth>.01f ? piece.DurationWidth : piece.Width);
        piece.Root.transform.localScale=Vector3.one*scale;
        // Only the lit flare uses the burn gauge and count. The other
            // cartridge sprites are transparent but still have a layout width.
            var painted=arrows ? piece.ArrowCentre??piece.BoundsCentre : useDuration ? piece.DurationCentre??piece.BoundsCentre : piece.BoundsCentre;
            piece.Root.transform.SetPositionAndRotation(position-rotation*(painted*scale),rotation);
        if(!piece.Root.activeSelf)piece.Root.SetActive(true);

    }
    // The stamina dial is circular. Leave a full radius above the hand
    // readout line, plus room for the ammunition strip when present.
    private static Vector3 DialPosition(Vector3 position,Quaternion facing,Transform head,bool aboveAmmo)
    {
        float rise=HandGaugeWidth*.5f+(aboveAmmo ? .024f : .010f);
        float forward=Mathf.Clamp((position-head.position).magnitude-.23f,0f,.055f);
        return position+facing*new Vector3(0f,rise,-forward);
    }

    // A physical draw does not enter the flatscreen Aim animation.
    // Read the engine's value when active. Otherwise display a local estimate
    // using the equipped item's rate. Never write to stamina or accuracy.
    private int arrowHudSource,arrowHudOwner;
    private float arrowHudNext;
    private string arrowHudText;
    private UILabel arrowHudWidget;
    private void ReadQuiver(PhysicalHandGrabState primary, EquipItemPopup popup)
    {
        arrowHudWidget=null;
        if(!popup || !popup.m_LabelAmmoReserve || !primary.NativeEquippedItem?.m_BowItem)return;
        try{
            var bow=primary.NativeEquippedItem.m_BowItem;
            int id=bow.GetInstanceID(),owner=SafeInstanceId(_physicalBow.ArrowGear);
            if(arrowHudSource!=id || arrowHudOwner!=owner || Time.unscaledTime>=arrowHudNext){
                arrowHudNext=Time.unscaledTime+.20f;arrowHudSource=id;arrowHudOwner=owner;
#if !WINTERMUTE
                var type=bow.SelectedArrow;
                arrowHudText=type?bow.GetNumArrowsInInventory(type).ToString():null;
#else
                arrowHudText=bow.GetNumArrowsInInventory().ToString();
#endif
            }
            if(arrowHudText!=null)arrowHudWidget=popup.m_LabelAmmoReserve;
        }catch{arrowHudText=null;arrowHudWidget=null;}
    }
    private float aimReserve=1f,aimSampleTime;
    private int aimSource;
    private float PhysicalReserve(GearItem gear, bool drawing)
    {
        var bow=gear.m_BowItem;
        var gun=gear.m_GunItem;
        float max=bow?bow.GetCurrentStaminaPercent():gun.GetCurrentStaminaPercent();
        max=Mathf.Clamp01(max);
        float now=Time.time;
        int id=gear.GetInstanceID();
        float dt=now-aimSampleTime;
        aimSampleTime=now;
        if(aimSource!=id || dt<0 || dt>.5f){aimSource=id;aimReserve=max;dt=0;}
        var player=GameManager.GetPlayerManagerComponent();
        if(player && player.IsStaminaAiming())
            aimReserve=max;
        else{
            float down=bow?bow.m_SwayIncreasePerSecond:gun.m_SwayIncreasePerSecond;
            float up=bow?bow.m_SwayDecreasePerSecond:gun.m_SwayDecreasePerSecond;
            aimReserve=Mathf.Clamp(aimReserve+(drawing?-down:up)*dt,0f,max);
        }
        return aimReserve;
    }
    private void PaintDrawReserve(Panel_HUD native,float reserve)
    {
        var piece=_p5NativeAimPiece;
        if(piece?.Root==null || !piece.Root.activeSelf)return;
        for(int i=0;i<piece.SourceWidgets.Length;i++){
            var orig=piece.SourceWidgets[i];
            var dest=piece.Widgets[i];
            if(!orig || !dest)continue;
            bool fill=orig==native.m_Sprite_AimingStaminaBar;
            bool show=fill || orig==native.m_AimingStaminaBar ||
                orig==native.m_Sprite_AimingStaminaBarBackground || orig==native.m_Sprite_AimingStaminaBarCenter;
            if(!show){dest.enabled=false;continue;}
            if(!dest.gameObject.activeSelf)dest.gameObject.SetActive(true);
            if(!dest.enabled)dest.enabled=true;
            if(dest.alpha!=1f)dest.alpha=1f;
            if(fill && dest.TryCast<UISprite>() is { } ring)ring.fillAmount=reserve;
        }
    }

    private static bool GaugeVisible(UIWidget bar) =>
        bar && bar.enabled && bar.gameObject.activeInHierarchy && bar.alpha>.001f;

    private void PositionSprint(P5NativeHudPiece piece,Panel_HUD native,Transform head,bool gameplay,bool rightBusy)
    {
        bool right=_rightControllerTracked;
        var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
        bool show=vrPrefs.HandStamina && gameplay && _sessionFocused && !HandRadialOwnsOverlay
            && anchor && (right?_rightControllerTracked:_leftControllerTracked) && GaugeVisible(native.m_SprintBar);
        if(!show){
            PositionP5NativePiece(piece,Vector3.zero,Quaternion.identity,HandGaugeWidth,false);
            return;
        }
        var position=HandReadout(head,anchor,right);
        var facing=Quaternion.LookRotation(position-head.position,Vector3.up);
        piece.DisplayPanel.alpha=1f;
        if(right && rightBusy)position+=facing*Vector3.right*(HandGaugeWidth+.02f);
        PositionP5NativePiece(piece,DialPosition(position,facing,head,false),facing,HandGaugeWidth,true);
    }

    private void BindP5NativeHudPieces(Panel_HUD native)
    {
        // Source rendering is leased at a genuine nearest-ancestor panel.
        // Native widget enabled state, transforms and all gameplay owners survive.
        var size=new[]{native.m_SmallSizeGroup,native.m_RegularSizeGroup,native.m_LargeSizeGroup}.FirstOrDefault(t=>t!=null&&t.gameObject.activeInHierarchy);
        _p5BoundHudSizeGroup=size;
        var bars=native.GetComponentsInChildren<StatusBar>(true).Where(b=>b.m_IsOnHUD&&b.m_HierarchyRoot!=null&&(size==null||b.transform.IsChildOf(size)))
            .GroupBy(b=>b.m_StatusBarType).Select(g=>g.First()).ToArray();
        int index=0;
        foreach(var bar in bars){
            bool condition=bar.m_StatusBarType.ToString()=="Condition";
            var offset=condition?new Vector2(WristStatusLayout.HealthX,WristStatusLayout.Bottom)
                :new Vector2(WristStatusLayout.NeedsX+(index%2==0?-.5f:.5f)*WristStatusLayout.Pitch,WristStatusLayout.Top-index/2*WristStatusLayout.Pitch);
            // Native Condition is a horizontal health bar; the four needs use
            // circular fills. Fit the actual fill instead of a differently sized
            // outer icon, preserving the original authored child proportions.
            var piece=BindP5NativePiece(bar.m_StatusBarType.ToString(),bar.m_HierarchyRoot.transform,offset,condition?WristStatusLayout.HealthBox:WristStatusLayout.CircleBox,bar,
                new UIWidget[]{condition?(bar.m_OuterBoxSprite??bar.m_FillSprite):(bar.m_FillSprite??bar.m_OuterBoxSprite)});
            if(piece!=null){_p5NativeWristPieces.Add(piece);if(!condition)index++;}
        }
        var shelter=native.m_Sprite_Sheltered;
        if(shelter!=null && !_p5NativeWristPieces.Any(piece=>shelter.transform.IsChildOf(piece.Source)))
            _wristShelter=BindP5NativePiece("Wind shelter",shelter.transform,Vector2.zero,WristStatusLayout.WindBox);
        CacheConsumeCancel(native.m_ClickHoldCancelButton?.transform);
        CacheConsumeCancel(native.m_InteractionCancelUI?.transform);
        CacheConsumeCancel(native.m_GenericCancelPrompt?.transform);
        CacheConsumeCancel(native.m_GenericCancelButtonPrompt?.transform);
        BindWarning(0,native.m_ScentIndicator?.m_ScentIndicatorRoot,"Scent");
        // Use the game's own thresholds and suppression rules even after the
        // change notification would have expired while the hand was lowered.
        if (worldWarnings[0] != null && native.m_ScentIndicator is { } scent && !scent.m_AlwaysShowWhenAboveZero)
        {
            restoreTimedScent = true;
            scent.m_AlwaysShowWhenAboveZero = true;
        }
        BindWarning(1,native.m_Sprite_Encumbered,"Overload");
        BindWarning(2,native.m_ThinIceWidget,"ThinIce");
        try{_p5BuffPiece=BindP5NativePiece("Benefit",native.m_BuffNotificationPanel?.transform,Vector2.zero,.48f,null,
            new UIWidget[]{native.m_BuffHeaderLabel,native.m_BuffNameLabel,native.m_BuffSprite});}
        catch(Exception ex){LoggerInstance.Warning("P5 benefit HUD kept native: "+ex.Message);}
        var sprint=BindP5NativePiece("Sprint",native.m_SprintBar?.transform,new Vector2(0,WristStatusLayout.SprintY),.075f,null,new UIWidget[]{native.m_Sprite_SprintBarBackground});
        if(sprint!=null)_p5NativeWristPieces.Add(sprint);
        var ammo=native.m_EquipItemPopup;
        if (ammo!=null)
        {
            foreach (var hint in new Component[]{ammo.m_ButtonPromptFire, ammo.m_ButtonPromptAltFire,
                ammo.m_ButtonPromptScrollWheel, ammo.m_ButtonPromptLeft, ammo.m_ButtonPromptRight,
                ammo.m_ButtonPromptHolster, ammo.m_ButtonPromptReload})
            {
                if (hint==null) continue;
                foreach (var widget in hint.GetComponentsInChildren<UIWidget>(true))
                    if (widget!=null && !_icePreviewHints.Contains(widget)) _icePreviewHints.Add(widget);
            }
        }
        if(ammo?.m_AmmoWidget!=null){
            var bounds=new List<UIWidget>();if(ammo.m_ListAmmoSprites!=null)foreach(var sprite in ammo.m_ListAmmoSprites)if(sprite!=null)bounds.Add(sprite);
            if(ammo.m_LabelAmmoReserve!=null)bounds.Add(ammo.m_LabelAmmoReserve);
            _p5NativeAmmoPiece=BindP5NativePiece("Ammunition",ammo.m_AmmoWidget.transform,Vector2.zero,.12f,null,bounds.ToArray());
        }
        _p5NativeAimPiece=BindP5NativePiece("Aim stamina",native.m_AimingStaminaBar?.transform,Vector2.zero,.10f,null,new UIWidget[]{native.m_Sprite_AimingStaminaBarBackground});
        if(ammo!=null)foreach(var prompt in new Component[]{ammo.m_ButtonPromptFire,ammo.m_ButtonPromptAltFire,ammo.m_ButtonPromptReload,ammo.m_ButtonPromptHolster,ammo.m_ButtonPromptLeft,ammo.m_ButtonPromptRight,ammo.m_ButtonPromptScrollWheel}){
            if(prompt==null)continue;
            var widgets=prompt.GetComponentsInChildren<UIWidget>(true).ToArray();
            if(widgets.Length>0)_p5NativeWeaponPromptPieces.Add(new P5NativeHudPiece{Name="Flat-only weapon prompt",Source=prompt.transform,SourceWidgets=widgets});
        }
        if(native.m_Widget_GearMessage!=null)_p5NativeGearNoticePiece=new P5NativeHudPiece{
            Name="Native Gear notifications",Source=native.m_Widget_GearMessage.transform,
            SourceWidgets=native.m_Widget_GearMessage.GetComponentsInChildren<UIWidget>(true).ToArray()};
        foreach(var label in new[]{native.m_Label_Message,native.m_Label_MessageBottom})if(label!=null)
            _p5NativeMessageSources.Add(new P5NativeHudPiece{Name="Original native message rendering",Source=label.transform,SourceWidgets=new UIWidget[]{label}});
        _p5NativeWristAnchor=new GameObject("TLDVR-Original-HUD-Wrist-Anchor");
        _p5NativeWristAnchor.hideFlags=HideFlags.HideAndDontSave;UnityEngine.Object.DontDestroyOnLoad(_p5NativeWristAnchor);
    }
    private void UpdateP5SpatialHud()
    {
        if(_p5SpatialHudFault)return;
        try {
            var native=InterfaceManager.GetPanel<Panel_HUD>();var head=_xrWorldCamera?.transform;
            if(native==null||head==null||_hudPanel==null){if(_p5SpatialNativeHud!=null)ClearP5SpatialHud();return;}
            var activeSize=native.m_SmallSizeGroup;
            if(!activeSize || !activeSize.gameObject.activeInHierarchy)activeSize=native.m_RegularSizeGroup;
            if(!activeSize || !activeSize.gameObject.activeInHierarchy)activeSize=native.m_LargeSizeGroup;
            if(activeSize && !activeSize.gameObject.activeInHierarchy)activeSize=null;
            if(native!=_p5SpatialNativeHud||activeSize!=_p5BoundHudSizeGroup||_p5NativeWristPieces.Count<4){
                // Loading can expose the HUD object before its selected size is
                // active. Never bind the first inactive variant as a fallback.
                if(activeSize==null||Time.unscaledTime<_p5NextHudBindingTry)return;
                _p5NextHudBindingTry=Time.unscaledTime+.5f;
                var notices=_p5Notices.ToArray();
                ClearP5SpatialHud();_p5SpatialNativeHud=native;_p5Notices.AddRange(notices);BindP5NativeHudPieces(native);
            }
            bool mouthProgress=HasP5SpatialMouthProgress();
            bool modal=_menuWasOpen||_inspectModeActive||IsGameObjectActive(_menuQuad)||_calibrationHand!=null;
            bool gameplay=_sessionStarted&&(mouthProgress||(!modal&&GameManager.GetPlayerManagerComponent()?.GetControlMode()==PlayerControlMode.Normal));
            // The HUD remains spatial throughout stock control locks and the
            // picker. Interaction, ammo and unrelated menu gates stay separate.
            bool spatial=_sessionStarted;
#if !WINTERMUTE
            UpdateFurnishPrompt(native,head,spatial,modal);
#endif
            var placer=spatial ? GameManager.GetPlayerManagerComponent() : null;
#if !WINTERMUTE
            UpdateIcePreviewHints(HandRadialOwnsOverlay || (placer!=null && IsNativeSurvivalPlacement(placer) && (placementByHand || placer.m_ObjectToPlaceIceFishingHole!=null)));
#else
            UpdateIcePreviewHints(HandRadialOwnsOverlay || (placer!=null && IsNativeSurvivalPlacement(placer) && placementByHand));
#endif
            bool showWrist=spatial && !HandRadialOwnsOverlay && (!modal || HasEncounterControl || _choiceShown);
            UpdateStruggleDisplay(native, head, modal);
            PlacePackMeter(native,head,gameplay);
            UpdateP5MouthProgressHud(head,mouthProgress);
            UpdateP5LanternFuelHud(native,head,gameplay);
            var left=_motionHandVisuals.FirstOrDefault(v=>!v.Right&&v.HandObject?.activeInHierarchy==true);
            bool wristGeometry=BindP5WristHudGeometry(left)&&_p5NativeWristPieces.Count>0;
            bool wristVisible=false;
            P5NativeHudPiece sprintPiece=null;
            bool wristCalibration=_p5WristCalibrationActive&&!_menuWasOpen&&!_inspectModeActive&&!IsGameObjectActive(_menuQuad);
            var shelter=native.m_Sprite_Sheltered;
            bool windOn=_wristShelter!=null && shelter && shelter.enabled && shelter.gameObject.activeInHierarchy && shelter.alpha>.001f;
            if(!wristGeometry || (!showWrist&&!wristCalibration))_wristOpacity=0;
            if((showWrist||wristCalibration)&&wristGeometry){
                var hand=left.HandObject.transform;var dorsal=hand.TransformDirection(_p5WristHudDorsal).normalized;
                var along=hand.TransformDirection(_p5WristHudAlong).normalized;var position=hand.TransformPoint(_p5WristHudLocal);
                // The calibrated cluster stays centred as individual icons fade.
                var rotation=Quaternion.LookRotation(-dorsal,along)
                    *Quaternion.AngleAxis(75f,Vector3.forward);
                ApplyP5WristDisplayCalibration(ref position,ref rotation);
                var sight=(position-head.position).normalized;
                _wristOpacity=wristCalibration?1f:WristStatusLayout.Opacity(_wristOpacity,
                    Vector3.Dot(dorsal,-sight),Vector3.Dot(head.forward,sight),Time.unscaledDeltaTime);
                wristVisible=_wristOpacity>.001f;
                _p5NativeWristAnchor.transform.SetPositionAndRotation(position,rotation);
                foreach(var p in _p5NativeWristPieces){
                    if(p.Name=="Sprint" && vrPrefs.HandStamina){sprintPiece=p;continue;}
                    float width=p.Name=="Sprint"?.075f:p.Name=="Condition"?WristStatusLayout.HealthBox:WristStatusLayout.CircleBox;
                    if(p.DisplayPanel.alpha!=_wristOpacity)p.DisplayPanel.alpha=_wristOpacity;
                    PositionP5NativePiece(p,position+rotation*new Vector3(p.Offset.x,p.Offset.y,0),rotation,width,wristVisible&&p.Name!="Sprint");
                }
                _p5NativeSurvivalBorrowed=true;
            }else if(spatial&&_p5NativeWristPieces.Count>0){
                // Losing the wrist anchor hides its spatial copies. Keep the native draw
                // panels leased so the original flat display cannot reappear in XR.
                foreach(var piece in _p5NativeWristPieces){
                    if(piece.Name=="Sprint" && vrPrefs.HandStamina){sprintPiece=piece;continue;}
                    if(piece.Root?.activeSelf==true)piece.Root.SetActive(false);
                    if(piece.SourcePanel==null)BindP5NativeSourcePanel(piece);
                    if(piece.SourcePanel.alpha!=0)piece.SourcePanel.alpha=0;
                }
                _p5NativeSurvivalBorrowed=true;
            }else if(_p5NativeSurvivalBorrowed){foreach(var p in _p5NativeWristPieces)RestoreP5NativePiece(p);_p5NativeSurvivalBorrowed=false;}
            _p5NativeWristAnchor.SetActive(wristVisible);
            bool wristReadable=wristVisible && _leftControllerTracked && _sessionFocused && !modal && !viewOnly;
            ShowWristTime(wristReadable);
            PaintWristOnCuff(wristReadable);
            if(_wristShelter!=null){
                var mount=_p5NativeWristAnchor.transform;
                var spot=mount.position+mount.rotation*new Vector3(WristStatusLayout.WindX,WristStatusLayout.WindY,0);
                if(_wristShelter.DisplayPanel.alpha!=_wristOpacity)_wristShelter.DisplayPanel.alpha=_wristOpacity;
                PositionP5NativePiece(_wristShelter,spot,mount.rotation,WristStatusLayout.WindBox,wristVisible&&windOn);
            }

            // Bow also uses this genuine native ammunition widget. Keeping its
            // original flat popup while spatializing firearms left arrow count
            // floating in the centre of the real Bow regression58 stereo view.
            bool AmmoHand(PhysicalHandGrabState h)=>h?.NativeVisualBound==true
                &&(IsP5SupportedGunHand(h)||IsBowGear(h.NativeEquippedItem)||h.NativeEquippedItem?.m_FlareItem!=null);
            var primary=AmmoHand(_rightPhysicalGrab)?_rightPhysicalGrab:AmmoHand(_leftPhysicalGrab)?_leftPhysicalGrab:null;
            bool ammoVisible=gameplay&&primary?.NativeVisualBound==true&&_p5NativeAmmoPiece!=null;
            bool showAim=false, physicalAim=false;
            float reserve=1f;
            if(vrPrefs.HandStamina && ammoVisible && _sessionFocused && !HandRadialOwnsOverlay
               && (primary.Right?_rightControllerTracked:_leftControllerTracked)){
                var gear=primary.NativeEquippedItem;
                bool isBow=IsBowGear(gear);
                bool rifle=gear?.m_GunItem?.m_GunType==GunType.Rifle;
                if((isBow && gear.m_BowItem) || rifle){
                    physicalAim=isBow ? _physicalBow.BowGear==gear && _physicalBow.Nocked && _physicalBow.DrawFraction>.03f
                                       : IsP5FrontRifleSupport(primary.Right?_leftPhysicalGrab:_rightPhysicalGrab);
                    reserve=PhysicalReserve(gear,physicalAim);
                    showAim=physicalAim || GaugeVisible(native.m_AimingStaminaBar);
                }
            }
            if(sprintPiece!=null)PositionSprint(sprintPiece,native,head,gameplay && !wristReadable,ammoVisible && primary.Right);
            if(_p5NativeAimPiece!=null){
                if(_p5NativeAimPiece.SourcePanel==null)BindP5NativeSourcePanel(_p5NativeAimPiece);
                if(_p5NativeAimPiece.SourcePanel!=null)_p5NativeAimPiece.SourcePanel.alpha=0;
                if(!showAim && _p5NativeAimPiece.Root!=null)_p5NativeAimPiece.Root.SetActive(false);
            }
            if(ammoVisible){
                var anchor=primary.Right?_rightControllerAnchor:_leftControllerAnchor;
                var position=HandReadout(head,anchor,primary.Right);
            var upright=Quaternion.LookRotation(position-head.position,Vector3.up);
            var ammo=native.m_EquipItemPopup;
                bool duration=primary.NativeEquippedItem?.m_FlareItem!=null &&
                    ammo?.m_ObjectDuration!=null && ammo.m_ObjectDuration.gameObject.activeInHierarchy;
                if(duration && !_p5NativeAmmoPiece.DurationCentre.HasValue && ammo.m_SpriteFillDuration!=null){
                    // The corners describe the complete widget, independent of fuel left.
                    var corners=ammo.m_SpriteFillDuration.worldCorners;
                    var root=_p5NativeAmmoPiece.Source;
                    var mid=root.InverseTransformPoint((corners[0]+corners[2])*.5f);
                    if(float.IsFinite(mid.x+mid.y+mid.z)){
                        _p5NativeAmmoPiece.DurationCentre=mid;
                        _p5NativeAmmoPiece.DurationWidth=Mathf.Abs(root.InverseTransformPoint(corners[2]).x-root.InverseTransformPoint(corners[0]).x);
                    }
                }
                // The six revolver rounds use slots 5-10, shifted toward
                // the reserve. Centre only visible ammunition, also when mirrored.

                if(IsBowGear(primary.NativeEquippedItem))ReadQuiver(primary,ammo);
                PositionP5NativePiece(_p5NativeAmmoPiece,position,upright,HandGaugeWidth,true,duration,IsBowGear(primary.NativeEquippedItem));
            if(_p5NativeAimPiece!=null){
                PositionP5NativePiece(_p5NativeAimPiece,DialPosition(position,upright,head,true),upright,HandGaugeWidth,showAim,allowInactiveSource:physicalAim);
                if(physicalAim)PaintDrawReserve(native,reserve);
            }
            _p5NativeAmmoBorrowed=true;
            }else if(_p5NativeAmmoBorrowed||_p5NativeAmmoPiece!=null){
                if(_p5NativeAmmoPiece.Root!=null)_p5NativeAmmoPiece.Root.SetActive(false);
                if(_p5NativeAimPiece?.Root!=null)_p5NativeAimPiece.Root.SetActive(false);
                // Keep the source draw lease across native equip/unequip fading.
                // Only ClearP5SpatialHud restores original owners on teardown.
                if(_p5NativeAmmoPiece.SourcePanel==null)BindP5NativeSourcePanel(_p5NativeAmmoPiece);
                if(_p5NativeAmmoPiece.SourcePanel!=null)_p5NativeAmmoPiece.SourcePanel.alpha=0;
                if(_p5NativeAimPiece?.SourcePanel!=null)_p5NativeAimPiece.SourcePanel.alpha=0;
            }
            // Ask native UI owners to reveal their authored elements; no gameplay
            // value, ammunition count, material, icon or fill is manufactured.
            // A newly raised hand should never wait for the ammo refresh tick.
            if(!wristVisible)_nextWristReveal=0;
            else if(Time.unscaledTime>=_nextWristReveal){
                _nextWristReveal=Time.unscaledTime+.7f;
                foreach(var p in _p5NativeWristPieces)p.Bar?.ForceShowForSeconds(.1f,1f,.2f);
            }
            if(Time.unscaledTime>=_p5NativeShowAt){
                _p5NativeShowAt=Time.unscaledTime+.7f;
                if(ammoVisible)native.m_EquipItemPopup.ShowAmmoForTime(1f);
            }
            LeaseP5HudWidget(native.m_Sprite_Crosshair,ammoVisible||mouthProgress||anchoredFire||firePage);
            // Native52 proves LEGACY/Label_Calories still draws (+500/+250)
            // during real food/drink despite the original wrist Hunger graphic.
            // Suppress only this obsolete flat presentation; the unit is a native inline sprite-name string.
            LeaseP5HudWidget(native.m_Label_Calories,gameplay&&wristGeometry&&_p5NativeSurvivalBorrowed);
            // Exact installed Panel_HUD sprite: presentation only, native crouch
            // state/input and locomotion remain untouched.
            LeaseP5HudWidget(native.m_Sprite_Crouching,gameplay);
        LeaseP5HudWidget(native.m_SprainWarningWidget,spatial);
        PositionWarnings(head,spatial,wristVisible);
        foreach(var widget in _consumeCancelSources)LeaseP5HudWidget(widget,MealProgressActive || SuppressMealLegend || IceOwnsDisplay);
        if(_p5BuffPiece!=null && spatial && native.m_BuffNotificationPanel!=null && native.m_BuffNotificationPanel.activeInHierarchy){
            UpdateP5NoticeBodyFrame(head);
            PositionP5NativePiece(_p5BuffPiece,_p5NoticeBodyOrigin+_p5NoticeBodyRotation*new Vector3(0,_encounterAttached && _fallWolf ? .402f : .29f,1.5f),_p5NoticeBodyRotation,.49f,true);
        }else if(_p5BuffPiece?.Root!=null){_p5BuffPiece.Root.SetActive(false);RestoreP5NativePiece(_p5BuffPiece);}
            // Flat mouse/R/H prompts describe controls replaced by physical VR
            // gestures. Hide only their render panels, retaining native owners and
            // restoring the authored interface outside the supported gun context.
            foreach(var prompt in _p5NativeWeaponPromptPieces){
                if(_sessionStarted && prompt.Source){if(prompt.SourcePanel==null)BindP5NativeSourcePanel(prompt);if(prompt.SourcePanel)prompt.SourcePanel.alpha=0;}
                else RestoreP5NativePiece(prompt);
            }
            UpdateP5Notices(head,showWrist);
            UpdateTrialHeightNotice(head, gameplay);
            if(_p5NativeGearNoticePiece!=null){
                if(_p5GearNoticeHookInstalled&&spatial&&_p5NoticeLabels.Count>0){
                    if(_p5NativeGearNoticePiece.SourcePanel==null)BindP5NativeSourcePanel(_p5NativeGearNoticePiece);
                    _p5NativeGearNoticePiece.SourcePanel.alpha=0;
                }else RestoreP5NativePiece(_p5NativeGearNoticePiece);
            }
            // Actual native59: Region carries the 440pt location title while
            // Location carries its 240pt sublabel. Field names do not describe
            // typography. Retain native font-size hierarchy and centre the pair
            // using visible glyph heights, without changing native text/fonts.
            var region=native.m_TMP_Region;var location=native.m_TMP_Location;
            bool hasRegion=region?.transform!=null&&region.transform.gameObject.activeInHierarchy&&!string.IsNullOrWhiteSpace(region.text);
            bool hasLocation=location?.transform!=null&&location.transform.gameObject.activeInHierarchy&&!string.IsNullOrWhiteSpace(location.text);
            float largest=Mathf.Max(hasRegion?region.fontSize:0,hasLocation?location.fontSize:0);
            float regionHeight=largest>0&&hasRegion?.073f*region.fontSize/largest:0;
            float locationHeight=largest>0&&hasLocation?.073f*location.fontSize/largest:0;
            // Keep the native wheel heading readable during a location reveal.
            float pairCentre=HandRadialOwnsOverlay ? .91f : .67f;
            const float gap=.018f;
            float regionY=pairCentre+(hasLocation?(locationHeight+gap)*.5f:0);
            float locationY=pairCentre-(hasRegion?(regionHeight+gap)*.5f:0);
            PositionP5NativeNotice(region?.transform,head,new Vector3(0,regionY,1.5f),spatial,regionHeight,true);
            PositionP5NativeNotice(location?.transform,head,new Vector3(0,locationY,1.5f),spatial,locationHeight,true);
            PositionP5NativeNotice(native.m_NewLocationDiscovered?.transform,head,
    new Vector3(0,hasRegion?regionY+regionHeight*.5f+.048f:locationY+locationHeight*.5f+.048f,1.5f),spatial,.025f,true);
PositionP5NativeNotice(native.m_PlayerDamageEventsGrid?.transform,head,new Vector3(NoticeEdge*1.38f,-.34f,1.38f),spatial,nativeStep:native.m_PlayerDamageEventsGrid?.cellHeight??0f);
            RefreshEncounterOverlay();
        }catch(Exception e){ClearP5SpatialHud();_p5SpatialHudFault=true;LoggerInstance.Warning($"P5-SPATIAL-HUD fail-open; native widgets restored: {e.GetType().Name}:{e.Message}");}
    }
    private void UpdateStruggleDisplay(Panel_HUD hud, Transform head, bool modal)
    {
        if (_struggleDisplayFault) return;
        try
        {
            if (modal || !_sessionStarted || hud.m_StruggleWidget?.activeInHierarchy != true ||
                GameManager.GetPlayerStruggleComponent()?.InStruggle() != true)
            {
                if (_struggleDisplayPlaced)
                {
                    LeaveEncounterHints();
                    RestoreP5NativePiece(_struggleBarDisplay);
                    RestoreP5NativePiece(_struggleCaptionDisplay);
                    _struggleDisplayPlaced = false;
                }
                return;
            }

            var bar = hud.m_StruggleBar;
            var caption = hud.m_Label_StruggleCaption;
            if (bar == null || caption == null) return;
            // UpdateWolf draws first, then accepts input. Refresh the same
            // stock fill from its current value before the stereo draw.
            var owner=GameManager.GetPlayerStruggleComponent();
            if(owner!=null && owner.InStruggleWIthWolf() && _encounterAttached && !_choiceShown)
                hud.SetStruggleBarFillAmount(owner.m_TapBarNormalized);
            _struggleBarDisplay ??= BindP5NativePiece("Struggle-Progress", bar.transform.parent,
                Vector2.zero, .30f, boundsWidgets: new UIWidget[] { bar });
            _struggleCaptionDisplay ??= BindP5NativePiece("Struggle-Caption", caption.transform,
                Vector2.zero, .20f);
            if (_struggleBarDisplay == null || _struggleCaptionDisplay == null)
                throw new InvalidOperationException("Native struggle display geometry unavailable");

            // Follow only the game's moving tracking origin. The user can look
            // away or lean without dragging a caption across the animal's face.
            if (!_struggleDisplayPlaced)
            {
                var baseHeading = (_encounterFacing?Quaternion.Euler(0,_fallYaw,0):_p0LateWorldBaseRotation) * Vector3.forward;
                _struggleDisplayRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(baseHeading, Vector3.up).normalized, Vector3.up);
                _struggleDisplayPlaced = true;
            }
            var rotation = _struggleDisplayRotation;
            // The bound sleeve repeatedly crosses the lower centre during a wolf
        // struggle. Reserve the area above it for all three native rows.
        // Leave the tracked hands in front and keep the heading fixed.
        float height = _encounterAttached && _fallWolf ? .092f : -.32f;
        var centre = _p0LateWorldBasePosition + rotation * new Vector3(0f, height, .91f);
            SyncEncounterHints(hud,centre,rotation);
            PositionP5NativePiece(_struggleBarDisplay, centre, rotation, .435f, true);
            // Preserve the glyph aspect ratio as localization changes the native label width.
            float captionWidth = Mathf.Min(.38f, _struggleCaptionDisplay.Width * .00255f);
            PositionP5NativePiece(_struggleCaptionDisplay, centre + rotation * Vector3.up * .061f,
                rotation, captionWidth, true);
        }
        catch (Exception error)
        {
            _struggleDisplayFault = true;
            LeaveEncounterHints();
            DestroyP5NativePiece(_struggleCaptionDisplay);
            DestroyP5NativePiece(_struggleBarDisplay);
            _struggleCaptionDisplay = null;
            _struggleBarDisplay = null;
            LoggerInstance.Warning("Struggle display restored to native HUD. " + error.Message);
        }
    }

    private const float NoticeEdge=.495f, NoticeTop=.30f;
    // Use painted bounds rather than unequal native pivots at different depths.
    private static void FlushNoticeEdge(Transform root,UIWidget[] widgets,Vector3 edge,Quaternion facing,bool alignTop=false)
    {
        if(!root || widgets==null)return;
        var right=facing*Vector3.right;
        float max=float.NegativeInfinity, top=max;
        var up=facing*Vector3.up;
        foreach(var w in widgets) {
            if(!w || !w.isActiveAndEnabled || !w.gameObject.activeInHierarchy || w.alpha<.01f)continue;
            var corners=w.worldCorners;
            if(corners==null || corners.Length!=4)continue;
            for(int i=0;i<4;i++){var delta=corners[i]-edge;max=Mathf.Max(max,Vector3.Dot(delta,right));if(alignTop)top=Mathf.Max(top,Vector3.Dot(delta,up));}
        }
        if(float.IsFinite(max) && Mathf.Abs(max)<.5f)root.position-=right*max;
        if(alignTop && float.IsFinite(top) && Mathf.Abs(top)<.5f)root.position-=up*top;
    }

    private static void RestoreNoticeTransform(P5HudTransformLease lease)
    {
        if (lease.Transform)
        {
            if (lease.WorldRoot && lease.OriginalParent)
            {
                lease.Transform.SetParent(lease.OriginalParent,false);
                lease.Transform.SetSiblingIndex(lease.OriginalSibling);
            }
            lease.Transform.localPosition=lease.Position;
            lease.Transform.localRotation=lease.Rotation;
            lease.Transform.localScale=lease.Scale;
        }
        if (lease.WorldRoot) UnityEngine.Object.Destroy(lease.WorldRoot);
        lease.WorldRoot=null;
        lease.GlyphBounds=null;
        lease.GlyphText=null;
    }

    private void PositionP5NativeNotice(Transform transform,Transform head,Vector3 offset,bool gameplay,float glyphHeight=0f,bool compoundLocation=false,float nativeStep=0f)
    {
        if(transform==null)return;
        P5HudTransformLease lease=null;
        foreach(var entry in _p5NoticeTransforms)if(entry.Transform==transform){lease=entry;break;}
        if(!gameplay){
            if(!compoundLocation){
                for(int i=0;i<_damageSlots.Count;i++)RestoreDamageRow(i);
                _damageSlots.Clear();_damageSizeLabel=null;
            }
            if(lease!=null){RestoreNoticeTransform(lease);_p5NoticeTransforms.Remove(lease);}
            return;
        }
        if(lease==null){
            lease=new P5HudTransformLease{Transform=transform,Position=transform.localPosition,Rotation=transform.localRotation,Scale=transform.localScale,
                OriginalParent=transform.parent,OriginalSibling=transform.GetSiblingIndex(),
                Renderer=transform.GetComponent<Renderer>(),Reveal=transform.GetComponent<LocationRevealText>(),
Caption=compoundLocation&&!transform.GetComponent<Renderer>()?transform.GetComponentInChildren<UILabel>(true):null};
            _p5NoticeTransforms.Add(lease);
        }
        // Native64 proves the original fader reaches AlphaCutoff0 while the
        // independently owned overlay remains at1 (invisible in both eyes).
        // Follow only the actual native reveal value; never synthesize timing,
        // text, brightness or visibility, or overwrite overlay depth policy.
        var authored=lease.Reveal?.m_FontMaterial;var overlay=lease.Renderer?.sharedMaterial;
        if(authored!=null&&overlay!=null&&authored!=overlay
            &&overlay.name.StartsWith("TLDVR-Overlay-",StringComparison.Ordinal)
            &&authored.HasProperty("_AlphaCutoff")&&overlay.HasProperty("_AlphaCutoff"))
            overlay.SetFloat("_AlphaCutoff",authored.GetFloat("_AlphaCutoff"));
        bool active=transform.gameObject.activeInHierarchy;
        if (compoundLocation && lease.Reveal && lease.Renderer)
        {
            // The original Panel_HUD is under the XR camera. The HMD pose is
            // updated again in onBeforeRender, after our world-space placement.
            // A direct TMP renderer inherited that late head delta a second
            // time. Keep the actual native reveal (and all its glyphs) on a
            // stationary world parent for its native fade lifetime.
            if (!active || !lease.Reveal.FadeActive() ||
                (lease.OriginalParent && !lease.OriginalParent.gameObject.activeInHierarchy))
            {
                if (lease.WorldRoot) RestoreNoticeTransform(lease);
                return;
            }
            if (!lease.WorldRoot)
            {
                var root = new GameObject("TLDVR-LocationRevealWorld");
                root.layer=VrUiLayer;
                UnityEngine.Object.DontDestroyOnLoad(root);
                lease.WorldRoot=root;
                transform.SetParent(root.transform,true);
                ForceRendererOnTop(lease.Renderer);
            }
        }
        if(!active)return;
        UpdateP5NoticeBodyFrame(head);
        var facing=_p5NoticeBodyRotation;
        var target=_p5NoticeBodyOrigin+facing*offset;
        transform.position=target;
        // A reflected NGUI ancestor changes the visual axes without changing
        // Transform.rotation. Solve the actual right and up in parent space.
        // Never derive the orientation or the origin from the newest message.
        var parent=transform.parent;
        if(parent){
            var x=parent.InverseTransformVector(facing*Vector3.right).normalized;
            var y=parent.InverseTransformVector(facing*Vector3.up).normalized;
            if(x.sqrMagnitude<.5f||y.sqrMagnitude<.5f)return;
            transform.localRotation=Quaternion.LookRotation(Vector3.Cross(x,y),y);
        }else transform.rotation=facing;
        transform.localScale=new Vector3(Mathf.Abs(lease.Scale.x),Mathf.Abs(lease.Scale.y),Mathf.Abs(lease.Scale.z));
        if(!compoundLocation){
            // Preserve each native entry, its icon, lifespan and alpha. Pin its
            // pivot independently so a new or expired row never moves a sibling.
            for(int i=0;i<_damageSlots.Count;i++){
                var row=_damageSlots[i]?.Transform;
                if(!row||row.parent!=transform||!row.gameObject.activeSelf)RestoreDamageRow(i);
            }
            if(!_damageSizeLabel || !_damageSizeLabel.gameObject.activeInHierarchy ||
                !_damageSizeLabel.transform.IsChildOf(transform))
                _damageSizeLabel=transform.childCount>0?transform.GetComponentInChildren<UILabel>():null;
            if(_damageSizeLabel && _damageSizeLabel.fontSize>0){
                float size=_damageSizeLabel.transform.TransformVector(Vector3.up).magnitude*_damageSizeLabel.fontSize;
                if(size>.00001f && float.IsFinite(size))transform.localScale*=.0115f/size;
            }
            // The broad brush behind each event intentionally extends beyond
            // its grid cell. Preserve the native icon and text spacing in VR.
            float pitch=nativeStep*transform.TransformVector(Vector3.up).magnitude;
            pitch=float.IsFinite(pitch)?Mathf.Max(.0465f,pitch):.0465f;
            for(int j=0;j<transform.childCount;j++){
                var row=transform.GetChild(j);
                if(!row.gameObject.activeSelf)continue;
                int index=-1;
                for(int slot=0;slot<_damageSlots.Count;slot++)
                    if(_damageSlots[slot]?.Transform==row){index=slot;break;}
                if(index<0){
                    index=_damageSlots.IndexOf(null);
                    var entry=new P5HudTransformLease{Transform=row,Position=row.localPosition,Rotation=row.localRotation,Widgets=BindDamageRow(transform,row)};
                    if(index<0){index=_damageSlots.Count;_damageSlots.Add(entry);}
                    else _damageSlots[index]=entry;
                }
                // SpawnDamageEvent instantiates rows with a world identity.
                // All entries must inherit this same plane, including the first.
                row.localRotation=Quaternion.identity;
                var rowTarget=target-facing*Vector3.up*(index*pitch);
                row.localPosition=transform.InverseTransformPoint(rowTarget);
                FlushNoticeEdge(row,_damageSlots[index].Widgets,rowTarget,facing);
            }
        }
        if(glyphHeight>0 && lease.Caption){
    var label=lease.Caption;
    var size=label.fontSize*label.transform.TransformVector(Vector3.up).magnitude;
    if(size>.00001f&&float.IsFinite(size))transform.localScale*=glyphHeight/size;
    var corners=label.worldCorners;
    if(corners!=null&&corners.Length==4)transform.position+=target-(corners[0]+corners[2])*.5f;
}
if(glyphHeight>0&&lease.Renderer is Renderer glyphs){
            // Original TMP glyph geometry defines the true visible centre,
            // rather than its unrelated flatscreen RectTransform pivot.
            // Cache the full native glyph geometry for this reveal. Native
            // fading can update the material without forcing a new placement.
            var text=lease.Reveal?.m_TMP;
            if (text?.transform!=null && (lease.GlyphBounds==null || lease.GlyphText!=text.text))
            {
                text.ForceMeshUpdate(false,false);
                var measured=glyphs.localBounds;
                if(measured.size.y>.0001f && float.IsFinite(measured.size.y)){
                    lease.GlyphBounds=measured;
                    lease.GlyphText=text.text;
                }
            }
            var local=lease.GlyphBounds??glyphs.localBounds;
            float height=local.size.y*glyphs.transform.TransformVector(Vector3.up).magnitude;
            if(height>.0001f&&float.IsFinite(height)){
                float width=local.size.x*glyphs.transform.TransformVector(Vector3.right).magnitude;
                transform.localScale*=Mathf.Min(glyphHeight/height,1.35f/Mathf.Max(width,.001f));
            }
            var centre=glyphs.transform.TransformPoint(local.center);
            transform.position+=target-centre;
        }
    }
    private P5HudText CloneP5NativeNotice(string name)
    {
        var source=_p5SpatialNativeHud?.m_Label_Message;
        if(source==null)return null;
        var root=new GameObject(name);root.layer=VrUiLayer;root.hideFlags=HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(root);
        try{
            var panel=root.AddComponent(Il2CppType.Of<UIPanel>()).TryCast<UIPanel>();panel.depth=1100;panel.clipping=UIDrawCall.Clipping.None;root.SetActive(false);
            // Clone the genuine authored label rather than constructing a new
            // text style. Native font, effects, alignment and child visuals survive.
            var clone=UnityEngine.Object.Instantiate(source.gameObject,root.transform,false);clone.name="Original-TLD-Message";
            clone.transform.SetParent(root.transform,false);clone.transform.localPosition=Vector3.zero;clone.transform.localRotation=Quaternion.identity;clone.transform.localScale=Vector3.one;
            SetLayerRecursively(clone.transform,VrUiLayer);
            foreach(var behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                if(behaviour.TryCast<UIWidget>()==null&&behaviour.TryCast<UIPanel>()==null)behaviour.enabled=false;
            foreach(var widget in clone.GetComponentsInChildren<UIWidget>(true)){
                widget.RemoveFromPanel();widget.leftAnchor.target=null;widget.rightAnchor.target=null;widget.bottomAnchor.target=null;widget.topAnchor.target=null;
                widget.panel=panel;panel.AddWidget(widget);
            }
            var label=clone.GetComponent<UILabel>();clone.SetActive(true);label.enabled=true;
            // Retain the original font/effects/pivot/color; bound the original
            // widget to two lines so long localized events cannot cross rows.
            label.width=620;label.height=40;label.maxLineCount=2;label.overflowMethod=UILabel.Overflow.ShrinkContent;
            return new P5HudText{Root=root,Label=label,NativeColor=label.color,NativePivot=label.pivot,NativeAlignment=label.alignment};
        }catch{UnityEngine.Object.Destroy(root);throw;}
    }
    private P5HudText trialHeightLabel;
    private string trialHeightMessage;
    private float trialHeightNoticeUntil;

    private void UpdateTrialHeightNotice(Transform head, bool gameplay)
    {
        try
        {
            if (!gameplay || head == null || trialHeightMessage == null || Time.unscaledTime >= trialHeightNoticeUntil)
            {
                if (trialHeightLabel?.Root != null) trialHeightLabel.Root.SetActive(false);
                return;
            }
            trialHeightLabel ??= CloneP5NativeNotice("TLDVR-Standing-Height-Notice");
            if (trialHeightLabel == null) return;
            var layer = trialHeightLabel;
            layer.Label.pivot = UIWidget.Pivot.Center;
            layer.Label.alignment = NGUIText.Alignment.Center;
            layer.Label.text = trialHeightMessage;
            layer.Label.color = layer.NativeColor;
            layer.Label.alpha = Mathf.Clamp01((trialHeightNoticeUntil-Time.unscaledTime)/.2f);
            layer.Root.transform.SetPositionAndRotation(head.TransformPoint(new Vector3(0f, -.24f, 1.5f)), head.rotation);
            layer.Root.transform.localScale = Vector3.one * .00165f;
            layer.Root.SetActive(true);
        }
        catch (Exception error)
        {
            trialHeightMessage = null;
            if (trialHeightLabel?.Root != null) UnityEngine.Object.Destroy(trialHeightLabel.Root);
            trialHeightLabel = null;
            LoggerInstance.Warning("FB159 standing notice: " + error.Message);
        }
    }

    private static float ScoopPitch(Transform head) =>
        Mathf.Clamp(Mathf.Asin(Mathf.Clamp(-head.forward.y,-1f,1f))*Mathf.Rad2Deg-4f,0f,80f);
    private void UpdateP5Notices(Transform head,bool gameplay)
    {
        var now=Time.unscaledTime;
        _p5Notices.RemoveAll(n=>n.ShownAt>=0&&now-n.ShownAt>=n.Duration);
        int visible=gameplay?Math.Min(4,_p5Notices.Count):0;
        if(_p5NoticeLabels.Count==0){var first=CloneP5NativeNotice("TLDVR-Native-Notice-0");if(first!=null)_p5NoticeLabels.Add(first);}
        while(_p5NoticeLabels.Count<visible){var label=CloneP5NativeNotice("TLDVR-Native-Notice-"+_p5NoticeLabels.Count);if(label==null)break;_p5NoticeLabels.Add(label);}
        for(int i=0;i<_p5NoticeLabels.Count;i++){
            var label=_p5NoticeLabels[i];bool active=i<visible;label.Root.SetActive(active);if(!active)continue;
            var notice=_p5Notices[i];
            UpdateP5NoticeBodyFrame(head);
            if(notice.ShownAt<0){
                for(int row=0;row<4;row++)
                    if(!_p5Notices.Take(visible).Any(n=>n!=notice&&n.ShownAt>=0&&n.Row==row)){notice.Row=row;break;}
                if(notice.Row<0)notice.Row=i;
                notice.ShownAt=now;
                if(notice.Scoop)notice.LookDown=ScoopPitch(head);
            }
            notice.WorldRotation=_p5NoticeBodyRotation;
            if(notice.Scoop){
                // Snow is lifted while looking at the ground. Keep the notice in
                // the same left lane, with a little pitch slack for head motion.
                float pitch=ScoopPitch(head);
                float diff=pitch-notice.LookDown;
                if(Mathf.Abs(diff)>3f)notice.LookDown+=Mathf.Sign(diff)*Mathf.Max(Mathf.Abs(diff)-8f,
                    (Mathf.Abs(diff)-3f)*(1f-Mathf.Exp(-16f*Mathf.Min(Time.unscaledDeltaTime,.08f))));
                notice.WorldRotation*=Quaternion.AngleAxis(notice.LookDown,Vector3.right);
            }
            notice.WorldOrigin=_p5NoticeBodyOrigin+notice.WorldRotation*new Vector3(-NoticeEdge*1.5f,NoticeTop*1.5f-24*.00204f,1.5f);
            notice.WorldPosition=notice.WorldOrigin-notice.WorldRotation*Vector3.up*(notice.Row*.105f);
            notice.WorldAnchored=true;
            label.Root.transform.SetPositionAndRotation(notice.WorldPosition,notice.WorldRotation);
            label.Root.transform.localScale=Vector3.one*(notice.Scoop ? .00358f : .00204f);
            if(label.ScoopStyle!=notice.Scoop){
                var text=label.Label;
                if(notice.Scoop){
                    label.SavedEffect=text.effectStyle;
                    label.SavedColor=text.effectColor;
                    label.SavedDistance=text.effectDistance;
                    text.effectStyle=UILabel.Effect.Outline;
                    text.effectColor=new Color(.025f,.03f,.035f,.97f);
                    text.effectDistance=new Vector2(2,2);
                } else {
                    text.effectStyle=label.SavedEffect;
                    text.effectColor=label.SavedColor;
                    text.effectDistance=label.SavedDistance;
                }
                label.ScoopStyle=notice.Scoop;
            }
            if(notice.Stored){
                float elapsed=now-notice.ShownAt;
                float enter=DistanceReach.Blend(elapsed,.16f);
                float exit=DistanceReach.Blend(elapsed-notice.Duration+.29f,.29f);
                float scale=Mathf.Lerp(.78f,1.12f,enter)*(1f-.10f*exit);
                label.Root.transform.localScale*=scale;
                label.Root.transform.position+=notice.WorldRotation*Vector3.up*(.018f*exit-.026f*(1f-enter));
            }
            label.Label.width=_p5BuffPiece?.Root && _p5BuffPiece.Root.activeSelf?228:302;label.Label.height=48;
            label.Label.pivot=UIWidget.Pivot.Left;
            label.Label.alignment=NGUIText.Alignment.Left;
            label.Label.transform.localPosition=Vector3.zero;
            label.Label.text=notice.Text;
            label.Label.color=notice.Scoop ? Color.white : notice.NativeColor??label.NativeColor;
            label.Label.alpha=notice.StartAlpha*Mathf.Clamp01((now-notice.ShownAt)/.12f)*Mathf.Clamp01((notice.Duration-(now-notice.ShownAt))/.45f);
        }
        bool replace=_p5NoticeHookInstalled&&_p5NoticeLabels.Count>0;
        // Like the already-qualified ammunition/survival ownership boundary,
        // hide the original draw panel without disabling the native UILabel.
        // Native HUDMessage retains its real enabled owner and queue lifecycle.
        foreach(var source in _p5NativeMessageSources){
            if(replace){if(source.SourcePanel==null)BindP5NativeSourcePanel(source);source.SourcePanel.alpha=0;}
            else RestoreP5NativePiece(source);
        }
    }
}
