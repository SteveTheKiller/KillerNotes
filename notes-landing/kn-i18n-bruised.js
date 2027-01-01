// 2.1.0: Blood, Greed and Cyanotic are one theme, Bruised, as its red, green and blue. It loads after kn-i18n-themes.js
// and kn-i18n-shots.js, when every text names the old themes in its own language, and names the new one instead.
// Each row: the theme's name as in Strings/, then the theme in green, in red and in blue, then fifteen and thirteen as
// the help page writes them.
(function () {
  var rows = {
    "it": ["Livido", "Livido in verde", "Livido in rosso", "Livido in blu", "quindici", "tredici"],
    "es": ["Amoratado", "Amoratado en verde", "Amoratado en rojo", "Amoratado en azul", "quince", "trece"],
    "fr": ["Meurtri", "Meurtri en vert", "Meurtri en rouge", "Meurtri en bleu", "quinze", "treize"],
    "de": ["Bluterguss", "Bluterguss in Grün", "Bluterguss in Rot", "Bluterguss in Blau", "fünfzehn", "dreizehn"],
    "pt": ["Hematoma", "Hematoma em verde", "Hematoma em vermelho", "Hematoma em azul", "quinze", "treze"],
    "nb": ["Blåmerke", "Blåmerke i grønt", "Blåmerke i rødt", "Blåmerke i blått", "femten", "tretten"],
    "sv": ["Blåmärke", "Blåmärke i grönt", "Blåmärke i rött", "Blåmärke i blått", "femton", "tretton"],
    "pl": ["Siniak", "Siniak w zieleni", "Siniak w czerwieni", "Siniak w błękicie", "piętnaście", "trzynaście"],
    "cs": ["Pohmožděný", "Pohmožděný v zelené", "Pohmožděný v červené", "Pohmožděný v modré", "patnáct", "třináct"],
    "sl": ["Modrica", "Modrica v zeleni", "Modrica v rdeči", "Modrica v modri", "petnajstimi", "trinajstimi"],
    "hu": ["Zúzódás", "Zúzódás zöldben", "Zúzódás pirosban", "Zúzódás kékben", "tizenöt", "tizenhárom"],
    "tr": ["Morluk", "Morluk (yeşil)", "Morluk (kırmızı)", "Morluk (mavi)", "on beş", "on üç"],
    "ru": ["Синяк", "Синяк в зелёном цвете", "Синяк в красном цвете", "Синяк в синем цвете", "пятнадцать", "тринадцать"],
    "uk": ["Синець", "Синець у зеленому кольорі", "Синець у червоному кольорі", "Синець у синьому кольорі", "п'ятнадцять", "тринадцять"],
    "kk": ["Көгерген", "Көгерген (жасыл)", "Көгерген (қызыл)", "Көгерген (көк)", "он бес", "он үш"],
    "vi": ["Bầm tím", "Bầm tím màu xanh lá", "Bầm tím màu đỏ", "Bầm tím màu xanh dương", "mười lăm", "mười ba"],
    "id": ["Memar", "Memar warna hijau", "Memar warna merah", "Memar warna biru", "lima belas", "tiga belas"],
    "nl": ["Gekneusd", "Gekneusd in groen", "Gekneusd in rood", "Gekneusd in blauw", "vijftien", "dertien"],
    "th": ["ฟกช้ำ", "ฟกช้ำสีเขียว", "ฟกช้ำสีแดง", "ฟกช้ำสีน้ำเงิน", "สิบห้า", "สิบสาม"],
    "ja": ["ブルーズド", "緑のブルーズド", "赤のブルーズド", "青のブルーズド", "15", "13"],
    "ko": ["멍", "멍(녹색)", "멍(빨간색)", "멍(파란색)", "열다섯", "열세"],
    "zh-cn": ["淤青", "淤青（绿色）", "淤青（红色）", "淤青（蓝色）", "十五", "十三"],
    "zh": ["瘀青", "瘀青（綠色）", "瘀青（紅色）", "瘀青（藍色）", "十五", "十三"],
    "bn": ["কালশিটে", "সবুজ রঙের কালশিটে", "লাল রঙের কালশিটে", "নীল রঙের কালশিটে", "পনেরোটি", "তেরোটি"],
    "hi": ["चोटिल", "हरे रंग में चोटिल", "लाल रंग में चोटिल", "नीले रंग में चोटिल", "पंद्रह", "तेरह"],
    "ar": ["الكدمات", "الكدمات بالأخضر", "الكدمات بالأحمر", "الكدمات بالأزرق", "خمس عشرة", "ثلاث عشرة"],
    "he": ["חבול", "חבול בירוק", "חבול באדום", "חבול בכחול", "חמש עשרה", "שלוש עשרה"],
    "fa": ["کبودی", "کبودی به رنگ سبز", "کبودی به رنگ قرمز", "کبودی به رنگ آبی", "پانزده", "سیزده"],
    "ur": ["چوٹ زدہ", "سبز رنگ میں چوٹ زدہ", "سرخ رنگ میں چوٹ زدہ", "نیلے رنگ میں چوٹ زدہ", "پندرہ", "تیرہ"]
  };
  // Malaise and Ectoplasm are Delirium's teal and purple. Each row: Delirium in purple and in teal, then eleven.
  var delirium = {
    "it": ["Delirio in viola", "Delirio in verde acqua", "undici"],
    "es": ["Delirio en morado", "Delirio en verde azulado", "once"],
    "fr": ["Délire en violet", "Délire en bleu sarcelle", "onze"],
    "de": ["Delirium in Lila", "Delirium in Petrol", "elf"],
    "pt": ["Delírio em roxo", "Delírio em verde-azulado", "onze"],
    "nb": ["Delirium i lilla", "Delirium i blågrønt", "elleve"],
    "sv": ["Delirium i lila", "Delirium i blågrönt", "elva"],
    "pl": ["Delirium w fiolecie", "Delirium w kolorze morskim", "jedenaście"],
    "cs": ["Delirium ve fialové", "Delirium v modrozelené", "jedenáct"],
    "sl": ["Delirij v vijolični", "Delirij v modrozeleni", "enajstimi"],
    "hu": ["Delírium lilában", "Delírium kékeszöldben", "tizenegy"],
    "tr": ["Hezeyan (mor)", "Hezeyan (camgöbeği)", "on bir"],
    "ru": ["Бред в фиолетовом цвете", "Бред в бирюзовом цвете", "одиннадцать"],
    "uk": ["Марення у фіолетовому кольорі", "Марення у бірюзовому кольорі", "одинадцять"],
    "kk": ["Сандырақ (күлгін)", "Сандырақ (көкшіл жасыл)", "он бір"],
    "vi": ["Mê sảng màu tím", "Mê sảng màu xanh mòng két", "mười một"],
    "id": ["Delirium warna ungu", "Delirium warna hijau kebiruan", "sebelas"],
    "nl": ["Delirium in paars", "Delirium in blauwgroen", "elf"],
    "th": ["เพ้อคลั่งสีม่วง", "เพ้อคลั่งสีเขียวอมน้ำเงิน", "สิบเอ็ด"],
    "ja": ["紫のデリリウム", "ティールのデリリウム", "11"],
    "ko": ["섬망(보라)", "섬망(청록)", "열한"],
    "zh-cn": ["谵妄（紫色）", "谵妄（青色）", "十一"],
    "zh": ["譫妄（紫色）", "譫妄（青色）", "十一"],
    "bn": ["বেগুনি রঙের প্রলাপ", "টিল রঙের প্রলাপ", "এগারোটি"],
    "hi": ["बैंगनी रंग में प्रलाप", "हरे-नीले रंग में प्रलाप", "ग्यारह"],
    "ar": ["الهذيان بالأرجواني", "الهذيان بالأزرق المخضر", "إحدى عشرة"],
    "he": ["הזיה בסגול", "הזיה בטורקיז", "אחת עשרה"],
    "fa": ["هذیان به رنگ بنفش", "هذیان به رنگ سبز‌آبی", "یازده"],
    "ur": ["جامنی رنگ میں ہذیان", "ٹیل رنگ میں ہذیان", "گیارہ"]
  };
  Object.keys(rows).forEach(function (locale) {
    var words = I18N[locale], row = rows[locale];
    if (!words) return;
    var blood = words.theme_blood, greed = words.theme_greed, cyanotic = words.theme_cyanotic, last = words.theme_exposure;
    function change(key, from, to) { if (words[key]) words[key] = words[key].replace(from, to); }
    function count(key) {
      change(key, '15', '13');
      change(key, '১৫', '১৩');
      change(key, '۱۵', '۱۳');
    }
    change('shot_notecard', greed, row[1]);
    change('shot_and_trio', greed, row[1]);
    change('shot_groups', blood, row[2]);
    change('shot_and_sketch', cyanotic, row[3]);

    count('site_themes_current');
    count('and_look_d');
    count('t_spec_r13v');
    change('site_themes_current', '57', '76');
    change('site_themes_current', '۵۷', '۷۶');
    change('hp_72', row[4], row[5]);

    // "98SE, Trash Polka and Exposure" gets Bruised, and Mourning, Delirium and Sepulchre, which have eight colors now: the
    // "and" moves behind Delirium, and commas take its place.
    var text = words.site_themes_current, trash = words.theme_trashpolka;
    var from = text ? text.indexOf(trash) + trash.length : 0, to = text ? text.indexOf(last, from) : -1;
    if (to > 0) {
      var and = text.slice(from, to), comma = /^(zh|zh-cn|ja)$/.test(locale) ? '、' : /^(fa|ur)$/.test(locale) ? '، ' : locale === 'th' ? ' ' : locale === 'ar' ? and : ', ';
      words.site_themes_current = text.slice(0, from) + comma + last + comma + row[0] + comma + words.theme_mourning + comma + words.theme_delirium + (locale === 'it' ? ' e ' : and) + words.theme_sepulchre + text.slice(to + last.length);
    }
    // In the list of all themes Bruised stands where Blood did.
    [greed, cyanotic].forEach(function (old) {
      change('t_spec_r13v', new RegExp('[,،、]\\s*' + old + '(?=[,،、)）])'), '');
    });
    change('t_spec_r13v', blood, row[0]);

    // Thirteen themes with 76 looks are eleven with 81.
    var malaise = words.theme_malaise, ectoplasm = words.theme_ectoplasm, now = delirium[locale];
    change('shot_sysmenu', ectoplasm, now[0]);
    change('shot_cards', malaise, now[1]);
    ['site_themes_current', 'and_look_d', 't_spec_r13v'].forEach(function (key) {
      change(key, '13', '11');
      change(key, '১৩', '১১');
      change(key, '۱۳', '۱۱');
    });
    change('site_themes_current', '76', '81');
    change('site_themes_current', '۷۶', '۸۱');
    if (locale === 'ru') change('site_themes_current', '81 вариантов', '81 вариант');
    if (locale === 'uk') change('site_themes_current', '81 виглядів', '81 вигляд');
    change('hp_72', row[5], now[2]);
    if (locale === 'sl') change('hp_72', 's enajstimi', 'z enajstimi');
    [malaise, ectoplasm].forEach(function (old) {
      change('t_spec_r13v', new RegExp('[,،、]\\s*' + old + '(?=[,،、)）])'), '');
    });

    words.theme_bruised = row[0];
    delete words.theme_malaise;
    delete words.theme_ectoplasm;
    delete words.theme_blood;
    delete words.theme_greed;
    delete words.theme_cyanotic;
  });
}());
