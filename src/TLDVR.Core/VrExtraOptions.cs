namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private string ExtraValue(int k)=>k==15 ? ExtraWords()[vrDraft[k]==1?9:8] : k==16 ? (vrDraft[k]==0?DotText().off:"+"+vrDraft[k]+" cm") : k==13 ? vrDraft[k]+"%" : k==12 ? (vrDraft[k]==0?vrWords.Defaults:vrDraft[k]+"%") : vrDraft[k]==1?DotText().on:DotText().off;
    private string ExtraLabel(int k)=>k==19 ? (vrWords.Tag=="de-DE"?"Distanzgriff":"Distance grab") :
        k>=14 ? ControlLabels()[k-14] : k==13 ? SmoothingLabel() : k==12 ? StickLabel() : DotText().label;

    private string ExtraHelp(int k)
    {
        if(k==19)return vrWords.Tag=="de-DE"
            ? "Zeige mit einer freien Hand auf einen losen Gegenstand und halte Grip. Für Behälter nutze den Trigger."
            : "Point a free hand at a loose item and hold Grip. Use Trigger for containers.";
        string text=ExtraWords()[k-11];
        if(k!=15)return text;
        string control=vrWheelKey.Length>0?vrWheelKey:vrWords.Tag switch {
            "de-DE"=>"die Radialmenütaste", "fr-FR"=>"la touche du menu radial",
            "es-ES"=>"el botón radial", "ru-RU"=>"кнопку кругового меню",
            "ja-JP"=>"ラジアルメニューボタン", "ko-KR"=>"원형 메뉴 버튼", "zh-CN"=>"轮盘键", "zh-TW"=>"輪盤鍵",
            "it-IT"=>"il tasto radiale", "nl-NL"=>"de menuknop", "sv-SE"=>"radialknappen",
            "nb-NO" or "no-NO"=>"radialknappen", "fi-FI"=>"valikkopainike", "tr-TR"=>"radyal menü",
            "pl-PL"=>"przycisk menu kołowego", "uk-UA"=>"кнопку кругового меню",
            "pt-PT" or "pt-BR"=>"o botão do menu radial", _=>"the radial menu button"
        };
        return text.Replace("{wheel}",control);
    }
    private string[] ExtraWords()=>vrWords.Tag switch
    {
        "de-DE"=>new[]{
            "Markiert Gegenstände in Reichweite. In Fortschrittsringen bleibt der Punkt immer sichtbar.",
            "Legt fest, wie weit du den Stick bewegen musst, bis er reagiert. Erhöhe den Wert, wenn du dich ungewollt bewegst.",
            "Dämpft kleine Handbewegungen beim Zielen. Höhere Werte beruhigen die Hand, können sie aber träger wirken lassen.",
            "Zum Auswählen im Menü genügt eine kleinere Stickbewegung. Dein Lauftempo bleibt gleich.",
            "Halte {wheel}, bewege die Hand und lass {wheel} zum Auswählen los. Mit Stick drückst du kurz {wheel}, wählst mit dem linken Stick und bestätigst mit dem Trigger.",
            "Vergrößert die Reichweite der Hand für Gegenstände und Behälter um bis zu 15 cm.",
            "Tippe den Trigger zum Öffnen von Türen oder Durchsuchen von Behältern kurz an. Lass die Hand in der Nähe.",
            "Zeigt die Sprintausdauer rechts und die Zielausdauer beim Spannen des Bogens oder beim beidhändigen Zielen mit dem Gewehr.",
            "Hand",
            "Stick"},
        "fr-FR"=>new[]{
            "Affiche un point sur les objets proches. Il reste visible au centre des anneaux de progression.",
            "Augmentez la zone neutre si le stick réagit au repos.",
            "Atténue les tremblements en visant. Un réglage élevé ralentit la réponse.",
            "Déplacez moins le stick pour naviguer dans les menus.",
            "Maintenez {wheel} et déplacez la main, puis relâchez. Ou appuyez sur {wheel}, inclinez le stick gauche et validez avec la gâchette.",
            "Ajoute jusqu’à 15 cm pour saisir un objet ou atteindre un contenant.",
            "Appuyez brièvement sur la gâchette pour ouvrir une porte ou fouiller. Gardez la main à proximité.",
            "Affiche l’endurance à la main pendant le sprint ou la visée avec un arc ou un fusil.",
            "Main",
            "Stick"},
        "es-ES"=>new[]{
            "Muestra un punto sobre los objetos cercanos. Siempre se ve en el centro del anillo de progreso.",
            "Sube el valor si la palanca responde al estar en reposo.",
            "Suaviza los temblores al apuntar. Un valor alto ralentiza la respuesta.",
            "Mueve menos la palanca para navegar por los menús.",
            "Mantén {wheel}, mueve la mano y suelta. O pulsa {wheel}, elige con la palanca izquierda y confirma con el gatillo.",
            "Añade hasta 15 cm al alcance para objetos y contenedores.",
            "Toca el gatillo para abrir puertas o registrar contenedores. Mantén la mano cerca.",
            "Muestra en la mano la resistencia al correr o apuntar con arco o rifle.",
            "Mano",
            "Palanca"},
        "ru-RU"=>new[]{
            "Отмечает ближайшие предметы точкой. В центре кольца прогресса точка видна всегда.",
            "Увеличьте зону, если стик реагирует в покое.",
            "Уменьшает дрожание при прицеливании. Чем выше значение, тем медленнее отклик.",
            "Для выбора в меню достаточно слабее отклонить стик.",
            "Зажмите {wheel}, двигайте рукой и отпустите. Или нажмите {wheel}, выберите левым стиком и подтвердите курком.",
            "Увеличивает дальность захвата предметов и доступа к контейнерам на 15 см или меньше.",
            "Нажмите курок один раз, чтобы открыть дверь или обыскать контейнер. Держите руку рядом.",
            "Показывает запас сил у руки при беге и прицеливании из лука или винтовки.",
            "Рука",
            "Стик"},
        "ja-JP"=>new[]{
            "近くの物に点を表示します。オフにしても進行状況を示すリングの中央には点が残ります。",
            "スティックが勝手に反応するときは値を上げます。",
            "照準時の手ぶれを抑えます。値が高いほど反応が遅くなります。",
            "小さなスティック操作でメニューを移動できます。",
            "{wheel}を押しながら手を動かし、離して決定。スティックの場合は{wheel}を押し、左スティックで選び、トリガーで決定します。",
            "物や容器に手が届く範囲を最大15 cm広げます。",
            "ドアを開く時や容器を調べる時はトリガーを一度押し、手を近くに保ちます。",
            "ダッシュ時や弓・ライフルで狙う時に手元にスタミナを表示します。",
            "手",
            "スティック"},
        "ko-KR"=>new[]{
            "가까운 물건에 점을 표시합니다. 이 설정을 꺼도 진행 표시 원 가운데에는 점이 보입니다.",
            "스틱을 움직이지 않아도 반응하면 값을 높이세요.",
            "조준 시 손 떨림을 줄입니다. 값이 높으면 반응이 느려집니다.",
            "스틱을 조금만 움직여도 메뉴를 탐색합니다.",
            "{wheel}를 누른 채 손을 움직이고 놓으세요. 스틱 모드에서는 {wheel}를 누르고 왼쪽 스틱으로 고른 뒤 트리거로 확인하세요.",
            "물건과 보관함에 손이 닿는 거리를 최대 15 cm 늘립니다.",
            "문을 열거나 보관함을 조사할 때 트리거를 한 번만 누르고 손을 가까이 두세요.",
            "달리거나 활과 소총을 조준할 때 손에 지구력을 표시합니다.",
            "손",
            "스틱"},
        "zh-CN"=>new[]{
            "在附近的物品上显示圆点。关闭后，进度环中央仍会显示圆点。",
            "摇杆静止时若有漂移，请调高此值。",
            "减轻瞄准时的手抖。数值越高，反应越慢。",
            "轻推摇杆即可浏览菜单。",
            "按住 {wheel} 并移动手，松开确认。摇杆模式下轻按 {wheel}，用左摇杆选择，扣扳机确认。",
            "将拿取物品和使用容器的距离增加最多 15 厘米。",
            "打开门或搜查容器时轻扣一次扳机，手保持在附近。",
            "冲刺或用弓和步枪瞄准时，在手边显示耐力。",
            "手部动作",
            "摇杆"},
        "zh-TW"=>new[]{
            "在附近的物品上顯示圓點。關閉後，進度環中央仍會顯示圓點。",
            "搖桿靜止時若有飄移，請調高此值。",
            "減輕瞄準時的手抖。數值越高，反應越慢。",
            "輕推搖桿即可瀏覽選單。",
            "按住 {wheel} 並移動手，放開確認。搖桿模式下輕按 {wheel}，用左搖桿選擇，扣扳機確認。",
            "將拿取物品和使用容器的距離增加最多 15 公分。",
            "開門或搜尋容器時輕扣一次扳機，手保持在附近。",
            "衝刺或用弓和步槍瞄準時，在手邊顯示耐力。",
            "手部動作",
            "搖桿"},
        "it-IT"=>new[]{
            "Mostra un punto sugli oggetti vicini. Il punto resta visibile al centro dell’anello di avanzamento.",
            "Aumenta la zona se la levetta reagisce a riposo.",
            "Riduce il tremolio mentre miri. Un valore alto rallenta la risposta.",
            "Basta spostare meno la levetta nei menu.",
            "Tieni {wheel}, muovi la mano e rilascia. Oppure premi {wheel}, scegli con la levetta sinistra e conferma con il grilletto.",
            "Aumenta la portata per oggetti e contenitori fino a 15 cm.",
            "Tocca il grilletto per aprire o cercare. Tieni la mano vicina.",
            "Mostra la resistenza sulla mano durante lo scatto e la mira con arco o fucile.",
            "Mano",
            "Levetta"},
        "nl-NL"=>new[]{
            "Toont een stip bij voorwerpen in de buurt. In een voortgangsring blijft de stip zichtbaar.",
            "Verhoog dit als de stick in rust reageert.",
            "Vermindert trillen bij het richten. Een hogere waarde vertraagt de reactie.",
            "Beweeg de stick minder om in menu’s te kiezen.",
            "Houd {wheel} vast, beweeg je hand en laat los. Of tik op {wheel}, kies met de linkerstick en bevestig met de trekker.",
            "Vergroot het bereik voor voorwerpen en containers met maximaal 15 cm.",
            "Tik op de trekker om te openen of te doorzoeken. Houd je hand dichtbij.",
            "Toont je uithoudingsvermogen bij je hand tijdens sprinten en richten met boog of geweer.",
            "Hand",
            "Stick"},
        "sv-SE"=>new[]{
            "Visar en punkt på föremål i närheten. Punkten syns alltid i mitten av förloppsringen.",
            "Öka värdet om spaken reagerar i vila.",
            "Minskar skakningar när du siktar. Höga värden ger långsammare svar.",
            "Rör spaken mindre för att välja i menyer.",
            "Håll {wheel}, flytta handen och släpp. Eller tryck på {wheel}, välj med vänster spak och bekräfta med avtryckaren.",
            "Ökar räckvidden för föremål och behållare med upp till 15 cm.",
            "Tryck kort på avtryckaren för att öppna eller söka. Håll handen nära.",
            "Visar uthållighet vid handen när du springer eller siktar med båge eller gevär.",
            "Hand",
            "Spak"},
        "nb-NO"=>new[]{
            "Viser en prikk på gjenstander i nærheten. Prikken vises alltid midt i fremdriftsringen.",
            "Øk verdien hvis spaken reagerer i ro.",
            "Reduserer skjelving når du sikter. Høye verdier gir tregere respons.",
            "Beveg spaken mindre for å velge i menyer.",
            "Hold {wheel}, flytt hånden og slipp. Eller trykk på {wheel}, velg med venstre spak og bekreft med avtrekkeren.",
            "Øker rekkevidden for gjenstander og beholdere med opptil 15 cm.",
            "Trykk kort på avtrekkeren for å åpne eller lete. Hold hånden nær.",
            "Viser utholdenhet ved hånden når du løper eller sikter med bue eller rifle.",
            "Hånd",
            "Spak"},
        "fi-FI"=>new[]{
            "Näyttää pisteen lähellä olevissa esineissä. Piste näkyy aina edistymisrenkaan keskellä.",
            "Suurenna arvoa, jos sauva reagoi levossa.",
            "Vähentää käsien tärinää tähdätessä. Suuri arvo hidastaa vastetta.",
            "Liikuta sauvaa vähemmän valikoissa.",
            "Pidä {wheel} pohjassa, siirrä kättä ja vapauta. Tai paina {wheel}, valitse vasemmalla sauvalla ja vahvista liipaisimella.",
            "Lisää esineiden ja säiliöiden ulottuvuutta enintään 15 cm.",
            "Avaa tai tutki napauttamalla liipaisinta. Pidä käsi lähellä.",
            "Näyttää kestävyyden käden vieressä juostessa tai jousella tai kiväärillä tähdätessä.",
            "Käsi",
            "Sauva"},
        "tr-TR"=>new[]{
            "Yakındaki nesnelerde bir nokta gösterir. İlerleme halkasının ortasındaki nokta hep görünür.",
            "Çubuk boşta tepki verirse değeri artırın.",
            "Nişan alırken titremeyi azaltır. Yüksek değer tepkiyi yavaşlatır.",
            "Menülerde seçim için çubuğu daha az hareket ettirin.",
            "{wheel} tuşunu tutup elinizi hareket ettirin ve bırakın. Veya {wheel} tuşuna dokunup sol çubukla seçin ve tetikle onaylayın.",
            "Eşyalara ve kaplara erişimi en fazla 15 cm artırır.",
            "Açmak veya aramak için tetiğe bir kez basın. Elinizi yakında tutun.",
            "Koşarken veya yay ya da tüfekle nişan alırken elde dayanıklılığı gösterir.",
            "El",
            "Çubuk"},
        "pl-PL"=>new[]{
            "Pokazuje kropkę na pobliskich przedmiotach. Kropka pozostaje widoczna pośrodku pierścienia postępu.",
            "Zwiększ wartość, jeśli drążek reaguje w spoczynku.",
            "Ogranicza drżenie przy celowaniu. Wyższa wartość spowalnia reakcję.",
            "Wystarczy lżej wychylić drążek w menu.",
            "Przytrzymaj {wheel}, przesuń dłoń i puść. Lub naciśnij {wheel}, wybierz lewym drążkiem i zatwierdź spustem.",
            "Zwiększa zasięg dłoni dla przedmiotów i pojemników do 15 cm ponad normę.",
            "Naciśnij spust raz, aby otworzyć lub przeszukać. Trzymaj rękę blisko.",
            "Pokazuje przy dłoni wytrzymałość podczas sprintu lub celowania z łuku lub karabinu.",
            "Dłoń",
            "Drążek"},
        "uk-UA"=>new[]{
            "Позначає найближчі предмети крапкою. У центрі кільця поступу крапку видно завжди.",
            "Збільште зону, якщо стік реагує в стані спокою.",
            "Зменшує тремтіння під час прицілювання. Вищі значення сповільнюють реакцію.",
            "Для вибору в меню менше відхиляйте стік.",
            "Затисніть {wheel}, рухайте рукою та відпустіть. Або натисніть {wheel}, виберіть лівим стіком і підтвердьте курком.",
            "Збільшує досяжність предметів і контейнерів до 15 см додатково.",
            "Натисніть курок раз, щоб відчинити або обшукати. Тримайте руку поруч.",
            "Показує витривалість біля руки під час бігу й прицілювання з лука або гвинтівки.",
            "Рука",
            "Стік"},
        "pt-PT"=>new[]{
            "Mostra um ponto nos objetos próximos. O ponto fica sempre visível no centro do anel de progresso.",
            "Aumenta se o analógico reagir em repouso.",
            "Reduz o tremor ao apontar. Valores altos tornam a resposta mais lenta.",
            "Move menos o analógico nos menus.",
            "Mantém {wheel}, move a mão e solta. Ou prime {wheel}, escolhe com o analógico esquerdo e confirma com o gatilho.",
            "Aumenta o alcance para objetos e recipientes até 15 cm.",
            "Prime o gatilho uma vez para abrir ou procurar. Mantém a mão perto.",
            "Mostra a resistência na mão ao correr ou apontar com arco ou espingarda.",
            "Mão",
            "Analógico"},
        "pt-BR"=>new[]{
            "Mostra um ponto nos objetos próximos. O ponto fica sempre visível no centro do anel de progresso.",
            "Aumente se o analógico reagir em repouso.",
            "Reduz o tremor ao mirar. Valores altos tornam a resposta mais lenta.",
            "Mova menos o analógico nos menus.",
            "Segure {wheel}, mova a mão e solte. Ou toque em {wheel}, escolha com o analógico esquerdo e confirme com o gatilho.",
            "Aumenta o alcance para objetos e recipientes em até 15 cm.",
            "Aperte o gatilho uma vez para abrir ou vasculhar. Mantenha a mão perto.",
            "Mostra o vigor na mão ao correr ou mirar com arco ou rifle.",
            "Mão",
            "Analógico"},
        _=>new[]{
            "Shows a dot on nearby objects. The dot stays visible in the centre of progress rings.",
            "Sets how far you need to move the stick before it responds. Increase this if you drift. Default uses the game's thresholds.",
            "Reduces small hand movements when aiming. Higher values steady your hands but can make them feel slower.",
            "Move the stick less to navigate menus. This does not change your walking speed.",
            "Hold {wheel} and move your hand, then release to select. With the stick, tap {wheel}, tilt the left stick and press the trigger.",
            "Adds up to 15 cm to your hand's reach for items and containers.",
            "Tap the trigger once to open a door or search a container instead of holding it. Keep your hand nearby.",
            "Shows sprint stamina on your right hand and aim stamina when drawing a bow or holding a rifle with both hands.",
            "Hand",
            "Thumbstick"},
    };

    private string[] ControlLabels()=>vrWords.Tag switch
    {
        "de-DE"=>new[]{"Stick-Empfindlichkeit im Menü","Radialmenü steuern","Greifweite","Zum Öffnen antippen","Sprinten und Zielen"},
        "fr-FR"=>new[]{"Stick plus sensible","Roue au stick","Portée en plus","Appui bref","Endurance en main"},
        "ru-RU"=>new[]{"Чувствительность меню","Колесо стиком","Радиус захвата","Одно нажатие","Выносливость на руке"},
        "ja-JP"=>new[]{"メニューのスティック補助","スティックで円形メニュー","つかめる距離を延長","トリガーを一度押す","手元にスタミナ表示"},
        "ko-KR"=>new[]{"메뉴 스틱 보정","스틱으로 원형 메뉴 선택","잡기 거리 추가","트리거 한 번 누르기","손에 스태미나 표시"},
        "zh-CN"=>new[]{"菜单摇杆辅助","摇杆操作轮盘","额外抓取距离","轻按扳机","手部体力条"},
        "zh-TW"=>new[]{"選單搖桿輔助","搖桿操作輪盤","額外抓取距離","輕按扳機","手部體力條"},
        "sv-SE"=>new[]{"Spakhjälp i menyer","Hjul med styrspak","Extra räckvidd","Tryck en gång","Uthållighet vid handen"},
        "nb-NO"=>new[]{"Spakhjelp i menyer","Hjul med styrespak","Ekstra rekkevidde","Ett trykk","Utholdenhet ved hånden"},
        "tr-TR"=>new[]{"Menü çubuğu yardımı","Çubukla dairesel menü","Ek erişim","Tetiğe tek basış","Elde dayanıklılık"},
        "es-ES"=>new[]{"Ayuda de stick en menús","Rueda con stick","Alcance adicional","Pulsación única","Aguante en la mano"},
        "pt-PT"=>new[]{"Ajuda do analógico","Roda com analógico","Alcance extra","Toque no gatilho","Resistência na mão"},
        "pt-BR"=>new[]{"Ajuda do analógico","Roda com analógico","Alcance extra","Toque no gatilho","Vigor na mão"},
        "nl-NL"=>new[]{"Stickhulp in menu’s","Keuzewiel met stick","Extra bereik","Eén keer drukken","Conditie bij hand"},
        "fi-FI"=>new[]{"Valikon sauva-apu","Valintapyörä sauvalla","Lisäulottuvuus","Yksi painallus","Kestävyys kädessä"},
        "it-IT"=>new[]{"Aiuto stick nei menu","Ruota con stick","Portata extra","Premi una volta","Resistenza sulla mano"},
        "pl-PL"=>new[]{"Pomoc drążka w menu","Koło drążkiem","Dodatkowy zasięg","Jedno naciśnięcie","Kondycja przy dłoni"},
        "uk-UA"=>new[]{"Допомога стіка в меню","Колесо стіком","Додаткова досяжність","Одне натискання","Витривалість біля руки"},
        _=>new[]{"Menu stick sensitivity","Radial menu controls","Interaction reach","Tap to open","Sprint and aim meters"}
    };

    private string SmoothingLabel()=>vrWords.Tag switch
    {
        "de-DE"=>"Handstabilisierung", "fr-FR"=>"Stabilisation des mains",
        "ru-RU"=>"Сглаживание рук", "ja-JP"=>"手の動きの補正",
        "ko-KR"=>"손 움직임 보정", "zh-CN"=>"手部防抖", "zh-TW"=>"手部防抖",
        "sv-SE"=>"Handstabilisering", "nb-NO"=>"Håndstabilisering",
        "tr-TR"=>"El sabitleme", "es-ES"=>"Estabilización de manos",
        "pt-PT" or "pt-BR"=>"Estabilização das mãos", "nl-NL"=>"Handstabilisatie",
        "fi-FI"=>"Käsien vakautus", "it-IT"=>"Stabilizzazione mani",
        "pl-PL"=>"Stabilizacja dłoni", "uk-UA"=>"Стабілізація рук",
        _=>"Hand smoothing"
    };

    private string StickLabel()=>vrWords.Tag switch
    {
        "de-DE"=>"Stick-Totzone", "fr-FR"=>"Zone morte des sticks",
        "ru-RU"=>"Мёртвая зона стиков", "ja-JP"=>"スティックのデッドゾーン",
        "ko-KR"=>"스틱 데드존", "zh-CN"=>"摇杆死区", "zh-TW"=>"搖桿死區",
        "sv-SE"=>"Spakarnas dödzon", "nb-NO"=>"Dødsone for styrespak",
        "tr-TR"=>"Çubuk ölü bölgesi", "es-ES"=>"Zona muerta de palancas",
        "pt-PT" or "pt-BR"=>"Zona morta dos analógicos", "nl-NL"=>"Dode zone van sticks",
        "fi-FI"=>"Sauvojen kuollut alue", "it-IT"=>"Zona morta delle levette",
        "pl-PL"=>"Martwa strefa drążków", "uk-UA"=>"Мертва зона стіків",
        _=>"Thumbstick dead zone"
    };

    private (string label,string on,string off) DotText()=>vrWords.Tag switch
    {
        "de-DE"=>("Interaktionspunkt","An","Aus"),
        "ru-RU"=>("Точка взаимодействия","Вкл.","Выкл."),
        "fr-FR"=>("Point d’interaction","Activé","Désactivé"),
        "ja-JP"=>("操作ポイント","オン","オフ"),
        "ko-KR"=>("상호작용 표시점","켜기","끄기"),
        "zh-CN"=>("交互光点","开","关"),
        "zh-TW"=>("互動光點","開","關"),
        "sv-SE"=>("Interaktionspunkt","På","Av"),
        "nb-NO"=>("Samhandlingspunkt","På","Av"),
        "tr-TR"=>("Etkileşim noktası","Açık","Kapalı"),
        "es-ES"=>("Punto de interacción","Sí","No"),
        "pt-PT" or "pt-BR"=>("Ponto de interação","Ativado","Desativado"),
        "nl-NL"=>("Interactiepunt","Aan","Uit"),
        "fi-FI"=>("Toimintapiste","Päällä","Pois"),
        "it-IT"=>("Punto di interazione","Sì","No"),
        "pl-PL"=>("Punkt interakcji","Wł.","Wył."),
        "uk-UA"=>("Точка взаємодії","Увімк.","Вимк."),
        _=>("Interaction dot","On","Off")
    };
}
