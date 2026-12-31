#if !WINTERMUTE
using Il2Cpp;
using UnityEngine.Rendering;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // No original sector is reassigned. Only an unbound, hidden centre on
    // this specific native page is eligible. A future binding wins.
    private float furnishRequestUntil=-1, junkHeldAt=-1;
    private Transform furnishContext;
    private int furnishBackFrame=-1;
    private bool furnishUnavailable, furnishWaitForRelease, leaveRoom, tidyRoom;
    private UIWidget[] furnishDesktopKeys, junkKeys=Array.Empty<UIWidget>();
    private Il2CppSystem.Action toggleRoom;
    private RadialMenuArm roomArm;
    private P5HudText tidyHint;
    private Texture2D tidyKey;
    private string tidyTitle;
    private static bool CanClearRoom()=>GameManager.GetJunkManager()?.CanClearJunk()==true;

    private string HoldA() => HudWords.Tag switch
    {
        "de-DE"=>"A halten", "ru-RU"=>"Удерж. A", "fr-FR"=>"Maintenir A",
        "ja-JP"=>"A 長押し", "ko-KR"=>"A 길게 누르기", "zh-CN"=>"长按 A",
        "zh-TW"=>"按住 A", "sv-SE"=>"Håll A", "nb-NO"=>"Hold A",
        "tr-TR"=>"A basılı tut", "es-ES"=>"Mantén A", "pt-PT" or "pt-BR"=>"Segure A",
        "nl-NL"=>"Houd A vast", "fi-FI"=>"Pidä A", "it-IT"=>"Tieni premuto A",
        "pl-PL"=>"Przytrzymaj A", "uk-UA"=>"Утримуйте A", _=>"Hold A"
    };

    private string FurnishLabel() => HudWords.Tag switch
    {
        "de-DE"=>"Einrichten", "ru-RU"=>"Обустройство", "fr-FR"=>"Aménager",
        "ja-JP"=>"模様替え", "ko-KR"=>"은신처 꾸미기", "zh-CN"=>"布置安全屋",
        "zh-TW"=>"布置安全屋", "sv-SE"=>"Inred", "nb-NO"=>"Innred",
        "tr-TR"=>"Düzenle", "es-ES"=>"Decorar", "pt-PT" or "pt-BR"=>"Decorar",
        "nl-NL"=>"Inrichten", "fi-FI"=>"Sisusta", "it-IT"=>"Arreda",
        "pl-PL"=>"Urządź", "uk-UA"=>"Облаштування", _=>"Customize"
    };


    private string EndRoomLabel()=>HudWords.Tag switch
    {
        "de-DE"=>"Einrichten beenden", "ru-RU"=>"Завершить обустройство", "fr-FR"=>"Terminer l’aménagement",
        "ja-JP"=>"模様替えを終了", "ko-KR"=>"꾸미기 종료", "zh-CN"=>"结束布置", "zh-TW"=>"結束佈置",
        "sv-SE"=>"Avsluta inredning", "nb-NO"=>"Avslutt innredning", "tr-TR"=>"Düzenlemeyi bitir",
        "es-ES"=>"Terminar de decorar", "pt-PT" or "pt-BR"=>"Concluir decoração", "nl-NL"=>"Inrichten afsluiten",
        "fi-FI"=>"Lopeta sisustus", "it-IT"=>"Termina arredamento", "pl-PL"=>"Zakończ urządzanie",
        "uk-UA"=>"Завершити облаштування", _=>"Finish customizing"
    };

    private static bool RoomAvailable()
    {
        if (!SafehouseManager.FeatureEnabled) return false;
        return GameManager.GetSafehouseManager()?.InCustomizableSafehouse()==true;
    }

    private static void AddRoomActions(Panel_ActionsRadial __instance)
    {
        var c=Instance;
        if(c==null || c.furnishUnavailable || c._handRadialSide!=-1 || !c._sessionFocused ||
            !c._handRadialHasOrigin || c._handRadialHasOtherPanel) return;
        try { c.FillRoomWheel(__instance); }
        catch(Exception ex) { c.LoggerInstance.Warning("Optional room wheel: "+ex.Message); }
    }

    private void FillRoomWheel(Panel_ActionsRadial panel)
    {
        roomArm=null;junkHeldAt=-1;tidyTitle=null;
        if(!RoomAvailable())return;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || pm.m_ObjectToPlace || pm.IsActionInProgress)return;
        var arms=panel.m_RadialArms;
        if(arms==null || arms.Length!=9)return;
        var arm=arms[8];
        const string icon="ico_SafehouseCustomization";
        if(!arm || arm.m_RadialArmEnabled || arm.m_GearItem || arm.m_Callback!=null ||
           arm.m_GearCallback!=null || !arm.IsEmpty() || !string.IsNullOrEmpty(arm.m_NameWhenHoveredOver) ||
           arm.m_Sprite?.atlas?.GetSprite(icon)==null)return;
        var edit=GameManager.GetSafehouseManager().IsCustomizing();
        toggleRoom??=(Il2CppSystem.Action)(Action)(()=>{});
        var style=panel.m_FireRadialInfo;
        var info=new Panel_ActionsRadial.RadialInfo {
            m_RadialElement=Panel_ActionsRadial.RadialType.Crafting,
            m_SpriteName=icon,m_SpriteNameHover=icon,m_PixelSize=new Vector2(59,59),
            m_IconActiveColor=style.m_IconActiveColor,m_IconActiveHoverColor=style.m_IconActiveHoverColor
        };
        arm.SetRadialInfo(info,toggleRoom,false,false);
        arm.m_NameWhenHoveredOver=edit?EndRoomLabel():FurnishLabel();
        arm.SetEnabled(true);arm.SetHoverColor(false);
        roomArm=arm;
        if(edit && CanClearRoom())
           tidyTitle=_p5SpatialNativeHud?.m_SafehouseClearJunkIndicator?.m_ButtonPrompt?.m_KeyboardActionLabel?.text;
    }

    private bool ConfirmRoomArm(Panel_ActionsRadial panel, RadialMenuArm arm)
    {
        if(_handRadialSide!=-1 || !roomArm || arm!=roomArm || panel.m_Queue?.Count!=2 ||
           arm.m_Sprite?.spriteName!="ico_SafehouseCustomization")return false;
        // FinishRadialInput has already admitted the normal trigger or
        // release confirmation on this exact native centre arm.
        QueueRoomAction(false);
        return true;
    }

    private void QueueRoomAction(bool tidy)
    {
        try {
            if(!_sessionFocused || !_leftControllerTracked || !_handRadialHasOrigin || _handRadialSide!=-1 ||
                _handRadialHasOtherPanel || !_p5SpatialNativeHud || !RoomAvailable())return;
            var panel=InterfaceManager.GetPanel<Panel_ActionsRadial>();
            if(!panel || panel.m_Queue?.Count!=2 || !panel.IsEnabled())return;
            leaveRoom=GameManager.GetSafehouseManager().IsCustomizing();
            if(tidy && (!leaveRoom || !CanClearRoom()))return;
            tidyRoom=tidy;
            furnishContext=_p5SpatialNativeHud.transform;
            furnishWaitForRelease=_leftSecondaryButton.Held;
            furnishRequestUntil=Time.unscaledTime+1.5f;
            _radialRelease=_radialKeepSubmenu=false;
            panel.Enable(false);
        }catch(Exception e){furnishRequestUntil=-1;LoggerInstance.Warning("Room selection: "+e.Message);}
    }

    private CommandBuffer roomContours;
    private Camera contourEye;
    private bool roomColourFault;
    private void DetachRoomEdges(){
        try{
            if(contourEye && roomContours!=null && IsP3BreathCommandAttached(contourEye,CameraEvent.AfterImageEffects,roomContours))
                contourEye.RemoveCommandBuffer(CameraEvent.AfterImageEffects,roomContours);
        }catch{}
        contourEye=null;roomContours=null;
    }
    private void ShowRoomEdges(bool spatial){
        if(roomColourFault)return;
        try{
            var room=spatial ? GameManager.GetSafehouseManager():null;
            var cmd=room && room.IsCustomizing()?room.m_CommandBuffer:null;
            if(roomContours!=null && (cmd==null || contourEye!=_xrWorldCamera ||
                GetP3BreathCommandBufferNativeHandle(cmd)!=GetP3BreathCommandBufferNativeHandle(roomContours)))
                DetachRoomEdges();
            if(cmd==null || roomContours!=null || !_xrWorldCamera)return;
            // Native MaybeInitializeCommandBuffer attaches at event 19. Borrow,
            // never copy, re-colour, clear, release or change the native owner.
            const CameraEvent evt=CameraEvent.AfterImageEffects;
            if(!IsP3BreathCommandAttached(GameManager.GetMainCamera(),evt,cmd) ||
               IsP3BreathCommandAttached(_xrWorldCamera,evt,cmd))return;
            _xrWorldCamera.AddCommandBuffer(evt,cmd);
            roomContours=cmd;contourEye=_xrWorldCamera;
        }catch{DetachRoomEdges();roomColourFault=true;}
    }
    private void ClearFurnishPrompt()
    {
        DetachRoomEdges();roomColourFault=false;
        furnishDesktopKeys=null;
        junkKeys=Array.Empty<UIWidget>();
        furnishRequestUntil=junkHeldAt=-1;
        furnishContext=null;roomArm=null;
        if(tidyHint?.Root!=null) UnityEngine.Object.Destroy(tidyHint.Root);
        tidyHint=null;
        if(tidyKey)UnityEngine.Object.Destroy(tidyKey);
        tidyKey=null;
        furnishUnavailable=furnishWaitForRelease=false;
    }

    private void UpdateFurnishPrompt(Panel_HUD hud,Transform head,bool spatial,bool modal)
    {
        ShowRoomEdges(spatial);
        if(furnishUnavailable)return;
        try
        {
            if (furnishDesktopKeys==null && hud.m_SafehouseRoot)
                furnishDesktopKeys=hud.m_SafehouseRoot.GetComponentsInChildren<UILabel>(true)
                    .Where(x=>x.name=="KeyboardLabel" || x.name=="GamepadLabel").Cast<UIWidget>().ToArray();
            foreach(var key in furnishDesktopKeys??Array.Empty<UIWidget>())
                if (key && (!spatial || key.enabled)) LeaseP5HudWidget(key,spatial);

            bool editing=spatial && !modal && GameManager.GetPlayerManagerComponent()?.GetControlMode()==PlayerControlMode.SafehouseCustomization;
            // This timed R prompt is a sibling of SafehouseRoot. Suppress
            // only its desktop graphics. Do not disable the timer or owner.
            var junk=hud.m_SafehouseClearJunkIndicator?.m_ButtonPrompt;
            if (junkKeys.Length==0 && junk)
                junkKeys=junk.GetComponentsInChildren<UIWidget>(true).ToArray();
            foreach (var item in junkKeys)
                if (item && (!editing || item.enabled)) LeaseP5HudWidget(item,editing);

            // A destructive command requires an uninterrupted hold while its
            // real native sector remains selected. Opening/closing never clears.
            if(!HandRadialOwnsOverlay)roomArm=null;
            bool show=roomArm && _handRadialSide==-1 && !_handRadialHasOtherPanel && _handRadialSector<0 &&
                _handRadialHasOrigin && !string.IsNullOrWhiteSpace(tidyTitle) && _sessionFocused &&
                _rightControllerTracked && _leftControllerTracked && roomArm.gameObject.activeInHierarchy &&
                roomArm.m_Sprite?.spriteName=="ico_SafehouseCustomization";
            if(show && tidyHint==null){
                tidyHint=CreateP5HudText("TLDVR-Room-Clear",760,100,35);
                if(tidyHint!=null){
                    tidyHint.Label.text=HoldA().Replace("A","").Trim();
                    tidyKey=AddActionKey(tidyHint,true);
                    var button=tidyHint.Root.transform.Find("Right A");
                    if(button){
                        button.localPosition+=new Vector3(30f,-19f,0f);
                        button.localScale=Vector3.one*.91f;
                    }
                    tidyHint.Label.text=tidyTitle+"\n      "+tidyHint.Label.text;
                }
            }
            if(tidyHint?.Root!=null){
                tidyHint.Root.SetActive(show);
                if(show){
                    var tr=tidyHint.Root.transform;
                    var size=_handRadial.transform.localScale.x;
                    tr.SetPositionAndRotation(wheelHome+wheelFacing*new Vector3(.007f,.241f,0)*size,wheelFacing);
                    tr.localScale=Vector3.one*(size*.00055f);
                }
            }
            if(!show || !_rightPrimaryButton.Held || tidyHint?.Root==null)
            {junkHeldAt=-1;return;}
            if(_rightPrimaryButton.PressedThisFrame)junkHeldAt=Time.unscaledTime;
            if(junkHeldAt>=0 && Time.unscaledTime-junkHeldAt>=1f){
                junkHeldAt=-1;QueueRoomAction(true);
            }
        }
        catch(Exception ex)
        {
            furnishUnavailable=true; junkHeldAt=-1;
            foreach(var item in junkKeys)if(item)LeaseP5HudWidget(item,false);
            foreach(var key in furnishDesktopKeys??Array.Empty<UIWidget>())if(key)LeaseP5HudWidget(key,false);
            LoggerInstance.Warning("Room display: "+ex.Message);
        }
    }

    private void UpdateFurnishAction(bool gameplay)
    {
        if(furnishRequestUntil<0 && !_rightSecondaryButton.PressedThisFrame)return;
        try
        {
            if(!_sessionFocused || _p5WristCalibrationActive || _inspectModeActive || (_handRadialSide!=0 && _handRadialHasOtherPanel))
            {furnishRequestUntil=-1;return;}
            if(!gameplay || HandRadialOwnsOverlay || IsModalWorldInteractionUiActive())return;
            var player=GameManager.GetPlayerManagerComponent();
            if(!player || player.IsActionInProgress)return;
            var mode=player.GetControlMode();
            if(_rightSecondaryButton.PressedThisFrame && mode==PlayerControlMode.SafehouseCustomization &&
                !IsNativeSurvivalPlacement(player) && !player.m_ObjectToPlace && furnishBackFrame!=Time.frameCount)
            {
                furnishBackFrame=Time.frameCount;
                furnishRequestUntil=-1;
                InputManager.ExecuteSafehouseCustomizeAction();
                return;
            }
            if(furnishRequestUntil<0)return;
            bool valid=furnishRequestUntil>=Time.unscaledTime && furnishContext && _p5SpatialNativeHud &&
                _p5SpatialNativeHud.transform==furnishContext;
            furnishRequestUntil=-1;
            if (!valid || !RoomAvailable() || player.m_ObjectToPlace ||
                mode!=(leaveRoom?PlayerControlMode.SafehouseCustomization:PlayerControlMode.Normal))return;
            if(!tidyRoom)InputManager.ExecuteSafehouseCustomizeAction();
            else if(leaveRoom && CanClearRoom())InputManager.ExecuteReloadAction();
        }
        catch(Exception e)
        {
            furnishRequestUntil=-1;
            LoggerInstance.Warning("Room action: "+e.Message);
        }
    }
}
#endif
