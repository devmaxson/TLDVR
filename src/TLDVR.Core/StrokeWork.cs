using Il2Cpp;
using HarmonyLib;
using UnityEngine;
using SceneManager=UnityEngine.SceneManagement.SceneManager;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One gesture can lend exactly one inventory tool to one native operation.
    // The native panel computes duration, costs, yield, wear and cancellation.
    private sealed class WorkStroke
    {
        public PhysicalHandGrabState Hand;
        public GearItem Gear;
        public BreakDown Target;
        public Collider Surface;
        public Panel_BreakDown Panel;
        public Transform View;
        public Vector3 Edge,Curl,Touch,Previous,Anchor,LastDirection,Normal;
        public int Scene,Count,Required,Frame;
        public float Last,At,Scale;
        public bool Cutting,Armed,Waiting,Silent,Unassisted,RayOnly;
        public bool Owns => Panel && Panel.IsEnabled() && Panel.m_BreakDown==Target && Target && Panel.IsBreakingDown();
    }
    private sealed class ToolPath {
        public Vector3 Prev,Start;
        public float At,Since;
        public GearItem Tool;
    }
    private readonly ToolPath[] workPath={new(),new()};
    private Il2CppStructArray<RaycastHit> workHits;
    private WorkStroke working;
    private bool workHook;
    private Il2CppReferenceArray<Collider> cutContacts;
    private float nextWork;
    private void InstallWork()
    {
        try {
            _harmony.Patch(AccessTools.Method(typeof(Panel_BreakDown),"Update",Type.EmptyTypes),
                prefix:new HarmonyLib.HarmonyMethod(typeof(CoreMod),nameof(NativeWorkTick)));
            workHook=true;
        }catch(Exception e){LoggerInstance.Warning("Keeping native breakdown: "+e.Message);}
    }
    private static bool NativeWorkTick(Panel_BreakDown __instance)
    {
        var vr=Instance;var b=vr?.working;
        if(b==null || b.Required<2 || !b.View || b.Panel!=__instance)return true;
        try {
            if(!b.Owns || !__instance.m_TimeIsAccelerated)return true;
            if(b.Count<b.Required && (vr._rightSecondaryButton.PressedThisFrame || !vr.ContactValid(b))){
                vr.EndStroke(b,true);return false;
            }
            // Do not accrue accelerated game time or native partial costs
            // until the final accepted strike. The HUD uses the strike count.
            bool waiting=b.Count<b.Required;
            if(b.Waiting!=waiting){
                var clock=GameManager.GetTimeOfDayComponent();
                if(!clock)return true;
                // The normal day rate resumes between blows, just as on ice.
                clock.SetDayLengthScale(waiting?__instance.m_StoredDayLengthScale:b.Scale);
                b.Waiting=waiting;
            }
            return !waiting;
        }catch(Exception e){vr.LoggerInstance.Warning("Manual breakdown interrupted: "+e.Message);vr.StopWork();return true;}
    }

    private bool ContactValid(WorkStroke b)=>b.Scene==SceneManager.GetActiveScene().handle &&
        b.Gear && b.Gear.m_InPlayerInventory && !b.Gear.m_CantDropItem && b.Gear.CurrentHP>0 &&
        HoldsWoodChopGrip(b.Hand) && b.Surface && b.Surface.enabled &&
        _xrWorldCamera && (_xrWorldCamera.transform.position-b.Touch).sqrMagnitude<2.1f*2.1f;

    private void EndStroke(WorkStroke b,bool cancel){
        if(b.View)UnityEngine.Object.Destroy(b.View.gameObject);
        b.View=null;
        if(b.Owns){
            if(b.Waiting)b.Waiting=false;
            if(cancel)b.Panel.OnCancel();
        }
    }
    private void StopWork(){
        var b=working;working=null;
        if(b==null)return;
        try{EndStroke(b,true);}catch{}
        nextWork=Time.unscaledTime+1;
    }

    private static bool WorkTool(GearItem gear)=>gear && (IsKnifeForCut(gear) ||
        gear.name is "GEAR_Hatchet" or "GEAR_HatchetImprovised" or "GEAR_Hacksaw" or "GEAR_Hammer" or "GEAR_Prybar");

    private static bool EligibleWork(BreakDown t,GearItem gear,out bool free){
        free=false;
#if !WINTERMUTE
        if(!t || !t.IsEnabled || !t.isActiveAndEnabled || t.EditModeDestroyOnly || t.m_CorpseRemoval ||
#else
        if(!t || !t.CanInteract ||
#endif
           !t.gameObject.scene.IsValid() || !gear || gear.CurrentHP<=0 || gear.m_CantDropItem)return false;
        // Don't dismantle scenery or containers via incidental contact.
        var results=t.m_YieldObject;
        if(results==null || results.Length==0 || t.GetComponentInParent<Container>())return false;
        var tools=t.GetFilteredUsableTools();
        if(tools!=null)for(int i=0;i<tools.Count;i++)
            if(tools[i] && tools[i].name==gear.name)return true;
        // Cloth curtains without a native tool slot retain bare-hand costs.
        return free=IsKnifeForCut(gear) && !t.RequiresTool() && IsNativeClothCurtain(t);
    }

    // The optional-tool branch is a trigger on a separate layer. Keep all
    // other triggers on that layer transparent to physical tool strokes.
    private static bool IsStickBranch(Collider hit, BreakDown wood, GearItem tool)
    {
        if (hit.gameObject.layer != 24 || !wood || !wood.CanInteract ||
            tool.name is not ("GEAR_Hatchet" or "GEAR_HatchetImprovised") ||
            !wood.name.StartsWith("INTERACTIVE_Branch", StringComparison.Ordinal)) return false;
        var yield = wood.m_YieldObject;
        return yield != null && yield.Length == 1 && yield[0] && yield[0].name == "GEAR_Stick";
    }

    private void FindWork(PhysicalHandGrabState hand){
        var index=hand.Right?1:0;
        var path=workPath[index];var gear=hand.HeldItem;
        if(!gear || !CanWoodChop(hand) || !_xrWorldCamera || !WorkTool(gear)){path.Tool=null;return;}
        var s=iceSwings[index];
        if(s.Gear!=gear || !s.Part)return;
        var point=s.Part.TransformPoint(s.Edge);
        var now=Time.unscaledTime;
        var prev=path.Prev;var dt=now-path.At;
        // The same XR pose can span several rendered frames. Accumulate real
        // motion between distinct tracking samples, including time spent still.
        if(path.Tool==gear && dt<.16f && (point-prev).sqrMagnitude<.000003f)return;
        path.Prev=point;path.At=now;
        if(path.Tool!=gear || dt<=0 || dt>.16f || now-path.Since>.6f ||
            (point-prev).sqrMagnitude>.43f*.43f || (point-prev).magnitude<.075f*dt){
            path.Start=point;path.Tool=gear;path.Since=now;return;
        }
        var dir=point-prev;float len=dir.magnitude;
        bool cutting=IsKnifeForCut(gear)||gear.name=="GEAR_Hacksaw";
        var delta=point-path.Start;
        if(delta.magnitude<(cutting?.07f:.105f) || len<dt*(cutting?.26f:.52f))return;
        if(Vector3.Dot(dir,delta)<=0){path.Start=point;return;}
        workHits??=new(24);
        int n=Physics.SphereCastNonAlloc(prev,.019f,dir/len,workHits,len,~(1<<MotionHandsLayer),QueryTriggerInteraction.Collide);
        if(n==workHits.Length)return;
        var normal=Vector3.zero;float min=100;BreakDown target=null;Collider col=null;
        for(int i=0;i<n;i++){
            var hit=workHits[i];var candidate=hit.collider;
            if(!candidate || hit.distance>=min || candidate.transform.IsChildOf(gear.transform))continue;
            var t=candidate.GetComponentInParent<BreakDown>();
            if(candidate.isTrigger && (!t || (candidate.gameObject.layer!=19 && !IsStickBranch(candidate,t,gear))))continue;
            if(!t && candidate.transform.IsChildOf(GameManager.GetPlayerTransform()))continue;
            normal=-hit.normal;min=hit.distance;col=candidate;target=t;
        }
        // A draw cut can start with the blade already touching the fabric.
        // Handle initial overlaps only if the sweep found no intervening wall.
        if(cutting && !col){
            cutContacts??=new(16);
            int found=Physics.OverlapSphereNonAlloc(point,.019f,cutContacts,1<<19,QueryTriggerInteraction.Collide);
            if(found>=cutContacts.Length)return;
            for(int i=0;i<found;i++){
                var surface=cutContacts[i];
                if(!surface || !surface.GetComponentInParent<BreakDown>())continue;
                if(col)return; // ambiguous
                col=surface;
            }
            if(!col)return;
            target=col.GetComponentInParent<BreakDown>();
            min=len;normal=(point-_xrWorldCamera.transform.position).normalized;
        }
        // A ground branch has a trigger extending below the visible wood.
        // Never start work by lifting through it: rearming that first hit
        // would require swinging back through the ground.
        if(col && dir.y>0f && IsStickBranch(col,target,gear))return;
        if(!EligibleWork(target,gear,out var free))return;
        var p=GameManager.GetPlayerManagerComponent();
        if(!p || p.IsActionInProgress || p.GetControlMode()!=PlayerControlMode.Normal || IsModalWorldInteractionUiActive())return;
        working=new WorkStroke{Gear=gear,Hand=hand,Target=target,Surface=col,Unassisted=free,Touch=prev+dir.normalized*min,
            Cutting=cutting,LastDirection=dir.normalized,Normal=normal,
            RayOnly=col.TryCast<BoxCollider>()==null && col.TryCast<CapsuleCollider>()==null && col.TryCast<SphereCollider>()==null,Edge=gear.transform.InverseTransformPoint(point),
            Curl=BorrowCurl(hand),Frame=Time.frameCount,Scene=SceneManager.GetActiveScene().handle};
        path.Tool=null;
    }

    private void CheckWork(){
        if(!workHook || iceHit!=null || iceBorrowed!=null || Time.timeScale<=0)return;
        var now=Time.unscaledTime;
        if(working==null){
            if(now<nextWork)return;
            FindWork(_leftPhysicalGrab);
            if(working==null)FindWork(_rightPhysicalGrab);
            return;
        }
        var b=working;
        if(!b.View || !b.Owns)return;
        if(!b.Silent && now-b.Last>.34f){b.Panel.StopAudioAndRumbleEffects();b.Silent=true;}
        if(!ContactValid(b) || b.Count>=b.Required)return;
        var p=b.View.TransformPoint(b.Edge);
        var prev=b.Previous;var dt=now-b.At;
        b.Previous=p;b.At=now;
        var v=p-prev;
        if(dt<=0 || dt>.16f || v.magnitude>.43f){b.Armed=false;b.Anchor=p;return;}
        var retreat=p-b.Touch;
        if(b.Cutting){
            if(!b.Armed && (p-b.Anchor).magnitude>=.04f)b.Armed=true;
            if(!b.Armed || (p-b.Anchor).magnitude<.095f || v.magnitude<.23f*dt ||
               Vector3.Dot(v.normalized,b.LastDirection)>.45f ||
               (p-b.Touch).sqrMagnitude>.42f*.42f || !NearWork(b,p,.09f))return;
        }else{
            if(!b.Armed && retreat.magnitude>.14f && Vector3.Dot(retreat,b.LastDirection)<-.08f && !NearWork(b,p,.085f)){
                b.Anchor=p;b.Armed=true;
            }
            if(!b.Armed || (p-b.Anchor).magnitude<.10f || v.magnitude<.46f*dt || Vector3.Dot(v,b.Touch-prev)<=0)return;
            if(!b.Surface.Raycast(new Ray(prev,v.normalized),out var hit,v.magnitude+.024f) && !NearWork(b,p,.027f))return;
            if((p-b.Touch).sqrMagnitude>.5f*.5f)return;
        }
        if(now-b.Last<.24f)return;
        b.Count++;b.Last=now;b.Armed=false;b.LastDirection=v.normalized;b.Anchor=p;
        if(!b.Silent)b.Panel.StopAudioAndRumbleEffects();
        b.Panel.StartAudioAndRumbleEffects();b.Silent=false;
        PulseControllerHaptics(b.Hand.Right,.43f,.049f);
    }

    private static bool NearWork(WorkStroke b,Vector3 p,float distance){
        if(b.RayOnly){
            var v=b.Cutting ? b.Normal : (b.Touch-p).normalized;
            if(v.sqrMagnitude<.1f)return true;
            return b.Surface.Raycast(new Ray(p-v*distance,v),out _,distance*2);
        }
        return (b.Surface.ClosestPoint(p)-p).sqrMagnitude<=distance*distance;
    }

    private void StartWork(){
        var b=working;if(b==null)return;
        var pm=GameManager.GetPlayerManagerComponent();
        if(b.Panel!=null){
            if(b.View && (!b.Owns || (b.Count<b.Required && (!ContactValid(b) || _rightSecondaryButton.PressedThisFrame))))EndStroke(b,true);
            if(b.View)return;
            if(!pm || !b.Gear || !b.Gear.m_InPlayerInventory || b.Gear.CurrentHP<=0 || !HoldsWoodChopGrip(b.Hand) ||
               b.Scene!=SceneManager.GetActiveScene().handle || HandOwnsItem(b.Hand) || IsGearOwnedByEitherVrHand(b.Gear)){working=null;return;}
            if(b.Panel.IsEnabled() || pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress || IsModalWorldInteractionUiActive())return;
            working=null;ReturnBorrowedTool(pm,b.Hand,b.Gear);return;
        }
        working=null;
        var panel=InterfaceManager.GetPanel<Panel_BreakDown>();
        if(!panel || panel.IsEnabled() || !pm || pm.GetControlMode()!=PlayerControlMode.Normal ||
            Time.frameCount-b.Frame>1 || !CanWoodChop(b.Hand) || b.Hand.HeldItem!=b.Gear ||
            !EligibleWork(b.Target,b.Gear,out _))return;
        var tr=b.Gear.transform;
        var anchor=b.Hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        FollowHeldPhysicalItem(b.Hand,anchor);
        b.View=GearDisplay(b.Gear,null,out _,out _);
        if(!b.View)return;
        b.View.SetPositionAndRotation(tr.position,tr.rotation);
        b.View.localScale=tr.lossyScale;b.View.SetParent(anchor,true);b.View.gameObject.SetActive(false);
        nextWork=Time.unscaledTime+.55f;
        try{
            if(!b.Gear.m_InPlayerInventory && !CommitHeldItemToInventory(b.Hand,b.Gear,anchor,false))return;
            if(!b.Gear || !b.Gear.m_InPlayerInventory)return;
            working=b;b.Panel=panel;
            if(!b.Target.PerformInteraction() || !panel.IsEnabled() || panel.m_BreakDown!=b.Target)return;
            if(!b.Unassisted)SelectWoodChopTool(panel,b.Gear);
            else for(int i=0;panel.m_Tools!=null && i<panel.m_Tools.Count && panel.GetSelectedTool();i++)panel.OnNextTool();
            if(b.Unassisted?panel.GetSelectedTool()!=null:panel.GetSelectedTool()!=b.Gear)return;
            panel.OnBreakDown();
            if(!b.Owns || panel.m_SecondsToBreakDown<=0 || !panel.m_TimeIsAccelerated)return;
            var clock=GameManager.GetTimeOfDayComponent();
            b.Scale=clock.GetDayLengthScale();
            clock.SetDayLengthScale(panel.m_StoredDayLengthScale);
            b.Waiting=true;
            b.At=b.Last=Time.unscaledTime;b.Count=1;
            b.Previous=b.Anchor=b.View.TransformPoint(b.Edge);
            b.Required=Mathf.Clamp(Mathf.RoundToInt(panel.m_SecondsToBreakDown/.64f),2,18);
            b.View.gameObject.SetActive(true);
            PulseControllerHaptics(b.Hand.Right,.43f,.049f);
            LoggerInstance.Msg($"VR work {b.Target.name} {b.Gear.name} bare={b.Unassisted} strokes={b.Required} hours={panel.m_DurationHours}");
        }finally{if(b.Required==0 && b.View){UnityEngine.Object.Destroy(b.View.gameObject);b.View=null;}}
    }
}
