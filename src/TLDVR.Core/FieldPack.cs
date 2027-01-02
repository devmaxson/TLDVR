using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One pack per player. Each cell references ONE item in the game's own
    // inventory. Only the original Drop, physical pickup and stow may transfer it.
    private sealed class PackCell
    {
        public GearItem Source;
        public GameObject Plate,View;
        public Material Ink;
        public P5HudText Name;
        public float Bright,Reveal;
        public GameObject Glyph;
        public bool Loaded;
    }
    private sealed class FieldPack
    {
        public readonly PackCell[] Cells=Enumerable.Range(0,SatchelLayout.Total).Select(_=>new PackCell()).ToArray();
        public readonly List<GearItem> Items=new();
        public readonly GearItem[] Rails=new GearItem[2];
        public readonly List<Mesh> Outlines=new();
        public int Count,DrawnRail=-1,DrawnId;
        public bool RailsLoaded;
        public PhysicalHandGrabState Grip;
        public GameObject Bag;
        public readonly PackSkin Skin=new();
        public readonly PackTransit Transit=new();
        public Material Fabric;
        public float RailX=.21f,RailZ=.070f;
        public P5HudText Page,Focus,Load;
        public string Capacity;
        public readonly Dictionary<int,Material> Samples=new();
        public int Index,Hover=-1,FocusGeneration,LastFrame;
        public float Open,NextRead,FlipUntil,ReturnUntil;
        public int ReturnedTo=-1;
        public bool Visible,Closing,Returning;
        public Quaternion Orientation;
    }
    private FieldPack satchel;
    private bool packFailed;
    private bool PackAvailable=>handTrial && !packFailed && !viewOnly && _sessionStarted && _sessionFocused &&
        _xrWorldCamera && !_titleActive && !_p5LoadingPresentationActive && !_menuWasOpen &&
        !_inspectModeActive && _calibrationHand==null && !HasEncounterControl &&
        !IsGameObjectActive(_menuQuad) && !vrOpen && !GameManager.m_IsPaused &&
        !IsModalWorldInteractionUiActive() && Time.timeScale>0;
    private static void FreePackObject(GameObject o)
    {
        if(o){o.SetActive(false);Object.Destroy(o);}
    }
    private void ClearSatchel()
    {
        var p=satchel;
        satchel=null;
        if(p==null)return;
        if(p.Grip!=null)p.Grip.CarryingPack=false;
        p.Transit.EndFlight();
        FreePackObject(p.Bag);
        if(p.Fabric)Object.Destroy(p.Fabric);

        foreach(var m in p.Outlines)if(m)Object.Destroy(m);
        p.Skin.Dispose();
        foreach(var m in p.Samples.Values)if(m)Object.Destroy(m);
        p.Samples.Clear();
        foreach(var c in p.Cells)if(c.Ink)Object.Destroy(c.Ink);
        p.Items.Clear();
    }
    private void PackProblem(Exception e)
    {
        packFailed=true;ClearSatchel();
        LoggerInstance.Warning("Optional field pack closed: "+e.Message);
    }

    private bool InPackZone(PhysicalHandGrabState hand,Vector3 position)
    {
        var eye=_xrWorldCamera.transform;
        var front=Vector3.ProjectOnPlane(eye.forward,Vector3.up);
        if(front.sqrMagnitude<.05f)return false;
        front.Normalize();
        var delta=position-eye.position;
        return SatchelLayout.Shoulder(hand.Right,Vector3.Dot(delta,Vector3.Cross(Vector3.up,front)),
            delta.y,Vector3.Dot(delta,front));
    }
    private bool PackAllowed(GearItem gear,PlayerManager pm)=>gear && gear.m_InPlayerInventory &&
        // The permanent upgrade is a property of the pack, never a loose item in it.
        !gear.m_CantDropItem && !gear.m_WaterSupply && !gear.IsDummy() && SafeGearName(gear,null)!="GEAR_TechnicalBackpack" && gear!=pm.m_ItemInHands && gear!=pendingVessel &&
        gear!=_p5SlotPendingGear && !IsGearOwnedByEitherVrHand(gear) &&
        !(gear.m_ClothingItem && gear.m_ClothingItem.IsWearing()) && !gear.IsLitLightsource();

    private static void PackText(P5HudText view,string text)
    {
        if(view?.Root && view.Label && view.Label.text!=text)view.Label.text=text;
    }

    private void FillPack(FieldPack p,bool read=true,GearItem inserted=null,int destination=-1,int rail=-1)
    {
        if(read){
            var inv=GameManager.GetInventoryComponent();
            var pm=GameManager.GetPlayerManagerComponent();
            if(!inv || !pm){ClearSatchel();return;}
            var current=new List<GearItem>();
            foreach(var entry in inv.m_Items){
                var gear=entry.m_GearItem;
                if(PackAllowed(gear,pm))current.Add(gear);
            }
            p.Count=current.Count;
            // Each rail owns one inventory reference. Never show a second copy in the grid.
            for(int i=0;i<2;i++)
                if(!p.Rails[i] || !current.Remove(p.Rails[i]))p.Rails[i]=null;
            if(inserted && SatchelLayout.Rail(rail) && !p.Rails[rail-12] &&
                LongPackGear(inserted) && current.Remove(inserted))p.Rails[rail-12]=inserted;
            // Populate only on opening. Periodic refreshes and a successful
            // take must not move a bow out of the grid into the vacated rail.
            if(!p.RailsLoaded){
                if(ReservePackShoulder && displacedLeft && !p.Rails[0] && LongPackGear(displacedLeft)
                    && current.Remove(displacedLeft))p.Rails[0]=displacedLeft;
                for(int i=0;i<2;i++){
                    if(p.Rails[i])continue;
                    int at=current.FindIndex(g=>g!=_p5WeaponSlots[2].Gear && LongPackGear(g));
                    if(at<0)at=current.FindIndex(LongPackGear);
                    if(at<0)break;
                    p.Rails[i]=current[at];current.RemoveAt(at);
                }
                p.RailsLoaded=true;
            }
            ReconcilePack(p,current,inserted,destination);
            p.Capacity=CarryLabel();
            p.NextRead=Time.unscaledTime+1f;
        }
        p.Index=SatchelLayout.Page(p.Index,p.Items.Count);
        for(int i=0;i<p.Cells.Length;i++){
            if(i>=9 && !SatchelLayout.Rail(i))continue;
            int index=9*p.Index+i;
            var target=SatchelLayout.Rail(i)?p.Rails[i-12]:index<p.Items.Count?p.Items[index]:null;
            var c=p.Cells[i];
            if(c.Source==target && (!ReferenceEquals(target,null) || ReferenceEquals(c.Source,null)))continue;
            FreePackObject(c.View);c.View=null;
            c.Source=target;c.Loaded=false;c.Reveal=0;
            if(c.Glyph)c.Glyph.SetActive(!target);
            PackText(c.Name,string.Empty);
            if(i==p.Hover)p.Hover=-1;
        }
        p.Cells[9].Plate.SetActive(p.Index>0);
        p.Cells[10].Plate.SetActive(p.Index+1<SatchelLayout.Pages(p.Items.Count));
        RefreshPackPage(p);
        UpdatePackTitle(p);
    }

    private static bool LongPackGear(GearItem gear)
    {
        if(!gear)return false;
        var name=SafeGearName(gear,null);
        if(string.IsNullOrEmpty(name))return false;
        return gear.m_GunItem?.m_GunType==GunType.Rifle || GripProfiles.Resolve(name,false).Kind is GripProfileKind.Rifle or GripProfileKind.Bow or GripProfileKind.Hatchet;
    }
    private void UpdatePackTitle(FieldPack p)
    {
        var hand=p.Grip.Right?_leftPhysicalGrab:_rightPhysicalGrab;
        bool occupied=hand?.HeldItem;
        bool pocket=p.Hover is >=0 and <9 || SatchelLayout.Rail(p.Hover);
        p.Returning=occupied;
        if(!occupied && p.ReturnedTo>=0 && Time.unscaledTime<p.ReturnUntil){
            PackText(p.Focus,TrailText.For(Localization.Language)[46]);
            return;
        }
        GearItem item=occupied?hand.HeldItem:(pocket?p.Cells[p.Hover].Source:null);
        string title=item?item.DisplayName:null;
        int n=item?.m_StackableItem?.m_Units??0;
        if(!occupied && !pocket)title=null;
        if(string.IsNullOrEmpty(title))title="Auto";
        else if(n>1)title+="   × "+n;
        if(occupied && p.Hover==SatchelLayout.Auto)title="Auto";
        else if(occupied && pocket && !item.IsLitLightsource())
            title=TrailText.For(Localization.Language)[45];
        PackText(p.Focus,title);
    }

    private bool PullPack(PhysicalHandGrabState hand,Transform anchor,MotionButtonState grip)
    {
        if(!handTrial || !grip.PressedThisFrame || !grip.Held || !anchor || hand==null ||
            hand.HeldItem || hand.NativeEquippedItem || hand.NativeReleasePending || hand.TouchingItemId!=0 ||
            satchel!=null || _p5SlotPendingHand!=null)return false;
        try{
            if(!PackAvailable || hand.Right || !InPackZone(hand,anchor.position))return false;
            var pm=GameManager.GetPlayerManagerComponent();
            if(!pm || pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress ||
                IsNativeSurvivalPlacement(pm))return false;
            var shader=TitleRoom.PresentationShader;
            if(!shader || !shader.isSupported)return false;
            var p=satchel=new FieldPack{Grip=hand,
                FocusGeneration=_p5InteractionFocusGeneration,Orientation=Quaternion.Euler(0,_xrWorldCamera.transform.eulerAngles.y,0)};
            CreatePack(p,shader);
            FillPack(p);
            if(satchel==null || p.Bag==null)return false;
            hand.CarryingPack=true;
            p.ReturnedTo=-1;
            hand.GripIntentUntil=0;hand.ContactGripItemId=0;
            ClearPhysicalGrabHover(hand);
            PulseControllerHaptics(hand.Right,.26f,.052f);
            return true;
        }catch(Exception e){PackProblem(e);return false;}
    }

    private void MovePack()
    {
        var p=satchel;
        if(p==null)return;
        try{
            bool right=p.Grip.Right;
            var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
            bool tracked=right?_rightControllerTracked:_leftControllerTracked;
            bool held=(right?_rightGripButton:_leftGripButton).Held;
            if(!PackAvailable || !tracked || !anchor || !p.Bag ||
                p.FocusGeneration!=_p5InteractionFocusGeneration || p.Grip.HeldItem || p.Grip.NativeEquippedItem){
                ClearSatchel();return;
            }
            var eye=_xrWorldCamera.transform;
            var delta=anchor.position-eye.position;
            if(!held){p.Closing=true;p.Grip.CarryingPack=false;}
            PaintPack(p);
            if(p.Skin.Loaded && !p.Visible && !p.Closing && Vector3.Dot(delta,eye.forward)>.13f && delta.sqrMagnitude>.061f){
                p.Visible=true;p.Bag.SetActive(true);
            }
            float dt=p.LastFrame==Time.frameCount?0:Mathf.Clamp(Time.unscaledDeltaTime,0,.045f);
            if(p.LastFrame!=Time.frameCount){
                p.LastFrame=Time.frameCount;
                p.Open=Mathf.MoveTowards(p.Open,p.Closing?0:p.Visible?1:0,dt*6.25f);
            }
            if(p.Closing && p.Open<=0){ClearSatchel();return;}
            if(!p.Visible)return;
            float t=Mathf.SmoothStep(0,1,p.Open);
            var grip=new Vector3(right?.135f:-.135f,.211f,.064f);
            if(!p.Closing){
                var look=delta-p.Orientation*grip;
                if(look.sqrMagnitude>.045f && Vector3.ProjectOnPlane(look,Vector3.up).sqrMagnitude>.0196f &&
                    Vector3.Dot(delta,eye.forward)>.09f){
                    var yaw=Quaternion.LookRotation(look,Vector3.up);
                    p.Orientation=Quaternion.Slerp(p.Orientation,yaw,1-Mathf.Exp(-16*dt));
                }
                var rotation=p.Orientation;
                p.Bag.transform.SetPositionAndRotation(anchor.position-rotation*(grip*t),rotation);
            }
            p.Bag.transform.localScale=Vector3.one*Mathf.Max(.015f,t);
            if(p.Transit.Model)p.Transit.Update(p);
            if(p.Closing)return;
            if(Time.unscaledTime>=p.NextRead)FillPack(p);
            if(satchel==null)return;
            var free=right?_leftControllerAnchor:_rightControllerAnchor;
            int hot=free && (right?_leftControllerTracked:_rightControllerTracked)?FindPocket(p,free.position):-1;
            var other=right?_leftPhysicalGrab:_rightPhysicalGrab;
            bool returning=other?.HeldItem;
            if(returning && (SatchelLayout.PageKey(hot) || SatchelLayout.Rail(hot) &&
                (p.Cells[hot].Source || !LongPackGear(other.HeldItem))))hot=-1;
            // Allow the hand to leave the receiving cell without immediately
            // naming its previous occupant. A new intentional grip still wins.
            if(p.ReturnedTo>=0){
                bool departing=Time.unscaledTime<p.ReturnUntil && !returning && (hot<0 || hot==p.ReturnedTo);
                if(departing) hot=-1;
                else {p.ReturnedTo=-1;UpdatePackTitle(p);}
            }
            if(p.Hover!=hot || p.Returning!=returning){
                p.Hover=hot;UpdatePackTitle(p);
                if(hot>=0)PulseControllerHaptics(!right,.115f,.028f);
            }
            ShowPackCells(p,dt);
        }catch(Exception e){PackProblem(e);}
    }

    private static int FindPocket(FieldPack p,Vector3 world)
    {
        if(!p.Visible || p.Open<.86f || p.Closing || !p.Bag || Time.unscaledTime<p.FlipUntil)return -1;
        var at=p.Bag.transform.InverseTransformPoint(world);
        if(Math.Abs(at.x)>.145f){
            at.x-=Mathf.Sign(at.x)*(p.RailX-.21f);
            at.z-=p.RailZ-.07f;
        }
        int target=SatchelLayout.Find(at.x,at.y,at.z,p.Hover);
        return target>=0 && p.Cells[target].Plate.activeSelf ? target:-1;
    }

    private bool TouchPack(PhysicalHandGrabState hand,Transform anchor,MotionButtonState grip)
    {
        var p=satchel;
        if(p==null || p.Closing)return false;
        if(p.Grip==hand){
            if(!grip.Held){p.Closing=true;hand.CarryingPack=false;}
            return true;
        }
        if(!grip.PressedThisFrame && !grip.ReleasedThisFrame)return false;
        try{
            if(!PackAvailable || !anchor || p.FocusGeneration!=_p5InteractionFocusGeneration ||
                hand.NativeEquippedItem || hand.NativeReleasePending)return false;
            int i=FindPocket(p,anchor.position);
            if(i<0)return false;
            // DirectToolActive describes the hold profile, even for an idle hatchet.
            // Use the same native inventory transaction as an over-shoulder release.
            if(grip.ReleasedThisFrame && hand.HeldItem && !SatchelLayout.PageKey(i) && !hand.HeldItem.IsLitLightsource()){
                var stored=hand.HeldItem;
                if(SatchelLayout.Rail(i) && (p.Cells[i].Source || !LongPackGear(stored)))return false;
                int source=p.DrawnId==SafeInstanceId(stored)?p.DrawnRail:-1;
                int rail=LongPackGear(stored)?SatchelLayout.ReturnRail(i,source,!p.Rails[0],!p.Rails[1]):-1;
                string name=SafeGearName(stored,null);
                var before=new Dictionary<int,int>();
                foreach(var g in p.Items)if(g && SafeGearName(g,null)==name)
                    before[SafeInstanceId(g)]=g.m_StackableItem?.m_Units??1;
                int receiving=rail>=0?rail:i;
                bool moving=p.Transit.PrepareReturn(p,receiving,stored);
                if(!TryStowPhysicalItemAtStorage(hand,anchor,true)){p.Transit.EndFlight();return false;}
                GearItem result=null;
                foreach(var entry in GameManager.GetInventoryComponent().m_Items){
                    var g=entry.m_GearItem;
                    if(!g || SafeGearName(g,null)!=name)continue;
                    if(g==stored){result=g;break;}
                    if(!before.TryGetValue(SafeInstanceId(g),out var n) || (g.m_StackableItem?.m_Units??1)>n)result=g;
                }
                p.FlipUntil=Time.unscaledTime+.15f;
                p.ReturnedTo=i;p.ReturnUntil=Time.unscaledTime+.52f;
                p.Hover=-1;
                p.DrawnId=0;p.DrawnRail=-1;
                FillPack(p,true,result,i<9?p.Index*9+i:-1,rail);
                int target=result?Array.FindIndex(p.Cells,x=>x.Source==result):-1;
                if(moving && satchel==p && target<0)p.Transit.AimAt(p,receiving,SatchelLayout.Auto);
                if(moving && satchel==p && target>=0){
                    p.Transit.AimAt(p,receiving,target);
                    var targetCell=p.Transit.Receiving=p.Cells[target];
                    ShowPackCells(p,0);
                    p.Transit.HideReceiving(targetCell);
                }
                return true;
            }
            if(HandOwnsItem(hand) || !grip.PressedThisFrame)return false;
            if(p.Transit.Model)return true;
            hand.GripIntentUntil=0;hand.ContactGripItemId=0;
            if(i==SatchelLayout.Auto)return true;
            if(SatchelLayout.PageKey(i)){
                p.Index+=i==SatchelLayout.Next?1:-1;
                p.FlipUntil=Time.unscaledTime+.18f;
                p.Hover=-1;FillPack(p,false);
                PulseControllerHaptics(hand.Right,.18f,.04f);
                return true;
            }
            var pm=GameManager.GetPlayerManagerComponent();
            var cell=p.Cells[i];var item=cell.Source;
            if(!cell.Loaded || !item || !pm || pm.GetControlMode()!=PlayerControlMode.Normal ||
                pm.IsActionInProgress || !PackAllowed(item,pm) || !P5OwnsInventoryGear(item))return true;
            var live=item.Drop(MatchPackUnits(item),playSound:false,stickToFeet:false,force:false);
            if(!live || live.m_InPlayerInventory)return true;
            try{
#if !WINTERMUTE
                live.InitializeInteraction();
#endif
                live.transform.position=cell.View?cell.View.transform.position:anchor.position;
                BeginPhysicalGrab(hand,anchor,live,suppressItemInfoPresentation:true);
                if(hand.HeldItem==live){
                    p.DrawnId=SafeInstanceId(live);
                    p.DrawnRail=SatchelLayout.Rail(i)?i:-1;
                    p.Transit.Take(cell,hand,live,p.DrawnRail);
                    PulseControllerHaptics(hand.Right,.23f,.042f);
                }
            }finally{
                if(live && hand.HeldItem!=live && !live.m_InPlayerInventory)
                    pm.ProcessPickupItemInteraction(live,forceEquip:false,forceEquipImmediate:true,skipAudio:true);
            }
            p.FlipUntil=Time.unscaledTime+.15f;
            FillPack(p);
            return true;
        }catch(Exception e){PackProblem(e);return hand.HeldItem!=null;}
    }
}
