using Il2Cpp;
using UnityEngine;
using UnityEngine.XR;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool vrHeightError;
    private static readonly Dictionary<string,string[]> StanceLabels=new(){
        ["de-DE"]="Stehend|Sitzend|Höhe kalibrieren|Wähle deine Spielhaltung. Schau in deiner normalen Haltung geradeaus, wähle „Höhe kalibrieren“ und dann „Anwenden“. Zum Aufheben im Sitzen den rechten Stick drücken und die Hand senken.|Wähle die Umgebung für das Hauptmenü. Mit „Anwenden“ wechselst du sofort.".Split('|'),
        ["en-US"]="Standing|Seated|Calibrate height|Choose your play position. Look straight ahead, select Calibrate height, then Apply. When seated, click the right stick to crouch and lower your hand to pick things up.|Choose the main menu environment. Select Apply to switch now.".Split('|'),
        ["ru-RU"]="Стоя|Сидя|Калибровка высоты|Смотрите прямо, откалибруйте высоту и примените настройки. Чтобы присесть, нажмите правый стик.|Выберите окружение главного меню и нажмите «Применить».".Split('|'),
        ["fr-FR"]="Debout|Assis|Calibrer la hauteur|Regardez droit devant vous, calibrez la hauteur et appliquez. Appuyez sur le stick droit pour vous accroupir.|Choisissez le décor du menu principal et sélectionnez Appliquer.".Split('|'),
        ["ja-JP"]="立位|座位|高さを調整|正面を向いて高さを調整し、適用してください。右スティックを押すとしゃがみます。|メインメニューの背景を選び、適用するとすぐに切り替わります。".Split('|'),
        ["ko-KR"]="서서 플레이|앉아서 플레이|높이 조정|정면을 바라보고 높이를 조정한 후 적용하세요. 오른쪽 스틱을 누르면 웅크립니다.|메인 메뉴 배경을 선택하고 적용하면 바로 바뀝니다.".Split('|'),
        ["zh-CN"]="站姿|坐姿|校准高度|目视前方，校准高度并应用。按下右摇杆即可蹲下。|选择主菜单场景，按应用立即切换。".Split('|'),
        ["zh-TW"]="站姿|坐姿|校正高度|看向正前方，校正高度並套用。按下右搖桿即可蹲下。|選擇主選單場景，按套用立即切換。".Split('|'),
        ["sv-SE"]="Stående|Sittande|Kalibrera höjd|Titta rakt fram, kalibrera höjden och verkställ. Tryck på höger spak för att huka dig.|Välj miljö för huvudmenyn. Verkställ för att byta direkt.".Split('|'),
        ["nb-NO"]="Stående|Sittende|Kalibrer høyde|Se rett frem, kalibrer høyden og bruk innstillingene. Trykk på høyre spak for å sette deg på huk.|Velg bakgrunn for hovedmenyen og bruk endringen nå.".Split('|'),
        ["tr-TR"]="Ayakta|Oturarak|Yüksekliği ayarla|İleri bak, yüksekliği ayarla ve uygula. Çömelmek için sağ çubuğa bas.|Ana menü ortamını seç. Hemen değiştirmek için Uygula’ya bas.".Split('|'),
        ["es-ES"]="De pie|Sentado|Calibrar altura|Mira al frente, calibra la altura y aplica los cambios. Pulsa el stick derecho para agacharte.|Elige el entorno del menú principal y pulsa Aplicar para cambiarlo ahora.".Split('|'),
        ["pt-PT"]="De pé|Sentado|Calibrar altura|Olha em frente, calibra a altura e aplica. Prime o manípulo direito para te agachares.|Escolhe o cenário do menu principal e seleciona Aplicar para mudar já.".Split('|'),
        ["pt-BR"]="Em pé|Sentado|Calibrar altura|Olhe para a frente, calibre a altura e aplique. Pressione o analógico direito para se agachar.|Escolha o ambiente do menu principal e selecione Aplicar para trocar agora.".Split('|'),
        ["nl-NL"]="Staand|Zittend|Hoogte kalibreren|Kijk recht vooruit, kalibreer de hoogte en pas de instellingen toe. Druk op de rechterstick om te hurken.|Kies de omgeving van het hoofdmenu en pas de wijziging direct toe.".Split('|'),
        ["fi-FI"]="Seisten|Istuen|Kalibroi korkeus|Katso eteenpäin, kalibroi korkeus ja käytä asetuksia. Kyykisty painamalla oikeaa sauvaa.|Valitse päävalikon ympäristö. Ota muutos heti käyttöön.".Split('|'),
        ["it-IT"]="In piedi|Da seduto|Calibra altezza|Guarda avanti, calibra l'altezza e applica. Premi la levetta destra per accovacciarti.|Scegli lo scenario del menu principale e seleziona Applica per cambiarlo subito.".Split('|'),
        ["pl-PL"]="Na stojąco|Na siedząco|Kalibruj wysokość|Patrz przed siebie, skalibruj wysokość i zastosuj ustawienia. Naciśnij prawy drążek, by kucnąć.|Wybierz otoczenie menu głównego i naciśnij Zastosuj, aby je zmienić.".Split('|'),
        ["uk-UA"]="Стоячи|Сидячи|Калібрування висоти|Дивіться прямо, відкалібруйте висоту й застосуйте зміни. Натисніть правий стік, щоб присісти.|Виберіть оточення головного меню й натисніть «Застосувати».".Split('|')
    };
    private string[] VrStanceText()=>StanceLabels[vrWords.Tag];
    
    private void ApplyEyeReference(bool retainRebase=false){
        if(!retainRebase){pendingFloor=default;priorStandingEye=priorStandingOrigin=0;standingSamples=default;}
        _trialFloorSpace=-1;trialFloorPending=false;trialHeightLoaded=false;
        float eye=vrPrefs.ReferenceMm>0?vrPrefs.ReferenceMm*.001f:InputTracking.GetLocalPosition(XRNode.CenterEye).y;
        if(!float.IsFinite(eye)||eye<.60f||eye>2.25f)return;
        if(_titleActive){
            if(_titleAligned)_titleOrigin.y=eye;
            return;
        }
        if(!retainRebase || vrPrefs.Seated || vrPrefs.ReferenceMm==0)spaceLift=0;
        else eye-=spaceLift;
        _trackingOriginPosition.y=eye;
        trialHeight=eye;trialHeightLoaded=true;
        trialStickBaseReady=false;
        if(!vrPrefs.Seated)StartTrialFloorProbe();
    }
}
