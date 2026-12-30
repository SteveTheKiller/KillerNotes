// KillerNotes 2.1.0 has 30 languages. This changes the number in the older translations, whose texts say 28, and puts
// Dutch and Thai in the technical page's list, before Polish and before Turkish. It also says which speech models the
// other languages get, and what other people can do in a sync folder.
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
  var folder = {
    sl: "Če sinhronizirate prek mape, drugi z dostopom do nje ne morejo brati ali ponarejati vaših zapiskov, lahko pa izbrišejo datoteke in vidijo, kdaj sinhronizirate.",
    it: "Se sincronizzi tramite una cartella, chi altro vi ha accesso non può leggere né falsificare le tue note, ma può eliminare i file e vedere quando sincronizzi.",
    hu: "Ha mappán keresztül szinkronizál, a mappához hozzáférő mások nem tudják elolvasni vagy meghamisítani a jegyzeteit, de törölhetik a fájlokat, és láthatják, mikor szinkronizál.",
    pl: "Jeśli synchronizujesz przez folder, inne osoby z dostępem do niego nie mogą czytać ani podrabiać twoich notatek, ale mogą usunąć pliki i widzieć, kiedy synchronizujesz.",
    cs: "Pokud synchronizujete přes složku, ostatní lidé s přístupem k ní nemohou vaše poznámky číst ani padělat, ale mohou smazat soubory a vidět, kdy synchronizujete.",
    es: "Si sincronizas mediante una carpeta, otras personas con acceso a ella no pueden leer ni falsificar tus notas, pero sí eliminar los archivos y ver cuándo sincronizas.",
    de: "Wenn du über einen Ordner synchronisierst, können andere mit Zugriff auf den Ordner deine Notizen nicht lesen oder fälschen, aber sie können die Dateien löschen und sehen, wann du synchronisierst.",
    fr: "Si vous synchronisez via un dossier, les autres personnes qui y ont accès ne peuvent ni lire ni falsifier vos notes, mais elles peuvent supprimer les fichiers et voir quand vous synchronisez.",
    ja: "フォルダーで同期する場合、そのフォルダーにアクセスできるほかの人は、ノートを読んだり偽造したりはできませんが、ファイルを削除したり、同期した時刻を見たりすることはできます。",
    tr: "Bir klasör üzerinden senkronize ederseniz klasöre erişimi olan diğer kişiler notlarınızı okuyamaz veya sahtesini yapamaz, ancak dosyaları silebilir ve ne zaman senkronize ettiğinizi görebilir.",
    zh: "如果你透過資料夾同步，其他能存取該資料夾的人無法讀取或偽造你的筆記，但可以刪除檔案，也能看到你何時同步。",
    "zh-cn": "如果你通过文件夹同步，其他能访问该文件夹的人无法读取或伪造你的笔记，但可以删除文件，也能看到你何时同步。",
    bn: "আপনি কোনো ফোল্ডারের মাধ্যমে সিঙ্ক করলে, সেই ফোল্ডারে প্রবেশাধিকার আছে এমন অন্যরা আপনার নোট পড়তে বা জাল করতে পারে না, তবে ফাইল মুছে ফেলতে এবং আপনি কখন সিঙ্ক করেন তা দেখতে পারে।",
    ru: "Если вы синхронизируете через папку, другие люди с доступом к ней не могут прочитать или подделать ваши заметки, но могут удалить файлы и видеть, когда вы синхронизируете.",
    kk: "Қалта арқылы синхрондасаңыз, сол қалтаға кіре алатын басқа адамдар жазбаларыңызды оқи да, қолдан жасай да алмайды, бірақ файлдарды жойып, қашан синхрондағаныңызды көре алады.",
    vi: "Nếu bạn đồng bộ qua một thư mục, những người khác có quyền truy cập thư mục đó không thể đọc hay giả mạo ghi chú của bạn, nhưng họ có thể xóa tệp và thấy bạn đồng bộ khi nào.",
    uk: "Якщо ви синхронізуєте через папку, інші люди з доступом до неї не можуть прочитати чи підробити ваші нотатки, але можуть видалити файли й бачити, коли ви синхронізуєте.",
    nb: "Hvis du synkroniserer gjennom en mappe, kan ikke andre med tilgang til mappen lese eller forfalske notatene dine, men de kan slette filene og se når du synkroniserer.",
    pt: "Se você sincroniza por uma pasta, outras pessoas com acesso a ela não conseguem ler nem falsificar suas notas, mas podem excluir os arquivos e ver quando você sincroniza.",
    sv: "Om du synkroniserar via en mapp kan andra med åtkomst till mappen inte läsa eller förfalska dina anteckningar, men de kan ta bort filerna och se när du synkroniserar.",
    ko: "폴더를 통해 동기화하면 그 폴더에 접근할 수 있는 다른 사람은 메모를 읽거나 위조할 수 없지만, 파일을 삭제하거나 언제 동기화하는지 볼 수는 있습니다.",
    ar: "إذا كنت تزامن عبر مجلد، فلا يستطيع الآخرون الذين لديهم وصول إليه قراءة ملاحظاتك أو تزويرها، لكن يمكنهم حذف الملفات ومعرفة وقت المزامنة.",
    he: "בסנכרון דרך תיקייה, אנשים אחרים עם גישה לתיקייה לא יכולים לקרוא או לזייף את ההערות שלך, אבל הם יכולים למחוק את הקבצים ולראות מתי הסנכרון מתבצע.",
    fa: "اگر از طریق یک پوشه همگام‌سازی کنید، افراد دیگری که به آن پوشه دسترسی دارند نمی‌توانند یادداشت‌های شما را بخوانند یا جعل کنند، اما می‌توانند فایل‌ها را حذف کنند و ببینند چه زمانی همگام‌سازی می‌کنید.",
    ur: "اگر آپ کسی فولڈر کے ذریعے مطابقت پذیری کریں تو اس فولڈر تک رسائی رکھنے والے دوسرے لوگ آپ کے نوٹس پڑھ یا جعلی نہیں بنا سکتے، لیکن وہ فائلیں حذف کر سکتے ہیں اور دیکھ سکتے ہیں کہ آپ کب مطابقت پذیری کرتے ہیں۔",
    hi: "अगर आप किसी फ़ोल्डर के ज़रिए सिंक करते हैं, तो उस फ़ोल्डर तक पहुँच रखने वाले दूसरे लोग आपके नोट न पढ़ सकते हैं, न नकली बना सकते हैं, लेकिन वे फ़ाइलें हटा सकते हैं और देख सकते हैं कि आप कब सिंक करते हैं।",
    id: "Jika Anda menyinkronkan melalui folder, orang lain yang punya akses ke folder itu tidak dapat membaca atau memalsukan catatan Anda, tetapi mereka dapat menghapus filenya dan melihat kapan Anda menyinkronkan."
  };
  var between = { ja: "、", zh: "、", "zh-cn": "、", ar: " ", fa: "، ", ur: "، " };
  Object.keys(list).forEach(function (locale) {
    var texts = I18N[locale];
    if (!texts) return;
    texts.sy_folder = folder[locale];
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
