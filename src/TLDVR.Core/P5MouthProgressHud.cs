using UnityEngine;
using Il2Cpp;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private P5NativeHudPiece _p5NativeMouthProgressPiece;
    private Panel_GenericProgressBar mealPanel;
    private IntPtr mealCallback;
    private float mealFromWheel=-100;
    private bool mealVisible;
    private int mealHideUntil=-1;
    private bool SuppressMealLegend {
        get {
            if(Time.frameCount>mealHideUntil)return false;
            var live=mealPanel ? mealPanel : InterfaceManager.GetPanel<Panel_GenericProgressBar>();
            return !live || !live.IsEnabled() || live.m_handler?.Pointer==mealCallback;
        }
    }
    private bool IsMealPanel(Transform panel)
    {
        if(panel==null || panel.name!="Panel_GenericProgressBar")return false;
        var bar=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        if(!bar || bar.transform!=panel || !bar.IsEnabled())return false;
        var callback=bar.m_handler?.Pointer??IntPtr.Zero;
        if(callback==IntPtr.Zero)return false;
        if(mealPanel==bar && callback==mealCallback)return true;
        var player=GameManager.GetPlayerManagerComponent();
        if(player==null || viewOnly)return false;
        var owner=bar.m_handler.Target;
        bool study=CharcoalItem.m_CharcoalItemInUseForSurvey!=null || owner?.TryCast<CharcoalItem>()!=null || owner?.TryCast<ResearchItem>()!=null ||
            (owner?.TryCast<Panel_Inventory_Examine>() is { } examine && examine.m_GearItem?.m_ResearchItem!=null);
        // The native actor and progress owner identify a real consume task
        // irrespective of whether Use originated in inventory, radial or hand.
        bool consuming=player.m_FoodItemEaten || player.m_WaterSourceToDrinkFrom || player.m_FirstAidItemUsed;
        bool nativeConsume=consuming && (owner?.TryCast<PlayerManager>()==player ||
            player.IsActionInProgress || (_p5MouthHand!=null && IsP5NativeMouthActionActive()) ||
            Time.unscaledTime-mealFromWheel<=1.5f);
        if(!study && !nativeConsume)return false;
        mealPanel=bar;mealCallback=callback;mealFromWheel=-100;
        return true;
    }
    private bool MealProgressActive => mealVisible && mealPanel &&
        mealPanel.IsEnabled() && mealPanel.m_handler?.Pointer==mealCallback;
    private bool MealInWorld => MealProgressActive && !_menuWasOpen;
    private int mealMenuCancelFrame=-1;
    private bool ReadMeal()
    {
        try{
            var bar=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
            if(bar && IsMealPanel(bar.transform)){
                if(mealVisible && _menuWasOpen && _sessionFocused && _rightSecondaryButton.PressedThisFrame)
                    TryCancelMeal();
                return true;
            }
        }catch{}
        mealPanel=null;mealCallback=IntPtr.Zero;windingTreatment=IntPtr.Zero;
        return false;
    }
    private bool TryCancelMeal()
    {
        if(!MealProgressActive || !mealPanel.CanUserCancelAction())return false;
        if(mealMenuCancelFrame!=Time.frameCount){
            mealMenuCancelFrame=Time.frameCount;
            mealPanel.MarkForCancel();
        }
        return true;
    }

    private bool ClickMealBack(GameObject hovered,Vector2 pixel)
    {
        if(!mealVisible || !_menuWasOpen || !MealProgressActive)return false;
        try{
            if(_mealBackButton && _mealBackButton.activeInHierarchy){
                if(hovered && (hovered==_mealBackButton || hovered.transform.IsChildOf(_mealBackButton.transform)))
                    return TryCancelMeal();
                // NGUI can leave the label visible while the inventory collider
                // is disabled. Only accept hits inside that visible button.
                var label=_mealBackLabel ? _mealBackLabel : _mealBackButton.GetComponentInChildren<UILabel>();
                if(!label || !label.isActiveAndEnabled || label.finalAlpha<=.01f)return false;
                var camera=NGUITools.FindCameraForLayer(label.gameObject.layer);
                if(!camera)return false;
                var corners=label.worldCorners;
                var a=camera.WorldToScreenPoint(corners[0]);
                var b=camera.WorldToScreenPoint(corners[2]);
                float margin=Mathf.Min(Screen.height*.012f,12f);
                if(Mathf.Abs(pixel.x-(a.x+b.x)*.5f)<=Mathf.Abs(a.x-b.x)*.5f+margin &&
                   Mathf.Abs(pixel.y-(a.y+b.y)*.5f)<=Mathf.Abs(a.y-b.y)*.5f+margin)
                    return TryCancelMeal();
            }else if(mealCancel?.Root && mealCancel.Root.activeInHierarchy && _rightControllerAimAnchor){
                var plane=mealCancel.Root.transform;
                var ray=new Ray(_rightControllerAimAnchor.position,_rightControllerAimAnchor.forward);
                if(new Plane(plane.forward,plane.position).Raycast(ray,out var distance)){
                    var local=plane.InverseTransformPoint(ray.GetPoint(distance));
                    if(Mathf.Abs(local.x)<=210 && Mathf.Abs(local.y)<=30)return TryCancelMeal();
                }
            }
        }catch{ /* A missing visual must not block native input. */ }
        return false;
    }

    private Panel_Inventory _mealBackInventory;
    private GameObject _mealBackButton;
    private GenericButtonMouseSpawner _mealBackSpawner;
    private UILabel _mealBackLabel;
    private string _mealBackOriginalLoc,_mealBackOriginalText;
    private bool _mealBackOriginalActive;
    private static bool InventoryBackWhileConsuming(Panel_Inventory __instance)
    {
        var c=Instance;
        if(c==null || !c.MealProgressActive || !c._menuWasOpen ||
           c._mealBackInventory!=__instance || !c.mealPanel.CanUserCancelAction())return true;
        c.TryCancelMeal();
        return false;
    }
    private void RestoreInventoryCancelButton(){
        try{
            if(_mealBackSpawner){
                if(!string.IsNullOrEmpty(_mealBackOriginalLoc))_mealBackSpawner.SetLocID(_mealBackOriginalLoc);
                else{
                    _mealBackSpawner.m_LocID=_mealBackOriginalLoc;
                    if(!string.IsNullOrEmpty(_mealBackOriginalText))_mealBackSpawner.SetText(_mealBackOriginalText);
                }
            }
            if(_mealBackLabel)_mealBackLabel.text=_mealBackOriginalText;
            if(_mealBackButton && (!_mealBackInventory || !_mealBackInventory.IsEnabled()))
                _mealBackButton.SetActive(_mealBackOriginalActive);
        }catch{}
        _mealBackInventory=null;_mealBackButton=null;_mealBackSpawner=null;
        _mealBackLabel=null;_mealBackOriginalLoc=null;_mealBackOriginalText=null;
    }
    private bool PlaceInventoryCancelButton()
    {
        try{
            var inventory=InterfaceManager.GetPanel<Panel_Inventory>();
            if(!inventory || !inventory.IsEnabled() || !mealPanel || !mealPanel.CanUserCancelAction()){
                RestoreInventoryCancelButton();return false;
            }
            var back=inventory.m_MouseButtonBack ? inventory.m_MouseButtonBack : inventory.m_ButtonBack;
            if(!back){RestoreInventoryCancelButton();return false;}
            bool newButton=_mealBackButton!=back;
            if(newButton){
                RestoreInventoryCancelButton();
                _mealBackInventory=inventory;_mealBackButton=back;_mealBackOriginalActive=back.activeSelf;
                if(!back.activeSelf)back.SetActive(true);
                _mealBackSpawner=back.GetComponent<GenericButtonMouseSpawner>() ??
                    back.GetComponentInChildren<GenericButtonMouseSpawner>(true);
                _mealBackOriginalLoc=_mealBackSpawner?.m_LocID;
                _mealBackLabel=back.GetComponentsInChildren<UILabel>(true)
                    .FirstOrDefault(label=>label && !string.IsNullOrEmpty(label.text));
                _mealBackOriginalText=_mealBackLabel?.text;
                if(!_mealBackSpawner && !_mealBackLabel){RestoreInventoryCancelButton();return false;}
                if(_mealBackSpawner)_mealBackSpawner.SetLocID("GAMEPLAY_Cancel");
            }
            // Reuse the native Backpack back-button position, artwork and
            // raycast collider. The native OnBack callback now cancels the
            // actual action until its own progress ends.
            bool needsEnable=newButton || !back.activeSelf;
            if(!back.activeSelf)back.SetActive(true);
            if(_mealBackSpawner){
                if(_mealBackSpawner.m_LocID!="GAMEPLAY_Cancel")_mealBackSpawner.SetLocID("GAMEPLAY_Cancel");
                if(needsEnable || !_mealBackSpawner.m_SpawnedObject || !_mealBackSpawner.m_SpawnedObject.activeSelf)
                    _mealBackSpawner.EnableMouseButton(true);
            }else if(_mealBackLabel)_mealBackLabel.text=Localization.Get("GAMEPLAY_Cancel");
            return back.activeInHierarchy;
        }catch{RestoreInventoryCancelButton();return false;}
    }
    private Transform _p5MouthCancelLegend;
    private P5HudText mealCancel;
    private Texture2D mealCancelDisc;
    private readonly List<P5HudWidgetLease> _p5MouthCancelWidgets=new();
    // The head-relative reading plane is shared by the three held food actions.
    private const float HeldFoodProgressWidth=.138f;
    private static Vector3 HeldFoodProgressPoint(Transform head)=>head.TransformPoint(new Vector3(0f,0f,.80f));

    private bool HeldTinOnMealPanel()
    {
        if(pendingTin is not {Research:false,OpeningFinished:false} tin || !tin.Tin ||
           !mealPanel || !mealPanel.IsEnabled() || iceProgress?.Root?.activeInHierarchy==true)return false;
        var player=GameManager.GetPlayerManagerComponent();
        return player && player.m_FoodItemOpened==tin.Tin && mealPanel.m_handler?.Pointer==mealCallback;
    }

    private bool HasP5SpatialMouthProgress()=>MealInWorld;
    private void ClearP5MouthProgressHud()
    {
        RestoreInventoryCancelButton();
        foreach(var lease in _p5MouthCancelWidgets)if(lease.Widget!=null)lease.Widget.enabled=lease.Enabled;
        _p5MouthCancelWidgets.Clear();_p5MouthCancelLegend=null;
        if(mealCancel?.Root)UnityEngine.Object.Destroy(mealCancel.Root);
        if(mealCancelDisc)UnityEngine.Object.Destroy(mealCancelDisc);
        mealCancel=null;mealCancelDisc=null;
        DestroyP5NativePiece(_p5NativeMouthProgressPiece);_p5NativeMouthProgressPiece=null;
    }

    private static void ReleaseP5MouthMenuObject(ref GameObject owned, bool wasActive)

    {

        if (owned != null) owned.SetActive(wasActive);

        owned = null;

    }



    private static void HideP5MouthMenuObject(GameObject current, ref GameObject owned, ref bool wasActive)

    {

        if (current != owned)

        {

            ReleaseP5MouthMenuObject(ref owned, wasActive);

            owned = current;

            wasActive = current != null && current.activeSelf;

        }

        if (owned != null) owned.SetActive(false);

    }



    private void UpdateP5MouthProgressHud(Transform head,bool active)
    {
        bool inMenu=MealProgressActive && _menuWasOpen && IsGameObjectActive(_menuQuad);
        var slider = (active||inMenu) && mealPanel!=null?mealPanel.m_Slider:null;
        if (slider == null || head == null)
        {
            RestoreInventoryCancelButton();
            if (SuppressMealLegend && (_p5NativeMouthProgressPiece!=null||mealCancel!=null)) {
                if(_p5NativeMouthProgressPiece?.Root)_p5NativeMouthProgressPiece.Root.SetActive(false);
                if(mealCancel?.Root)mealCancel.Root.SetActive(false);
                foreach(var lease in _p5MouthCancelWidgets)if(lease.Widget)lease.Widget.enabled=false;
                return;
            }
            if (_p5NativeMouthProgressPiece!=null || mealCancel!=null || _p5MouthCancelWidgets.Count>0)ClearP5MouthProgressHud();
            return;
        }
        mealHideUntil=Time.frameCount+4;
        var source=slider.transform;
        if(inMenu){
            // Preserve the actual progress slider on the native menu plane.
            if(_p5NativeMouthProgressPiece!=null){
                DestroyP5NativePiece(_p5NativeMouthProgressPiece);
                _p5NativeMouthProgressPiece=null;
            }
        }else if(_p5NativeMouthProgressPiece?.Source!=source || _p5NativeMouthProgressPiece?.Root==null){
            ClearP5MouthProgressHud();
            // Native run14 identifies ProgressBar_Generic as exactly the
            // original radial fill, back, hourglass and action label. Do not
            // copy the duplicate hunger/thirst status groups or opaque quad.
            _p5NativeMouthProgressPiece=BindP5NativePiece("Mouth action progress",source,Vector2.zero,.08f);
        }
        if(!inMenu && _p5NativeMouthProgressPiece==null)return; // native presentation fails open
        var legend=mealPanel?.m_ButtonLegendContainer?.m_ButtonLegendParent?.transform;
        if(legend!=_p5MouthCancelLegend){
            foreach(var lease in _p5MouthCancelWidgets)if(lease.Widget!=null)lease.Widget.enabled=lease.Enabled;
            _p5MouthCancelWidgets.Clear();_p5MouthCancelLegend=legend;
            if(legend!=null)foreach(var widget in legend.GetComponentsInChildren<UIWidget>(true))
                _p5MouthCancelWidgets.Add(new P5HudWidgetLease{Widget=widget,Enabled=widget.enabled});
        }
        foreach(var lease in _p5MouthCancelWidgets)if(lease.Widget!=null)lease.Widget.enabled=false;
        UpdateP5NoticeBodyFrame(head);
        var facing=_p5NoticeBodyRotation;
        var position=_p5NoticeBodyOrigin+facing*new Vector3(0,-.215f,1.10f);
        float width=.133f;
        // The native treatment panel owns the progress and its artwork.
        var treating=GameManager.GetPlayerManagerComponent()?.m_FirstAidItemUsed;
        if(!inMenu && (treating || (_p5MouthHand!=null && !_p5MouthMedical) || HeldTinOnMealPanel())){
            // Keep the same angular size as the closer display and centre
            // the progress indicator independently of the held object.
            facing=head.rotation;
            position=HeldFoodProgressPoint(head);
            width=HeldFoodProgressWidth;
        }
        if(!inMenu)PositionP5NativePiece(_p5NativeMouthProgressPiece,position,facing,width,true);
        bool showCancel=mealPanel.CanUserCancelAction() && _p5MouthHand==null;
        if(inMenu && showCancel && PlaceInventoryCancelButton())showCancel=false;
        else if(!inMenu || !showCancel)RestoreInventoryCancelButton();
        if(showCancel && mealCancel==null){
            mealCancel=CreateP5HudText("TLDVR-Meal-Cancel",420,56,32);
            if(mealCancel!=null){
                mealCancel.Label.text=Localization.Get("GAMEPLAY_Cancel");
                mealCancelDisc=AddActionKey(mealCancel,false,.8f);
            }
        }
        if(mealCancel?.Root){
            mealCancel.Root.SetActive(showCancel);
            const float scale=.00078f;
            if(inMenu){
                var menu=_menuQuad.transform;
                float menuScale=scale*Mathf.Abs(menu.lossyScale.x)/1.60f;
                mealCancel.Root.transform.SetPositionAndRotation(
                    menu.TransformPoint(new Vector3(.35f,-.41f,-.008f))+menu.right*(28f*menuScale),menu.rotation);
                mealCancel.Root.transform.localScale=Vector3.one*menuScale;
            }else{
                mealCancel.Root.transform.SetPositionAndRotation(position+facing*new Vector3(28f*scale,-.100f,0f),facing);
                mealCancel.Root.transform.localScale=Vector3.one*scale;
            }
        }
    }
}
