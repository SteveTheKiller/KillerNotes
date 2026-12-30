// KillerNotes 2.1.0 has 30 languages. This changes the number in the older translations, whose texts say 28, and puts
// Dutch and Thai in the technical page's list, before Polish and before Turkish. It also says which speech models the
// other languages get.
// Load after the other kn-i18n files and before kn.js. Dutch and Thai have their own files and need nothing here.
(function () {
  var numbers = {
    sl: [["Osemindvajset", "Trideset"], ["osemindvajset", "trideset"]],
    uk: [["Двадцять вісім", "Тридцять"], ["двадцятьма вісьмома", "тридцятьма"]],
    sv: [["Tjugoåtta", "Trettio"], ["tjugoåtta", "trettio"]],
    id: [["Dua puluh delapan", "Tiga puluh"], ["dua puluh delapan", "tiga puluh"]],
    ar: [["ثمانٍ وعشرون", "ثلاثون"], ["ثمانٍ وعشرين", "ثلاثين"]],
    he: [["עשרים ושמונה", "שלושים"]],
    fa: [["بیست‌وهشت", "سی"], ["۲۸", "۳۰"]],
    ur: [["اٹھائیس", "تیس"]],
    hi: [["अट्ठाईस", "तीस"]],
    bn: [["২৮", "৩০"]]
  };
  // Dutch, Polish, Thai, Turkish, each as it stands in the list.
  var list = {
    sl: ["nizozemščino", "poljščino", "tajščino", "turščino"], it: ["olandese", "polacco", "thailandese", "turco"],
    hu: ["holland", "lengyel", "thai", "török"], pl: ["niderlandzkim", "polskim", "tajskim", "tureckim"],
    cs: ["nizozemština", "polština", "thajština", "turečtina"], es: ["neerlandés", "polaco", "tailandés", "turco"],
    de: ["Niederländisch", "Polnisch", "Thailändisch", "Türkisch"], fr: ["néerlandais", "polonais", "thaï", "turc"],
    ja: ["オランダ語", "ポーランド語", "タイ語", "トルコ語"], tr: ["Felemenkçe", "Lehçe", "Tayca", "Türkçe"],
    zh: ["荷蘭文", "波蘭文", "泰文", "土耳其文"], "zh-cn": ["荷兰语", "波兰语", "泰语", "土耳其语"],
    bn: ["ডাচ", "পোলিশ", "থাই", "তুর্কি"], ru: ["нидерландском", "польском", "тайском", "турецком"],
    kk: ["нидерланд", "поляк", "тай", "түрік"], vi: ["Tiếng Hà Lan", "Tiếng Ba Lan", "Tiếng Thái", "Tiếng Thổ Nhĩ Kỳ"],
    uk: ["нідерландською", "польською", "тайською", "турецькою"], nb: ["nederlandsk", "polsk", "thai", "tyrkisk"],
    pt: ["holandês", "polonês", "tailandês", "turco"], sv: ["nederländska", "polska", "thailändska", "turkiska"],
    ko: ["네덜란드어", "폴란드어", "태국어", "튀르키예어"], ar: ["والهولندية", "والبولندية", "والتايلاندية", "والتركية"],
    he: ["הולנדית", "פולנית", "תאית", "טורקית"], fa: ["هلندی", "لهستانی", "تایلندی", "ترکی"],
    ur: ["ڈچ", "پولش", "تھائی", "ترکی"], hi: ["डच", "पोलिश", "थाई", "तुर्की"], id: ["Belanda", "Polandia", "Thai", "Turki"]
  };
  // The table of speech models lists the English ones. This follows the text below it.
  var models = {
    sl: "Za druge jezike KillerNotes prenese večjezični model enake velikosti.",
    it: "Per le altre lingue KillerNotes scarica il modello multilingue della stessa dimensione.",
    hu: "Más nyelvekhez a KillerNotes az azonos méretű többnyelvű modellt tölti le.",
    pl: "Dla innych języków KillerNotes pobiera wielojęzyczny model tej samej wielkości.",
    cs: "Pro ostatní jazyky KillerNotes stáhne vícejazyčný model stejné velikosti.",
    es: "Para los demás idiomas, KillerNotes descarga el modelo multilingüe del mismo tamaño.",
    de: "Für andere Sprachen lädt KillerNotes das mehrsprachige Modell derselben Größe herunter.",
    fr: "Pour les autres langues, KillerNotes télécharge le modèle multilingue de la même taille.",
    ja: "ほかの言語では、同じサイズの多言語モデルをダウンロードします。",
    tr: "Diğer diller için KillerNotes aynı boyuttaki çok dilli modeli indirir.",
    zh: "其他語言則會下載相同大小的多語言模型。",
    "zh-cn": "其他语言则会下载相同大小的多语言模型。",
    bn: "অন্য ভাষার জন্য KillerNotes একই আকারের বহুভাষিক মডেল ডাউনলোড করে।",
    ru: "Для других языков KillerNotes загружает многоязычную модель того же размера.",
    kk: "Басқа тілдер үшін KillerNotes көлемі бірдей көптілді модельді жүктейді.",
    vi: "Với các ngôn ngữ khác, KillerNotes tải mô hình đa ngôn ngữ cùng kích thước.",
    uk: "Для інших мов KillerNotes завантажує багатомовну модель того самого розміру.",
    nb: "For andre språk laster KillerNotes ned den flerspråklige modellen i samme størrelse.",
    pt: "Para outros idiomas, o KillerNotes baixa o modelo multilíngue do mesmo tamanho.",
    sv: "För andra språk laddar KillerNotes ned den flerspråkiga modellen i samma storlek.",
    ko: "다른 언어의 경우 같은 크기의 다국어 모델을 다운로드합니다.",
    ar: "وللغات الأخرى ينزّل KillerNotes النموذج متعدد اللغات من الحجم نفسه.",
    he: "לשפות אחרות KillerNotes מוריד את המודל הרב-לשוני באותו גודל.",
    fa: "برای زبان‌های دیگر، KillerNotes مدل چندزبانه با همان اندازه را دانلود می‌کند.",
    ur: "دیگر زبانوں کے لیے KillerNotes اسی سائز کا کثیر لسانی ماڈل ڈاؤن لوڈ کرتا ہے۔",
    hi: "दूसरी भाषाओं के लिए KillerNotes उसी आकार का बहुभाषी मॉडल डाउनलोड करता है।",
    id: "Untuk bahasa lain, KillerNotes mengunduh model multibahasa dengan ukuran yang sama."
  };
  var between = { ja: "、", zh: "、", "zh-cn": "、", ar: " ", fa: "، ", ur: "، " };
  Object.keys(list).forEach(function (locale) {
    var texts = I18N[locale];
    if (!texts) return;
    ["f_lang_t", "f_lang_d", "and_look_d", "hp_72", "t_loc_p1", "t_spec_r14v"].forEach(function (key) {
      if (!texts[key]) return;
      (numbers[locale] || []).concat([["28", "30"]]).forEach(function (pair) { texts[key] = texts[key].split(pair[0]).join(pair[1]); });
    });
    var names = list[locale], gap = between[locale] || ", ";
    if (texts.t_loc_p1) texts.t_loc_p1 = texts.t_loc_p1.replace(names[1], names[0] + gap + names[1]).replace(names[3], names[2] + gap + names[3]);
    if (texts.s160_t_models) texts.s160_t_models += (/^(ja|zh|zh-cn)$/.test(locale) ? "" : " ") + models[locale];
    if (texts.t_spec_r14v)texts.t_spec_r14v = texts.t_spec_r14v.replace("nb, pl,", "nb, nl, pl,").replace("sv, tr,", "sv, th, tr,");
  });
}());
