using System;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Private to the mouse/gamepad path. No controller bindings or writes
    // to the motion preference format, including on an older installation.
    private bool classicFollow;
    private float classicConsumedYaw;
    private void StepClassicHeading()
    {
        if(!viewOnly || !classicFollow || !_trackingOriginCaptured ||
           !_sessionFocused || !_xrWorldCamera || _titleActive ||
           _p1LifecycleMode!="Gameplay" || Time.timeScale<=0f)return;
        try {
            if(GameManager.m_IsPaused || InterfaceManager.IsOverlayActiveImmediate())return;
            var player=GameManager.GetPlayerManagerComponent();
            if(!player || player.GetControlMode() is not (PlayerControlMode.Normal or PlayerControlMode.AimRevolver) ||
               player.IsInspectModeActive())return;
            var camera=GameManager.GetVpFPSCamera();
            if(!camera || !camera.isActiveAndEnabled || camera.IsRotationLimitLocked() ||
               !ReadTitleHead(out _, out var current))return;
            var f=Quaternion.Inverse(_trackingOriginRotation)*current*Vector3.forward;
            if(f.x*f.x+f.z*f.z<.01f)return;
            float relative=Mathf.Atan2(f.x,f.z)*Mathf.Rad2Deg;
            float delta=Mathf.DeltaAngle(classicConsumedYaw,relative);
            if(Mathf.Abs(delta)<.001f)return;
            // Same clamped native yaw the game uses for turning. Neither
            // write a weapon transform nor inject synthetic mouse events.
            var before=camera.m_Yaw;
            if(!float.IsFinite(before))return;
            camera.AddToYaw(delta);
            float applied=Mathf.DeltaAngle(before,camera.m_Yaw);
            if(float.IsFinite(applied))
                classicConsumedYaw=Mathf.DeltaAngle(0f,classicConsumedYaw+applied);
        } catch(Exception e) {
            classicFollow=false;
            LoggerInstance.Warning("VR-VIEW horizontal turn suspended: "+e.Message);
        }
    }

    private static string ClassicDescription(VrLocale lang)=>ClassicText(lang.Tag).help;
    private static (string free,string follow,string help) ClassicText(string tag)=>tag switch
    {
        "de-DE"=>("Freier Blick","Mitdrehen","Wähle, ob sich die Figur beim Blick nach links oder rechts mitdreht. Nach oben und unten schaust du immer frei."),
        "fr-FR"=>("Vue libre","Suivi horizontal","Choisissez si le personnage tourne avec votre tête de gauche à droite. La vue verticale reste libre."),
        "es-ES"=>("Vista libre","Giro horizontal","Elige si el personaje gira al mirar a izquierda o derecha. La vista vertical siempre es libre."),
        "it-IT"=>("Visuale libera","Rotazione","Scegli se il personaggio si gira quando guardi a destra o a sinistra. La visuale verticale resta libera."),
        "pt-PT"=>("Olhar livre","Rotação","Escolhe se a personagem roda ao olhares para a esquerda ou direita. O olhar vertical é sempre livre."),
        "pt-BR"=>("Visão livre","Giro horizontal","Escolha se o personagem vira quando você olha para os lados. A visão vertical continua livre."),
        "nl-NL"=>("Vrij kijken","Meedraaien","Kies of je personage meedraait als je naar links of rechts kijkt. Omhoog en omlaag kijken blijft vrij."),
        "sv-SE"=>("Fri blick","Följ blicken","Välj om figuren ska vända sig när du tittar åt sidorna. Du kan alltid titta fritt uppåt och nedåt."),
        "nb-NO"=>("Fritt blikk","Følg blikket","Velg om figuren skal snu seg når du ser til sidene. Du kan alltid se fritt opp og ned."),
        "fi-FI"=>("Vapaa katse","Käänny mukana","Valitse, kääntyykö hahmo, kun katsot sivuille. Voit aina katsoa vapaasti ylös ja alas."),
        "ru-RU"=>("Свободный обзор","Поворот","Выберите, будет ли персонаж поворачиваться, когда вы смотрите влево или вправо. Вверх и вниз можно смотреть свободно."),
        "uk-UA"=>("Вільний огляд","Поворот","Виберіть, чи повертатиметься персонаж, коли ви дивитеся ліворуч або праворуч. Вгору й униз можна дивитися вільно."),
        "pl-PL"=>("Swobodny widok","Obrót","Wybierz, czy postać ma się obracać, gdy patrzysz w lewo lub w prawo. W górę i w dół zawsze patrzysz swobodnie."),
        "tr-TR"=>("Serbest bakış","Yatay dönüş","Sağa veya sola baktığında karakterin de dönüp dönmeyeceğini seç. Yukarı ve aşağı her zaman serbestçe bakabilirsin."),
        "ja-JP"=>("自由視点","左右に連動","左右を向いたときにキャラクターも同時に向きを変えるかを選びます。上下は常に自由に見回せます。"),
        "ko-KR"=>("자유 시점","좌우 회전","좌우를 볼 때 캐릭터도 함께 회전할지 선택합니다. 위아래는 항상 자유롭게 볼 수 있습니다."),
        "zh-CN"=>("自由视角","水平跟随","选择向左或向右看时角色是否随之转身。始终可以自由上下观察。"),
        "zh-TW"=>("自由視角","水平跟隨","選擇向左或向右看時角色是否跟著轉身。隨時都能自由上下觀看。"),
        _=>("Free look","Turn with head","Choose whether your character turns when you look left or right. You can always look up and down freely.")
    };
}
