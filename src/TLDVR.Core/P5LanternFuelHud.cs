using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5LanternFuelDisplay
    {
        public bool Right;public GearItem Gear;public P5NativeHudPiece Piece;public UISprite Fill;
        public int SourceId;public UISprite NativeFill;public float Fuel,Capacity,Fraction,NextRead;
    }
    private readonly Dictionary<bool,P5LanternFuelDisplay> _p5LampFuelDisplays=new();
    private bool _p5LampFuelFault;
    private GearItem _p5InventoryLight;
    private GearItem _p5OpeningInventoryGear;

    private void InstallP5InventoryLightEntry()
    {
        try
        {
            var start = HarmonyLib.AccessTools.Method(typeof(PlayerManager), nameof(PlayerManager.ItemInHandsDuringInteractionStart), Type.EmptyTypes);
            _harmony.Patch(start, prefix: new HarmonyLib.HarmonyMethod(typeof(CoreMod), nameof(AllowP5InteractionStow)));
        }
        catch (Exception e) { LoggerInstance.Warning("Native light inventory entry unavailable: " + e.Message); }
    }

    private static bool AllowP5InteractionStow(PlayerManager __instance)
    {
        var core = Instance;
        var gear = core?._p5OpeningInventoryGear;
        if (gear == null) return true;
        try
        {
            if (__instance.m_ItemInHands != gear || InterfaceManager.GetPanel<Panel_Inventory>()?.IsEnabled() != true)
                return true;
            var hand = core._rightPhysicalGrab.NativeEquippedItem == gear ? core._rightPhysicalGrab : core._leftPhysicalGrab;
            // Inventory starts an animated native stow before the VR panel takes ownership.
            // Suppress only that entry for the exact light still physically held on the opening edge.
            return hand.NativeEquippedItem != gear || !hand.NativeGripLatched || !core.OwnsP5LightEquipmentPanel(hand,gear);
        }
        catch { return true; }
    }

    private bool OwnsP5LightEquipmentPanel(PhysicalHandGrabState hand, GearItem gear)
    {
        try
        {
            if (!_sessionStarted || _inspectModeActive || !gear.m_InPlayerInventory || hand.HeldItem != null
                || hand.NativeReleasePending || !(hand.Right ? _rightControllerTracked : _leftControllerTracked)
                || !(hand.Right ? _rightGripButton.Held : _leftGripButton.Held))
                return false;
            // TLD 2.60 can return from Inventory to ActionsRadial. Both native
            // equipment selectors leave this held Gear under PlayerManager.
            if (InterfaceManager.GetPanel<Panel_Inventory>()?.IsEnabled() == true
                || InterfaceManager.GetPanel<Panel_ActionsRadial>()?.IsEnabled() == true)
            {
                _p5InventoryLight = gear;
                return true;
            }
            if (_p5InventoryLight != gear) return false;
            // The input loop can still see the previous overlay on the frame
            // after the selector closes. Defer only until the next world-input tick.
            foreach (var state in _vrMenuPanels)
                if (state.Panel != null && state.IsOpen) { _p5InventoryLight = null; return false; }
            return true;
        }
        catch { return false; }
    }

    private void ClearP5LanternFuelHud()
    {
        // These are independent display-only copies. Never restore native widget
        // leases here: the existing ammunition owner already holds that lease.
        foreach(var d in _p5LampFuelDisplays.Values)if(d.Piece?.Root!=null)UnityEngine.Object.Destroy(d.Piece.Root);
        _p5LampFuelDisplays.Clear();_p5LampFuelFault=false;
    }
    private void UpdateP5LanternFuelHud(Panel_HUD native,Transform head,bool gameplay)
    {
        if(_p5LampFuelFault)return;
        try{
            var popup=native?.m_EquipItemPopup;var source=popup?.m_ObjectDuration;var nativeFill=popup?.m_SpriteFillDuration;
            foreach(var hand in new[]{_leftPhysicalGrab,_rightPhysicalGrab}){
                var gear=hand.NativeEquippedItem??hand.HeldItem;var lamp=gear?.m_KeroseneLampItem;
                var torch=gear?.m_TorchItem;
                var right=hand.Right;_p5LampFuelDisplays.TryGetValue(right,out var d);
                if(!gameplay||head==null||(lamp==null && torch==null)||source==null||nativeFill==null||!(right?_rightControllerTracked:_leftControllerTracked)){
                    if(d?.Piece?.Root!=null)d.Piece.Root.SetActive(false);continue;
                }
                if(d==null||d.SourceId!=SafeInstanceId(source)||d.NativeFill!=nativeFill||d.Fill==null||d.Piece.Root==null){
                    if(d!=null){
                        if(d.Piece.Root!=null){d.Piece.Root.SetActive(false);UnityEngine.Object.Destroy(d.Piece.Root);}
                        _p5LampFuelDisplays.Remove(right);
                    }
                    var piece=BindP5NativePiece("Lantern-Fuel-"+(right?"right":"left"),source.transform,Vector2.zero,.10f,null,new UIWidget[]{nativeFill});
                    if(piece==null)continue;
                    int index=Array.FindIndex(piece.SourceWidgets,w=>w==nativeFill);
                    var fill=index<0?null:piece.Widgets[index].TryCast<UISprite>();
                    if(fill==null){UnityEngine.Object.Destroy(piece.Root);throw new InvalidOperationException("Original native Lantern duration sprite not mapped");}
                    // Original authored background/fill and atlas. Adapt only track
                    // thickness and contrast. The original inactive numeric label stays inactive.
                    // No native panel/source is activated, reparented or altered.
                    for(int i=0;i<piece.Widgets.Length;i++){
                        if(piece.Widgets[i].TryCast<UILabel>()!=null)piece.Widgets[i].enabled=false;
                        FitHandTrack(piece.Widgets[i].TryCast<UISprite>(),piece.SourceWidgets[i].TryCast<UISprite>(),i==index);
                    }
                    d=new P5LanternFuelDisplay{Right=right,Piece=piece,Fill=fill,NativeFill=nativeFill,SourceId=SafeInstanceId(source)};
                    _p5LampFuelDisplays[right]=d;
                }
                if(d.Gear!=gear||Time.unscaledTime>=d.NextRead){
                    d.Gear=gear;d.NextRead=Time.unscaledTime+.1f;
                    if (torch!=null) {
                    // GetBurnProgress is elapsed / lifetime (installed 2.61).
                    d.Capacity=torch.m_BurnLifetimeMinutes;
                    d.Fuel=torch.IsBurnedOut()?0f:Mathf.Max(0f,d.Capacity-torch.m_ElapsedBurnMinutes);
                } else {
#if WINTERMUTE
                    d.Fuel=lamp.m_CurrentFuelLiters;d.Capacity=lamp.m_MaxFuelLiters;
#else
                    d.Fuel=lamp.m_CurrentFuelLiters.ToQuantity(1f);d.Capacity=lamp.m_MaxFuel.ToQuantity(1f);
#endif
                }
                    d.Fraction=d.Capacity>0?Mathf.Clamp01(d.Fuel/d.Capacity):0;
                    // Exact installed EquipItemPopup.SetFillDurationAmount
                    // native6740B0: authored end margins surround native fraction.
                    float edge=popup.m_SpriteFillDurationOffset;
                    d.Fill.fillAmount=Mathf.Clamp01(edge+(1f-2f*edge)*d.Fraction);
                }
                var controller=right?_rightControllerAnchor:_leftControllerAnchor;
                if(controller==null){d.Piece.Root.SetActive(false);continue;}
                var position=HandReadout(head,controller,right);
                var rotation=Quaternion.LookRotation(position-head.position,Vector3.up);var scale=HandGaugeWidth/d.Piece.Width;
                d.Piece.Root.transform.localScale=Vector3.one*scale;
                d.Piece.Root.transform.SetPositionAndRotation(position-rotation*(d.Piece.BoundsCentre*scale),rotation);
                d.Piece.Root.SetActive(true);
            }
        }catch(Exception e){
            foreach(var d in _p5LampFuelDisplays.Values)if(d.Piece?.Root!=null)d.Piece.Root.SetActive(false);
            _p5LampFuelFault=true;LoggerInstance.Warning($"P5-LANTERN-FUEL optional display disabled: {e.GetType().Name}:{e.Message}");
        }
    }
}
