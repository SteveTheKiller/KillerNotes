// Note and group workflows, shared by the landing, help and technical pages.
(function () {
  var updates = {
  "it": [
    "Fai clic destro su una nota per aprire la sua scheda: fissaggio, condivisione, esportazione, cronologia, colore, tag e gruppo. Duplica (<code>Alt+Shift+U</code>) crea una copia; Salva come modello (<code>Alt+Shift+T</code>) la copia nel gruppo dei modelli. Seleziona più note per modificarne insieme fissaggio, colore, tag o gruppo.",
    "Gestione gruppi nella barra laterale (<code>Alt+Shift+O</code>) apre un albero dei gruppi ricercabile e un elenco di note ordinabile. Trascina le note nei gruppi o i gruppi nei gruppi padre; il clic destro apre le stesse schede della barra laterale. La scheda del gruppo offre nome, colore, gruppo padre e ruoli modello e giornaliero. <code>Alt+Shift+H</code> crea una nota nel gruppo selezionato; <code>Alt+Shift+Z</code> comprime tutti i gruppi. <code>Ctrl+Z</code> annulla le modifiche organizzative.",
    "La freccia accanto a Nuova nota apre note Markdown, modelli, nota di oggi, una nota in un gruppo scelto e importazione di cartelle (<code>Alt+Shift+I</code>). Fai clic su Esporta tutte le note come Markdown nella barra laterale, oppure premi <code>Alt+E</code>, per scegliere direttamente una cartella di esportazione.",
    "Contrassegna un gruppo come gruppo dei modelli nella sua scheda aperta con il clic destro. Le sue note compaiono nel menu Nuova nota sotto Nuova nota da modello, accessibile anche con <code>Alt+T</code>. Spostare una nota dentro o fuori dal gruppo cambia il suo ruolo di modello.",
    "Scegli Nuova nota Markdown nel menu Nuova nota (<code>Alt+N</code>). Il controllo Testo formattato / Markdown nella scheda della nota aperta con il clic destro converte una nota alla volta (<code>Alt+F</code>), avvisando prima di una conversione con perdite.",
    "Fai clic su Esporta tutte le note come Markdown nella barra laterale, oppure premi <code>Alt+E</code>, per scegliere una cartella per l'intero blocco note. I gruppi diventano sottocartelle; i metadati iniziali contengono titoli, tag e date."
  ],
  "es": [
    "Haz clic derecho en una nota para abrir su tarjeta: fijar, compartir, exportar, historial, color, etiquetas y grupo. Duplicar (<code>Alt+Shift+U</code>) crea una copia; Guardar como plantilla (<code>Alt+Shift+T</code>) la copia al grupo de plantillas. Selecciona varias notas para cambiar juntas su fijación, color, etiquetas o grupo.",
    "Administrador de grupos en la barra lateral (<code>Alt+Shift+O</code>) abre un árbol de grupos con búsqueda y una lista de notas ordenable. Arrastra notas a grupos o grupos a sus grupos superiores; el clic derecho abre las mismas tarjetas que la barra lateral. La tarjeta del grupo permite cambiar nombre, color, grupo superior y funciones de plantilla y notas diarias. <code>Alt+Shift+H</code> crea una nota en el grupo seleccionado; <code>Alt+Shift+Z</code> contrae todos los grupos. <code>Ctrl+Z</code> deshace los cambios de organización.",
    "La flecha junto a Nueva nota abre notas Markdown, plantillas, la nota de hoy, una nota en un grupo elegido e importación de carpetas (<code>Alt+Shift+I</code>). Haz clic en Exportar todas las notas como Markdown en la barra lateral, o pulsa <code>Alt+E</code>, para elegir directamente una carpeta de exportación.",
    "Marca un grupo como grupo de plantillas en su tarjeta de clic derecho. Sus notas aparecen en el menú Nueva nota, bajo Nueva nota desde plantilla, también accesible con <code>Alt+T</code>. Mover una nota dentro o fuera de ese grupo determina si es una plantilla.",
    "Elige Nueva nota Markdown en el menú Nueva nota (<code>Alt+N</code>). El control Texto enriquecido / Markdown de la tarjeta de clic derecho convierte una nota a la vez (<code>Alt+F</code>), con un aviso antes de una conversión con pérdidas.",
    "Haz clic en Exportar todas las notas como Markdown en la barra lateral, o pulsa <code>Alt+E</code>, para elegir una carpeta para todo el bloc de notas. Los grupos se convierten en subcarpetas; los metadatos iniciales incluyen títulos, etiquetas y fechas."
  ],
  "de": [
    "Ein Rechtsklick auf eine Notiz öffnet ihre Karte: Anheften, Teilen, Export, Verlauf, Farbe, Tags und Gruppe. Duplizieren (<code>Alt+Shift+U</code>) erstellt eine Kopie; Als Vorlage speichern (<code>Alt+Shift+T</code>) kopiert sie in die Vorlagengruppe. Wähle mehrere Notizen, um Anheftung, Farbe, Tags oder Gruppe gemeinsam zu ändern.",
    "Gruppenverwaltung in der Seitenleiste (<code>Alt+Shift+O</code>) öffnet einen durchsuchbaren Gruppenbaum und eine sortierbare Notizliste. Ziehe Notizen in Gruppen oder Gruppen in übergeordnete Gruppen; ein Rechtsklick öffnet dieselben Karten wie in der Seitenleiste. Die Gruppenkarte bietet Name, Farbe, übergeordnete Gruppe sowie Vorlagen- und Tagesnotizrolle. <code>Alt+Shift+H</code> erstellt eine Notiz in der ausgewählten Gruppe; <code>Alt+Shift+Z</code> klappt alle Gruppen ein. <code>Ctrl+Z</code> macht Änderungen an der Organisation rückgängig.",
    "Der Pfeil neben Neue Notiz öffnet Markdown-Notizen, Vorlagen, die heutige Notiz, eine Notiz in einer gewählten Gruppe und den Ordnerimport (<code>Alt+Shift+I</code>). Klicke in der Seitenleiste auf Alle Notizen als Markdown exportieren oder drücke <code>Alt+E</code>, um direkt einen Exportordner auszuwählen.",
    "Markiere eine Gruppe auf ihrer Rechtsklickkarte als Vorlagengruppe. Ihre Notizen erscheinen im Menü Neue Notiz unter Neue Notiz aus Vorlage; auch <code>Alt+T</code> öffnet die Auswahl. Eine Notiz wird durch Verschieben in diese Gruppe zur Vorlage und durch Herausnehmen wieder zur normalen Notiz.",
    "Wähle Neue Markdown-Notiz im Menü Neue Notiz (<code>Alt+N</code>). Der Schalter Rich Text / Markdown auf der Rechtsklickkarte wandelt jeweils eine Notiz um (<code>Alt+F</code>) und warnt vor einer verlustbehafteten Umwandlung.",
    "Klicke in der Seitenleiste auf Alle Notizen als Markdown exportieren oder drücke <code>Alt+E</code>, um einen Ordner für das gesamte Notizbuch auszuwählen. Gruppen werden zu Unterordnern; die Metadaten am Dateianfang enthalten Titel, Tags und Datumsangaben."
  ],
  "fr": [
    "Un clic droit sur une note ouvre sa fiche : épinglage, partage, exportation, historique, couleur, étiquettes et groupe. Dupliquer (<code>Alt+Shift+U</code>) crée une copie ; Enregistrer comme modèle (<code>Alt+Shift+T</code>) la copie dans le groupe des modèles. Sélectionnez plusieurs notes pour modifier ensemble leur épinglage, couleur, étiquettes ou groupe.",
    "Gestionnaire de groupes dans la barre latérale (<code>Alt+Shift+O</code>) ouvre une arborescence de groupes avec recherche et une liste de notes triable. Glissez les notes dans les groupes ou les groupes dans leurs parents ; le clic droit ouvre les mêmes fiches que la barre latérale. La fiche du groupe propose nom, couleur, parent et rôles de modèle et de notes quotidiennes. <code>Alt+Shift+H</code> crée une note dans le groupe sélectionné ; <code>Alt+Shift+Z</code> replie tous les groupes. <code>Ctrl+Z</code> annule les changements d'organisation.",
    "La flèche à côté de Nouvelle note ouvre les notes Markdown, les modèles, la note du jour, une note dans un groupe choisi et l'importation de dossiers (<code>Alt+Shift+I</code>). Cliquez sur Exporter toutes les notes en Markdown dans la barre latérale ou appuyez sur <code>Alt+E</code> pour choisir directement un dossier d'exportation.",
    "Marquez un groupe comme groupe de modèles dans sa fiche accessible par clic droit. Ses notes apparaissent dans le menu Nouvelle note, sous Nouvelle note à partir d'un modèle, également accessible avec <code>Alt+T</code>. Déplacer une note dans ce groupe ou l'en sortir détermine si elle sert de modèle.",
    "Choisissez Nouvelle note Markdown dans le menu Nouvelle note (<code>Alt+N</code>). Le contrôle Texte enrichi / Markdown de la fiche accessible par clic droit convertit une note à la fois (<code>Alt+F</code>), avec un avertissement avant toute conversion avec pertes.",
    "Cliquez sur Exporter toutes les notes en Markdown dans la barre latérale ou appuyez sur <code>Alt+E</code> pour choisir un dossier pour tout le bloc-notes. Les groupes deviennent des sous-dossiers ; les métadonnées initiales contiennent titres, étiquettes et dates."
  ],
  "pt": [
    "Clique com o botão direito em uma nota para abrir seu cartão: fixar, compartilhar, exportar, histórico, cor, etiquetas e grupo. Duplicar (<code>Alt+Shift+U</code>) cria uma cópia; Salvar como modelo (<code>Alt+Shift+T</code>) a copia para o grupo de modelos. Selecione várias notas para alterar juntas a fixação, a cor, as etiquetas ou o grupo.",
    "Gerenciador de grupos na barra lateral (<code>Alt+Shift+O</code>) abre uma árvore de grupos com busca e uma lista de notas ordenável. Arraste notas para grupos ou grupos para grupos superiores; o clique direito abre os mesmos cartões da barra lateral. O cartão do grupo permite alterar nome, cor, grupo superior e funções de modelo e notas diárias. <code>Alt+Shift+H</code> cria uma nota no grupo selecionado; <code>Alt+Shift+Z</code> recolhe todos os grupos. <code>Ctrl+Z</code> desfaz alterações na organização.",
    "A seta ao lado de Nova nota abre notas Markdown, modelos, a nota de hoje, uma nota em um grupo escolhido e importação de pastas (<code>Alt+Shift+I</code>). Clique em Exportar todas as notas como Markdown na barra lateral ou pressione <code>Alt+E</code> para escolher diretamente uma pasta de exportação.",
    "Marque um grupo como grupo de modelos no cartão aberto com o botão direito. Suas notas aparecem no menu Nova nota, em Nova nota a partir de modelo, também acessível com <code>Alt+T</code>. Mover uma nota para dentro ou para fora desse grupo determina se ela é um modelo.",
    "Escolha Nova nota Markdown no menu Nova nota (<code>Alt+N</code>). O controle Texto formatado / Markdown no cartão aberto com o botão direito converte uma nota por vez (<code>Alt+F</code>), com um aviso antes de uma conversão com perdas.",
    "Clique em Exportar todas as notas como Markdown na barra lateral ou pressione <code>Alt+E</code> para escolher uma pasta para todo o bloco de notas. Os grupos viram subpastas; os metadados iniciais contêm títulos, etiquetas e datas."
  ],
  "nb": [
    "Høyreklikk en note for å åpne kortet: festing, deling, eksport, historikk, farge, etiketter og gruppe. Dupliser (<code>Alt+Shift+U</code>) lager en kopi; Lagre som mal (<code>Alt+Shift+T</code>) kopierer den til malgruppen. Velg flere noter for å endre festing, farge, etiketter eller gruppe samlet.",
    "Gruppebehandling på sidelinjen (<code>Alt+Shift+O</code>) åpner et søkbart gruppetre og en sorterbar noteliste. Dra noter inn i grupper eller grupper inn i overordnede grupper; høyreklikk åpner de samme kortene som i sidelinjen. Gruppekortet tilbyr navn, farge, overordnet gruppe og roller for maler og dagsnoter. <code>Alt+Shift+H</code> lager en note i valgt gruppe; <code>Alt+Shift+Z</code> slår sammen alle grupper. <code>Ctrl+Z</code> angrer endringer i organiseringen.",
    "Pilen ved siden av Ny note åpner Markdown-notater, maler, dagens notat, et notat i en valgt gruppe og mappeimport (<code>Alt+Shift+I</code>). Klikk Eksporter alle notater som Markdown på sidelinjen, eller trykk <code>Alt+E</code>, for å velge en eksportmappe direkte.",
    "Merk en gruppe som malgruppe på høyreklikkortet. Notene i gruppen vises i Ny note-menyen under Ny note fra mal, eller trykk <code>Alt+T</code>. Når en note flyttes inn i eller ut av gruppen, endres det om den er en mal.",
    "Velg Ny Markdown-note i Ny note-menyen (<code>Alt+N</code>). Rik tekst / Markdown-kontrollen på notens høyreklikkort konverterer én note om gangen (<code>Alt+F</code>), med en advarsel før konvertering med tap.",
    "Klikk Eksporter alle notater som Markdown på sidelinjen, eller trykk <code>Alt+E</code>, for å velge en mappe for hele notatboken. Grupper blir undermapper; metadataene først i filen inneholder titler, etiketter og datoer."
  ],
  "sl": [
    "Z desnim klikom na zapisek odprete njegovo kartico: pripenjanje, deljenje, izvoz, zgodovina, barva, oznake in skupina. Podvoji (<code>Alt+Shift+U</code>) ustvari kopijo; Shrani kot predlogo (<code>Alt+Shift+T</code>) jo kopira v skupino predlog. Izberite več zapiskov, da jim skupaj spremenite pripetost, barvo, oznake ali skupino.",
    "Upravitelj skupin v stranski vrstici (<code>Alt+Shift+O</code>) odpre drevo skupin z iskanjem in razvrstljiv seznam zapiskov. Povlecite zapiske v skupine ali skupine v nadrejene skupine; desni klik odpre iste kartice kot stranska vrstica. Kartica skupine ponuja ime, barvo, nadrejeno skupino ter vlogi za predloge in dnevne zapiske. <code>Alt+Shift+H</code> ustvari zapisek v izbrani skupini; <code>Alt+Shift+Z</code> strne vse skupine. <code>Ctrl+Z</code> razveljavi spremembe razporeditve.",
    "Puščica ob Nov zapisek odpre zapiske Markdown, predloge, današnji zapisek, zapisek v izbrani skupini in uvoz mape (<code>Alt+Shift+I</code>). Kliknite Izvozi vse zapiske kot Markdown v stranski vrstici ali pritisnite <code>Alt+E</code>, da neposredno izberete mapo za izvoz.",
    "Na kartici skupine, ki jo odprete z desnim klikom, jo označite kot skupino predlog. Njeni zapiski se pojavijo v meniju Nov zapisek pod Nov zapisek iz predloge, ali pritisnite <code>Alt+T</code>. Premik zapiska v to skupino ali iz nje določa, ali je predloga.",
    "V meniju Nov zapisek izberite Nov zapisek Markdown (<code>Alt+N</code>). Stikalo Obogateno besedilo / Markdown na kartici zapiska z desnim klikom pretvori po en zapisek (<code>Alt+F</code>) in pred pretvorbo z izgubami opozori.",
    "Kliknite Izvozi vse zapiske kot Markdown v stranski vrstici ali pritisnite <code>Alt+E</code>, da izberete mapo za celoten beležnik. Skupine postanejo podmape; začetni metapodatki vsebujejo naslove, oznake in datume."
  ],
  "pl": [
    "Kliknij notatkę prawym przyciskiem, aby otworzyć jej kartę: przypinanie, udostępnianie, eksport, historia, kolor, tagi i grupa. Duplikuj (<code>Alt+Shift+U</code>) tworzy kopię; Zapisz jako szablon (<code>Alt+Shift+T</code>) kopiuje ją do grupy szablonów. Zaznacz kilka notatek, aby wspólnie zmienić przypięcie, kolor, tagi lub grupę.",
    "Menedżer grup na bocznym pasku (<code>Alt+Shift+O</code>) otwiera drzewo grup z wyszukiwaniem i sortowalną listę notatek. Przeciągaj notatki do grup lub grupy do grup nadrzędnych; prawy przycisk otwiera te same karty co pasek boczny. Karta grupy pozwala zmienić nazwę, kolor, grupę nadrzędną oraz role szablonów i notatek dziennych. <code>Alt+Shift+H</code> tworzy notatkę w wybranej grupie; <code>Alt+Shift+Z</code> zwija wszystkie grupy. <code>Ctrl+Z</code> cofa zmiany organizacji.",
    "Strzałka obok Nowa notatka otwiera notatki Markdown, szablony, dzisiejszą notatkę, notatkę w wybranej grupie i import folderu (<code>Alt+Shift+I</code>). Kliknij Eksportuj wszystkie notatki jako Markdown na pasku bocznym lub naciśnij <code>Alt+E</code>, aby od razu wybrać folder eksportu.",
    "Oznacz grupę jako grupę szablonów na jej karcie otwieranej prawym przyciskiem. Jej notatki pojawią się w menu Nowa notatka pod Nowa notatka z szablonu; możesz też nacisnąć <code>Alt+T</code>. Przeniesienie notatki do tej grupy lub poza nią określa, czy jest szablonem.",
    "Wybierz Nowa notatka Markdown w menu Nowa notatka (<code>Alt+N</code>). Przełącznik Tekst sformatowany / Markdown na karcie notatki otwieranej prawym przyciskiem konwertuje jedną notatkę naraz (<code>Alt+F</code>), ostrzegając przed konwersją ze stratami.",
    "Kliknij Eksportuj wszystkie notatki jako Markdown na pasku bocznym lub naciśnij <code>Alt+E</code>, aby wybrać folder dla całego notatnika. Grupy stają się podfolderami; metadane na początku zawierają tytuły, tagi i daty."
  ],
  "cs": [
    "Kliknutím pravým tlačítkem na poznámku otevřete její kartu: připnutí, sdílení, export, historii, barvu, štítky a skupinu. Duplikovat (<code>Alt+Shift+U</code>) vytvoří kopii; Uložit jako šablonu (<code>Alt+Shift+T</code>) ji zkopíruje do skupiny šablon. Vyberte více poznámek a změňte jejich připnutí, barvu, štítky nebo skupinu společně.",
    "Správce skupin na postranní liště (<code>Alt+Shift+O</code>) otevře prohledávatelný strom skupin a řaditelný seznam poznámek. Přetahujte poznámky do skupin nebo skupiny do nadřazených skupin; pravé tlačítko otevře stejné karty jako postranní panel. Karta skupiny nabízí název, barvu, nadřazenou skupinu a role šablon a denních poznámek. <code>Alt+Shift+H</code> vytvoří poznámku ve vybrané skupině; <code>Alt+Shift+Z</code> sbalí všechny skupiny. <code>Ctrl+Z</code> vrátí změny uspořádání.",
    "Šipka vedle Nová poznámka otevře poznámky Markdown, šablony, dnešní poznámku, poznámku ve vybrané skupině a import složky (<code>Alt+Shift+I</code>). Klikněte na Exportovat všechny poznámky jako Markdown na postranní liště nebo stiskněte <code>Alt+E</code> a rovnou vyberte složku pro export.",
    "Na kartě skupiny otevřené pravým tlačítkem ji označte jako skupinu šablon. Její poznámky se objeví v nabídce Nová poznámka pod Nová poznámka ze šablony; můžete také stisknout <code>Alt+T</code>. Přesunutí poznámky do této skupiny nebo z ní určuje, zda je šablonou.",
    "V nabídce Nová poznámka zvolte Nová poznámka Markdown (<code>Alt+N</code>). Přepínač Formátovaný text / Markdown na kartě poznámky otevřené pravým tlačítkem převádí jednu poznámku po druhé (<code>Alt+F</code>) a před ztrátovým převodem varuje.",
    "Klikněte na Exportovat všechny poznámky jako Markdown na postranní liště nebo stiskněte <code>Alt+E</code> a vyberte složku pro celý zápisník. Skupiny se stanou podsložkami; úvodní metadata obsahují názvy, štítky a data."
  ],
  "hu": [
    "Kattints jobb gombbal egy jegyzetre a kártyájához: rögzítés, megosztás, exportálás, előzmények, szín, címkék és csoport. A Másolat készítése (<code>Alt+Shift+U</code>) másolatot hoz létre; a Mentés sablonként (<code>Alt+Shift+T</code>) a sabloncsoportba másolja. Jelölj ki több jegyzetet a rögzítés, szín, címkék vagy csoport együttes módosításához.",
    "Az oldalsáv Csoportkezelő gombja (<code>Alt+Shift+O</code>) kereshető csoportfát és rendezhető jegyzetlistát nyit meg. Húzd a jegyzeteket csoportokba, a csoportokat pedig szülőcsoportokba; jobb kattintással az oldalsávval azonos kártyák nyílnak meg. A csoportkártyán név, szín, szülőcsoport, valamint sablon- és napi szerep állítható. Az <code>Alt+Shift+H</code> jegyzetet készít a kijelölt csoportban; az <code>Alt+Shift+Z</code> minden csoportot összecsuk. A <code>Ctrl+Z</code> visszavonja a rendezési változtatásokat.",
    "Az Új jegyzet melletti nyíl megnyitja a Markdown-jegyzet, sablon, mai jegyzet, választott csoportba kerülő jegyzet és mappaimportálás (<code>Alt+Shift+I</code>) lehetőségeit. Kattints az oldalsáv Minden jegyzet exportálása Markdownként gombjára, vagy nyomj <code>Alt+E</code>-t az exportálási mappa közvetlen kiválasztásához.",
    "Jelölj ki egy csoportot sabloncsoportként a jobb kattintással megnyitott kártyáján. Jegyzetei az Új jegyzet menü Új jegyzet sablonból pontjában jelennek meg, vagy nyomj <code>Alt+T</code>-t. A csoportba helyezés vagy onnan kivétel határozza meg, hogy egy jegyzet sablon-e.",
    "Az Új jegyzet menüben válaszd az Új Markdown-jegyzet lehetőséget (<code>Alt+N</code>). A jegyzet jobb kattintásos kártyáján a Formázott szöveg / Markdown kapcsoló egyszerre egy jegyzetet alakít át (<code>Alt+F</code>), veszteséges átalakítás előtt figyelmeztetéssel.",
    "Kattints az oldalsáv Minden jegyzet exportálása Markdownként gombjára, vagy nyomj <code>Alt+E</code>-t a teljes jegyzetfüzet mappájának kiválasztásához. A csoportok almappák lesznek; a kezdő metaadatok címeket, címkéket és dátumokat tartalmaznak."
  ],
  "tr": [
    "Bir notun kartını açmak için sağ tıklayın: sabitleme, paylaşma, dışa aktarma, geçmiş, renk, etiketler ve grup. Çoğalt (<code>Alt+Shift+U</code>) bir kopya oluşturur; Şablon olarak kaydet (<code>Alt+Shift+T</code>) notu şablon grubuna kopyalar. Sabitleme, renk, etiket veya grubu birlikte değiştirmek için birden fazla not seçin.",
    "Yan çubuktaki Grup yöneticisi (<code>Alt+Shift+O</code>), aranabilir bir grup ağacı ve sıralanabilir not listesi açar. Notları gruplara, grupları üst gruplara sürükleyin; sağ tıklama yan çubuktaki kartların aynısını açar. Grup kartında ad, renk, üst grup, şablon ve günlük not rolleri bulunur. <code>Alt+Shift+H</code> seçili grupta not oluşturur; <code>Alt+Shift+Z</code> tüm grupları daraltır. <code>Ctrl+Z</code> düzenleme değişikliklerini geri alır.",
    "Yeni not yanındaki ok; Markdown notlarını, şablonları, bugünün notunu, seçilen grupta bir notu ve klasör içe aktarmayı (<code>Alt+Shift+I</code>) açar. Dışa aktarma klasörünü doğrudan seçmek için kenar çubuğunda Tüm notları Markdown olarak dışa aktar'a tıklayın veya <code>Alt+E</code> tuşlarına basın.",
    "Sağ tıklama kartında bir grubu şablon grubu olarak işaretleyin. Notları, Yeni not menüsünde Şablondan yeni not altında görünür; <code>Alt+T</code> de aynı listeyi açar. Bir notu bu gruba taşımak veya gruptan çıkarmak şablon olup olmadığını belirler.",
    "Yeni not menüsünde Yeni Markdown notu seçeneğini kullanın (<code>Alt+N</code>). Notun sağ tıklama kartındaki Zengin metin / Markdown denetimi her seferinde bir notu dönüştürür (<code>Alt+F</code>), kayıplı dönüşüm öncesinde uyarır.",
    "Tüm not defteri için bir klasör seçmek üzere kenar çubuğunda Tüm notları Markdown olarak dışa aktar'a tıklayın veya <code>Alt+E</code> tuşlarına basın. Gruplar alt klasörlere dönüşür; başlangıç meta verileri başlıkları, etiketleri ve tarihleri taşır."
  ],
  "ru": [
    "Щёлкните заметку правой кнопкой, чтобы открыть её карточку: закрепление, общий доступ, экспорт, история, цвет, метки и группа. Дублировать (<code>Alt+Shift+U</code>) создаёт копию; Сохранить как шаблон (<code>Alt+Shift+T</code>) копирует её в группу шаблонов. Выделите несколько заметок, чтобы вместе изменить закрепление, цвет, метки или группу.",
    "Менеджер групп на боковой панели (<code>Alt+Shift+O</code>) открывает дерево групп с поиском и сортируемый список заметок. Перетаскивайте заметки в группы, а группы в родительские группы; правая кнопка открывает те же карточки, что и боковая панель. Карточка группы позволяет менять имя, цвет, родителя и назначение для шаблонов и ежедневных заметок. <code>Alt+Shift+H</code> создаёт заметку в выбранной группе; <code>Alt+Shift+Z</code> сворачивает все группы. <code>Ctrl+Z</code> отменяет изменения организации.",
    "Стрелка рядом с Новая заметка открывает заметки Markdown, шаблоны, сегодняшнюю заметку, заметку в выбранной группе и импорт папки (<code>Alt+Shift+I</code>). Нажмите Экспортировать все заметки как Markdown на боковой панели или <code>Alt+E</code>, чтобы сразу выбрать папку экспорта.",
    "Отметьте группу как группу шаблонов в её карточке, открытой правой кнопкой. Её заметки появятся в меню Новая заметка, в пункте Новая заметка из шаблона; можно также нажать <code>Alt+T</code>. Перемещение заметки в эту группу или из неё определяет, является ли она шаблоном.",
    "Выберите Новая заметка Markdown в меню Новая заметка (<code>Alt+N</code>). Переключатель Форматированный текст / Markdown в карточке заметки, открытой правой кнопкой, преобразует по одной заметке (<code>Alt+F</code>), предупреждая перед преобразованием с потерями.",
    "Нажмите Экспортировать все заметки как Markdown на боковой панели или <code>Alt+E</code>, чтобы выбрать папку для всего блокнота. Группы становятся подпапками; начальные метаданные содержат названия, теги и даты."
  ],
  "uk": [
    "Клацніть нотатку правою кнопкою, щоб відкрити її картку: закріплення, поширення, експорт, історія, колір, мітки та група. Дублювати (<code>Alt+Shift+U</code>) створює копію; Зберегти як шаблон (<code>Alt+Shift+T</code>) копіює її до групи шаблонів. Виберіть кілька нотаток, щоб разом змінити закріплення, колір, мітки або групу.",
    "Менеджер груп на бічній панелі (<code>Alt+Shift+O</code>) відкриває дерево груп із пошуком і список нотаток із сортуванням. Перетягуйте нотатки до груп, а групи до батьківських груп; права кнопка відкриває ті самі картки, що й бічна панель. Картка групи дає змогу змінити назву, колір, батьківську групу та ролі шаблонів і щоденних нотаток. <code>Alt+Shift+H</code> створює нотатку у вибраній групі; <code>Alt+Shift+Z</code> згортає всі групи. <code>Ctrl+Z</code> скасовує зміни впорядкування.",
    "Стрілка поруч із Нова нотатка відкриває нотатки Markdown, шаблони, сьогоднішню нотатку, нотатку у вибраній групі та імпорт папки (<code>Alt+Shift+I</code>). Натисніть Експортувати всі нотатки як Markdown на бічній панелі або <code>Alt+E</code>, щоб одразу вибрати папку експорту.",
    "Позначте групу як групу шаблонів у її картці, відкритій правою кнопкою. Її нотатки з'являться в меню Нова нотатка, у пункті Нова нотатка із шаблону; можна також натиснути <code>Alt+T</code>. Переміщення нотатки до цієї групи або з неї визначає, чи є вона шаблоном.",
    "Виберіть Нова нотатка Markdown у меню Нова нотатка (<code>Alt+N</code>). Перемикач Форматований текст / Markdown у картці нотатки, відкритій правою кнопкою, перетворює по одній нотатці (<code>Alt+F</code>), попереджаючи перед перетворенням із втратами.",
    "Натисніть Експортувати всі нотатки як Markdown на бічній панелі або <code>Alt+E</code>, щоб вибрати папку для всього блокнота. Групи стають підпапками; початкові метадані містять назви, теги й дати."
  ],
  "kk": [
    "Жазбаның картасын ашу үшін оны тінтуірдің оң жақ түймесімен басыңыз: бекіту, бөлісу, экспорт, тарих, түс, тегтер және топ. Көшірмесін жасау (<code>Alt+Shift+U</code>) көшірме жасайды; Үлгі ретінде сақтау (<code>Alt+Shift+T</code>) оны үлгілер тобына көшіреді. Бекітуін, түсін, тегтерін немесе тобын бірге өзгерту үшін бірнеше жазбаны таңдаңыз.",
    "Бүйірлік жолақтағы Топтар менеджері (<code>Alt+Shift+O</code>) іздеуі бар топтар ағашын және сұрыпталатын жазбалар тізімін ашады. Жазбаларды топтарға, топтарды ата-аналық топтарға сүйреңіз; оң жақ түйме бүйірлік жолақтағы карталарды ашады. Топ картасында атау, түс, ата-аналық топ, үлгі және күнделікті жазба рөлдері бар. <code>Alt+Shift+H</code> таңдалған топта жазба жасайды; <code>Alt+Shift+Z</code> барлық топтарды жияды. <code>Ctrl+Z</code> реттеу өзгерістерін болдырмайды.",
    "Жаңа жазба жанындағы көрсеткі Markdown жазбаларын, үлгілерді, бүгінгі жазбаны, таңдалған топтағы жазбаны және қалтаны импорттауды (<code>Alt+Shift+I</code>) ашады. Экспорт қалтасын бірден таңдау үшін бүйірлік тақтадағы Барлық жазбаларды Markdown ретінде экспорттау түймесін басыңыз немесе <code>Alt+E</code> басыңыз.",
    "Оң жақ түймемен ашылған топ картасында оны үлгілер тобы ретінде белгілеңіз. Оның жазбалары Жаңа жазба мәзіріндегі Үлгіден жаңа жазба тармағында көрінеді; <code>Alt+T</code> де осы тізімді ашады. Жазбаны бұл топқа кіргізу немесе одан шығару оның үлгі болуын анықтайды.",
    "Жаңа жазба мәзірінен Жаңа Markdown жазбасы тармағын таңдаңыз (<code>Alt+N</code>). Жазбаның оң жақ түймемен ашылған картасындағы Пішімделген мәтін / Markdown ауыстырғышы бір жазбаны түрлендіреді (<code>Alt+F</code>), жоғалтумен түрлендіру алдында ескертеді.",
    "Бүкіл блокнотқа арналған қалтаны таңдау үшін бүйірлік тақтадағы Барлық жазбаларды Markdown ретінде экспорттау түймесін басыңыз немесе <code>Alt+E</code> басыңыз. Топтар ішкі қалталарға айналады; бастапқы метадеректерде тақырыптар, тегтер және күндер сақталады."
  ],
  "vi": [
    "Nhấp chuột phải vào ghi chú để mở thẻ: ghim, chia sẻ, xuất, lịch sử, màu, thẻ gắn và nhóm. Nhân bản (<code>Alt+Shift+U</code>) tạo bản sao; Lưu làm mẫu (<code>Alt+Shift+T</code>) sao chép ghi chú vào nhóm mẫu. Chọn nhiều ghi chú để đổi trạng thái ghim, màu, thẻ gắn hoặc nhóm cùng lúc.",
    "Trình quản lý nhóm trên thanh bên (<code>Alt+Shift+O</code>) mở cây nhóm có tìm kiếm và danh sách ghi chú có thể sắp thứ tự. Kéo ghi chú vào nhóm hoặc nhóm vào nhóm cha; nhấp chuột phải mở cùng các thẻ như thanh bên. Thẻ nhóm cho phép đổi tên, màu, nhóm cha và vai trò mẫu hoặc ghi chú hằng ngày. <code>Alt+Shift+H</code> tạo ghi chú trong nhóm đã chọn; <code>Alt+Shift+Z</code> thu gọn mọi nhóm. <code>Ctrl+Z</code> hoàn tác thay đổi cách sắp xếp.",
    "Mũi tên cạnh Ghi chú mới mở ghi chú Markdown, mẫu, ghi chú hôm nay, ghi chú trong nhóm đã chọn và nhập thư mục (<code>Alt+Shift+I</code>). Nhấp Xuất tất cả ghi chú dưới dạng Markdown trên thanh bên hoặc nhấn <code>Alt+E</code> để chọn trực tiếp thư mục xuất.",
    "Đánh dấu một nhóm là nhóm mẫu trong thẻ mở bằng chuột phải. Các ghi chú của nhóm xuất hiện trong menu Ghi chú mới, dưới Ghi chú mới từ mẫu; bạn cũng có thể nhấn <code>Alt+T</code>. Chuyển ghi chú vào hoặc ra khỏi nhóm này quyết định nó có phải là mẫu hay không.",
    "Chọn Ghi chú Markdown mới trong menu Ghi chú mới (<code>Alt+N</code>). Điều khiển Văn bản có định dạng / Markdown trên thẻ chuột phải của ghi chú chuyển đổi từng ghi chú (<code>Alt+F</code>), có cảnh báo trước khi chuyển đổi gây mất thông tin.",
    "Nhấp Xuất tất cả ghi chú dưới dạng Markdown trên thanh bên hoặc nhấn <code>Alt+E</code> để chọn thư mục cho toàn bộ sổ ghi chú. Nhóm trở thành thư mục con; siêu dữ liệu đầu tệp chứa tiêu đề, thẻ và ngày tháng."
  ],
  "ja": [
    "ノートを右クリックすると、ピン留め、共有、エクスポート、履歴、色、タグ、グループのカードが開きます。複製（<code>Alt+Shift+U</code>）でコピーを作成し、テンプレートとして保存（<code>Alt+Shift+T</code>）でテンプレートグループにコピーします。複数のノートを選択すると、ピン留め、色、タグ、グループをまとめて変更できます。",
    "サイドバーのグループマネージャー（<code>Alt+Shift+O</code>）で、検索可能なグループツリーと並べ替え可能なノート一覧が開きます。ノートをグループへ、グループを親グループへドラッグできます。右クリックではサイドバーと同じカードが開きます。グループカードでは名前、色、親、テンプレート用と日次ノート用の役割を設定できます。<code>Alt+Shift+H</code>で選択したグループにノートを作成し、<code>Alt+Shift+Z</code>ですべてのグループを折りたたみます。<code>Ctrl+Z</code>で整理操作を元に戻せます。",
    "新しいノートの横の矢印から、Markdown ノート、テンプレート、今日のノート、選択したグループ内のノート、フォルダーのインポート (<code>Alt+Shift+I</code>) を開けます。サイドバーのすべてのノートを Markdown としてエクスポートをクリックするか、<code>Alt+E</code> を押すと、エクスポート先フォルダーを直接選べます。",
    "グループを右クリックしてカードを開き、テンプレートグループに指定します。そのグループのノートは、新規ノートメニューのテンプレートから新規作成に表示されます。<code>Alt+T</code>でも開けます。ノートをそのグループに入れるか外に移すかで、テンプレートとして扱われるかが変わります。",
    "新規ノートメニューで新規Markdownノートを選びます（<code>Alt+N</code>）。ノートの右クリックカードにあるリッチテキスト / Markdown切り替えで、1つずつ変換できます（<code>Alt+F</code>）。情報が失われる変換の前には警告が表示されます。",
    "サイドバーのすべてのノートを Markdown としてエクスポートをクリックするか、<code>Alt+E</code> を押して、ノートブック全体の保存先フォルダーを選びます。グループはサブフォルダーになり、ファイル先頭のメタデータにタイトル、タグ、日付が含まれます。"
  ],
  "zh": [
    "在筆記上按滑鼠右鍵可開啟卡片：釘選、分享、匯出、歷史紀錄、色彩、標籤和群組。複製筆記（<code>Alt+Shift+U</code>）會建立副本；另存為範本（<code>Alt+Shift+T</code>）會將副本放入範本群組。選取多篇筆記即可一起變更釘選狀態、色彩、標籤或群組。",
    "側邊欄的群組管理員（<code>Alt+Shift+O</code>）會開啟可搜尋的群組樹和可排序的筆記清單。將筆記拖入群組，或將群組拖入父群組；按滑鼠右鍵會開啟與側邊欄相同的卡片。群組卡片可設定名稱、色彩、父群組，以及範本和每日筆記用途。<code>Alt+Shift+H</code>在選取的群組內建立筆記；<code>Alt+Shift+Z</code>摺疊所有群組。<code>Ctrl+Z</code>可復原整理變更。",
    "新增筆記旁的箭頭可開啟 Markdown 筆記、範本、今日筆記、所選群組中的筆記及資料夾匯入 (<code>Alt+Shift+I</code>)。點擊側邊欄的將所有筆記匯出為 Markdown，或按 <code>Alt+E</code>，即可直接選擇匯出資料夾。",
    "在群組的右鍵卡片中將它標記為範本群組。其中的筆記會出現在新增筆記選單的從範本新增筆記下，也可按 <code>Alt+T</code> 開啟。將筆記移入或移出該群組，即可決定它是否作為範本。",
    "在新增筆記選單中選擇新增 Markdown 筆記（<code>Alt+N</code>）。筆記右鍵卡片的豐富文字 / Markdown 控制項一次轉換一篇筆記（<code>Alt+F</code>），並在有損轉換前顯示警告。",
    "點擊側邊欄的將所有筆記匯出為 Markdown，或按 <code>Alt+E</code>，即可為整個筆記本選擇資料夾。群組會成為子資料夾；檔案開頭的中繼資料包含標題、標籤及日期。"
  ],
  "zh-cn": [
    "右键单击笔记可打开卡片：置顶、分享、导出、历史记录、颜色、标签和分组。复制笔记（<code>Alt+Shift+U</code>）会创建副本；另存为模板（<code>Alt+Shift+T</code>）会将副本放入模板分组。选择多篇笔记即可一起更改置顶状态、颜色、标签或分组。",
    "侧边栏的分组管理器（<code>Alt+Shift+O</code>）会打开可搜索的分组树和可排序的笔记列表。将笔记拖入分组，或将分组拖入父分组；右键单击会打开与侧边栏相同的卡片。分组卡片可设置名称、颜色、父分组，以及模板和每日笔记用途。<code>Alt+Shift+H</code>在所选分组内创建笔记；<code>Alt+Shift+Z</code>折叠所有分组。<code>Ctrl+Z</code>可撤销整理更改。",
    "新建笔记旁的箭头可打开 Markdown 笔记、模板、今日笔记、所选组中的笔记以及文件夹导入 (<code>Alt+Shift+I</code>)。点击侧边栏的将所有笔记导出为 Markdown，或按 <code>Alt+E</code>，即可直接选择导出文件夹。",
    "在分组的右键卡片中将其标记为模板分组。其中的笔记会出现在新建笔记菜单的从模板新建笔记下，也可按 <code>Alt+T</code> 打开。将笔记移入或移出该分组，即可决定它是否作为模板。",
    "在新建笔记菜单中选择新建 Markdown 笔记（<code>Alt+N</code>）。笔记右键卡片的富文本 / Markdown 控件一次转换一篇笔记（<code>Alt+F</code>），并在有损转换前显示警告。",
    "点击侧边栏的将所有笔记导出为 Markdown，或按 <code>Alt+E</code>，即可为整个笔记本选择文件夹。组会成为子文件夹；文件开头的元数据包含标题、标签和日期。"
  ],
  "bn": [
    "নোটে ডান ক্লিক করলে তার কার্ড খুলবে: পিন, শেয়ার, এক্সপোর্ট, ইতিহাস, রং, ট্যাগ ও গ্রুপ। প্রতিলিপি করুন (<code>Alt+Shift+U</code>) একটি কপি তৈরি করে; টেমপ্লেট হিসেবে সংরক্ষণ (<code>Alt+Shift+T</code>) সেটি টেমপ্লেট গ্রুপে কপি করে। পিন, রং, ট্যাগ বা গ্রুপ একসঙ্গে বদলাতে একাধিক নোট বাছুন।",
    "সাইডবারের গ্রুপ ম্যানেজার (<code>Alt+Shift+O</code>) অনুসন্ধানযোগ্য গ্রুপ ট্রি ও সাজানো যায় এমন নোট তালিকা খোলে। নোট গ্রুপে বা গ্রুপ মূল গ্রুপে টেনে আনুন; ডান ক্লিকে সাইডবারের একই কার্ড খুলবে। গ্রুপ কার্ডে নাম, রং, মূল গ্রুপ এবং টেমপ্লেট ও দৈনিক নোটের ভূমিকা নির্ধারণ করা যায়। <code>Alt+Shift+H</code> নির্বাচিত গ্রুপে নোট তৈরি করে; <code>Alt+Shift+Z</code> সব গ্রুপ গুটিয়ে দেয়। <code>Ctrl+Z</code> বিন্যাসের পরিবর্তন পূর্বাবস্থায় ফেরায়।",
    "নতুন নোটের পাশের তীর মার্কডাউন নোট, টেমপ্লেট, আজকের নোট, বেছে নেওয়া গ্রুপে নোট এবং ফোল্ডার ইম্পোর্ট (<code>Alt+Shift+I</code>) খোলে। এক্সপোর্টের ফোল্ডার সরাসরি বেছে নিতে সাইডবারে সব নোট মার্কডাউন হিসেবে এক্সপোর্ট করুন-এ ক্লিক করুন বা <code>Alt+E</code> চাপুন।",
    "ডান ক্লিকে খোলা গ্রুপ কার্ডে সেটিকে টেমপ্লেট গ্রুপ হিসেবে চিহ্নিত করুন। তার নোটগুলো নতুন নোট মেনুতে টেমপ্লেট থেকে নতুন নোটের অধীনে দেখা যাবে; <code>Alt+T</code> চাপলেও খোলে। নোট এই গ্রুপে আনা বা বের করা নির্ধারণ করে সেটি টেমপ্লেট কি না।",
    "নতুন নোট মেনুতে নতুন Markdown নোট বাছুন (<code>Alt+N</code>)। নোটের ডান-ক্লিক কার্ডের সমৃদ্ধ লেখা / Markdown নিয়ন্ত্রণ একবারে একটি নোট রূপান্তর করে (<code>Alt+F</code>), তথ্য হারানোর রূপান্তরের আগে সতর্ক করে।",
    "পুরো নোটবুকের জন্য ফোল্ডার বেছে নিতে সাইডবারে সব নোট মার্কডাউন হিসেবে এক্সপোর্ট করুন-এ ক্লিক করুন বা <code>Alt+E</code> চাপুন। গ্রুপগুলো সাবফোল্ডার হয়; ফাইলের শুরুর মেটাডেটায় শিরোনাম, ট্যাগ ও তারিখ থাকে।"
  ]
};
  var keys = ["s170_cards","s170_groups","s170_new","hp_tpl_1","hp_md_1","hp_vault_1"];
  Object.keys(updates).forEach(function (locale) {
    if (!I18N[locale]) throw new Error('Missing website locale: ' + locale);
    updates[locale].forEach(function (text, index) { I18N[locale][keys[index]] = text; });
  });

  var extra = {
  "it": [
    "Le note si ordinano per data di creazione, titolo o ordine personalizzato. <code>Ctrl+F10</code> cambia modalità; il pulsante di ordinamento apre il menu e mostra modalità e direzione correnti.",
    "<code>F4</code> alterna Sorgente, Reso e Affiancato per Markdown e HTML. Il menu dell'anteprima seleziona le stesse viste. Le Impostazioni app (<code>Ctrl+,</code>) controllano il rilevamento automatico. L'anteprima WPF nativa segue tema e grana; gli script non vengono mai eseguiti.",
    "Usa <code>Ctrl+Shift+E</code> o l'interruttore Sintassi nella scheda aperta con il clic destro nell'editor. Il linguaggio viene rilevato per paragrafo: testo e frammenti di codice possono convivere senza scegliere un linguaggio."
  ],
  "es": [
    "Las notas se ordenan por fecha de creación, título u orden personalizado. <code>Ctrl+F10</code> cambia de modo; el botón de ordenación abre el menú y muestra el modo y la dirección actuales.",
    "<code>F4</code> alterna entre Fuente, Renderizado y Dividido para Markdown y HTML. El desplegable de vista previa selecciona las mismas vistas. Configuración de la aplicación (<code>Ctrl+,</code>) controla la detección automática. La vista previa WPF nativa sigue el tema y el grano; los scripts nunca se ejecutan.",
    "Usa <code>Ctrl+Shift+E</code> o el interruptor Sintaxis en la tarjeta de clic derecho del editor. El lenguaje se detecta por párrafo: puedes mezclar texto y fragmentos de código sin elegir un lenguaje."
  ],
  "de": [
    "Notizen lassen sich nach Erstellungsdatum, Titel oder eigener Reihenfolge sortieren. <code>Ctrl+F10</code> wechselt den Modus; die Sortierschaltfläche öffnet das Menü und zeigt den aktuellen Modus samt Richtung.",
    "<code>F4</code> wechselt für Markdown und HTML zwischen Quelle, Darstellung und geteilter Ansicht. Das Vorschau-Dropdown wählt dieselben Ansichten. Die App-Einstellungen (<code>Ctrl+,</code>) steuern die automatische Erkennung. Die native WPF-Vorschau folgt Thema und Körnung; Skripte werden nie ausgeführt.",
    "Verwende <code>Ctrl+Shift+E</code> oder den Syntax-Schalter auf der Rechtsklickkarte des Editors. Die Sprache wird pro Absatz erkannt, sodass Text und Codeausschnitte ohne Sprachauswahl gemischt werden können."
  ],
  "fr": [
    "Les notes se trient par date de création, titre ou ordre personnalisé. <code>Ctrl+F10</code> change de mode ; le bouton de tri ouvre le menu et indique le mode et le sens actuels.",
    "<code>F4</code> alterne entre Source, Rendu et Vue partagée pour Markdown et HTML. Le menu déroulant de l'aperçu sélectionne les mêmes vues. Les Paramètres de l'application (<code>Ctrl+,</code>) contrôlent la détection automatique. L'aperçu WPF natif suit le thème et le grain ; les scripts ne s'exécutent jamais.",
    "Utilisez <code>Ctrl+Shift+E</code> ou le commutateur Syntaxe de la fiche accessible par clic droit dans l'éditeur. Le langage est détecté par paragraphe : texte et extraits de code peuvent se mélanger sans choisir de langage."
  ],
  "pt": [
    "As notas são ordenadas por data de criação, título ou ordem personalizada. <code>Ctrl+F10</code> alterna os modos; o botão de ordenação abre o menu e mostra o modo e a direção atuais.",
    "<code>F4</code> alterna entre Fonte, Renderizado e Dividido para Markdown e HTML. O menu da prévia seleciona as mesmas visualizações. As Configurações do aplicativo (<code>Ctrl+,</code>) controlam a detecção automática. A prévia WPF nativa acompanha o tema e a textura; scripts nunca são executados.",
    "Use <code>Ctrl+Shift+E</code> ou a opção Sintaxe no cartão aberto com o botão direito no editor. O idioma é detectado por parágrafo: texto e trechos de código podem ser misturados sem escolher uma linguagem."
  ],
  "nb": [
    "Noter sorteres etter opprettelsesdato, tittel eller egen rekkefølge. <code>Ctrl+F10</code> bytter modus; sorteringsknappen åpner menyen og viser gjeldende modus og retning.",
    "<code>F4</code> veksler mellom Kilde, Gjengitt og Delt for Markdown og HTML. Nedtrekksmenyen for forhåndsvisning velger de samme visningene. Appinnstillinger (<code>Ctrl+,</code>) styrer automatisk gjenkjenning. Den native WPF-forhåndsvisningen følger tema og korn; skript kjøres aldri.",
    "Bruk <code>Ctrl+Shift+E</code> eller Syntaks-bryteren på redigeringsfeltets høyreklikkort. Språket gjenkjennes per avsnitt, så tekst og kodeutdrag kan blandes uten å velge språk."
  ],
  "sl": [
    "Zapiski se razvrščajo po datumu nastanka, naslovu ali vrstnem redu po meri. <code>Ctrl+F10</code> menja načine; gumb za razvrščanje odpre meni ter pokaže trenutni način in smer.",
    "<code>F4</code> preklaplja med virom, izrisom in razdeljenim pogledom za Markdown in HTML. Spustni meni predogleda izbira iste poglede. Samodejno zaznavanje nadzirajo Nastavitve aplikacije (<code>Ctrl+,</code>). Izvorni predogled WPF sledi temi in zrnatosti; skripti se nikoli ne izvajajo.",
    "Uporabite <code>Ctrl+Shift+E</code> ali stikalo Sintaksa na kartici urejevalnika, odprti z desnim klikom. Jezik se zaznava za vsak odstavek, zato lahko mešate besedilo in odseke kode brez izbire jezika."
  ],
  "pl": [
    "Notatki są sortowane według daty utworzenia, tytułu lub własnej kolejności. <code>Ctrl+F10</code> przełącza tryby; przycisk sortowania otwiera menu i pokazuje bieżący tryb oraz kierunek.",
    "<code>F4</code> przełącza Źródło, Renderowanie i Podział dla Markdown i HTML. Lista rozwijana podglądu wybiera te same widoki. Ustawienia aplikacji (<code>Ctrl+,</code>) sterują automatycznym wykrywaniem. Natywny podgląd WPF stosuje motyw i ziarno; skrypty nigdy się nie wykonują.",
    "Użyj <code>Ctrl+Shift+E</code> lub przełącznika Składnia na karcie edytora otwieranej prawym przyciskiem. Język jest wykrywany dla każdego akapitu, więc można łączyć tekst z fragmentami kodu bez wybierania języka."
  ],
  "cs": [
    "Poznámky se řadí podle data vytvoření, názvu nebo vlastního pořadí. <code>Ctrl+F10</code> přepíná režimy; tlačítko řazení otevře nabídku a ukazuje aktuální režim i směr.",
    "<code>F4</code> přepíná Zdroj, Vykreslení a Rozdělení pro Markdown a HTML. Rozbalovací nabídka náhledu vybírá stejné pohledy. Nastavení aplikace (<code>Ctrl+,</code>) ovládá automatické rozpoznávání. Nativní náhled WPF sleduje motiv a zrno; skripty se nikdy nespouštějí.",
    "Použijte <code>Ctrl+Shift+E</code> nebo přepínač Syntaxe na kartě editoru otevřené pravým tlačítkem. Jazyk se rozpoznává po odstavcích, takže lze míchat text s úryvky kódu bez výběru jazyka."
  ],
  "hu": [
    "A jegyzetek létrehozási dátum, cím vagy egyéni sorrend szerint rendezhetők. A <code>Ctrl+F10</code> vált a módok között; a rendezés gomb megnyitja a menüt, és mutatja az aktuális módot és irányt.",
    "Az <code>F4</code> a Forrás, Megjelenített és Osztott nézet között vált Markdown és HTML esetén. Az előnézet legördülő menüje ugyanezeket a nézeteket választja ki. Az Alkalmazásbeállítások (<code>Ctrl+,</code>) szabályozzák az automatikus felismerést. A natív WPF-előnézet követi a témát és a szemcsézettséget; szkriptek soha nem futnak.",
    "Használd a <code>Ctrl+Shift+E</code> billentyűt vagy a szerkesztő jobb kattintásos kártyájának Szintaxis kapcsolóját. A nyelv felismerése bekezdésenként történik, így szöveg és kódrészletek nyelvválasztás nélkül keverhetők."
  ],
  "tr": [
    "Notlar oluşturulma tarihine, başlığa veya özel sıraya göre sıralanır. <code>Ctrl+F10</code> modlar arasında geçiş yapar; sıralama düğmesi menüyü açar ve geçerli modu ve yönü gösterir.",
    "<code>F4</code>, Markdown ve HTML için Kaynak, İşlenmiş ve Bölünmüş görünümleri arasında geçiş yapar. Önizleme açılır menüsü aynı görünümleri seçer. Uygulama Ayarları (<code>Ctrl+,</code>) otomatik algılamayı denetler. Yerel WPF önizlemesi tema ve dokuyu izler; betikler asla çalışmaz.",
    "<code>Ctrl+Shift+E</code> veya düzenleyicinin sağ tıklama kartındaki Sözdizimi anahtarını kullanın. Dil paragraf başına algılanır; dil seçmeden metin ve kod parçalarını karıştırabilirsiniz."
  ],
  "ru": [
    "Заметки сортируются по дате создания, заголовку или собственному порядку. <code>Ctrl+F10</code> переключает режимы; кнопка сортировки открывает меню и показывает текущий режим и направление.",
    "<code>F4</code> переключает Исходник, Отображение и Разделённый вид для Markdown и HTML. Раскрывающееся меню просмотра выбирает те же режимы. Автоматическим распознаванием управляет окно «Параметры приложения» (<code>Ctrl+,</code>). Нативный просмотр WPF следует теме и зернистости; скрипты никогда не выполняются.",
    "Используйте <code>Ctrl+Shift+E</code> или переключатель Синтаксис в карточке редактора, открытой правой кнопкой. Язык определяется для каждого абзаца, поэтому текст и фрагменты кода можно смешивать без выбора языка."
  ],
  "uk": [
    "Нотатки сортуються за датою створення, заголовком або власним порядком. <code>Ctrl+F10</code> перемикає режими; кнопка сортування відкриває меню й показує поточний режим і напрямок.",
    "<code>F4</code> перемикає Джерело, Відображення та Розділений вигляд для Markdown і HTML. Розкривне меню перегляду вибирає ті самі режими. Автоматичним розпізнаванням керує вікно «Параметри застосунку» (<code>Ctrl+,</code>). Нативний перегляд WPF дотримується теми й зернистості; скрипти ніколи не виконуються.",
    "Скористайтеся <code>Ctrl+Shift+E</code> або перемикачем Синтаксис у картці редактора, відкритій правою кнопкою. Мова визначається для кожного абзацу, тому текст і фрагменти коду можна поєднувати без вибору мови."
  ],
  "kk": [
    "Жазбалар жасалған күні, тақырыбы немесе өз ретіңіз бойынша сұрыпталады. <code>Ctrl+F10</code> режимдерді ауыстырады; сұрыптау түймесі мәзірді ашып, ағымдағы режим мен бағытты көрсетеді.",
    "<code>F4</code> Markdown және HTML үшін Бастапқы, Көрсетілген және Бөлінген көріністерді ауыстырады. Алдын ала көріністің ашылмалы мәзірі сол көріністерді таңдайды. Автоматты анықтауды «Қолданба параметрлері» (<code>Ctrl+,</code>) терезесі басқарады. Жергілікті WPF алдын ала көрінісі тақырып пен түйіршікті текстураны сақтайды; скрипттер ешқашан орындалмайды.",
    "<code>Ctrl+Shift+E</code> немесе редактордың оң жақ түймемен ашылған картасындағы Синтаксис ауыстырғышын қолданыңыз. Тіл әр абзац үшін анықталады, сондықтан тіл таңдамай мәтін мен код үзінділерін араластыруға болады."
  ],
  "vi": [
    "Ghi chú được sắp theo ngày tạo, tiêu đề hoặc thứ tự tùy chọn. <code>Ctrl+F10</code> chuyển chế độ; nút sắp xếp mở menu và hiển thị chế độ cùng chiều sắp xếp hiện tại.",
    "<code>F4</code> chuyển giữa Nguồn, Kết xuất và Chia đôi cho Markdown và HTML. Menu thả xuống xem trước chọn cùng các chế độ này. Cài đặt ứng dụng (<code>Ctrl+,</code>) điều khiển nhận diện tự động. Bản xem trước WPF gốc theo chủ đề và hiệu ứng hạt; tập lệnh không bao giờ chạy.",
    "Dùng <code>Ctrl+Shift+E</code> hoặc công tắc Cú pháp trên thẻ chuột phải của trình soạn thảo. Ngôn ngữ được nhận diện theo từng đoạn, nên có thể trộn văn bản và mã mà không cần chọn ngôn ngữ."
  ],
  "ja": [
    "ノートは作成日、タイトル、独自の順序で並べ替えられます。<code>Ctrl+F10</code>でモードを切り替えます。並べ替えボタンはメニューを開き、現在のモードと方向を表示します。",
    "<code>F4</code> で Markdown と HTML のソース、表示、分割を切り替えます。プレビューのドロップダウンでも同じ表示を選べます。自動検出はアプリの設定（<code>Ctrl+,</code>）で設定します。ネイティブ WPF プレビューはテーマと粒状感に従い、スクリプトは実行しません。",
    "<code>Ctrl+Shift+E</code>、またはエディターの右クリックカードの構文スイッチを使います。言語は段落ごとに検出されるため、言語を選ばずに文章とコードを混在させられます。"
  ],
  "zh": [
    "筆記可依建立日期、標題或自訂順序排序。<code>Ctrl+F10</code>可切換模式；排序按鈕會開啟選單，並顯示目前的模式和方向。",
    "<code>F4</code> 在 Markdown 和 HTML 的原始碼、呈現和分欄檢視間切換。預覽下拉選單可選擇相同的檢視。應用程式設定（<code>Ctrl+,</code>）控制自動偵測。原生 WPF 預覽遵循佈景主題和顆粒紋理，絕不執行指令碼。",
    "使用 <code>Ctrl+Shift+E</code> 或編輯器右鍵卡片中的語法開關。程式語言會逐段偵測，因此文字和程式碼片段可以混用，無須選擇語言。"
  ],
  "zh-cn": [
    "笔记可按创建日期、标题或自定义顺序排序。<code>Ctrl+F10</code>可切换模式；排序按钮会打开菜单，并显示当前模式和方向。",
    "<code>F4</code> 在 Markdown 和 HTML 的源码、渲染和分栏视图间切换。预览下拉菜单可选择相同的视图。应用设置（<code>Ctrl+,</code>）控制自动检测。原生 WPF 预览遵循主题和颗粒纹理，绝不运行脚本。",
    "使用 <code>Ctrl+Shift+E</code> 或编辑器右键卡片中的语法开关。编程语言会逐段检测，因此文字和代码片段可以混用，无须选择语言。"
  ],
  "bn": [
    "নোট তৈরির তারিখ, শিরোনাম বা নিজের নির্ধারিত ক্রমে সাজানো যায়। <code>Ctrl+F10</code> মোড বদলায়; সাজানোর বোতাম মেনু খোলে এবং বর্তমান মোড ও দিক দেখায়।",
    "<code>F4</code> মার্কডাউন ও HTML-এর সোর্স, রেন্ডার করা ও বিভক্ত দৃশ্য বদলায়। প্রিভিউ ড্রপডাউনেও একই দৃশ্যগুলো বেছে নেওয়া যায়। অ্যাপ সেটিংস (<code>Ctrl+,</code>) স্বয়ংক্রিয় শনাক্তকরণ নিয়ন্ত্রণ করে। নেটিভ WPF প্রিভিউ থিম ও দানাদার আবহ অনুসরণ করে; স্ক্রিপ্ট কখনও চলে না।",
    "<code>Ctrl+Shift+E</code> বা এডিটরের ডান-ক্লিক কার্ডের সিনট্যাক্স সুইচ ব্যবহার করুন। প্রতি অনুচ্ছেদে ভাষা শনাক্ত হয়, তাই ভাষা না বেছেই সাধারণ লেখা ও কোড একসঙ্গে রাখা যায়।"
  ]
};
  var extraKeys = ["hp_13","site_preview_current","hp_111"];
  Object.keys(extra).forEach(function (locale) {
    extra[locale].forEach(function (text, index) { I18N[locale][extraKeys[index]] = text; });
  });
}());

