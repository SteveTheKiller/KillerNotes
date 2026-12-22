// KillerMCP 2.0 on the MCP page, in every language. The English text is in mcp.html.
// Load after the other kn-i18n files and before kn.js.
(function () {
  var keys = ["mcp_linux", "kn_tool_7_t", "kn_tool_7_b", "kn_tool_8_t", "kn_tool_8_b", "kn_limit_1"];
  var texts = {
  "es": [
      "KillerMCP también funciona en Linux de 64 bits, donde sus herramientas de KillerNotes funcionan con KillerNotes 2.0 o posterior. <a href=\"https://killertools.net/mcp\">Descargas e instalación para Linux</a>",
      "Plantillas y recuperación",
      "Crear notas a partir de plantillas, abrir la nota de hoy, fijar notas y restaurar notas o versiones guardadas.",
      "Convertir, importar y respaldar",
      "Convertir una nota entre Markdown y texto enriquecido, moverla a la papelera, importar una carpeta de notas, exportar todas las notas o guardar una copia de seguridad del vault.",
      "Se necesita KillerNotes 1.3.1 o posterior. Algunas herramientas aparecen solo cuando el KillerNotes instalado las admite."
  ],
  "fr": [
      "KillerMCP fonctionne aussi sous Linux 64 bits, où ses outils KillerNotes fonctionnent avec KillerNotes 2.0 ou plus récent. <a href=\"https://killertools.net/mcp\">Téléchargements et installation pour Linux</a>",
      "Modèles et récupération",
      "Créer des notes à partir de modèles, ouvrir la note du jour, épingler des notes, et restaurer des notes ou des versions enregistrées.",
      "Convertir, importer et sauvegarder",
      "Convertir une note entre Markdown et texte enrichi, la déplacer dans la corbeille, importer un dossier de notes, exporter toutes les notes ou enregistrer une sauvegarde du vault.",
      "KillerNotes 1.3.1 ou plus récent est nécessaire. Certains outils n'apparaissent que si le KillerNotes installé les prend en charge."
  ],
  "de": [
      "KillerMCP läuft auch unter 64-Bit-Linux. Die KillerNotes-Tools funktionieren dort mit KillerNotes 2.0 oder neuer. <a href=\"https://killertools.net/mcp\">Linux-Downloads und Einrichtung</a>",
      "Vorlagen und Wiederherstellung",
      "Notizen aus Vorlagen erstellen, die heutige Notiz öffnen, Notizen anheften sowie Notizen oder gespeicherte Versionen wiederherstellen.",
      "Konvertieren, importieren und sichern",
      "Eine Notiz zwischen Markdown und Rich Text umwandeln, in den Papierkorb verschieben, einen Ordner mit Notizen importieren, alle Notizen exportieren oder eine Vault-Sicherung speichern.",
      "KillerNotes 1.3.1 oder neuer ist erforderlich. Manche Tools erscheinen nur, wenn das installierte KillerNotes sie unterstützt."
  ],
  "it": [
      "KillerMCP funziona anche su Linux a 64 bit, dove i suoi strumenti di KillerNotes funzionano con KillerNotes 2.0 o successivo. <a href=\"https://killertools.net/mcp\">Download e configurazione per Linux</a>",
      "Modelli e recupero",
      "Creare note da modelli, aprire la nota di oggi, fissare note e ripristinare note o versioni salvate.",
      "Convertire, importare ed eseguire il backup",
      "Convertire una nota tra Markdown e testo formattato, spostarla nel cestino, importare una cartella di note, esportare tutte le note o salvare un backup del vault.",
      "È richiesto KillerNotes 1.3.1 o successivo. Alcuni strumenti compaiono solo se il KillerNotes installato li supporta."
  ],
  "pt": [
      "O KillerMCP também funciona no Linux de 64 bits, onde as ferramentas do KillerNotes funcionam com o KillerNotes 2.0 ou mais recente. <a href=\"https://killertools.net/mcp\">Downloads e configuração para Linux</a>",
      "Modelos e recuperação",
      "Criar notas a partir de modelos, abrir a nota de hoje, fixar notas e restaurar notas ou versões salvas.",
      "Converter, importar e fazer backup",
      "Converter uma nota entre Markdown e texto formatado, movê-la para a lixeira, importar uma pasta de notas, exportar todas as notas ou salvar um backup do cofre.",
      "O KillerNotes 1.3.1 ou mais recente é necessário. Algumas ferramentas só aparecem quando o KillerNotes instalado é compatível com elas."
  ],
  "ru": [
      "KillerMCP работает и в 64-разрядном Linux, где его инструменты KillerNotes работают с KillerNotes 2.0 или новее. <a href=\"https://killertools.net/mcp\">Загрузки и настройка для Linux</a>",
      "Шаблоны и восстановление",
      "Создавайте заметки из шаблонов, открывайте заметку на сегодня, закрепляйте заметки и восстанавливайте заметки или сохранённые версии.",
      "Преобразование, импорт и резервное копирование",
      "Преобразуйте заметку между Markdown и форматированным текстом, переносите её в корзину, импортируйте папку с заметками, экспортируйте все заметки или сохраняйте резервную копию хранилища.",
      "Требуется KillerNotes 1.3.1 или новее. Некоторые инструменты появляются, только если установленный KillerNotes их поддерживает."
  ],
  "pl": [
      "KillerMCP działa też w 64-bitowym systemie Linux, gdzie jego narzędzia KillerNotes działają z KillerNotes 2.0 lub nowszym. <a href=\"https://killertools.net/mcp\">Pobieranie i konfiguracja dla systemu Linux</a>",
      "Szablony i odzyskiwanie",
      "Twórz notatki z szablonów, otwieraj dzisiejszą notatkę, przypinaj notatki oraz przywracaj notatki lub zapisane wersje.",
      "Konwersja, import i kopia zapasowa",
      "Konwertuj notatkę między Markdown a tekstem sformatowanym, przenoś ją do kosza, importuj folder z notatkami, eksportuj wszystkie notatki lub zapisuj kopię zapasową magazynu.",
      "Wymagany jest KillerNotes 1.3.1 lub nowszy. Niektóre narzędzia pojawiają się tylko wtedy, gdy zainstalowany KillerNotes je obsługuje."
  ],
  "cs": [
      "KillerMCP běží také na 64bitovém Linuxu, kde jeho nástroje KillerNotes fungují s KillerNotes 2.0 nebo novějším. <a href=\"https://killertools.net/mcp\">Stažení a nastavení pro Linux</a>",
      "Šablony a obnova",
      "Vytváření poznámek ze šablon, otevření dnešní poznámky, připínání poznámek a obnovení poznámek nebo uložených verzí.",
      "Převod, import a záloha",
      "Převod poznámky mezi Markdownem a formátovaným textem, přesun do koše, import složky s poznámkami, export všech poznámek nebo uložení zálohy vaultu.",
      "Je nutný KillerNotes 1.3.1 nebo novější. Některé nástroje se zobrazí jen tehdy, když je nainstalovaný KillerNotes podporuje."
  ],
  "tr": [
      "KillerMCP 64 bit Linux'ta da çalışır. KillerNotes araçları orada KillerNotes 2.0 veya daha yenisiyle çalışır. <a href=\"https://killertools.net/mcp\">Linux indirmeleri ve kurulum</a>",
      "Şablonlar ve geri alma",
      "Şablonlardan not oluşturun, bugünün notunu açın, notları sabitleyin ve notları ya da kayıtlı sürümleri geri yükleyin.",
      "Dönüştürme, içe aktarma ve yedekleme",
      "Bir notu Markdown ile zengin metin arasında dönüştürün, çöp kutusuna taşıyın, bir not klasörünü içe aktarın, tüm notları dışa aktarın ya da vault yedeği kaydedin.",
      "KillerNotes 1.3.1 veya daha yenisi gerekir. Bazı araçlar yalnızca yüklü KillerNotes bunları destekliyorsa görünür."
  ],
  "uk": [
      "KillerMCP працює і в 64-бітному Linux, де його інструменти KillerNotes працюють із KillerNotes 2.0 або новішим. <a href=\"https://killertools.net/mcp\">Завантаження та налаштування для Linux</a>",
      "Шаблони й відновлення",
      "Створюйте нотатки із шаблонів, відкривайте сьогоднішню нотатку, закріплюйте нотатки та відновлюйте нотатки або збережені версії.",
      "Перетворення, імпорт і резервне копіювання",
      "Перетворюйте нотатку між Markdown і форматованим текстом, переміщуйте її в кошик, імпортуйте теку з нотатками, експортуйте всі нотатки або зберігайте резервну копію сховища.",
      "Потрібен KillerNotes 1.3.1 або новіший. Деякі інструменти з'являються, лише якщо встановлений KillerNotes їх підтримує."
  ],
  "sv": [
      "KillerMCP fungerar också på 64-bitars Linux, där KillerNotes-verktygen fungerar med KillerNotes 2.0 eller senare. <a href=\"https://killertools.net/mcp\">Linux-nedladdningar och installation</a>",
      "Mallar och återställning",
      "Skapa anteckningar från mallar, öppna dagens anteckning, fäst anteckningar och återställ anteckningar eller sparade versioner.",
      "Konvertera, importera och säkerhetskopiera",
      "Konvertera en anteckning mellan Markdown och rik text, flytta den till papperskorgen, importera en mapp med anteckningar, exportera alla anteckningar eller spara en säkerhetskopia av valvet.",
      "KillerNotes 1.3.1 eller senare krävs. Vissa verktyg visas bara när den installerade KillerNotes stöder dem."
  ],
  "nb": [
      "KillerMCP kjører også på 64-bit Linux, der KillerNotes-verktøyene fungerer med KillerNotes 2.0 eller nyere. <a href=\"https://killertools.net/mcp\">Linux-nedlastinger og oppsett</a>",
      "Maler og gjenoppretting",
      "Opprett notater fra maler, åpne dagens notat, fest notater og gjenopprett notater eller lagrede versjoner.",
      "Konverter, importer og ta sikkerhetskopi",
      "Konverter et notat mellom Markdown og rik tekst, flytt det til papirkurven, importer en mappe med notater, eksporter alle notater eller lagre en sikkerhetskopi av hvelvet.",
      "KillerNotes 1.3.1 eller nyere kreves. Noen verktøy vises bare når den installerte KillerNotes støtter dem."
  ],
  "hu": [
      "A KillerMCP 64 bites Linuxon is fut, ahol a KillerNotes-eszközei a KillerNotes 2.0 vagy újabb verziójával működnek. <a href=\"https://killertools.net/mcp\">Linux-letöltések és beállítás</a>",
      "Sablonok és helyreállítás",
      "Jegyzetek létrehozása sablonokból, a mai jegyzet megnyitása, jegyzetek kitűzése, valamint jegyzetek vagy mentett verziók visszaállítása.",
      "Átalakítás, importálás és biztonsági mentés",
      "Jegyzet átalakítása Markdown és formázott szöveg között, áthelyezése a kukába, jegyzetmappa importálása, az összes jegyzet exportálása vagy a tároló biztonsági másolatának mentése.",
      "KillerNotes 1.3.1 vagy újabb szükséges. Egyes eszközök csak akkor jelennek meg, ha a telepített KillerNotes támogatja őket."
  ],
  "ja": [
      "KillerMCP は 64 ビット Linux でも動作します。Linux で KillerNotes のツールを使うには、KillerNotes 2.0 以降が必要です。<a href=\"https://killertools.net/mcp\">Linux のダウンロードとセットアップ</a>",
      "テンプレートと復元",
      "テンプレートからノートを作成し、今日のノートを開き、ノートを固定し、ノートや保存済みのバージョンを復元します。",
      "変換、取り込み、バックアップ",
      "ノートを Markdown とリッチテキストの間で変換し、ゴミ箱に移動し、ノートのフォルダーを取り込み、すべてのノートをエクスポートし、Vault のバックアップを保存します。",
      "KillerNotes 1.3.1 以降が必要です。一部のツールは、インストールされている KillerNotes が対応している場合にのみ表示されます。"
  ],
  "ko": [
      "KillerMCP는 64비트 Linux에서도 실행됩니다. Linux에서 KillerNotes 도구를 쓰려면 KillerNotes 2.0 이상이 필요합니다. <a href=\"https://killertools.net/mcp\">Linux 다운로드 및 설정</a>",
      "템플릿과 복구",
      "템플릿으로 메모를 만들고, 오늘의 메모를 열고, 메모를 고정하고, 메모나 저장된 버전을 복원합니다.",
      "변환, 가져오기, 백업",
      "메모를 Markdown과 서식 있는 텍스트 사이에서 변환하고, 휴지통으로 옮기고, 메모 폴더를 가져오고, 모든 메모를 내보내고, 볼트 백업을 저장합니다.",
      "KillerNotes 1.3.1 이상이 필요합니다. 일부 도구는 설치된 KillerNotes가 지원할 때만 나타납니다."
  ],
  "vi": [
      "KillerMCP cũng chạy trên Linux 64 bit, nơi các công cụ KillerNotes hoạt động với KillerNotes 2.0 trở lên. <a href=\"https://killertools.net/mcp\">Tải xuống và cài đặt cho Linux</a>",
      "Mẫu và khôi phục",
      "Tạo ghi chú từ mẫu, mở ghi chú hôm nay, ghim ghi chú, và khôi phục ghi chú hoặc các phiên bản đã lưu.",
      "Chuyển đổi, nhập và sao lưu",
      "Chuyển một ghi chú giữa Markdown và văn bản có định dạng, chuyển nó vào thùng rác, nhập một thư mục ghi chú, xuất mọi ghi chú hoặc lưu bản sao lưu kho.",
      "Cần KillerNotes 1.3.1 trở lên. Một số công cụ chỉ xuất hiện khi KillerNotes đã cài hỗ trợ chúng."
  ],
  "id": [
      "KillerMCP juga berjalan di Linux 64-bit. Di sana, alat KillerNotes-nya berfungsi dengan KillerNotes 2.0 atau lebih baru. <a href=\"https://killertools.net/mcp\">Unduhan dan penyiapan Linux</a>",
      "Templat dan pemulihan",
      "Buat catatan dari templat, buka catatan hari ini, sematkan catatan, serta pulihkan catatan atau versi tersimpan.",
      "Konversi, impor, dan cadangkan",
      "Konversi catatan antara Markdown dan teks kaya, pindahkan ke tempat sampah, impor folder catatan, ekspor semua catatan, atau simpan cadangan vault.",
      "KillerNotes 1.3.1 atau lebih baru diperlukan. Beberapa alat hanya muncul jika KillerNotes yang terpasang mendukungnya."
  ],
  "bn": [
      "KillerMCP 64-বিট Linux-এও চলে। সেখানে এর KillerNotes টুলগুলো KillerNotes 2.0 বা নতুনতর সংস্করণের সঙ্গে কাজ করে। <a href=\"https://killertools.net/mcp\">Linux ডাউনলোড ও সেটআপ</a>",
      "টেমপ্লেট ও পুনরুদ্ধার",
      "টেমপ্লেট থেকে নোট তৈরি করুন, আজকের নোট খুলুন, নোট পিন করুন এবং নোট বা সংরক্ষিত সংস্করণ পুনরুদ্ধার করুন।",
      "রূপান্তর, ইমপোর্ট ও ব্যাকআপ",
      "Markdown ও রিচ টেক্সটের মধ্যে নোট রূপান্তর করুন, ট্র্যাশে সরান, নোটের একটি ফোল্ডার ইমপোর্ট করুন, সব নোট এক্সপোর্ট করুন বা ভল্টের ব্যাকআপ সংরক্ষণ করুন।",
      "KillerNotes 1.3.1 বা নতুনতর সংস্করণ দরকার। কিছু টুল কেবল তখনই দেখা যায় যখন ইনস্টল করা KillerNotes সেগুলো সমর্থন করে।"
  ],
  "kk": [
      "KillerMCP 64 биттік Linux жүйесінде де жұмыс істейді. Онда KillerNotes құралдарына KillerNotes 2.0 немесе жаңасы қажет. <a href=\"https://killertools.net/mcp\">Linux үшін жүктеп алу және орнату</a>",
      "Үлгілер және қалпына келтіру",
      "Үлгілерден жазба жасау, бүгінгі жазбаны ашу, жазбаларды бекіту және жазбаларды немесе сақталған нұсқаларды қалпына келтіру.",
      "Түрлендіру, импорттау және сақтық көшірме",
      "Жазбаны Markdown мен пішімделген мәтін арасында түрлендіру, себетке жылжыту, жазбалар қалтасын импорттау, барлық жазбаны экспорттау немесе қойманың сақтық көшірмесін сақтау.",
      "KillerNotes 1.3.1 немесе жаңасы қажет. Кейбір құралдар орнатылған KillerNotes оларды қолдағанда ғана көрінеді."
  ],
  "sl": [
      "KillerMCP deluje tudi v 64-bitnem sistemu Linux, kjer njegova orodja KillerNotes delujejo s KillerNotes 2.0 ali novejšim. <a href=\"https://killertools.net/mcp\">Prenosi in namestitev za Linux</a>",
      "Predloge in obnovitev",
      "Ustvarjajte zapiske iz predlog, odprite današnji zapisek, pripnite zapiske ter obnovite zapiske ali shranjene različice.",
      "Pretvorba, uvoz in varnostna kopija",
      "Pretvorite zapisek med Markdown in obogatenim besedilom, ga premaknite v koš, uvozite mapo zapiskov, izvozite vse zapiske ali shranite varnostno kopijo beležnice.",
      "Potreben je KillerNotes 1.3.1 ali novejši. Nekatera orodja se pojavijo le, če nameščeni KillerNotes zanje nudi podporo."
  ],
  "hi": [
      "KillerMCP 64-बिट Linux पर भी चलता है। वहाँ इसके KillerNotes टूल KillerNotes 2.0 या नए संस्करण के साथ काम करते हैं। <a href=\"https://killertools.net/mcp\">Linux डाउनलोड और सेटअप</a>",
      "टेम्पलेट और रिकवरी",
      "टेम्पलेट से नोट बनाएँ, आज का नोट खोलें, नोट पिन करें, और नोट या सहेजे गए संस्करण बहाल करें।",
      "बदलें, आयात करें और बैकअप लें",
      "किसी नोट को Markdown और रिच टेक्स्ट के बीच बदलें, उसे ट्रैश में भेजें, नोट का कोई फ़ोल्डर आयात करें, सभी नोट निर्यात करें, या वॉल्ट का बैकअप सहेजें।",
      "KillerNotes 1.3.1 या नया चाहिए। कुछ टूल तभी दिखते हैं जब इंस्टॉल किया गया KillerNotes उन्हें सपोर्ट करता है।"
  ],
  "zh-cn": [
      "KillerMCP 也能在 64 位 Linux 上运行。在 Linux 上，它的 KillerNotes 工具需要 KillerNotes 2.0 或更高版本。<a href=\"https://killertools.net/mcp\">Linux 下载与设置</a>",
      "模板与恢复",
      "用模板创建笔记，打开今天的笔记，固定笔记，并恢复笔记或已保存的版本。",
      "转换、导入与备份",
      "在 Markdown 与富文本之间转换笔记，将笔记移到回收站，导入笔记文件夹，导出所有笔记，或保存保管库备份。",
      "需要 KillerNotes 1.3.1 或更高版本。只有已安装的 KillerNotes 支持某些工具时，这些工具才会出现。"
  ],
  "zh": [
      "KillerMCP 也能在 64 位元 Linux 上執行。在 Linux 上，它的 KillerNotes 工具需要 KillerNotes 2.0 或更高版本。<a href=\"https://killertools.net/mcp\">Linux 下載與設定</a>",
      "範本與還原",
      "用範本建立筆記，開啟今天的筆記，釘選筆記，並還原筆記或已儲存的版本。",
      "轉換、匯入與備份",
      "在 Markdown 與富文字之間轉換筆記，將筆記移到資源回收筒，匯入筆記資料夾，匯出所有筆記，或儲存保管庫備份。",
      "需要 KillerNotes 1.3.1 或更高版本。只有已安裝的 KillerNotes 支援某些工具時，這些工具才會出現。"
  ],
  "ar": [
      "يعمل KillerMCP أيضًا على Linux 64 بت، وتعمل أدوات KillerNotes فيه هناك مع KillerNotes 2.0 أو أحدث. <a href=\"https://killertools.net/mcp\">تنزيلات Linux وإعداده</a>",
      "القوالب والاستعادة",
      "أنشئ ملاحظات من القوالب، وافتح ملاحظة اليوم، وثبّت الملاحظات، واستعد الملاحظات أو النسخ المحفوظة.",
      "التحويل والاستيراد والنسخ الاحتياطي",
      "حوّل ملاحظة بين Markdown والنص المنسّق، وانقلها إلى سلة المحذوفات، واستورد مجلدًا من الملاحظات، وصدّر كل الملاحظات، أو احفظ نسخة احتياطية من المخزن.",
      "يتطلب KillerNotes 1.3.1 أو أحدث. تظهر بعض الأدوات فقط عندما يدعمها KillerNotes المثبّت."
  ],
  "he": [
      "KillerMCP פועל גם ב-Linux של 64 סיביות, ושם כלי KillerNotes שלו פועלים עם KillerNotes 2.0 ואילך. <a href=\"https://killertools.net/mcp\">הורדות והגדרה ל-Linux</a>",
      "תבניות ושחזור",
      "יוצרים הערות מתבניות, פותחים את הערת היום, מצמידים הערות ומשחזרים הערות או גרסאות שמורות.",
      "המרה, ייבוא וגיבוי",
      "ממירים הערה בין Markdown לטקסט עשיר, מעבירים אותה לפח, מייבאים תיקייה של הערות, מייצאים את כל ההערות או שומרים גיבוי של הכספת.",
      "נדרש KillerNotes 1.3.1 ואילך. חלק מהכלים מופיעים רק כש-KillerNotes המותקן תומך בהם."
  ],
  "fa": [
      "KillerMCP روی Linux 64 بیتی هم اجرا می‌شود و ابزارهای KillerNotes آن در آنجا با KillerNotes 2.0 یا جدیدتر کار می‌کنند. <a href=\"https://killertools.net/mcp\">دانلودها و راه‌اندازی Linux</a>",
      "الگوها و بازیابی",
      "از الگوها یادداشت بسازید، یادداشت امروز را باز کنید، یادداشت‌ها را سنجاق کنید و یادداشت‌ها یا نسخه‌های ذخیره‌شده را بازیابی کنید.",
      "تبدیل، درون‌ریزی و پشتیبان‌گیری",
      "یک یادداشت را بین Markdown و متن غنی تبدیل کنید، به سطل زباله ببرید، پوشه‌ای از یادداشت‌ها را درون‌ریزی کنید، همه یادداشت‌ها را برون‌بری کنید یا نسخه پشتیبان vault را ذخیره کنید.",
      "KillerNotes 1.3.1 یا جدیدتر لازم است. برخی ابزارها فقط زمانی دیده می‌شوند که KillerNotes نصب‌شده از آن‌ها پشتیبانی کند."
  ],
  "ur": [
      "KillerMCP 64 بٹ Linux پر بھی چلتا ہے۔ وہاں اس کے KillerNotes ٹولز KillerNotes 2.0 یا نئے ورژن کے ساتھ کام کرتے ہیں۔ <a href=\"https://killertools.net/mcp\">Linux ڈاؤن لوڈز اور سیٹ اپ</a>",
      "ٹیمپلیٹس اور بحالی",
      "ٹیمپلیٹس سے نوٹس بنائیں، آج کا نوٹ کھولیں، نوٹس پن کریں، اور نوٹس یا محفوظ شدہ ورژن بحال کریں۔",
      "تبدیل کریں، درآمد کریں اور بیک اپ لیں",
      "کسی نوٹ کو Markdown اور رچ ٹیکسٹ کے درمیان تبدیل کریں، اسے ٹریش میں بھیجیں، نوٹس کا کوئی فولڈر درآمد کریں، تمام نوٹس برآمد کریں، یا والٹ کا بیک اپ محفوظ کریں۔",
      "KillerNotes 1.3.1 یا نیا درکار ہے۔ کچھ ٹولز صرف اسی وقت نظر آتے ہیں جب انسٹال شدہ KillerNotes انہیں سپورٹ کرتا ہو۔"
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
  });
  // Example requests on the "What it can do" tab.
  var askKeys = ["kn_ask_links", "kn_ask_today", "kn_ask_backup", "kn_ask_scan"];
  var asks = {
    "es": ["killer muestra qué notas enlazan con la nota 42", "killer abre la nota de hoy", "killer haz una copia de seguridad de mis notas", "killer escanea mi red y guarda el informe como nota"],
    "fr": ["killer montre quelles notes pointent vers la note 42", "killer ouvre la note du jour", "killer sauvegarde mes notes", "killer analyse mon réseau et enregistre le rapport dans une note"],
    "de": ["killer zeige, welche Notizen auf Notiz 42 verlinken", "killer öffne die heutige Notiz", "killer sichere meine Notizen", "killer scanne mein Netzwerk und speichere den Bericht als Notiz"],
    "it": ["killer mostra quali note rimandano alla nota 42", "killer apri la nota di oggi", "killer fai il backup delle mie note", "killer scansiona la mia rete e salva il rapporto come nota"],
    "pt": ["killer mostre quais notas têm link para a nota 42", "killer abra a nota de hoje", "killer faça backup das minhas notas", "killer escaneie minha rede e salve o relatório como nota"],
    "ru": ["killer покажи, какие заметки ссылаются на заметку 42", "killer открой заметку на сегодня", "killer сделай резервную копию моих заметок", "killer просканируй мою сеть и сохрани отчёт как заметку"],
    "pl": ["killer pokaż, które notatki prowadzą do notatki 42", "killer otwórz dzisiejszą notatkę", "killer zrób kopię zapasową moich notatek", "killer przeskanuj moją sieć i zapisz raport jako notatkę"],
    "cs": ["killer ukaž, které poznámky odkazují na poznámku 42", "killer otevři dnešní poznámku", "killer zálohuj moje poznámky", "killer proskenuj mou síť a ulož zprávu jako poznámku"],
    "tr": ["killer 42 numaralı nota bağlantı veren notları göster", "killer bugünün notunu aç", "killer notlarımı yedekle", "killer ağımı tara ve raporu not olarak kaydet"],
    "uk": ["killer покажи, які нотатки посилаються на нотатку 42", "killer відкрий сьогоднішню нотатку", "killer зроби резервну копію моїх нотаток", "killer проскануй мою мережу і збережи звіт як нотатку"],
    "sv": ["killer visa vilka anteckningar som länkar till anteckning 42", "killer öppna dagens anteckning", "killer säkerhetskopiera mina anteckningar", "killer skanna mitt nätverk och spara rapporten som en anteckning"],
    "nb": ["killer vis hvilke notater som lenker til notat 42", "killer åpne dagens notat", "killer sikkerhetskopier notatene mine", "killer skann nettverket mitt og lagre rapporten som et notat"],
    "hu": ["killer mutasd, mely jegyzetek hivatkoznak a 42-es jegyzetre", "killer nyisd meg a mai jegyzetet", "killer készíts biztonsági mentést a jegyzeteimről", "killer vizsgáld át a hálózatomat, és mentsd a jelentést jegyzetként"],
    "ja": ["killer ノート 42 にリンクしているノートを表示して", "killer 今日のノートを開いて", "killer ノートをバックアップして", "killer ネットワークをスキャンしてレポートをノートに保存して"],
    "ko": ["killer 메모 42에 링크된 메모를 보여 줘", "killer 오늘의 메모를 열어 줘", "killer 내 메모를 백업해 줘", "killer 내 네트워크를 스캔하고 보고서를 메모로 저장해 줘"],
    "vi": ["killer hiện các ghi chú có liên kết đến ghi chú 42", "killer mở ghi chú hôm nay", "killer sao lưu các ghi chú của tôi", "killer quét mạng của tôi và lưu báo cáo thành ghi chú"],
    "id": ["killer tampilkan catatan yang menaut ke catatan 42", "killer buka catatan hari ini", "killer cadangkan catatan saya", "killer pindai jaringan saya dan simpan laporannya sebagai catatan"],
    "bn": ["killer কোন কোন নোটে নোট 42-এর লিংক আছে দেখাও", "killer আজকের নোট খোলো", "killer আমার নোটগুলোর ব্যাকআপ নাও", "killer আমার নেটওয়ার্ক স্ক্যান করে রিপোর্টটি নোট হিসেবে সংরক্ষণ করো"],
    "kk": ["killer 42-жазбаға сілтейтін жазбаларды көрсет", "killer бүгінгі жазбаны аш", "killer жазбаларымның сақтық көшірмесін жаса", "killer желімді сканерлеп, есепті жазба ретінде сақта"],
    "sl": ["killer pokaži, kateri zapiski vodijo do zapiska 42", "killer odpri današnji zapisek", "killer naredi varnostno kopijo mojih zapiskov", "killer preglej moje omrežje in shrani poročilo kot zapisek"],
    "hi": ["killer दिखाओ कि किन नोट में नोट 42 का लिंक है", "killer आज का नोट खोलो", "killer मेरे नोट का बैकअप लो", "killer मेरा नेटवर्क स्कैन करो और रिपोर्ट को नोट के रूप में सहेजो"],
    "zh-cn": ["killer 显示哪些笔记链接到笔记 42", "killer 打开今天的笔记", "killer 备份我的笔记", "killer 扫描我的网络并把报告保存为笔记"],
    "zh": ["killer 顯示哪些筆記連結到筆記 42", "killer 開啟今天的筆記", "killer 備份我的筆記", "killer 掃描我的網路並把報告儲存為筆記"],
    "ar": ["killer اعرض الملاحظات التي ترتبط بالملاحظة 42", "killer افتح ملاحظة اليوم", "killer انسخ ملاحظاتي احتياطيًا", "killer افحص شبكتي واحفظ التقرير كملاحظة"],
    "he": ["killer הצג אילו הערות מקשרות להערה 42", "killer פתח את ההערה של היום", "killer גבה את ההערות שלי", "killer סרוק את הרשת שלי ושמור את הדוח כהערה"],
    "fa": ["killer یادداشت‌هایی را که به یادداشت 42 پیوند دارند نشان بده", "killer یادداشت امروز را باز کن", "killer از یادداشت‌هایم نسخه پشتیبان بگیر", "killer شبکه‌ام را اسکن کن و گزارش را به صورت یادداشت ذخیره کن"],
    "ur": ["killer وہ نوٹس دکھاؤ جن میں نوٹ 42 کا لنک ہو", "killer آج کا نوٹ کھولو", "killer میرے نوٹس کا بیک اپ لو", "killer میرا نیٹ ورک اسکین کرو اور رپورٹ کو نوٹ کے طور پر محفوظ کرو"]
  };
  Object.keys(asks).forEach(function (locale) {
    if (!I18N[locale]) return;
    askKeys.forEach(function (key, i) { I18N[locale][key] = asks[locale][i]; });
  });
}());
