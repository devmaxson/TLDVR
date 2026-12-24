using System;
using System.Collections.Generic;
using System.Globalization;
namespace TLDVR.Core;

// Keys are the language names in TLD's Settings string table, independent of OS locale.
// The ten names and hints follow VrPreferences indices, including hidden rows.
internal sealed class VrLocale
{
    internal readonly string Language;
    internal readonly string Tag;
    internal readonly string Entry;
    internal readonly string Description;
    internal readonly string[] Labels;
    internal readonly string[] Choices;
    internal readonly string Defaults;
    internal readonly string Apply;
    internal readonly string[] Hints;
    internal readonly string ResetHelp;
    internal readonly string BackHelp;
    internal readonly string Guide;
    internal readonly string Failed;
    internal readonly string Restart;
    internal readonly string Dirty;
    private VrLocale(string Language,string Tag,string Entry,string Description,
    string[] Labels,string[] Choices,string Defaults,string Apply,string[] Hints,
    string ResetHelp,string BackHelp,string Guide,string Failed,string Restart,string Dirty)
    {
        this.Language=Language;
        this.Tag=Tag;
        this.Entry=Entry;
        this.Description=Description;
        this.Labels=Labels;
        this.Choices=Choices;
        this.Defaults=Defaults;
        this.Apply=Apply;
        this.Hints=Hints;
        this.ResetHelp=ResetHelp;
        this.BackHelp=BackHelp;
        this.Guide=Guide;
        this.Failed=Failed;
        this.Restart=Restart;
        this.Dirty=Dirty;
    }
    internal static readonly Dictionary<string,VrLocale> All=new(StringComparer.OrdinalIgnoreCase){
        ["English"]=new("English","en-US","VR Options","Adjust your view, turning and controls in VR.",
            new[]{"Body","Turn speed","Vibration","Menu size","Menu distance","Pointer width","Start area","Turn mode","Turn angle","Turn speed"},
            new[]{"Hands only","Full body","Lake cabin","Cave","Black","Smooth","Snap","Step"},"Defaults","Apply",
            new[]{"Show just your hands or your whole body.","Adjust continuous turning with the right stick.","Set controller feedback strength. Set to 0% to turn it off.","Change the size of in-game menus the next time they open.","Set how far away in-game menus appear the next time they open.","Adjust the width of the white pointer.","Choose the surroundings for your next launch. Black leaves the screen, hands and pointer visible.","Smooth turns while you hold the stick. Snap turns instantly. Step turns through the same angle over a short time.","Angle per turn. Centre the stick before turning again in the same direction.","Choose how quickly you turn through the selected angle."},
            "Reset all VR settings to their defaults.","Go back without saving changes.","Point and press the trigger. Hold it to drag a slider.","Unable to save settings.","The new start area will appear next time you launch the game.","Unsaved changes"),
        ["German"]=new("German","de-DE","VR-Optionen","Körperdarstellung, Drehung und Bedienung in VR anpassen.",
            new[]{"Körper","Drehtempo","Vibration","Menügröße","Menüabstand","Strahlbreite","Startraum","Drehart","Drehwinkel","Drehtempo"},
            new[]{"Nur Hände","Ganzkörper","Seehütte","Höhle","Schwarz","Stufenlos","Sofort","Schrittweise"},"Alle zurücksetzen","Anwenden",
            new[]{"Zeigt nur die Hände oder den ganzen Körper an.","Legt fest, wie schnell du dich mit dem rechten Stick stufenlos drehst.","Bestimmt die Vibrationsstärke der Controller. Bei 0 % ist die Vibration ausgeschaltet.","Ändert die Größe der Spielmenüs ab dem nächsten Öffnen.","Ändert den Abstand zu den Spielmenüs ab dem nächsten Öffnen.","Passt die Breite des weißen Zeigestrahls an.","Wählt die Umgebung für den nächsten Spielstart. Bei „Schwarz“ bleiben Bildschirm, Hände und Zeiger sichtbar.","„Stufenlos“ dreht, solange du den Stick hältst. „Sofort“ springt um den gewählten Winkel. „Schrittweise“ führt diese Drehung als kurze Bewegung aus.","Winkel pro Drehung. Lass den Stick zur Mitte zurückkehren, bevor du dich erneut in dieselbe Richtung drehst.","Bestimmt, wie schnell du dich um den gewählten Winkel drehst."},
            "Setzt alle VR-Optionen auf die Standardwerte zurück.","Kehrt zurück, ohne Änderungen zu speichern.","Zeige auf eine Option und drücke den Trigger. Halte ihn gedrückt, um einen Regler zu verschieben.","Einstellungen konnten nicht gespeichert werden.","Der Startraum ändert sich beim nächsten Spielstart.","Ungespeicherte Änderungen"),
        ["Russian"]=new("Russian","ru-RU","Настройки VR","Настроить отображение тела, повороты и управление в VR.",
            new[]{"Тело","Скорость поворота","Вибрация","Размер меню","Расстояние до меню","Толщина луча","Стартовая локация","Режим поворота","Угол поворота","Скорость поворота"},
            new[]{"Только кисти","Всё тело","Домик у озера","Пещера","Чёрный фон","Плавный","Мгновенный","Пошаговый"},"Сбросить всё","Применить",
            new[]{"Показывать только кисти рук или всё тело.","Скорость плавного поворота правым стиком.","Сила вибрации контроллеров. При 0 % вибрация отключена.","Новый размер меню вступит в силу при следующем открытии.","Расстояние до меню изменится при следующем открытии.","Толщина белого луча указателя.","Окружение при следующем запуске. На чёрном фоне видны только экран, руки и указатель.","Плавный поворот длится, пока вы удерживаете стик. Мгновенный и пошаговый поворачивают на заданный угол сразу или с короткой анимацией.","Угол одного поворота. Верните стик в центр, чтобы снова повернуться в ту же сторону.","Скорость одного шага поворота."},
            "Вернуть исходные настройки VR.","Назад без сохранения изменений.","Наведите указатель и нажмите на курок. Для перемещения ползунка удерживайте курок.","Не удалось сохранить настройки.","Окружение изменится при следующем запуске.","Изменения не сохранены"),
        ["French (France)"]=new("French (France)","fr-FR","Options VR","Régler le corps, la rotation et les commandes en VR.",
            new[]{"Corps","Vitesse de rotation","Vibrations","Taille des menus","Distance des menus","Épaisseur du rayon","Décor de départ","Mode de rotation","Angle de rotation","Vitesse de rotation"},
            new[]{"Mains seules","Corps entier","Chalet du lac","Grotte","Fond noir","Continue","Instantanée","Par crans"},"Tout réinitialiser","Appliquer",
            new[]{"Afficher les mains seules ou le corps entier.","Vitesse de rotation continue avec le stick droit.","Intensité des vibrations des manettes. À 0 %, les vibrations sont désactivées.","La taille des menus changera à leur prochaine ouverture.","La distance des menus changera à leur prochaine ouverture.","Épaisseur du rayon blanc du pointeur.","Décor au prochain lancement. Sur fond noir, seuls l’écran, les mains et le pointeur restent visibles.","En continu, maintenez le stick incliné pour tourner. Les autres modes appliquent un angle fixe, instantanément ou en un bref mouvement.","Angle par rotation. Recentrez le stick pour tourner à nouveau dans le même sens.","Vitesse de rotation d’un cran."},
            "Rétablir les options VR par défaut.","Revenir sans enregistrer les modifications.","Visez et appuyez sur la gâchette. Maintenez-la pour déplacer un curseur.","Échec de l’enregistrement.","Le décor changera au prochain lancement.","Modifications non enregistrées"),
        ["Japanese"]=new("Japanese","ja-JP","VRオプション","VRでの体の表示、回転、操作を設定します。",
            new[]{"体の表示","回転速度","振動","メニューの大きさ","メニューの距離","ポインターの太さ","起動時の背景","回転方式","回転角度","回転速度"},
            new[]{"手のみ","全身","湖畔の小屋","洞窟","黒背景","スムーズ","スナップ","ステップ"},"初期設定に戻す","適用",
            new[]{"手だけを表示するか、全身を表示するかを選びます。","右スティックで連続して回転する速度を調整します。","コントローラーの振動の強さを調整します。0%で振動をオフにします。","次に開くときからゲーム内メニューの大きさを変更します。","次に開くときからゲーム内メニューまでの距離を変更します。","白いポインターの光線の太さを調整します。","次回起動時の背景を選びます。黒背景では画面と手とポインターだけが表示されます。","スムーズではスティックを倒している間、回転します。スナップでは一定の角度を瞬時に、ステップでは短い動きで回転します。","一度に回転する角度です。同じ方向にもう一度回転するにはスティックを中央に戻してください。","ステップで一度に回転する速さを調整します。"},
            "すべてのVR設定を初期状態に戻します。","変更を保存せずに戻ります。","項目を指してトリガーを押します。スライダーはトリガーを押したまま動かします。","設定を保存できませんでした。","背景は次回起動時に変わります。","未保存の変更があります"),
        ["Korean"]=new("Korean","ko-KR","VR 설정","VR에서 신체 표시, 회전 및 조작을 설정합니다.",
            new[]{"신체 표시","회전 속도","진동","메뉴 크기","메뉴 거리","포인터 두께","시작 배경","회전 방식","회전 각도","회전 속도"},
            new[]{"손만 표시","전신","호숫가 오두막","동굴","검은 배경","연속","즉시","단계별"},"모두 초기화","적용",
            new[]{"손만 표시하거나 몸 전체를 표시합니다.","오른쪽 스틱으로 연속 회전하는 속도를 조절합니다.","컨트롤러 진동 강도입니다. 0%로 설정하면 진동이 꺼집니다.","다음에 게임 메뉴를 열 때부터 크기가 변경됩니다.","다음에 게임 메뉴를 열 때부터 거리가 변경됩니다.","흰색 포인터의 두께를 조절합니다.","다음 실행 시 표시할 배경입니다. 검은 배경에서는 화면과 손, 포인터만 보입니다.","연속은 스틱을 기울인 동안 회전합니다. 즉시는 정해진 각도만큼 바로 회전하며 단계별은 같은 각도만큼 짧게 움직입니다.","한 번에 회전할 각도입니다. 같은 방향으로 다시 회전하려면 스틱을 중앙으로 놓으세요.","단계별 회전 시 한 단계의 속도를 조절합니다."},
            "모든 VR 설정을 기본값으로 되돌립니다.","변경 사항을 저장하지 않고 돌아갑니다.","항목을 가리키고 트리거를 누르세요. 슬라이더는 트리거를 누른 채로 움직이세요.","설정을 저장하지 못했습니다.","다음 실행 시 배경이 바뀝니다.","저장하지 않은 변경 사항"),
        ["Simplified Chinese"]=new("Simplified Chinese","zh-CN","VR 选项","调整 VR 中的身体显示、转向和操作。",
            new[]{"身体显示","转向速度","振动","菜单大小","菜单距离","射线宽度","启动场景","转向方式","转向角度","转向速度"},
            new[]{"仅双手","全身","湖边小屋","洞穴","黑色背景","连续","瞬间","分步"},"全部重置","应用",
            new[]{"选择仅显示双手或显示全身。","调整右摇杆连续转向的速度。","控制器振动强度。设为 0% 可关闭振动。","下次打开游戏菜单时更改菜单大小。","下次打开游戏菜单时更改显示距离。","调整白色指针射线的宽度。","选择下次启动时的场景。黑色背景下仅显示屏幕、双手和指针。","连续模式下，推住摇杆即可持续转向。瞬间和分步模式都按固定角度转向，前者立刻完成，后者有短暂的转动过程。","每次转向的角度。要再次向同一方向转动，请先将摇杆回中。","调整分步模式下每次转向的速度。"},
            "将所有 VR 选项恢复为默认值。","返回且不保存更改。","指向选项并按下扳机。按住扳机可拖动滑块。","无法保存设置。","新场景将在下次启动时生效。","有未保存的更改"),
        ["Traditional Chinese"]=new("Traditional Chinese","zh-TW","VR 選項","調整 VR 中的身體顯示、轉向與操作。",
            new[]{"身體顯示","轉向速度","震動","選單大小","選單距離","射線寬度","啟動場景","轉向方式","轉向角度","轉向速度"},
            new[]{"僅雙手","全身","湖畔小屋","洞穴","黑色背景","連續","瞬間","分段"},"全部重設","套用",
            new[]{"選擇僅顯示雙手或顯示全身。","調整右搖桿連續轉向的速度。","控制器震動強度。設為 0% 可關閉震動。","下次開啟遊戲選單時變更選單大小。","下次開啟遊戲選單時變更顯示距離。","調整白色指標射線的寬度。","選擇下次啟動時的場景。黑色背景下僅顯示畫面、雙手與指標。","連續模式下，推住搖桿即可持續轉向。瞬間和分段模式皆以固定角度轉向，前者立即完成，後者會有短暫的轉動過程。","每次轉向的角度。如要再次往相同方向轉動，請先讓搖桿回到中央。","調整分段模式下每次轉向的速度。"},
            "將所有 VR 選項還原為預設值。","返回且不儲存變更。","指向選項並按下扳機。按住扳機可拖曳滑桿。","無法儲存設定。","新場景將於下次啟動時生效。","有未儲存的變更"),
        ["Swedish"]=new("Swedish","sv-SE","VR-alternativ","Anpassa kropp, vridning och kontroller i VR.",
            new[]{"Kropp","Vridhastighet","Vibration","Menystorlek","Menyavstånd","Strålbredd","Startmiljö","Vridningsläge","Vridvinkel","Vridhastighet"},
            new[]{"Bara händer","Hela kroppen","Stuga vid sjön","Grotta","Svart","Kontinuerlig","Direkt","Stegvis"},"Återställ alla","Verkställ",
            new[]{"Visa bara händerna eller hela kroppen.","Hastighet för kontinuerlig vridning med höger spak.","Vibrationsstyrka för kontrollerna. 0 % stänger av vibrationerna.","Ändrar storleken nästa gång spelmenyn öppnas.","Ändrar avståndet nästa gång spelmenyn öppnas.","Justera den vita pekstrålens bredd.","Välj miljö för nästa start. Mot svart bakgrund syns bara skärmen, händerna och pekaren.","Kontinuerlig vridning pågår medan du håller spaken åt sidan. Övriga lägen vrider en fast vinkel direkt eller med en kort rörelse.","Vinkel per steg. Centrera spaken för att vrida åt samma håll igen.","Ställ in hastigheten för varje vridsteg."},
            "Återställ alla VR-alternativ.","Gå tillbaka utan att spara.","Peka och tryck på avtryckaren. Håll in den för att dra reglaget.","Det gick inte att spara.","Miljön ändras vid nästa start.","Osparade ändringar"),
        ["Norwegian"]=new("Norwegian","nb-NO","VR-innstillinger","Tilpass kropp, svinging og kontroller i VR.",
            new[]{"Kropp","Svinghastighet","Vibrasjon","Menystørrelse","Menyavstand","Strålebredde","Startmiljø","Svingmodus","Svingvinkel","Svinghastighet"},
            new[]{"Bare hender","Hele kroppen","Hytte ved sjøen","Hule","Svart","Kontinuerlig","Direkte","Trinnvis"},"Tilbakestill alle","Bruk",
            new[]{"Vis bare hendene eller hele kroppen.","Hastighet ved kontinuerlig svinging med høyre spak.","Vibrasjonsstyrke for kontrollene. 0 % slår av vibrasjonene.","Endrer størrelsen neste gang spillmenyen åpnes.","Endrer avstanden neste gang spillmenyen åpnes.","Juster bredden på den hvite pekerstrålen.","Velg miljø for neste oppstart. På svart bakgrunn vises bare skjermen, hendene og pekeren.","Kontinuerlig svinging varer mens du holder spaken til siden. De andre modusene svinger en fast vinkel straks eller med en kort bevegelse.","Vinkel per trinn. Før spaken tilbake til midten for å svinge samme vei igjen.","Velg hastigheten for hvert svingtrinn."},
            "Tilbakestill alle VR-innstillinger.","Gå tilbake uten å lagre.","Pek og trykk på avtrekkeren. Hold den inne for å dra glidebryteren.","Kunne ikke lagre.","Miljøet endres ved neste oppstart.","Ulagrede endringer"),
        ["Turkish"]=new("Turkish","tr-TR","VR seçenekleri","VR'da vücut görünümünü, dönüşü ve kontrolleri ayarla.",
            new[]{"Vücut","Dönüş hızı","Titreşim","Menü boyutu","Menü mesafesi","Işın kalınlığı","Başlangıç ortamı","Dönüş türü","Dönüş açısı","Dönüş hızı"},
            new[]{"Yalnızca eller","Tüm vücut","Göl kulübesi","Mağara","Siyah","Sürekli","Anlık","Kademeli"},"Tümünü sıfırla","Uygula",
            new[]{"Yalnızca elleri veya tüm vücudu göster.","Sağ çubukla sürekli dönüş hızını ayarla.","Kontrolcü titreşiminin şiddeti. %0 titreşimi kapatır.","Oyun menülerinin boyutu bir sonraki açılışta değişir.","Oyun menülerinin mesafesi bir sonraki açılışta değişir.","Beyaz işaretçi ışınının kalınlığını ayarla.","Bir sonraki başlangıç ortamını seç. Siyah arka planda yalnızca ekran, eller ve işaretçi görünür.","Sürekli modda çubuğu tuttuğun sürece dönersin. Diğer modlar sabit bir açıyla anında veya kısa bir hareketle döndürür.","Her dönüşün açısı. Aynı yöne tekrar dönmek için çubuğu ortaya getir.","Kademeli dönüşte her adımın hızını ayarla."},
            "Tüm VR seçeneklerini varsayılana döndür.","Kaydetmeden geri dön.","İşaret et ve tetiğe bas. Kaydırıcıyı sürüklemek için tetiği basılı tut.","Ayarlar kaydedilemedi.","Ortam bir sonraki başlatmada değişir.","Kaydedilmemiş değişiklikler"),
        ["Spanish (Spain)"]=new("Spanish (Spain)","es-ES","Opciones de RV","Ajusta el cuerpo, el giro y los controles en RV.",
            new[]{"Cuerpo","Velocidad de giro","Vibración","Tamaño del menú","Distancia del menú","Grosor del rayo","Entorno inicial","Tipo de giro","Ángulo de giro","Velocidad de giro"},
            new[]{"Solo manos","Cuerpo entero","Cabaña del lago","Cueva","Fondo negro","Continuo","Instantáneo","Por pasos"},"Restablecer todo","Aplicar",
            new[]{"Muestra solo las manos o el cuerpo entero.","Velocidad de giro continuo con el stick derecho.","Intensidad de la vibración de los mandos. El 0 % la desactiva.","El tamaño de los menús cambiará al volver a abrirlos.","La distancia de los menús cambiará al volver a abrirlos.","Ajusta el grosor del rayo blanco del puntero.","Elige el entorno del próximo inicio. Con fondo negro solo se ven la pantalla, las manos y el puntero.","El giro continuo dura mientras inclines el stick. Los demás modos giran un ángulo fijo de golpe o con un movimiento breve.","Ángulo de cada giro. Centra el stick para volver a girar en la misma dirección.","Velocidad de cada paso del giro."},
            "Restablece todas las opciones de RV.","Volver sin guardar los cambios.","Apunta y pulsa el gatillo. Mantenlo pulsado para arrastrar el control deslizante.","No se han podido guardar los ajustes.","El entorno cambiará al reiniciar el juego.","Cambios sin guardar"),
        ["Portuguese (Portugal)"]=new("Portuguese (Portugal)","pt-PT","Opções de RV","Ajusta o corpo, a rotação e os controlos em RV.",
            new[]{"Corpo","Velocidade de rotação","Vibração","Tamanho do menu","Distância do menu","Espessura do raio","Ambiente inicial","Tipo de rotação","Ângulo de rotação","Velocidade de rotação"},
            new[]{"Apenas mãos","Corpo inteiro","Cabana do lago","Gruta","Fundo preto","Contínua","Instantânea","Por passos"},"Repor tudo","Aplicar",
            new[]{"Mostra apenas as mãos ou o corpo inteiro.","Velocidade da rotação contínua com o manípulo direito.","Intensidade da vibração dos comandos. 0% desativa a vibração.","O tamanho dos menus muda quando voltares a abri-los.","A distância dos menus muda quando voltares a abri-los.","Ajusta a espessura do raio branco do ponteiro.","Escolhe o ambiente do próximo arranque. Com fundo preto, só vês o ecrã, as mãos e o ponteiro.","A rotação contínua dura enquanto inclinares o manípulo. Os outros modos rodam um ângulo fixo de imediato ou com um movimento breve.","Ângulo de cada rotação. Centra o manípulo para voltares a rodar na mesma direção.","Velocidade de cada passo da rotação."},
            "Repõe as opções de RV predefinidas.","Volta sem guardar as alterações.","Aponta e prime o gatilho. Mantém o gatilho premido para arrastar o cursor.","Não foi possível guardar as opções.","O ambiente muda no próximo arranque.","Alterações por guardar"),
        ["Portuguese (Brazil)"]=new("Portuguese (Brazil)","pt-BR","Opções de RV","Ajuste o corpo, a rotação e os controles em RV.",
            new[]{"Corpo","Velocidade de giro","Vibração","Tamanho do menu","Distância do menu","Espessura do raio","Ambiente inicial","Tipo de giro","Ângulo de giro","Velocidade de giro"},
            new[]{"Só as mãos","Corpo inteiro","Cabana do lago","Caverna","Fundo preto","Contínuo","Instantâneo","Por etapas"},"Redefinir tudo","Aplicar",
            new[]{"Mostra só as mãos ou o corpo inteiro.","Velocidade do giro contínuo com o analógico direito.","Intensidade da vibração dos controles. 0% desativa a vibração.","O tamanho dos menus muda na próxima vez que você os abrir.","A distância dos menus muda na próxima vez que você os abrir.","Ajuste a espessura do raio branco do ponteiro.","Escolha o ambiente da próxima inicialização. Com fundo preto, só aparecem a tela, as mãos e o ponteiro.","O giro contínuo dura enquanto você inclina o analógico. Os outros modos giram um ângulo fixo de imediato ou em um movimento curto.","Ângulo de cada giro. Centralize o analógico para girar na mesma direção novamente.","Velocidade de cada etapa do giro."},
            "Restaura as opções de RV padrão.","Voltar sem salvar as alterações.","Aponte e aperte o gatilho. Mantenha-o pressionado para arrastar a barra.","Não foi possível salvar as opções.","O ambiente mudará ao reiniciar o jogo.","Alterações não salvas"),
        ["Dutch"]=new("Dutch","nl-NL","VR-opties","Pas je lichaam, draaibeweging en besturing in VR aan.",
            new[]{"Lichaam","Draaisnelheid","Trilling","Menugrootte","Menuafstand","Straaldikte","Startomgeving","Draaimodus","Draaihoek","Draaisnelheid"},
            new[]{"Alleen handen","Hele lichaam","Hut aan het meer","Grot","Zwart","Vloeiend","Direct","Stapsgewijs"},"Alles herstellen","Toepassen",
            new[]{"Toon alleen je handen of je hele lichaam.","Snelheid van vloeiend draaien met de rechterstick.","Trilsterkte van de controllers. Bij 0% staat trillen uit.","De nieuwe grootte geldt zodra je het spelmenu weer opent.","De nieuwe afstand geldt zodra je het spelmenu weer opent.","Pas de dikte van de witte aanwijsstraal aan.","Kies de omgeving voor de volgende start. Bij zwart zie je alleen het scherm, je handen en de aanwijzer.","Vloeiend draaien duurt zolang je de stick opzij houdt. De andere standen draaien een vaste hoek, direct of met een korte beweging.","Hoek per draai. Laat de stick los om opnieuw dezelfde kant op te draaien.","Snelheid van elke draaistap."},
            "Herstel de standaardwaarden van alle VR-opties.","Ga terug zonder op te slaan.","Wijs en druk de trekker in. Houd hem ingedrukt om een schuifregelaar te verslepen.","Opslaan mislukt.","De omgeving verandert bij de volgende start.","Niet-opgeslagen wijzigingen"),
        ["Finnish"]=new("Finnish","fi-FI","VR-asetukset","Säädä kehon näkymistä, kääntymistä ja VR-ohjausta.",
            new[]{"Keho","Kääntymisnopeus","Värinä","Valikon koko","Valikon etäisyys","Säteen leveys","Aloitusympäristö","Kääntymistapa","Kääntymiskulma","Kääntymisnopeus"},
            new[]{"Vain kädet","Koko keho","Järvenrantamökki","Luola","Musta","Jatkuva","Välitön","Askeleittain"},"Palauta kaikki","Käytä",
            new[]{"Näytä vain kädet tai koko keho.","Jatkuvan kääntymisen nopeus oikealla sauvalla.","Ohjainten värinän voimakkuus. 0 % poistaa värinän käytöstä.","Valikon koko muuttuu, kun avaat sen uudelleen.","Valikon etäisyys muuttuu, kun avaat sen uudelleen.","Säädä valkoisen osoitinsäteen leveyttä.","Valitse seuraavan käynnistyksen ympäristö. Mustalla taustalla näkyvät vain näyttö, kädet ja osoitin.","Jatkuva kääntyminen jatkuu, kunnes vapautat sauvan. Muut tilat kääntävät valitun kulman heti tai lyhyellä liikkeellä.","Yhden käännöksen kulma. Palauta sauva keskelle ennen uutta käännöstä samaan suuntaan.","Yhden kääntymisaskeleen nopeus."},
            "Palauta kaikki VR-oletusasetukset.","Palaa tallentamatta muutoksia.","Osoita ja paina liipaisinta. Vedä liukusäädintä pitämällä liipaisinta painettuna.","Tallennus epäonnistui.","Ympäristö vaihtuu seuraavalla käynnistyskerralla.","Tallentamattomia muutoksia"),
        ["Italian"]=new("Italian","it-IT","Opzioni VR","Regola corpo, rotazione e comandi in VR.",
            new[]{"Corpo","Velocità di rotazione","Vibrazione","Dimensioni menu","Distanza menu","Spessore del raggio","Ambiente iniziale","Tipo di rotazione","Angolo di rotazione","Velocità di rotazione"},
            new[]{"Solo mani","Corpo intero","Baita sul lago","Grotta","Sfondo nero","Continua","Istantanea","A passi"},"Ripristina tutto","Applica",
            new[]{"Mostra solo le mani o tutto il corpo.","Velocità della rotazione continua con la levetta destra.","Intensità della vibrazione dei controller. Lo 0% la disattiva.","Le dimensioni dei menu cambiano alla prossima apertura.","La distanza dei menu cambia alla prossima apertura.","Regola lo spessore del raggio bianco del puntatore.","Scegli l’ambiente per il prossimo avvio. Su sfondo nero vedrai solo schermo, mani e puntatore.","La rotazione continua dura finché inclini la levetta. Le altre modalità ruotano di un angolo fisso, subito o con un breve movimento.","Angolo di ogni rotazione. Riporta la levetta al centro per ruotare di nuovo nello stesso senso.","Velocità di ogni passo della rotazione."},
            "Ripristina le opzioni VR predefinite.","Torna indietro senza salvare.","Punta e premi il grilletto. Tienilo premuto per trascinare il cursore.","Impossibile salvare le opzioni.","L’ambiente cambierà al prossimo avvio.","Modifiche non salvate"),
        ["Polish"]=new("Polish","pl-PL","Opcje VR","Dostosuj widok ciała, obracanie i sterowanie w VR.",
            new[]{"Ciało","Prędkość obrotu","Wibracje","Rozmiar menu","Odległość od menu","Grubość promienia","Sceneria startowa","Tryb obrotu","Kąt obrotu","Prędkość obrotu"},
            new[]{"Tylko dłonie","Całe ciało","Chata nad jeziorem","Jaskinia","Czarne tło","Płynny","Natychmiastowy","Skokowy"},"Przywróć domyślne","Zastosuj",
            new[]{"Wyświetl tylko dłonie lub całe ciało.","Prędkość płynnego obrotu prawym drążkiem.","Siła wibracji kontrolerów. 0% wyłącza wibracje.","Rozmiar menu zmieni się przy następnym otwarciu.","Odległość od menu zmieni się przy następnym otwarciu.","Ustaw grubość białego promienia wskaźnika.","Wybierz scenerię przy następnym uruchomieniu. Na czarnym tle widać tylko ekran, dłonie i wskaźnik.","Płynny obrót trwa do zwolnienia drążka. Pozostałe tryby obracają o stały kąt od razu lub krótkim ruchem.","Kąt jednego obrotu. Ustaw drążek na środku przed kolejnym obrotem w tę samą stronę.","Prędkość pojedynczego kroku obrotu."},
            "Przywróć domyślne opcje VR.","Wróć bez zapisywania zmian.","Wskaż opcję i naciśnij spust. Przytrzymaj go, aby przesunąć suwak.","Nie udało się zapisać ustawień.","Sceneria zmieni się przy następnym uruchomieniu.","Niezapisane zmiany"),
        ["Ukrainian"]=new("Ukrainian","uk-UA","Налаштування VR","Налаштувати вигляд тіла, повороти й керування у VR.",
            new[]{"Тіло","Швидкість повороту","Вібрація","Розмір меню","Відстань до меню","Товщина променя","Початкове оточення","Режим повороту","Кут повороту","Швидкість повороту"},
            new[]{"Лише кисті","Усе тіло","Хатина біля озера","Печера","Чорне тло","Плавний","Миттєвий","Покроковий"},"Скинути все","Застосувати",
            new[]{"Показувати лише кисті рук або все тіло.","Швидкість плавного повороту правим стіком.","Сила вібрації контролерів. 0 % вимикає вібрацію.","Розмір меню зміниться під час наступного відкриття.","Відстань до меню зміниться під час наступного відкриття.","Налаштувати товщину білого променя вказівника.","Виберіть оточення для наступного запуску. На чорному тлі видно лише екран, руки й вказівник.","Плавний поворот триває, доки ви відхиляєте стік. Інші режими повертають на заданий кут миттєво або коротким рухом.","Кут одного повороту. Поверніть стік у центр, щоб знову повернутися в той самий бік.","Швидкість одного кроку повороту."},
            "Відновити типові налаштування VR.","Повернутися без збереження змін.","Наведіть вказівник і натисніть курок. Щоб пересунути повзунок, утримуйте курок.","Не вдалося зберегти налаштування.","Оточення зміниться під час наступного запуску.","Незбережені зміни"),
    };
    internal enum Text { Stow,Take,Pull,Occupied,Stand,Floor,HeightSaved,HeightSession,Pose,Item,Rotated,Normal,Saved,Unsaved,Templates,Mirrored,Copy,Move,Grab,Sticks,Save }
    private static readonly Dictionary<string,string[]> Hud = new()
    {
        ["en-US"]="Release grip to stow|Grip to take|Hold grip and pull|Occupied|Stand upright and hold X + Y again.|Height requires a valid VR floor level.|Standing height saved.|Height set for this session.|Hand pose|Item|Rotated|Normal|Saved|Unsaved|Templates|Mirrored|Copy|Move or rotate|Grip the HUD or holster|Left stick click · ammo side    Right · height|Release, F8 or Enter to save".Split('|'),
        ["de-DE"]="Grifftaste loslassen zum Verstauen|Grifftaste zum Nehmen|Grifftaste halten und ziehen|Belegt|Stell dich aufrecht hin und halte X + Y erneut gedrückt.|Die Bodenhöhe in VR konnte nicht ermittelt werden.|Standhöhe gespeichert.|Standhöhe für diese Sitzung eingestellt.|Handpose|Gegenstand|Gedreht|Normal|Gespeichert|Ungespeichert|Vorlagen|Gespiegelt|Kopie|Verschieben oder drehen|Anzeige oder Holster greifen|Stick drücken · links Munitionsseite, rechts Höhe|Loslassen, F8 oder Eingabe zum Speichern".Split('|'),
        ["ru-RU"]="Отпустите хват, чтобы убрать|Зажмите хват, чтобы взять|Зажмите хват и потяните|Занято|Встаньте прямо и снова зажмите X + Y.|Не удалось определить уровень пола в VR.|Рост сохранён.|Рост задан для этого сеанса.|Поза кисти|Предмет|Повёрнуто|Обычно|Сохранено|Не сохранено|Шаблоны|Отражено|Копия|Переместить или повернуть|Возьмитесь за индикатор или кобуру|Нажатие стика · левый — патроны, правый — рост|Отпустите или нажмите F8 или Enter для сохранения".Split('|'),
        ["fr-FR"]="Relâchez la prise pour ranger|Serrez la poignée pour prendre|Maintenez la prise et tirez|Occupé|Tenez-vous droit et maintenez à nouveau X + Y.|Impossible de détecter le niveau du sol en VR.|Taille enregistrée.|Taille définie pour cette session.|Pose de la main|Objet|Pivoté|Normal|Enregistré|Non enregistré|Modèles|En miroir|Copie|Déplacer ou pivoter|Saisissez l’affichage ou l’étui|Clic du stick · gauche pour les munitions, droit pour la taille|Relâchez ou appuyez sur F8 ou Entrée pour enregistrer".Split('|'),
        ["ja-JP"]="グリップを離して収納|グリップで取る|グリップを押したまま引く|使用中|直立して X + Y をもう一度長押ししてください。|VR の床の高さを検出できません。|身長を保存しました。|今回のみ身長を設定しました。|手のポーズ|アイテム|回転|通常|保存済み|未保存|テンプレート|左右反転|コピー|移動・回転|HUD またはホルスターをつかむ|スティック押し込み　左で弾薬の位置、右で高さ|離すか F8 または Enter で保存".Split('|'),
        ["ko-KR"]="그립을 놓아 보관|그립으로 집기|그립을 누른 채 당기기|사용 중|똑바로 서서 X + Y를 다시 길게 누르세요.|VR 바닥 높이를 확인할 수 없습니다.|키를 저장했습니다.|이번 세션의 키를 설정했습니다.|손 자세|아이템|회전|기본|저장됨|저장 안 됨|템플릿|좌우 반전|복사본|이동 또는 회전|HUD 또는 무기집 잡기|스틱 누르기 · 왼쪽은 탄약 위치, 오른쪽은 높이|놓거나 F8 또는 Enter를 눌러 저장".Split('|'),
        ["zh-CN"]="松开握把键收起|按握把键拿取|按住握把键并拉出|已占用|请站直并再次按住 X + Y。|无法检测 VR 地面高度。|已保存站立身高。|已为本次游戏设置身高。|手势|物品|已旋转|正常|已保存|未保存|模板|镜像|副本|移动或旋转|抓住界面或枪套|按下摇杆 · 左侧调整弹药位置，右侧调整高度|松开或按 F8 或回车键保存".Split('|'),
        ["zh-TW"]="放開握把鍵收起|按握把鍵拿取|按住握把鍵並拉出|使用中|請站直並再次按住 X + Y。|無法偵測 VR 地面高度。|已儲存站立身高。|已為本次遊戲設定身高。|手勢|物品|已旋轉|正常|已儲存|未儲存|範本|鏡像|副本|移動或旋轉|抓住介面或槍套|按下搖桿 · 左側調整彈藥位置，右側調整高度|放開或按 F8 或 Enter 鍵儲存".Split('|'),
        ["sv-SE"]="Släpp greppet för att lägga undan|Greppa för att ta|Håll greppet och dra|Upptagen|Stå upprätt och håll in X + Y igen.|Golvnivån i VR kunde inte fastställas.|Kroppslängden har sparats.|Kroppslängden gäller för den här sessionen.|Handposition|Föremål|Vridet|Normalt|Sparat|Ej sparat|Mallar|Spegelvänt|Kopia|Flytta eller vrid|Greppa gränssnittet eller hölstret|Tryck på spaken · vänster för ammunition, höger för höjd|Släpp eller tryck på F8 eller Enter för att spara".Split('|'),
        ["nb-NO"]="Slipp grepet for å legge bort|Grip for å ta|Hold grepet og trekk|Opptatt|Stå oppreist og hold inne X + Y igjen.|Fant ikke gulvnivået i VR.|Kroppshøyden er lagret.|Høyden gjelder denne økten.|Håndstilling|Gjenstand|Rotert|Normal|Lagret|Ikke lagret|Maler|Speilvendt|Kopi|Flytt eller roter|Grip grensesnittet eller hylsteret|Trykk på spaken · venstre for ammunisjon, høyre for høyde|Slipp eller trykk F8 eller Enter for å lagre".Split('|'),
        ["tr-TR"]="Kaldırmak için tutuşu bırak|Almak için kavra|Kavra ve çek|Dolu|Dik dur ve X + Y tuşlarını tekrar basılı tut.|VR zemin seviyesi algılanamadı.|Boy kaydedildi.|Boy bu oturum için ayarlandı.|El duruşu|Eşya|Döndürülmüş|Normal|Kaydedildi|Kaydedilmedi|Şablonlar|Yansıtıldı|Kopya|Taşı veya döndür|Göstergeyi veya kılıfı kavra|Çubuğa bas · sol mühimmat tarafı, sağ yükseklik|Kaydetmek için bırak veya F8 ya da Enter tuşuna bas".Split('|'),
        ["es-ES"]="Suelta el agarre para guardar|Agarra para recoger|Mantén el agarre y tira|Ocupado|Ponte de pie y vuelve a mantener pulsados X + Y.|No se ha podido detectar el nivel del suelo en RV.|Altura guardada.|Altura ajustada para esta sesión.|Postura de la mano|Objeto|Girado|Normal|Guardado|Sin guardar|Plantillas|Reflejado|Copia|Mover o girar|Agarra el indicador o la funda|Pulsa el stick · izquierdo para munición, derecho para altura|Suelta o pulsa F8 o Intro para guardar".Split('|'),
        ["pt-PT"]="Solta para guardar|Agarra para pegar|Mantém o botão de agarrar e puxa|Ocupado|Põe-te de pé e volta a manter X + Y premidos.|Não foi possível detetar o nível do chão em RV.|Altura guardada.|Altura ajustada para esta sessão.|Posição da mão|Objeto|Rodado|Normal|Guardado|Por guardar|Modelos|Espelhado|Cópia|Mover ou rodar|Agarra o indicador ou o coldre|Prime o manípulo · esquerdo para munições, direito para altura|Solta ou prime F8 ou Enter para guardar".Split('|'),
        ["pt-BR"]="Solte para guardar|Aperte para pegar|Segure o botão de agarrar e puxe|Ocupado|Fique em pé e segure X + Y novamente.|Não foi possível detectar o nível do chão em RV.|Altura salva.|Altura definida para esta sessão.|Posição da mão|Item|Girado|Normal|Salvo|Não salvo|Modelos|Espelhado|Cópia|Mover ou girar|Segure o indicador ou o coldre|Pressione o analógico · esquerdo para munição, direito para altura|Solte ou pressione F8 ou Enter para salvar".Split('|'),
        ["nl-NL"]="Laat los om op te bergen|Grijp om te pakken|Houd vast en trek|Bezet|Ga rechtop staan en houd X + Y opnieuw ingedrukt.|Het vloerniveau in VR is niet gevonden.|Lengte opgeslagen.|Lengte ingesteld voor deze sessie.|Handhouding|Voorwerp|Gedraaid|Normaal|Opgeslagen|Niet opgeslagen|Sjablonen|Gespiegeld|Kopie|Verplaatsen of draaien|Pak het scherm of de holster vast|Druk op de stick · links voor munitie, rechts voor hoogte|Laat los of druk op F8 of Enter om op te slaan".Split('|'),
        ["fi-FI"]="Vapauta ote asettaaksesi säilöön|Tartu ottaaksesi|Pidä ote ja vedä|Varattu|Seiso suorassa ja pidä X + Y uudelleen pohjassa.|VR-lattian tasoa ei löytynyt.|Pituus tallennettu.|Pituus asetettu tälle pelikerralle.|Käden asento|Esine|Käännetty|Normaali|Tallennettu|Ei tallennettu|Mallit|Peilattu|Kopio|Siirrä tai kierrä|Tartu näyttöön tai koteloon|Paina sauvaa · vasen vaihtaa ammuspuolta, oikea korkeutta|Vapauta tai tallenna painamalla F8 tai Enter".Split('|'),
        ["it-IT"]="Rilascia la presa per riporre|Afferra per prendere|Mantieni la presa e tira|Occupato|Stai in piedi e tieni di nuovo premuti X + Y.|Impossibile rilevare il livello del pavimento in VR.|Altezza salvata.|Altezza impostata per questa sessione.|Posa della mano|Oggetto|Ruotato|Normale|Salvato|Non salvato|Modelli|Speculare|Copia|Sposta o ruota|Afferra l’interfaccia o la fondina|Premi la levetta · sinistra per munizioni, destra per altezza|Rilascia o premi F8 o Invio per salvare".Split('|'),
        ["pl-PL"]="Puść, aby schować|Chwyć, aby wziąć|Przytrzymaj chwyt i pociągnij|Zajęte|Stań prosto i ponownie przytrzymaj X + Y.|Nie wykryto poziomu podłogi w VR.|Wzrost zapisany.|Ustawiono wzrost na tę sesję.|Ułożenie dłoni|Przedmiot|Obrócono|Normalnie|Zapisano|Nie zapisano|Szablony|Odbicie lustrzane|Kopia|Przenieś lub obróć|Chwyć wskaźnik lub kaburę|Naciśnij drążek · lewy zmienia stronę amunicji, prawy wysokość|Puść lub naciśnij F8 albo Enter, aby zapisać".Split('|'),
        ["uk-UA"]="Відпустіть хват, щоб сховати|Стисніть, щоб узяти|Утримуйте хват і потягніть|Зайнято|Станьте прямо й знову затисніть X + Y.|Не вдалося визначити рівень підлоги у VR.|Зріст збережено.|Зріст задано для цього сеансу.|Положення кисті|Предмет|Повернуто|Звичайно|Збережено|Не збережено|Шаблони|Віддзеркалено|Копія|Перемістити або повернути|Візьміться за індикатор або кобуру|Натискання стіка · лівий — набої, правий — висота|Відпустіть або натисніть F8 чи Enter для збереження".Split('|'),
    };
    internal string this[Text key] => Hud[Tag][(int)key];
    internal static VrLocale For(string name)=>All.TryGetValue(name??"",out var v)?v:All["English"];
    // The game embeds CoreCLR with invariant globalization. Named cultures throw.
    internal string Upper(string s)=>(Tag=="tr-TR"?s.Replace('i','İ').Replace('ı','I'):s.Replace("ß","SS")).ToUpperInvariant();
    private static readonly Dictionary<string,string[]> Speeds=new(){
        ["en-US"]=new[]{"Slow","Normal","Fast","Very fast"},
        ["de-DE"]=new[]{"Langsam","Normal","Schnell","Sehr schnell"},
        ["ru-RU"]=new[]{"Медленно","Обычно","Быстро","Очень быстро"},
        ["fr-FR"]=new[]{"Lente","Normale","Rapide","Très rapide"},
        ["ja-JP"]=new[]{"遅い","標準","速い","とても速い"},
        ["ko-KR"]=new[]{"느리게","보통","빠르게","매우 빠르게"},
        ["zh-CN"]=new[]{"慢","正常","快","很快"},
        ["zh-TW"]=new[]{"慢","一般","快","很快"},
        ["sv-SE"]=new[]{"Långsam","Normal","Snabb","Mycket snabb"},
        ["nb-NO"]=new[]{"Sakte","Normal","Rask","Svært rask"},
        ["tr-TR"]=new[]{"Yavaş","Normal","Hızlı","Çok hızlı"},
        ["es-ES"]=new[]{"Lenta","Normal","Rápida","Muy rápida"},
        ["pt-PT"]=new[]{"Lenta","Normal","Rápida","Muito rápida"},
        ["pt-BR"]=new[]{"Lenta","Normal","Rápida","Muito rápida"},
        ["nl-NL"]=new[]{"Langzaam","Normaal","Snel","Zeer snel"},
        ["fi-FI"]=new[]{"Hidas","Normaali","Nopea","Erittäin nopea"},
        ["it-IT"]=new[]{"Lenta","Normale","Veloce","Molto veloce"},
        ["pl-PL"]=new[]{"Wolno","Normalnie","Szybko","Bardzo szybko"},
        ["uk-UA"]=new[]{"Повільно","Звичайно","Швидко","Дуже швидко"}
    };
    internal string Distance(int cm,bool imperial){
        if(imperial){
            int inches=(int)Math.Round(cm/2.54);
            return $"{inches/12} ft {inches%12} in";
        }
        string v=(cm/100m).ToString("0.##",CultureInfo.InvariantCulture);
        return (Tag is "en-US" or "ja-JP" or "ko-KR" or "zh-CN" or "zh-TW"?v:v.Replace('.',','))+" m";
    }
    private string Percent(int n)=>Tag=="tr-TR"?"%"+n:n+(Tag is "de-DE" or "ru-RU" or "uk-UA" or "fr-FR" or "fi-FI" or "nb-NO" or "sv-SE" or "es-ES"?" %":"%");
    internal string Code=>Entry.EndsWith(" RV",StringComparison.Ordinal)?"RV":"VR";
    internal string Value(int k,int n,bool imperial=false)=>k switch{
        0=>Choices[n], 6=>Choices[2+n], 7=>Choices[5+n],
        4=>Distance(n,imperial),
        8=>n+"°", 9=>Speeds[Tag][Array.IndexOf(VrPreferences.Steps[9],n)],
        _=>Percent(n)
    };
}
