// The app's own theme names in every language, the same as Str_Theme_ in Strings/. It loads after the other kn-i18n
// files. The theme buttons take their tooltips from here, and so do the texts that name a theme: they are written with
// the English names, such as "Trash Polka", and get the language's own here.
(function () {
  var english = ["Dark", "Light", "Black", "Trash Polka", "Exposure", "Blood", "Greed", "Cyanotic", "Ectoplasm", "Decay", "Malaise", "Sepulchre", "Delirium", "Mourning"];
  var buttons = ["dark", "light", "hc", "trashpolka", "exposure", "blood", "greed", "cyanotic", "ectoplasm", "decay", "malaise", "sepulchre", "delirium", "mourning"];
  var names = {
    "it": ["Scuro", "Chiaro", "Nero", "Polka spazzatura", "Esposizione", "Sangue", "Avidità", "Cianotico", "Ectoplasma", "Decadenza", "Malessere", "Sepolcro", "Delirio", "Lutto"],
    "es": ["Oscuro", "Claro", "Negro", "Polca basura", "Exposición", "Sangre", "Codicia", "Cianótico", "Ectoplasma", "Descomposición", "Malestar", "Sepulcro", "Delirio", "Luto"],
    "fr": ["Sombre", "Clair", "Noir", "Polka poubelle", "Exposition", "Sang", "Avarice", "Cyanotique", "Ectoplasme", "Décomposition", "Malaise", "Sépulcre", "Délire", "Deuil"],
    "de": ["Dunkel", "Hell", "Schwarz", "Müllpolka", "Belichtung", "Blut", "Gier", "Zyanotisch", "Ektoplasma", "Verfall", "Unwohlsein", "Grabmal", "Delirium", "Trauer"],
    "pt": ["Escuro", "Claro", "Preto", "Polca lixo", "Exposição", "Sangue", "Ganância", "Cianótico", "Ectoplasma", "Decadência", "Mal-estar", "Sepulcro", "Delírio", "Luto"],
    "nb": ["Mørk", "Lys", "Svart", "Søppelpolka", "Eksponering", "Blod", "Grådighet", "Cyanotisk", "Ektoplasma", "Forfall", "Ubehag", "Gravkammer", "Delirium", "Sorg"],
    "sv": ["Mörkt", "Ljust", "Svart", "Skräppolka", "Exponering", "Blod", "Girighet", "Cyanotisk", "Ektoplasma", "Förfall", "Olust", "Gravkammare", "Delirium", "Sorg"],
    "pl": ["Ciemny", "Jasny", "Czarny", "Śmieciowa polka", "Ekspozycja", "Krew", "Chciwość", "Sinica", "Ektoplazma", "Rozkład", "Marazm", "Grobowiec", "Delirium", "Żałoba"],
    "cs": ["Tmavý", "Světlý", "Černý", "Odpadková polka", "Expozice", "Krvavý", "Chamtivost", "Cyanotický", "Ektoplazma", "Rozklad", "Malátnost", "Hrobka", "Delirium", "Smutek"],
    "sl": ["Temna", "Svetla", "Črna", "Smetna polka", "Osvetlitev", "Kri", "Pohlep", "Cianotična", "Ektoplazma", "Razkroj", "Slabost", "Grobnica", "Delirij", "Žalovanje"],
    "hu": ["Sötét", "Világos", "Fekete", "Szemétpolka", "Expozíció", "Vér", "Kapzsiság", "Cianotikus", "Ektoplazma", "Bomlás", "Rosszullét", "Sír", "Delírium", "Gyász"],
    "tr": ["Koyu", "Açık", "Siyah", "Çöp Polka", "Pozlama", "Kan", "Hırs", "Siyanotik", "Ektoplazma", "Çürüme", "Halsizlik", "Kabir", "Hezeyan", "Yas"],
    "ru": ["Тёмная", "Светлая", "Чёрная", "Треш-полька", "Экспозиция", "Кровь", "Алчность", "Цианоз", "Эктоплазма", "Распад", "Недомогание", "Склеп", "Бред", "Траур"],
    "uk": ["Темна", "Світла", "Чорна", "Треш-полька", "Експозиція", "Кров", "Жадоба", "Ціаноз", "Ектоплазма", "Тлін", "Нездужання", "Гробниця", "Марення", "Жалоба"],
    "kk": ["Қараңғы", "Ашық", "Қара", "Треш-полька", "Экспозиция", "Қан", "Ашкөздік", "Цианоз", "Эктоплазма", "Ыдырау", "Науқастық", "Кесене", "Сандырақ", "Аза"],
    "vi": ["Tối", "Sáng", "Đen", "Polka rác", "Phơi sáng", "Máu", "Tham lam", "Tím tái", "Ngoại chất", "Mục rữa", "Uể oải", "Hầm mộ", "Mê sảng", "Tang tóc"],
    "id": ["Gelap", "Terang", "Hitam", "Polka Sampah", "Eksposur", "Darah", "Keserakahan", "Sianotik", "Ektoplasma", "Pembusukan", "Malaise", "Makam", "Delirium", "Berkabung"],
    "nl": ["Donker", "Licht", "Zwart", "Trash Polka", "Belichting", "Bloed", "Hebzucht", "Cyanotisch", "Ectoplasma", "Verval", "Malaise", "Graftombe", "Delirium", "Rouw"],
    "th": ["มืด", "สว่าง", "ดำ", "Trash Polka", "การเปิดรับแสง", "เลือด", "ความโลภ", "เขียวคล้ำ", "เอ็กโทพลาสซึม", "ผุพัง", "ความซึมเซา", "สุสาน", "เพ้อคลั่ง", "ไว้อาลัย"],
    "ja": ["ダーク", "ライト", "ブラック", "トラッシュポルカ", "露出", "ブラッド", "グリード", "シアノティック", "エクトプラズム", "ディケイ", "マレーズ", "セパルカー", "デリリウム", "モーニング"],
    "ko": ["어둡게", "밝게", "블랙", "트래시 폴카", "노출", "블러드", "탐욕", "청색증", "엑토플라즘", "부패", "권태", "무덤", "섬망", "애도"],
    "zh-cn": ["深色", "浅色", "黑色", "垃圾波尔卡", "曝光", "血色", "贪婪", "发绀", "灵质", "腐朽", "倦怠", "陵墓", "谵妄", "哀悼"],
    "zh": ["深色", "淺色", "黑色", "垃圾波爾卡", "曝光", "血紅", "貪婪綠", "藍紫", "靈質", "腐朽", "倦怠", "陵墓", "譫妄", "哀悼"],
    "bn": ["গাঢ়", "হালকা", "কালো", "আবর্জনা পোলকা", "এক্সপোজার", "রক্ত", "লোভ", "নীলাভ", "এক্টোপ্লাজম", "ক্ষয়", "অস্বস্তি", "সমাধি", "প্রলাপ", "শোক"],
    "hi": ["गहरा", "हल्का", "काला", "कचरा पोल्का", "एक्सपोज़र", "रक्त", "लालच", "नीलाभ", "एक्टोप्लाज़्म", "क्षय", "बेचैनी", "समाधि", "प्रलाप", "शोक"],
    "ar": ["داكن", "فاتح", "أسود", "بولكا القمامة", "التعريض", "الدم", "الجشع", "الزرقة", "الإكتوبلازم", "التعفن", "الوعكة", "الضريح", "الهذيان", "الحداد"],
    "he": ["כהה", "בהיר", "שחור", "פולקת אשפה", "חשיפה", "דם", "חמדנות", "כחלון", "אקטופלזמה", "ריקבון", "חוסר נוחות", "קבר", "הזיה", "אבל"],
    "fa": ["تیره", "روشن", "سیاه", "پولکای زباله", "نوردهی", "خون", "طمع", "کبودی", "اکتوپلاسم", "پوسیدگی", "کسالت", "آرامگاه", "هذیان", "سوگواری"],
    "ur": ["گہرا", "ہلکا", "سیاہ", "کچرا پولکا", "ایکسپوژر", "خون", "لالچ", "نیلگوں", "ایکٹوپلازم", "زوال", "بے چینی", "مقبرہ", "ہذیان", "سوگ"]
  };
  // A name counts when no other Latin letter touches it. The Hebrew "and" is joined to a Latin word with a hyphen.
  var written = /(^|[^A-Za-z])(Dark|Light|Black|Trash[ -]Polka|Exposure|Blood|Greed|Cyanotic|Ectoplasm|Decay|Malaise|Sepulchre|Delirium|Mourning)(?![A-Za-z])/g;
  var named = /^(shot_|site_themes_current$|t_spec_r13v$)/;
  Object.keys(names).forEach(function (locale) {
    var texts = I18N[locale], own = names[locale];
    if (!texts) return;
    buttons.forEach(function (button, i) { texts['theme_' + button] = own[i]; });
    Object.keys(texts).forEach(function (key) {
      if (!named.test(key)) return;
      texts[key] = texts[key].replace(/ו-(?=Trash Polka|Exposure)/g, 'ו').replace(written, function (all, before, name) {
        return before + own[english.indexOf(name.replace('-', ' '))];
      });
    });
  });
}());