(function () {
  var captions = {
  "it": {
    "shot_groups": "Ectoplasm: Gestione gruppi con gruppi annidati e l'elenco delle note.",
    "shot_cards": "Trash Polka in verde acqua: la scheda per più note cambia colore, tag e gruppo di due note insieme.",
    "shot_unlock": "Schermata di sblocco con controlli della password."
  },
  "es": {
    "shot_groups": "Ectoplasm: el administrador de grupos con grupos anidados y la lista de notas.",
    "shot_cards": "Trash Polka en verde azulado: la tarjeta de varias notas cambia el color, las etiquetas y el grupo de dos notas a la vez.",
    "shot_unlock": "Pantalla de desbloqueo con controles de contraseña."
  },
  "de": {
    "shot_groups": "Ectoplasm: die Gruppenverwaltung mit verschachtelten Gruppen und der Notizliste.",
    "shot_cards": "Trash Polka in Petrol: Die Karte für mehrere Notizen ändert Farbe, Tags und Gruppe von zwei Notizen auf einmal.",
    "shot_unlock": "Entsperrbildschirm mit Passwortsteuerung."
  },
  "fr": {
    "shot_groups": "Ectoplasm : le gestionnaire de groupes avec groupes imbriqués et liste des notes.",
    "shot_cards": "Trash Polka en sarcelle : la fiche de plusieurs notes change la couleur, les étiquettes et le groupe de deux notes à la fois.",
    "shot_unlock": "Écran de déverrouillage avec commandes du mot de passe."
  },
  "pt": {
    "shot_groups": "Ectoplasm: o gerenciador de grupos com grupos aninhados e a lista de notas.",
    "shot_cards": "Trash Polka em verde-azulado: o cartão de várias notas altera cor, tags e grupo de duas notas ao mesmo tempo.",
    "shot_unlock": "Tela de desbloqueio com controles de senha."
  },
  "nb": {
    "shot_groups": "Ectoplasm: gruppebehandlingen med nestede grupper og notatlisten.",
    "shot_cards": "Trash Polka i blågrønt: kortet for flere notater endrer farge, etiketter og gruppe for to notater samtidig.",
    "shot_unlock": "Opplåsingsskjerm med passordkontroller."
  },
  "sl": {
    "shot_groups": "Ectoplasm: upravitelj skupin z gnezdenimi skupinami in seznamom zapiskov.",
    "shot_cards": "Trash Polka v modrozeleni: kartica več zapiskov spremeni barvo, oznake in skupino za dva zapiska hkrati.",
    "shot_unlock": "Zaslon za odklepanje s kontrolniki gesla."
  },
  "pl": {
    "shot_groups": "Ectoplasm: menedżer grup z zagnieżdżonymi grupami i listą notatek.",
    "shot_cards": "Trash Polka w kolorze morskim: karta wielu notatek zmienia kolor, tagi i grupę dwóch notatek naraz.",
    "shot_unlock": "Ekran odblokowania z kontrolkami hasła."
  },
  "cs": {
    "shot_groups": "Ectoplasm: správce skupin s vnořenými skupinami a seznamem poznámek.",
    "shot_cards": "Trash Polka v modrozelené: karta více poznámek mění barvu, štítky a skupinu dvou poznámek najednou.",
    "shot_unlock": "Obrazovka odemknutí s ovládáním hesla."
  },
  "hu": {
    "shot_groups": "Ectoplasm: a csoportkezelő egymásba ágyazott csoportokkal és a jegyzetlistával.",
    "shot_cards": "Trash Polka kékeszöldben: a többjegyzetes kártya két jegyzet színét, címkéit és csoportját módosítja egyszerre.",
    "shot_unlock": "Feloldóképernyő jelszóvezérlőkkel."
  },
  "tr": {
    "shot_groups": "Ectoplasm: iç içe gruplar ve not listesiyle grup yöneticisi.",
    "shot_cards": "Camgöbeği Trash Polka: çoklu not kartı iki notun rengini, etiketlerini ve grubunu aynı anda değiştirir.",
    "shot_unlock": "Parola denetimleri içeren kilit açma ekranı."
  },
  "ru": {
    "shot_groups": "Ectoplasm: менеджер групп с вложенными группами и списком заметок.",
    "shot_cards": "Trash Polka в бирюзовом: карточка нескольких заметок меняет цвет, теги и группу сразу у двух заметок.",
    "shot_unlock": "Экран разблокировки с элементами управления паролем."
  },
  "uk": {
    "shot_groups": "Ectoplasm: менеджер груп із вкладеними групами та списком нотаток.",
    "shot_cards": "Trash Polka в бірюзовому: картка кількох нотаток змінює колір, теги та групу одразу для двох нотаток.",
    "shot_unlock": "Екран розблокування з елементами керування паролем."
  },
  "kk": {
    "shot_groups": "Ectoplasm: кірістірілген топтары мен жазбалар тізімі бар топтар менеджері.",
    "shot_cards": "Көкшіл-жасыл Trash Polka: бірнеше жазба карточкасы екі жазбаның түсін, тегтерін және тобын бір мезгілде өзгертеді.",
    "shot_unlock": "Құпиясөз басқару элементтері бар құлыпты ашу экраны."
  },
  "vi": {
    "shot_groups": "Ectoplasm: trình quản lý nhóm với các nhóm lồng nhau và danh sách ghi chú.",
    "shot_cards": "Trash Polka màu xanh mòng két: thẻ nhiều ghi chú đổi màu, nhãn và nhóm của hai ghi chú cùng lúc.",
    "shot_unlock": "Màn hình mở khóa với các điều khiển mật khẩu."
  },
  "ja": {
    "shot_groups": "Ectoplasm：入れ子のグループとノート一覧を備えたグループマネージャー。",
    "shot_cards": "ティールの Trash Polka：複数ノートのカードで、2 つのノートの色、タグ、グループを一度に変更。",
    "shot_unlock": "パスワード操作を備えたロック解除画面。"
  },
  "zh": {
    "shot_groups": "Ectoplasm：含巢狀群組與筆記清單的群組管理員。",
    "shot_cards": "藍綠色 Trash Polka：多筆筆記卡片一次變更兩筆筆記的顏色、標籤與群組。",
    "shot_unlock": "提供密碼控制項的解鎖畫面。"
  },
  "zh-cn": {
    "shot_groups": "Ectoplasm：含嵌套分组和笔记列表的分组管理器。",
    "shot_cards": "蓝绿色 Trash Polka：多笔记卡片一次更改两条笔记的颜色、标签和分组。",
    "shot_unlock": "提供密码控件的解锁界面。"
  },
  "bn": {
    "shot_groups": "Ectoplasm: নেস্টেড গ্রুপ ও নোটের তালিকাসহ গ্রুপ ম্যানেজার।",
    "shot_cards": "টিল রঙের Trash Polka: একাধিক নোটের কার্ড একসঙ্গে দুটি নোটের রং, ট্যাগ ও গ্রুপ বদলায়।",
    "shot_unlock": "পাসওয়ার্ড নিয়ন্ত্রণসহ আনলক পর্দা।"
  }
};
  Object.keys(captions).forEach(function (locale) {
    Object.keys(captions[locale]).forEach(function (key) { I18N[locale][key] = captions[locale][key]; });
  });
}());

