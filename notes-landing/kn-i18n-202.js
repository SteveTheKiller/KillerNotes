// The 2.0.2 texts of the help page, in every language. It loads after the other kn-i18n files. The English text is in
// the page itself.
(function () {
  // The rail that hides, the Linux dock's list and the file picker's icons.
  var keys = ["h202_rail", "h202_dock", "h202_icons"];
  var texts = {
    "it": [
      "Fai clic destro sulla colonna di icone e scegli <b>Nascondi icone automaticamente</b> per nascondere anche le icone quando la barra laterale è compressa. Tornano sopra la nota quando il mouse si ferma su quel bordo.",
      "Un clic destro sull'icona nel dock o nella barra delle applicazioni crea anche una nota, apre quella di oggi o cerca in tutte le note.",
      "Cartelle, unità e tipi di file comuni hanno icone Killer. Un interruttore nel menu dei temi ripristina quelle del sistema."
    ],
    "es": [
      "Haz clic derecho en el riel de iconos y elige <b>Ocultar iconos automáticamente</b> para ocultar también los iconos con la barra lateral contraída. Vuelven a aparecer sobre la nota cuando el ratón se detiene en ese borde.",
      "Un clic derecho en el icono del dock o de la barra de tareas también crea una nota, abre la de hoy o busca en todas las notas.",
      "Las carpetas, las unidades y los tipos de archivo habituales tienen iconos Killer. Un interruptor en el menú de temas recupera los del sistema."
    ],
    "fr": [
      "Faites un clic droit sur le rail d'icônes et choisissez <b>Masquer automatiquement les icônes</b> pour masquer aussi les icônes quand la barre latérale est repliée. Elles reviennent par-dessus la note quand la souris s'arrête sur ce bord.",
      "Un clic droit sur l'icône du dock ou de la barre des tâches permet aussi de créer une note, d'ouvrir celle du jour ou de chercher dans toutes les notes.",
      "Les dossiers, les lecteurs et les types de fichiers courants ont des icônes Killer. Un interrupteur du menu des thèmes rétablit celles du système."
    ],
    "de": [
      "Klicke mit der rechten Maustaste auf die Icon-Schiene und wähle <b>Symbole automatisch ausblenden</b>, um bei eingeklappter Seitenleiste auch die Symbole auszublenden. Sie kommen über der Notiz zurück, wenn die Maus an diesem Rand stehen bleibt.",
      "Ein Rechtsklick auf das Symbol im Dock oder in der Taskleiste legt auch eine neue Notiz an, öffnet die heutige oder sucht in allen Notizen.",
      "Ordner, Laufwerke und gängige Dateitypen haben Killer-Symbole. Ein Schalter im Theme-Menü holt die Symbole deines Systems zurück."
    ],
    "pt": [
      "Clique com o botão direito na faixa de ícones e escolha <b>Ocultar ícones automaticamente</b> para ocultar também os ícones com a barra lateral recolhida. Eles voltam sobre a nota quando o mouse para nessa borda.",
      "Clicar com o botão direito no ícone do dock ou da barra de tarefas também cria uma nota, abre a de hoje ou pesquisa em todas as notas.",
      "Pastas, unidades e tipos de arquivo comuns têm ícones Killer. Uma opção no menu de temas traz de volta os do sistema."
    ],
    "ja": [
      "アイコンのレールを右クリックして <b>アイコンを自動的に隠す</b> を選ぶと、サイドバーを折りたたんだときにアイコンも隠れます。マウスをその端で止めると、ノートの上に戻ってきます。",
      "ドックやタスクバーのアイコンを右クリックして、新しいノートの作成、今日のノートの表示、すべてのノートの検索もできます。",
      "フォルダー、ドライブ、一般的なファイルの種類には Killer のアイコンが付きます。テーマ メニューのスイッチで、システムのアイコンに戻せます。"
    ],
    "ko": [
      "아이콘 레일을 마우스 오른쪽 단추로 클릭하고 <b>아이콘 자동 숨기기</b>를 선택하면 사이드바를 접었을 때 아이콘도 숨겨집니다. 마우스를 그 가장자리에 멈추면 메모 위로 다시 나타납니다.",
      "독이나 작업 표시줄의 아이콘을 마우스 오른쪽 단추로 클릭해 새 메모를 만들거나, 오늘의 메모를 열거나, 모든 메모를 검색할 수도 있습니다.",
      "폴더, 드라이브, 일반적인 파일 형식에는 Killer 아이콘이 표시됩니다. 테마 메뉴의 스위치로 시스템 아이콘으로 되돌릴 수 있습니다."
    ],
    "zh": [
      "在圖示軌上按右鍵並選擇 <b>自動隱藏圖示</b>，側邊欄收合時圖示也會隱藏。滑鼠停在該邊緣時，圖示會滑回筆記上方。",
      "在 Dock 或工作列的圖示上按右鍵，也能新增筆記、開啟今天的筆記或搜尋所有筆記。",
      "資料夾、磁碟機與常見檔案類型都有 Killer 圖示。佈景主題選單中的開關可換回系統的圖示。"
    ],
    "zh-cn": [
      "右键单击图标条并选择 <b>自动隐藏图标</b>，侧边栏折叠时图标也会隐藏。鼠标停在该边缘时，图标会滑回到笔记上方。",
      "右键单击 Dock 或任务栏中的图标，还可以新建笔记、打开今天的笔记或搜索所有笔记。",
      "文件夹、驱动器和常见文件类型都有 Killer 图标。主题菜单中的开关可换回系统的图标。"
    ],
    "bn": [
      "আইকনের রেলে ডান ক্লিক করে <b>আইকন আপনাআপনি লুকান</b> বেছে নিলে সাইডবার গুটানো থাকলে আইকনগুলোও লুকিয়ে যায়। মাউস ওই কিনারায় থামলে সেগুলো নোটের উপরে ফিরে আসে।",
      "ডক বা টাস্কবারের আইকনে ডান ক্লিক করে নতুন নোট তৈরি, আজকের নোট খোলা বা সব নোটে খোঁজাও যায়।",
      "ফোল্ডার, ড্রাইভ আর সাধারণ ফাইলের ধরনে Killer আইকন থাকে। থিম মেনুর একটি সুইচ আপনার সিস্টেমের আইকন ফিরিয়ে আনে।"
    ],
    "cs": [
      "Klikněte pravým tlačítkem na lištu ikon a zvolte <b>Automaticky skrývat ikony</b>. Při sbaleném postranním panelu se pak skryjí i ikony a vrátí se přes poznámku, když se myš zastaví u toho okraje.",
      "Kliknutím pravým tlačítkem na ikonu v doku nebo na hlavním panelu také vytvoříte poznámku, otevřete dnešní nebo prohledáte všechny poznámky.",
      "Složky, jednotky a běžné typy souborů mají ikony Killer. Přepínač v nabídce motivů vrátí ikony vašeho systému."
    ],
    "kk": [
      "Таңбашалар рейкасын тінтуірдің оң жағымен басып, <b>Белгішелерді автоматты жасыру</b> таңдаңыз. Сонда бүйір панелі жиылғанда белгішелер де жасырылады, ал тінтуір сол жиекте тоқтаса, жазбаның үстіне қайта шығады.",
      "Док немесе тапсырмалар тақтасындағы белгішені тінтуірдің оң жағымен басып, жаңа жазба жасауға, бүгінгі жазбаны ашуға немесе барлық жазбадан іздеуге де болады.",
      "Қалталардың, дискілердің және жиі кездесетін файл түрлерінің Killer белгішелері бар. Тақырыптар мәзіріндегі қосқыш жүйенің өз белгішелерін қайтарады."
    ],
    "nb": [
      "Høyreklikk på ikonrekken og velg <b>Skjul ikonene automatisk</b> for å skjule ikonene også når sidepanelet er skjult. De kommer tilbake over notatet når musen hviler ved den kanten.",
      "Et høyreklikk på ikonet i docken eller på oppgavelinjen lager også et nytt notat, åpner dagens notat eller søker i alle notater.",
      "Mapper, stasjoner og vanlige filtyper har Killer-ikoner. En bryter i temamenyen gir deg systemets egne tilbake."
    ],
    "pl": [
      "Kliknij listwę ikon prawym przyciskiem i wybierz <b>Automatycznie ukrywaj ikony</b>, aby przy zwiniętym panelu bocznym ukryć także ikony. Wracają nad notatkę, gdy mysz zatrzyma się przy tej krawędzi.",
      "Kliknięcie prawym przyciskiem ikony w doku lub na pasku zadań pozwala też utworzyć notatkę, otworzyć dzisiejszą lub przeszukać wszystkie notatki.",
      "Foldery, dyski i typowe pliki mają ikony Killer. Przełącznik w menu motywów przywraca ikony systemu."
    ],
    "hu": [
      "Kattints jobb gombbal az ikonsávra, és válaszd az <b>Ikonok automatikus elrejtése</b> lehetőséget, hogy összecsukott oldalsávnál az ikonok is eltűnjenek. A jegyzet fölött jönnek vissza, amikor az egér megáll annál a szélnél.",
      "A dokk vagy a tálca ikonjára jobb gombbal kattintva új jegyzetet is létrehozhatsz, megnyithatod a mait, vagy kereshetsz az összes jegyzetben.",
      "A mappáknak, a meghajtóknak és a gyakori fájltípusoknak Killer ikonjuk van. A témamenü egyik kapcsolója visszaadja a rendszer saját ikonjait."
    ],
    "ru": [
      "Щёлкните рейку значков правой кнопкой и выберите <b>Автоматически скрывать значки</b>, чтобы при свёрнутой боковой панели скрывались и значки. Они возвращаются поверх заметки, когда мышь останавливается у этого края.",
      "Щелчок правой кнопкой по значку в доке или на панели задач также создаёт заметку, открывает сегодняшнюю или ищет по всем заметкам.",
      "У папок, дисков и распространённых типов файлов значки Killer. Переключатель в меню тем возвращает значки вашей системы."
    ],
    "sl": [
      "Z desno tipko kliknite trak ikon in izberite <b>Samodejno skrij ikone</b>, da se ob strnjeni stranski vrstici skrijejo tudi ikone. Nad zapisek se vrnejo, ko se miška ustavi ob tistem robu.",
      "Desni klik na ikono v doku ali opravilni vrstici tudi ustvari zapisek, odpre današnjega ali išče po vseh zapiskih.",
      "Mape, pogoni in običajne vrste datotek imajo ikone Killer. Stikalo v meniju tem vrne ikone vašega sistema."
    ],
    "sv": [
      "Högerklicka på ikonlisten och välj <b>Dölj ikonerna automatiskt</b> för att dölja även ikonerna när sidofältet är ihopfällt. De kommer tillbaka över anteckningen när musen vilar vid den kanten.",
      "Ett högerklick på ikonen i dockan eller aktivitetsfältet skapar också en anteckning, öppnar dagens eller söker i alla anteckningar.",
      "Mappar, enheter och vanliga filtyper har Killer-ikoner. En växel i temamenyn ger tillbaka systemets egna."
    ],
    "tr": [
      "Simge rayına sağ tıklayıp <b>Simgeleri otomatik gizle</b> seçeneğini seçin; kenar çubuğu daraltıldığında simgeler de gizlenir. Fare o kenarda durduğunda notun üzerine geri gelirler.",
      "Dock'taki veya görev çubuğundaki simgeye sağ tıklayarak yeni not oluşturabilir, bugünün notunu açabilir veya tüm notlarda arama yapabilirsiniz.",
      "Klasörlerin, sürücülerin ve yaygın dosya türlerinin Killer simgeleri vardır. Tema menüsündeki bir anahtar sisteminizin simgelerini geri getirir."
    ],
    "uk": [
      "Клацніть рейку піктограм правою кнопкою й виберіть <b>Автоматично ховати піктограми</b>, щоб зі згорнутою бічною панеллю ховалися й піктограми. Вони повертаються поверх нотатки, коли миша зупиняється біля цього краю.",
      "Клацання правою кнопкою піктограми в доку чи на панелі завдань також створює нотатку, відкриває сьогоднішню або шукає в усіх нотатках.",
      "Папки, диски й поширені типи файлів мають піктограми Killer. Перемикач у меню тем повертає піктограми вашої системи."
    ],
    "vi": [
      "Nhấp chuột phải vào dải biểu tượng và chọn <b>Tự động ẩn biểu tượng</b> để ẩn cả các biểu tượng khi thanh bên được thu gọn. Chúng trở lại phía trên ghi chú khi chuột dừng ở cạnh đó.",
      "Nhấp chuột phải vào biểu tượng trên dock hoặc thanh tác vụ cũng tạo ghi chú mới, mở ghi chú hôm nay hoặc tìm trong mọi ghi chú.",
      "Thư mục, ổ đĩa và các loại tệp thông dụng có biểu tượng Killer. Một công tắc trong menu chủ đề đưa biểu tượng của hệ thống trở lại."
    ],
    "ar": [
      "انقر بزر الفأرة الأيمن على شريط الأيقونات واختر <b>إخفاء الأيقونات تلقائيًا</b> لتختفي الأيقونات أيضًا عند طي الشريط الجانبي. وتعود فوق الملاحظة عندما تتوقف الفأرة عند تلك الحافة.",
      "النقر بزر الفأرة الأيمن على الأيقونة في المرساة أو شريط المهام ينشئ أيضًا ملاحظة جديدة، أو يفتح ملاحظة اليوم، أو يبحث في كل الملاحظات.",
      "للمجلدات ومحركات الأقراص وأنواع الملفات الشائعة أيقونات Killer. ويعيد مفتاح في قائمة السمات أيقونات نظامك."
    ],
    "he": [
      "לחצו לחיצה ימנית על פס הסמלים ובחרו <b>הסתרה אוטומטית של הסמלים</b> כדי שגם הסמלים יוסתרו כשסרגל הצד מכווץ. הם חוזרים מעל ההערה כשהעכבר נעצר בקצה הזה.",
      "לחיצה ימנית על הסמל במעגן או בשורת המשימות גם יוצרת הערה חדשה, פותחת את הערת היום או מחפשת בכל ההערות.",
      "לתיקיות, לכוננים ולסוגי קבצים נפוצים יש סמלי Killer. מתג בתפריט ערכות הנושא מחזיר את סמלי המערכת."
    ],
    "fa": [
      "روی ریل نمادها کلیک راست کنید و <b>پنهان کردن خودکار نمادها</b> را برگزینید تا وقتی نوار کناری جمع است نمادها هم پنهان شوند. وقتی ماوس در آن لبه بایستد، نمادها روی یادداشت برمی‌گردند.",
      "کلیک راست روی نماد برنامه در داک یا نوار وظیفه یادداشت تازه هم می‌سازد، یادداشت امروز را باز می‌کند یا در همه یادداشت‌ها جستجو می‌کند.",
      "پوشه‌ها، درایوها و نوع‌های رایج فایل نمادهای Killer دارند. یک کلید در منوی پوسته‌ها نمادهای سیستم شما را برمی‌گرداند."
    ],
    "ur": [
      "آئیکنز کی ریل پر دائیں کلک کریں اور <b>آئیکنز خودکار طور پر چھپائیں</b> چنیں، تو سائیڈ بار سمٹی ہونے پر آئیکنز بھی چھپ جاتے ہیں۔ ماؤس اس کنارے پر رکے تو وہ نوٹ کے اوپر واپس آ جاتے ہیں۔",
      "ڈاک یا ٹاسک بار کے آئیکن پر دائیں کلک سے نیا نوٹ بھی بنتا ہے، آج کا نوٹ کھلتا ہے یا تمام نوٹس میں تلاش ہوتی ہے۔",
      "فولڈرز، ڈرائیوز اور عام فائل اقسام کے Killer آئیکنز ہیں۔ تھیم مینو کا ایک سوئچ آپ کے سسٹم کے اپنے آئیکنز واپس لاتا ہے۔"
    ],
    "hi": [
      "आइकनों की रेल पर दायाँ क्लिक करके <b>आइकन अपने आप छिपाएँ</b> चुनें, तो साइडबार सिमटा होने पर आइकन भी छिप जाते हैं। माउस उस किनारे पर रुके, तो वे नोट के ऊपर लौट आते हैं।",
      "डॉक या टास्कबार के आइकन पर दायाँ क्लिक करके नया नोट भी बना सकते हैं, आज का नोट खोल सकते हैं या सभी नोट में खोज सकते हैं।",
      "फ़ोल्डर, ड्राइव और आम फ़ाइल प्रकारों के Killer आइकन हैं। थीम मेनू का एक स्विच आपके सिस्टम के अपने आइकन वापस लाता है।"
    ],
    "id": [
      "Klik kanan rel ikon dan pilih <b>Sembunyikan ikon otomatis</b> untuk ikut menyembunyikan ikon saat bilah samping diciutkan. Ikon kembali di atas catatan ketika tetikus berhenti di tepi itu.",
      "Klik kanan ikon di dok atau bilah tugas juga membuat catatan baru, membuka catatan hari ini, atau mencari di semua catatan.",
      "Folder, drive, dan jenis berkas umum memakai ikon Killer. Sebuah sakelar di menu tema mengembalikan ikon sistem Anda."
    ]
  };

  // 98SE has its search box and its tabs in the title bar since 2.0.2. What the older texts say about another place goes.
  var searchIn98 = {
    "sl": ", v temi 98SE pa na vrh stranske vrstice",
    "it": ", o in cima alla barra laterale in 98SE",
    "hu": ", a 98SE témában az oldalsáv tetejére",
    "pl": ", a w motywie 98SE na górze paska bocznego",
    "cs": ", v motivu 98SE nahoře v postranním panelu",
    "es": ", o a la parte superior de la barra lateral en 98SE",
    "de": ", in 98SE zum oberen Rand der Seitenleiste",
    "fr": ", ou en haut de la barre latérale dans 98SE",
    "ja": "98SE ではサイドバーの上部にあります。",
    "tr": ", 98SE temasında kenar çubuğunun üstüne",
    "zh": "，在 98SE 佈景中則是側邊欄頂端",
    "zh-cn": "，在 98SE 主题中则是侧边栏顶部",
    "bn": ", আর 98SE থিমে সাইডবারের উপরে",
    "ru": ", а в теме 98SE вверху боковой панели",
    "kk": ", ал 98SE тақырыбында бүйір панелінің жоғарғы жағына",
    "vi": ", hoặc ở đầu thanh bên trong chủ đề 98SE",
    "uk": ", а в темі 98SE вгорі бічної панелі",
    "nb": ", eller øverst i sidepanelet i 98SE",
    "pt": ", ou no topo da barra lateral no 98SE",
    "sv": ", eller överst i sidofältet i 98SE",
    "ko": "하며, 98SE에서는 사이드바 맨 위로 이동",
    "ar": "، أو أعلى الشريط الجانبي في سمة 98SE",
    "he": ", ובערכת הנושא 98SE לראש סרגל הצד",
    "fa": " و در پوسته 98SE به بالای نوار کناری",
    "ur": "، اور 98SE میں سائیڈ بار کے اوپر",
    "hi": ", और 98SE में साइडबार के ऊपर",
    "id": ", atau di bagian atas bilah samping pada 98SE"
  };
  var lastSentence98 = /\s*[^.。।۔]*98SE[^.。।۔]*[.。।۔]\s*$/;

  Object.keys(texts).forEach(function (locale) {
    var words = I18N[locale];
    keys.forEach(function (key, i) { words[key] = texts[locale][i]; });
    words.hp_10 = words.hp_10.replace(searchIn98[locale], "");
    words.h200_tabs_2 = words.h200_tabs_2.replace(lastSentence98, "");
  });
})();
