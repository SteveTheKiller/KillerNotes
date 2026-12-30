"""What a few texts say on Linux where the Windows app names Windows or its Explorer. translate.py puts them into the
language files it writes. A language or a text that is missing here stops the build."""
import glob, os, re

PHONE=('Str_Phone_OldAttachments',)
KEYS=('Str_About_StartWithWindows','Str_About_LockWithWindows','Str_About_IdleLock','Str_Db_BadName','Str_FD_FolderReserved','Str_St_SessionHeld','Str_Whisper_Blurb',
 'Str_TT_Explorer','Str_Ctx_Reveal','Str_TT_CopyFile','Str_Db_Copied')
SAID={
 'ar':('التشغيل عند تسجيل الدخول','قفل الملاحظات عند قفل الشاشة أو دخول الكمبيوتر في السكون','قفل الملاحظات بعد خمول KillerNotes:','يحتوي هذا الاسم على أحرف غير مسموح بها','هذا الاسم محجوز. اختر اسمًا آخر.',
  'تعذر إنهاء الجلسة لأن بعض التعديلات لا تزال بانتظار دفتر ملاحظاتها. افتحه وألغِ القفل لحفظها.',
  'يحوّل KillerNotes الكلام إلى نص باستخدام نموذج كلام. يعمل بالكامل على هذا الجهاز ولا يُرفع شيء. اختر نموذجًا لتنزيله.',
  'فتح مجلد البيانات','إظهار في المجلد','يضع ملف db. في الحافظة كملف - الصقه في مجلد أو رسالة بريد لمشاركته','تم نسخ {0} - الصقه في مجلد أو رسالة بريد'),
 'bn':('লগইন করলে চালু করুন','স্ক্রিন লক হলে বা কম্পিউটার স্লিপে গেলে নোট লক করুন','KillerNotes এতক্ষণ নিষ্ক্রিয় থাকলে নোট লক করুন:','এই নামে এমন অক্ষর আছে যা অনুমোদিত নয়','এই নামটি সংরক্ষিত। অন্য একটি নাম বেছে নিন।',
  'কিছু সম্পাদনা এখনও নিজেদের নোটপ্যাডের অপেক্ষায় আছে, তাই সেশন শেষ করা যায়নি। নোটপ্যাডটি খুলে সংরক্ষণ করতে আনলক করুন।',
  'KillerNotes একটি স্পিচ মডেল দিয়ে কথাকে লেখায় রূপ দেয়। এটি পুরোপুরি এই মেশিনেই চলে, কিছুই আপলোড হয় না। ডাউনলোড করতে একটি বাছুন।',
  'ডেটা ফোল্ডারটি খুলুন','ফোল্ডারে দেখান','.db-টি ফাইল হিসেবে ক্লিপবোর্ডে রাখে - শেয়ার করতে কোনো ফোল্ডার বা ইমেইলে পেস্ট করুন','{0} কপি হয়েছে - কোনো ফোল্ডার বা ইমেইলে পেস্ট করুন'),
 'cs-CZ':('Spouštět po přihlášení','Zamknout poznámky při zamčení obrazovky nebo uspání počítače','Zamknout poznámky po nečinnosti KillerNotes:','Tento název obsahuje nepovolené znaky','Tento název je vyhrazený. Zvolte jiný.',
  'Relaci nešlo ukončit, protože některé úpravy stále čekají na svůj poznámkový blok. Otevřete ho a odemkněte, aby se uložily.',
  'KillerNotes převádí řeč na text pomocí modelu řeči. Běží zcela na tomto počítači a nic se neodesílá. Vyberte si jeden ke stažení.',
  'Otevřít datovou složku','Zobrazit ve složce','Zkopíruje soubor .db do schránky - vložte jej do složky nebo e-mailu a sdílejte','{0} zkopírováno - vložte jej do složky nebo e-mailu'),
 'de-DE':('Beim Anmelden starten','Notizen sperren, wenn der Bildschirm gesperrt wird oder der Computer in den Ruhezustand geht','Notizen sperren, wenn KillerNotes so lange inaktiv ist:','Dieser Name enthält Zeichen, die nicht erlaubt sind','Dieser Name ist reserviert. Wählen Sie einen anderen.',
  'Die Sitzung konnte nicht beendet werden, weil einige Änderungen noch auf ihren Notizblock warten. Öffne ihn und entsperre ihn, um sie zu speichern.',
  'KillerNotes wandelt Sprache mit einem Sprachmodell in Text um. Es läuft vollständig auf diesem Rechner, und nichts wird hochgeladen. Wählen Sie eines zum Herunterladen.',
  'Datenordner öffnen','Im Ordner anzeigen','Legt die .db als Datei in die Zwischenablage - zum Teilen in einen Ordner oder eine E-Mail einfügen','{0} kopiert - in einen Ordner oder eine E-Mail einfügen'),
 'en-US':('Start at login','Lock notes when the screen locks or the computer sleeps','Lock notes after KillerNotes is idle:','That name has characters that are not allowed','That name is reserved. Choose another one.',
  'The session could not end because some edits are still waiting for their notepad. Open it and unlock to save them.',
  'KillerNotes turns speech into text with a speech model. It runs entirely on this machine, and nothing is uploaded. Pick one to download.',
  'Open the data folder','Show in folder','Puts the .db on the clipboard as a file - paste into a folder or an email to share it','{0} copied - paste it into a folder or an email'),
 'es':('Iniciar al iniciar sesión','Bloquear las notas cuando se bloquee la pantalla o se suspenda el equipo','Bloquear las notas tras este tiempo de inactividad en KillerNotes:','Ese nombre tiene caracteres no permitidos','Ese nombre está reservado. Elige otro.',
  'No se pudo finalizar la sesión porque algunos cambios siguen esperando a su bloc. Ábrelo y desbloquéalo para guardarlos.',
  'KillerNotes convierte la voz en texto con un modelo de voz. Se ejecuta por completo en este equipo y no se envía nada. Elija uno para descargarlo.',
  'Abrir la carpeta de datos','Mostrar en la carpeta','Coloca el .db en el portapapeles como archivo - péguelo en una carpeta o un correo para compartirlo','{0} copiado - péguelo en una carpeta o un correo'),
 'fa-IR':('اجرا هنگام ورود به سیستم','قفل کردن یادداشت‌ها وقتی صفحه قفل می‌شود یا رایانه به خواب می‌رود','قفل کردن یادداشت‌ها پس از بیکاری KillerNotes:','این نام نویسه‌هایی دارد که مجاز نیستند','این نام رزرو شده است. نام دیگری انتخاب کنید.',
  'نشست پایان نیافت، چون برخی ویرایش‌ها هنوز منتظر دفترچه یادداشت خود هستند. آن را باز کنید و قفلش را باز کنید تا ذخیره شوند.',
  'KillerNotes با یک مدل گفتار، گفتار را به متن تبدیل می‌کند. این مدل کاملاً روی همین دستگاه اجرا می‌شود و چیزی بارگذاری نمی‌شود. یکی را برای دانلود انتخاب کنید.',
  'باز کردن پوشه داده','نمایش در پوشه','فایل .db را به‌صورت یک فایل در کلیپ‌بورد می‌گذارد - برای اشتراک‌گذاری آن را در یک پوشه یا ایمیل جایگذاری کنید','{0} کپی شد - آن را در یک پوشه یا ایمیل جایگذاری کنید'),
 'fr-FR':("Lancer à l'ouverture de session","Verrouiller les notes quand l'écran se verrouille ou que l'ordinateur se met en veille",'Verrouiller les notes après une inactivité de KillerNotes de :','Ce nom contient des caractères non autorisés','Ce nom est réservé. Choisissez-en un autre.',
  "La session n'a pas pu se fermer, car certaines modifications attendent encore leur bloc-notes. Ouvrez-le et déverrouillez-le pour les enregistrer.",
  "KillerNotes transforme la parole en texte avec un modèle vocal. Il fonctionne entièrement sur cette machine, et rien n'est envoyé en ligne. Choisissez-en un à télécharger.",
  'Ouvrir le dossier de données','Afficher dans le dossier','Place le .db dans le presse-papiers comme fichier - collez-le dans un dossier ou un e-mail pour le partager','{0} copié - collez-le dans un dossier ou un e-mail'),
 'he-IL':('הפעלה בכניסה למערכת','נעילת ההערות כשהמסך ננעל או שהמחשב נכנס למצב שינה','נעילת ההערות לאחר ש-KillerNotes לא פעיל:','בשם הזה יש תווים אסורים','השם הזה שמור. יש לבחור שם אחר.',
  'לא ניתן היה לסיים את ההפעלה כי כמה עריכות עדיין ממתינות לפנקס ההערות שלהן. יש לפתוח אותו ולבטל את הנעילה כדי לשמור אותן.',
  'KillerNotes הופך דיבור לטקסט בעזרת מודל דיבור. הוא פועל כולו במחשב הזה, ושום דבר לא מועלה. יש לבחור מודל להורדה.',
  'פתיחת תיקיית הנתונים','הצגה בתיקייה','מציב את קובץ ה-&#x200E;.db בלוח כקובץ, ואפשר להדביק אותו בתיקייה או בהודעת דוא״ל כדי לשתף אותו','{0} הועתק, ואפשר להדביק אותו בתיקייה או בהודעת דוא״ל'),
 'hi-IN':('लॉगिन पर शुरू करें','स्क्रीन लॉक होने या कंप्यूटर के स्लीप में जाने पर नोट लॉक करें','KillerNotes के इतनी देर निष्क्रिय रहने पर नोट लॉक करें:','उस नाम में ऐसे वर्ण हैं जिनकी अनुमति नहीं है','वह नाम आरक्षित है। कोई दूसरा चुनें।',
  'सत्र समाप्त नहीं हो सका क्योंकि कुछ बदलाव अब भी अपने नोटपैड के इंतज़ार में हैं। उसे खोलकर अनलॉक करें ताकि वे सहेजे जा सकें।',
  'KillerNotes स्पीच मॉडल से बोली को लिखित रूप में बदलता है। यह पूरी तरह इसी मशीन पर चलता है और कुछ भी अपलोड नहीं होता। डाउनलोड करने के लिए एक चुनें।',
  'डेटा फ़ोल्डर खोलें','फ़ोल्डर में दिखाएँ','.db को फ़ाइल के रूप में क्लिपबोर्ड पर रखता है - साझा करने के लिए किसी फ़ोल्डर या ईमेल में पेस्ट करें','{0} कॉपी हुआ - इसे किसी फ़ोल्डर या ईमेल में पेस्ट करें'),
 'hu-HU':('Indítás bejelentkezéskor','Jegyzetek zárolása, amikor a képernyő zárol vagy a számítógép alvó módba lép','Jegyzetek zárolása, ha a KillerNotes ennyi ideig tétlen:','A név nem engedélyezett karaktereket tartalmaz','Ez a név fenntartott. Válasszon másikat.',
  'A munkamenetet nem sikerült befejezni, mert néhány módosítás még a hozzájuk tartozó jegyzetfüzetre vár. Nyissa meg, és oldja fel a mentésükhöz.',
  'A KillerNotes beszédmodellel alakítja szöveggé a beszédet. Teljes egészében ezen a gépen fut, és semmi sem kerül feltöltésre. Válasszon egyet a letöltéshez.',
  'Az adatmappa megnyitása','Megjelenítés a mappában','A .db fájlt a vágólapra teszi - a megosztáshoz illessze be egy mappába vagy e-mailbe','{0} másolva - illessze be egy mappába vagy e-mailbe'),
 'id-ID':('Mulai saat login','Kunci catatan saat layar terkunci atau komputer tidur','Kunci catatan setelah KillerNotes tidak aktif:','Nama itu memuat karakter yang tidak diizinkan','Nama itu dicadangkan. Pilih nama lain.',
  'Sesi tidak dapat diakhiri karena beberapa edit masih menunggu buku catatannya. Buka dan buka kuncinya untuk menyimpannya.',
  'KillerNotes mengubah ucapan menjadi teks dengan model ucapan. Model ini berjalan sepenuhnya di komputer ini, tanpa mengunggah apa pun. Pilih satu untuk diunduh.',
  'Buka folder data','Tampilkan di folder','Menaruh .db di papan klip sebagai file - tempelkan ke folder atau email untuk membagikannya','{0} disalin - tempelkan ke folder atau email'),
 'it-IT':("Avvia all'accesso",'Blocca le note quando lo schermo si blocca o il computer va in sospensione','Blocca le note dopo un periodo di inattività di KillerNotes di:','Questo nome contiene caratteri non consentiti','Questo nome è riservato. Scegline un altro.',
  'Non è stato possibile terminare la sessione perché alcune modifiche sono ancora in attesa del loro blocco note. Aprilo e sbloccalo per salvarle.',
  'KillerNotes trasforma la voce in testo con un modello vocale. Funziona interamente su questa macchina e nulla viene caricato in rete. Scegline uno da scaricare.',
  'Apri la cartella dei dati','Mostra nella cartella','Mette il .db negli appunti come file - incollalo in una cartella o in una e-mail per condividerlo','{0} copiato - incollalo in una cartella o in una e-mail'),
 'ja-JP':('ログイン時に起動する','画面のロック時またはスリープ時にノートをロックする','KillerNotes を操作しない状態が続いたらノートをロック：','使用できない文字が名前に含まれています','この名前は予約されています。別の名前を指定してください。',
  '一部の編集がまだノートパッドを待っているため、セッションを終了できませんでした。ノートパッドを開き、ロックを解除して保存してください。',
  'KillerNotes は音声モデルで音声を文字にします。すべてこのマシン上で動作し、何もアップロードされません。ダウンロードするものを選んでください。',
  'データフォルダーを開く','フォルダーで表示','.db をファイルとしてクリップボードに置きます - フォルダーやメールに貼り付けて共有できます','{0} をコピーしました - フォルダーやメールに貼り付けてください'),
 'kk-KZ':('Жүйеге кіргенде іске қосу','Экран құлыпталғанда немесе компьютер ұйқыға кеткенде жазбаларды құлыптау','KillerNotes әрекетсіз тұрғаннан кейін жазбаларды құлыптау:','Бұл атауда рұқсат етілмеген таңбалар бар','Бұл атау сақталған. Басқасын таңдаңыз.',
  'Кейбір өзгерістер әлі өз кітапшасын күтіп тұрғандықтан, сеансты аяқтау мүмкін болмады. Кітапшаны ашып, сақтау үшін құлпын ашыңыз.',
  'KillerNotes сөзді тану моделінің көмегімен мәтінге айналдырады. Ол толығымен осы компьютерде жұмыс істейді және ешнәрсе жүктеп жіберілмейді. Жүктеу үшін біреуін таңдаңыз.',
  'Деректер қалтасын ашу','Қалтада көрсету','.db файлын алмасу буферіне файл ретінде салады - бөлісу үшін қалтаға немесе электрондық хатқа қойыңыз','{0} көшірілді - оны қалтаға немесе электрондық хатқа қойыңыз'),
 'ko-KR':('로그인 시 실행','화면이 잠기거나 컴퓨터가 절전 모드로 전환되면 메모 잠그기','KillerNotes를 사용하지 않은 지 다음 시간이 지나면 메모 잠그기:','이름에 허용되지 않는 문자가 있습니다','예약된 이름입니다. 다른 이름을 선택하세요.',
  '일부 편집 내용이 아직 메모장을 기다리고 있어 세션을 끝낼 수 없었습니다. 해당 메모장을 열고 잠금을 해제해 저장하세요.',
  'KillerNotes는 음성 모델로 음성을 텍스트로 바꿉니다. 모델은 이 컴퓨터에서만 실행되며 아무것도 업로드하지 않습니다. 다운로드할 모델을 선택하세요.',
  '데이터 폴더 열기','폴더에서 보기','.db를 파일로 클립보드에 넣습니다 - 폴더나 이메일에 붙여 넣어 공유하세요','{0} 복사됨 - 폴더나 이메일에 붙여 넣으세요'),
 'nb-NO':('Start ved innlogging','Lås notater når skjermen låses eller maskinen går i hvilemodus','Lås notater når KillerNotes har vært inaktiv i:','Navnet har tegn som ikke er tillatt','Navnet er reservert. Velg et annet.',
  'Økten kunne ikke avsluttes fordi noen endringer fortsatt venter på notatblokken sin. Åpne den og lås opp for å lagre dem.',
  'KillerNotes gjør tale om til tekst med en talemodell. Den kjører helt på denne maskinen, og ingenting lastes opp. Velg en å laste ned.',
  'Åpne datamappen','Vis i mappen','Legger .db-filen på utklippstavlen som en fil - lim den inn i en mappe eller en e-post for å dele den','{0} er kopiert - lim den inn i en mappe eller en e-post'),
 'nl-NL':('Starten bij aanmelden','Notities vergrendelen als het scherm vergrendelt of de computer slaapt','Notities vergrendelen als KillerNotes zo lang niet is gebruikt:','In die naam staan tekens die niet zijn toegestaan','Die naam is gereserveerd. Kies een andere.',
  'De sessie kon niet worden beëindigd, omdat er nog wijzigingen op hun notitieblok wachten. Open en ontgrendel het om ze op te slaan.',
  'KillerNotes zet spraak om in tekst met een spraakmodel. Het werkt volledig op deze computer en er wordt niets geüpload. Kies er een om te downloaden.',
  'De gegevensmap openen','Tonen in map','Zet de .db als bestand op het klembord. Plak het in een map of een e-mail om het te delen.','{0} gekopieerd, plak het in een map of een e-mail'),
 'pl-PL':('Uruchamiaj po zalogowaniu','Blokuj notatki, gdy ekran się blokuje lub komputer usypia','Blokuj notatki po bezczynności KillerNotes:','Ta nazwa zawiera niedozwolone znaki','Ta nazwa jest zarezerwowana. Wybierz inną.',
  'Nie udało się zakończyć sesji, ponieważ niektóre zmiany nadal czekają na swój notatnik. Otwórz go i odblokuj, aby je zapisać.',
  'KillerNotes zamienia mowę na tekst za pomocą modelu mowy. Działa on w całości na tym komputerze i nic nie jest wysyłane. Wybierz jeden do pobrania.',
  'Otwórz folder danych','Pokaż w folderze','Umieszcza plik .db w schowku - wklej go do folderu lub wiadomości e-mail, aby go udostępnić','Skopiowano {0} - wklej go do folderu lub wiadomości e-mail'),
 'pt-BR':('Iniciar ao entrar na sessão','Bloquear as notas quando a tela bloquear ou o computador entrar em suspensão','Bloquear as notas após o KillerNotes ficar ocioso por:','Esse nome tem caracteres não permitidos','Esse nome é reservado. Escolha outro.',
  'Não foi possível encerrar a sessão porque algumas alterações ainda aguardam o bloco delas. Abra-o e desbloqueie para salvá-las.',
  'O KillerNotes transforma fala em texto com um modelo de fala. Ele roda inteiramente neste computador e nada é enviado. Escolha um para baixar.',
  'Abrir a pasta de dados','Mostrar na pasta','Coloca o .db na área de transferência como arquivo - cole em uma pasta ou em um email para compartilhá-lo','{0} copiado - cole em uma pasta ou em um email'),
 'ru-RU':('Запускать при входе в систему','Блокировать заметки, когда блокируется экран или компьютер уходит в сон','Блокировать заметки после простоя KillerNotes:','В этом имени есть недопустимые символы','Это имя зарезервировано. Выберите другое.',
  'Не удалось завершить сеанс, потому что некоторые изменения всё ещё ждут своего блокнота. Откройте его и разблокируйте, чтобы сохранить их.',
  'KillerNotes превращает речь в текст с помощью модели распознавания речи. Она работает целиком на этом компьютере, и ничего никуда не отправляется. Выберите, какую загрузить.',
  'Открыть папку данных','Показать в папке','Кладёт файл .db в буфер обмена - вставьте в папку или письмо, чтобы поделиться','{0} скопирован - вставьте в папку или письмо'),
 'sl-SI':('Zaženi ob prijavi','Zakleni zapiske, ko se zaslon zaklene ali računalnik preide v spanje','Zakleni zapiske po nedejavnosti programa KillerNotes:','Ime vsebuje znake, ki niso dovoljeni','To ime je rezervirano. Izberite drugo.',
  'Seje ni bilo mogoče končati, ker nekatere spremembe še čakajo na svojo beležnico. Odprite jo in odklenite, da se shranijo.',
  'KillerNotes pretvarja govor v besedilo z govornim modelom, ki v celoti deluje v tem računalniku in ničesar ne pošilja v splet. Izberite model za prenos.',
  'Odpri podatkovno mapo','Prikaži v mapi','Postavi datoteko .db na odložišče. Za deljenje jo prilepite v mapo ali e-pošto','{0} je kopiran. Prilepite ga v mapo ali e-pošto'),
 'sv-SE':('Starta vid inloggning','Lås anteckningarna när skärmen låses eller datorn går i viloläge','Lås anteckningarna när KillerNotes har varit inaktivt:','Namnet innehåller otillåtna tecken','Namnet är reserverat. Välj ett annat.',
  'Sessionen kunde inte avslutas eftersom vissa ändringar fortfarande väntar på sitt anteckningsblock. Öppna det och lås upp för att spara dem.',
  'KillerNotes gör tal till text med en talmodell. Den körs helt på den här datorn och inget laddas upp. Välj en att ladda ned.',
  'Öppna datamappen','Visa i mappen','Lägger .db-filen i Urklipp som en fil - klistra in i en mapp eller ett e-postmeddelande för att dela den','{0} har kopierats - klistra in den i en mapp eller ett e-postmeddelande'),
 'th-TH':('เริ่ม&#8203;เมื่อ&#8203;เข้า&#8203;สู่&#8203;ระบบ','ล็อก&#8203;โน้ต&#8203;เมื่อ&#8203;หน้าจอ&#8203;ล็อก&#8203;หรือ&#8203;คอมพิวเตอร์&#8203;พัก&#8203;เครื่อง','ล็อก&#8203;โน้ต&#8203;เมื่อ&#8203;ไม่ได้&#8203;ใช้ KillerNotes นาน:','ชื่อ&#8203;นั้น&#8203;มี&#8203;อักขระ&#8203;ที่&#8203;ไม่&#8203;อนุญาต','ชื่อนี้สงวนไว้ เลือกชื่ออื่น',
  'จบเซสชันไม่ได้ เพราะ&#8203;ยัง&#8203;มี&#8203;การ&#8203;แก้ไข&#8203;ที่&#8203;รอ&#8203;สมุด&#8203;โน้ต&#8203;อยู่ เปิด&#8203;และ&#8203;ปลดล็อก&#8203;สมุด&#8203;โน้ต&#8203;เพื่อ&#8203;บันทึก',
  'KillerNotes ใช้&#8203;โมเดล&#8203;เสียง&#8203;พูด&#8203;เพื่อ&#8203;ถอด&#8203;เสียง&#8203;ที่&#8203;คุณ&#8203;พูด โมเดล&#8203;ทำงาน&#8203;ใน&#8203;เครื่อง&#8203;นี้&#8203;ทั้งหมด&#8203;และ&#8203;ไม่มี&#8203;การ&#8203;อัปโหลด&#8203;อะไร&#8203;เลย เลือก&#8203;โมเดล&#8203;เพื่อ&#8203;ดาวน์โหลด',
  'เปิด&#8203;โฟลเดอร์&#8203;ข้อมูล','แสดงในโฟลเดอร์','ใส่ไฟล์ .db ลงในคลิปบอร์ด แล้ว&#8203;วาง&#8203;ใน&#8203;โฟลเดอร์&#8203;หรือ&#8203;อีเมล&#8203;เพื่อ&#8203;แชร์','คัดลอก {0} แล้ว วาง&#8203;ใน&#8203;โฟลเดอร์&#8203;หรือ&#8203;อีเมล&#8203;ได้&#8203;เลย'),
 'tr-TR':('Oturum açılınca başlat','Ekran kilitlendiğinde veya bilgisayar uykuya geçtiğinde notları kilitle','KillerNotes şu süre boşta kalınca notları kilitle:','Bu ad, izin verilmeyen karakterler içeriyor','Bu ad ayrılmıştır. Başka bir ad seçin.',
  'Oturum sonlandırılamadı, çünkü bazı değişiklikler hâlâ not defterlerini bekliyor. Kaydetmek için o not defterini açıp kilidini açın.',
  'KillerNotes konuşmayı bir konuşma modeliyle yazıya döker. Tamamen bu makinede çalışır ve hiçbir şey karşıya yüklenmez. İndirmek için birini seçin.',
  'Veri klasörünü aç','Klasörde göster','.db dosyasını panoya dosya olarak koyar - paylaşmak için bir klasöre veya e-postaya yapıştırın','{0} kopyalandı - bir klasöre veya e-postaya yapıştırın'),
 'uk-UA':('Запускати під час входу в систему',"Блокувати нотатки, коли блокується екран або комп'ютер переходить у сон",'Блокувати нотатки після простою KillerNotes:','Назва містить недозволені символи','Цю назву зарезервовано. Виберіть іншу.',
  'Не вдалося завершити сеанс, бо деякі зміни досі чекають на свій блокнот. Відкрийте його й розблокуйте, щоб зберегти їх.',
  "KillerNotes перетворює мовлення на текст за допомогою моделі мовлення. Вона працює повністю на цьому комп'ютері, нічого не вивантажується. Виберіть модель для завантаження.",
  'Відкрити папку даних','Показати в папці','Кладе .db у буфер обміну як файл - вставте його в папку або лист, щоб поділитися','{0} скопійовано - вставте в папку або лист'),
 'ur-PK':('لاگ ان پر شروع کریں','اسکرین کے لاک ہونے یا کمپیوٹر کے سلیپ ہونے پر نوٹس مقفل کریں','KillerNotes کے غیر فعال ہونے کے بعد نوٹس مقفل کریں:','اس نام میں ایسے حروف ہیں جن کی اجازت نہیں','یہ نام محفوظ ہے۔ کوئی اور نام منتخب کریں۔',
  'سیشن ختم نہیں ہو سکا کیونکہ کچھ ترمیمات اب بھی اپنے نوٹ پیڈ کی منتظر ہیں۔ اسے کھولیں اور انہیں محفوظ کرنے کے لیے غیر مقفل کریں۔',
  'KillerNotes اسپیچ ماڈل کی مدد سے آواز کو متن میں بدلتا ہے۔ یہ پوری طرح اسی مشین پر چلتا ہے اور کچھ اپ لوڈ نہیں ہوتا۔ ڈاؤن لوڈ کرنے کے لیے ایک چنیں۔',
  'ڈیٹا فولڈر کھولیں','فولڈر میں دکھائیں','.db کو بطور فائل کلپ بورڈ پر رکھتا ہے - شیئر کرنے کے لیے کسی فولڈر یا ای میل میں چسپاں کریں','{0} کاپی ہو گیا - اسے کسی فولڈر یا ای میل میں چسپاں کریں'),
 'vi-VN':('Khởi động khi đăng nhập','Khóa ghi chú khi màn hình khóa hoặc máy tính ngủ','Khóa ghi chú khi KillerNotes không hoạt động trong:','Tên đó chứa ký tự không được phép','Tên này đã được dành riêng. Hãy chọn tên khác.',
  'Không thể kết thúc phiên vì một số thay đổi vẫn đang chờ sổ của chúng. Hãy mở sổ đó và mở khóa để lưu.',
  'KillerNotes chuyển giọng nói thành văn bản bằng mô hình giọng nói. Mô hình chạy hoàn toàn trên máy này và không tải gì lên. Hãy chọn một mô hình để tải xuống.',
  'Mở thư mục dữ liệu','Hiện trong thư mục','Đặt tệp .db vào bảng tạm - dán vào một thư mục hoặc email để chia sẻ','Đã sao chép {0} - dán vào một thư mục hoặc email'),
 'zh-CN':('登录时启动','屏幕锁定或电脑睡眠时锁定笔记','KillerNotes 空闲多久后锁定笔记：','该名称包含不允许的字符','该名称是保留名称。请选择其他名称。',
  '无法结束会话，因为有些编辑仍在等待其笔记本。请打开该笔记本并解锁以保存。',
  'KillerNotes 使用语音模型将语音转为文字。它完全在本机运行，不会上传任何内容。请选择一个下载。',
  '打开数据文件夹','在文件夹中显示','将 .db 作为文件放入剪贴板 - 粘贴到文件夹或电子邮件即可分享','已复制 {0} - 粘贴到文件夹或电子邮件'),
 'zh-TW':('登入時啟動','螢幕鎖定或電腦睡眠時鎖定筆記','KillerNotes 閒置多久後鎖定筆記：','該名稱包含不允許的字元','該名稱是保留名稱。請選擇其他名稱。',
  '無法結束工作階段，因為有些編輯仍在等待其筆記本。請開啟該筆記本並解鎖以儲存。',
  'KillerNotes 使用語音模型將語音轉為文字。它完全在這台電腦上執行，不會上傳任何資料。請挑選一個下載。',
  '開啟資料夾','在資料夾中顯示','把 .db 以檔案形式放到剪貼簿 - 貼到資料夾或電子郵件即可分享','已複製 {0} - 貼到資料夾或電子郵件'),
}