// Trash Polka captures at the top of the screenshot strip.
(function () {
  var captions = {
  "it": ["Tema Trash Polka: una nota visiva con tabella, screenshot e note collegate.", "Tema Trash Polka in verde acqua: la scheda della nota aperta su una revisione trimestrale."],
  "es": ["Tema Trash Polka: una nota visual con tabla, captura de pantalla y notas vinculadas.", "Tema Trash Polka en verde azulado: la tarjeta de la nota abierta sobre una revisión trimestral."],
  "de": ["Trash-Polka-Theme: eine visuelle Notiz mit Tabelle, Screenshot und verknüpften Notizen.", "Trash-Polka-Theme in Petrol: die Notizkarte geöffnet über einer Quartalsübersicht."],
  "fr": ["Thème Trash Polka : une note visuelle avec un tableau, une capture d'écran et des notes liées.", "Thème Trash Polka en sarcelle : la fiche de la note ouverte sur une revue trimestrielle."],
  "pt": ["Tema Trash Polka: uma nota visual com tabela, captura de tela e notas vinculadas.", "Tema Trash Polka em verde-azulado: o cartão da nota aberto sobre uma revisão trimestral."],
  "nb": ["Trash Polka-temaet: et visuelt notat med tabell, skjermbilde og koblede notater.", "Trash Polka-temaet i blågrønt: notatkortet åpent over en kvartalsgjennomgang."],
  "sl": ["Tema Trash Polka: vizualni zapisek s tabelo, posnetkom zaslona in povezanimi zapiski.", "Tema Trash Polka v modrozeleni: kartica zapiska, odprta nad četrtletnim pregledom."],
  "pl": ["Motyw Trash Polka: wizualna notatka z tabelą, zrzutem ekranu i powiązanymi notatkami.", "Motyw Trash Polka w kolorze morskim: karta notatki otwarta nad przeglądem kwartalnym."],
  "cs": ["Motiv Trash Polka: vizuální poznámka s tabulkou, snímkem obrazovky a propojenými poznámkami.", "Motiv Trash Polka v modrozelené: karta poznámky otevřená nad čtvrtletním přehledem."],
  "hu": ["Trash Polka téma: vizuális jegyzet táblázattal, képernyőképpel és kapcsolt jegyzetekkel.", "Trash Polka téma kékeszöldben: a jegyzetkártya egy negyedéves áttekintés fölött."],
  "tr": ["Trash Polka teması: tablo, ekran görüntüsü ve bağlantılı notlar içeren görsel bir not.", "Camgöbeği Trash Polka teması: üç aylık bir değerlendirmenin üzerinde açık not kartı."],
  "ru": ["Тема Trash Polka: визуальная заметка с таблицей, снимком экрана и связанными заметками.", "Тема Trash Polka в бирюзовом: карточка заметки открыта поверх квартального обзора."],
  "uk": ["Тема Trash Polka: візуальна нотатка з таблицею, знімком екрана та пов'язаними нотатками.", "Тема Trash Polka в бірюзовому: картка нотатки відкрита над квартальним оглядом."],
  "kk": ["Trash Polka тақырыбы: кестесі, скриншоты және байланысты жазбалары бар көрнекі жазба.", "Көкшіл-жасыл Trash Polka тақырыбы: тоқсандық шолудың үстінде ашылған жазба картасы."],
  "vi": ["Chủ đề Trash Polka: một ghi chú trực quan với bảng, ảnh chụp màn hình và các ghi chú liên kết.", "Chủ đề Trash Polka màu xanh mòng két: thẻ ghi chú mở trên một bản đánh giá quý."],
  "ja": ["Trash Polka テーマ：表、スクリーンショット、リンクされたノートを含むビジュアルノート。", "ティールの Trash Polka テーマ：四半期レビューの上に開いたノートカード。"],
  "zh": ["Trash Polka 主題：含表格、螢幕擷取畫面及連結筆記的視覺筆記。", "藍綠色 Trash Polka 主題：在季度檢討上開啟的筆記卡片。"],
  "zh-cn": ["Trash Polka 主题：含表格、屏幕截图和链接笔记的可视化笔记。", "蓝绿色 Trash Polka 主题：在季度回顾上打开的笔记卡片。"],
  "bn": ["Trash Polka থিম: টেবিল, স্ক্রিনশট ও লিঙ্ক করা নোটসহ একটি ভিজ্যুয়াল নোট।", "টিল রঙের Trash Polka থিম: ত্রৈমাসিক পর্যালোচনার ওপর খোলা নোট কার্ড।"]
};
  Object.keys(captions).forEach(function (locale) {
    I18N[locale].shot_tp_notebook = captions[locale][0];
    I18N[locale].shot_tp_card = captions[locale][1];
  });
}());

