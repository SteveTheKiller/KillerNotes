// The picture captions follow the pictures of 2.0.2: another theme or accent color in seven of them. It loads after
// kn-i18n-themes.js, because by then every text names the themes in its own language.
// Each row: the old and the new accent words of the tab card's, the syntax colors' and App Settings' picture.
(function () {
  var accents = {
    "it": ["verde acqua", "arancione", "rosso", "verde", "blu", "magenta"],
    "es": ["verde azulado", "naranja", "rojo", "verde", "azul", "magenta"],
    "fr": ["sarcelle", "orange", "rouge", "vert", "bleu", "magenta"],
    "de": ["Petrol-Akzent", "Orange-Akzent", "rotem", "grünem", "blauem Akzent", "Magenta-Akzent"],
    "pt": ["verde-azulado", "laranja", "vermelho", "verde", "azul", "magenta"],
    "nb": ["blågrønn", "oransje", "rød", "grønn", "blå", "magenta"],
    "sv": ["blågrön", "orange", "röd", "grön", "blå", "magenta"],
    "pl": ["morskim", "pomarańczowym", "czerwonym", "zielonym", "niebieskim akcentem", "akcentem w kolorze magenta"],
    "sl": ["modrozelenim", "oranžnim", "rdečim", "zelenim", "modrim", "škrlatnim"],
    "cs": ["modrozeleným", "oranžovým", "s červeným", "se zeleným", "modrým", "purpurovým"],
    "hu": ["kékeszöld", "narancssárga", "piros", "zöld", "kék", "bíbor"],
    "ja": ["ティール", "オレンジ", "赤", "緑", "青", "マゼンタ"],
    "tr": ["camgöbeği", "turuncu", "kırmızı", "yeşil", "mavi", "macenta"],
    "zh": ["藍綠色", "橙色", "紅色", "綠色", "藍色", "洋紅色"],
    "zh-cn": ["蓝绿色", "橙色", "红色", "绿色", "蓝色", "品红色"],
    "ko": ["청록색", "주황색", "빨간색", "녹색", "파란색", "자홍색"],
    "ru": ["бирюзовым", "оранжевым", "красным", "зелёным", "синим", "пурпурным"],
    "uk": ["бірюзовим", "помаранчевим", "з червоним", "із зеленим", "із синім", "з пурпуровим"],
    "kk": ["көкшіл-жасыл", "қызғылт сары", "қызыл", "жасыл", "көк", "қызғылт күлгін"],
    "vi": ["xanh mòng két", "cam", "đỏ", "xanh lá", "xanh dương", "đỏ tía"],
    "bn": ["টিল", "কমলা", "লাল", "সবুজ", "নীল", "ম্যাজেন্টা"],
    "hi": ["टील", "नारंगी", "लाल", "हरे", "नीले", "मैजेंटा"],
    "id": ["teal", "oranye", "merah", "hijau", "biru", "magenta"],
    "ar": ["أزرق مخضر", "برتقالي", "أحمر", "أخضر", "أزرق", "أرجواني فاتح"],
    "he": ["בטורקיז", "בכתום", "באדום", "בירוק", "כחולה", "במגנטה"],
    "fa": ["سبزآبی", "نارنجی", "قرمز", "سبز", "آبی", "سرخابی"],
    "ur": ["فیروزی", "نارنجی", "سرخ", "سبز", "نیلے", "میجنٹا"]
  };
  Object.keys(accents).forEach(function (locale) {
    var words = I18N[locale], row = accents[locale];
    if (!words) return;
    function change(key, from, to) { if (words[key]) words[key] = words[key].replace(from, to); }
    function theme(key, from, to) { change(key, words['theme_' + from], words['theme_' + to]); }
    theme('shot_tabs', 'dark', 'light');
    change('shot_tabs', row[0], row[1]);
    change('shot_syntax', row[2], row[3]);
    change('shot_settings', row[4], row[5]);
    theme('shot_tools', 'malaise', 'mourning');
    theme('shot_notecard', 'blood', 'greed');
    theme('shot_groups', 'ectoplasm', 'blood');
    // This one had an accent, Malaise has none: the words before the colon are the theme alone.
    change('shot_cards', /^.*?(?=\s*[:：])/, (locale === 'sv' ? 'Temat ' : '') + words.theme_malaise + (locale === 'ko' ? ' 테마' : ''));
  });

  // 2.1.0: the client review is in Exposure, and the words before the colon are the theme alone.
  Object.keys(I18N).forEach(function (locale) {
    var words = I18N[locale];
    if (locale === 'en' || !words.shot_workspace || !words.theme_exposure) return;
    words.shot_workspace = words.shot_workspace.replace(/^.*?(?=\s*[:：])/, words.theme_exposure + (locale === 'ko' ? ' 테마' : ''));
  });

  // The first picture of the front page: the window and three phones with the same notes.
  var sync = {
    "es": "Las mismas notas en un PC y tres teléfonos: la sincronización mantiene al día todos los dispositivos.",
    "fr": "Les mêmes notes sur un PC et trois téléphones : la synchronisation garde chaque appareil à jour.",
    "de": "Dieselben Notizen auf einem PC und drei Handys: Die Synchronisierung hält jedes Gerät auf dem neuesten Stand.",
    "it": "Le stesse note su un PC e tre telefoni: la sincronizzazione tiene aggiornato ogni dispositivo.",
    "pt": "As mesmas notas em um PC e três celulares: a sincronização mantém todos os dispositivos atualizados.",
    "nb": "De samme notatene på en PC og tre telefoner: synkronisering holder alle enhetene oppdatert.",
    "sv": "Samma anteckningar på en dator och tre telefoner: synkroniseringen håller alla enheter uppdaterade.",
    "pl": "Te same notatki na komputerze i trzech telefonach: synchronizacja dba o aktualność każdego urządzenia.",
    "cs": "Stejné poznámky na počítači a třech telefonech: synchronizace udržuje každé zařízení aktuální.",
    "hu": "Ugyanazok a jegyzetek egy számítógépen és három telefonon: a szinkronizálás minden eszközt naprakészen tart.",
    "sl": "Isti zapiski v računalniku in treh telefonih: sinhronizacija skrbi, da je vsaka naprava posodobljena.",
    "tr": "Aynı notlar bir bilgisayarda ve üç telefonda: senkronizasyon her cihazı güncel tutar.",
    "ru": "Одни и те же заметки на компьютере и трёх телефонах: синхронизация поддерживает каждое устройство в актуальном состоянии.",
    "uk": "Ті самі нотатки на комп'ютері й трьох телефонах: синхронізація підтримує кожен пристрій в актуальному стані.",
    "kk": "Бір компьютер мен үш телефондағы бірдей жазбалар: синхрондау әр құрылғыны жаңартып отырады.",
    "vi": "Cùng những ghi chú đó trên một máy tính và ba điện thoại: đồng bộ giúp mọi thiết bị luôn được cập nhật.",
    "id": "Catatan yang sama di satu PC dan tiga ponsel: sinkronisasi menjaga setiap perangkat tetap mutakhir.",
    "ja": "1台のPCと3台のスマートフォンに同じメモ：同期ですべてのデバイスが最新の状態に。",
    "ko": "PC 한 대와 휴대폰 세 대에 있는 같은 메모: 동기화가 모든 기기를 최신 상태로 유지합니다.",
    "zh-cn": "一台电脑和三部手机上的相同笔记：同步让每台设备保持最新。",
    "zh": "一台電腦和三支手機上的相同筆記：同步讓每台裝置保持最新。",
    "bn": "একটি পিসি ও তিনটি ফোনে একই নোট: সিঙ্ক প্রতিটি ডিভাইস হালনাগাদ রাখে।",
    "hi": "एक पीसी और तीन फ़ोन पर वही नोट: सिंक हर डिवाइस को अप टू डेट रखता है।",
    "ar": "الملاحظات نفسها على كمبيوتر وثلاثة هواتف: تحافظ المزامنة على تحديث كل جهاز.",
    "he": "אותן הערות במחשב ובשלושה טלפונים: הסנכרון שומר על כל המכשירים מעודכנים.",
    "fa": "همان یادداشت‌ها روی یک رایانه و سه تلفن: همگام‌سازی همه‌ی دستگاه‌ها را به‌روز نگه می‌دارد.",
    "ur": "ایک پی سی اور تین فونز پر وہی نوٹس: مطابقت پذیری ہر ڈیوائس کو تازہ ترین رکھتی ہے۔"
  };
  Object.keys(sync).forEach(function (locale) { if (I18N[locale]) I18N[locale].shot_sync = sync[locale]; });
}());
