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
}());
