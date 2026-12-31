using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private GameObject classicOptionsRoot;
    private bool classicOptionsRootWasActive, classicKeyFocus, classicConfirmHeld, classicWaitMouse;
    private ClassicNavigation classicNavigation;
    private Vector3 classicMouse;
    private int classicOpenedFrame;

    private void OpenClassicOptions(Component panel)
    {
        if(panel is not Panel_OptionsMenu options)return;
        classicOptionsRoot=options.m_BasicMenuRoot;
        if(classicOptionsRoot){
            classicOptionsRootWasActive=classicOptionsRoot.activeSelf;
            classicOptionsRoot.SetActive(false);
        }
        classicOpenedFrame=Time.frameCount;
        classicMouse=Input.mousePosition;
        classicWaitMouse=Input.GetMouseButton(0);
        classicKeyFocus=Utils.IsGamepadActive();
        classicNavigation.WaitForRelease();
        classicConfirmHeld=true;
    }

    private void RestoreClassicOptions()
    {
        if(classicOptionsRoot)classicOptionsRoot.SetActive(classicOptionsRootWasActive);
        classicOptionsRoot=null;
        classicNavigation=default;
        classicKeyFocus=classicConfirmHeld=classicWaitMouse=false;
    }

    // Only the custom page consumes the original keyboard/gamepad input.
    // Once closed, Panel_OptionsMenu.Update runs normally again.
    private static bool ClassicOptionsUpdate(Panel_OptionsMenu __instance)
    {
        var core=Instance;
        if(core==null || !core.viewOnly || !core.vrOpen || !core.vrOwner ||
            core.vrOwner!=__instance.transform)return true;
        try{
            core.HandleClassicOptions(__instance);
            return false;
        }catch(Exception e){
            core.VrFailure(e);
            return true;
        }
    }

    private void HandleClassicOptions(Panel_OptionsMenu panel)
    {
        if(Time.frameCount==classicOpenedFrame)return;
        if(!panel.isActiveAndEnabled || !vrSurface){DestroyVrOptions();return;}
        if(vrRelabel)RefreshVrLanguage();
        if(!_sessionFocused || !_sessionStarted || _p5LoadingPresentationActive){
            if(vrDrag>=0 || vrHover!=0)vrDrawDirty=true;
            vrDrag=-1;vrHover=0;
            classicWaitMouse=classicConfirmHeld=true;
            classicNavigation.WaitForRelease();
            classicMouse=Input.mousePosition;
            return;
        }
        var axes=InputManager.GetMenuNavigationPrimary(panel);
        if(Input.GetKey(KeyCode.UpArrow))axes.y=1;
        if(Input.GetKey(KeyCode.DownArrow))axes.y=-1;
        if(Input.GetKey(KeyCode.LeftArrow))axes.x=-1;
        if(Input.GetKey(KeyCode.RightArrow))axes.x=1;
        int tab=Input.GetKeyDown(KeyCode.Tab)?
            (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)?-1:1):0;
        bool confirm=InputManager.GetOptionsConfirmPressed(panel) ||
            Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
        bool cancel=InputManager.GetEscapePressed(panel) || Input.GetKeyDown(KeyCode.Escape);
        RouteClassicOptions(Input.mousePosition,Input.GetMouseButton(0),Input.GetMouseButtonDown(0),
            Input.GetMouseButtonUp(0),Input.mouseScrollDelta.y,axes,tab,confirm,cancel);
    }

    private void RouteClassicOptions(Vector3 point,bool held,bool down,bool up,float wheel,
        Vector2 axes,int tab,bool confirm,bool cancel)
    {
        if(!float.IsFinite(point.x+point.y)){vrDrag=-1;vrHover=0;vrDrawDirty=true;return;}
        if(cancel){CloseVrOptions(false);return;}
        bool moved=(point-classicMouse).sqrMagnitude>.25f;
        classicMouse=point;
        bool inside=ClassicPointer.Inside(point.x,point.y,Screen.width,Screen.height);
        if(classicWaitMouse){
            if(!held)classicWaitMouse=false;
            held=down=up=false;
        }
        bool press=down && inside;
        bool scroll=inside && Mathf.Abs(wheel)>.01f;
        int step=classicNavigation.Step(axes.x,axes.y,Time.unscaledTime);
        bool select=confirm && !classicConfirmHeld;
        classicConfirmHeld=confirm;
        if(press || held || up || vrDrag>=0 || scroll || (moved && step==0 && !select && tab==0)){
            classicKeyFocus=false;
            var uv=ClassicUv(point);
            if(inside || vrDrag>=0)VrPoint(uv.x,uv.y);
            else if(vrHover!=0){vrHover=0;vrDrawDirty=true;}
            if(vrDrag>=0 && up && float.IsFinite(point.x))SetVrSlider(vrDrag);
            if(scroll && !held && !up && !press && vrDrag<0){
                if(vrHover>=10)AdjustClassicOption(wheel>0?1:-1);
            }else{
                VrAction(inside || vrDrag>=0,press,held);
                if(vrOpen && !held && vrDrag>=0)vrDrag=-1;
                // The old arrow or row can have disappeared on a page switch.
                if(vrOpen && press && vrDrag<0)VrPoint(uv.x,uv.y);
            }
        }else if(tab!=0 || step!=0 || select){
            classicKeyFocus=true;
            if(tab!=0 || Math.Abs(step)==2){
                vrHover=ClassicNavigation.Move(vrRows,vrHover,tab!=0?tab:step,tab!=0);
                vrDrawDirty=true;
            }else if(step!=0){
                if(vrHover==0)vrHover=10+vrRows[0];
                AdjustClassicOption(step);
            }else if(select && vrHover>0){
                vrX=767;
                if(vrHover<10 || !vrDraft.IsSlider(vrHover-10))VrAction(true,true,false);
            }
        }
        if(vrOpen && vrDrawDirty)PaintVrOptions();
    }

    private void AdjustClassicOption(int direction)
    {
        vrX=direction<0?487:767;
        vrDrawDirty=true;
        if(vrHover==7){
            vrDraft.ViewOnly=direction>0;
            LayoutVrRows();
        }else if(vrHover==5){
            if(vrDraft.Seated!=(direction>0))ToggleStance();
        }else if(vrHover>=10){
            int row=vrHover-10;
            if(row==0 && !trialEnabled)return;
            int next=vrDraft.Index(row)+direction;
            if(next<0 || next>=VrPreferences.Steps[row].Length)return;
            vrDraft.Next(row,direction);
            if(row==7)LayoutVrRows();
        }
    }

    private static (string motion,string classic,string head,string help) ClassicControlText(string tag)=>tag switch
    {
        "de-DE"=>("VR-Controller","Maus / Gamepad","KOPFBEWEGUNG","Wähle die Steuerung. Die Änderung wird beim nächsten Spielstart aktiv."),
        "fr-FR"=>("Contrôleurs VR","Souris / manette","MOUVEMENT DE TÊTE","Choisissez les commandes. Redémarrez le jeu pour appliquer le changement."),
        "es-ES"=>("Mandos VR","Ratón / mando","MOVIMIENTO DE CABEZA","Elige los controles. El cambio se aplicará al reiniciar el juego."),
        "it-IT"=>("Controller VR","Mouse / gamepad","MOVIMENTO DELLA TESTA","Scegli i comandi. Riavvia il gioco per applicare la modifica."),
        "pt-PT"=>("Comandos VR","Rato / comando","MOVIMENTO DA CABEÇA","Escolhe os controlos. A alteração será aplicada ao reiniciar o jogo."),
        "pt-BR"=>("Controles VR","Mouse / controle","MOVIMENTO DA CABEÇA","Escolha os controles. A alteração será aplicada ao reiniciar o jogo."),
        "nl-NL"=>("VR-controllers","Muis / gamepad","HOOFDBEWEGING","Kies de besturing. De wijziging wordt actief na het herstarten van het spel."),
        "sv-SE"=>("VR-kontroller","Mus / handkontroll","HUVUDRÖRELSE","Välj styrning. Ändringen gäller när spelet startas om."),
        "nb-NO"=>("VR-kontrollere","Mus / håndkontroll","HODEBEVEGELSE","Velg styring. Endringen brukes når spillet startes på nytt."),
        "fi-FI"=>("VR-ohjaimet","Hiiri / peliohjain","PÄÄN LIIKE","Valitse ohjaustapa. Muutos tulee voimaan, kun käynnistät pelin uudelleen."),
        "ru-RU"=>("VR-контроллеры","Мышь / геймпад","ДВИЖЕНИЕ ГОЛОВЫ","Выберите способ управления. Изменение вступит в силу после перезапуска игры."),
        "uk-UA"=>("VR-контролери","Миша / геймпад","РУХ ГОЛОВИ","Виберіть керування. Зміна набуде чинності після перезапуску гри."),
        "pl-PL"=>("Kontrolery VR","Mysz / pad","RUCH GŁOWY","Wybierz sterowanie. Zmiana zostanie zastosowana po ponownym uruchomieniu gry."),
        "tr-TR"=>("VR kontrolcüleri","Fare / gamepad","BAŞ HAREKETİ","Kontrol türünü seç. Değişiklik oyunu yeniden başlatınca uygulanır."),
        "ja-JP"=>("VRコントローラー","マウス / ゲームパッド","頭の動き","操作方法を選択します。ゲームの再起動後に適用されます。"),
        "ko-KR"=>("VR 컨트롤러","마우스 / 게임패드","머리 움직임","조작 방식을 선택합니다. 게임을 다시 시작하면 적용됩니다."),
        "zh-CN"=>("VR 控制器","鼠标 / 手柄","头部移动","选择操作方式。重新启动游戏后生效。"),
        "zh-TW"=>("VR 控制器","滑鼠 / 手把","頭部移動","選擇操作方式。重新啟動遊戲後生效。"),
        _=>("Motion controls","Mouse / gamepad","HEAD MOVEMENT","Choose a control scheme. The change takes effect when the game restarts.")
    };
}
