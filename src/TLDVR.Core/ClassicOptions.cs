using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private GameObject classicOptionsRoot;
    private bool classicOptionsRootWasActive, classicNavigationHeld, classicConfirmHeld;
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
        classicNavigationHeld=classicConfirmHeld=true;
    }

    private void RestoreClassicOptions()
    {
        if(classicOptionsRoot)classicOptionsRoot.SetActive(classicOptionsRootWasActive);
        classicOptionsRoot=null;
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
        if(InputManager.GetEscapePressed(panel) || Input.GetKeyDown(KeyCode.Escape)){
            CloseVrOptions(false);
            return;
        }
        var pointer=Input.mousePosition;
        bool mouse=Input.GetMouseButton(0) || (pointer-classicMouse).sqrMagnitude>.25f;
        classicMouse=pointer;
        if(mouse){
            VrPoint(Mathf.Clamp01(pointer.x/Mathf.Max(1f,Screen.width)),
                Mathf.Clamp01(pointer.y/Mathf.Max(1f,Screen.height)));
            VrAction(true,Input.GetMouseButtonDown(0),Input.GetMouseButton(0));
        }else{
            var axes=InputManager.GetMenuNavigationPrimary(panel);
            if(Input.GetKeyDown(KeyCode.UpArrow))axes.y=1;
            if(Input.GetKeyDown(KeyCode.DownArrow))axes.y=-1;
            if(Input.GetKeyDown(KeyCode.LeftArrow))axes.x=-1;
            if(Input.GetKeyDown(KeyCode.RightArrow))axes.x=1;
            bool steering=axes.sqrMagnitude>.36f;
            if(!classicNavigationHeld && steering){
                if(Mathf.Abs(axes.y)>Mathf.Abs(axes.x)){
                    var order=vrRows.Select(row=>10+row).Concat(new[]{vrMore?9:8,5,6,7,2,3,4}).ToArray();
                    int index=Array.IndexOf(order,vrHover);
                    vrHover=order[Math.Clamp(index+(axes.y<0?1:-1),0,order.Length-1)];
                    vrDrawDirty=true;
                }else if(vrHover==7){
                    vrDraft.ViewOnly=axes.x>0;
                    LayoutVrRows();
                }else if(vrHover==5){
                    if(vrDraft.Seated!=(axes.x>0))ToggleStance();
                    vrDrawDirty=true;
                }else if(vrHover>=10){
                    int row=vrHover-10;
                    if(row!=0 || trialEnabled){
                        int direction=axes.x<0?-1:1;
                        if(!vrDraft.IsSlider(row) || (vrDraft.Index(row)+direction>=0 &&
                            vrDraft.Index(row)+direction<VrPreferences.Steps[row].Length)){
                            vrDraft.Next(row,direction);
                            if(row==7)LayoutVrRows();
                            vrDrawDirty=true;
                        }
                    }
                }
            }
            classicNavigationHeld=steering;
            bool confirm=InputManager.GetOptionsConfirmPressed(panel) ||
                Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            if(confirm && !classicConfirmHeld && vrHover>0){
                vrX=767;
                if(vrHover<10 || !vrDraft.IsSlider(vrHover-10))VrAction(true,true,false);
            }
            classicConfirmHeld=confirm;
        }
        if(vrOpen && vrDrawDirty)PaintVrOptions();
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
