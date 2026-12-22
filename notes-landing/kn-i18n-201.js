// The 2.0.1 texts of every page, in every language. It loads after the other kn-i18n files, so a text given here
// replaces an older one with the same key. The English text is in the pages themselves.
(function () {
  var keys = ["h201_tabs"];
  var texts = {
    "it": ["Con una sola nota aperta non ci sono schede. Quando la barra del titolo si riempie, si restringono le schede e poi la casella di ricerca, e le schede che non ci stanno finiscono nell'elenco dietro la freccia. In una finestra stretta la casella di ricerca si riduce alla sua icona, e <code>F3</code> la apre."],
    "es": ["Con una sola nota abierta no hay pestañas. Cuando la barra de título se llena, se estrechan las pestañas y después el cuadro de búsqueda, y las pestañas que no caben pasan a la lista de la flecha. En una ventana estrecha el cuadro de búsqueda se reduce a su icono, y <code>F3</code> lo abre."],
    "fr": ["Avec une seule note ouverte, il n'y a pas d'onglets. Quand la barre de titre se remplit, les onglets puis le champ de recherche rétrécissent, et les onglets qui ne tiennent pas passent dans la liste derrière la flèche. Dans une fenêtre étroite, le champ de recherche se réduit à son icône, et <code>F3</code> l'ouvre."],
    "de": ["Bei nur einer geöffneten Notiz gibt es keine Tabs. Wird die Titelleiste voll, werden erst die Tabs und dann das Suchfeld schmaler, und Tabs ohne Platz kommen in die Liste hinter dem Pfeil. In einem schmalen Fenster schrumpft das Suchfeld auf sein Symbol, und <code>F3</code> öffnet es."],
    "pt": ["Com uma só nota aberta não há abas. Quando a barra de título enche, as abas e depois a caixa de pesquisa ficam mais estreitas, e as abas que não cabem vão para a lista da seta. Em uma janela estreita a caixa de pesquisa se reduz ao seu ícone, e <code>F3</code> a abre."],
    "nb": ["Med bare ett notat åpent er det ingen faner. Når tittellinjen fylles opp, blir fanene og deretter søkefeltet smalere, og faner som ikke får plass, havner i listen bak pilen. I et smalt vindu krymper søkefeltet til ikonet sitt, og <code>F3</code> åpner det."],
    "sv": ["Med bara en anteckning öppen finns inga flikar. När namnlisten fylls blir flikarna och sedan sökrutan smalare, och flikar som inte får plats hamnar i listan bakom pilen. I ett smalt fönster krymper sökrutan till sin ikon, och <code>F3</code> öppnar den."],
    "pl": ["Przy jednej otwartej notatce nie ma kart. Gdy pasek tytułu się zapełnia, zwężają się karty, a potem pole wyszukiwania, a karty, które się nie mieszczą, trafiają na listę pod strzałką. W wąskim oknie pole wyszukiwania zwija się do ikony, a <code>F3</code> je otwiera."],
    "cs": ["S jedinou otevřenou poznámkou tu karty nejsou. Když se záhlaví zaplní, zúží se karty a potom vyhledávací pole, a karty, které se nevejdou, jsou v seznamu pod šipkou. V úzkém okně se vyhledávací pole složí do ikony a <code>F3</code> ho otevře."],
    "sl": ["Ko je odprt samo en zapisek, zavihkov ni. Ko se naslovna vrstica napolni, se zožijo zavihki in nato iskalno polje, zavihki, ki jim zmanjka prostora, pa so na seznamu za puščico. V ozkem oknu se iskalno polje skrči v ikono, <code>F3</code> pa ga odpre."],
    "hu": ["Egyetlen megnyitott jegyzetnél nincsenek lapok. Ahogy a címsor megtelik, előbb a lapok, majd a keresőmező lesz keskenyebb, a ki nem férő lapok pedig a nyíl alatti listába kerülnek. Keskeny ablakban a keresőmező az ikonjára zsugorodik, és az <code>F3</code> nyitja ki."],
    "tr": ["Tek bir not açıkken sekme olmaz. Başlık çubuğu doldukça önce sekmeler, sonra arama kutusu daralır; sığmayan sekmeler okun arkasındaki listeye geçer. Dar bir pencerede arama kutusu simgesine küçülür ve <code>F3</code> onu açar."],
    "ru": ["Если открыта одна заметка, вкладок нет. Когда заголовок окна заполняется, сужаются сначала вкладки, затем поле поиска, а непоместившиеся вкладки попадают в список под стрелкой. В узком окне поле поиска сворачивается в значок, а <code>F3</code> открывает его."],
    "uk": ["Коли відкрито одну нотатку, вкладок немає. Коли заголовок вікна заповнюється, звужуються спочатку вкладки, потім поле пошуку, а вкладки, що не вмістилися, потрапляють до списку під стрілкою. У вузькому вікні поле пошуку згортається до значка, а <code>F3</code> відкриває його."],
    "kk": ["Бір ғана жазба ашық болса, қойындылар болмайды. Тақырып жолы толғанда алдымен қойындылар, содан кейін іздеу өрісі тарылады, ал сыймаған қойындылар көрсеткі астындағы тізімге өтеді. Тар терезеде іздеу өрісі белгішесіне дейін жиналады, оны <code>F3</code> ашады."],
    "vi": ["Khi chỉ mở một ghi chú thì không có tab. Khi thanh tiêu đề đầy dần, các tab rồi đến hộp tìm kiếm hẹp lại, và những tab không đủ chỗ nằm trong danh sách sau mũi tên. Trong cửa sổ hẹp, hộp tìm kiếm thu lại thành biểu tượng và <code>F3</code> mở nó ra."],
    "id": ["Jika hanya satu catatan yang terbuka, tidak ada tab. Saat bilah judul penuh, tab lalu kotak pencarian menyempit, dan tab yang tidak muat masuk ke daftar di balik panah. Di jendela yang sempit, kotak pencarian menciut menjadi ikonnya, dan <code>F3</code> membukanya."],
    "ja": ["開いているノートが 1 つだけのときは、タブは表示されません。タイトル バーが埋まってくると、まずタブ、次に検索ボックスの幅が狭くなり、収まらないタブは矢印のリストに入ります。狭いウィンドウでは検索ボックスがアイコンだけになり、<code>F3</code> で開きます。"],
    "zh": ["只開啟一篇筆記時沒有分頁。標題列快滿時，分頁會先變窄，接著是搜尋框，放不下的分頁則收進箭頭的清單。視窗很窄時，搜尋框會收成圖示，按 <code>F3</code> 即可開啟。"],
    "zh-cn": ["只打开一篇笔记时没有标签页。标题栏快满时，标签页会先变窄，然后是搜索框，放不下的标签页会收进箭头的列表。窗口很窄时，搜索框会收成图标，按 <code>F3</code> 即可打开。"],
    "ko": ["메모를 하나만 열면 탭이 없습니다. 제목 표시줄이 차면 먼저 탭이, 다음으로 검색 상자가 좁아지고, 들어가지 않는 탭은 화살표 목록으로 들어갑니다. 좁은 창에서는 검색 상자가 아이콘으로 접히며 <code>F3</code>으로 엽니다."],
    "bn": ["একটি মাত্র নোট খোলা থাকলে কোনো ট্যাব থাকে না। টাইটেল বার ভরে এলে প্রথমে ট্যাব, তারপর সার্চ বাক্স সরু হয়, আর যে ট্যাবের জায়গা হয় না তা তীরচিহ্নের তালিকায় যায়। সরু উইন্ডোতে সার্চ বাক্স নিজের আইকনে গুটিয়ে যায়, আর <code>F3</code> সেটি খোলে।"],
    "hi": ["केवल एक नोट खुला हो तो कोई टैब नहीं होता। शीर्षक पट्टी भरने पर पहले टैब और फिर खोज बॉक्स सँकरे होते हैं, और जिन टैब की जगह नहीं बचती वे तीर वाली सूची में चले जाते हैं। सँकरी विंडो में खोज बॉक्स अपने आइकन में सिमट जाता है, और <code>F3</code> उसे खोलता है।"],
    "ar": ["عند فتح ملاحظة واحدة فقط لا توجد علامات تبويب. وحين يمتلئ شريط العنوان تضيق العلامات ثم مربع البحث، وتنتقل العلامات التي لا تتسع إلى القائمة خلف السهم. وفي نافذة ضيقة ينطوي مربع البحث إلى أيقونته، ويفتحه <code>F3</code>."],
    "he": ["כשפתוחה הערה אחת בלבד אין לשוניות. כששורת הכותרת מתמלאת, הלשוניות ואחריהן תיבת החיפוש נעשות צרות יותר, ולשוניות שאין להן מקום עוברות לרשימה שמאחורי החץ. בחלון צר תיבת החיפוש מתקפלת לסמל שלה, ו-<code>F3</code> פותח אותה."],
    "fa": ["وقتی فقط یک یادداشت باز است، زبانه‌ای نیست. وقتی نوار عنوان پر می‌شود، اول زبانه‌ها و بعد کادر جستجو باریک‌تر می‌شوند و زبانه‌هایی که جا نمی‌شوند به فهرست پشت پیکان می‌روند. در پنجرهٔ باریک، کادر جستجو به نماد خود جمع می‌شود و <code>F3</code> آن را باز می‌کند."],
    "ur": ["صرف ایک نوٹ کھلا ہو تو کوئی ٹیب نہیں ہوتا۔ عنوان کی پٹی بھرنے پر پہلے ٹیبز اور پھر تلاش کا خانہ تنگ ہوتا ہے، اور جن ٹیبز کی جگہ نہ ہو وہ تیر والی فہرست میں چلے جاتے ہیں۔ تنگ ونڈو میں تلاش کا خانہ اپنے آئیکن میں سمٹ جاتا ہے، اور <code>F3</code> اسے کھولتا ہے۔"]
  };
  Object.keys(texts).forEach(function (locale) {
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
  });

  // The Linux downloads and how each one updates. {apt}, {dnf} and {zypper} stand for the commands that remove a package.
  var linuxKeys = ["lin_dl_note", "lin_hand", "h200_linux_2", "t200_net"];
  var linux = {
    "it": [
      "A 64 bit, per Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 e versioni successive, senza bisogno di installare .NET. Il .deb e l'.rpm si installano in /opt/KillerNotes con una voce di menu e il comando <code>killernotes</code>; l'AppImage e il .tar.gz funzionano da dove li metti.",
      "KillerNotes controlla se ci sono nuove versioni e l'AppImage si aggiorna da sola. Gli altri si aggiornano a mano: installa un .deb o .rpm più recente sopra il vecchio, oppure decomprimi un .tar.gz più recente sopra la vecchia cartella. Rimuovi un pacchetto con {apt}, {dnf} o {zypper}.",
      "Il badge portatile è solo per Windows. Anche su Linux KillerNotes controlla gli aggiornamenti: l'AppImage si aggiorna da sola, e per un .deb o .rpm viene mostrato il comando che lo aggiorna.",
      "L'app per Linux controlla gli aggiornamenti allo stesso modo. L'app per Android non li controlla."
    ],
    "es": [
      "De 64 bits, para Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 y posteriores, sin necesidad de instalar .NET. El .deb y el .rpm se instalan en /opt/KillerNotes con una entrada de menú y el comando <code>killernotes</code>; el AppImage y el .tar.gz se ejecutan desde donde los pongas.",
      "KillerNotes comprueba si hay versiones nuevas y el AppImage se actualiza solo. Los demás se actualizan a mano: instala un .deb o .rpm más reciente sobre el anterior, o descomprime un .tar.gz más reciente sobre la carpeta anterior. Para quitar un paquete usa {apt}, {dnf} o {zypper}.",
      "El distintivo portátil es solo de Windows. En Linux KillerNotes también busca actualizaciones: el AppImage se actualiza solo, y para un .deb o .rpm muestra el comando que lo actualiza.",
      "La aplicación para Linux busca actualizaciones del mismo modo. La de Android no las busca."
    ],
    "fr": [
      "64 bits, pour Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 et les versions plus récentes, sans .NET à installer. Le .deb et le .rpm s'installent dans /opt/KillerNotes avec une entrée de menu et la commande <code>killernotes</code> ; l'AppImage et le .tar.gz s'exécutent depuis l'endroit où vous les placez.",
      "KillerNotes vérifie si une nouvelle version existe, et l'AppImage se met à jour toute seule. Les autres se mettent à jour à la main : installez un .deb ou .rpm plus récent par-dessus l'ancien, ou décompressez un .tar.gz plus récent par-dessus l'ancien dossier. Pour supprimer un paquet, utilisez {apt}, {dnf} ou {zypper}.",
      "Le badge portable est réservé à Windows. Sous Linux, KillerNotes recherche aussi les mises à jour : l'AppImage se met à jour toute seule, et pour un .deb ou .rpm, la commande de mise à jour est affichée.",
      "L'application Linux recherche les mises à jour de la même façon. L'application Android ne les recherche pas."
    ],
    "de": [
      "64-Bit, für Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 und neuer, ohne dass .NET installiert werden muss. Das .deb und das .rpm werden in /opt/KillerNotes installiert, mit Menüeintrag und dem Befehl <code>killernotes</code>; das AppImage und das .tar.gz laufen von dort, wo du sie ablegst.",
      "KillerNotes sucht nach neuen Versionen, und das AppImage aktualisiert sich selbst. Die anderen aktualisierst du von Hand: Installiere ein neueres .deb oder .rpm über das alte, oder entpacke ein neueres .tar.gz über den alten Ordner. Ein Paket entfernst du mit {apt}, {dnf} oder {zypper}.",
      "Das Portabel-Abzeichen gibt es nur unter Windows. Auch unter Linux sucht KillerNotes nach Updates: Das AppImage aktualisiert sich selbst, und bei einem .deb oder .rpm wird der Befehl zum Aktualisieren angezeigt.",
      "Die Linux-App sucht genauso nach Updates. Die Android-App sucht nicht danach."
    ],
    "pt": [
      "De 64 bits, para Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 e mais recentes, sem precisar instalar o .NET. O .deb e o .rpm são instalados em /opt/KillerNotes com uma entrada de menu e o comando <code>killernotes</code>; o AppImage e o .tar.gz rodam de onde você os colocar.",
      "O KillerNotes verifica se há versões novas, e o AppImage se atualiza sozinho. Os outros são atualizados à mão: instale um .deb ou .rpm mais novo sobre o antigo, ou descompacte um .tar.gz mais novo sobre a pasta antiga. Remova um pacote com {apt}, {dnf} ou {zypper}.",
      "O selo portátil é só do Windows. No Linux, o KillerNotes também verifica atualizações: o AppImage se atualiza sozinho, e para um .deb ou .rpm é mostrado o comando que o atualiza.",
      "O aplicativo para Linux verifica atualizações da mesma forma. O aplicativo para Android não verifica."
    ],
    "nb": [
      "64-bits, for Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 og nyere, uten at .NET må installeres. .deb og .rpm installeres i /opt/KillerNotes med et menyvalg og kommandoen <code>killernotes</code>; AppImage og .tar.gz kjører fra der du legger dem.",
      "KillerNotes ser etter nye versjoner, og AppImage oppdaterer seg selv. De andre oppdateres for hånd: installer en nyere .deb eller .rpm over den gamle, eller pakk ut en nyere .tar.gz over den gamle mappen. Fjern en pakke med {apt}, {dnf} eller {zypper}.",
      "Det bærbare merket finnes bare på Windows. KillerNotes ser etter oppdateringer på Linux også: AppImage oppdaterer seg selv, og for en .deb eller .rpm vises kommandoen som oppdaterer den.",
      "Linux-appen ser etter oppdateringer på samme måte. Android-appen gjør det ikke."
    ],
    "sv": [
      "64-bitars, för Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 och senare, utan att .NET behöver installeras. .deb och .rpm installeras i /opt/KillerNotes med en menypost och kommandot <code>killernotes</code>; AppImage och .tar.gz körs från den plats där du lägger dem.",
      "KillerNotes söker efter nya versioner, och AppImage uppdaterar sig själv. De andra uppdateras för hand: installera en nyare .deb eller .rpm över den gamla, eller packa upp en nyare .tar.gz över den gamla mappen. Ta bort ett paket med {apt}, {dnf} eller {zypper}.",
      "Det portabla märket finns bara på Windows. KillerNotes söker efter uppdateringar på Linux också: AppImage uppdaterar sig själv, och för en .deb eller .rpm visas kommandot som uppdaterar den.",
      "Linuxappen söker efter uppdateringar på samma sätt. Androidappen gör det inte."
    ],
    "pl": [
      "64-bitowa, dla Ubuntu 22.04, Debiana 12, Fedory, openSUSE Leap 16 i nowszych, bez konieczności instalowania .NET. Pakiety .deb i .rpm instalują się w /opt/KillerNotes z wpisem w menu i poleceniem <code>killernotes</code>; AppImage i .tar.gz uruchamiasz stamtąd, gdzie je zapiszesz.",
      "KillerNotes sprawdza, czy jest nowa wersja, a AppImage aktualizuje się sam. Pozostałe aktualizuje się ręcznie: zainstaluj nowszy pakiet .deb lub .rpm na starym albo rozpakuj nowszy .tar.gz na starym folderze. Pakiet usuniesz poleceniem {apt}, {dnf} lub {zypper}.",
      "Znaczek wersji przenośnej jest tylko w systemie Windows. W systemie Linux KillerNotes także sprawdza aktualizacje: AppImage aktualizuje się sam, a dla pakietu .deb lub .rpm wyświetlane jest polecenie, które go zaktualizuje.",
      "Aplikacja dla systemu Linux sprawdza aktualizacje w ten sam sposób. Aplikacja dla systemu Android ich nie sprawdza."
    ],
    "cs": [
      "64bitové, pro Ubuntu 22.04, Debian 12, Fedoru, openSUSE Leap 16 a novější, bez nutnosti instalovat .NET. Balíčky .deb a .rpm se instalují do /opt/KillerNotes s položkou v nabídce a příkazem <code>killernotes</code>; AppImage a .tar.gz se spouštějí odkudkoli, kam je uložíte.",
      "KillerNotes kontroluje nové verze a AppImage se aktualizuje sám. Ostatní se aktualizují ručně: nainstalujte novější .deb nebo .rpm přes starý, nebo rozbalte novější .tar.gz přes starou složku. Balíček odeberete příkazem {apt}, {dnf} nebo {zypper}.",
      "Odznak přenosné verze je jen ve Windows. KillerNotes kontroluje aktualizace i v Linuxu: AppImage se aktualizuje sám a u balíčku .deb nebo .rpm se zobrazí příkaz, který ho aktualizuje.",
      "Aplikace pro Linux kontroluje aktualizace stejně. Aplikace pro Android je nekontroluje."
    ],
    "sl": [
      "64-bitna, za Ubuntu 22.04, Debian 12, Fedoro, openSUSE Leap 16 in novejše, namestitev .NET ni potrebna. Paketa .deb in .rpm se namestita v /opt/KillerNotes z vnosom v meniju in ukazom <code>killernotes</code>; AppImage in .tar.gz tečeta iz mape, kamor ju shranite.",
      "KillerNotes preverja, ali je na voljo nova različica, AppImage pa se posodobi sam. Druge posodobite ročno: novejši .deb ali .rpm namestite čez starega ali pa razpakirajte novejši .tar.gz čez staro mapo. Paket odstranite z ukazom {apt}, {dnf} ali {zypper}.",
      "Značka prenosne različice je samo v sistemu Windows. KillerNotes preverja posodobitve tudi v Linuxu: AppImage se posodobi sam, za .deb ali .rpm pa se prikaže ukaz, ki ga posodobi.",
      "Aplikacija za Linux preverja posodobitve na enak način. Aplikacija za Android jih ne preverja."
    ],
    "hu": [
      "64 bites, Ubuntu 22.04-hez, Debian 12-höz, Fedorához, openSUSE Leap 16-hoz és újabbakhoz, .NET telepítése nélkül. A .deb és az .rpm az /opt/KillerNotes mappába települ menübejegyzéssel és a <code>killernotes</code> paranccsal; az AppImage és a .tar.gz onnan fut, ahová teszed.",
      "A KillerNotes megnézi, van-e új verzió, az AppImage pedig magától frissül. A többit kézzel kell frissíteni: telepíts egy újabb .deb vagy .rpm csomagot a régi fölé, vagy csomagolj ki egy újabb .tar.gz fájlt a régi mappa fölé. Csomagot a(z) {apt}, {dnf} vagy {zypper} paranccsal lehet eltávolítani.",
      "A hordozható jelvény csak Windowson van. A KillerNotes Linuxon is keres frissítéseket: az AppImage magától frissül, .deb vagy .rpm csomagnál pedig megjelenik a frissítő parancs.",
      "A Linux-alkalmazás ugyanígy keres frissítéseket. Az Android-alkalmazás nem keres."
    ],
    "tr": [
      "64 bit; Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 ve sonrası için, .NET kurmaya gerek yok. .deb ve .rpm, bir menü girdisi ve <code>killernotes</code> komutuyla /opt/KillerNotes içine kurulur; AppImage ve .tar.gz, koyduğunuz yerden çalışır.",
      "KillerNotes yeni sürüm olup olmadığını denetler ve AppImage kendini günceller. Diğerleri elle güncellenir: daha yeni bir .deb veya .rpm dosyasını eskisinin üzerine kurun ya da daha yeni bir .tar.gz dosyasını eski klasörün üzerine açın. Bir paketi kaldırmak için {apt}, {dnf} veya {zypper} komutunu kullanın.",
      "Taşınabilir rozeti yalnızca Windows'ta vardır. KillerNotes güncellemeleri Linux'ta da denetler: AppImage kendini günceller, .deb veya .rpm için ise paketi güncelleyen komut gösterilir.",
      "Linux uygulaması güncellemeleri aynı şekilde denetler. Android uygulaması denetlemez."
    ],
    "ru": [
      "64-разрядная версия для Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 и новее, устанавливать .NET не нужно. Пакеты .deb и .rpm устанавливаются в /opt/KillerNotes, добавляют пункт меню и команду <code>killernotes</code>; AppImage и .tar.gz запускаются из той папки, куда вы их положили.",
      "KillerNotes проверяет, вышла ли новая версия, а AppImage обновляется сам. Остальные обновляются вручную: установите новый .deb или .rpm поверх старого либо распакуйте новый .tar.gz поверх старой папки. Удалить пакет можно командой {apt}, {dnf} или {zypper}.",
      "Значок портативной версии есть только в Windows. В Linux KillerNotes тоже проверяет обновления: AppImage обновляется сам, а для .deb или .rpm показывается команда, которая его обновит.",
      "Приложение для Linux проверяет обновления так же. Приложение для Android их не проверяет."
    ],
    "uk": [
      "64-розрядна версія для Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 і новіших, встановлювати .NET не потрібно. Пакети .deb і .rpm встановлюються в /opt/KillerNotes, додають пункт меню та команду <code>killernotes</code>; AppImage і .tar.gz запускаються з тієї теки, куди ви їх покладете.",
      "KillerNotes перевіряє, чи вийшла нова версія, а AppImage оновлюється сам. Решта оновлюється вручну: встановіть новіший .deb або .rpm поверх старого або розпакуйте новіший .tar.gz поверх старої теки. Видалити пакет можна командою {apt}, {dnf} або {zypper}.",
      "Значок портативної версії є лише у Windows. У Linux KillerNotes теж перевіряє оновлення: AppImage оновлюється сам, а для .deb або .rpm показується команда, яка його оновить.",
      "Застосунок для Linux перевіряє оновлення так само. Застосунок для Android їх не перевіряє."
    ],
    "kk": [
      "64 биттік, Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 және одан жаңа нұсқаларға арналған, .NET орнату қажет емес. .deb және .rpm /opt/KillerNotes ішіне орнатылады, мәзір элементі мен <code>killernotes</code> пәрменін қосады; AppImage және .tar.gz өзіңіз қойған жерден іске қосылады.",
      "KillerNotes жаңа нұсқа шыққанын тексереді, ал AppImage өздігінен жаңартылады. Қалғандары қолмен жаңартылады: жаңа .deb немесе .rpm файлын ескісінің үстінен орнатыңыз немесе жаңа .tar.gz файлын ескі қалтаның үстіне шығарыңыз. Буманы жою үшін {apt}, {dnf} немесе {zypper} пәрменін қолданыңыз.",
      "Портативті нұсқа белгісі тек Windows жүйесінде бар. KillerNotes жаңартуларды Linux жүйесінде де тексереді: AppImage өздігінен жаңартылады, ал .deb немесе .rpm үшін оны жаңартатын пәрмен көрсетіледі.",
      "Linux қолданбасы жаңартуларды дәл солай тексереді. Android қолданбасы тексермейді."
    ],
    "vi": [
      "Bản 64 bit, cho Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 trở lên, không cần cài .NET. Gói .deb và .rpm cài vào /opt/KillerNotes cùng một mục trong menu và lệnh <code>killernotes</code>; AppImage và .tar.gz chạy từ bất kỳ nơi nào bạn đặt chúng.",
      "KillerNotes kiểm tra xem có phiên bản mới không, và AppImage tự cập nhật. Các bản còn lại cập nhật bằng tay: cài gói .deb hoặc .rpm mới hơn đè lên bản cũ, hoặc giải nén .tar.gz mới hơn đè lên thư mục cũ. Gỡ một gói bằng {apt}, {dnf} hoặc {zypper}.",
      "Huy hiệu bản di động chỉ có trên Windows. Trên Linux, KillerNotes cũng kiểm tra cập nhật: AppImage tự cập nhật, còn với gói .deb hoặc .rpm thì ứng dụng hiện lệnh để cập nhật gói đó.",
      "Ứng dụng Linux cũng kiểm tra cập nhật như vậy. Ứng dụng Android thì không."
    ],
    "id": [
      "64-bit, untuk Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16, dan yang lebih baru, tanpa perlu menginstal .NET. Paket .deb dan .rpm diinstal di /opt/KillerNotes dengan entri menu dan perintah <code>killernotes</code>; AppImage dan .tar.gz berjalan dari mana pun Anda menaruhnya.",
      "KillerNotes memeriksa apakah ada versi baru, dan AppImage memperbarui dirinya sendiri. Yang lain diperbarui secara manual: instal .deb atau .rpm yang lebih baru di atas yang lama, atau ekstrak .tar.gz yang lebih baru di atas folder lama. Hapus paket dengan {apt}, {dnf}, atau {zypper}.",
      "Lencana portabel hanya ada di Windows. Di Linux, KillerNotes juga memeriksa pembaruan: AppImage memperbarui dirinya sendiri, dan untuk .deb atau .rpm ditampilkan perintah untuk memperbaruinya.",
      "Aplikasi Linux memeriksa pembaruan dengan cara yang sama. Aplikasi Android tidak memeriksanya."
    ],
    "ja": [
      "64 ビット版で、Ubuntu 22.04、Debian 12、Fedora、openSUSE Leap 16 以降に対応し、.NET のインストールは不要です。.deb と .rpm は /opt/KillerNotes にインストールされ、メニュー項目と <code>killernotes</code> コマンドが追加されます。AppImage と .tar.gz は置いた場所からそのまま実行できます。",
      "KillerNotes は新しいバージョンがあるかどうかを確認し、AppImage は自動で更新されます。それ以外は手動で更新します。新しい .deb または .rpm を古いものの上からインストールするか、新しい .tar.gz を古いフォルダーの上に展開してください。パッケージの削除は {apt}、{dnf}、または {zypper} で行います。",
      "ポータブル版のバッジは Windows だけです。Linux でも KillerNotes は更新を確認します。AppImage は自動で更新され、.deb または .rpm の場合は更新用のコマンドが表示されます。",
      "Linux 版も同じように更新を確認します。Android 版は確認しません。"
    ],
    "zh": [
      "64 位元，適用於 Ubuntu 22.04、Debian 12、Fedora、openSUSE Leap 16 及更新版本，不需要安裝 .NET。.deb 和 .rpm 安裝在 /opt/KillerNotes，並加入選單項目與 <code>killernotes</code> 指令；AppImage 和 .tar.gz 放在哪裡就從哪裡執行。",
      "KillerNotes 會檢查是否有新版本，AppImage 會自行更新。其他檔案需要手動更新：把較新的 .deb 或 .rpm 覆蓋安裝到舊版本上，或把較新的 .tar.gz 解壓縮覆蓋到舊資料夾上。使用 {apt}、{dnf} 或 {zypper} 解除安裝套件。",
      "可攜版徽章只在 Windows 提供。KillerNotes 在 Linux 上也會檢查更新：AppImage 會自行更新，.deb 或 .rpm 則會顯示用來更新的指令。",
      "Linux 版以同樣的方式檢查更新。Android 版不會檢查。"
    ],
    "zh-cn": [
      "64 位，适用于 Ubuntu 22.04、Debian 12、Fedora、openSUSE Leap 16 及更高版本，无需安装 .NET。.deb 和 .rpm 安装在 /opt/KillerNotes，并添加菜单项和 <code>killernotes</code> 命令；AppImage 和 .tar.gz 放在哪里就从哪里运行。",
      "KillerNotes 会检查是否有新版本，AppImage 会自行更新。其他文件需要手动更新：把较新的 .deb 或 .rpm 覆盖安装到旧版本上，或把较新的 .tar.gz 解压覆盖到旧文件夹上。使用 {apt}、{dnf} 或 {zypper} 卸载软件包。",
      "便携版徽章只在 Windows 提供。KillerNotes 在 Linux 上也会检查更新：AppImage 会自行更新，.deb 或 .rpm 则会显示用于更新的命令。",
      "Linux 版以同样的方式检查更新。Android 版不会检查。"
    ],
    "ko": [
      "64비트이며 Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 이상을 지원하고, .NET은 따로 설치할 필요가 없습니다. .deb와 .rpm은 /opt/KillerNotes에 설치되고 메뉴 항목과 <code>killernotes</code> 명령이 추가되며, AppImage와 .tar.gz는 둔 위치에서 바로 실행됩니다.",
      "KillerNotes는 새 버전이 있는지 확인하며, AppImage는 스스로 업데이트됩니다. 나머지는 직접 업데이트합니다. 새 .deb 또는 .rpm을 기존 버전 위에 설치하거나, 새 .tar.gz의 압축을 기존 폴더 위에 풀어 주세요. 패키지 제거는 {apt}, {dnf} 또는 {zypper}로 합니다.",
      "휴대용 배지는 Windows에만 있습니다. KillerNotes는 Linux에서도 업데이트를 확인합니다. AppImage는 스스로 업데이트되고, .deb 또는 .rpm의 경우 업데이트하는 명령을 보여 줍니다.",
      "Linux 앱도 같은 방식으로 업데이트를 확인합니다. Android 앱은 확인하지 않습니다."
    ],
    "bn": [
      "৬৪-বিট, Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 ও তার পরের সংস্করণের জন্য, .NET ইনস্টল করতে হয় না। .deb ও .rpm একটি মেনু এন্ট্রি ও <code>killernotes</code> কমান্ড সহ /opt/KillerNotes-এ ইনস্টল হয়; AppImage ও .tar.gz আপনি যেখানে রাখবেন সেখান থেকেই চলে।",
      "KillerNotes নতুন সংস্করণ আছে কি না পরীক্ষা করে, আর AppImage নিজে থেকেই আপডেট হয়। বাকিগুলো হাতে আপডেট করতে হয়: নতুন .deb বা .rpm পুরোনোটির ওপর ইনস্টল করুন, অথবা নতুন .tar.gz পুরোনো ফোল্ডারের ওপর আনপ্যাক করুন। প্যাকেজ সরাতে চাইলে {apt}, {dnf} বা {zypper} চালান।",
      "পোর্টেবল ব্যাজ শুধু Windows-এ আছে। Linux-এও KillerNotes আপডেট পরীক্ষা করে: AppImage নিজে থেকেই আপডেট হয়, আর .deb বা .rpm-এর জন্য আপডেট করার কমান্ডটি দেখানো হয়।",
      "Linux অ্যাপ একইভাবে আপডেট পরীক্ষা করে। Android অ্যাপ করে না।"
    ],
    "hi": [
      "64-बिट, Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 और नए वर्ज़न के लिए, .NET इंस्टॉल करने की ज़रूरत नहीं। .deb और .rpm /opt/KillerNotes में इंस्टॉल होते हैं और एक मेन्यू एंट्री तथा <code>killernotes</code> कमांड जोड़ते हैं; AppImage और .tar.gz उसी जगह से चलते हैं जहाँ आप उन्हें रखें।",
      "KillerNotes नए वर्ज़न की जाँच करता है, और AppImage खुद अपडेट हो जाता है। बाकी को हाथ से अपडेट करें: नया .deb या .rpm पुराने के ऊपर इंस्टॉल करें, या नया .tar.gz पुराने फ़ोल्डर के ऊपर खोल दें। पैकेज हटाने के लिए {apt}, {dnf} या {zypper} चलाएँ।",
      "पोर्टेबल बैज केवल Windows पर है। KillerNotes Linux पर भी अपडेट की जाँच करता है: AppImage खुद अपडेट हो जाता है, और .deb या .rpm के लिए उसे अपडेट करने वाला कमांड दिखाया जाता है।",
      "Linux ऐप भी इसी तरह अपडेट की जाँच करता है। Android ऐप जाँच नहीं करता।"
    ],
    "ar": [
      "64 بت، لأنظمة Ubuntu 22.04 وDebian 12 وFedora وopenSUSE Leap 16 وما بعدها، دون الحاجة إلى تثبيت .NET. تُثبَّت حزمتا .deb و.rpm في /opt/KillerNotes مع عنصر في القائمة والأمر <code>killernotes</code>؛ ويعمل ملفا AppImage و.tar.gz من المكان الذي تضعهما فيه.",
      "يتحقق KillerNotes من وجود إصدار جديد، ويحدّث ملف AppImage نفسه بنفسه. أما البقية فتُحدَّث يدويًا: ثبّت حزمة .deb أو .rpm أحدث فوق القديمة، أو فُكّ ضغط ملف .tar.gz أحدث فوق المجلد القديم. وأزل الحزمة بالأمر {apt} أو {dnf} أو {zypper}.",
      "شارة النسخة المحمولة متاحة على Windows فقط. ويتحقق KillerNotes من التحديثات على Linux أيضًا: يحدّث ملف AppImage نفسه بنفسه، ويُعرض لحزمة .deb أو .rpm الأمر الذي يحدّثها.",
      "يتحقق تطبيق Linux من التحديثات بالطريقة نفسها. أما تطبيق Android فلا يتحقق منها."
    ],
    "he": [
      "64 סיביות, עבור Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 ואילך, ללא צורך בהתקנת .NET. חבילות .deb ו-.rpm מותקנות ב-/opt/KillerNotes עם פריט בתפריט והפקודה <code>killernotes</code>; קובצי ה-AppImage וה-.tar.gz רצים מהמקום שבו תניחו אותם.",
      "KillerNotes בודק אם יש גרסה חדשה, וקובץ ה-AppImage מתעדכן בעצמו. את האחרים מעדכנים ידנית: התקינו קובץ .deb או .rpm חדש יותר מעל הישן, או חלצו קובץ .tar.gz חדש יותר מעל התיקייה הישנה. להסרת חבילה הריצו {apt}, {dnf} או {zypper}.",
      "תג הגרסה הניידת קיים רק ב-Windows. KillerNotes בודק אם יש עדכונים גם ב-Linux: קובץ ה-AppImage מתעדכן בעצמו, ובחבילת .deb או .rpm מוצגת הפקודה שמעדכנת אותה.",
      "היישום ל-Linux בודק אם יש עדכונים באותו אופן. היישום ל-Android אינו בודק."
    ],
    "fa": [
      "۶۴ بیتی، برای Ubuntu 22.04 و Debian 12 و Fedora و openSUSE Leap 16 و جدیدتر، بدون نیاز به نصب .NET. بسته‌های .deb و .rpm در /opt/KillerNotes نصب می‌شوند و یک ورودی منو و دستور <code>killernotes</code> اضافه می‌کنند؛ AppImage و .tar.gz از همان جایی که بگذارید اجرا می‌شوند.",
      "برنامهٔ KillerNotes بررسی می‌کند که نسخهٔ جدیدی هست یا نه، و AppImage خودش به‌روز می‌شود. بقیه را دستی به‌روز کنید: یک .deb یا .rpm جدیدتر را روی نسخه قبلی نصب کنید، یا یک .tar.gz جدیدتر را روی پوشه قبلی باز کنید. برای حذف بسته از {apt}، {dnf} یا {zypper} استفاده کنید.",
      "نشان نسخه قابل‌حمل فقط در Windows هست. برنامهٔ KillerNotes در Linux هم به‌روزرسانی را بررسی می‌کند: AppImage خودش به‌روز می‌شود و برای .deb یا .rpm دستوری که آن را به‌روز می‌کند نشان داده می‌شود.",
      "برنامه Linux هم به همین شکل به‌روزرسانی را بررسی می‌کند. برنامه Android بررسی نمی‌کند."
    ],
    "ur": [
      "64 بٹ، Ubuntu 22.04، Debian 12، Fedora، openSUSE Leap 16 اور نئے ورژنز کے لیے، .NET انسٹال کرنے کی ضرورت نہیں۔ .deb اور .rpm /opt/KillerNotes میں انسٹال ہوتے ہیں اور مینو انٹری اور <code>killernotes</code> کمانڈ شامل کرتے ہیں؛ AppImage اور .tar.gz اسی جگہ سے چلتے ہیں جہاں آپ انہیں رکھیں۔",
      "ایپ KillerNotes نئے ورژن کی جانچ کرتی ہے، اور AppImage خود اپ ڈیٹ ہو جاتی ہے۔ باقی ہاتھ سے اپ ڈیٹ ہوتے ہیں: نیا .deb یا .rpm پرانے پر انسٹال کر دیں، یا نیا .tar.gz پرانے فولڈر پر کھول دیں۔ پیکیج ہٹانے کے لیے {apt}، {dnf} یا {zypper} چلائیں۔",
      "پورٹیبل بیج صرف Windows پر ہے۔ ایپ KillerNotes کے اپ ڈیٹس کی جانچ Linux پر بھی ہوتی ہے: AppImage خود اپ ڈیٹ ہو جاتی ہے، اور .deb یا .rpm کے لیے اسے اپ ڈیٹ کرنے والی کمانڈ دکھائی جاتی ہے۔",
      "Linux ایپ بھی اسی طرح اپ ڈیٹس کی جانچ کرتی ہے۔ Android ایپ نہیں کرتی۔"
    ]
  };
  Object.keys(linux).forEach(function (locale) {
    // In a right to left line the dot of .deb would jump to its other end, so a left to right mark holds it.
    var rtl = /^(ar|he|fa|ur)$/.test(locale);
    linuxKeys.forEach(function (key, i) {
      var text = linux[locale][i];
      if (rtl) text = text.replace(/(^|[^\w>])(\.(?:deb|rpm|tar\.gz|NET)\b|\/opt\/)/g, "$1\u200E$2");
      I18N[locale][key] = text.replace(/\{(apt|dnf|zypper)\}/g, "<code>sudo $1 remove killernotes</code>");
    });
  });
}());