// Built-in tools: the Find & replace and Command line cards.
(function () {
  var cards = {
  "bn": ["খোঁজা ও প্রতিস্থাপন", "Ctrl+F খোলা নোটে খোঁজে এবং Ctrl+H সেখানে প্রতিস্থাপন করে, সাথে কেস মেলানো, পুরো শব্দ ও রেগুলার এক্সপ্রেশনের বিকল্প। Alt+8 একটি শব্দকে যে যে নোটে আছে তার সবগুলোতে প্রতিস্থাপন করে: কিছু বদলানোর আগে প্রতিটি নোট ও তার মিলের সংখ্যা দেখায়, আর একবার Ctrl+Z চাপলে সব আগের মতো হয়ে যায়।", "কমান্ড লাইন", "যেকোনো টার্মিনাল থেকে স্ক্রিপ্টে নোট চালান: নোট খোঁজা, পড়া, তৈরি ও আপডেট করা, গ্রুপ ও ট্যাগ পরিচালনা, শেয়ার, এক্সপোর্ট, ব্যাকআপ এবং ট্র্যাশ থেকে ফিরিয়ে আনা। আউটপুট JSON, আর <code>killernotes --cli --help</code> সব কমান্ডের তালিকা দেখায়।"],
  "cs": ["Najít a nahradit", "Ctrl+F hledá v otevřené poznámce a Ctrl+H v ní nahrazuje, s volbami pro rozlišení velikosti písmen, celá slova a regulární výrazy. Alt+8 nahradí výraz ve všech poznámkách, které ho obsahují: než se cokoli změní, vypíše každou poznámku s počtem shod a jediné Ctrl+Z vše vrátí.", "Příkazový řádek", "Ovládejte poznámky skriptem z libovolného terminálu: hledejte, čtěte, vytvářejte a upravujte poznámky, spravujte skupiny a štítky, sdílejte, exportujte, zálohujte a obnovujte z koše. Výstup je JSON a <code>killernotes --cli --help</code> vypíše všechny příkazy."],
  "de": ["Suchen & ersetzen", "Ctrl+F sucht in der geöffneten Notiz und Ctrl+H ersetzt dort, mit Optionen für Groß- und Kleinschreibung, ganze Wörter und reguläre Ausdrücke. Alt+8 ersetzt einen Begriff in jeder Notiz, die ihn enthält: Vorher listet es jede Notiz mit ihrer Trefferzahl auf, und ein einziges Ctrl+Z macht alles rückgängig.", "Befehlszeile", "Steuern Sie Ihre Notizen per Skript aus jedem Terminal: Notizen suchen, lesen, erstellen und ändern, Gruppen und Tags verwalten, teilen, exportieren, sichern und aus dem Papierkorb wiederherstellen. Die Ausgabe ist JSON, und <code>killernotes --cli --help</code> listet alle Befehle auf."],
  "es": ["Buscar y reemplazar", "Ctrl+F busca en la nota abierta y Ctrl+H reemplaza en ella, con opciones de mayúsculas y minúsculas, palabra completa y expresiones regulares. Alt+8 reemplaza un término en todas las notas que lo contienen: antes de cambiar nada, muestra cada nota con su número de coincidencias, y un solo Ctrl+Z lo deshace todo.", "Línea de comandos", "Controle sus notas con scripts desde cualquier terminal: busque, lea, cree y actualice notas, gestione grupos y etiquetas, comparta, exporte, haga copias de seguridad y restaure desde la papelera. La salida es JSON, y <code>killernotes --cli --help</code> enumera todos los comandos."],
  "fr": ["Rechercher et remplacer", "Ctrl+F cherche dans la note ouverte et Ctrl+H y remplace, avec les options respect de la casse, mot entier et expressions régulières. Alt+8 remplace un terme dans toutes les notes qui le contiennent : avant tout changement, il liste chaque note avec son nombre d'occurrences, et un seul Ctrl+Z annule le tout.", "Ligne de commande", "Pilotez vos notes par script depuis n'importe quel terminal : chercher, lire, créer et modifier des notes, gérer groupes et étiquettes, partager, exporter, sauvegarder et restaurer depuis la corbeille. La sortie est en JSON, et <code>killernotes --cli --help</code> liste toutes les commandes."],
  "hu": ["Keresés és csere", "A Ctrl+F a megnyitott jegyzetben keres, a Ctrl+H ugyanott cserél, kis- és nagybetű, teljes szó és reguláris kifejezés beállítással. Az Alt+8 egy kifejezést minden olyan jegyzetben lecserél, amely tartalmazza: mielőtt bármi változna, felsorolja a jegyzeteket a találatok számával, és egyetlen Ctrl+Z mindent visszaállít.", "Parancssor", "Vezérelje jegyzeteit szkriptből bármely terminálról: jegyzetek keresése, olvasása, létrehozása és frissítése, csoportok és címkék kezelése, megosztás, exportálás, biztonsági mentés és visszaállítás a kukából. A kimenet JSON, a <code>killernotes --cli --help</code> pedig minden parancsot felsorol."],
  "it": ["Trova e sostituisci", "Ctrl+F cerca nella nota aperta e Ctrl+H sostituisce lì, con le opzioni maiuscole/minuscole, parola intera ed espressioni regolari. Alt+8 sostituisce un termine in tutte le note che lo contengono: prima di cambiare qualsiasi cosa elenca ogni nota con il numero di corrispondenze, e un solo Ctrl+Z annulla tutto.", "Riga di comando", "Gestisci le note con script da qualsiasi terminale: cerca, leggi, crea e aggiorna note, gestisci gruppi e tag, condividi, esporta, fai backup e ripristina dal cestino. L'output è JSON e <code>killernotes --cli --help</code> elenca tutti i comandi."],
  "ja": ["検索と置換", "Ctrl+F で開いているノート内を検索し、Ctrl+H でその場で置換します。大文字と小文字の区別、単語単位、正規表現のオプション付きです。Alt+8 は語句を含むすべてのノートでまとめて置換します。変更前に各ノートと一致数を一覧表示し、Ctrl+Z 一回ですべて元に戻せます。", "コマンドライン", "任意のターミナルからスクリプトでノートを操作できます。ノートの検索、読み取り、作成、更新、グループとタグの管理、共有、エクスポート、バックアップ、ごみ箱からの復元に対応します。出力は JSON で、<code>killernotes --cli --help</code> ですべてのコマンドを一覧できます。"],
  "kk": ["Табу және ауыстыру", "Ctrl+F ашық жазбадан іздейді, ал Ctrl+H сол жерде ауыстырады, әріп регистрі, тұтас сөз және тұрақты өрнек параметрлерімен. Alt+8 терминді оны қамтитын барлық жазбаларда ауыстырады: ештеңе өзгермей тұрып әр жазбаны сәйкестік санымен көрсетеді, ал бір Ctrl+Z бәрін қайтарады.", "Пәрмен жолы", "Жазбаларды кез келген терминалдан скриптпен басқарыңыз: жазбаларды іздеу, оқу, жасау және жаңарту, топтар мен тегтерді басқару, бөлісу, экспорттау, сақтық көшірме жасау және себеттен қалпына келтіру. Шығыс JSON түрінде, ал <code>killernotes --cli --help</code> барлық пәрмендерді көрсетеді."],
  "ko": ["찾기 및 바꾸기", "Ctrl+F는 열린 메모에서 찾고 Ctrl+H는 그 자리에서 바꿉니다. 대소문자 구분, 전체 단어, 정규식 옵션을 지원합니다. Alt+8은 해당 단어가 들어 있는 모든 메모에서 한꺼번에 바꿉니다. 바꾸기 전에 각 메모와 일치 수를 보여 주며, Ctrl+Z 한 번으로 모두 되돌릴 수 있습니다.", "명령줄", "어떤 터미널에서든 스크립트로 메모를 다룹니다. 메모 검색, 읽기, 만들기, 수정, 그룹과 태그 관리, 공유, 내보내기, 백업, 휴지통에서 복원까지 지원합니다. 출력은 JSON이며 <code>killernotes --cli --help</code>로 모든 명령을 볼 수 있습니다."],
  "nb": ["Søk og erstatt", "Ctrl+F søker i det åpne notatet og Ctrl+H erstatter der, med valg for store og små bokstaver, hele ord og regulære uttrykk. Alt+8 erstatter et ord i alle notater som inneholder det: før noe endres, viser det hvert notat med antall treff, og ett enkelt Ctrl+Z setter alt tilbake.", "Kommandolinje", "Styr notatene med skript fra hvilken som helst terminal: søk, les, opprett og oppdater notater, administrer grupper og tagger, del, eksporter, ta sikkerhetskopi og gjenopprett fra papirkurven. Utdataene er JSON, og <code>killernotes --cli --help</code> viser alle kommandoene."],
  "pl": ["Znajdź i zamień", "Ctrl+F szuka w otwartej notatce, a Ctrl+H w niej zamienia, z opcjami uwzględniania wielkości liter, całych wyrazów i wyrażeń regularnych. Alt+8 zamienia frazę we wszystkich notatkach, które ją zawierają: zanim cokolwiek się zmieni, wyświetla każdą notatkę z liczbą dopasowań, a jedno Ctrl+Z cofa wszystko.", "Wiersz poleceń", "Steruj notatkami ze skryptów w dowolnym terminalu: wyszukuj, czytaj, twórz i aktualizuj notatki, zarządzaj grupami i tagami, udostępniaj, eksportuj, twórz kopie zapasowe i przywracaj z kosza. Wynik jest w formacie JSON, a <code>killernotes --cli --help</code> wyświetla wszystkie polecenia."],
  "pt": ["Localizar e substituir", "Ctrl+F localiza na nota aberta e Ctrl+H substitui nela, com opções de diferenciar maiúsculas, palavra inteira e expressões regulares. Alt+8 substitui um termo em todas as notas que o contêm: antes de mudar qualquer coisa, lista cada nota com o número de ocorrências, e um único Ctrl+Z desfaz tudo.", "Linha de comando", "Controle suas notas por script em qualquer terminal: pesquise, leia, crie e atualize notas, gerencie grupos e tags, compartilhe, exporte, faça backup e restaure da lixeira. A saída é JSON, e <code>killernotes --cli --help</code> lista todos os comandos."],
  "ru": ["Поиск и замена", "Ctrl+F ищет в открытой заметке, а Ctrl+H заменяет в ней, с параметрами учёта регистра, целых слов и регулярных выражений. Alt+8 заменяет фразу во всех заметках, где она встречается: до любых изменений показывает каждую заметку с числом совпадений, а одно Ctrl+Z возвращает всё обратно.", "Командная строка", "Управляйте заметками из скриптов в любом терминале: ищите, читайте, создавайте и изменяйте заметки, управляйте группами и тегами, делитесь, экспортируйте, делайте резервные копии и восстанавливайте из корзины. Вывод в формате JSON, а <code>killernotes --cli --help</code> показывает все команды."],
  "sl": ["Najdi in zamenjaj", "Ctrl+F išče v odprtem zapisku, Ctrl+H pa v njem zamenjuje, z možnostmi za razlikovanje velikih in malih črk, cele besede in regularne izraze. Alt+8 zamenja izraz v vseh zapiskih, ki ga vsebujejo: preden se karkoli spremeni, izpiše vsak zapisek s številom zadetkov, en sam Ctrl+Z pa vse povrne.", "Ukazna vrstica", "Upravljajte zapiske s skripti iz katerega koli terminala: iščite, berite, ustvarjajte in posodabljajte zapiske, urejajte skupine in oznake, delite, izvažajte, varnostno kopirajte in obnavljajte iz koša. Izhod je JSON, <code>killernotes --cli --help</code> pa izpiše vse ukaze."],
  "sv": ["Sök och ersätt", "Ctrl+F söker i den öppna anteckningen och Ctrl+H ersätter där, med val för skiftläge, hela ord och reguljära uttryck. Alt+8 ersätter ett ord i alla anteckningar som innehåller det: innan något ändras visas varje anteckning med antal träffar, och ett enda Ctrl+Z ångrar allt.", "Kommandorad", "Styr dina anteckningar med skript från valfri terminal: sök, läs, skapa och uppdatera anteckningar, hantera grupper och taggar, dela, exportera, säkerhetskopiera och återställ från papperskorgen. Utdata är JSON, och <code>killernotes --cli --help</code> listar alla kommandon."],
  "tr": ["Bul ve değiştir", "Ctrl+F açık notta arar, Ctrl+H ise orada değiştirir; büyük/küçük harf eşleştirme, tam sözcük ve normal ifade seçenekleri vardır. Alt+8 bir terimi onu içeren tüm notlarda değiştirir: hiçbir şey değişmeden önce her notu eşleşme sayısıyla listeler ve tek bir Ctrl+Z hepsini geri alır.", "Komut satırı", "Notlarınızı herhangi bir terminalden betikle yönetin: not arayın, okuyun, oluşturun ve güncelleyin, grupları ve etiketleri yönetin, paylaşın, dışa aktarın, yedekleyin ve çöp kutusundan geri yükleyin. Çıktı JSON biçimindedir ve <code>killernotes --cli --help</code> tüm komutları listeler."],
  "uk": ["Пошук і заміна", "Ctrl+F шукає у відкритій нотатці, а Ctrl+H замінює в ній, з параметрами врахування регістру, цілих слів і регулярних виразів. Alt+8 замінює фразу в усіх нотатках, де вона є: перед будь-якими змінами показує кожну нотатку з кількістю збігів, а одне Ctrl+Z повертає все назад.", "Командний рядок", "Керуйте нотатками зі скриптів у будь-якому терміналі: шукайте, читайте, створюйте й оновлюйте нотатки, керуйте групами й тегами, діліться, експортуйте, створюйте резервні копії та відновлюйте з кошика. Вивід у форматі JSON, а <code>killernotes --cli --help</code> показує всі команди."],
  "vi": ["Tìm và thay thế", "Ctrl+F tìm trong ghi chú đang mở và Ctrl+H thay thế ngay tại đó, với các tùy chọn khớp chữ hoa thường, nguyên từ và biểu thức chính quy. Alt+8 thay một cụm từ trong mọi ghi chú có chứa nó: trước khi thay đổi, nó liệt kê từng ghi chú kèm số lần khớp, và chỉ một lần Ctrl+Z là hoàn tác tất cả.", "Dòng lệnh", "Điều khiển ghi chú bằng script từ bất kỳ terminal nào: tìm, đọc, tạo và cập nhật ghi chú, quản lý nhóm và thẻ, chia sẻ, xuất, sao lưu và khôi phục từ thùng rác. Kết quả trả về dạng JSON, và <code>killernotes --cli --help</code> liệt kê mọi lệnh."],
  "zh": ["尋找與取代", "Ctrl+F 在開啟的筆記中尋找，Ctrl+H 就地取代，並提供大小寫相符、全字相符和規則運算式選項。Alt+8 會在所有包含該詞的筆記中一次取代：變更前先列出每則筆記與相符次數，按一次 Ctrl+Z 就能全部復原。", "命令列", "在任何終端機中用指令碼操作筆記：搜尋、讀取、建立和更新筆記，管理群組與標籤，分享、匯出、備份，以及從垃圾桶還原。輸出為 JSON，<code>killernotes --cli --help</code> 會列出所有命令。"],
  "zh-cn": ["查找和替换", "Ctrl+F 在打开的笔记中查找，Ctrl+H 就地替换，并提供区分大小写、全字匹配和正则表达式选项。Alt+8 会在所有包含该词的笔记中一次替换：更改前先列出每条笔记及其匹配数，按一次 Ctrl+Z 即可全部撤销。", "命令行", "在任意终端中用脚本操作笔记：搜索、读取、创建和更新笔记，管理分组和标签，分享、导出、备份，以及从回收站恢复。输出为 JSON，<code>killernotes --cli --help</code> 会列出所有命令。"]
};
  Object.keys(cards).forEach(function (locale) {
    if (!I18N[locale]) return;
    I18N[locale].f_find_t = cards[locale][0];
    I18N[locale].f_find_d = cards[locale][1];
    I18N[locale].f_cli_t = cards[locale][2];
    I18N[locale].f_cli_d = cards[locale][3];
  });
}());