# The lock tip keeps its first sentence; the second tells what else locks the notes.
TIP={
 'ar':'وقفل الشاشة أو دخول الكمبيوتر في السكون يفعل ذلك من تلقاء نفسه.','bn':'স্ক্রিন লক হলে বা কম্পিউটার স্লিপে গেলেও এটি নিজে থেকে হয়।','cs-CZ':'Zamčení obrazovky nebo uspání počítače to udělá samo.',
 'de-DE':'Das Sperren des Bildschirms oder der Ruhezustand tun das von selbst.','en-US':'Locking the screen or going to sleep does this on its own.','es':'Bloquear la pantalla o suspender el equipo hace esto solo.',
 'fa-IR':'قفل شدن صفحه یا رفتن رایانه به خواب هم خودبه‌خود همین کار را می‌کند.','fr-FR':"Le verrouillage de l'écran ou la mise en veille le fait tout seul.",'he-IL':'נעילת המסך או מעבר למצב שינה עושים זאת מעצמם.',
 'hi-IN':'स्क्रीन के लॉक होने या कंप्यूटर के स्लीप में जाने पर यह अपने आप होता है।','hu-HU':'A képernyő zárolása vagy az alvó mód ezt magától megteszi.','id-ID':'Layar yang terkunci atau komputer yang tidur melakukannya secara otomatis.',
 'it-IT':'Il blocco dello schermo o la sospensione lo fanno da soli.','ja-JP':'画面のロックやスリープでも自動でこうなります。','kk-KZ':'Экран құлпы не компьютер ұйқысы мұны өзі жасайды.',
 'ko-KR':'화면이 잠기거나 컴퓨터가 절전 모드로 전환되면 자동으로 이렇게 됩니다.','nb-NO':'Når skjermen låses eller maskinen går i hvilemodus, skjer dette av seg selv.','pl-PL':'Zablokowanie ekranu lub uśpienie komputera robi to samo.',
 'pt-BR':'Bloquear a tela ou suspender o computador faz isso sozinho.','ru-RU':'Блокировка экрана или сон компьютера делают это сами.','sl-SI':'Zaklep zaslona ali spanje računalnika to naredi samo.',
 'nl-NL':'Dit gebeurt vanzelf als het scherm vergrendelt of de computer in slaapstand gaat.','th-TH':'เมื่อ&#8203;หน้าจอ&#8203;ล็อก&#8203;หรือ&#8203;พัก&#8203;เครื่อง โน้ตจะล็อกเอง',
 'sv-SE':'Det sker automatiskt när skärmen låses eller datorn går i viloläge.','tr-TR':'Ekranın kilitlenmesi ya da bilgisayarın uykuya geçmesi bunu kendiliğinden yapar.','uk-UA':"Блокування екрана чи сон комп'ютера роблять це самі.",
 'ur-PK':'اسکرین کے لاک یا کمپیوٹر کے سلیپ ہونے پر یہ خود ہو جاتا ہے۔','vi-VN':'Khóa màn hình hoặc cho máy ngủ cũng tự làm việc này.','zh-CN':'屏幕锁定或电脑睡眠时也会自动这样做。','zh-TW':'螢幕鎖定或電腦睡眠時也會自動這樣做。',
}
# Not every desktop has a tray, so this tip names the app's icon. The package's desktop file carries the Quick note action it means.
QUICK={
 'ar':'نصيحة: انقر بزر الماوس الأيمن على أيقونة KillerNotes في الشريط لفتح «ملاحظة سريعة» دون النافذة الرئيسية.',
 'bn':'টিপ: মূল উইন্ডো ছাড়াই দ্রুত নোট খুলতে ডক বা টাস্কবারে KillerNotes আইকনে রাইট-ক্লিক করুন।',
 'cs-CZ':'Tip: klikněte pravým tlačítkem na ikonu KillerNotes v doku nebo na panelu a otevřete Rychlou poznámku bez hlavního okna.',
 'de-DE':'Tipp: Ein Rechtsklick auf das KillerNotes-Symbol im Dock oder in der Taskleiste öffnet die Schnellnotiz ohne das Hauptfenster.',
 'en-US':'Tip: right-click KillerNotes in the dock or taskbar to open Quick note without the main window.',
 'es':'Consejo: haz clic derecho en el icono de KillerNotes en el dock o la barra de tareas para abrir la Nota rápida sin la ventana principal.',
 'fa-IR':'نکته: برای باز کردن «یادداشت سریع» بدون پنجره اصلی، روی نماد KillerNotes در داک یا نوار وظیفه راست‌کلیک کنید.',
 'fr-FR':"Astuce : un clic droit sur l'icône de KillerNotes dans le dock ou la barre des tâches ouvre la Note rapide sans la fenêtre principale.",
 'he-IL':'טיפ: לחיצה ימנית על הסמל של KillerNotes בשורת המשימות פותחת הערה מהירה בלי החלון הראשי.',
 'hi-IN':'सुझाव: मुख्य विंडो के बिना त्वरित नोट खोलने के लिए डॉक या टास्कबार में KillerNotes आइकन पर राइट-क्लिक करें।',
 'hu-HU':'Tipp: kattintson a jobb gombbal a KillerNotes ikonjára a dokkban vagy a tálcán, és a Gyorsjegyzet a főablak nélkül nyílik meg.',
 'id-ID':'Tips: klik kanan ikon KillerNotes di dok atau bilah tugas untuk membuka Catatan cepat tanpa jendela utama.',
 'it-IT':"Suggerimento: fai clic destro sull'icona di KillerNotes nel dock o nella barra delle applicazioni per aprire la Nota rapida senza la finestra principale.",
 'ja-JP':'ヒント：ドックやタスクバーの KillerNotes アイコンを右クリックすると、メインウィンドウなしでクイックノートを開けます。',
 'kk-KZ':'Кеңес: «Жылдам жазбаны» негізгі терезесіз ашу үшін тапсырмалар тақтасындағы KillerNotes белгішесін тінтуірдің оң жақ түймесімен басыңыз.',
 'ko-KR':'팁: 독이나 작업 표시줄의 KillerNotes 아이콘을 오른쪽 클릭하면 기본 창 없이 빠른 메모를 열 수 있습니다.',
 'nb-NO':'Tips: høyreklikk på KillerNotes-ikonet i dokken eller på oppgavelinjen for å åpne Hurtignotat uten hovedvinduet.',
 'nl-NL':'Tip: klik met de rechtermuisknop op KillerNotes in het dock of de taakbalk om Snelle notitie te openen zonder het hoofdvenster.',
 'pl-PL':'Wskazówka: kliknij prawym przyciskiem ikonę KillerNotes w doku lub na pasku zadań, aby otworzyć Szybką notatkę bez głównego okna.',
 'pt-BR':'Dica: clique com o botão direito no ícone do KillerNotes na doca ou na barra de tarefas para abrir a Nota rápida sem a janela principal.',
 'ru-RU':'Совет: щёлкните правой кнопкой значок KillerNotes в доке или на панели задач, чтобы открыть «Быструю заметку» без главного окна.',
 'sl-SI':'Namig: z desnim klikom na ikono KillerNotes v doku ali opravilni vrstici odprete Hitri zapisek brez glavnega okna.',
 'sv-SE':'Tips: högerklicka på KillerNotes-ikonen i dockan eller aktivitetsfältet för att öppna Snabbanteckning utan huvudfönstret.',
 'th-TH':'เคล็ดลับ: คลิกขวาที่ไอคอน KillerNotes บน&#8203;แถบงาน&#8203;เพื่อ&#8203;เปิด&#8203;โน้ต&#8203;ด่วน&#8203;โดย&#8203;ไม่&#8203;ต้อง&#8203;เปิด&#8203;หน้าต่าง&#8203;หลัก',
 'tr-TR':'İpucu:Hızlı notu ana pencere olmadan açmak için rıhtımdaki veya görev çubuğundaki KillerNotes simgesine sağ tıklayın.',
 'uk-UA':'Порада: клацніть правою кнопкою значок KillerNotes у доку або на панелі завдань, щоб відкрити «Швидку нотатку» без головного вікна.',
 'ur-PK':'ٹپ: مرکزی ونڈو کے بغیر فوری نوٹ کھولنے کے لیے ڈاک یا ٹاسک بار میں KillerNotes کے آئیکن پر رائٹ کلک کریں۔',
 'vi-VN':'Mẹo: nhấp chuột phải vào biểu tượng KillerNotes trên dock hoặc thanh tác vụ để mở Ghi chú nhanh mà không cần cửa sổ chính.',
 'zh-CN':'提示：右键点击程序坞或任务栏中的 KillerNotes 图标，可在不打开主窗口的情况下打开快速笔记。',
 'zh-TW':'提示：在 Dock 或工作列的 KillerNotes 圖示上按右鍵，可在不開主視窗的情況下開啟快速筆記。',
}
# Windows brings its own spell checker. {0} is the start of a package's name.
NODICTIONARY={
 'ar':'لا يوجد قاموس إملائي مثبت. ابحث في الحزم عن {0}','bn':'কোনো বানান অভিধান ইনস্টল করা নেই। প্যাকেজে {0} খুঁজুন',
 'cs-CZ':'Není nainstalovaný žádný slovník pravopisu. Vyhledejte v balíčcích {0}','de-DE':'Kein Wörterbuch für die Rechtschreibprüfung installiert. Suche in den Paketen nach {0}',
 'en-US':'No spelling dictionary is installed. Search your packages for {0}','es':'No hay ningún diccionario ortográfico instalado. Busque {0} en los paquetes',
 'fa-IR':'هیچ واژه‌نامه‌ای برای غلط‌یابی نصب نیست. در بسته‌ها {0} را جستجو کنید','fr-FR':"Aucun dictionnaire orthographique n'est installé. Cherchez {0} dans les paquets",
 'he-IL':'לא מותקן מילון איות. חפשו {0} בחבילות','hi-IN':'वर्तनी का कोई शब्दकोश इंस्टॉल नहीं है। पैकेजों में {0} खोजें',
 'hu-HU':'Nincs telepítve helyesírási szótár. Keressen rá a csomagok között: {0}','id-ID':'Tidak ada kamus ejaan yang terpasang. Cari {0} di paket sistem',
 'it-IT':'Nessun dizionario ortografico installato. Cerca {0} tra i pacchetti','ja-JP':'スペルチェック用の辞書がインストールされていません。パッケージで {0} を検索してください',
 'kk-KZ':'Емле сөздігі орнатылмаған. Бумалардан {0} іздеңіз','ko-KR':'맞춤법 사전이 설치되어 있지 않습니다. 패키지에서 {0} 항목을 검색하세요',
 'nb-NO':'Ingen ordliste for stavekontroll er installert. Søk etter {0} blant pakkene','pl-PL':'Nie zainstalowano słownika pisowni. Wyszukaj w pakietach {0}',
 'pt-BR':'Nenhum dicionário ortográfico está instalado. Procure {0} nos pacotes','ru-RU':'Словарь для проверки орфографии не установлен. Найдите в пакетах {0}',
 'sl-SI':'Slovar za preverjanje črkovanja ni nameščen. Med paketi poiščite {0}','sv-SE':'Ingen ordlista för stavningskontroll är installerad. Sök efter {0} bland paketen',
 'nl-NL':'Er is geen woordenboek voor de spellingcontrole geïnstalleerd. Zoek in de pakketten naar {0}','th-TH':'ไม่มี&#8203;พจนานุกรม&#8203;ตรวจ&#8203;การ&#8203;สะกด&#8203;ติดตั้ง&#8203;อยู่ ค้นหา {0} ใน&#8203;แพ็กเกจ&#8203;ของ&#8203;ระบบ',
 'tr-TR':'Yüklü bir yazım sözlüğü yok. Paketlerde {0} arayın','uk-UA':'Словник для перевірки правопису не встановлено. Знайдіть у пакунках {0}',
 'ur-PK':'املا کی کوئی لغت انسٹال نہیں ہے۔ پیکیجز میں {0} تلاش کریں','vi-VN':'Chưa cài từ điển chính tả nào. Hãy tìm {0} trong các gói',
 'zh-CN':'未安装拼写词典。请在软件包中搜索 {0}','zh-TW':'未安裝拼字字典。請在套件中搜尋 {0}',
}
# Nothing on Linux uses these.
UNUSED=('Str_Whisper_Unavailable','Str_Theme_KillerIconsWindows')

