#if !STORY && !WINTERMUTE
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Keep the native inspection and its buttons active. Some of them are
    // also action eligibility checks in PlayerManager.
    // A meal on a bare plate is a real world item. During inspection the
    // game may switch just its graphics children to the inspection layer.
    // Moving such children leaves the visual offset from both plate and hand.
    private sealed class PlateLook(CookingSlot slot,GearItem carrier,GearItem food)
    {
        internal readonly CookingSlot Slot=slot;
        internal readonly GearItem Carrier=carrier,Food=food;
        internal readonly Transform Parent=food.transform.parent;
        internal readonly Vector3 Local=food.transform.localPosition,Size=food.transform.localScale;
        internal readonly Quaternion Rotation=food.transform.localRotation;
        internal readonly Dictionary<int,(Transform Node,Transform Parent,Vector3 Position)> Shifted=new();
    }
    private PlateLook plateLook;

    private void CheckPlateLook()
    {
        var look=plateLook;
        if(look==null)return;
        try{
            var pm=GameManager.GetPlayerManagerComponent();
            if(pm && pm.m_InspectModeActive)return;
            plateLook=null;
            // Do not allow the 50 ms cached presentation poll to move the
            // object again on the first frame after the native put-back.
            _nextInspectModeCheckAt=0;
            var slot=look.Slot;
            var food=look.Food;
            if(!slot || !slot.isActiveAndEnabled || !slot.m_GearPlacePoint ||
               !look.Carrier || !food || food.m_InPlayerInventory || IsGearOwnedByEitherVrHand(food) ||
               slot.m_GearPlacePoint.GetPlacedGear()!=look.Carrier)return;
            var pot=look.Carrier.m_CookingPotItem;
            if(!pot || !pot.IsDummyPot() || pot.m_GearItemBeingCooked!=food || pot.m_IsBeingInspected)return;
            var tr=food.transform;
            if(tr.parent!=look.Parent)return;
            foreach(var part in look.Shifted.Values)
                if(part.Node && part.Node.parent==part.Parent && part.Node.IsChildOf(tr))
                    part.Node.localPosition=part.Position;
            tr.localScale=look.Size;
            tr.localRotation=look.Rotation;
            tr.localPosition=look.Local;
        }catch(Exception e){
            plateLook=null;
            LoggerInstance.Warning("Cooked item return: "+e.GetType().Name);
        }
    }

    private void BeforePlateInteraction(CookingSlot slot,GearItem carrier)
    {
        plateLook=null;
        if(!carrier || !carrier.m_CookingPotItem || !carrier.m_CookingPotItem.IsDummyPot())return;
        var food=carrier.m_CookingPotItem.m_GearItemBeingCooked;
        if(food && !food.m_InPlayerInventory && !IsGearOwnedByEitherVrHand(food))
            plateLook=new PlateLook(slot,carrier,food);
    }
    private P5HudText mealChoices;
    private readonly List<(UIWidget Widget,float Alpha)> mealGlyphs=new();
    private bool mealFailed;
    private bool NativeMeal(out Panel_HUD hud)
    {
        hud=null;
        if(!handTrial || viewOnly || !_inspectModeActive || !_inspectModePrompts)return false;
        hud=_p5SpatialNativeHud?_p5SpatialNativeHud:InterfaceManager.GetPanel<Panel_HUD>();
        if(!hud)return false;
        var pm=GameManager.GetPlayerManagerComponent();
        return pm && pm.IsInspectModeActive() && pm.m_CookingPotItem && pm.m_CookingPotItem.m_IsBeingInspected;
    }
    private void EndMealChoices()
    {
        if(mealChoices?.Root)FreePackObject(mealChoices.Root);
        mealChoices=null;
        foreach(var row in mealGlyphs)if(row.Widget)row.Widget.alpha=row.Alpha;
        mealGlyphs.Clear();
    }
    private void ShowMealChoices()
    {
        if(mealFailed)return;
        try{
            if(!NativeMeal(out var hud)){
                if(mealChoices!=null)EndMealChoices();
                return;
            }
            if(mealChoices==null){
                mealChoices=CreateP5HudText("TLDVR-CookingActions",1080,115,44,hud.m_InspectMode_Title);
                if(mealChoices==null)return;
                foreach(var line in _inspectModePrompts.GetComponentsInChildren<UIWidget>(true))
                    if(line)mealGlyphs.Add((line,line.alpha));
                mealChoices.Root.transform.localScale=Vector3.one*.00031f;
            }
            var root=mealChoices.Root.transform;
            root.SetPositionAndRotation(_inspectAnchorPosition+_inspectAnchorRotation*new Vector3(0,-.139f,-.044f),_inspectAnchorRotation);
            // The pickup presenter can hide the original Take / Back objects.
            // Their localized strings still describe TLD's two basic actions.
            bool german=Localization.Language=="German";
            string Choice(UILabel source,string fallback)=>source && !string.IsNullOrWhiteSpace(source.text)?
                source.text.Trim():fallback;
            var equip=hud.m_InspectMode_Equip;
            var optional=equip && equip.gameObject.activeInHierarchy && !string.IsNullOrWhiteSpace(equip.text)?
                "       X   "+equip.text.Trim():"";
            var text="A   "+Choice(hud.m_InspectMode_Take,german?"Nehmen":"Take")+optional+
                "       B   "+Choice(hud.m_InspectMode_PutBack,german?"Zurücklegen":"Put back");
            PackText(mealChoices,text);
            foreach(var entry in mealGlyphs)if(entry.Widget)entry.Widget.alpha=0;
        }catch(Exception e){
            mealFailed=true;EndMealChoices();
            LoggerInstance.Warning("Cookware prompts kept native "+e.GetType().Name);
        }
    }
    private static void CookingAction(ref bool __result)
    {
        var c=Instance;
        if(__result || c==null || !c._sessionFocused || c.mealChoices==null)return;
        if(c._leftPrimaryButton.PressedThisFrame && c.NativeMeal(out var hud) &&
           hud.m_InspectMode_Equip && hud.m_InspectMode_Equip.gameObject.activeInHierarchy)__result=true;
    }
}
#endif