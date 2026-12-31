// KillerNotes 2.1.0 has 30 languages. This changes the number in the older translations, whose texts say 28, and puts
// Dutch and Thai in the technical page's list, before Polish and before Turkish. It also says which speech models the
// other languages get, and what other people can do in a sync folder.
// The guide's text about long recordings is here for every language, and the new keys of the theme and language menus.
// Load after the other kn-i18n files, Dutch and Thai too, and before kn.js.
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
  var long = {
    sl: "Besede dolgega posnetka se prikazujejo sproti, skupaj z odstotki, okno pa raste z besedilom. <b>Ustavi prepisovanje</b> (<code>Alt+T</code>) ohrani dosedanje besede. Če okno zaprete, preden je končano, gre posnetek z njimi v zapisek.",
    it: "Le parole di una registrazione lunga compaiono man mano che vengono riconosciute, con la percentuale, e la finestra cresce con il testo. <b>Ferma la trascrizione</b> (<code>Alt+T</code>) conserva le parole raccolte fin lì. Se chiudi la finestra prima della fine, la registrazione va nella nota insieme a quelle.",
    hu: "Hosszú felvételnél a szavak a felismeréssel együtt jelennek meg, a százalékkal együtt, az ablak pedig a szöveggel nő. Az <b>Átírás leállítása</b> (<code>Alt+T</code>) megtartja az addigi szavakat. Ha a vége előtt bezárja az ablakot, a felvétel ezekkel együtt a jegyzetbe kerül.",
    pl: "Słowa z długiego nagrania pojawiają się na bieżąco, razem z procentem, a okno rośnie wraz z tekstem. <b>Zatrzymaj przepisywanie</b> (<code>Alt+T</code>) zachowuje dotychczasowe słowa. Jeśli zamkniesz okno przed końcem, nagranie trafi z nimi do notatki.",
    cs: "Slova dlouhé nahrávky se objevují průběžně, spolu s procenty, a okno roste s textem. <b>Zastavit přepis</b> (<code>Alt+T</code>) dosavadní slova zachová. Pokud okno zavřete před koncem, nahrávka se s nimi vloží do poznámky.",
    es: "Las palabras de una grabación larga aparecen a medida que se reconocen, con el porcentaje, y la ventana crece con el texto. <b>Detener la transcripción</b> (<code>Alt+T</code>) conserva las palabras hasta ahí. Si cierras la ventana antes de que termine, la grabación pasa a la nota con ellas.",
    de: "Bei einer langen Aufnahme erscheinen die Wörter, sobald sie erkannt sind, mit dem Prozentwert, und das Fenster wächst mit dem Text. <b>Transkription stoppen</b> (<code>Alt+T</code>) behält die Wörter bis dahin. Schließt du das Fenster vorher, kommt die Aufnahme mit ihnen in die Notiz.",
    fr: "Les mots d'un long enregistrement apparaissent au fur et à mesure, avec le pourcentage, et la fenêtre grandit avec le texte. <b>Arrêter la transcription</b> (<code>Alt+T</code>) conserve les mots obtenus jusque-là. Si vous fermez la fenêtre avant la fin, l'enregistrement rejoint la note avec eux.",
    ja: "長い録音では、認識された言葉が進み具合（%）とともに順に表示され、ウィンドウは文章に合わせて大きくなります。<b>文字起こしを停止</b>（<code>Alt+T</code>）を押しても、そこまでの言葉は残ります。終わる前にウィンドウを閉じると、録音はその言葉と一緒にノートに入ります。",
    tr: "Uzun bir kaydın sözleri tanındıkça yüzdeyle birlikte görünür ve pencere metinle birlikte büyür. <b>Yazıya dökmeyi durdur</b> (<code>Alt+T</code>) o ana kadarki sözleri korur. Pencereyi bitmeden kapatırsanız kayıt bu sözlerle birlikte nota eklenir.",
    zh: "較長的錄音會一邊辨識一邊顯示文字和百分比，視窗也會隨文字變大。<b>停止轉錄</b>（<code>Alt+T</code>）會保留到此為止的文字。如果在完成前關閉視窗，錄音會連同這些文字放進筆記。",
    "zh-cn": "较长的录音会一边识别一边显示文字和百分比，窗口也会随文字变大。<b>停止转写</b>（<code>Alt+T</code>）会保留到此为止的文字。如果在完成前关闭窗口，录音会连同这些文字放进笔记。",
    bn: "দীর্ঘ রেকর্ডিংয়ের কথাগুলো শনাক্ত হওয়ার সঙ্গে সঙ্গে শতাংশসহ দেখা যায়, আর লেখার সঙ্গে উইন্ডোও বড় হয়। <b>প্রতিলিপি থামান</b> (<code>Alt+T</code>) সেই পর্যন্ত কথাগুলো রেখে দেয়। শেষ হওয়ার আগে উইন্ডো বন্ধ করলে রেকর্ডিংটি সেগুলোসহ নোটে চলে যায়।",
    ru: "Слова длинной записи появляются по мере распознавания вместе с процентом, а окно растёт вместе с текстом. <b>Остановить расшифровку</b> (<code>Alt+T</code>) сохраняет слова до этого места. Если закрыть окно раньше, запись попадёт в заметку вместе с ними.",
    kk: "Ұзақ жазбаның сөздері танылған сайын пайызбен бірге шығады, ал терезе мәтінмен бірге үлкейеді. <b>Мәтінге айналдыруды тоқтату</b> (<code>Alt+T</code>) осы жерге дейінгі сөздерді сақтайды. Терезені аяқталмай жапсаңыз, аудиожазба солармен бірге жазбаға түседі.",
    vi: "Với bản ghi âm dài, lời nói hiện ra ngay khi được nhận dạng, kèm phần trăm, và cửa sổ lớn dần theo văn bản. <b>Dừng chuyển thành văn bản</b> (<code>Alt+T</code>) giữ lại phần lời đến lúc đó. Nếu bạn đóng cửa sổ trước khi xong, bản ghi âm sẽ vào ghi chú cùng phần lời ấy.",
    uk: "Слова довгого запису з'являються в міру розпізнавання разом із відсотком, а вікно росте разом із текстом. <b>Зупинити розпізнавання</b> (<code>Alt+T</code>) зберігає слова до цього місця. Якщо закрити вікно раніше, запис потрапить до нотатки разом із ними.",
    nb: "Ordene i et langt opptak vises etter hvert som de gjenkjennes, sammen med prosenten, og vinduet vokser med teksten. <b>Stopp transkriberingen</b> (<code>Alt+T</code>) beholder ordene fram til da. Lukker du vinduet før det er ferdig, havner opptaket i notatet sammen med dem.",
    pt: "As palavras de uma gravação longa aparecem conforme são reconhecidas, com a porcentagem, e a janela cresce com o texto. <b>Parar a transcrição</b> (<code>Alt+T</code>) mantém as palavras até ali. Se você fechar a janela antes do fim, a gravação vai para a nota com elas.",
    sv: "Orden i en lång inspelning visas allt eftersom de känns igen, tillsammans med procenttalet, och fönstret växer med texten. <b>Stoppa transkriberingen</b> (<code>Alt+T</code>) behåller orden fram till dess. Stänger du fönstret innan det är klart hamnar inspelningen i anteckningen tillsammans med dem.",
    ko: "긴 녹음은 인식되는 대로 내용이 진행률(%)과 함께 나타나고, 창도 텍스트에 맞춰 커집니다. <b>텍스트 변환 중지</b>(<code>Alt+T</code>)를 누르면 그때까지의 내용이 남습니다. 끝나기 전에 창을 닫으면 녹음이 그 내용과 함께 메모에 들어갑니다.",
    ar: "تظهر كلمات التسجيل الطويل فور التعرّف عليها مع النسبة المئوية، وتكبر النافذة مع النص. يُبقي <b>إيقاف التحويل إلى نص</b> (<code>Alt+T</code>) الكلمات حتى ذلك الموضع. وإذا أغلقت النافذة قبل الانتهاء، يُضاف التسجيل معها إلى الملاحظة.",
    he: "המילים של הקלטה ארוכה מופיעות ככל שהן מזוהות, יחד עם האחוזים, והחלון גדל עם הטקסט. <b>עצירת התמלול</b> (<code>Alt+T</code>) שומרת את המילים עד לשם. אם החלון נסגר לפני הסוף, ההקלטה נכנסת לפתק יחד איתן.",
    fa: "واژه‌های یک ضبط طولانی هم‌زمان با تشخیص، همراه با درصد پیشرفت نمایش داده می‌شوند و پنجره با متن بزرگ می‌شود. <b>توقف تبدیل به متن</b> (<code>Alt+T</code>) واژه‌های تا آنجا را نگه می‌دارد. اگر پنجره را پیش از پایان ببندید، ضبط همراه با آن‌ها در یادداشت قرار می‌گیرد.",
    ur: "لمبی ریکارڈنگ کے الفاظ پہچانے جانے کے ساتھ ساتھ فیصد کے ہمراہ نظر آتے ہیں، اور ونڈو متن کے ساتھ بڑی ہوتی ہے۔ <b>ٹرانسکرپشن روکیں</b> (<code>Alt+T</code>) وہاں تک کے الفاظ محفوظ رکھتا ہے۔ اگر آپ ختم ہونے سے پہلے ونڈو بند کر دیں تو ریکارڈنگ ان کے ساتھ نوٹ میں چلی جاتی ہے۔",
    hi: "लंबी रिकॉर्डिंग के शब्द पहचाने जाते ही प्रतिशत के साथ दिखते हैं, और विंडो टेक्स्ट के साथ बड़ी होती है। <b>लिखित रूप देना रोकें</b> (<code>Alt+T</code>) वहाँ तक के शब्द रखता है। पूरा होने से पहले विंडो बंद करने पर रिकॉर्डिंग उनके साथ नोट में चली जाती है।",
    id: "Kata-kata dari rekaman panjang muncul begitu dikenali, bersama persentasenya, dan jendelanya membesar mengikuti teks. <b>Hentikan transkripsi</b> (<code>Alt+T</code>) menyimpan kata-kata sampai di situ. Jika Anda menutup jendela sebelum selesai, rekamannya masuk ke catatan bersama kata-kata itu.",
    nl: "De woorden van een lange opname verschijnen zodra ze herkend zijn, met het percentage erbij, en het venster groeit mee met de tekst. <b>Stoppen met uitschrijven</b> (<code>Alt+T</code>) bewaart de woorden tot daar. Sluit je het venster voordat het klaar is, dan komt de opname met die woorden in de notitie.",
    th: "คำพูดในเสียงบันทึกยาวๆ จะปรากฏทันทีที่จับได้ พร้อมเปอร์เซ็นต์ และหน้าต่างจะขยายตามข้อความ <b>หยุดถอดเสียง</b> (<code>Alt+T</code>) เก็บข้อความจนถึงตรงนั้นไว้ ถ้าปิดหน้าต่างก่อนเสร็จ เสียงบันทึกจะเข้าไปอยู่ในโน้ตพร้อมข้อความนั้น"
  };
  Object.keys(long).forEach(function (locale) { if (I18N[locale]) I18N[locale].hp_long = long[locale]; });
  // What the phone does with a note's formats, how recordings go along in an export, and the sizes of the sidebar's icons.
  var added = {
    sl: ["Telefon pokaže zapiske HTML takšne, kot so videti, ter zapisek pretvori v Markdown in nazaj. Izvozi ga kot besedilo, Rich Text, spletno stran ali Markdown. V ležečem položaju ali na tablici pokaže izvorno kodo ob rezultatu.", "Posnetek gre zraven kot zvok na spletni strani in ob datoteki Markdown ali kot prepis v kateri koli vrsti datoteke.", "Ikone so na voljo v treh velikostih. Izberete jo z desnim klikom ob njih ali s tipkami"],
    it: ["Il telefono mostra le note HTML come appaiono e converte una nota in Markdown e viceversa. La esporta come testo, Rich Text, pagina web o Markdown. In orizzontale o su un tablet mostra il sorgente accanto al risultato.", "Una registrazione viene inclusa come audio in una pagina web e accanto a un file Markdown, oppure come trascrizione in qualsiasi tipo di file.", "Le icone hanno tre dimensioni. Scegline una con un clic destro accanto a esse o premi"],
    hu: ["A telefon a HTML-jegyzeteket úgy mutatja, ahogy kinéznek, és egy jegyzetet Markdownná és vissza is alakít. Szövegként, Rich Textként, weboldalként vagy Markdownként exportálja. Fekvő helyzetben vagy táblagépen a forrás az eredmény mellett látszik.", "A felvétel is vele megy: hangként egy weboldalban és egy Markdown-fájl mellett, vagy átiratként bármilyen fájlban.", "Az ikonoknak három mérete van. Kattintson melléjük jobb gombbal a választáshoz, vagy használja ezeket:"],
    pl: ["Telefon pokazuje notatki HTML tak, jak wyglądają, i konwertuje notatkę na Markdown i z powrotem. Eksportuje ją jako tekst, Rich Text, stronę internetową lub Markdown. W poziomie lub na tablecie pokazuje źródło obok wyniku.", "Nagranie jest dołączane jako dźwięk na stronie internetowej i obok pliku Markdown albo jako transkrypcja w dowolnym rodzaju pliku.", "Ikony mają trzy rozmiary. Wybierz go, klikając obok nich prawym przyciskiem, albo naciśnij"],
    cs: ["Telefon zobrazí poznámky HTML tak, jak vypadají, a převede poznámku do Markdownu i zpět. Exportuje ji jako text, Rich Text, webovou stránku nebo Markdown. Na šířku nebo na tabletu ukáže zdroj vedle výsledku.", "Nahrávka jde s poznámkou jako zvuk na webové stránce a vedle souboru Markdown, nebo jako přepis v jakémkoli druhu souboru.", "Ikony mají tři velikosti. Vyberte ji pravým kliknutím vedle nich, nebo stiskněte"],
    es: ["El teléfono muestra las notas HTML tal como se ven y convierte una nota a Markdown y de vuelta. La exporta como texto, Rich Text, página web o Markdown. En horizontal o en una tableta muestra el código fuente junto al resultado.", "Una grabación se incluye como sonido en una página web y junto a un archivo Markdown, o como transcripción en cualquier tipo de archivo.", "Los iconos tienen tres tamaños. Elige uno con un clic derecho junto a ellos o pulsa"],
    de: ["Das Handy zeigt HTML-Notizen so, wie sie aussehen, und wandelt eine Notiz in Markdown und zurück um. Es exportiert sie als Text, Rich Text, Webseite oder Markdown. Im Querformat oder auf einem Tablet steht der Quelltext neben dem Ergebnis.", "Eine Aufnahme kommt mit: als Ton in einer Webseite und neben einer Markdown-Datei oder als Transkription in jeder Art von Datei.", "Die Symbole gibt es in drei Größen. Wähle eine mit einem Rechtsklick daneben oder drücke"],
    fr: ["Le téléphone affiche les notes HTML telles qu'elles se présentent et convertit une note en Markdown et inversement. Il l'exporte en texte, Rich Text, page web ou Markdown. À l'horizontale ou sur une tablette, la source s'affiche à côté du résultat.", "Un enregistrement est joint sous forme de son dans une page web et à côté d'un fichier Markdown, ou sous forme de transcription dans tout type de fichier.", "Les icônes existent en trois tailles. Choisissez-en une par un clic droit à côté d'elles ou appuyez sur"],
    ja: ["スマートフォンでも、HTMLのノートを見た目どおりに表示し、ノートをMarkdownに変換したり元に戻したりできます。テキスト、リッチテキスト、Webページ、Markdownとして書き出せます。横向きやタブレットでは、ソースと結果が並びます。", "録音は、Webページの中やMarkdownファイルの横に音声として、またはどの種類のファイルにも文字起こしとして付けられます。", "アイコンの大きさは3種類です。アイコンの横を右クリックして選ぶか、次のキーを使います："],
    tr: ["Telefon, HTML notlarını göründükleri gibi gösterir ve bir notu Markdown'a ve geri dönüştürür. Notu metin, Rich Text, web sayfası veya Markdown olarak dışa aktarır. Yatay tutulduğunda veya tablette kaynağı sonucun yanında gösterir.", "Kayıt da birlikte gider: web sayfasında ve Markdown dosyasının yanında ses olarak ya da her tür dosyada yazıya dökülmüş hâliyle.", "Simgelerin üç boyutu vardır. Yanlarına sağ tıklayıp birini seçin veya şu tuşlara basın:"],
    zh: ["手機會依實際外觀顯示 HTML 筆記，並可將筆記轉換成 Markdown 或轉換回來，還能匯出成文字、RTF、網頁或 Markdown。橫放或使用平板時，原始碼會顯示在結果旁邊。", "錄音會一起匯出：在網頁中和 Markdown 檔案旁是聲音，或在任何類型的檔案中是轉錄文字。", "圖示有三種大小。在圖示旁按右鍵選擇，或按"],
    "zh-cn": ["手机会按实际外观显示 HTML 笔记，并可将笔记转换为 Markdown 或转换回来，还能导出为文本、RTF、网页或 Markdown。横放或使用平板时，源代码会显示在结果旁边。", "录音会一起导出：在网页中和 Markdown 文件旁是声音，或在任何类型的文件中是转写文字。", "图标有三种大小。在图标旁右键单击进行选择，或按"],
    bn: ["ফোন HTML নোট যেমন দেখতে তেমনই দেখায়, আর একটি নোটকে Markdown-এ এবং আবার আগের রূপে রূপান্তর করে। টেক্সট, রিচ টেক্সট, ওয়েব পেজ বা Markdown হিসেবে রপ্তানি করে। আড়াআড়ি ধরলে বা ট্যাবলেটে ফলাফলের পাশে সোর্স দেখায়।", "রেকর্ডিংও সঙ্গে যায়: ওয়েব পেজে ও Markdown ফাইলের পাশে শব্দ হিসেবে, অথবা যেকোনো ধরনের ফাইলে প্রতিলিপি হিসেবে।", "আইকনগুলোর তিনটি আকার আছে। পাশে ডান-ক্লিক করে একটি বেছে নিন, অথবা চাপুন"],
    ru: ["Телефон показывает заметки HTML так, как они выглядят, и преобразует заметку в Markdown и обратно. Он экспортирует её как текст, Rich Text, веб-страницу или Markdown. В горизонтальном положении или на планшете исходный текст виден рядом с результатом.", "Запись тоже экспортируется: как звук на веб-странице и рядом с файлом Markdown или как расшифровка в файле любого типа.", "Значки бывают трёх размеров. Выберите размер, щёлкнув рядом с ними правой кнопкой, или нажмите"],
    kk: ["Телефон HTML жазбаларын көрінетін қалпында көрсетеді және жазбаны Markdown пішіміне әрі кері түрлендіреді. Оны мәтін, Rich Text, веб-бет немесе Markdown ретінде экспорттайды. Көлденең ұстағанда немесе планшетте бастапқы мәтін нәтиженің жанында тұрады.", "Аудиожазба да бірге кетеді: веб-бетте және Markdown файлының жанында дыбыс ретінде немесе кез келген файл түрінде мәтін ретінде.", "Белгішелердің үш өлшемі бар. Жанынан тінтуірдің оң жағымен басып таңдаңыз немесе мынаны басыңыз:"],
    vi: ["Điện thoại hiển thị ghi chú HTML đúng như hình thức của nó, chuyển ghi chú sang Markdown và ngược lại. Ghi chú có thể xuất thành văn bản, Rich Text, trang web hoặc Markdown. Khi xoay ngang hoặc trên máy tính bảng, mã nguồn nằm cạnh kết quả.", "Bản ghi âm cũng đi kèm: là âm thanh trong trang web và bên cạnh tệp Markdown, hoặc là phần chép lời trong mọi loại tệp.", "Biểu tượng có ba cỡ. Nhấp chuột phải bên cạnh để chọn, hoặc nhấn"],
    uk: ["Телефон показує нотатки HTML так, як вони виглядають, і перетворює нотатку на Markdown і назад. Він експортує її як текст, Rich Text, вебсторінку або Markdown. У горизонтальному положенні або на планшеті вихідний текст видно поруч із результатом.", "Запис теж експортується: як звук на вебсторінці та поруч із файлом Markdown або як розшифровка у файлі будь-якого типу.", "Значки мають три розміри. Виберіть розмір, клацнувши поруч правою кнопкою, або натисніть"],
    nb: ["Telefonen viser HTML-notater slik de ser ut, og konverterer et notat til Markdown og tilbake. Den eksporterer det som tekst, Rich Text, nettside eller Markdown. På tvers eller på et nettbrett vises kilden ved siden av resultatet.", "Et opptak blir med som lyd i en nettside og ved siden av en Markdown-fil, eller som transkripsjon i alle slags filer.", "Ikonene finnes i tre størrelser. Høyreklikk ved siden av dem for å velge, eller trykk"],
    pt: ["O celular mostra as notas HTML como elas aparecem e converte uma nota para Markdown e de volta. Ele a exporta como texto, Rich Text, página da web ou Markdown. Na horizontal ou em um tablet, o código-fonte aparece ao lado do resultado.", "Uma gravação vai junto como som em uma página da web e ao lado de um arquivo Markdown, ou como transcrição em qualquer tipo de arquivo.", "Os ícones têm três tamanhos. Clique com o botão direito ao lado deles para escolher um ou pressione"],
    sv: ["Telefonen visar HTML-anteckningar som de ser ut och konverterar en anteckning till Markdown och tillbaka. Den exporterar den som text, Rich Text, webbsida eller Markdown. På tvären eller på en surfplatta visas källan bredvid resultatet.", "En inspelning följer med som ljud på en webbsida och bredvid en Markdown-fil, eller som transkription i alla slags filer.", "Ikonerna finns i tre storlekar. Högerklicka bredvid dem för att välja, eller tryck på"],
    ko: ["휴대폰에서도 HTML 메모를 보이는 모습 그대로 표시하고, 메모를 Markdown으로 변환하거나 되돌립니다. 텍스트, 서식 있는 텍스트, 웹 페이지, Markdown으로 내보낼 수 있습니다. 가로로 들거나 태블릿에서는 원본이 결과 옆에 표시됩니다.", "녹음도 함께 내보냅니다. 웹 페이지 안과 Markdown 파일 옆에는 소리로, 모든 종류의 파일에는 글로 옮긴 내용으로 넣을 수 있습니다.", "아이콘 크기는 세 가지입니다. 아이콘 옆을 마우스 오른쪽 단추로 클릭해 고르거나 다음 키를 누르세요:"],
    ar: ["يعرض الهاتف ملاحظات HTML بالشكل الذي تبدو عليه، ويحوّل الملاحظة إلى Markdown والعكس. ويصدّرها كنص أو نص منسّق أو صفحة ويب أو Markdown. وعند إمساكه أفقيًا أو على جهاز لوحي يظهر المصدر بجانب النتيجة.", "يُرفق التسجيل كصوت داخل صفحة الويب وبجانب ملف Markdown، أو كنص مفرّغ في أي نوع من الملفات.", "للأيقونات ثلاثة أحجام. انقر بجانبها بالزر الأيمن لاختيار أحدها، أو اضغط"],
    he: ["הטלפון מציג פתקי HTML כפי שהם נראים, וממיר פתק ל-Markdown ובחזרה. הוא מייצא אותו כטקסט, טקסט עשיר, דף אינטרנט או Markdown. כשמחזיקים אותו לרוחב, או בטאבלט, המקור מוצג לצד התוצאה.", "ההקלטה מצטרפת כצליל בתוך דף אינטרנט ולצד קובץ Markdown, או כתמלול בכל סוג קובץ.", "לסמלים יש שלושה גדלים. לחצו לידם לחיצה ימנית כדי לבחור, או הקישו"],
    fa: ["گوشی یادداشت‌های HTML را همان‌طور که دیده می‌شوند نشان می‌دهد و یادداشت را به Markdown و برعکس تبدیل می‌کند. آن را به‌صورت متن، متن غنی، صفحهٔ وب یا Markdown صادر می‌کند. در حالت افقی یا روی تبلت، متن منبع کنار نتیجه دیده می‌شود.", "ضبط هم همراه آن می‌رود: به‌صورت صدا در صفحهٔ وب و کنار فایل Markdown، یا به‌صورت متن پیاده‌شده در هر نوع فایل.", "نمادها سه اندازه دارند. برای انتخاب، کنار آن‌ها راست‌کلیک کنید یا این کلیدها را بزنید:"],
    ur: ["فون HTML نوٹ ویسے ہی دکھاتا ہے جیسے وہ نظر آتے ہیں، اور نوٹ کو Markdown میں اور واپس تبدیل کرتا ہے۔ اسے متن، رچ ٹیکسٹ، ویب صفحے یا Markdown کے طور پر برآمد کرتا ہے۔ آڑا پکڑنے پر یا ٹیبلٹ پر سورس نتیجے کے ساتھ نظر آتا ہے۔", "ریکارڈنگ بھی ساتھ جاتی ہے: ویب صفحے میں اور Markdown فائل کے ساتھ آواز کے طور پر، یا ہر قسم کی فائل میں ٹرانسکرپشن کے طور پر۔", "آئیکنز کے تین سائز ہیں۔ انتخاب کے لیے ان کے پاس دائیں کلک کریں، یا دبائیں"],
    hi: ["फ़ोन HTML नोट को वैसा ही दिखाता है जैसा वह दिखता है, और नोट को Markdown में और वापस बदलता है। उसे टेक्स्ट, रिच टेक्स्ट, वेब पेज या Markdown के रूप में एक्सपोर्ट करता है। आड़ा पकड़ने पर या टैबलेट पर सोर्स नतीजे के बगल में दिखता है।", "रिकॉर्डिंग भी साथ जाती है: वेब पेज में और Markdown फ़ाइल के साथ आवाज़ के रूप में, या किसी भी तरह की फ़ाइल में लिखित रूप में।", "आइकन के तीन आकार हैं। चुनने के लिए उनके बगल में राइट-क्लिक करें, या दबाएँ"],
    id: ["Ponsel menampilkan catatan HTML sebagaimana wujudnya, serta mengonversi catatan ke Markdown dan sebaliknya. Catatan bisa diekspor sebagai teks, Rich Text, halaman web, atau Markdown. Saat dimiringkan atau di tablet, sumbernya tampil di samping hasilnya.", "Rekaman ikut serta sebagai suara di halaman web dan di samping file Markdown, atau sebagai transkripsi di semua jenis file.", "Ikon tersedia dalam tiga ukuran. Klik kanan di sampingnya untuk memilih, atau tekan"],
    nl: ["De telefoon toont HTML-notities zoals ze eruitzien en zet een notitie om naar Markdown en terug. Hij exporteert die als tekst, Rich Text, webpagina of Markdown. Op zijn kant of op een tablet staat de bron naast het resultaat.", "Een opname gaat mee als geluid in een webpagina en naast een Markdown-bestand, of als uitgeschreven tekst in elk soort bestand.", "De pictogrammen zijn er in drie maten. Klik er met rechts naast om te kiezen, of druk op"],
    th: ["โทรศัพท์แสดงโน้ต HTML ตามรูปลักษณ์จริง และแปลงโน้ตเป็น Markdown และแปลงกลับได้ ส่งออกเป็นข้อความ Rich Text หน้าเว็บ หรือ Markdown ได้ เมื่อถือแนวนอนหรือใช้แท็บเล็ต จะเห็นซอร์สอยู่ข้างผลลัพธ์", "เสียงบันทึกจะไปด้วย เป็นเสียงในหน้าเว็บและข้างไฟล์ Markdown หรือเป็นข้อความถอดเสียงในไฟล์ทุกชนิด", "ไอคอนมีสามขนาด คลิกขวาข้างไอคอนเพื่อเลือก หรือกด"]
  };
  Object.keys(added).forEach(function (locale) {
    if (!I18N[locale]) return;
    var stop = /^(ja|zh|zh-cn)$/.test(locale) ? "。" : /^(hi|bn)$/.test(locale) ? "।" : locale === "ur" ? "۔" : locale === "th" ? "" : ".";
    I18N[locale].n210_phone = added[locale][0];
    I18N[locale].n210_sound = added[locale][1];
    I18N[locale].n210_sizes = added[locale][2] + " <code>Alt+Shift+Plus</code>, <code>Alt+Shift+Minus</code>, <code>Alt+Shift+0</code>" + stop;
  });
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
  // The theme and language menus have new keys.
  Object.keys(I18N).forEach(function (locale) {
    var texts = I18N[locale];
    if (texts.hp_71) texts.hp_71 = texts.hp_71.split("Ctrl+Shift+A").join("Alt+Shift+K / J");
    ["hp_72", "hp_77", "hp_78"].forEach(function (key) { if (texts[key]) texts[key] = texts[key].split("Ctrl+Shift+A").join("Alt+Shift+K"); });
  });
}());