def said(language,s):
    def put(key,change):
        nonlocal s
        s,n=re.subn(r'(x:Key="%s"[^>]*>)([^<]*)(?=<)'%key,lambda m:m.group(1)+change(m.group(2)),s)
        if n!=1: raise SystemExit('words: %s has %s %d times'%(language,key,n))
    for key,text in zip(KEYS,SAID[language],strict=True): put(key,lambda _,t=text:t)
    def tip(t):
        first=re.match(r'.*?(?= เมื่อ Windows)' if language=='th-TH' else r'.*?[.。।۔]',t)   # Thai ends a sentence with a space
        if not first or first.end()==len(t): raise SystemExit('words: the lock tip of %s is not two sentences'%language)
        return first.group()+('' if language.startswith(('ja','zh')) else ' ')+TIP[language]
    put('Str_Tip_lock',tip)
    put('Str_Tip_quick',lambda _:QUICK[language])
    if language=='id-ID': put('Str_About_DescB',lambda t:t.replace(' untuk Windows',''))
    left=[k for k,v in re.findall(r'x:Key="(\w+)"[^>]*>([^<]*)<',s) if re.search(r'Windows|Explorer|\bTeams\b',v) and k not in UNUSED]
    if left: raise SystemExit('words: %s still names Windows in %s'%(language,', '.join(left)))
    # What the Linux app says that only the phone's texts have.
    here=os.path.dirname(os.path.abspath(__file__))
    with open(os.path.join(here,'..','Screens','Strings',language+'.xaml'),encoding='utf-8-sig') as f: phone=f.read()
    def add(key,text):
        nonlocal s
        s=s.replace('</ResourceDictionary>','    <x:String x:Key="%s">%s</x:String>\n</ResourceDictionary>'%(key,text))
    for key in PHONE:
        text=re.search(r'x:Key="%s"[^>]*>([^<]*)<'%key,phone)
        if not text: raise SystemExit('words: the phone has no %s in %s'%(key,language))
        add(key,text.group(1))
    add('Str_St_SpellNoDictionary',NODICTIONARY[language])
    for file in glob.glob(os.path.join(here,'*.cs')):
        with open(file,encoding='utf-8-sig') as f: named=set(re.findall(r'"(Str_\w+)"',f.read()))
        lost=sorted(k for k in named if 'x:Key="%s"'%k not in s)
        if lost: raise SystemExit('words: %s has no %s, which %s names'%(language,', '.join(lost),os.path.basename(file)))
    return s
