// What the site says about sync, in every language. It loads after the other kn-i18n files. The English text is in the
// pages themselves.
(function () {
  var keys = ["sy_t", "sy_d", "sy_app", "sy_priv", "sy_and", "sy_h", "sy_h1", "sy_h2", "sy_h3", "sy_h4", "sy_h5", "sy_h6"];
  var texts = {
    "es": [
      "Lo mismo en todos tus dispositivos",
      "Activa la sincronización, escanea un código con el teléfono o escríbelo en otro ordenador, y todos muestran las mismas notas, imágenes y grabaciones. Está desactivada hasta que la actives y no necesita cuenta. Todo se cifra en tu dispositivo antes de enviarse, y solo tus dispositivos y tu código de recuperación pueden abrirlo. Yo no puedo leerlo.",
      "Sin cuenta y sin suscripción. La sincronización entre tus dispositivos va cifrada y está desactivada hasta que la actives.",
      "Las notas y el audio se quedan en local salvo que los exportes, los compartas o actives la sincronización, que antes los cifra. Sin cuenta, telemetría ni anuncios.",
      "Con la sincronización, ambos se mantienen iguales.",
      "Sincronización",
      "La sincronización mantiene igual un bloc de notas en tus ordenadores con Windows y Linux y en tus teléfonos Android. Se activa para cada bloc de notas por separado. El botón está junto al candado de la barra de título y, en el teléfono, junto al número de notas.",
      "<b>Añadir un dispositivo:</b> escanea el código con la cámara del teléfono, o abre la sincronización en el otro dispositivo y escríbelo. Un código funciona una vez y durante 10 minutos, y el dispositivo nuevo se confirma en el primero.",
      "<b>Guarda tu código de recuperación.</b> Con él lo recuperas todo si pierdes todos tus dispositivos. Sin ningún dispositivo y sin este código, nadie puede recuperar la copia del servidor, ni siquiera yo.",
      "Si dos dispositivos cambian la misma nota antes de sincronizarse, no se pierde nada. Cuando los dos textos no se pueden unir, recibes ambos. El orden que das a las notas al arrastrarlas y los grupos contraídos se quedan en cada dispositivo.",
      "Un bloc de notas puede ocupar hasta 2 GB en el servidor. En el teléfono, las imágenes y grabaciones esperan a la Wi-Fi salvo que permitas los datos móviles. Con KillerNotes cerrado, el teléfono busca cambios cada 15 minutos más o menos, pero no en un bloc de notas con contraseña.",
      "<b>Quitar</b> saca un dispositivo. Desde entonces no recibe nada nuevo, y un teléfono elimina su copia la próxima vez que se sincroniza. <b>Desactivar</b> deja tus notas en el dispositivo. Si ninguno de tus dispositivos se sincroniza durante 12 meses, la copia del servidor se elimina."
    ],
    "fr": [
      "La même chose sur tous vos appareils",
      "Activez la synchronisation, scannez un code avec votre téléphone ou saisissez-le sur un autre ordinateur, et tous affichent les mêmes notes, images et enregistrements. Elle est désactivée tant que vous ne l'activez pas et ne demande aucun compte. Tout est chiffré sur votre appareil avant l'envoi, et seuls vos appareils et votre code de récupération peuvent l'ouvrir. Je ne peux pas le lire.",
      "Aucun compte, aucun abonnement. La synchronisation entre vos appareils est chiffrée, et désactivée tant que vous ne l'activez pas.",
      "Les notes et l'audio restent en local, sauf si vous les exportez, les partagez ou activez la synchronisation, qui les chiffre d'abord. Pas de compte, de télémétrie ni de publicité.",
      "Avec la synchronisation, les deux restent identiques.",
      "Synchronisation",
      "La synchronisation garde un bloc-notes identique sur vos ordinateurs Windows et Linux et vos téléphones Android. Vous l'activez pour chaque bloc-notes séparément. Le bouton se trouve à côté du cadenas dans la barre de titre et, sur un téléphone, à côté du nombre de notes.",
      "<b>Ajouter un appareil :</b> scannez le code avec l'appareil photo du téléphone, ou ouvrez la synchronisation sur l'autre appareil et saisissez-le. Un code fonctionne une fois, pendant 10 minutes, et vous confirmez le nouvel appareil sur le premier.",
      "<b>Sauvegardez votre code de récupération.</b> Il permet de tout retrouver si vous perdez tous vos appareils. Sans aucun appareil et sans ce code, personne ne peut récupérer la copie du serveur, pas même moi.",
      "Si deux appareils modifient la même note avant de se synchroniser, rien n'est perdu. Quand les deux textes ne peuvent pas être réunis, vous recevez les deux. L'ordre choisi en glissant les notes et les groupes repliés restent propres à chaque appareil.",
      "Un bloc-notes peut occuper jusqu'à 2 Go sur le serveur. Sur un téléphone, les images et les enregistrements attendent le Wi-Fi, sauf si vous autorisez les données mobiles. Quand KillerNotes est fermé, un téléphone cherche les modifications toutes les 15 minutes environ, mais pas dans un bloc-notes protégé par un mot de passe.",
      "<b>Retirer</b> exclut un appareil. Il ne reçoit plus rien de nouveau, et un téléphone supprime sa copie à la prochaine synchronisation. <b>Désactiver</b> garde vos notes sur l'appareil. Si aucun de vos appareils ne se synchronise pendant 12 mois, la copie du serveur est supprimée."
    ],
    "de": [
      "Dasselbe auf allen deinen Geräten",
      "Schalte die Synchronisierung ein, scanne einen Code mit dem Handy oder tippe ihn auf einem anderen Computer ein, und alle zeigen dieselben Notizen, Bilder und Aufnahmen. Sie ist aus, bis du sie einschaltest, und braucht kein Konto. Alles wird auf deinem Gerät verschlüsselt, bevor es gesendet wird, und nur deine Geräte und dein Wiederherstellungscode können es öffnen. Ich kann es nicht lesen.",
      "Kein Konto, kein Abo. Die Synchronisierung zwischen deinen Geräten ist verschlüsselt und aus, bis du sie einschaltest.",
      "Notizen und Audio bleiben lokal, solange du sie nicht exportierst, teilst oder die Synchronisierung einschaltest, die sie vorher verschlüsselt. Kein Konto, keine Telemetrie, keine Werbung.",
      "Mit der Synchronisierung bleiben beide gleich.",
      "Synchronisierung",
      "Die Synchronisierung hält ein Notizbuch auf deinen Computern mit Windows und Linux und deinen Android-Handys gleich. Du schaltest sie für jedes Notizbuch einzeln ein. Der Knopf ist neben dem Schloss in der Titelleiste und auf dem Handy neben der Anzahl der Notizen.",
      "<b>Gerät hinzufügen:</b> Scanne den Code mit der Kamera des Handys, oder öffne auf dem anderen Gerät die Synchronisierung und tippe ihn ein. Ein Code funktioniert einmal und 10 Minuten lang, und das neue Gerät bestätigst du auf dem ersten.",
      "<b>Sichere deinen Wiederherstellungscode.</b> Er bringt alles zurück, wenn du alle deine Geräte verlierst. Ohne ein Gerät oder diesen Code kann niemand die Kopie auf dem Server wiederherstellen, auch ich nicht.",
      "Wenn zwei Geräte dieselbe Notiz ändern, bevor sie synchronisieren, geht nichts verloren. Lassen sich die beiden Texte nicht zusammenführen, bekommst du beide. Die gezogene Reihenfolge der Notizen und zugeklappte Gruppen bleiben auf jedem Gerät für sich.",
      "Ein Notizbuch kann auf dem Server bis zu 2 GB belegen. Auf dem Handy warten Bilder und Aufnahmen auf WLAN, außer du erlaubst mobile Daten. Wenn KillerNotes geschlossen ist, sucht ein Handy etwa alle 15 Minuten nach Änderungen, aber nicht in einem Notizbuch mit Passwort.",
      "<b>Entfernen</b> nimmt ein Gerät heraus. Es bekommt dann nichts Neues mehr, und ein Handy löscht seine Kopie beim nächsten Synchronisieren. <b>Ausschalten</b> lässt deine Notizen auf dem Gerät. Wenn 12 Monate lang keines deiner Geräte synchronisiert, wird die Kopie auf dem Server gelöscht."
    ],
    "it": [
      "Lo stesso su tutti i tuoi dispositivi",
      "Attiva la sincronizzazione, scansiona un codice con il telefono o scrivilo su un altro computer, e tutti mostrano le stesse note, immagini e registrazioni. È disattivata finché non la attivi e non richiede un account. Tutto viene cifrato sul tuo dispositivo prima dell'invio, e solo i tuoi dispositivi e il tuo codice di recupero possono aprirlo. Io non posso leggerlo.",
      "Nessun account, nessun abbonamento. La sincronizzazione tra i tuoi dispositivi è cifrata, e disattivata finché non la attivi.",
      "Note e audio restano in locale a meno che tu non li esporti, li condivida o attivi la sincronizzazione, che prima li cifra. Nessun account, telemetria o pubblicità.",
      "Con la sincronizzazione restano uguali su entrambi.",
      "Sincronizzazione",
      "La sincronizzazione mantiene uguale un blocco note sui tuoi computer Windows e Linux e sui tuoi telefoni Android. Si attiva per ogni blocco note separatamente. Il pulsante è accanto al lucchetto nella barra del titolo e, sul telefono, accanto al numero di note.",
      "<b>Aggiungi un dispositivo:</b> scansiona il codice con la fotocamera del telefono, oppure apri la sincronizzazione sull'altro dispositivo e scrivilo. Un codice funziona una volta e per 10 minuti, e il nuovo dispositivo si conferma sul primo.",
      "<b>Salva il tuo codice di recupero.</b> Con questo codice recuperi tutto se perdi tutti i tuoi dispositivi. Senza un dispositivo o questo codice, nessuno può recuperare la copia sul server, nemmeno io.",
      "Se due dispositivi modificano la stessa nota prima di sincronizzarsi, non si perde nulla. Quando i due testi non si possono unire, li ricevi entrambi. L'ordine dato alle note trascinandole e i gruppi compressi restano su ogni dispositivo.",
      "Un blocco note può occupare fino a 2 GB sul server. Sul telefono, immagini e registrazioni aspettano il Wi-Fi, a meno che tu non consenta i dati mobili. Con KillerNotes chiuso, un telefono cerca le modifiche ogni 15 minuti circa, ma non in un blocco note con password.",
      "<b>Rimuovi</b> esclude un dispositivo. Da quel momento non riceve più niente di nuovo, e un telefono elimina la sua copia alla sincronizzazione successiva. <b>Disattiva</b> lascia le tue note sul dispositivo. Se nessuno dei tuoi dispositivi si sincronizza per 12 mesi, la copia sul server viene eliminata."
    ],
    "pt": [
      "O mesmo em todos os seus dispositivos",
      "Ative a sincronização, escaneie um código com o celular ou digite-o em outro computador, e todos mostram as mesmas notas, imagens e gravações. Ela fica desativada até você ativar e não precisa de conta. Tudo é criptografado no seu dispositivo antes do envio, e só os seus dispositivos e o seu código de recuperação podem abrir. Eu não posso ler.",
      "Sem conta e sem assinatura. A sincronização entre os seus dispositivos é criptografada e fica desativada até você ativar.",
      "Notas e áudio ficam no seu dispositivo, a menos que você os exporte, compartilhe ou ative a sincronização, que antes os criptografa. Sem conta, telemetria ou anúncios.",
      "Com a sincronização, os dois ficam iguais.",
      "Sincronização",
      "A sincronização mantém um bloco de notas igual nos seus computadores com Windows e Linux e nos seus celulares Android. Você a ativa para cada bloco de notas separadamente. O botão fica ao lado do cadeado na barra de título e, no celular, ao lado do número de notas.",
      "<b>Adicionar um dispositivo:</b> escaneie o código com a câmera do celular, ou abra a sincronização no outro dispositivo e digite-o. Um código funciona uma vez e por 10 minutos, e você confirma o novo dispositivo no primeiro.",
      "<b>Salve o seu código de recuperação.</b> Ele traz tudo de volta se você perder todos os seus dispositivos. Sem um dispositivo ou este código, ninguém consegue recuperar a cópia do servidor, nem eu.",
      "Se dois dispositivos mudarem a mesma nota antes de sincronizar, nada se perde. Quando os dois textos não podem ser unidos, você recebe ambos. A ordem em que você arrasta as notas e os grupos recolhidos ficam em cada dispositivo.",
      "Um bloco de notas pode usar até 2 GB no servidor. No celular, imagens e gravações esperam pelo Wi-Fi, a menos que você permita os dados móveis. Com o KillerNotes fechado, o celular procura alterações a cada 15 minutos mais ou menos, mas não em um bloco de notas com senha.",
      "<b>Remover</b> tira um dispositivo. A partir daí ele não recebe nada novo, e um celular exclui a cópia dele na próxima sincronização. <b>Desativar</b> mantém as suas notas no dispositivo. Se nenhum dos seus dispositivos sincronizar por 12 meses, a cópia no servidor é excluída."
    ],
    "nb": [
      "Det samme på alle enhetene dine",
      "Slå på synkronisering, skann en kode med telefonen eller skriv den inn på en annen datamaskin, og alle viser de samme notatene, bildene og opptakene. Den er av til du slår den på, og krever ingen konto. Alt krypteres på enheten din før det sendes, og bare enhetene dine og gjenopprettingskoden din kan åpne det. Jeg kan ikke lese det.",
      "Ingen konto og intet abonnement. Synkroniseringen mellom enhetene dine er kryptert, og av til du slår den på.",
      "Notater og lyd blir lokalt med mindre du eksporterer dem, deler dem eller slår på synkronisering, som krypterer dem først. Ingen konto, telemetri eller reklame.",
      "Med synkronisering er begge alltid like.",
      "Synkronisering",
      "Synkronisering holder en notatblokk lik på datamaskinene dine med Windows og Linux og Android-telefonene dine. Du slår den på for hver notatblokk for seg. Knappen er ved siden av låsen i tittellinjen, og ved siden av antall notater på en telefon.",
      "<b>Legg til en enhet:</b> skann koden med kameraet på telefonen, eller åpne synkronisering på den andre enheten og skriv den inn. En kode virker én gang og i 10 minutter, og du bekrefter den nye enheten på den første.",
      "<b>Lagre gjenopprettingskoden din.</b> Med den får du alt tilbake hvis du mister alle enhetene dine. Uten en enhet eller denne koden kan ingen gjenopprette kopien på serveren, ikke jeg heller.",
      "Hvis to enheter endrer det samme notatet før de synkroniserer, går ingenting tapt. Når de to tekstene ikke kan settes sammen, får du begge. Rekkefølgen du drar notater i og sammenslåtte grupper blir på hver enhet.",
      "En notatblokk kan bruke opptil 2 GB på serveren. På en telefon venter bilder og opptak på Wi-Fi, med mindre du tillater mobildata. Når KillerNotes er lukket, ser en telefon etter endringer omtrent hvert 15. minutt, men ikke i en notatblokk med passord.",
      "<b>Fjern</b> tar ut en enhet. Den får ikke noe nytt etter det, og en telefon sletter kopien sin neste gang den synkroniserer. <b>Slå av</b> beholder notatene på enheten. Hvis ingen av enhetene dine synkroniserer på 12 måneder, slettes kopien på serveren."
    ],
    "sv": [
      "Samma sak på alla dina enheter",
      "Slå på synkroniseringen, skanna en kod med mobilen eller skriv in den på en annan dator, så visar alla samma anteckningar, bilder och inspelningar. Den är av tills du slår på den och kräver inget konto. Allt krypteras på din enhet innan det skickas, och bara dina enheter och din återställningskod kan öppna det. Jag kan inte läsa det.",
      "Inget konto och ingen prenumeration. Synkroniseringen mellan dina enheter är krypterad, och av tills du slår på den.",
      "Anteckningar och ljud stannar lokalt om du inte exporterar dem, delar dem eller slår på synkroniseringen, som krypterar dem först. Inget konto, ingen telemetri och inga annonser.",
      "Med synkronisering är båda alltid lika.",
      "Synkronisering",
      "Synkroniseringen håller ett anteckningsblock likadant på dina datorer med Windows och Linux och dina Android-mobiler. Du slår på den för varje anteckningsblock för sig. Knappen finns bredvid låset i namnlisten, och bredvid antalet anteckningar i mobilen.",
      "<b>Lägg till en enhet:</b> skanna koden med mobilens kamera, eller öppna synkroniseringen på den andra enheten och skriv in den. En kod fungerar en gång och i 10 minuter, och du bekräftar den nya enheten på den första.",
      "<b>Spara din återställningskod.</b> Med den får du tillbaka allt om du förlorar alla dina enheter. Utan en enhet eller den här koden kan ingen återställa kopian på servern, inte ens jag.",
      "Om två enheter ändrar samma anteckning innan de synkroniserar går inget förlorat. När de två texterna inte kan slås ihop får du båda. Ordningen du drar anteckningar i och hopfällda grupper stannar på varje enhet.",
      "Ett anteckningsblock kan använda upp till 2 GB på servern. I mobilen väntar bilder och inspelningar på wifi, om du inte tillåter mobildata. När KillerNotes är stängt letar mobilen efter ändringar ungefär var 15:e minut, men inte i ett anteckningsblock med lösenord.",
      "<b>Ta bort</b> tar ut en enhet. Den får inget nytt efter det, och en mobil tar bort sin kopia nästa gång den synkroniserar. <b>Stäng av</b> behåller dina anteckningar på enheten. Om ingen av dina enheter synkroniseras på 12 månader tas kopian på servern bort."
    ],
    "pl": [
      "To samo na wszystkich twoich urządzeniach",
      "Włącz synchronizację, zeskanuj kod telefonem albo wpisz go na innym komputerze, a wszystkie pokażą te same notatki, obrazy i nagrania. Jest wyłączona, dopóki jej nie włączysz, i nie wymaga konta. Wszystko jest szyfrowane na twoim urządzeniu przed wysłaniem, a otworzyć to mogą tylko twoje urządzenia i twój kod odzyskiwania. Ja nie mogę tego odczytać.",
      "Bez konta i bez subskrypcji. Synchronizacja między twoimi urządzeniami jest szyfrowana i wyłączona, dopóki jej nie włączysz.",
      "Notatki i dźwięk zostają lokalnie, chyba że je wyeksportujesz, udostępnisz lub włączysz synchronizację, która najpierw je szyfruje. Bez konta, telemetrii i reklam.",
      "Z synchronizacją oba pozostają takie same.",
      "Synchronizacja",
      "Synchronizacja utrzymuje notatnik w tej samej postaci na twoich komputerach z Windows i Linuksem oraz telefonach z Androidem. Włączasz ją osobno dla każdego notatnika. Przycisk jest obok kłódki na pasku tytułu, a w telefonie obok liczby notatek.",
      "<b>Dodaj urządzenie:</b> zeskanuj kod aparatem telefonu albo otwórz synchronizację na drugim urządzeniu i go wpisz. Kod działa raz i przez 10 minut, a nowe urządzenie potwierdzasz na pierwszym.",
      "<b>Zapisz swój kod odzyskiwania.</b> Ten kod przywróci wszystko, jeśli stracisz wszystkie urządzenia. Bez urządzenia albo tego kodu nikt nie odzyska kopii z serwera, nawet ja.",
      "Jeśli dwa urządzenia zmienią tę samą notatkę przed synchronizacją, nic nie przepadnie. Gdy obu tekstów nie da się połączyć, dostaniesz oba. Kolejność ustawiona przeciąganiem notatek i zwinięte grupy pozostają na każdym urządzeniu osobno.",
      "Notatnik może zajmować na serwerze do 2 GB. W telefonie obrazy i nagrania czekają na Wi-Fi, chyba że zezwolisz na dane komórkowe. Gdy KillerNotes jest zamknięty, telefon szuka zmian mniej więcej co 15 minut, ale nie w notatniku z hasłem.",
      "<b>Usuń</b> odłącza urządzenie. Od tej chwili nie dostaje nic nowego, a telefon usuwa swoją kopię przy następnej synchronizacji. <b>Wyłącz</b> zostawia notatki na urządzeniu. Jeśli żadne z twoich urządzeń nie będzie się synchronizować przez 12 miesięcy, kopia na serwerze zostanie usunięta."
    ],
    "cs": [
      "Totéž ve všech vašich zařízeních",
      "Zapněte synchronizaci, naskenujte kód telefonem nebo ho napište na jiném počítači a všude uvidíte stejné poznámky, obrázky a nahrávky. Dokud ji nezapnete, je vypnutá, a nepotřebuje účet. Vše se před odesláním zašifruje ve vašem zařízení a otevřít to mohou jen vaše zařízení a váš kód pro obnovení. Já to přečíst neumím.",
      "Žádný účet, žádné předplatné. Synchronizace mezi vašimi zařízeními je šifrovaná, a dokud ji nezapnete, je vypnutá.",
      "Poznámky a zvuk zůstávají lokálně, pokud je neexportujete, nesdílíte nebo nezapnete synchronizaci, která je nejdřív zašifruje. Žádný účet, telemetrie ani reklamy.",
      "Se synchronizací zůstává obojí stejné.",
      "Synchronizace",
      "Synchronizace udržuje zápisník stejný ve vašich počítačích s Windows a Linuxem i v telefonech s Androidem. Zapíná se pro každý zápisník zvlášť. Tlačítko je vedle zámku v záhlaví okna a v telefonu vedle počtu poznámek.",
      "<b>Přidat zařízení:</b> naskenujte kód fotoaparátem telefonu, nebo otevřete synchronizaci v druhém zařízení a napište ho. Kód funguje jednou a po dobu 10 minut a nové zařízení potvrdíte na tom prvním.",
      "<b>Uložte si kód pro obnovení.</b> Pokud přijdete o všechna zařízení, tento kód vám všechno vrátí. Bez zařízení nebo tohoto kódu nemůže kopii na serveru obnovit nikdo, ani já.",
      "Když dvě zařízení změní stejnou poznámku dřív, než se synchronizují, nic se neztratí. Pokud oba texty nejde spojit, dostanete oba. Pořadí poznámek nastavené přetažením a sbalené skupiny zůstávají v každém zařízení zvlášť.",
      "Zápisník může na serveru zabrat až 2 GB. V telefonu čekají obrázky a nahrávky na Wi-Fi, pokud nepovolíte mobilní data. Když je KillerNotes zavřený, telefon hledá změny zhruba každých 15 minut, ale ne v zápisníku s heslem.",
      "<b>Odebrat</b> vyřadí zařízení. Od té chvíle nedostane nic nového a telefon svou kopii při příští synchronizaci smaže. <b>Vypnout</b> ponechá poznámky v zařízení. Pokud se žádné z vašich zařízení nesynchronizuje po dobu 12 měsíců, kopie na serveru se smaže."
    ],
    "hu": [
      "Ugyanaz minden eszközén",
      "Kapcsolja be a szinkronizálást, olvasson be egy kódot a telefonjával, vagy írja be egy másik számítógépen, és mindegyik ugyanazokat a jegyzeteket, képeket és felvételeket mutatja. Ki van kapcsolva, amíg be nem kapcsolja, és nem kell hozzá fiók. Minden titkosítva van az eszközén, mielőtt elküldené, és csak az eszközei és a helyreállítási kódja tudja megnyitni. Én nem tudom elolvasni.",
      "Nincs fiók, nincs előfizetés. Az eszközei közötti szinkronizálás titkosított, és ki van kapcsolva, amíg be nem kapcsolja.",
      "A jegyzetek és hangok helyben maradnak, hacsak nem exportálja vagy osztja meg őket, vagy nem kapcsolja be a szinkronizálást, amely előbb titkosítja őket. Nincs fiók, telemetria vagy reklám.",
      "Szinkronizálással a kettő mindig egyforma.",
      "Szinkronizálás",
      "A szinkronizálás egyformán tartja a jegyzettömböt a windowsos és linuxos számítógépein és az androidos telefonjain. Minden jegyzettömbnél külön kapcsolható be. A gomb a címsorban a lakat mellett van, telefonon pedig a jegyzetek száma mellett.",
      "<b>Eszköz hozzáadása:</b> olvassa be a kódot a telefon kamerájával, vagy nyissa meg a szinkronizálást a másik eszközön, és írja be. Egy kód egyszer és 10 percig használható, az új eszközt pedig az elsőn kell jóváhagyni.",
      "<b>Mentse el a helyreállítási kódját.</b> Ha minden eszközét elveszíti, ez a kód mindent visszahoz. Eszköz vagy e kód nélkül senki sem tudja helyreállítani a kiszolgálón lévő másolatot, még én sem.",
      "Ha két eszköz szinkronizálás előtt ugyanazt a jegyzetet módosítja, semmi sem vész el. Ha a két szöveg nem egyesíthető, mindkettőt megkapja. A jegyzetek húzással beállított sorrendje és az összecsukott csoportok minden eszközön külön maradnak.",
      "Egy jegyzettömb legfeljebb 2 GB-ot foglalhat a kiszolgálón. Telefonon a képek és felvételek Wi-Fire várnak, hacsak nem engedélyezi a mobiladatot. Ha a KillerNotes be van zárva, a telefon nagyjából 15 percenként keres változásokat, de jelszavas jegyzettömbben nem.",
      "Az <b>Eltávolítás</b> kivesz egy eszközt. Attól kezdve semmi újat nem kap, egy telefon pedig a következő szinkronizáláskor törli a saját másolatát. A <b>Kikapcsolás</b> az eszközön hagyja a jegyzeteit. Ha egyik eszköze sem szinkronizál 12 hónapig, a kiszolgálón lévő másolat törlődik."
    ],
    "sl": [
      "Enako v vseh vaših napravah",
      "Vklopite sinhronizacijo, s telefonom skenirajte kodo ali jo vpišite v drugem računalniku, in povsod boste imeli iste zapiske, slike in posnetke. Dokler je ne vklopite, je izklopljena, in ne potrebuje računa. Vse se šifrira v vaši napravi, preden se pošlje, odprejo pa lahko samo vaše naprave in vaša obnovitvena koda. Jaz tega ne morem prebrati.",
      "Brez računa in naročnine. Sinhronizacija med vašimi napravami je šifrirana in izklopljena, dokler je ne vklopite.",
      "Zapiski in zvok ostanejo lokalno, razen če jih izvozite, delite ali vklopite sinhronizacijo, ki jih najprej šifrira. Brez računa, telemetrije ali oglasov.",
      "S sinhronizacijo sta oba vedno enaka.",
      "Sinhronizacija",
      "Sinhronizacija ohranja beležnico enako v vaših računalnikih z Windows in Linuxom ter telefonih z Androidom. Vklopite jo za vsako beležnico posebej. Gumb je poleg ključavnice v naslovni vrstici, v telefonu pa poleg števila zapiskov.",
      "<b>Dodaj napravo:</b> skenirajte kodo s kamero telefona ali odprite sinhronizacijo v drugi napravi in jo vpišite. Koda deluje enkrat in 10 minut, novo napravo pa potrdite v prvi.",
      "<b>Shranite svojo obnovitveno kodo.</b> Ta koda vrne vse nazaj, če izgubite vse naprave. Brez naprave ali te kode kopije v strežniku ne more obnoviti nihče, niti jaz.",
      "Če dve napravi spremenita isti zapisek, preden se sinhronizirata, se nič ne izgubi. Ko besedil ni mogoče združiti, dobite obe. Vrstni red zapiskov, ki ga določite z vlečenjem, in strnjene skupine ostanejo v vsaki napravi posebej.",
      "Beležnica lahko v strežniku zasede do 2 GB. V telefonu slike in posnetki počakajo na Wi-Fi, razen če dovolite mobilne podatke. Ko je KillerNotes zaprt, telefon išče spremembe približno vsakih 15 minut, vendar ne v beležnici z geslom.",
      "<b>Odstrani</b> izloči napravo. Od takrat ne dobi ničesar novega, telefon pa svojo kopijo izbriše ob naslednji sinhronizaciji. <b>Izklopi</b> pusti zapiske v napravi. Če se nobena od vaših naprav ne sinhronizira 12 mesecev, se kopija v strežniku izbriše."
    ],
    "tr": [
      "Tüm cihazlarınızda aynı içerik",
      "Senkronizasyonu açın, telefonunuzla bir kod tarayın ya da kodu başka bir bilgisayarda yazın; hepsi aynı notları, resimleri ve kayıtları gösterir. Siz açana kadar kapalıdır ve hesap gerektirmez. Her şey gönderilmeden önce cihazınızda şifrelenir ve onu yalnızca cihazlarınız ve kurtarma kodunuz açabilir. Ben okuyamam.",
      "Hesap yok, abonelik yok. Cihazlarınız arasındaki senkronizasyon şifrelidir ve siz açana kadar kapalıdır.",
      "Notlar ve ses, dışa aktarmadığınız, paylaşmadığınız veya onları önce şifreleyen senkronizasyonu açmadığınız sürece yerelde kalır. Hesap, telemetri veya reklam yok.",
      "Senkronizasyonla ikisi de aynı kalır.",
      "Senkronizasyon",
      "Senkronizasyon, bir defteri Windows ve Linux bilgisayarlarınızda ve Android telefonlarınızda aynı tutar. Her defter için ayrı ayrı açılır. Düğmesi başlık çubuğunda kilidin yanında, telefonda ise not sayısının yanındadır.",
      "<b>Cihaz ekle:</b> kodu telefonun kamerasıyla tarayın ya da diğer cihazda senkronizasyonu açıp kodu yazın. Bir kod bir kez ve 10 dakika boyunca çalışır, yeni cihazı ilk cihazda onaylarsınız.",
      "<b>Kurtarma kodunuzu kaydedin.</b> Tüm cihazlarınızı kaybederseniz her şeyi bu kod geri getirir. Bir cihaz ya da bu kod olmadan sunucudaki kopyayı kimse kurtaramaz, ben de.",
      "İki cihaz senkronize olmadan aynı notu değiştirirse hiçbir şey kaybolmaz. İki metin birleştirilemiyorsa ikisini de alırsınız. Notları sürükleyerek verdiğiniz sıra ve daraltılmış gruplar her cihazda ayrı kalır.",
      "Bir defter sunucuda en fazla 2 GB kullanabilir. Telefonda resimler ve kayıtlar, mobil veriye izin vermediğiniz sürece Wi-Fi bağlantısını bekler. KillerNotes kapalıyken telefon yaklaşık 15 dakikada bir değişikliklere bakar, ama parolalı bir defterde bakmaz.",
      "<b>Çıkar</b> bir cihazı ayırır. O andan sonra yeni hiçbir şey almaz, telefon da bir sonraki senkronizasyonda kendi kopyasını siler. <b>Senkronizasyonu kapat</b> notlarınızı cihazda bırakır. Cihazlarınızın hiçbiri 12 ay boyunca senkronize olmazsa sunucudaki kopya silinir."
    ],
    "ru": [
      "Одно и то же на всех ваших устройствах",
      "Включите синхронизацию, отсканируйте код телефоном или введите его на другом компьютере, и везде будут одни и те же заметки, изображения и записи. Она выключена, пока вы её не включите, и не требует учётной записи. Всё шифруется на вашем устройстве до отправки, и открыть это могут только ваши устройства и ваш код восстановления. Я не могу это прочитать.",
      "Без учётной записи и без подписки. Синхронизация между вашими устройствами зашифрована и выключена, пока вы её не включите.",
      "Заметки и аудио остаются локально, пока вы их не экспортируете, не передадите или не включите синхронизацию, которая сначала их шифрует. Без учётной записи, телеметрии и рекламы.",
      "С синхронизацией на обоих всё одинаково.",
      "Синхронизация",
      "Синхронизация держит блокнот одинаковым на ваших компьютерах с Windows и Linux и на телефонах с Android. Она включается для каждого блокнота отдельно. Кнопка находится рядом с замком в заголовке окна, а на телефоне рядом с числом заметок.",
      "<b>Добавить устройство:</b> отсканируйте код камерой телефона или откройте синхронизацию на другом устройстве и введите его. Код действует один раз и 10 минут, а новое устройство вы подтверждаете на первом.",
      "<b>Сохраните код восстановления.</b> Этот код вернёт всё, если вы потеряете все устройства. Без устройства или этого кода никто не сможет восстановить копию на сервере, даже я.",
      "Если два устройства изменят одну заметку до синхронизации, ничего не пропадёт. Когда два текста нельзя объединить, вы получите оба. Порядок заметок, заданный перетаскиванием, и свёрнутые группы остаются на каждом устройстве свои.",
      "Блокнот может занимать на сервере до 2 ГБ. На телефоне изображения и записи ждут Wi-Fi, если вы не разрешите мобильные данные. Когда KillerNotes закрыт, телефон проверяет изменения примерно каждые 15 минут, но не в блокноте с паролем.",
      "<b>Удалить</b> исключает устройство. С этого момента оно не получает ничего нового, а телефон удалит свою копию при следующей синхронизации. <b>Отключить</b> оставляет заметки на устройстве. Если ни одно из ваших устройств не синхронизируется 12 месяцев, копия на сервере удаляется."
    ],
    "uk": [
      "Те саме на всіх ваших пристроях",
      "Увімкніть синхронізацію, відскануйте код телефоном або введіть його на іншому комп'ютері, і всюди будуть ті самі нотатки, зображення й записи. Вона вимкнена, доки ви її не ввімкнете, і не потребує облікового запису. Усе шифрується на вашому пристрої перед надсиланням, і відкрити це можуть лише ваші пристрої та ваш код відновлення. Я не можу це прочитати.",
      "Без облікового запису й без підписки. Синхронізація між вашими пристроями зашифрована й вимкнена, доки ви її не ввімкнете.",
      "Нотатки й аудіо лишаються локально, доки ви їх не експортуєте, не поділитеся ними чи не ввімкнете синхронізацію, яка спершу їх шифрує. Без облікового запису, телеметрії та реклами.",
      "Із синхронізацією на обох усе однакове.",
      "Синхронізація",
      "Синхронізація тримає блокнот однаковим на ваших комп'ютерах із Windows і Linux та на телефонах з Android. Її вмикають для кожного блокнота окремо. Кнопка розташована поруч із замком у заголовку вікна, а на телефоні поруч із кількістю нотаток.",
      "<b>Додати пристрій:</b> відскануйте код камерою телефону або відкрийте синхронізацію на іншому пристрої та введіть його. Код діє один раз і 10 хвилин, а новий пристрій ви підтверджуєте на першому.",
      "<b>Збережіть код відновлення.</b> Цей код поверне все, якщо ви втратите всі пристрої. Без пристрою або цього коду ніхто не зможе відновити копію на сервері, навіть я.",
      "Якщо два пристрої змінять ту саму нотатку до синхронізації, нічого не зникне. Коли два тексти не можна об'єднати, ви отримаєте обидва. Порядок нотаток, заданий перетягуванням, і згорнуті групи лишаються на кожному пристрої свої.",
      "Блокнот може займати на сервері до 2 ГБ. На телефоні зображення й записи чекають на Wi-Fi, якщо ви не дозволите мобільні дані. Коли KillerNotes закрито, телефон перевіряє зміни приблизно кожні 15 хвилин, але не в блокноті з паролем.",
      "<b>Вилучити</b> виводить пристрій. Відтоді він не отримує нічого нового, а телефон видалить свою копію під час наступної синхронізації. <b>Вимкнути</b> лишає нотатки на пристрої. Якщо жоден із ваших пристроїв не синхронізується 12 місяців, копію на сервері буде видалено."
    ],
    "kk": [
      "Барлық құрылғыларыңызда бірдей",
      "Синхрондауды қосып, кодты телефонмен сканерлеңіз не басқа компьютерде теріңіз, сонда бәрінде бірдей жазбалар, суреттер мен аудиожазбалар болады. Оны өзіңіз қоспайынша өшірулі тұрады және тіркелгі қажет емес. Бәрі жіберілмей тұрып құрылғыңызда шифрланады, оны тек құрылғыларыңыз бен қалпына келтіру кодыңыз аша алады. Мен оны оқи алмаймын.",
      "Тіркелгі жоқ, жазылым жоқ. Құрылғыларыңыз арасындағы синхрондау шифрланған және оны өзіңіз қоспайынша өшірулі тұрады.",
      "Жазбалар мен аудио сіз экспорттамасаңыз, бөліспесеңіз не оларды алдымен шифрлайтын синхрондауды қоспасаңыз, жергілікті қалады. Тіркелгі, телеметрия не жарнама жоқ.",
      "Синхрондау қосулы болса, екеуі бірдей болады.",
      "Синхрондау",
      "Синхрондау дәптерді Windows және Linux компьютерлеріңізде және Android телефондарыңызда бірдей ұстайды. Ол әр дәптер үшін бөлек қосылады. Түймесі тақырып жолағындағы құлыптың жанында, ал телефонда жазбалар санының жанында.",
      "<b>Құрылғы қосу:</b> кодты телефон камерасымен сканерлеңіз не екінші құрылғыда синхрондауды ашып, кодты теріңіз. Код бір рет және 10 минут жұмыс істейді, жаңа құрылғыны біріншісінде растайсыз.",
      "<b>Қалпына келтіру кодын сақтаңыз.</b> Барлық құрылғыңызды жоғалтсаңыз, бұл код бәрін қайтарады. Құрылғысыз немесе осы кодсыз сервердегі көшірмені ешкім, тіпті мен де қалпына келтіре алмаймын.",
      "Екі құрылғы синхрондалмай тұрып бір жазбаны өзгертсе, ештеңе жоғалмайды. Екі мәтінді біріктіру мүмкін болмаса, екеуін де аласыз. Жазбаларды сүйреп қойған реті мен жиырылған топтар әр құрылғыда бөлек қалады.",
      "Дәптер серверде 2 ГБ-қа дейін орын ала алады. Телефонда мобильді деректерге рұқсат бермесеңіз, суреттер мен аудиожазбалар Wi-Fi күтеді. KillerNotes жабық кезде телефон өзгерістерді шамамен 15 минут сайын тексереді, бірақ құпиясөзі бар дәптерде тексермейді.",
      "<b>Шығару</b> құрылғыны алып тастайды. Содан бастап ол жаңа ештеңе алмайды, ал телефон келесі синхрондау кезінде өз көшірмесін жояды. <b>Өшіру</b> жазбаларыңызды құрылғыда қалдырады. Құрылғыларыңыздың бірде-біреуі 12 ай бойы синхрондалмаса, сервердегі көшірме жойылады."
    ],
    "vi": [
      "Giống nhau trên mọi thiết bị của bạn",
      "Bật đồng bộ, quét mã bằng điện thoại hoặc nhập mã trên máy tính khác, và mọi máy đều hiện cùng ghi chú, hình ảnh và bản ghi âm. Tính năng này tắt cho đến khi bạn bật và không cần tài khoản. Mọi thứ được mã hóa trên thiết bị của bạn trước khi gửi đi, và chỉ các thiết bị và mã khôi phục của bạn mới mở được. Tôi không đọc được.",
      "Không cần tài khoản, không cần đăng ký thuê bao. Việc đồng bộ giữa các thiết bị được mã hóa và tắt cho đến khi bạn bật.",
      "Ghi chú và âm thanh ở lại trên máy trừ khi bạn xuất, chia sẻ hoặc bật đồng bộ, tính năng này mã hóa chúng trước. Không tài khoản, đo từ xa hay quảng cáo.",
      "Khi bật đồng bộ, hai bên luôn giống nhau.",
      "Đồng bộ",
      "Đồng bộ giữ cho một sổ tay giống nhau trên các máy tính Windows và Linux và điện thoại Android của bạn. Bạn bật riêng cho từng sổ tay. Nút nằm cạnh ổ khóa trên thanh tiêu đề, còn trên điện thoại thì cạnh số ghi chú.",
      "<b>Thêm thiết bị:</b> quét mã bằng camera điện thoại, hoặc mở phần đồng bộ trên thiết bị kia và nhập mã. Mỗi mã dùng được một lần trong 10 phút, và bạn xác nhận thiết bị mới trên thiết bị đầu tiên.",
      "<b>Lưu mã khôi phục của bạn.</b> Mã này giúp lấy lại mọi thứ nếu bạn mất hết thiết bị. Không có thiết bị nào hoặc mã này thì không ai khôi phục được bản sao trên máy chủ, kể cả tôi.",
      "Nếu hai thiết bị sửa cùng một ghi chú trước khi đồng bộ, không có gì bị mất. Khi không thể ghép hai văn bản, bạn nhận được cả hai. Thứ tự ghi chú do bạn kéo thả và các nhóm thu gọn được giữ riêng trên từng thiết bị.",
      "Một sổ tay có thể dùng tối đa 2 GB trên máy chủ. Trên điện thoại, hình ảnh và bản ghi âm chờ có Wi-Fi, trừ khi bạn cho phép dữ liệu di động. Khi KillerNotes đang đóng, điện thoại kiểm tra thay đổi khoảng 15 phút một lần, nhưng không kiểm tra sổ tay có mật khẩu.",
      "<b>Gỡ</b> loại một thiết bị ra. Từ đó thiết bị không nhận được gì mới, và điện thoại sẽ xóa bản sao của nó trong lần đồng bộ tiếp theo. <b>Tắt</b> giữ ghi chú của bạn trên thiết bị. Nếu trong 12 tháng không có thiết bị nào của bạn đồng bộ, bản sao trên máy chủ sẽ bị xóa."
    ],
    "id": [
      "Sama di semua perangkat Anda",
      "Aktifkan sinkronisasi, pindai kode dengan ponsel atau ketik di komputer lain, dan semuanya menampilkan catatan, gambar, dan rekaman yang sama. Fitur ini mati sampai Anda mengaktifkannya dan tidak memerlukan akun. Semuanya dienkripsi di perangkat Anda sebelum dikirim, dan hanya perangkat serta kode pemulihan Anda yang dapat membukanya. Saya tidak dapat membacanya.",
      "Tanpa akun dan tanpa langganan. Sinkronisasi antarperangkat Anda terenkripsi, dan mati sampai Anda mengaktifkannya.",
      "Catatan dan audio tetap lokal kecuali Anda mengekspornya, membagikannya, atau mengaktifkan sinkronisasi, yang lebih dulu mengenkripsinya. Tanpa akun, telemetri, atau iklan.",
      "Dengan sinkronisasi, keduanya tetap sama.",
      "Sinkronisasi",
      "Sinkronisasi menjaga sebuah buku catatan tetap sama di komputer Windows dan Linux serta ponsel Android Anda. Anda mengaktifkannya untuk tiap buku catatan secara terpisah. Tombolnya ada di samping gembok di bilah judul, dan di samping jumlah catatan pada ponsel.",
      "<b>Tambah perangkat:</b> pindai kode dengan kamera ponsel, atau buka sinkronisasi di perangkat lain dan ketik kodenya. Kode berlaku sekali dan selama 10 menit, dan Anda mengonfirmasi perangkat baru di perangkat pertama.",
      "<b>Simpan kode pemulihan Anda.</b> Kode ini mengembalikan semuanya jika Anda kehilangan semua perangkat. Tanpa perangkat atau kode ini, tidak ada yang dapat memulihkan salinan di server, termasuk saya.",
      "Jika dua perangkat mengubah catatan yang sama sebelum sinkronisasi, tidak ada yang hilang. Bila kedua teks tidak bisa digabungkan, Anda mendapat keduanya. Urutan catatan yang Anda seret dan grup yang diciutkan tetap berlaku di tiap perangkat.",
      "Sebuah buku catatan dapat memakai hingga 2 GB di server. Di ponsel, gambar dan rekaman menunggu Wi-Fi kecuali Anda mengizinkan data seluler. Saat KillerNotes tertutup, ponsel mencari perubahan kira-kira setiap 15 menit, tetapi tidak pada buku catatan yang memakai kata sandi.",
      "<b>Keluarkan</b> melepas sebuah perangkat. Sejak itu perangkat tersebut tidak mendapat hal baru, dan ponsel menghapus salinannya saat sinkronisasi berikutnya. <b>Nonaktifkan</b> membiarkan catatan Anda di perangkat. Jika tidak ada perangkat Anda yang menyinkronkan selama 12 bulan, salinan di server dihapus."
    ],
    "ja": [
      "どのデバイスでも同じ内容に",
      "同期をオンにして、スマートフォンでコードを読み取るか、別のパソコンで入力すると、すべてのデバイスに同じノート、画像、録音が表示されます。オンにするまでは無効で、アカウントは不要です。すべて送信前にデバイス上で暗号化され、開けるのはあなたのデバイスと復元コードだけです。私には読めません。",
      "アカウント不要、サブスクなし。デバイス間の同期は暗号化され、オンにするまで無効です。",
      "ノートと音声は、エクスポートや共有をするか、同期をオンにしない限りローカルに残ります。同期では先に暗号化されます。アカウント、テレメトリ、広告はありません。",
      "同期をオンにすると、両方が同じ内容に保たれます。",
      "同期",
      "同期は、Windows と Linux のパソコンと Android スマートフォンで、ノートブックを同じ内容に保ちます。ノートブックごとにオンにします。ボタンはタイトルバーの錠の横、スマートフォンではノート数の横にあります。",
      "<b>デバイスを追加:</b> スマートフォンのカメラでコードを読み取るか、もう一方のデバイスで「同期」を開いて入力します。コードは 1 回だけ、10 分間使えます。新しいデバイスは最初のデバイスで承認します。",
      "<b>復元コードを保存してください。</b>すべてのデバイスを失っても、このコードがあればすべて元に戻せます。デバイスもこのコードもないと、サーバー上のコピーは誰にも、私にも復元できません。",
      "同期する前に 2 台のデバイスで同じノートを変更しても、何も失われません。2 つの文章をまとめられないときは、両方が残ります。ドラッグで決めたノートの順序と、折りたたんだグループは、デバイスごとに保たれます。",
      "ノートブックはサーバー上で最大 2 GB まで使えます。スマートフォンでは、モバイルデータを許可しない限り、画像と録音は Wi-Fi を待ちます。KillerNotes を閉じている間、スマートフォンは約 15 分ごとに変更を確認しますが、パスワード付きのノートブックは確認しません。",
      "<b>削除</b>でデバイスを外します。以後そのデバイスには新しい内容が届かず、スマートフォンは次に同期するときに自分のコピーを削除します。<b>オフにする</b>を選んでも、ノートはデバイスに残ります。12 か月間どのデバイスも同期しないと、サーバー上のコピーは削除されます。"
    ],
    "ko": [
      "모든 기기에서 똑같이",
      "동기화를 켜고 휴대폰으로 코드를 스캔하거나 다른 컴퓨터에서 입력하면, 모든 기기에 같은 메모, 이미지, 녹음이 나타납니다. 직접 켜기 전까지는 꺼져 있으며 계정이 필요 없습니다. 모든 내용은 보내기 전에 기기에서 암호화되고, 사용자의 기기와 복구 코드로만 열 수 있습니다. 저는 읽을 수 없습니다.",
      "계정도, 구독도 없습니다. 기기 간 동기화는 암호화되며, 직접 켜기 전까지는 꺼져 있습니다.",
      "메모와 오디오는 내보내거나 공유하거나 동기화를 켜지 않는 한 로컬에 남으며, 동기화는 먼저 암호화합니다. 계정, 원격 측정, 광고가 없습니다.",
      "동기화를 켜면 둘 다 똑같이 유지됩니다.",
      "동기화",
      "동기화는 Windows와 Linux 컴퓨터, Android 휴대폰에서 메모장을 똑같이 유지합니다. 메모장마다 따로 켭니다. 버튼은 제목 표시줄의 자물쇠 옆에 있고, 휴대폰에서는 메모 개수 옆에 있습니다.",
      "<b>기기 추가:</b> 휴대폰 카메라로 코드를 스캔하거나, 다른 기기에서 동기화를 열고 코드를 입력하세요. 코드는 한 번만, 10분 동안 쓸 수 있으며, 새 기기는 첫 번째 기기에서 확인합니다.",
      "<b>복구 코드를 저장하세요.</b> 모든 기기를 잃어버려도 이 코드가 있으면 모두 되찾을 수 있습니다. 기기도 이 코드도 없으면 서버의 사본은 아무도, 저도 복구할 수 없습니다.",
      "두 기기가 동기화하기 전에 같은 메모를 바꿔도 아무것도 사라지지 않습니다. 두 글을 합칠 수 없으면 둘 다 남습니다. 끌어서 정한 메모 순서와 접힌 그룹은 기기마다 따로 유지됩니다.",
      "메모장은 서버에서 최대 2GB까지 쓸 수 있습니다. 휴대폰에서는 모바일 데이터를 허용하지 않는 한 이미지와 녹음이 Wi-Fi를 기다립니다. KillerNotes가 닫혀 있는 동안 휴대폰은 약 15분마다 변경 사항을 확인하지만, 비밀번호가 있는 메모장은 확인하지 않습니다.",
      "<b>제거</b>는 기기를 뺍니다. 그때부터 그 기기는 새로운 내용을 받지 않으며, 휴대폰은 다음에 동기화할 때 자기 사본을 삭제합니다. <b>끄기</b>를 선택하면 메모가 기기에 그대로 남습니다. 12개월 동안 어느 기기도 동기화하지 않으면 서버의 사본은 삭제됩니다."
    ],
    "zh-cn": [
      "所有设备上的内容都一样",
      "打开同步，用手机扫描代码，或在另一台电脑上输入代码，所有设备就会显示相同的笔记、图片和录音。同步默认关闭，由你自己打开，也不需要账户。所有内容在发送前都会在你的设备上加密，只有你的设备和恢复码能打开。我无法读取。",
      "无账户、无订阅。设备之间的同步经过加密，默认关闭，由你自己打开。",
      "除非你导出、分享或打开同步，笔记和音频都留在本地，而同步会先将其加密。没有账户、遥测或广告。",
      "打开同步后，两边会保持一致。",
      "同步",
      "同步让同一个笔记本在你的 Windows 和 Linux 电脑以及 Android 手机上保持一致。每个笔记本需要单独打开同步。按钮在标题栏的锁旁边，在手机上则在笔记数量旁边。",
      "<b>添加设备：</b>用手机相机扫描代码，或在另一台设备上打开“同步”并输入代码。代码只能使用一次，有效期为 10 分钟，新设备要在第一台设备上确认。",
      "<b>保存你的恢复码。</b>即使丢失了所有设备，凭此代码也能找回一切。如果没有任何设备，也没有这个代码，谁都无法恢复服务器上的副本，我也不行。",
      "如果两台设备在同步前修改了同一条笔记，什么都不会丢失。两段文字无法合并时，你会得到两份。拖动笔记得到的顺序和折叠的分组由每台设备各自保留。",
      "一个笔记本在服务器上最多可用 2 GB。在手机上，除非你允许使用移动数据，图片和录音会等到有 Wi-Fi 时再传输。KillerNotes 关闭时，手机大约每 15 分钟检查一次更改，但不检查有密码的笔记本。",
      "<b>移除</b>会让一台设备退出。此后它不会再收到新内容，手机会在下次同步时删除自己的副本。<b>关闭同步</b>会把笔记保留在设备上。如果你的设备连续 12 个月都没有同步，服务器上的副本会被删除。"
    ],
    "zh": [
      "所有裝置上的內容都一樣",
      "開啟同步，用手機掃描代碼，或在另一部電腦上輸入代碼，所有裝置就會顯示相同的筆記、圖片和錄音。同步預設關閉，由您自己開啟，也不需要帳號。所有內容在傳送前都會在您的裝置上加密，只有您的裝置和復原碼能打開。我無法讀取。",
      "無帳號、無訂閱。裝置之間的同步經過加密，預設關閉，由您自己開啟。",
      "除非您匯出、分享或開啟同步，筆記與音訊都留在本機，而同步會先將其加密。沒有帳號、遙測或廣告。",
      "開啟同步後，兩邊會保持一致。",
      "同步",
      "同步讓同一本筆記本在您的 Windows 和 Linux 電腦以及 Android 手機上保持一致。每本筆記本需要個別開啟同步。按鈕在標題列的鎖旁邊，在手機上則在筆記數量旁邊。",
      "<b>新增裝置：</b>用手機相機掃描代碼，或在另一部裝置上開啟「同步」並輸入代碼。代碼只能使用一次，有效時間為 10 分鐘，新裝置要在第一部裝置上確認。",
      "<b>儲存您的復原碼。</b>即使遺失了所有裝置，憑這組代碼也能找回一切。如果沒有任何裝置，也沒有這組代碼，誰都無法復原伺服器上的副本，我也不行。",
      "如果兩部裝置在同步前修改了同一則筆記，什麼都不會遺失。兩段文字無法合併時，您會得到兩份。拖曳筆記得到的順序和收合的群組由每部裝置各自保留。",
      "一本筆記本在伺服器上最多可用 2 GB。在手機上，除非您允許使用行動數據，圖片和錄音會等到有 Wi-Fi 時再傳輸。KillerNotes 關閉時，手機大約每 15 分鐘檢查一次變更，但不檢查有密碼的筆記本。",
      "<b>移除</b>會讓一部裝置退出。此後它不會再收到新內容，手機會在下次同步時刪除自己的副本。<b>關閉同步</b>會把筆記保留在裝置上。如果您的裝置連續 12 個月都沒有同步，伺服器上的副本會被刪除。"
    ],
    "bn": [
      "আপনার সব ডিভাইসে একই জিনিস",
      "সিঙ্ক চালু করুন, ফোন দিয়ে একটি কোড স্ক্যান করুন বা অন্য কম্পিউটারে লিখুন, আর সব জায়গায় একই নোট, ছবি ও রেকর্ডিং দেখা যাবে। আপনি চালু না করা পর্যন্ত এটি বন্ধ থাকে, আর কোনো অ্যাকাউন্ট লাগে না। পাঠানোর আগেই সবকিছু আপনার ডিভাইসে এনক্রিপ্ট হয়, আর শুধু আপনার ডিভাইস ও রিকভারি কোড সেটি খুলতে পারে। আমি পড়তে পারি না।",
      "কোনো অ্যাকাউন্ট নেই, সাবস্ক্রিপশন নেই। আপনার ডিভাইসগুলোর মধ্যে সিঙ্ক এনক্রিপ্ট করা, আর আপনি চালু না করা পর্যন্ত বন্ধ থাকে।",
      "আপনি এক্সপোর্ট বা শেয়ার না করলে কিংবা সিঙ্ক চালু না করলে নোট ও অডিও লোকালেই থাকে, আর সিঙ্ক আগে সেগুলো এনক্রিপ্ট করে। কোনো অ্যাকাউন্ট, টেলিমেট্রি বা বিজ্ঞাপন নেই।",
      "সিঙ্ক চালু থাকলে দুটোই একই রকম থাকে।",
      "সিঙ্ক",
      "সিঙ্ক আপনার Windows ও Linux কম্পিউটার এবং Android ফোনে একটি নোটবুক একই রকম রাখে। প্রতিটি নোটবুকের জন্য এটি আলাদাভাবে চালু করতে হয়। বোতামটি টাইটেল বারে তালার পাশে, আর ফোনে নোটের সংখ্যার পাশে।",
      "<b>ডিভাইস যোগ করুন:</b> ফোনের ক্যামেরা দিয়ে কোডটি স্ক্যান করুন, অথবা অন্য ডিভাইসে সিঙ্ক খুলে সেটি লিখুন। একটি কোড একবার ও ১০ মিনিট কাজ করে, আর নতুন ডিভাইসটি আপনি প্রথমটিতে নিশ্চিত করেন।",
      "<b>আপনার রিকভারি কোড সংরক্ষণ করুন।</b> আপনি সব ডিভাইস হারালে এটি সবকিছু ফিরিয়ে আনে। কোনো ডিভাইস বা এই কোড ছাড়া সার্ভারের কপি কেউ ফিরিয়ে আনতে পারে না, আমিও না।",
      "সিঙ্ক হওয়ার আগে দুটি ডিভাইস একই নোট বদলালে কিছুই হারায় না। দুটি লেখা একসঙ্গে মেলানো না গেলে আপনি দুটিই পান। টেনে সাজানো নোটের ক্রম আর গোটানো গ্রুপ প্রতিটি ডিভাইসে আলাদা থাকে।",
      "একটি নোটবুক সার্ভারে সর্বোচ্চ ২ GB ব্যবহার করতে পারে। আপনি মোবাইল ডেটার অনুমতি না দিলে ফোনে ছবি ও রেকর্ডিং Wi-Fi-এর অপেক্ষায় থাকে। KillerNotes বন্ধ থাকলে ফোন প্রায় ১৫ মিনিট পরপর বদল খোঁজে, তবে পাসওয়ার্ড দেওয়া নোটবুকে নয়।",
      "<b>সরান</b> একটি ডিভাইস বাদ দেয়। এরপর সেটি নতুন কিছু পায় না, আর ফোন পরের বার সিঙ্ক হওয়ার সময় তার কপি মুছে ফেলে। <b>সিঙ্ক বন্ধ করুন</b> আপনার নোট ডিভাইসেই রাখে। ১২ মাস ধরে আপনার কোনো ডিভাইস সিঙ্ক না হলে সার্ভারের কপি মুছে ফেলা হয়।"
    ],
    "hi": [
      "आपके सभी डिवाइस पर एक जैसा",
      "सिंक चालू करें, फ़ोन से कोड स्कैन करें या उसे दूसरे कंप्यूटर पर लिखें, और सब पर वही नोट, चित्र और रिकॉर्डिंग दिखते हैं। जब तक आप इसे चालू न करें, यह बंद रहता है, और इसके लिए खाता नहीं चाहिए। भेजने से पहले सब कुछ आपके डिवाइस पर एन्क्रिप्ट होता है, और उसे सिर्फ़ आपके डिवाइस और आपका रिकवरी कोड खोल सकते हैं। उसे पढ़ना मेरे लिए संभव नहीं है।",
      "कोई खाता नहीं, कोई सदस्यता नहीं। आपके डिवाइस के बीच सिंक एन्क्रिप्टेड है, और जब तक आप इसे चालू न करें, बंद रहता है।",
      "जब तक आप निर्यात या साझा न करें या सिंक चालू न करें, नोट और ऑडियो स्थानीय रहते हैं, और सिंक पहले उन्हें एन्क्रिप्ट करता है। कोई खाता, टेलीमेट्री या विज्ञापन नहीं।",
      "सिंक चालू होने पर दोनों एक जैसे रहते हैं।",
      "सिंक",
      "सिंक आपके Windows और Linux कंप्यूटरों और Android फ़ोन पर एक नोटबुक को एक जैसा रखता है। इसे हर नोटबुक के लिए अलग से चालू किया जाता है। बटन टाइटल बार में ताले के पास है, और फ़ोन पर नोटों की संख्या के पास।",
      "<b>डिवाइस जोड़ें:</b> फ़ोन के कैमरे से कोड स्कैन करें, या दूसरे डिवाइस पर सिंक खोलकर उसे लिखें। कोड एक बार और 10 मिनट तक काम करता है, और नए डिवाइस की पुष्टि आप पहले वाले पर करते हैं।",
      "<b>अपना रिकवरी कोड सहेजें।</b> अगर आपके सभी डिवाइस खो जाएँ, तो यह कोड सब कुछ वापस ले आता है। किसी डिवाइस या इस कोड के बिना सर्वर वाली कॉपी कोई वापस नहीं ला सकता, मैं भी नहीं।",
      "अगर दो डिवाइस सिंक होने से पहले एक ही नोट बदलें, तो कुछ नहीं खोता। जब दोनों टेक्स्ट मिलाए न जा सकें, तो आपको दोनों मिलते हैं। खींचकर बनाया गया नोटों का क्रम और समेटे हुए समूह हर डिवाइस पर अलग रहते हैं।",
      "एक नोटबुक सर्वर पर 2 GB तक जगह ले सकती है। फ़ोन पर चित्र और रिकॉर्डिंग Wi-Fi का इंतज़ार करते हैं, जब तक आप मोबाइल डेटा की अनुमति न दें। KillerNotes बंद होने पर फ़ोन लगभग हर 15 मिनट में बदलाव देखता है, लेकिन पासवर्ड वाली नोटबुक में नहीं।",
      "<b>हटाएँ</b> किसी डिवाइस को बाहर करता है। उसके बाद उसे कुछ नया नहीं मिलता, और फ़ोन अगली बार सिंक होते ही अपनी कॉपी हटा देता है। <b>सिंक बंद करें</b> आपके नोट डिवाइस पर ही रखता है। अगर 12 महीनों तक आपका कोई भी डिवाइस सिंक नहीं होता, तो सर्वर वाली कॉपी हटा दी जाती है।"
    ],
    "ar": [
      "الشيء نفسه على كل أجهزتك",
      "شغّل المزامنة، وامسح رمزًا بهاتفك أو اكتبه على كمبيوتر آخر، فتعرض كلها الملاحظات والصور والتسجيلات نفسها. تبقى المزامنة متوقفة حتى تشغّلها، ولا تحتاج إلى حساب. يُشفَّر كل شيء على جهازك قبل إرساله، ولا يستطيع فتحه إلا أجهزتك ورمز الاسترداد. أنا لا أستطيع قراءته.",
      "لا حساب ولا اشتراك. المزامنة بين أجهزتك مشفّرة، ومتوقفة حتى تشغّلها.",
      "تبقى الملاحظات والصوت محليين ما لم تصدّرهما أو تشاركهما أو تشغّل المزامنة التي تشفّرهما أولًا. لا حساب ولا بيانات قياس عن بُعد ولا إعلانات.",
      "مع المزامنة يبقى الاثنان متطابقين.",
      "المزامنة",
      "تُبقي المزامنة الدفتر نفسه على أجهزة الكمبيوتر بنظامي Windows وLinux وهواتف Android لديك. تشغّلها لكل دفتر على حدة. الزر بجانب القفل في شريط العنوان، وبجانب عدد الملاحظات على الهاتف.",
      "<b>إضافة جهاز:</b> امسح الرمز بكاميرا الهاتف، أو افتح المزامنة على الجهاز الآخر واكتبه. يعمل الرمز مرة واحدة ولمدة 10 دقائق، وتؤكد الجهاز الجديد على الجهاز الأول.",
      "<b>احفظ رمز الاسترداد.</b> يعيد لك هذا الرمز كل شيء إذا فقدت كل أجهزتك. من دون جهاز أو هذا الرمز لا يستطيع أحد استرداد النسخة الموجودة على الخادم، ولا حتى أنا.",
      "إذا غيّر جهازان الملاحظة نفسها قبل المزامنة، فلن يضيع شيء. وعندما يتعذر دمج النصين تحصل على كليهما. أما ترتيب الملاحظات بالسحب والمجموعات المطوية فيبقى خاصًا بكل جهاز.",
      "يمكن أن يستخدم الدفتر ما يصل إلى 2 GB على الخادم. على الهاتف تنتظر الصور والتسجيلات شبكة Wi-Fi ما لم تسمح ببيانات الهاتف. وعندما يكون KillerNotes مغلقًا يبحث الهاتف عن التغييرات كل 15 دقيقة تقريبًا، ولكن ليس في دفتر له كلمة مرور.",
      "<b>إزالة</b> تُخرج جهازًا. بعدها لا يحصل على أي جديد، ويحذف الهاتف نسخته في المرة التالية التي يتزامن فيها. أما <b>إيقاف</b> فيُبقي ملاحظاتك على الجهاز. إذا لم يتزامن أي جهاز من أجهزتك لمدة 12 شهرًا، تُحذف النسخة الموجودة على الخادم."
    ],
    "he": [
      "אותו דבר בכל המכשירים שלך",
      "מפעילים סנכרון, סורקים קוד בטלפון או מקלידים אותו במחשב אחר, וכולם מציגים את אותן הערות, תמונות והקלטות. הסנכרון כבוי עד שמפעילים אותו, ואינו דורש חשבון. הכול מוצפן במכשיר שלך לפני השליחה, ורק המכשירים שלך וקוד השחזור שלך יכולים לפתוח אותו. אין לי אפשרות לקרוא אותו.",
      "בלי חשבון ובלי מנוי. הסנכרון בין המכשירים שלך מוצפן, וכבוי עד שמפעילים אותו.",
      "הערות ושמע נשארים מקומיים אלא אם תייצאו או תשתפו אותם, או תפעילו סנכרון, שמצפין אותם קודם. בלי חשבון, טלמטריה או פרסומות.",
      "עם סנכרון, שניהם נשארים זהים.",
      "סנכרון",
      "הסנכרון שומר על מחברת זהה במחשבי Windows ו-Linux ובטלפוני Android שלך. מפעילים אותו לכל מחברת בנפרד. הכפתור נמצא ליד המנעול בשורת הכותרת, ובטלפון ליד מספר ההערות.",
      "<b>הוספת מכשיר:</b> סורקים את הקוד במצלמת הטלפון, או פותחים את הסנכרון במכשיר השני ומקלידים אותו. קוד פועל פעם אחת ולמשך 10 דקות, ואת המכשיר החדש מאשרים במכשיר הראשון.",
      "<b>שמירת קוד השחזור שלך.</b> הוא מחזיר הכול אם כל המכשירים שלך אובדים. בלי מכשיר או הקוד הזה אף אחד לא יכול לשחזר את העותק שבשרת, גם לא אני.",
      "אם שני מכשירים משנים את אותה הערה לפני הסנכרון, שום דבר לא הולך לאיבוד. כשאי אפשר לאחד את שני הטקסטים, מקבלים את שניהם. סדר ההערות שנקבע בגרירה והקבוצות המכווצות נשארים בכל מכשיר בנפרד.",
      "מחברת יכולה לתפוס עד 2 GB בשרת. בטלפון, תמונות והקלטות מחכות ל-Wi-Fi אלא אם מאשרים נתונים סלולריים. כש-KillerNotes סגור, הטלפון מחפש שינויים בערך כל 15 דקות, אבל לא במחברת עם סיסמה.",
      "<b>הסרה</b> מוציאה מכשיר. מאז הוא לא מקבל שום דבר חדש, וטלפון מוחק את העותק שלו בסנכרון הבא. <b>כיבוי</b> משאיר את ההערות במכשיר. אם אף אחד מהמכשירים שלך לא מסתנכרן במשך 12 חודשים, העותק שבשרת נמחק."
    ],
    "fa": [
      "همه‌چیز یکسان روی همه دستگاه‌هایتان",
      "همگام‌سازی را روشن کنید، با گوشی کدی را اسکن کنید یا آن را روی رایانه دیگری بنویسید، و همه آن‌ها همان یادداشت‌ها، تصویرها و ضبط‌ها را نشان می‌دهند. تا وقتی روشنش نکنید خاموش است و به حساب کاربری نیاز ندارد. همه‌چیز پیش از فرستادن روی دستگاه شما رمزگذاری می‌شود و فقط دستگاه‌های شما و کد بازیابی‌تان می‌توانند آن را باز کنند. من نمی‌توانم آن را بخوانم.",
      "بدون حساب کاربری و بدون اشتراک. همگام‌سازی میان دستگاه‌های شما رمزگذاری شده و تا وقتی روشنش نکنید خاموش است.",
      "یادداشت‌ها و صدا محلی می‌مانند مگر آن‌ها را برون‌بری کنید، به اشتراک بگذارید یا همگام‌سازی را روشن کنید که پیش از هر چیز رمزگذاری‌شان می‌کند. بدون حساب کاربری، تله‌متری یا تبلیغ.",
      "با همگام‌سازی، هر دو یکسان می‌مانند.",
      "همگام‌سازی",
      "همگام‌سازی یک دفترچه را روی رایانه‌های Windows و Linux و گوشی‌های Android شما یکسان نگه می‌دارد. آن را برای هر دفترچه جداگانه روشن می‌کنید. دکمه‌اش کنار قفل در نوار عنوان است و روی گوشی کنار شمار یادداشت‌ها.",
      "<b>افزودن دستگاه:</b> کد را با دوربین گوشی اسکن کنید، یا همگام‌سازی را روی دستگاه دیگر باز کنید و آن را بنویسید. هر کد یک بار و تا 10 دقیقه کار می‌کند و دستگاه تازه را روی دستگاه اول تأیید می‌کنید.",
      "<b>کد بازیابی خود را ذخیره کنید.</b> اگر همه دستگاه‌هایتان را از دست بدهید، این کد همه‌چیز را برمی‌گرداند. بدون یک دستگاه یا این کد، هیچ‌کس نمی‌تواند رونوشت روی سرور را بازیابی کند، حتی من.",
      "اگر دو دستگاه پیش از همگام شدن یک یادداشت را تغییر دهند، چیزی از دست نمی‌رود. وقتی دو متن را نتوان یکی کرد، هر دو را خواهید داشت. ترتیبی که با کشیدن به یادداشت‌ها می‌دهید و گروه‌های جمع‌شده روی هر دستگاه جدا می‌ماند.",
      "یک دفترچه می‌تواند تا 2 GB روی سرور جا بگیرد. روی گوشی، تصویرها و ضبط‌ها منتظر Wi-Fi می‌مانند مگر داده تلفن همراه را مجاز کنید. وقتی KillerNotes بسته است، گوشی حدود هر 15 دقیقه دنبال تغییرها می‌گردد، اما نه در دفترچه‌ای که گذرواژه دارد.",
      "<b>حذف</b> یک دستگاه را کنار می‌گذارد. از آن پس چیز تازه‌ای نمی‌گیرد و گوشی در همگام‌سازی بعدی رونوشت خود را حذف می‌کند. <b>خاموش کردن</b> یادداشت‌هایتان را روی دستگاه نگه می‌دارد. اگر هیچ‌کدام از دستگاه‌های شما 12 ماه همگام نشود، رونوشت روی سرور حذف می‌شود."
    ],
    "ur": [
      "آپ کی تمام ڈیوائسز پر ایک جیسا",
      "مطابقت پذیری آن کریں، فون سے کوڈ اسکین کریں یا اسے کسی اور کمپیوٹر پر لکھیں، اور سب پر وہی نوٹس، تصاویر اور ریکارڈنگز نظر آتی ہیں۔ جب تک آپ اسے آن نہ کریں یہ بند رہتی ہے، اور اس کے لیے اکاؤنٹ نہیں چاہیے۔ بھیجنے سے پہلے سب کچھ آپ کی ڈیوائس پر انکرپٹ ہوتا ہے، اور اسے صرف آپ کی ڈیوائسز اور آپ کا ریکوری کوڈ کھول سکتے ہیں۔ اسے پڑھنا میرے لیے ممکن نہیں۔",
      "کوئی اکاؤنٹ نہیں، کوئی سبسکرپشن نہیں۔ آپ کی ڈیوائسز کے درمیان مطابقت پذیری انکرپٹڈ ہے، اور جب تک آپ اسے آن نہ کریں بند رہتی ہے۔",
      "نوٹس اور آڈیو مقامی رہتے ہیں جب تک آپ انہیں برآمد یا شیئر نہ کریں یا مطابقت پذیری آن نہ کریں، جو پہلے انہیں انکرپٹ کرتی ہے۔ کوئی اکاؤنٹ، ٹیلی میٹری یا اشتہار نہیں۔",
      "مطابقت پذیری کے ساتھ دونوں ایک جیسے رہتے ہیں۔",
      "مطابقت پذیری",
      "مطابقت پذیری آپ کے Windows اور Linux کمپیوٹرز اور Android فونز پر ایک نوٹ بک کو ایک جیسا رکھتی ہے۔ اسے ہر نوٹ بک کے لیے الگ آن کیا جاتا ہے۔ بٹن ٹائٹل بار میں تالے کے ساتھ ہے، اور فون پر نوٹس کی تعداد کے ساتھ۔",
      "<b>ڈیوائس شامل کریں:</b> فون کے کیمرے سے کوڈ اسکین کریں، یا دوسری ڈیوائس پر مطابقت پذیری کھول کر اسے لکھیں۔ کوڈ ایک بار اور 10 منٹ تک کام کرتا ہے، اور نئی ڈیوائس کی تصدیق آپ پہلی ڈیوائس پر کرتے ہیں۔",
      "<b>اپنا ریکوری کوڈ محفوظ کریں۔</b> اگر آپ اپنی تمام ڈیوائسز کھو دیں تو یہ کوڈ سب کچھ واپس لے آتا ہے۔ کسی ڈیوائس یا اس کوڈ کے بغیر سرور والی کاپی کوئی واپس نہیں لا سکتا، میں بھی نہیں۔",
      "اگر دو ڈیوائسز مطابقت پذیر ہونے سے پہلے ایک ہی نوٹ بدلیں تو کچھ ضائع نہیں ہوتا۔ جب دونوں متن یکجا نہ ہو سکیں تو آپ کو دونوں ملتے ہیں۔ گھسیٹ کر بنائی گئی نوٹس کی ترتیب اور سمٹے ہوئے گروپس ہر ڈیوائس پر الگ رہتے ہیں۔",
      "ایک نوٹ بک سرور پر 2 GB تک جگہ لے سکتی ہے۔ فون پر تصاویر اور ریکارڈنگز Wi-Fi کا انتظار کرتی ہیں، جب تک آپ موبائل ڈیٹا کی اجازت نہ دیں۔ KillerNotes بند ہو تو فون تقریباً ہر 15 منٹ بعد تبدیلیاں دیکھتا ہے، لیکن پاس ورڈ والی نوٹ بک میں نہیں۔",
      "<b>ہٹائیں</b> کسی ڈیوائس کو نکال دیتا ہے۔ اس کے بعد اسے کچھ نیا نہیں ملتا، اور فون اگلی مطابقت پذیری پر اپنی کاپی حذف کر دیتا ہے۔ <b>مطابقت پذیری بند کریں</b> آپ کے نوٹس ڈیوائس پر ہی رکھتا ہے۔ اگر 12 مہینے تک آپ کی کوئی بھی ڈیوائس مطابقت پذیر نہ ہو تو سرور والی کاپی حذف کر دی جاتی ہے۔"
    ]
  };

  // Three older texts keep most of their sentences. A sentence ends with one of these marks in every language here.
  var sentence = '[^.。।۔]*[.。।۔]', lastSentence = /[^.。।۔:：]*[.。।۔]\s*$/;
  var firstTwo = new RegExp('^' + sentence + sentence), second = new RegExp('^(' + sentence + ')' + sentence);
  // Chinese says it in half a sentence.
  var nothingUploaded = { "zh": "，不會上傳任何內容", "zh-cn": "，不会上传任何内容" };

  Object.keys(texts).forEach(function (locale) {
    var words = I18N[locale];
    if (!words) return;
    keys.forEach(function (key, i) { words[key] = texts[locale][i]; });
    var space = /^(ja|zh|zh-cn)$/.test(locale) ? '' : ' ';
    if (words.app_p1) words.sy_app = words.app_p1.replace(lastSentence, '').trim() + space + words.sy_app;
    if (words.s160_privacy) words.sy_priv = words.s160_privacy.replace(firstTwo, words.sy_priv);
    if (words.and_rec_d) words.sy_rec_d = words.and_rec_d.replace(nothingUploaded[locale] || second, nothingUploaded[locale] ? '' : '$1');
  });

  // What the app does, where the texts above and in the older files list what it doesn't have. In this order: the second
  // sentence of sy_d, all of and_work_d, a last sentence for sy_app, the last sentence of app_p2, and the second and
  // third line of hero_note.
  var does = {
    "sl": ["Dokler je ne vklopite, je izklopljena.", "Zapiski, skupine, oznake, skice, Markdown in kalkulator delujejo kar na telefonu.", "Napravo dodate s kodo.", "Vse deluje na vaši napravi.", "Vaši zapiski so v datoteki na vaši napravi.", "Sinhronizacija jih šifrira, preden jo zapustijo."],
    "it": ["È disattivata finché non la attivi.", "Note, gruppi, tag, schizzi, Markdown e calcolatrice funzionano direttamente sul telefono.", "Un dispositivo si aggiunge con un codice.", "Tutto funziona sul tuo dispositivo.", "Le tue note stanno in un file sul tuo dispositivo.", "La sincronizzazione le cifra prima che lo lascino."],
    "hu": ["Ki van kapcsolva, amíg be nem kapcsolja.", "A jegyzetek, csoportok, címkék, rajzok, a Markdown és a számológép mind magán a telefonon futnak.", "Új eszközt egy kóddal adhat hozzá.", "Minden a saját eszközén fut.", "A jegyzetei egy fájlban vannak a saját eszközén.", "A szinkronizálás titkosítja őket, mielőtt elhagynák."],
    "pl": ["Jest wyłączona, dopóki jej nie włączysz.", "Notatki, grupy, tagi, szkice, Markdown i kalkulator działają w samym telefonie.", "Urządzenie dodajesz kodem.", "Wszystko działa na twoim urządzeniu.", "Twoje notatki są w pliku na twoim urządzeniu.", "Synchronizacja szyfruje notatki, zanim opuszczą urządzenie."],
    "cs": ["Dokud ji nezapnete, je vypnutá.", "Poznámky, skupiny, štítky, náčrty, Markdown i kalkulačka běží přímo v telefonu.", "Zařízení přidáte kódem.", "Vše běží na vašem zařízení.", "Vaše poznámky jsou v souboru na vašem zařízení.", "Synchronizace je zašifruje dřív, než ho opustí."],
    "es": ["Está desactivada hasta que la actives.", "Las notas, los grupos, las etiquetas, los bocetos, Markdown y la calculadora funcionan en el propio teléfono.", "Añades un dispositivo con un código.", "Todo funciona en tu propio dispositivo.", "Tus notas están en un archivo de tu propio dispositivo.", "La sincronización las cifra antes de que salgan de él."],
    "de": ["Sie ist aus, bis du sie einschaltest.", "Notizen, Gruppen, Tags, Skizzen, Markdown und der Rechner laufen direkt auf dem Handy.", "Ein Gerät fügst du mit einem Code hinzu.", "Alles läuft auf deinem eigenen Gerät.", "Deine Notizen liegen in einer Datei auf deinem eigenen Gerät.", "Die Synchronisierung verschlüsselt sie, bevor sie es verlassen."],
    "fr": ["Elle est désactivée tant que vous ne l'activez pas.", "Les notes, les groupes, les étiquettes, les croquis, Markdown et la calculatrice fonctionnent directement sur le téléphone.", "Vous ajoutez un appareil avec un code.", "Tout fonctionne sur votre propre appareil.", "Vos notes sont dans un fichier sur votre propre appareil.", "La synchronisation les chiffre avant qu'elles ne le quittent."],
    "ja": ["オンにするまでは無効です。", "ノート、グループ、タグ、スケッチ、Markdown、電卓はすべてスマートフォン本体で動作します。", "デバイスはコードで追加します。", "すべてお使いのデバイス上で動作します。", "ノートはお使いのデバイス上のファイルに保存されます。", "同期では、デバイスから送信する前に暗号化します。"],
    "tr": ["Siz açana kadar kapalıdır.", "Notlar, gruplar, etiketler, çizimler, Markdown ve hesap makinesi doğrudan telefonda çalışır.", "Bir cihazı kodla eklersiniz.", "Hepsi kendi cihazınızda çalışır.", "Notlarınız kendi cihazınızdaki bir dosyada durur.", "Senkronizasyon, notlar cihazdan çıkmadan önce onları şifreler."],
    "zh": ["同步預設關閉，由您自己開啟。", "筆記、群組、標籤、草圖、Markdown 和計算機都直接在手機上執行。", "用代碼即可新增裝置。", "一切都在您自己的裝置上執行。", "您的筆記存放在您自己裝置上的一個檔案中。", "同步會在筆記離開裝置前先加密。"],
    "zh-cn": ["同步默认关闭，由你自己打开。", "笔记、分组、标签、草图、Markdown 和计算器都直接在手机上运行。", "用代码即可添加设备。", "一切都在你自己的设备上运行。", "你的笔记存放在你自己设备上的一个文件中。", "同步会在笔记离开设备前先加密。"],
    "bn": ["আপনি চালু না করা পর্যন্ত এটি বন্ধ থাকে।", "নোট, গ্রুপ, ট্যাগ, স্কেচ, Markdown ও ক্যালকুলেটর সবই সরাসরি ফোনে চলে।", "একটি কোড দিয়ে ডিভাইস যোগ করেন।", "সবকিছু আপনার নিজের ডিভাইসেই চলে।", "আপনার নোট থাকে আপনার নিজের ডিভাইসের একটি ফাইলে।", "ডিভাইস থেকে বেরোনোর আগেই সিঙ্ক সেগুলো এনক্রিপ্ট করে।"],
    "ru": ["Она выключена, пока вы её не включите.", "Заметки, группы, теги, рисунки, Markdown и калькулятор работают в самом телефоне.", "Устройство добавляется по коду.", "Всё работает на вашем устройстве.", "Ваши заметки хранятся в файле на вашем устройстве.", "Синхронизация шифрует их до того, как они его покинут."],
    "kk": ["Оны өзіңіз қоспайынша өшірулі тұрады.", "Жазбалар, топтар, тегтер, сызбалар, Markdown және калькулятор телефонның өзінде жұмыс істейді.", "Құрылғы код арқылы қосылады.", "Бәрі өз құрылғыңызда жұмыс істейді.", "Жазбаларыңыз өз құрылғыңыздағы файлда сақталады.", "Синхрондау оларды құрылғыдан шықпай тұрып шифрлайды."],
    "vi": ["Tính năng này tắt cho đến khi bạn bật.", "Ghi chú, nhóm, nhãn, bản phác thảo, Markdown và máy tính đều chạy ngay trên điện thoại.", "Bạn thêm thiết bị bằng một mã.", "Tất cả đều chạy trên thiết bị của bạn.", "Ghi chú của bạn nằm trong một tệp trên thiết bị của bạn.", "Tính năng đồng bộ mã hóa ghi chú trước khi chúng rời thiết bị."],
    "uk": ["Вона вимкнена, доки ви її не ввімкнете.", "Нотатки, групи, теги, малюнки, Markdown і калькулятор працюють у самому телефоні.", "Пристрій додається за кодом.", "Усе працює на вашому пристрої.", "Ваші нотатки зберігаються у файлі на вашому пристрої.", "Синхронізація шифрує їх до того, як вони його залишать."],
    "nb": ["Den er av til du slår den på.", "Notater, grupper, etiketter, skisser, Markdown og kalkulatoren kjører på selve telefonen.", "Du legger til en enhet med en kode.", "Alt kjører på din egen enhet.", "Notatene dine ligger i en fil på din egen enhet.", "Synkroniseringen krypterer dem før de forlater den."],
    "pt": ["Ela fica desativada até você ativar.", "Notas, grupos, tags, esboços, Markdown e a calculadora funcionam no próprio celular.", "Você adiciona um dispositivo com um código.", "Tudo funciona no seu próprio dispositivo.", "Suas notas ficam em um arquivo no seu próprio dispositivo.", "A sincronização as criptografa antes que saiam dele."],
    "sv": ["Den är av tills du slår på den.", "Anteckningar, grupper, taggar, skisser, Markdown och kalkylatorn körs i själva mobilen.", "Du lägger till en enhet med en kod.", "Allt körs på din egen enhet.", "Dina anteckningar ligger i en fil på din egen enhet.", "Synkroniseringen krypterar dem innan de lämnar den."],
    "ko": ["직접 켜기 전까지는 꺼져 있습니다.", "메모, 그룹, 태그, 스케치, Markdown, 계산기가 모두 휴대폰 자체에서 실행됩니다.", "기기는 코드로 추가합니다.", "모든 것이 내 기기에서 실행됩니다.", "메모는 내 기기의 파일에 저장됩니다.", "동기화할 때는 메모가 기기를 떠나기 전에 암호화합니다."],
    "ar": ["تبقى المزامنة متوقفة حتى تشغّلها.", "تعمل الملاحظات والمجموعات والوسوم والرسومات وMarkdown والآلة الحاسبة على الهاتف نفسه.", "تضيف جهازًا باستخدام رمز.", "كل شيء يعمل على جهازك.", "ملاحظاتك محفوظة في ملف على جهازك.", "تشفّرها المزامنة قبل أن تغادره."],
    "he": ["הסנכרון כבוי עד שמפעילים אותו.", "הערות, קבוצות, תגיות, סקיצות, Markdown והמחשבון פועלים בטלפון עצמו.", "מוסיפים מכשיר באמצעות קוד.", "הכול פועל במכשיר שלך.", "ההערות שלך נמצאות בקובץ במכשיר שלך.", "הסנכרון מצפין אותן לפני שהן יוצאות ממנו."],
    "fa": ["تا وقتی روشنش نکنید خاموش است.", "یادداشت‌ها، گروه‌ها، برچسب‌ها، طرح‌ها، Markdown و ماشین‌حساب همگی روی خود گوشی اجرا می‌شوند.", "دستگاه را با یک کد اضافه می‌کنید.", "همه چیز روی دستگاه خودتان اجرا می‌شود.", "یادداشت‌های شما در فایلی روی دستگاه خودتان است.", "همگام‌سازی پیش از خروج از دستگاه آن‌ها را رمزگذاری می‌کند."],
    "ur": ["جب تک آپ اسے آن نہ کریں یہ بند رہتی ہے۔", "نوٹس، گروپس، ٹیگز، خاکے، Markdown اور کیلکولیٹر سب خود فون پر چلتے ہیں۔", "ڈیوائس ایک کوڈ سے شامل ہوتی ہے۔", "سب کچھ آپ کی اپنی ڈیوائس پر چلتا ہے۔", "آپ کے نوٹس آپ کی اپنی ڈیوائس کی ایک فائل میں رہتے ہیں۔", "مطابقت پذیری انہیں ڈیوائس سے نکلنے سے پہلے انکرپٹ کرتی ہے۔"],
    "hi": ["जब तक आप इसे चालू न करें, यह बंद रहता है।", "नोट, समूह, टैग, स्केच, Markdown और कैलकुलेटर सब फ़ोन पर ही चलते हैं।", "आप कोड से डिवाइस जोड़ते हैं।", "सब कुछ आपके अपने डिवाइस पर चलता है।", "आपके नोट आपके अपने डिवाइस की एक फ़ाइल में रहते हैं।", "सिंक उन्हें डिवाइस से बाहर जाने से पहले एन्क्रिप्ट करता है।"],
    "id": ["Fitur ini mati sampai Anda mengaktifkannya.", "Catatan, grup, tag, sketsa, Markdown, dan kalkulator semuanya berjalan di ponsel itu sendiri.", "Anda menambahkan perangkat dengan sebuah kode.", "Semuanya berjalan di perangkat Anda sendiri.", "Catatan Anda berada dalam satu file di perangkat Anda sendiri.", "Sinkronisasi mengenkripsinya sebelum meninggalkan perangkat."]
  };
  var secondSentence = new RegExp('^(' + sentence + '\\s*)' + sentence), nextToLast = /[^.。।۔:：]*[.。।۔](\s*[^.。।۔]*[.。।۔])\s*$/;

  Object.keys(does).forEach(function (locale) {
    var words = I18N[locale], say = does[locale];
    if (!words) return;
    var space = /^(ja|zh|zh-cn)$/.test(locale) ? '' : ' ';
    words.sy_d = words.sy_d.replace(secondSentence, '$1' + say[0]);
    words.and_work_d = say[1];
    words.sy_app = words.sy_app.replace(nextToLast, '$1') + space + say[2];
    if (words.app_p2) words.app_p2 = words.app_p2.replace(lastSentence, '') + space + say[3];
    if (words.hero_note) words.hero_note = words.hero_note.split(/<br\s*\/?>/)[0] + '<br>' + say[4] + '<br>' + say[5];
  });
}());
