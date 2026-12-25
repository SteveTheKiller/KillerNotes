// What the privacy policy says about sync, in every language. It loads after kn-i18n-privacy.js. The English text is in
// privacy.html.
(function () {
  var keys = ["pp2_1", "pp2_dev_2", "pp_sy_h", "pp_sy_1", "pp_sy_2", "pp_sy_3", "pp_sy_4", "pp_net_0", "pp2_del_2"];
  var texts = {
  "es": [
    "Esta política se aplica a KillerNotes para Android, Windows y Linux, creado por Steve the Killer. La aplicación no tiene cuentas, telemetría ni anuncios, y su desarrollador no puede leer tus notas.",
    "El micrófono se usa solo mientras grabas. Las grabaciones se convierten en texto en el dispositivo y solo salen de él si las compartes o activas la sincronización.",
    "Si activas la sincronización",
    "La sincronización está desactivada hasta que la actives, para cada bloc de notas por separado. A partir de entonces, una copia cifrada de ese bloc, con sus imágenes, bocetos y grabaciones, se guarda en mi servidor, que funciona en Cloudflare. Se cifra en tu dispositivo, y solo tus dispositivos y tu código de recuperación tienen la clave. Ni yo ni Cloudflare podemos leer tus notas, el nombre del bloc ni los nombres de tus dispositivos.",
    "Lo que el servidor puede ver: números aleatorios para tus dispositivos y para los fragmentos cifrados, el tamaño de los fragmentos y cuándo se envía o se recibe algo.",
    "Como cualquier sitio web, también ve tu dirección de Internet mientras estás conectado. Yo no la registro. Cuando se crea una copia nueva, el servidor recuerda la dirección en memoria durante un día aproximadamente, para que nadie pueda inundarlo de copias. Cloudflare gestiona la conexión y tiene su propia política de privacidad.",
    "Tus datos no se venden, no se comparten y no se usan para anuncios.",
    "La aplicación de Android solo se conecta a Internet para la sincronización y para un modelo de voz, y solo después de que actives la una o pidas el otro. Cuando se instala la aplicación, el propio Android pregunta a killernotes.net si sus enlaces pueden abrirse en ella.",
    "Puedes eliminar la copia del servidor al desactivar la sincronización. Con el código de recuperación se elimina de inmediato. Sin él tarda 7 días, y hasta entonces cualquiera de tus dispositivos puede impedirlo. Si ninguno de tus dispositivos se sincroniza durante 12 meses, la copia se elimina sola. Sin sincronización no tengo nada de la aplicación."
  ],
  "fr": [
    "Cette politique s'applique à KillerNotes pour Android, Windows et Linux, créé par Steve the Killer. L'application n'a ni compte, ni télémétrie, ni publicité, et son développeur ne peut pas lire vos notes.",
    "Le micro ne sert que pendant que vous enregistrez. Les enregistrements sont convertis en texte sur l'appareil et ne le quittent que si vous les partagez ou activez la synchronisation.",
    "Si vous activez la synchronisation",
    "La synchronisation est désactivée tant que vous ne l'activez pas, pour chaque bloc-notes séparément. Une copie chiffrée de ce bloc-notes, avec ses images, croquis et enregistrements, est alors conservée sur mon serveur, qui fonctionne chez Cloudflare. Elle est chiffrée sur votre appareil, et seuls vos appareils et votre code de récupération ont la clé. Ni moi ni Cloudflare ne pouvons lire vos notes, le nom du bloc-notes ou les noms de vos appareils.",
    "Ce que le serveur peut voir : des numéros aléatoires pour vos appareils et pour les morceaux chiffrés, la taille de ces morceaux, et quand quelque chose est envoyé ou récupéré.",
    "Comme tout site web, il voit aussi votre adresse Internet pendant que vous êtes connecté. Je ne l'enregistre pas. Quand une nouvelle copie est créée, le serveur garde l'adresse en mémoire pendant environ un jour, pour que personne ne puisse l'inonder de copies. Cloudflare gère la connexion et a sa propre politique de confidentialité.",
    "Vos données ne sont ni vendues, ni partagées, ni utilisées pour la publicité.",
    "L'application Android ne va sur Internet que pour la synchronisation et pour un modèle vocal, et seulement après que vous avez activé l'une ou demandé l'autre. Lors de l'installation de l'application, Android lui-même demande à killernotes.net si ses liens peuvent s'ouvrir dans l'application.",
    "Vous pouvez supprimer la copie sur le serveur quand vous désactivez la synchronisation. Avec le code de récupération, elle est supprimée immédiatement. Sans lui, il faut 7 jours, et d'ici là n'importe lequel de vos appareils peut l'empêcher. Si aucun de vos appareils ne se synchronise pendant 12 mois, la copie est supprimée d'elle-même. Sans synchronisation, je n'ai rien qui vienne de l'application."
  ],
  "de": [
    "Diese Erklärung gilt für KillerNotes für Android, Windows und Linux von Steve the Killer. Die App hat kein Konto, keine Telemetrie und keine Werbung, und ihr Entwickler kann deine Notizen nicht lesen.",
    "Das Mikrofon wird nur benutzt, während du aufnimmst. Aufnahmen werden auf dem Gerät in Text umgewandelt und verlassen es nur, wenn du sie teilst oder die Synchronisierung einschaltest.",
    "Wenn du die Synchronisierung einschaltest",
    "Die Synchronisierung ist aus, bis du sie einschaltest, für jeden Notizblock einzeln. Dann liegt eine verschlüsselte Kopie dieses Notizblocks mit seinen Bildern, Skizzen und Aufnahmen auf meinem Server, der bei Cloudflare läuft. Sie wird auf deinem Gerät verschlüsselt, und nur deine Geräte und dein Wiederherstellungscode haben den Schlüssel. Weder ich noch Cloudflare können deine Notizen, den Namen des Notizblocks oder die Namen deiner Geräte lesen.",
    "Was der Server sehen kann: zufällige Nummern für deine Geräte und für die verschlüsselten Teile, wie groß die Teile sind und wann etwas gesendet oder abgeholt wird.",
    "Wie jede Website sieht er auch deine Internetadresse, solange du verbunden bist. Ich zeichne sie nicht auf. Wenn eine neue Kopie angelegt wird, merkt sich der Server die Adresse etwa einen Tag lang im Arbeitsspeicher, damit ihn niemand mit Kopien überfluten kann. Cloudflare wickelt die Verbindung ab und hat eine eigene Datenschutzerklärung.",
    "Deine Daten werden nicht verkauft, nicht weitergegeben und nicht für Werbung verwendet.",
    "Die Android-App geht nur für die Synchronisierung und für ein Sprachmodell ins Internet, und erst, nachdem du das eine eingeschaltet oder das andere angefordert hast. Wenn die App installiert wird, fragt Android selbst bei killernotes.net nach, ob sich Links dorthin in der App öffnen dürfen.",
    "Du kannst die Kopie auf dem Server löschen, wenn du die Synchronisierung ausschaltest. Mit dem Wiederherstellungscode wird sie sofort gelöscht. Ohne ihn dauert es 7 Tage, und bis dahin kann jedes deiner Geräte das verhindern. Wenn 12 Monate lang keines deiner Geräte synchronisiert, wird die Kopie von selbst gelöscht. Ohne Synchronisierung habe ich nichts aus der App."
  ],
  "it": [
    "Questa informativa riguarda KillerNotes per Android, Windows e Linux, creato da Steve the Killer. L'app non ha account, telemetria né pubblicità, e il suo sviluppatore non può leggere le tue note.",
    "Il microfono è usato solo mentre registri. Le registrazioni vengono trasformate in testo sul dispositivo e lo lasciano solo se le condividi o attivi la sincronizzazione.",
    "Se attivi la sincronizzazione",
    "La sincronizzazione è disattivata finché non la attivi, per ogni blocco note separatamente. Da quel momento una copia cifrata di quel blocco note, con le sue immagini, gli schizzi e le registrazioni, viene conservata sul mio server, che funziona presso Cloudflare. Viene cifrata sul tuo dispositivo, e solo i tuoi dispositivi e il tuo codice di recupero hanno la chiave. Né io né Cloudflare possiamo leggere le tue note, il nome del blocco note o i nomi dei tuoi dispositivi.",
    "Che cosa può vedere il server: numeri casuali per i tuoi dispositivi e per le parti cifrate, quanto sono grandi le parti e quando qualcosa viene inviato o scaricato.",
    "Come ogni sito web, vede anche il tuo indirizzo Internet mentre sei connesso. Io non lo registro. Quando viene creata una nuova copia, il server ricorda l'indirizzo in memoria per circa un giorno, così nessuno può sommergerlo di copie. Cloudflare gestisce la connessione e ha una propria informativa sulla privacy.",
    "I tuoi dati non vengono venduti, condivisi o usati per la pubblicità.",
    "L'app Android va online solo per la sincronizzazione e per un modello vocale, e solo dopo che hai attivato l'una o richiesto l'altro. Quando l'app viene installata, è Android stesso a chiedere a killernotes.net se i suoi link possono aprirsi nell'app.",
    "Puoi eliminare la copia sul server quando disattivi la sincronizzazione. Con il codice di recupero viene eliminata subito. Senza, ci vogliono 7 giorni, e fino ad allora uno qualsiasi dei tuoi dispositivi può impedirlo. Se nessuno dei tuoi dispositivi si sincronizza per 12 mesi, la copia viene eliminata da sola. Senza sincronizzazione non ho nulla che provenga dall'app."
  ],
  "pt": [
    "Esta política vale para o KillerNotes para Android, Windows e Linux, feito por Steve the Killer. O aplicativo não tem conta, telemetria nem anúncios, e seu desenvolvedor não pode ler suas notas.",
    "O microfone só é usado enquanto você grava. As gravações são transformadas em texto no dispositivo e só saem dele se você as compartilhar ou ativar a sincronização.",
    "Se você ativar a sincronização",
    "A sincronização fica desativada até você ativá-la, para cada bloco de notas separadamente. A partir daí, uma cópia criptografada desse bloco de notas, com suas imagens, esboços e gravações, fica guardada no meu servidor, que funciona na Cloudflare. Ela é criptografada no seu dispositivo, e só os seus dispositivos e o seu código de recuperação têm a chave. Nem eu nem a Cloudflare podemos ler suas notas, o nome do bloco de notas ou os nomes dos seus dispositivos.",
    "O que o servidor pode ver: números aleatórios para os seus dispositivos e para as partes criptografadas, o tamanho das partes e quando algo é enviado ou baixado.",
    "Como qualquer site, ele também vê o seu endereço de Internet enquanto você está conectado. Eu não registro esse endereço. Quando uma nova cópia é criada, o servidor guarda o endereço na memória por cerca de um dia, para que ninguém possa inundá-lo de cópias. A Cloudflare cuida da conexão e tem a própria política de privacidade.",
    "Seus dados não são vendidos, compartilhados nem usados para anúncios.",
    "O aplicativo para Android só acessa a Internet para a sincronização e para um modelo de fala, e só depois que você ativa uma ou pede o outro. Quando o aplicativo é instalado, o próprio Android pergunta ao killernotes.net se os links dele podem abrir no aplicativo.",
    "Você pode excluir a cópia no servidor ao desativar a sincronização. Com o código de recuperação, ela é excluída na hora. Sem ele, leva 7 dias, e até lá qualquer um dos seus dispositivos pode impedir isso. Se nenhum dos seus dispositivos sincronizar por 12 meses, a cópia é excluída sozinha. Sem sincronização, eu não tenho nada do aplicativo."
  ],
  "nb": [
    "Denne erklæringen gjelder KillerNotes for Android, Windows og Linux, laget av Steve the Killer. Appen har ingen konto, telemetri eller reklame, og utvikleren kan ikke lese notatene dine.",
    "Mikrofonen brukes bare mens du tar opp. Opptak gjøres om til tekst på enheten, og de forlater den bare hvis du deler dem eller slår på synkronisering.",
    "Hvis du slår på synkronisering",
    "Synkronisering er av til du slår den på, for hver notatblokk for seg. Da lagres en kryptert kopi av den notatblokken, med bilder, skisser og opptak, på serveren min, som kjører hos Cloudflare. Den krypteres på enheten din, og bare enhetene dine og gjenopprettingskoden din har nøkkelen. Verken jeg eller Cloudflare kan lese notatene dine, navnet på notatblokken eller navnene på enhetene dine.",
    "Dette kan serveren se: tilfeldige numre for enhetene dine og for de krypterte delene, hvor store delene er, og når noe sendes eller hentes.",
    "Som alle nettsteder ser den også internettadressen din mens du er tilkoblet. Jeg skriver den ikke ned. Når en ny kopi opprettes, husker serveren adressen i minnet i omtrent et døgn, slik at ingen kan oversvømme den med kopier. Cloudflare håndterer tilkoblingen og har sin egen personvernerklæring.",
    "Dataene dine blir ikke solgt, delt eller brukt til reklame.",
    "Android-appen går bare på nett for synkronisering og for en talemodell, og bare etter at du har slått på det ene eller bedt om det andre. Når appen installeres, spør Android selv killernotes.net om lenker dit kan åpnes i appen.",
    "Du kan slette kopien på serveren når du slår av synkronisering. Med gjenopprettingskoden slettes den med en gang. Uten den tar det 7 dager, og fram til da kan hvilken som helst av enhetene dine stoppe det. Hvis ingen av enhetene dine synkroniserer på 12 måneder, slettes kopien av seg selv. Uten synkronisering har jeg ingenting fra appen."
  ],
  "sv": [
    "Den här policyn gäller KillerNotes för Android, Windows och Linux, gjort av Steve the Killer. Appen har inget konto, ingen telemetri och ingen reklam, och utvecklaren kan inte läsa dina anteckningar.",
    "Mikrofonen används bara medan du spelar in. Inspelningar görs om till text på enheten och lämnar den bara om du delar dem eller slår på synkroniseringen.",
    "Om du slår på synkroniseringen",
    "Synkroniseringen är av tills du slår på den, för varje anteckningsblock för sig. Då sparas en krypterad kopia av det anteckningsblocket, med bilder, skisser och inspelningar, på min server, som körs hos Cloudflare. Den krypteras på din enhet, och bara dina enheter och din återställningskod har nyckeln. Varken jag eller Cloudflare kan läsa dina anteckningar, anteckningsblockets namn eller namnen på dina enheter.",
    "Det här kan servern se: slumpmässiga nummer för dina enheter och för de krypterade delarna, hur stora delarna är och när något skickas eller hämtas.",
    "Som alla webbplatser ser den också din internetadress medan du är ansluten. Jag antecknar den inte. När en ny kopia skapas kommer servern ihåg adressen i minnet i ungefär ett dygn, så att ingen kan översvämma den med kopior. Cloudflare sköter anslutningen och har en egen integritetspolicy.",
    "Dina uppgifter säljs inte, delas inte och används inte för reklam.",
    "Android-appen ansluter till internet bara för synkronisering och för en talmodell, och först när du har slagit på det ena eller bett om det andra. När appen installeras frågar Android självt killernotes.net om länkar dit får öppnas i appen.",
    "Du kan ta bort kopian på servern när du stänger av synkroniseringen. Med återställningskoden tas den bort direkt. Utan den tar det 7 dagar, och fram till dess kan vilken som helst av dina enheter stoppa det. Om ingen av dina enheter synkroniseras på 12 månader tas kopian bort av sig själv. Utan synkronisering har jag ingenting från appen."
  ],
  "pl": [
    "Ta polityka dotyczy KillerNotes na Androida, Windows i Linuksa, którego autorem jest Steve the Killer. Aplikacja nie ma konta, telemetrii ani reklam, a jej twórca nie może odczytać twoich notatek.",
    "Mikrofon działa tylko podczas nagrywania. Nagrania są zamieniane na tekst na urządzeniu i opuszczają je tylko wtedy, gdy je udostępnisz lub włączysz synchronizację.",
    "Jeśli włączysz synchronizację",
    "Synchronizacja jest wyłączona, dopóki jej nie włączysz, osobno dla każdego notatnika. Od tej chwili zaszyfrowana kopia tego notatnika, z obrazami, szkicami i nagraniami, jest przechowywana na moim serwerze, który działa w Cloudflare. Jest szyfrowana na twoim urządzeniu, a klucz mają tylko twoje urządzenia i twój kod odzyskiwania. Ani ja, ani Cloudflare nie możemy odczytać twoich notatek, nazwy notatnika ani nazw twoich urządzeń.",
    "Co widzi serwer: losowe numery twoich urządzeń i zaszyfrowanych części, wielkość tych części oraz to, kiedy coś jest wysyłane lub pobierane.",
    "Jak każda strona internetowa widzi też twój adres internetowy, gdy masz z nim połączenie. Ja go nie zapisuję. Gdy powstaje nowa kopia, serwer pamięta adres mniej więcej przez dobę w pamięci operacyjnej, żeby nikt nie mógł zalać go kopiami. Połączenie obsługuje Cloudflare, które ma własną politykę prywatności.",
    "Twoje dane nie są sprzedawane, udostępniane ani używane do reklam.",
    "Aplikacja na Androida łączy się z internetem tylko w celu synchronizacji i pobrania modelu mowy, i dopiero gdy włączysz jedno lub poprosisz o drugie. Podczas instalacji aplikacji sam Android pyta killernotes.net, czy linki do tej strony mogą otwierać się w aplikacji.",
    "Kopię na serwerze możesz usunąć, gdy wyłączasz synchronizację. Z kodem odzyskiwania jest usuwana od razu. Bez niego trwa to 7 dni i do tego czasu każde z twoich urządzeń może to zatrzymać. Jeśli żadne z twoich urządzeń nie będzie się synchronizować przez 12 miesięcy, kopia zostanie usunięta sama. Bez synchronizacji nie mam nic z aplikacji."
  ],
  "cs": [
    "Tyto zásady platí pro KillerNotes pro Android, Windows a Linux, jehož autorem je Steve the Killer. Aplikace nemá účet, telemetrii ani reklamy a její vývojář vaše poznámky přečíst nemůže.",
    "Mikrofon se používá jen během nahrávání. Nahrávky se převádějí na text v zařízení a opustí ho, jen když je sdílíte nebo zapnete synchronizaci.",
    "Pokud zapnete synchronizaci",
    "Synchronizace je vypnutá, dokud ji nezapnete, u každého zápisníku zvlášť. Potom je zašifrovaná kopie tohoto zápisníku s obrázky, náčrty a nahrávkami uložená na mém serveru, který běží u společnosti Cloudflare. Šifruje se ve vašem zařízení a klíč mají jen vaše zařízení a váš kód pro obnovení. Ani já, ani Cloudflare nemůžeme přečíst vaše poznámky, název zápisníku nebo názvy vašich zařízení.",
    "Co server vidí: náhodná čísla vašich zařízení a zašifrovaných částí, jak jsou části velké a kdy se něco odesílá nebo stahuje.",
    "Jako každý web vidí i vaši internetovou adresu, dokud jste připojeni. Já si ji nezapisuji. Když vznikne nová kopie, server si adresu asi den pamatuje v operační paměti, aby ho nikdo nemohl zahltit kopiemi. Připojení zajišťuje Cloudflare, které má vlastní zásady ochrany osobních údajů.",
    "Vaše data se neprodávají, nesdílejí ani nepoužívají k reklamě.",
    "Aplikace pro Android se připojuje k internetu jen kvůli synchronizaci a řečovému modelu, a to až poté, co jedno zapnete nebo o druhé požádáte. Při instalaci aplikace se sám Android zeptá killernotes.net, jestli se odkazy na tento web smějí otevírat v aplikaci.",
    "Kopii na serveru můžete smazat, když synchronizaci vypínáte. S kódem pro obnovení se smaže hned. Bez něj to trvá 7 dní a do té doby to může kterékoli z vašich zařízení zastavit. Pokud se žádné z vašich zařízení nesynchronizuje po dobu 12 měsíců, kopie se smaže sama. Bez synchronizace nemám z aplikace nic."
  ],
  "hu": [
    "Ez a szabályzat a KillerNotes Android, Windows és Linux rendszerre készült változataira vonatkozik, készítője Steve the Killer. Az alkalmazásban nincs fiók, telemetria és reklám, és a fejlesztő nem tudja elolvasni a jegyzeteit.",
    "A mikrofon csak felvétel közben működik. A felvételekből az eszközön lesz szöveg, és csak akkor hagyják el azt, ha megosztja őket, vagy bekapcsolja a szinkronizálást.",
    "Ha bekapcsolja a szinkronizálást",
    "A szinkronizálás ki van kapcsolva, amíg be nem kapcsolja, minden jegyzettömbnél külön. Ezután a jegyzettömb titkosított másolata, a képeivel, vázlataival és felvételeivel együtt, az én szerveremen van, amely a Cloudflare-nél fut. A titkosítás az eszközén történik, és csak az eszközei és a helyreállítási kódja rendelkezik a kulccsal. Sem én, sem a Cloudflare nem tudjuk elolvasni a jegyzeteit, a jegyzettömb nevét vagy az eszközei nevét.",
    "Amit a szerver láthat: véletlenszerű számok az eszközeihez és a titkosított részekhez, a részek mérete, és hogy mikor küld vagy tölt le valamit.",
    "Mint minden webhely, az internetcímét is látja, amíg kapcsolódik. Én nem jegyzem fel. Amikor új másolat készül, a szerver körülbelül egy napig a memóriájában megjegyzi a címet, hogy senki ne áraszthassa el másolatokkal. A kapcsolatot a Cloudflare kezeli, amelynek saját adatvédelmi szabályzata van.",
    "Az adatait senki nem adja el, nem osztja meg, és nem használja hirdetésekhez.",
    "Az androidos alkalmazás csak a szinkronizáláshoz és egy beszédmodellhez csatlakozik az internethez, és csak azután, hogy az egyiket bekapcsolta, vagy a másikat kérte. Az alkalmazás telepítésekor maga az Android kérdezi meg a killernotes.net webhelyet, hogy az oda mutató hivatkozások megnyílhatnak-e az alkalmazásban.",
    "A szerveren lévő másolatot törölheti, amikor kikapcsolja a szinkronizálást. A helyreállítási kóddal azonnal törlődik. Anélkül 7 napig tart, és addig bármelyik eszköze leállíthatja. Ha egyik eszköze sem szinkronizál 12 hónapig, a másolat magától törlődik. Szinkronizálás nélkül semmim sincs az alkalmazásból."
  ],
  "sl": [
    "Ta pravilnik velja za KillerNotes za Android, Windows in Linux, ki ga je naredil Steve the Killer. Aplikacija nima računa, telemetrije ali oglasov, njen razvijalec pa vaših zapiskov ne more prebrati.",
    "Mikrofon se uporablja samo med snemanjem. Posnetki se v besedilo pretvorijo v napravi in jo zapustijo samo, če jih delite ali vklopite sinhronizacijo.",
    "Če vklopite sinhronizacijo",
    "Sinhronizacija je izklopljena, dokler je ne vklopite, za vsako beležnico posebej. Potem se šifrirana kopija te beležnice s slikami, skicami in posnetki hrani v mojem strežniku, ki deluje pri podjetju Cloudflare. Šifrira se v vaši napravi, ključ pa imajo samo vaše naprave in vaša obnovitvena koda. Niti jaz niti Cloudflare ne moreva prebrati vaših zapiskov, imena beležnice ali imen vaših naprav.",
    "Kaj lahko vidi strežnik: naključne številke za vaše naprave in za šifrirane dele, kako veliki so deli ter kdaj se kaj pošlje ali prenese.",
    "Kot vsako spletno mesto vidi tudi vaš internetni naslov, dokler je povezava vzpostavljena. Jaz si ga ne zapišem. Ko nastane nova kopija, si strežnik naslov približno en dan zapomni v pomnilniku, da ga nihče ne more zasuti s kopijami. Za povezavo skrbi Cloudflare, ki ima svoj pravilnik o zasebnosti.",
    "Vaši podatki se ne prodajajo, ne delijo in ne uporabljajo za oglase.",
    "Aplikacija za Android se poveže z internetom samo zaradi sinhronizacije in modela za govor in šele potem, ko prvo vklopite ali drugega zahtevate. Ob namestitvi aplikacije sam Android vpraša killernotes.net, ali se smejo povezave do tega mesta odpirati v aplikaciji.",
    "Kopijo v strežniku lahko izbrišete, ko izklopite sinhronizacijo. Z obnovitveno kodo se izbriše takoj. Brez nje traja 7 dni in do takrat lahko to ustavi katera koli od vaših naprav. Če se nobena od vaših naprav ne sinhronizira 12 mesecev, se kopija izbriše sama. Brez sinhronizacije nimam ničesar iz aplikacije."
  ],
  "tr": [
    "Bu politika, Steve the Killer tarafından yapılan Android, Windows ve Linux için KillerNotes'u kapsar. Uygulamada hesap, telemetri ve reklam yoktur; geliştiricisi notlarınızı okuyamaz.",
    "Mikrofon yalnızca siz kayıt yaparken kullanılır. Kayıtlar cihazda metne dönüştürülür ve yalnızca onları paylaşırsanız ya da senkronizasyonu açarsanız cihazdan çıkar.",
    "Senkronizasyonu açarsanız",
    "Senkronizasyon siz açana kadar her defter için ayrı ayrı kapalıdır. Açtığınızda o defterin resimleri, çizimleri ve kayıtlarıyla birlikte şifreli bir kopyası, Cloudflare üzerinde çalışan sunucumda saklanır. Kopya cihazınızda şifrelenir ve anahtar yalnızca cihazlarınızda ve kurtarma kodunuzdadır. Notlarınızı, defterin adını ve cihazlarınızın adlarını ne ben ne de Cloudflare okuyabilir.",
    "Sunucunun görebildikleri: cihazlarınız ve şifreli parçalar için rastgele numaralar, parçaların boyutu ve bir şeyin ne zaman gönderildiği veya alındığı.",
    "Her web sitesi gibi, bağlı olduğunuz sürece internet adresinizi de görür. Ben bu adresi kaydetmem. Yeni bir kopya oluşturulduğunda sunucu, kimse onu kopyalara boğamasın diye adresi yaklaşık bir gün bellekte tutar. Bağlantıyı Cloudflare sağlar ve kendi gizlilik politikası vardır.",
    "Verileriniz satılmaz, paylaşılmaz ve reklam için kullanılmaz.",
    "Android uygulaması yalnızca senkronizasyon ve konuşma modeli için, yalnızca siz birini açtıktan ya da diğerini istedikten sonra internete bağlanır. Uygulama yüklenirken Android'in kendisi killernotes.net'e, bu siteye giden bağlantıların uygulamada açılıp açılamayacağını sorar.",
    "Senkronizasyonu kapatırken sunucudaki kopyayı silebilirsiniz. Kurtarma koduyla hemen silinir. Kod olmadan 7 gün sürer ve o zamana kadar cihazlarınızdan herhangi biri bunu durdurabilir. Cihazlarınızın hiçbiri 12 ay boyunca senkronize olmazsa kopya kendiliğinden silinir. Senkronizasyon olmadan bende uygulamadan gelen hiçbir şey yoktur."
  ],
  "ru": [
    "Эта политика относится к KillerNotes для Android, Windows и Linux, автор которого Steve the Killer. В приложении нет учётной записи, телеметрии и рекламы, и разработчик не может прочитать ваши заметки.",
    "Микрофон используется, только пока вы записываете. Записи превращаются в текст на устройстве и покидают его, только если вы ими поделитесь или включите синхронизацию.",
    "Если вы включите синхронизацию",
    "Синхронизация выключена, пока вы её не включите, отдельно для каждого блокнота. После этого зашифрованная копия этого блокнота с изображениями, рисунками и записями хранится на моём сервере, который работает в Cloudflare. Она шифруется на вашем устройстве, и ключ есть только у ваших устройств и вашего кода восстановления. Ни я, ни Cloudflare не можем прочитать ваши заметки, название блокнота и имена ваших устройств.",
    "Что видит сервер: случайные номера ваших устройств и зашифрованных частей, размер этих частей и время, когда что-то отправляется или загружается.",
    "Как и любой сайт, он видит и ваш интернет-адрес, пока вы подключены. Я его не записываю. Когда создаётся новая копия, сервер примерно сутки помнит адрес в оперативной памяти, чтобы никто не мог завалить его копиями. Соединение обслуживает Cloudflare, у которой своя политика конфиденциальности.",
    "Ваши данные не продаются, не передаются другим и не используются для рекламы.",
    "Приложение для Android выходит в интернет только для синхронизации и загрузки речевой модели и только после того, как вы включите первое или попросите второе. При установке приложения сама система Android спрашивает у killernotes.net, можно ли открывать ссылки на этот сайт в приложении.",
    "Копию на сервере можно удалить, когда вы выключаете синхронизацию. С кодом восстановления она удаляется сразу. Без него на это уходит 7 дней, и до тех пор любое из ваших устройств может это остановить. Если ни одно из ваших устройств не синхронизируется 12 месяцев, копия удаляется сама. Без синхронизации у меня нет ничего из приложения."
  ],
  "uk": [
    "Ця політика стосується KillerNotes для Android, Windows і Linux, автор якого Steve the Killer. У застосунку немає облікового запису, телеметрії та реклами, а розробник не може прочитати ваші нотатки.",
    "Мікрофон використовується, лише поки ви записуєте. Записи перетворюються на текст на пристрої й залишають його, лише якщо ви ними поділитеся або ввімкнете синхронізацію.",
    "Якщо ви ввімкнете синхронізацію",
    "Синхронізація вимкнена, доки ви її не ввімкнете, окремо для кожного блокнота. Після цього зашифрована копія цього блокнота із зображеннями, ескізами та записами зберігається на моєму сервері, який працює в Cloudflare. Вона шифрується на вашому пристрої, і ключ мають лише ваші пристрої та ваш код відновлення. Ні я, ні Cloudflare не можемо прочитати ваші нотатки, назву блокнота чи назви ваших пристроїв.",
    "Що бачить сервер: випадкові номери ваших пристроїв і зашифрованих частин, розмір цих частин і час, коли щось надсилається або завантажується.",
    "Як і будь-який сайт, він бачить і вашу інтернет-адресу, доки ви підключені. Я її не записую. Коли створюється нова копія, сервер приблизно добу пам'ятає адресу в оперативній пам'яті, щоб ніхто не міг завалити його копіями. З'єднання обслуговує Cloudflare, яка має власну політику конфіденційності.",
    "Ваші дані не продаються, не передаються іншим і не використовуються для реклами.",
    "Застосунок для Android виходить в інтернет лише для синхронізації та завантаження мовної моделі й лише після того, як ви ввімкнете перше або попросите друге. Під час встановлення застосунку сама система Android запитує в killernotes.net, чи можна відкривати посилання на цей сайт у застосунку.",
    "Копію на сервері можна видалити, коли ви вимикаєте синхронізацію. З кодом відновлення вона видаляється одразу. Без нього це триває 7 днів, і доти будь-який із ваших пристроїв може це зупинити. Якщо жоден із ваших пристроїв не синхронізується 12 місяців, копія видаляється сама. Без синхронізації я не маю нічого із застосунку."
  ],
  "kk": [
    "Бұл саясат Steve the Killer жасаған Android, Windows және Linux жүйелеріне арналған KillerNotes қолданбасына қатысты. Қолданбада тіркелгі, телеметрия және жарнама жоқ, ал әзірлеуші жазбаларыңызды оқи алмайды.",
    "Микрофон тек сіз дыбыс жазып жатқанда қолданылады. Дыбыс жазбалары құрылғының өзінде мәтінге айналады және оларды бөліссеңіз немесе синхрондауды қоссаңыз ғана құрылғыдан шығады.",
    "Синхрондауды қоссаңыз",
    "Синхрондау әр дәптер үшін бөлек қосылады және өзіңіз қоспайынша өшірулі тұрады. Қосқаннан кейін сол дәптердің суреттері, нобайлары мен дыбыс жазбалары бар шифрланған көшірмесі Cloudflare жүйесінде жұмыс істейтін менің серверімде сақталады. Ол құрылғыңызда шифрланады, ал кілт тек құрылғыларыңыз бен қалпына келтіру кодыңызда болады. Жазбаларыңызды, дәптердің атын және құрылғыларыңыздың аттарын мен де, Cloudflare де оқи алмаймыз.",
    "Сервер көре алатын нәрселер: құрылғыларыңыз бен шифрланған бөліктердің кездейсоқ нөмірлері, бөліктердің көлемі және бірдеңенің қашан жіберілгені немесе алынғаны.",
    "Кез келген веб-сайт сияқты, ол қосылып тұрған кезде интернет мекенжайыңызды да көреді. Мен оны жазып алмаймын. Жаңа көшірме жасалғанда, ешкім серверді көшірмелермен толтырып тастамауы үшін, сервер мекенжайды шамамен бір тәулік жадында сақтайды. Байланысты Cloudflare қамтамасыз етеді, оның өз құпиялық саясаты бар.",
    "Деректеріңіз сатылмайды, ешкіммен бөлісілмейді және жарнамаға пайдаланылмайды.",
    "Android қолданбасы интернетке тек синхрондау және сөйлеу моделі үшін, тек біріншісін қосқаныңыздан немесе екіншісін сұрағаныңыздан кейін ғана қосылады. Қолданба орнатылғанда Android жүйесінің өзі killernotes.net сайтынан оған апаратын сілтемелерді қолданбада ашуға бола ма деп сұрайды.",
    "Синхрондауды өшіргенде сервердегі көшірмені жоя аласыз. Қалпына келтіру кодымен ол бірден жойылады. Кодсыз бұған 7 күн кетеді, оған дейін кез келген құрылғыңыз мұны тоқтата алады. Құрылғыларыңыздың бірде-біреуі 12 ай бойы синхрондалмаса, көшірме өздігінен жойылады. Синхрондаусыз менде қолданбадан ештеңе болмайды."
  ],
  "vi": [
    "Chính sách này áp dụng cho KillerNotes trên Android, Windows và Linux, do Steve the Killer tạo ra. Ứng dụng không có tài khoản, không đo từ xa và không quảng cáo, và nhà phát triển không thể đọc ghi chú của bạn.",
    "Micrô chỉ được dùng khi bạn đang ghi âm. Bản ghi âm được chuyển thành văn bản ngay trên thiết bị và chỉ rời khỏi đó nếu bạn chia sẻ hoặc bật đồng bộ.",
    "Nếu bạn bật đồng bộ",
    "Đồng bộ tắt cho đến khi bạn bật, riêng cho từng sổ tay. Khi đó, một bản sao được mã hóa của sổ tay ấy, cùng hình ảnh, bản phác thảo và bản ghi âm, được lưu trên máy chủ của tôi, chạy tại Cloudflare. Bản sao được mã hóa trên thiết bị của bạn, và chỉ các thiết bị và mã khôi phục của bạn mới có khóa. Cả tôi lẫn Cloudflare đều không thể đọc ghi chú, tên sổ tay hay tên thiết bị của bạn.",
    "Những gì máy chủ thấy được: các số ngẫu nhiên cho thiết bị của bạn và cho các phần đã mã hóa, kích thước của các phần đó, và thời điểm có gì đó được gửi hoặc tải về.",
    "Như mọi trang web, máy chủ cũng thấy địa chỉ Internet của bạn khi bạn đang kết nối. Tôi không ghi lại địa chỉ đó. Khi một bản sao mới được tạo, máy chủ nhớ địa chỉ trong bộ nhớ khoảng một ngày, để không ai có thể làm nó ngập trong các bản sao. Cloudflare xử lý kết nối và có chính sách quyền riêng tư riêng.",
    "Dữ liệu của bạn không bị bán, không bị chia sẻ và không được dùng cho quảng cáo.",
    "Ứng dụng Android chỉ kết nối Internet để đồng bộ và để tải mô hình giọng nói, và chỉ sau khi bạn bật đồng bộ hoặc yêu cầu mô hình. Khi ứng dụng được cài đặt, chính Android hỏi killernotes.net xem các liên kết đến trang đó có được mở trong ứng dụng hay không.",
    "Bạn có thể xóa bản sao trên máy chủ khi tắt đồng bộ. Với mã khôi phục, bản sao bị xóa ngay. Nếu không có mã, việc này mất 7 ngày, và trong thời gian đó bất kỳ thiết bị nào của bạn cũng có thể dừng lại. Nếu trong 12 tháng không có thiết bị nào của bạn đồng bộ, bản sao sẽ tự bị xóa. Khi không đồng bộ, tôi không có gì từ ứng dụng."
  ],
  "id": [
    "Kebijakan ini berlaku untuk KillerNotes di Android, Windows, dan Linux, buatan Steve the Killer. Aplikasi ini tidak memiliki akun, telemetri, atau iklan, dan pengembangnya tidak dapat membaca catatan Anda.",
    "Mikrofon hanya dipakai saat Anda merekam. Rekaman diubah menjadi teks di perangkat dan hanya keluar dari perangkat jika Anda membagikannya atau mengaktifkan sinkronisasi.",
    "Jika Anda mengaktifkan sinkronisasi",
    "Sinkronisasi mati sampai Anda mengaktifkannya, untuk setiap buku catatan secara terpisah. Setelah itu, salinan terenkripsi dari buku catatan tersebut, beserta gambar, sketsa, dan rekamannya, disimpan di server saya, yang berjalan di Cloudflare. Salinan itu dienkripsi di perangkat Anda, dan hanya perangkat serta kode pemulihan Anda yang memiliki kuncinya. Baik saya maupun Cloudflare tidak dapat membaca catatan, nama buku catatan, atau nama perangkat Anda.",
    "Yang dapat dilihat server: nomor acak untuk perangkat Anda dan untuk bagian yang terenkripsi, ukuran bagian tersebut, dan kapan sesuatu dikirim atau diambil.",
    "Seperti setiap situs web, server juga melihat alamat internet Anda selama Anda terhubung. Saya tidak mencatatnya. Saat salinan baru dibuat, server mengingat alamat itu di memori selama sekitar satu hari, agar tidak ada yang dapat membanjirinya dengan salinan. Cloudflare menangani koneksi dan memiliki kebijakan privasinya sendiri.",
    "Data Anda tidak dijual, dibagikan, atau digunakan untuk iklan.",
    "Aplikasi Android hanya terhubung ke internet untuk sinkronisasi dan untuk model ucapan, dan hanya setelah Anda mengaktifkan yang satu atau meminta yang lain. Saat aplikasi dipasang, Android sendiri bertanya kepada killernotes.net apakah tautan ke situs itu boleh dibuka di aplikasi.",
    "Anda dapat menghapus salinan di server saat mematikan sinkronisasi. Dengan kode pemulihan, salinan langsung dihapus. Tanpa kode itu, prosesnya memakan waktu 7 hari, dan sampai saat itu perangkat Anda yang mana pun dapat menghentikannya. Jika tidak ada perangkat Anda yang menyinkronkan selama 12 bulan, salinan terhapus dengan sendirinya. Tanpa sinkronisasi, saya tidak memiliki apa pun dari aplikasi."
  ],
  "ja": [
    "このポリシーは、Steve the Killer が開発した Android、Windows、Linux 版の KillerNotes に適用されます。アプリにはアカウント、テレメトリ、広告がなく、開発者がノートを読むことはできません。",
    "マイクは録音中にのみ使用されます。録音はデバイス上で文字に変換され、共有するか同期をオンにした場合にのみデバイスの外に出ます。",
    "同期をオンにした場合",
    "同期は、ノートブックごとに、オンにするまで無効です。オンにすると、そのノートブックの暗号化されたコピーが、画像、スケッチ、録音とともに、Cloudflare で動作する私のサーバーに保存されます。暗号化はあなたのデバイス上で行われ、鍵を持つのはあなたのデバイスと復元コードだけです。ノート、ノートブックの名前、デバイスの名前は、私にも Cloudflare にも読めません。",
    "サーバーに見えるもの: デバイスと暗号化されたデータに付けられたランダムな番号、データの大きさ、送受信の時刻。",
    "ほかのウェブサイトと同じように、接続中はあなたのインターネットアドレスも見えます。私はそれを記録しません。新しいコピーが作られると、大量のコピーを送りつけられないように、サーバーはアドレスを約 1 日間メモリに保持します。接続は Cloudflare が処理し、Cloudflare 独自のプライバシーポリシーがあります。",
    "データが販売、共有、広告に使用されることはありません。",
    "Android 版がインターネットに接続するのは同期と音声モデルのためだけで、同期をオンにした後か、モデルを要求した後に限られます。アプリのインストール時には、Android 自体が killernotes.net に、このサイトへのリンクをアプリで開いてよいかを問い合わせます。",
    "同期をオフにするときに、サーバー上のコピーを削除できます。復元コードがあれば、すぐに削除されます。ない場合は 7 日かかり、それまではどのデバイスからでも中止できます。12 か月間どのデバイスも同期しないと、コピーは自動的に削除されます。同期を使わない場合、アプリのデータが私のもとに届くことはありません。"
  ],
  "ko": [
    "이 방침은 Steve the Killer가 만든 Android, Windows, Linux용 KillerNotes에 적용됩니다. 앱에는 계정, 원격 분석, 광고가 없으며 개발자는 사용자의 메모를 읽을 수 없습니다.",
    "마이크는 녹음하는 동안에만 사용됩니다. 녹음은 기기에서 텍스트로 변환되며, 공유하거나 동기화를 켠 경우에만 기기 밖으로 나갑니다.",
    "동기화를 켜는 경우",
    "동기화는 직접 켜기 전까지 꺼져 있으며, 메모장마다 따로 켭니다. 켜면 그 메모장의 암호화된 사본이 이미지, 스케치, 녹음과 함께 Cloudflare에서 실행되는 제 서버에 보관됩니다. 암호화는 사용자의 기기에서 이루어지고, 키는 사용자의 기기와 복구 코드에만 있습니다. 메모, 메모장 이름, 기기 이름은 저도 Cloudflare도 읽을 수 없습니다.",
    "서버가 볼 수 있는 것: 기기와 암호화된 조각에 붙은 임의의 번호, 조각의 크기, 무언가를 보내거나 받은 시각.",
    "다른 웹사이트와 마찬가지로 연결되어 있는 동안 사용자의 인터넷 주소도 봅니다. 저는 그 주소를 기록하지 않습니다. 새 사본이 만들어지면 누구도 사본을 마구 보내지 못하도록 서버가 주소를 약 하루 동안 메모리에 기억합니다. 연결은 Cloudflare가 처리하며, Cloudflare에는 자체 개인정보 처리방침이 있습니다.",
    "사용자의 데이터는 판매되거나 공유되거나 광고에 사용되지 않습니다.",
    "Android 앱은 동기화와 음성 모델을 위해서만, 그리고 동기화를 켜거나 모델을 요청한 뒤에만 인터넷에 연결합니다. 앱을 설치할 때는 Android가 직접 killernotes.net에 이 사이트의 링크를 앱에서 열어도 되는지 묻습니다.",
    "동기화를 끌 때 서버의 사본을 삭제할 수 있습니다. 복구 코드가 있으면 바로 삭제됩니다. 없으면 7일이 걸리며, 그때까지는 사용자의 어느 기기에서든 중단할 수 있습니다. 12개월 동안 어느 기기도 동기화하지 않으면 사본은 저절로 삭제됩니다. 동기화를 쓰지 않으면 저에게는 앱에서 온 것이 아무것도 없습니다."
  ],
  "zh-cn": [
    "本政策适用于由 Steve the Killer 开发的 Android、Windows 和 Linux 版 KillerNotes。应用没有账户、遥测和广告，开发者无法读取您的笔记。",
    "麦克风仅在您录音时使用。录音在设备上转换为文字，只有在您分享录音或打开同步时才会离开设备。",
    "如果您打开同步",
    "同步默认关闭，每个笔记本由您单独打开。打开后，该笔记本的加密副本连同其中的图片、草图和录音会保存在我的服务器上，服务器运行在 Cloudflare。副本在您的设备上加密，只有您的设备和恢复码拥有密钥。我和 Cloudflare 都无法读取您的笔记、笔记本名称或设备名称。",
    "服务器能看到的内容：您的设备和加密片段的随机编号、片段的大小，以及发送或获取的时间。",
    "和所有网站一样，在您连接期间，它也能看到您的互联网地址。我不会记录它。创建新副本时，服务器会在内存中记住该地址约一天，以防有人用大量副本淹没它。连接由 Cloudflare 处理，它有自己的隐私政策。",
    "您的数据不会被出售、共享或用于广告。",
    "Android 应用只为同步和语音模型联网，而且只在您打开同步或要求下载模型之后。安装应用时，Android 系统本身会询问 killernotes.net，指向该网站的链接是否可以在应用中打开。",
    "关闭同步时，您可以删除服务器上的副本。有恢复码时会立即删除。没有恢复码则需要 7 天，在此之前您的任何一台设备都可以阻止删除。如果您的设备连续 12 个月都没有同步，副本会自动删除。不使用同步时，我没有来自应用的任何内容。"
  ],
  "zh": [
    "本政策適用於由 Steve the Killer 開發的 Android、Windows 和 Linux 版 KillerNotes。應用程式沒有帳號、遙測和廣告，開發者無法讀取您的筆記。",
    "麥克風只在您錄音時使用。錄音會在裝置上轉換成文字，只有在您分享錄音或開啟同步時才會離開裝置。",
    "如果您開啟同步",
    "同步預設關閉，每本筆記本由您個別開啟。開啟後，該筆記本的加密複本連同其中的圖片、草圖和錄音會保存在我的伺服器上，伺服器在 Cloudflare 執行。複本在您的裝置上加密，只有您的裝置和復原碼擁有金鑰。我和 Cloudflare 都無法讀取您的筆記、筆記本名稱或裝置名稱。",
    "伺服器能看到的內容：您的裝置和加密片段的隨機編號、片段的大小，以及傳送或取得的時間。",
    "和所有網站一樣，在您連線期間，它也能看到您的網際網路位址。我不會記錄它。建立新複本時，伺服器會在記憶體中記住該位址約一天，以防有人用大量複本淹沒它。連線由 Cloudflare 處理，它有自己的隱私權政策。",
    "您的資料不會被出售、分享或用於廣告。",
    "Android 應用程式只為同步和語音模型連上網際網路，而且只在您開啟同步或要求下載模型之後。安裝應用程式時，Android 系統本身會詢問 killernotes.net，指向該網站的連結是否可以在應用程式中開啟。",
    "關閉同步時，您可以刪除伺服器上的複本。有復原碼時會立即刪除。沒有復原碼則需要 7 天，在此之前您的任何一部裝置都可以阻止刪除。如果您的裝置連續 12 個月都沒有同步，複本會自動刪除。不使用同步時，我沒有來自應用程式的任何內容。"
  ],
  "bn": [
    "এই নীতি Steve the Killer-এর তৈরি Android, Windows ও Linux-এর KillerNotes-এর জন্য প্রযোজ্য। অ্যাপে কোনো অ্যাকাউন্ট, টেলিমেট্রি বা বিজ্ঞাপন নেই, এবং এর ডেভেলপার আপনার নোট পড়তে পারেন না।",
    "মাইক্রোফোন শুধু আপনি রেকর্ড করার সময় ব্যবহৃত হয়। রেকর্ডিং ডিভাইসেই লেখায় রূপান্তরিত হয়, আর আপনি শেয়ার করলে বা সিঙ্ক চালু করলে তবেই ডিভাইসের বাইরে যায়।",
    "সিঙ্ক চালু করলে",
    "প্রতিটি নোটবুকের জন্য আলাদাভাবে, আপনি চালু না করা পর্যন্ত সিঙ্ক বন্ধ থাকে। চালু করলে ছবি, স্কেচ ও রেকর্ডিংসহ সেই নোটবুকের একটি এনক্রিপ্ট করা কপি আমার সার্ভারে রাখা হয়, যা Cloudflare-এ চলে। এটি আপনার ডিভাইসে এনক্রিপ্ট হয়, আর চাবি থাকে শুধু আপনার ডিভাইস ও রিকভারি কোডের কাছে। আপনার নোট, নোটবুকের নাম বা ডিভাইসের নাম আমি বা Cloudflare কেউই পড়তে পারি না।",
    "সার্ভার যা দেখতে পায়: আপনার ডিভাইস ও এনক্রিপ্ট করা অংশগুলোর এলোমেলো নম্বর, অংশগুলো কত বড়, আর কখন কিছু পাঠানো বা আনা হয়।",
    "সব ওয়েবসাইটের মতো, সংযুক্ত থাকার সময় এটি আপনার ইন্টারনেট ঠিকানাও দেখে। আমি সেটি লিখে রাখি না। নতুন কপি তৈরি হলে সার্ভার প্রায় এক দিন ঠিকানাটি মেমোরিতে মনে রাখে, যাতে কেউ কপি দিয়ে সার্ভার ভরিয়ে ফেলতে না পারে। সংযোগটি Cloudflare সামলায়, আর তাদের নিজস্ব গোপনীয়তা নীতি আছে।",
    "আপনার ডেটা বিক্রি বা শেয়ার করা হয় না, বিজ্ঞাপনেও ব্যবহার করা হয় না।",
    "Android অ্যাপটি শুধু সিঙ্ক ও স্পিচ মডেলের জন্য অনলাইনে যায়, আর তা আপনি সিঙ্ক চালু করার বা মডেল চাওয়ার পরেই। অ্যাপ ইনস্টল হওয়ার সময় Android নিজেই killernotes.net-কে জিজ্ঞাসা করে, এই সাইটের লিঙ্ক অ্যাপে খোলা যাবে কি না।",
    "সিঙ্ক বন্ধ করার সময় আপনি সার্ভারের কপিটি মুছে ফেলতে পারেন। রিকভারি কোড থাকলে সেটি সঙ্গে সঙ্গে মুছে যায়। কোড ছাড়া ৭ দিন লাগে, আর ততদিন আপনার যেকোনো ডিভাইস তা থামাতে পারে। ১২ মাস ধরে আপনার কোনো ডিভাইস সিঙ্ক না হলে কপিটি নিজে থেকেই মুছে যায়। সিঙ্ক ছাড়া আমার কাছে অ্যাপের কিছুই থাকে না।"
  ],
  "hi": [
    "यह नीति Steve the Killer के बनाए Android, Windows और Linux के KillerNotes पर लागू होती है। ऐप में कोई खाता, टेलीमेट्री या विज्ञापन नहीं है, और इसके डेवलपर आपके नोट नहीं पढ़ सकते।",
    "माइक्रोफ़ोन केवल आपके रिकॉर्ड करते समय इस्तेमाल होता है। रिकॉर्डिंग डिवाइस पर ही टेक्स्ट में बदलती है, और डिवाइस से बाहर तभी जाती है जब आप उसे साझा करें या सिंक चालू करें।",
    "अगर आप सिंक चालू करते हैं",
    "सिंक तब तक बंद रहता है जब तक आप उसे चालू न करें, हर नोटबुक के लिए अलग से। उसके बाद उस नोटबुक की एक एन्क्रिप्टेड कॉपी, उसके चित्रों, स्केच और रिकॉर्डिंग के साथ, मेरे सर्वर पर रखी जाती है, जो Cloudflare पर चलता है। वह आपके डिवाइस पर एन्क्रिप्ट होती है, और कुंजी सिर्फ़ आपके डिवाइस और आपके रिकवरी कोड के पास होती है। आपके नोट, नोटबुक का नाम या आपके डिवाइस के नाम पढ़ना न मेरे लिए संभव है, न Cloudflare के लिए।",
    "सर्वर क्या देख सकता है: आपके डिवाइस और एन्क्रिप्टेड हिस्सों के रैंडम नंबर, हिस्सों का आकार, और कब कुछ भेजा या लाया जाता है।",
    "हर वेबसाइट की तरह, कनेक्ट रहने के दौरान यह आपका इंटरनेट पता भी देखता है। मेरी ओर से उसका कोई रिकॉर्ड नहीं रखा जाता। जब नई कॉपी बनती है, तो सर्वर उस पते को लगभग एक दिन तक मेमोरी में याद रखता है, ताकि कोई उसे कॉपियों से भर न सके। कनेक्शन Cloudflare सँभालता है, और उसकी अपनी गोपनीयता नीति है।",
    "आपका डेटा न बेचा जाता है, न साझा किया जाता है, न विज्ञापनों के लिए इस्तेमाल होता है।",
    "Android ऐप सिर्फ़ सिंक और स्पीच मॉडल के लिए ऑनलाइन जाता है, और वह भी आपके सिंक चालू करने या मॉडल माँगने के बाद ही। ऐप इंस्टॉल होने पर Android ख़ुद killernotes.net से पूछता है कि उस साइट के लिंक ऐप में खुल सकते हैं या नहीं।",
    "सिंक बंद करते समय आप सर्वर पर रखी कॉपी हटा सकते हैं। रिकवरी कोड के साथ वह तुरंत हट जाती है। उसके बिना 7 दिन लगते हैं, और तब तक आपका कोई भी डिवाइस इसे रोक सकता है। अगर 12 महीनों तक आपका कोई भी डिवाइस सिंक नहीं होता, तो कॉपी अपने आप हट जाती है। सिंक के बिना मेरे पास ऐप का कुछ भी नहीं होता।"
  ],
  "ar": [
    "تنطبق هذه السياسة على KillerNotes لأنظمة Android وWindows وLinux، من تطوير Steve the Killer. لا يحتوي التطبيق على حساب أو قياس عن بُعد أو إعلانات، ولا يستطيع مطوّره قراءة ملاحظاتك.",
    "لا يُستخدم الميكروفون إلا أثناء التسجيل. وتُحوَّل التسجيلات إلى نص على الجهاز، ولا تغادره إلا إذا شاركتها أو شغّلت المزامنة.",
    "إذا شغّلت المزامنة",
    "تبقى المزامنة متوقفة حتى تشغّلها، لكل دفتر على حدة. بعد ذلك تُحفظ نسخة مشفّرة من ذلك الدفتر، مع صوره ورسوماته وتسجيلاته، على خادمي الذي يعمل لدى Cloudflare. يجري تشفيرها على جهازك، ولا يملك المفتاح إلا أجهزتك ورمز الاسترداد. لا أستطيع أنا ولا Cloudflare قراءة ملاحظاتك أو اسم الدفتر أو أسماء أجهزتك.",
    "ما يستطيع الخادم رؤيته: أرقام عشوائية لأجهزتك وللأجزاء المشفّرة، وحجم هذه الأجزاء، ووقت إرسال شيء أو جلبه.",
    "وككل موقع ويب، يرى أيضًا عنوانك على الإنترنت أثناء اتصالك. أنا لا أسجّله. عند إنشاء نسخة جديدة، يتذكر الخادم العنوان في الذاكرة لمدة يوم تقريبًا، حتى لا يستطيع أحد إغراقه بالنسخ. تتولى Cloudflare الاتصال ولها سياسة خصوصية خاصة بها.",
    "لا تُباع بياناتك ولا تُشارَك ولا تُستخدم للإعلانات.",
    "لا يتصل تطبيق Android بالإنترنت إلا للمزامنة ولنموذج الكلام، وبعد أن تشغّل المزامنة أو تطلب النموذج فقط. عند تثبيت التطبيق، يسأل نظام Android نفسه killernotes.net إن كان يمكن فتح روابط هذا الموقع في التطبيق.",
    "يمكنك حذف النسخة الموجودة على الخادم عند إيقاف المزامنة. مع رمز الاسترداد تُحذف فورًا. وبدونه يستغرق الأمر 7 أيام، ويستطيع أي من أجهزتك إيقاف ذلك حتى حينها. إذا لم يتزامن أي جهاز من أجهزتك لمدة 12 شهرًا، تُحذف النسخة تلقائيًا. وبدون المزامنة لا يوجد لدي أي شيء من التطبيق."
  ],
  "he": [
    "מדיניות זו חלה על KillerNotes ל-Android, ל-Windows ול-Linux, מאת Steve the Killer. באפליקציה אין חשבון, אין טלמטריה ואין פרסומות, ולמפתח אין אפשרות לקרוא את ההערות שלכם.",
    "המיקרופון פועל רק בזמן שאתם מקליטים. ההקלטות מומרות לטקסט במכשיר, ויוצאות ממנו רק אם אתם משתפים אותן או מפעילים סנכרון.",
    "אם מפעילים סנכרון",
    "הסנכרון כבוי עד שמפעילים אותו, לכל מחברת בנפרד. לאחר מכן עותק מוצפן של אותה מחברת, עם התמונות, השרטוטים וההקלטות שבה, נשמר בשרת שלי, שפועל אצל Cloudflare. ההצפנה נעשית במכשיר שלכם, והמפתח נמצא רק במכשירים שלכם ובקוד השחזור שלכם. לא לי ולא ל-Cloudflare יש אפשרות לקרוא את ההערות שלכם, את שם המחברת או את שמות המכשירים שלכם.",
    "מה השרת יכול לראות: מספרים אקראיים של המכשירים שלכם ושל החלקים המוצפנים, מה גודל החלקים, ומתי משהו נשלח או התקבל.",
    "כמו כל אתר, הוא רואה גם את כתובת האינטרנט שלכם בזמן החיבור. הכתובת לא נרשמת אצלי. כשנוצר עותק חדש, השרת זוכר את הכתובת בזיכרון במשך יום בערך, כדי שאיש לא יוכל להציף אותו בעותקים. Cloudflare מטפלת בחיבור, ויש לה מדיניות פרטיות משלה.",
    "הנתונים שלכם לא נמכרים, לא משותפים ולא משמשים לפרסומות.",
    "האפליקציה ל-Android מתחברת לאינטרנט רק לצורך סנכרון ומודל דיבור, ורק אחרי שהפעלתם את הסנכרון או ביקשתם את המודל. בזמן התקנת האפליקציה, Android עצמה שואלת את killernotes.net אם קישורים לאתר יכולים להיפתח באפליקציה.",
    "אפשר למחוק את העותק שבשרת כשמכבים את הסנכרון. עם קוד השחזור הוא נמחק מיד. בלעדיו זה לוקח 7 ימים, ועד אז כל אחד מהמכשירים שלכם יכול לעצור את המחיקה. אם אף אחד מהמכשירים שלכם לא יסתנכרן במשך 12 חודשים, העותק יימחק מעצמו. בלי סנכרון אין לי שום דבר מהאפליקציה."
  ],
  "fa": [
    "این سیاست برای KillerNotes در Android، Windows و Linux، ساختهٔ Steve the Killer، است. برنامه حساب کاربری، تله‌متری و تبلیغ ندارد و سازندهٔ آن نمی‌تواند یادداشت‌های شما را بخواند.",
    "میکروفون فقط هنگام ضبط کردن شما استفاده می‌شود. ضبط‌ها در خود دستگاه به متن تبدیل می‌شوند و فقط وقتی از آن بیرون می‌روند که آن‌ها را هم‌رسانی کنید یا همگام‌سازی را روشن کنید.",
    "اگر همگام‌سازی را روشن کنید",
    "همگام‌سازی تا وقتی روشنش نکنید خاموش است، برای هر دفترچه جداگانه. پس از آن، یک رونوشت رمزگذاری‌شده از آن دفترچه، با تصویرها، طرح‌ها و ضبط‌هایش، روی سرور من نگه‌داری می‌شود که نزد Cloudflare اجرا می‌شود. رمزگذاری روی دستگاه شما انجام می‌شود و کلید فقط در دستگاه‌های شما و کد بازیابی‌تان است. نه من و نه Cloudflare نمی‌توانیم یادداشت‌ها، نام دفترچه یا نام دستگاه‌های شما را بخوانیم.",
    "آنچه سرور می‌تواند ببیند: شماره‌های تصادفی برای دستگاه‌های شما و برای تکه‌های رمزگذاری‌شده، اندازهٔ تکه‌ها، و اینکه چه وقت چیزی فرستاده یا گرفته می‌شود.",
    "مانند هر وب‌سایتی، تا وقتی وصل هستید نشانی اینترنتی شما را هم می‌بیند. من آن را ثبت نمی‌کنم. وقتی رونوشت تازه‌ای ساخته می‌شود، سرور نشانی را حدود یک روز در حافظه نگه می‌دارد تا کسی نتواند آن را با رونوشت‌ها پر کند. اتصال را Cloudflare انجام می‌دهد که سیاست حریم خصوصی خودش را دارد.",
    "داده‌های شما فروخته نمی‌شود، با کسی به اشتراک گذاشته نمی‌شود و برای تبلیغ به کار نمی‌رود.",
    "برنامهٔ Android فقط برای همگام‌سازی و مدل گفتار به اینترنت وصل می‌شود، و فقط پس از آنکه همگام‌سازی را روشن کنید یا مدل را بخواهید. هنگام نصب برنامه، خود Android از killernotes.net می‌پرسد که آیا پیوندهای آن می‌توانند در برنامه باز شوند.",
    "وقتی همگام‌سازی را خاموش می‌کنید می‌توانید رونوشت روی سرور را حذف کنید. با کد بازیابی بی‌درنگ حذف می‌شود. بدون آن 7 روز طول می‌کشد و تا آن وقت هر یک از دستگاه‌های شما می‌تواند جلوی آن را بگیرد. اگر هیچ‌کدام از دستگاه‌های شما 12 ماه همگام نشود، رونوشت خودبه‌خود حذف می‌شود. بدون همگام‌سازی، من هیچ چیزی از برنامه ندارم."
  ],
  "ur": [
    "یہ پالیسی Steve the Killer کے بنائے ہوئے Android، Windows اور Linux کے KillerNotes پر لاگو ہوتی ہے۔ ایپ میں کوئی اکاؤنٹ، ٹیلی میٹری یا اشتہار نہیں، اور اس کے ڈویلپر آپ کے نوٹس نہیں پڑھ سکتے۔",
    "مائیکروفون صرف آپ کے ریکارڈ کرتے وقت استعمال ہوتا ہے۔ ریکارڈنگز ڈیوائس پر ہی متن میں بدلتی ہیں، اور ڈیوائس سے باہر تبھی جاتی ہیں جب آپ انہیں شیئر کریں یا مطابقت پذیری آن کریں۔",
    "اگر آپ مطابقت پذیری آن کریں",
    "جب تک آپ آن نہ کریں مطابقت پذیری بند رہتی ہے، ہر نوٹ بک کے لیے الگ الگ۔ اس کے بعد اس نوٹ بک کی ایک انکرپٹڈ کاپی، اس کی تصاویر، خاکوں اور ریکارڈنگز کے ساتھ، میرے سرور پر رکھی جاتی ہے، جو Cloudflare پر چلتا ہے۔ یہ آپ کی ڈیوائس پر انکرپٹ ہوتی ہے، اور کلید صرف آپ کی ڈیوائسز اور آپ کے ریکوری کوڈ کے پاس ہوتی ہے۔ آپ کے نوٹس، نوٹ بک کا نام یا آپ کی ڈیوائسز کے نام پڑھنا نہ میرے لیے ممکن ہے، نہ Cloudflare کے لیے۔",
    "سرور کیا دیکھ سکتا ہے: آپ کی ڈیوائسز اور انکرپٹڈ حصوں کے بے ترتیب نمبر، حصوں کا سائز، اور یہ کہ کب کچھ بھیجا یا لایا جاتا ہے۔",
    "ہر ویب سائٹ کی طرح، کنکشن کے دوران یہ آپ کا انٹرنیٹ پتا بھی دیکھتا ہے۔ میری طرف سے اس کا کوئی ریکارڈ نہیں رکھا جاتا۔ جب نئی کاپی بنتی ہے تو سرور اس پتے کو تقریباً ایک دن تک میموری میں یاد رکھتا ہے، تاکہ کوئی اسے کاپیوں سے بھر نہ سکے۔ کنکشن Cloudflare سنبھالتا ہے، اور اس کی اپنی رازداری کی پالیسی ہے۔",
    "آپ کا ڈیٹا نہ بیچا جاتا ہے، نہ شیئر کیا جاتا ہے، نہ اشتہاروں کے لیے استعمال ہوتا ہے۔",
    "Android ایپ صرف مطابقت پذیری اور اسپیچ ماڈل کے لیے آن لائن جاتی ہے، اور وہ بھی صرف اس کے بعد جب آپ مطابقت پذیری آن کریں یا ماڈل مانگیں۔ ایپ انسٹال ہوتے وقت Android خود killernotes.net سے پوچھتا ہے کہ کیا اس سائٹ کے لنک ایپ میں کھل سکتے ہیں۔",
    "مطابقت پذیری بند کرتے وقت آپ سرور پر موجود کاپی حذف کر سکتے ہیں۔ ریکوری کوڈ کے ساتھ وہ فوراً حذف ہو جاتی ہے۔ اس کے بغیر 7 دن لگتے ہیں، اور تب تک آپ کی کوئی بھی ڈیوائس اسے روک سکتی ہے۔ اگر 12 مہینے تک آپ کی کوئی بھی ڈیوائس مطابقت پذیر نہ ہو تو کاپی خود بخود حذف ہو جاتی ہے۔ مطابقت پذیری کے بغیر میرے پاس ایپ کا کچھ نہیں ہوتا۔"
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
  });
}());
