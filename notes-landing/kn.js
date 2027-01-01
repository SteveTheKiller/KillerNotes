/* KillerNotes site - shared chrome behavior (theme, accent, language, easter egg).
   Page-specific behavior (screenshot strip, outline scroll-spy) stays inline per page. */
(function () {
  var root = document.documentElement;
  var originalTitle = document.title;
  // What stands after "KillerNotes | " in the title of the front page, the privacy page and the help page. The other pages use their menu words.
  var TITLES = {
    "es": ["Notas cifradas gratuitas", "Privacidad", "Ayuda"],
    "fr": ["Notes chiffrées gratuites", "Confidentialité", "Aide"],
    "de": ["Kostenlose verschlüsselte Notizen", "Datenschutz", "Hilfe"],
    "it": ["Note cifrate gratuite", "Privacy", "Guida"],
    "pt": ["Notas criptografadas gratuitas", "Privacidade", "Ajuda"],
    "nb": ["Gratis krypterte notater", "Personvern", "Hjelp"],
    "sv": ["Gratis krypterade anteckningar", "Integritet", "Hjälp"],
    "pl": ["Darmowe szyfrowane notatki", "Prywatność", "Pomoc"],
    "cs": ["Bezplatné šifrované poznámky", "Soukromí", "Nápověda"],
    "hu": ["Ingyenes titkosított jegyzetek", "Adatvédelem", "Súgó"],
    "sl": ["Brezplačni šifrirani zapiski", "Zasebnost", "Pomoč"],
    "tr": ["Ücretsiz şifreli notlar", "Gizlilik", "Yardım"],
    "ru": ["Бесплатные зашифрованные заметки", "Конфиденциальность", "Справка"],
    "uk": ["Безкоштовні зашифровані нотатки", "Конфіденційність", "Довідка"],
    "kk": ["Тегін шифрланған жазбалар", "Құпиялық", "Анықтама"],
    "vi": ["Ghi chú mã hóa miễn phí", "Quyền riêng tư", "Trợ giúp"],
    "id": ["Catatan terenkripsi gratis", "Privasi", "Bantuan"],
    "ja": ["無料の暗号化メモ", "プライバシー", "ヘルプ"],
    "ko": ["무료 암호화 메모", "개인정보", "도움말"],
    "zh-cn": ["免费加密笔记", "隐私", "帮助"],
    "zh": ["免費加密筆記", "隱私權", "說明"],
    "bn": ["বিনামূল্যের এনক্রিপ্টেড নোট", "গোপনীয়তা", "সহায়তা"],
    "hi": ["मुफ़्त एन्क्रिप्टेड नोट", "गोपनीयता", "सहायता"],
    "ar": ["ملاحظات مشفّرة مجانية", "الخصوصية", "المساعدة"],
    "he": ["הערות מוצפנות בחינם", "פרטיות", "עזרה"],
    "fa": ["یادداشت‌های رمزگذاری‌شده‌ی رایگان", "حریم خصوصی", "راهنما"],
    "ur": ["مفت خفیہ کردہ نوٹس", "رازداری", "مدد"],
    "nl": ["Gratis versleutelde notities", "Privacy", "Help"],
    "th": ["โน้ตเข้ารหัสฟรี", "ความเป็นส่วนตัว", "วิธีใช้"]
  };
  var UI_EN = { ui_theme:'Theme', ui_language:'Language', ui_close:'Close', ui_more:'More', ui_copy:'Copy', ui_accent:'Accent color', ui_expand:'Expand section', ui_click:'click me', ui_image:'Expanded KillerNotes screenshot', ui_egg:'All 80 Notepad tabs may finally rest in peace.', ui_red:'Red', ui_orange:'Orange', ui_yellow:'Yellow', ui_green:'Green', ui_teal:'Teal', ui_blue:'Blue', ui_purple:'Purple', ui_magenta:'Magenta', mcp_gh:'KillerMCP on GitHub', ui_store:'Get KillerNotes from the Microsoft Store' };
  function uiText(key) {
    var lang = root.getAttribute('lang');
    lang = lang === 'zh-Hant' ? 'zh' : lang === 'zh-Hans' ? 'zh-cn' : lang;
    return (I18N && I18N[lang] && I18N[lang][key]) || UI_EN[key];
  }
  function localizedText(key) {
    var lang = root.getAttribute('lang');
    lang = lang === 'zh-Hant' ? 'zh' : lang === 'zh-Hans' ? 'zh-cn' : lang;
    var value = (I18N && I18N[lang] && I18N[lang][key]) || (EN && EN[key]) || '';
    var holder = document.createElement('span'); holder.innerHTML = value;
    holder.querySelectorAll('.kbd,.chev,.zoom-hint').forEach(function (n) { n.remove(); });
    return holder.textContent.trim();
  }
  function localizeChrome() {
    var themeDict = (window.I18N && window.I18N[root.getAttribute('lang')]) || {};
    document.querySelectorAll('.swatch[data-theme]').forEach(function (swatch) {
      if (!swatch.hasAttribute('data-en-theme-title')) swatch.setAttribute('data-en-theme-title', swatch.title);
      var title = themeDict['theme_' + swatch.getAttribute('data-theme')] || swatch.getAttribute('data-en-theme-title');
      swatch.title = title;
      swatch.setAttribute('aria-label', title);
    });
    var labels = { Theme:'ui_theme', 'Choose theme':'ui_theme', Language:'ui_language', Close:'ui_close', More:'ui_more', Copy:'ui_copy', 'Accent color':'ui_accent', 'Expand section':'ui_expand', 'click me':'ui_click', 'Expanded KillerNotes screenshot':'ui_image', Red:'ui_red', Orange:'ui_orange', Yellow:'ui_yellow', Green:'ui_green', Teal:'ui_teal', Blue:'ui_blue', Purple:'ui_purple', Magenta:'ui_magenta', 'KillerMCP on GitHub':'mcp_gh', 'Get KillerNotes from the Microsoft Store':'ui_store' };
    ['title', 'aria-label'].forEach(function (attr) {
      document.querySelectorAll('[' + attr + ']').forEach(function (n) {
        var mark = 'data-ui-' + attr;
        var key = n.getAttribute(mark) || labels[n.getAttribute(attr)];
        if (key) { n.setAttribute(mark, key); n.setAttribute(attr, uiText(key)); }
      });
    });
    // The release script rewrites the hero facts by matching the plain English label spans,
    // so those labels carry no data-i18n and are translated here instead.
    var heroLang = root.getAttribute('lang'); heroLang = heroLang === 'zh-Hant' ? 'zh' : heroLang === 'zh-Hans' ? 'zh-cn' : heroLang;
    var heroDict = (I18N && I18N[heroLang]) || {};
    document.querySelectorAll('.hero-info .row, .b-facts .row').forEach(function (row) {
      var label = row.querySelector('.k'), value = row.querySelector('.v');
      if (label) {
        if (!label.hasAttribute('data-en-label')) label.setAttribute('data-en-label', label.textContent.trim());
        var english = label.getAttribute('data-en-label');
        var labelText = heroDict['ui_' + english] || english;
        if (label.textContent !== labelText) label.textContent = labelText;
      }
      // A value that holds an element (the checksums button) translates itself through data-i18n;
      // rewriting its text here would throw the button away.
      if (value && !value.classList.contains('hash') && !value.firstElementChild) {
        if (!value.hasAttribute('data-en-value')) value.setAttribute('data-en-value', value.textContent);
        var englishValue = value.getAttribute('data-en-value');
        var valueText = heroDict.kn_single_exe ? englishValue.replace(/single exe$/, heroDict.kn_single_exe) : englishValue;
        if (value.textContent !== valueText) value.textContent = valueText;
      }
    });
    document.querySelectorAll('[data-ui-caption]').forEach(function (n) {
      var text = localizedText(n.getAttribute('data-ui-caption'));
      if (text && n.textContent !== text) n.textContent = text;
    });
    document.querySelectorAll('.diagram').forEach(function (figure) {
      var svg = figure.querySelector('svg'), caption = figure.querySelector('figcaption');
      if (svg && caption) {
        var text = localizedText(caption.getAttribute('data-i18n'));
        if (text) svg.setAttribute('aria-label', text);
      }
      figure.querySelectorAll('text[data-fit-width]').forEach(function (n) {
        if (!n.getComputedTextLength) return;
        n.removeAttribute('textLength'); n.removeAttribute('lengthAdjust');
        var width = Number(n.getAttribute('data-fit-width'));
        if (n.getComputedTextLength() > width) {
          n.setAttribute('textLength', width); n.setAttribute('lengthAdjust', 'spacingAndGlyphs');
        }
      });
    });
    var page = window.location.pathname.split('/').pop();
    var titleWords = TITLES[heroLang], words = !titleWords ? '' : /^mcp/.test(page) ? 'MCP' : /^about/.test(page) ? localizedText('nav_about') :
      /^technical/.test(page) ? localizedText('nav_tech') : /^privacy/.test(page) ? titleWords[1] : /^help/.test(page) ? titleWords[2] : titleWords[0];
    var title = words ? 'KillerNotes | ' + words : originalTitle;
    if (document.title !== title) document.title = title;
    var intro = document.querySelector('.page-hero p[data-i18n], .tagline[data-i18n]');
    if (page.indexOf('mcp') >= 0) {
      var language = root.getAttribute('lang'); language = language === 'zh-Hant' ? 'zh' : language === 'zh-Hans' ? 'zh-cn' : language;
      var mcpDescription = (I18N[language] && I18N[language].ui_mcp_description) || 'Create, organize, search, color, import, and export local KillerNotes notes from an AI agent through KillerMCP.';
      document.querySelectorAll('meta[name="description"],meta[property="og:description"],meta[name="twitter:description"]').forEach(function (n) { n.setAttribute('content', mcpDescription); });
    }
    if (intro) {
      var description = localizedText(intro.getAttribute('data-i18n'));
      document.querySelectorAll('meta[name="description"],meta[property="og:description"],meta[name="twitter:description"]').forEach(function (n) { n.setAttribute('content', description); });
    }
    document.querySelectorAll('meta[property="og:title"],meta[name="twitter:title"]').forEach(function (n) { n.setAttribute('content', title); });
    document.querySelectorAll('footer .left a:first-child').forEach(function (n) {
      var lang = root.getAttribute('lang'); lang = lang === 'zh-Hant' ? 'zh' : lang === 'zh-Hans' ? 'zh-cn' : lang;
      var text = (I18N[lang] && I18N[lang].footer_src) || 'Source on GitHub';
      if (n.textContent !== text) n.textContent = text;
    });
  }
  // The highlighter ink of the Light theme, the same file on every site.
  document.head.appendChild(document.createElement('script')).src = new URL('landing-ink.js?v=3', document.currentScript.src).href;
  // The names of the top bar's icons, also the same file on every site.
  document.head.appendChild(document.createElement('script')).src = new URL('landing-bar.js?v=2', document.currentScript.src).href;
  var THEMES = ['dark','light','hc','trashpolka','exposure','bruised','mourning','delirium','sepulchre','decay'];
  // Themes that take an accent. All but the first three each keep their own, stored apart from the others.
  var NEUTRAL = ['dark','light','hc','trashpolka','exposure','bruised','mourning','delirium','sepulchre'];
  // In these a color changes the whole page. The palettes are in landing-paper.css, picked by data-bruised, data-mourning, data-delirium and data-sepulchre.
  var WHOLE = ['bruised','mourning','delirium','sepulchre'];
  var OWN = { trashpolka: { key: 'knotes-tp-accent', first: 'red' }, exposure: { key: 'knotes-ex-accent', first: 'orange' }, bruised: { key: 'knotes-br-accent', first: 'red' }, mourning: { key: 'knotes-mo-accent', first: 'purple' }, delirium: { key: 'knotes-de-accent', first: 'red' }, sepulchre: { key: 'knotes-se-accent', first: 'teal' } };
  // These were themes of their own and are Bruised or Delirium in these colors now. A saved name is read as that, here and before
  // the first paint (the script at the top of every page), and stays saved until the visitor picks something new.
  var OLD = { blood: ['bruised','red'], greed: ['bruised','green'], cyanotic: ['bruised','blue'], malaise: ['delirium','teal'], ectoplasm: ['delirium','purple'] };
  function accentKey(t) { return OWN[t] ? OWN[t].key : 'knotes-accent'; }
  function saveTheme(t) { try { localStorage.setItem('knotes-theme', t); } catch (e) {} }
  var THEMED = ['decay'];  // fixed-color wordmark art
  // Per-family palette copied from the app: [ Accent (bright: text/links/logo/outlines), SelectionBg (darker fill: solid buttons, selected tab edges) ].
  var ACCENTS = {
    dark:  { red:['#FF7C77','#5E1C1C'], orange:['#E8962C','#F29A28'], yellow:['#EAD900','#F2E500'], green:['#22BB56','#1C5E38'], teal:['#1FB8A8','#1C5E5C'], blue:['#50AEE8','#1C3B5E'], purple:['#C08FE6','#411C5E'], magenta:['#FF6CD1','#F664CB'] },
    light: { red:['#FF6F61','#FF6F61'], orange:['#FF9F33','#FF9F33'], yellow:['#FFE81A','#FFE81A'], green:['#6BE45C','#6BE45C'], teal:['#38DCCB','#38DCCB'], blue:['#5CC4FF','#5CC4FF'], purple:['#BB80FF','#BB80FF'], magenta:['#FF7AD0','#FF7AD0'] },
    hc:    { red:['#FF3131','#FF2929'], orange:['#FF910A','#FF910A'], yellow:['#FFEB00','#FFEB00'], green:['#00FF66','#00FF66'], teal:['#0AFFE7','#0AFFE7'], blue:['#298DFF','#298DFF'], purple:['#C34AFF','#BD37FF'], magenta:['#FF2BBD','#FF2BBD'] },
    // Trash Polka: hover and pressed stay on the base color, like the app.
    trashpolka: { red:['#D7263D','#D7263D'], orange:['#EE7B22','#EE7B22'], yellow:['#EED500','#EED500'], green:['#7A9A3A','#7A9A3A'], teal:['#1E9A96','#1E9A96'], blue:['#3A6FD0','#3A6FD0'], purple:['#8A4CC2','#8A4CC2'], magenta:['#E4588E','#E4588E'] },
    // Exposure: the bright tone is for what is thin, and what is filled is dark. Red and magenta are a little lighter than the app's #E64843 and #EB50A2, for small text.
    exposure: { red:['#F06661','#57070A'], orange:['#F26727','#662108'], yellow:['#F2A218','#5C3605'], green:['#46B855','#0B381A'], teal:['#39BDB8','#053C40'], blue:['#50A2EB','#082852'], purple:['#B770E0','#3C154C'], magenta:['#F068B0','#540A2D'] },
    // Bruised, Mourning, Delirium and Sepulchre: only for the accent menu's dots. Delirium's show two colors, from landing-paper.css.
    delirium: { red:['#641D25'], orange:['#6E3A0C'], yellow:['#73510A'], green:['#0E4B31'], teal:['#563343'], blue:['#17326F'], purple:['#5E1764'], magenta:['#6E144C'] },
    mourning: { red:['#D197A1'], orange:['#DBA682'], yellow:['#DBCD88'], green:['#9CB999'], teal:['#99CEC2'], blue:['#9EC5E1'], purple:['#AEA3C3'], magenta:['#C89EC3'] },
    bruised: { red:['#CC1A2B'], orange:['#E3701D'], yellow:['#EDD22E'], green:['#138A42'], teal:['#1A8888'], blue:['#1A7DB0'], purple:['#991FE8'], magenta:['#C63288'] },
    sepulchre: { red:['#FEA9A5'], orange:['#FFAC76'], yellow:['#EFD55F'], green:['#97CD9C'], teal:['#8CCAC8'], blue:['#9BC2F6'], purple:['#CBB5F5'], magenta:['#F3A9D3'] }
  };
  // SelectionBg (muted accent) for inactive tab/card edges; brightens to accent on hover. Mirrors KillerTools themes.ts.
  var SEL = {
    dark:  { red:'#5E1C1C', orange:'#5E3B16', yellow:'#2A2908', green:'#1C5E38', teal:'#1C5E5C', blue:'#1C3B5E', purple:'#411C5E', magenta:'#2A0D24' },
    light: { red:'#FF6F61', orange:'#FF9F33', yellow:'#FFE81A', green:'#6BE45C', teal:'#38DCCB', blue:'#5CC4FF', purple:'#BB80FF', magenta:'#FF7AD0' },
    hc:    { red:'#380000', orange:'#4E2900', yellow:'#2E2B00', green:'#003314', teal:'#003832', blue:'#0A2C50', purple:'#250038', magenta:'#2E0022' },
    trashpolka: { red:'#4A1218', orange:'#55300E', yellow:'#EED500', green:'#303A1D', teal:'#153A39', blue:'#1D2D4A', purple:'#352346', magenta:'#502636' },
    exposure: { red:'#422021', orange:'#42291F', yellow:'#42331F', green:'#26412D', teal:'#213F41', blue:'#222F41', purple:'#3B2741', magenta:'#422230' }
  };
  function famFor(t) { return t === 'light' || t === 'hc' || OWN[t] ? t : 'dark'; }
  // Text on an accent fill uses white or near-black, whichever contrasts more with that fill.
  // Three accents are drawn lighter as text, for contrast. Swatches and filled buttons use the app's own color.
  var FILL = { '#FF7C77': '#EA524C', '#FF3131': '#FF2929', '#C34AFF': '#BD37FF',
    '#F06661': '#57070A', '#F26727': '#662108', '#F2A218': '#5C3605', '#46B855': '#0B381A', '#39BDB8': '#053C40', '#50A2EB': '#082852', '#B770E0': '#3C154C', '#F068B0': '#540A2D' };
  function fillOf(hex) { return FILL[String(hex).toUpperCase()] || hex; }
  function readableOn(hex) {
    var lum = function (h) { var c = [1, 3, 5].map(function (i) { var v = parseInt(h.substr(i, 2), 16) / 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]; };
    var l = lum(hex), dark = lum('#1e1f22');
    return (1.05 / (l + 0.05)) >= ((l + 0.05) / (dark + 0.05)) ? '#ffffff' : '#1e1f22';
  }

  var swatches = [].slice.call(document.querySelectorAll('.swatch'));
  var accDots  = [].slice.call(document.querySelectorAll('.acc'));
  var accentSwitch = document.getElementById('accentSwitch');
  var accToggle = document.getElementById('accentToggle');
  var accPop = document.getElementById('accentPop');
  var curAccent = 'purple';

  function buildThemeFlyout() {
    var group = document.querySelector('.topbar .tgrp');
    if (!group || !group.parentNode) return;
    var toggle = document.createElement('button');
    toggle.type = 'button';
    toggle.className = 'theme-toggle';
    toggle.title = 'Theme';
    toggle.setAttribute('aria-label', 'Choose theme');
    toggle.setAttribute('aria-haspopup', 'true');
    toggle.setAttribute('aria-expanded', 'false');
    var preview = document.createElement('span');
    preview.setAttribute('aria-hidden', 'true');
    toggle.appendChild(preview);
    group.parentNode.insertBefore(toggle, group);

    function syncPreview(name) {
      var active = group.querySelector('.swatch[data-theme="' + name + '"]');
      if (!active) active = group.querySelector('.swatch');
      if (!active) return;
      preview.className = active.className;
      preview.style.cssText = active.style.cssText;   // the accent stands in the style
      preview.removeAttribute('aria-pressed');
    }
    function closeFlyout(focusToggle) {
      group.classList.remove('open');
      toggle.setAttribute('aria-expanded', 'false');
      if (focusToggle) toggle.focus();
    }
    toggle.addEventListener('click', function (e) {
      e.stopPropagation();
      var opening = !group.classList.contains('open');
      group.classList.toggle('open', opening);
      toggle.setAttribute('aria-expanded', opening ? 'true' : 'false');
    });
    group.addEventListener('click', function (e) {
      var swatch = e.target.closest('.swatch[data-theme]');
      if (!swatch) return;
      syncPreview(swatch.getAttribute('data-theme'));
      closeFlyout(false);
    });
    document.addEventListener('click', function (e) {
      if (!group.contains(e.target) && !toggle.contains(e.target)) closeFlyout(false);
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && group.classList.contains('open')) closeFlyout(true);
    });
    syncPreview(root.getAttribute('data-theme') || 'dark');
  }
  buildThemeFlyout();


  function applyAccent(name) {
    var theme = root.getAttribute('data-theme');
    var fam = famFor(theme);
    var whole = WHOLE.indexOf(theme) >= 0;
    if (!ACCENTS[fam][name]) name = whole ? OWN[theme].first : 'purple';
    NEUTRAL.forEach(function (neutralTheme) {
      if (accentKey(neutralTheme) !== accentKey(fam) || WHOLE.indexOf(neutralTheme) >= 0) return;
      var preview = ACCENTS[neutralTheme][name];
      if (preview) document.querySelectorAll('.sw-' + neutralTheme).forEach(function (dot) {
        dot.style.setProperty('--sw-accent', fillOf(preview[0]));
      });
    });
    curAccent = name;
    var pair = ACCENTS[fam][name];
    var neutral = NEUTRAL.indexOf(theme) >= 0 && !whole;
    if (whole) root.setAttribute('data-' + theme, name);
    root.toggleAttribute('data-yellow-outline', neutral && fam === 'light');
    if (neutral) {
      root.style.setProperty('--accent', pair[0]);
      root.style.setProperty('--btn', pair[1]);
      root.style.setProperty('--sel', (SEL[fam] && SEL[fam][name]) || pair[1]);
      root.style.setProperty('--btn-text', readableOn(pair[1]));
      root.style.setProperty('--accent-text', readableOn(pair[0]));
      try { localStorage.setItem('knotes-av', pair[0] + '|' + pair[1]); } catch (e) {}
    } else {
      root.style.removeProperty('--accent');
      root.style.removeProperty('--btn');
      root.style.removeProperty('--sel');
      root.style.removeProperty('--btn-text');
      root.style.removeProperty('--accent-text');
    }
    accDots.forEach(function (d) {
      var p = ACCENTS[fam][d.dataset.accent];
      if (p) { d.style.background = fillOf(p[0]); d.style.color = fillOf(p[0]); }
      d.setAttribute('aria-pressed', d.dataset.accent === name ? 'true' : 'false');
    });
    if (accToggle) { accToggle.style.background = fillOf(pair[0]); accToggle.title = uiText('ui_accent'); }
    try { localStorage.setItem(accentKey(fam), name); } catch (e) {}
    if (window.TrashPolka) { if (fam === 'trashpolka') window.TrashPolka.apply(pair[0]); else window.TrashPolka.clear(); }
    if (window.Exposure) { if (fam === 'exposure') window.Exposure.apply(pair[0]); else window.Exposure.clear(); }
    updateLogos();
  }

  // The wordmark is an SVG with the accent baked in, so it is swapped rather than recolored.
  // Files come from Killer Branding/make-logo-svgs.py and share a 3950-unit viewBox height with
  // every other app's, which is what keeps "Killer" the same size across all the sites.
  // -whole- is the icon and the name in one piece, -logo- the name alone (class wm-words): in the top bar on
  // phones, where landing-bar.css picks one of the two, and beside the KillerMCP page's own icons.
  // 'hc' is this site's name for the black family, whose six hexes differ from the dark ones.
  function updateLogos() {
    var t =root.getAttribute('data-theme');
    var end;
    if (THEMED.indexOf(t) >= 0) {
      // Fixed-color themes carry their own wordmark art, colored with the theme's in-app
      // AccentLogo resource (make-logo-svgs.py --themes).
      end = t + '.svg';
    } else {
      // Trash Polka has no wordmark art of its own yet, so it uses the Black one in its accent. Exposure's has light letters, Bruised's has cream ones.
      var variant = t === 'light' || t === 'exposure' || WHOLE.indexOf(t) >= 0 ? t : (t === 'hc' || t === 'trashpolka') ? 'black' : 'dark';
      var color = (NEUTRAL.indexOf(t) >= 0) ? curAccent : 'purple';
      end = variant + '-' + color + '.svg';
    }
    var imgs = document.querySelectorAll('img.wm-logo');
    for (var i = 0; i < imgs.length; i++) imgs[i].src = 'brand/killernotes-' + (imgs[i].classList.contains('wm-words') ? 'logo-' : 'whole-') + end;
  }

  function setTheme(name) {
    if (THEMES.indexOf(name) < 0) name = 'dark';
    if (accentKey(name) !== accentKey(root.getAttribute('data-theme'))) {
      var stored = null;
      try { stored = localStorage.getItem(accentKey(name)); } catch (e) {}
      curAccent = stored || (OWN[name] ? OWN[name].first : 'purple');
    }
    root.setAttribute('data-theme', name);
    swatches.forEach(function (s) { s.setAttribute('aria-pressed', s.dataset.theme === name ? 'true' : 'false'); });
    if (accentSwitch) accentSwitch.hidden = NEUTRAL.indexOf(name) < 0;
    applyAccent(curAccent);
  }

  swatches.forEach(function (s) { s.addEventListener('click', function () { setTheme(s.dataset.theme); saveTheme(s.dataset.theme); if (NEUTRAL.indexOf(s.dataset.theme) >= 0) showAccentBar(); else hideAccentBar(); }); });
  // Right-to-left languages mirror the page: the toolbar's buttons and the content scrollbar move to the left.
  function isRtl() { return root.getAttribute('dir') === 'rtl'; }
  // Build a drop-down accent bar under the toolbar (moves the swatches out of the small header popup).
  var accentBar = null;
  var topbarEl = document.querySelector('.topbar');
  if (topbarEl && accDots.length) {
    accentBar = document.createElement('div');
    accentBar.className = 'accent-bar';
    var pill = document.createElement('div'); pill.className = 'pill';
    var grip = document.createElement('span'); grip.className = 'grip'; grip.setAttribute('aria-hidden', 'true');
    pill.appendChild(grip);
    var blbl = document.createElement('span'); blbl.className = 'lbl'; blbl.setAttribute('data-i18n', 'accent_label'); blbl.textContent = 'accent:';
    pill.appendChild(blbl);
    accDots.forEach(function (d) { pill.appendChild(d); });
    var bx = document.createElement('button'); bx.className = 'x'; bx.setAttribute('aria-label', 'Close'); bx.innerHTML = '&times;';
    bx.addEventListener('click', hideAccentBar);
    pill.appendChild(bx);
    accentBar.appendChild(pill);
    topbarEl.parentNode.insertBefore(accentBar, topbarEl.nextSibling);
    if (accPop) accPop.remove();

    // Drag the strip sideways by its grip, clamped so it stays inside the content pane (the frame).
    var dragDx = 0, dragging = false, dragged = false, placedRtl = null, dragStartX = 0, dragStartDx = 0;
    function dragClamp(v) {
      var vw = window.innerWidth, pw = pill.offsetWidth, pad = 6, left = 8, right = vw - 8;
      var f = document.querySelector('.content');
      // Extra inset on the scrollbar's side so the pill clears the content scrollbar at its max position.
      if (f) { var fr = f.getBoundingClientRect(); if (fr.width > 0) { left = fr.left + pad + (isRtl() ? 12 : 0); right = fr.right - pad - (isRtl() ? 0 : 12); } }
      var centerLeft = vw / 2 - pw / 2, min = left - centerLeft, max = right - pw - centerLeft;
      if (min > max) return 0;
      return Math.max(min, Math.min(max, v));
    }
    grip.addEventListener('mousedown', function (e) {
      dragging = true; dragStartX = e.clientX; dragStartDx = dragDx;
      document.body.style.userSelect = 'none'; e.preventDefault();
    });
    window.addEventListener('mousemove', function (e) {
      if (!dragging) return;
      dragged = true;
      dragDx = dragClamp(dragStartDx + e.clientX - dragStartX);
      pill.style.transform = 'translateX(' + dragDx + 'px)';
    });
    window.addEventListener('mouseup', function () {
      if (!dragging) return; dragging = false; document.body.style.userSelect = '';
    });
    function dockAccentBar() {
      var contentPane = document.querySelector('.content');
      if (contentPane) accentBar.style.top = Math.round(contentPane.getBoundingClientRect().top) + 'px';
    }
    window.addEventListener('resize', function () { dockAccentBar(); dragDx = dragClamp(dragDx); pill.style.transform = 'translateX(' + dragDx + 'px)'; });
    // Default position: the top corner nearest the theme picker, right, or left in a right-to-left language
    // (still draggable from there). It changes sides with the language, unless the visitor has dragged it.
    function placeAccentBar() {
      if (dragged || placedRtl === isRtl()) return;
      placedRtl = isRtl();
      dragDx = dragClamp(placedRtl ? -1e6 : 1e6);
      pill.style.transform = 'translateX(' + dragDx + 'px)';
    }
    requestAnimationFrame(function () {
      placeAccentBar();
      new MutationObserver(placeAccentBar).observe(root, { attributes: true, attributeFilter: ['dir'] });
    });
  }
  function showAccentBar() { if (accentBar && NEUTRAL.indexOf(root.getAttribute('data-theme')) >= 0) { var contentPane = document.querySelector('.content'); if (contentPane) accentBar.style.top = Math.round(contentPane.getBoundingClientRect().top) + 'px'; accentBar.classList.add('show'); if (accToggle) accToggle.setAttribute('aria-expanded', 'true'); } }
  function hideAccentBar() { if (accentBar) { accentBar.classList.remove('show'); if (accToggle) accToggle.setAttribute('aria-expanded', 'false'); } }
  accDots.forEach(function (d) { d.addEventListener('click', function () { applyAccent(d.dataset.accent); saveTheme(root.getAttribute('data-theme')); }); });
  if (accToggle) {
    accToggle.addEventListener('click', function (e) { e.stopPropagation(); if (accentBar && accentBar.classList.contains('show')) hideAccentBar(); else showAccentBar(); });
  }
  document.addEventListener('click', function (e) { if (accentBar && accentBar.classList.contains('show') && !e.target.closest('.accent-bar') && !e.target.closest('#accentToggle')) hideAccentBar(); });

  // ---- i18n (English complete; other languages fall back to English until translated) ----
  var I18N = (typeof window !== 'undefined' && window.I18N) ? window.I18N : {};
  var EN = {};
  document.querySelectorAll('[data-i18n]').forEach(function (n) { EN[n.getAttribute('data-i18n')] = n.innerHTML; });
  var LANGS = ['en','cs','es','de','fr','it','ja','tr','vi','zh','zh-cn','bn','hu','pl','ru','uk','nb','pt','kk','sl','sv','ko','ar','he','fa','ur','hi','id','nl','th'];
  // These four read right to left: applyLang sets dir="rtl" on <html> and the page mirrors.
  var RTL = { ar: 1, he: 1, fa: 1, ur: 1 };
  var FLAGS = {
    sv: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#006aa7"/><rect x="7" width="4" height="24" fill="#fecc00"/><rect y="10" width="24" height="4" fill="#fecc00"/></svg>',
    // Taegeuk in the middle, a trigram in each corner; solid bars are one rect, broken bars two.
    ko: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><g transform="rotate(34 12 12)"><circle cx="12" cy="12" r="5.2" fill="#0047a0"/><path d="M6.8 12a5.2 5.2 0 0 1 10.4 0a2.6 2.6 0 0 0-5.2 0a2.6 2.6 0 0 1-5.2 0Z" fill="#cd2e3a"/></g><g fill="#000"><g transform="translate(4.3 4.3) rotate(-45)"><rect x="-1.8" y="-1.75" width="3.6" height=".7"/><rect x="-1.8" y="-.35" width="3.6" height=".7"/><rect x="-1.8" y="1.05" width="3.6" height=".7"/></g><g transform="translate(4.3 19.7) rotate(45)"><rect x="-1.8" y="-1.75" width="3.6" height=".7"/><rect x="-1.8" y="-.35" width="1.5" height=".7"/><rect x=".3" y="-.35" width="1.5" height=".7"/><rect x="-1.8" y="1.05" width="3.6" height=".7"/></g><g transform="translate(19.7 4.3) rotate(45)"><rect x="-1.8" y="-1.75" width="1.5" height=".7"/><rect x=".3" y="-1.75" width="1.5" height=".7"/><rect x="-1.8" y="-.35" width="3.6" height=".7"/><rect x="-1.8" y="1.05" width="1.5" height=".7"/><rect x=".3" y="1.05" width="1.5" height=".7"/></g><g transform="translate(19.7 19.7) rotate(-45)"><rect x="-1.8" y="-1.75" width="1.5" height=".7"/><rect x=".3" y="-1.75" width="1.5" height=".7"/><rect x="-1.8" y="-.35" width="1.5" height=".7"/><rect x=".3" y="-.35" width="1.5" height=".7"/><rect x="-1.8" y="1.05" width="1.5" height=".7"/><rect x=".3" y="1.05" width="1.5" height=".7"/></g></g></svg>',
    sl: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#fff"/><rect y="8" width="24" height="8" fill="#005da4"/><rect y="16" width="24" height="8" fill="#ed1c24"/><path d="M4 4h7v6c0 3-3.5 5-3.5 5S4 13 4 10Z" fill="#005da4" stroke="#ed1c24" stroke-width=".5"/><path d="m5 10 1.5-2 1 1 1-1 1.5 2v1H5Z" fill="#fff"/></svg>',
    en: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><g fill="#b22234"><rect width="24" height="1.85"/><rect y="3.7" width="24" height="1.85"/><rect y="7.4" width="24" height="1.85"/><rect y="11.1" width="24" height="1.85"/><rect y="14.8" width="24" height="1.85"/><rect y="18.5" width="24" height="1.85"/><rect y="22.2" width="24" height="1.8"/></g><rect width="11" height="12.95" fill="#3c3b6e"/></svg>',
    cs: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#fff"/><rect y="12" width="24" height="12" fill="#d7141a"/><polygon points="0,0 12,12 0,24" fill="#11457e"/></svg>',
    es: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#c60b1e"/><rect y="6" width="24" height="12" fill="#ffc400"/></svg>',
    de: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#000"/><rect y="8" width="24" height="8" fill="#dd0000"/><rect y="16" width="24" height="8" fill="#ffce00"/></svg>',
    fr: '<svg viewBox="0 0 24 24"><rect width="8" height="24" fill="#0055a4"/><rect x="8" width="8" height="24" fill="#fff"/><rect x="16" width="8" height="24" fill="#ef4135"/></svg>',
    ja: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><circle cx="12" cy="12" r="7" fill="#bc002d"/></svg>',
    tr: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#e30a17"/><circle cx="9.5" cy="12" r="5" fill="#fff"/><circle cx="11" cy="12" r="4" fill="#e30a17"/><polygon points="15.5,9.4 16.12,11.15 17.97,11.2 16.5,12.32 17.03,14.1 15.5,13.05 13.97,14.1 14.5,12.32 13.03,11.2 14.88,11.15" fill="#fff"/></svg>',
    vi: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#da251d"/><polygon points="12,4.5 13.76,9.93 19.47,9.93 14.86,13.28 16.62,18.72 12,15.36 7.38,18.72 9.14,13.28 4.53,9.93 10.24,9.93" fill="#ff0"/></svg>',
    zh: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fe0000"/><rect width="12" height="12" fill="#000095"/><polygon points="6,3 7.2,6.6 11,6.6 7.9,8.8 9.1,12.4 6,10.2 2.9,12.4 4.1,8.8 1,6.6 4.8,6.6" fill="#fff"/></svg>',
    'zh-cn': '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#de2910"/><polygon points="4,3 4.9,5.6 7.6,5.6 5.4,7.3 6.2,9.9 4,8.3 1.8,9.9 2.6,7.3 0.4,5.6 3.1,5.6" fill="#ffde00"/></svg>',
    bn: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#006a4e"/><circle cx="10.5" cy="12" r="6" fill="#f42a41"/></svg>',
    hu: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ce2939"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#477050"/></svg>',
    it: '<svg viewBox="0 0 24 24"><rect width="8" height="24" fill="#009246"/><rect x="8" width="8" height="24" fill="#fff"/><rect x="16" width="8" height="24" fill="#ce2b37"/></svg>',
    pl: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#fff"/><rect y="12" width="24" height="12" fill="#dc143c"/></svg>',
    ru: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#fff"/><rect y="8" width="24" height="8" fill="#0039a6"/><rect y="16" width="24" height="8" fill="#d52b1e"/></svg>',
    uk: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#0057b7"/><rect y="12" width="24" height="12" fill="#ffd700"/></svg>',
    nb: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#ba0c2f"/><rect x="6" width="6" height="24" fill="#fff"/><rect y="9" width="24" height="6" fill="#fff"/><rect x="7.5" width="3" height="24" fill="#00205b"/><rect y="10.5" width="24" height="3" fill="#00205b"/></svg>',
    pt: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#009c3b"/><polygon points="12,3.5 21.5,12 12,20.5 2.5,12" fill="#ffdf00"/><circle cx="12" cy="12" r="4.6" fill="#002776"/></svg>',
    kk: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#00afca"/><circle cx="12" cy="12" r="4.5" fill="#f6d34a"/><g stroke="#f6d34a" stroke-width="1"><path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M18.4 5.6l-2.1 2.1M7.7 16.3l-2.1 2.1"/></g></svg>',
    ar: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#007a3d"/><text x="12" y="12.5" text-anchor="middle" dominant-baseline="central" font-family="Segoe UI, Tahoma, sans-serif" font-size="16" fill="#fff">ع</text></svg>',
    he: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><rect y="3.5" width="24" height="3" fill="#0038b8"/><rect y="17.5" width="24" height="3" fill="#0038b8"/><path d="M12 8.2 15.3 13.9 8.7 13.9Z M12 15.8 8.7 10.1 15.3 10.1Z" fill="none" stroke="#0038b8" stroke-width="1"/></svg>',
    fa: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#239f40"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#da0000"/><path d="M12 9.2v5.6M10.4 9.8a2.4 2.4 0 0 0 0 4.4M13.6 9.8a2.4 2.4 0 0 1 0 4.4" fill="none" stroke="#da0000" stroke-width=".9"/></svg>',
    ur: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#01411c"/><rect width="6" height="24" fill="#fff"/><circle cx="14.6" cy="12.4" r="5" fill="#fff"/><circle cx="16" cy="11.2" r="4.3" fill="#01411c"/><polygon points="18,7.9 18.38,8.97 19.52,9.01 18.62,9.7 18.94,10.79 18,10.15 17.06,10.79 17.38,9.7 16.48,9.01 17.62,8.97" fill="#fff"/></svg>',
    hi: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ff9933"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#138808"/><circle cx="12" cy="12" r="2.8" fill="none" stroke="#000080" stroke-width=".7"/><path d="M12 9.2v5.6M9.2 12h5.6M10 10l4 4M14 10l-4 4" stroke="#000080" stroke-width=".4"/></svg>',
    id: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#ce1126"/><rect y="12" width="24" height="12" fill="#fff"/></svg>',
    nl: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ae1c28"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#21468b"/></svg>',
    th: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#a51931"/><rect y="4" width="24" height="16" fill="#f4f5f8"/><rect y="8" width="24" height="8" fill="#2d2a4a"/></svg>'
  };
  // Each menu row leads with the same round flag the toggle shows and ends with the locale
  // tag, matching killertools.net. Keys are lowercase: zh is Traditional, zh-cn Simplified.
  var LANG_CODES = { en: 'en-US', bn: 'bn-BD', cs: 'cs-CZ', de: 'de-DE', es: 'es-ES', fr: 'fr-FR', hu: 'hu-HU', it: 'it-IT', ja: 'ja-JP', kk: 'kk-KZ', ko: 'ko-KR', nb: 'nb-NO', pl: 'pl-PL', pt: 'pt-BR', ru: 'ru-RU', sl: 'sl-SI', sv: 'sv-SE', tr: 'tr-TR', uk: 'uk-UA', vi: 'vi-VN', zh: 'zh-TW', 'zh-tw': 'zh-TW', 'zh-cn': 'zh-CN', ar: 'ar', he: 'he-IL', fa: 'fa-IR', ur: 'ur-PK', hi: 'hi-IN', id: 'id-ID', nl: 'nl-NL', th: 'th-TH' };
  [].forEach.call(document.querySelectorAll('.lang-item[data-lang]'), function (b) {
    var f = FLAGS[b.dataset.lang];
    if (f && !b.querySelector('.lang-flag')) b.insertAdjacentHTML('afterbegin', '<span class="lang-flag" aria-hidden="true">' + f + '</span>');
    var c = LANG_CODES[String(b.getAttribute('data-lang')).toLowerCase()];
    if (c && !b.querySelector('.lang-code')) b.insertAdjacentHTML('beforeend', '<span class="lang-code">' + c + '</span>');
  });
  // The language menu matches killertools.net row for row: the same native names in the
  // same order (English first, then by locale code). The one in use is a selected piece.
  var LANG_NAMES = { en: 'English', bn: 'বাংলা', cs: 'Čeština', de: 'Deutsch', es: 'Español', fr: 'Français', hu: 'Magyar', it: 'Italiano', ja: '日本語', kk: 'Қазақша', ko: '한국어', nb: 'Norsk', pl: 'Polski', pt: 'Português', ru: 'Русский', sl: 'Slovenščina', sv: 'Svenska', tr: 'Türkçe', uk: 'Українська', vi: 'Tiếng Việt', 'zh-cn': '简体中文', zh: '繁體中文', 'zh-tw': '繁體中文', ar: 'العربية', he: 'עברית', fa: 'فارسی', ur: 'اردو', hi: 'हिन्दी', id: 'Bahasa Indonesia', nl: 'Nederlands', th: 'ไทย' };
  var LANG_ORDER = ['en', 'ar', 'bn', 'cs', 'de', 'es', 'fa', 'fr', 'he', 'hi', 'hu', 'id', 'it', 'ja', 'kk', 'ko', 'nb', 'nl', 'pl', 'pt', 'ru', 'sl', 'sv', 'th', 'tr', 'uk', 'ur', 'vi', 'zh-cn', 'zh', 'zh-tw'];
  (function () {
    var menu = document.getElementById('langMenu');
    if (!menu) return;
    var key = function (b) { return String(b.getAttribute('data-lang')).toLowerCase(); };
    var rows = [].slice.call(menu.querySelectorAll('.lang-item[data-lang]'));
    rows.forEach(function (b) {
      var name = LANG_NAMES[key(b)];
      if (!name || b.querySelector('.lang-name')) return;
      [].slice.call(b.childNodes).forEach(function (n) { if (n.nodeType === 3) b.removeChild(n); });
      var span = document.createElement('span');
      span.className = 'lang-name';
      span.textContent = name;
      var flag = b.querySelector('.lang-flag');
      b.insertBefore(span, flag ? flag.nextSibling : b.firstChild);
    });
    rows.sort(function (a, b) { return LANG_ORDER.indexOf(key(a)) - LANG_ORDER.indexOf(key(b)); });
    rows.forEach(function (b) { menu.appendChild(b); });
  })();
  var langItems = [].slice.call(document.querySelectorAll('.lang-item'));
  var langToggle = document.getElementById('langToggle');
  var langMenu = document.getElementById('langMenu');

  function applyLang(lang) {
    if (LANGS.indexOf(lang) < 0) lang = 'en';
    root.setAttribute('lang', lang === 'zh' ? 'zh-Hant' : (lang === 'zh-cn' ? 'zh-Hans' : lang));
    if (RTL[lang]) root.setAttribute('dir', 'rtl'); else root.removeAttribute('dir');
    var dict = (lang === 'en') ? EN : (I18N[lang] || {});
    document.querySelectorAll('[data-i18n]').forEach(function (n) {
      var k = n.getAttribute('data-i18n');
      n.innerHTML = (dict && dict[k] != null) ? dict[k] : EN[k];
    });
    langItems.forEach(function (b) { b.setAttribute('aria-pressed', b.dataset.lang === lang ? 'true' : 'false'); });
    if (langToggle) langToggle.innerHTML = FLAGS[lang] || FLAGS.en;
    localizeChrome();
    try { localStorage.setItem('knotes-lang', lang); } catch (e) {}
  }
  function closeLangMenu() { if (langMenu) { langMenu.hidden = true; langToggle.setAttribute('aria-expanded', 'false'); } }
  if (langToggle && langMenu) {
    langToggle.addEventListener('click', function (e) {
      e.stopPropagation();
      var willOpen = langMenu.hidden;
      langMenu.hidden = !willOpen;
      langToggle.setAttribute('aria-expanded', willOpen ? 'true' : 'false');
    });
    langItems.forEach(function (b) { b.addEventListener('click', function () { applyLang(b.dataset.lang); closeLangMenu(); }); });
    document.addEventListener('click', function (e) { if (!langMenu.hidden && !e.target.closest('.lang-switch')) closeLangMenu(); });
  }

  // ---- Easter egg: click the version number ----
  var verEgg = document.getElementById('verEgg');
  var eggToast = document.getElementById('eggToast');
  if (verEgg) verEgg.addEventListener('click', function () {
    for (var i = 0; i < 18; i++) {
      var d = document.createElement('span');
      d.className = 'drip';
      d.style.left = (Math.random() * 100) + 'vw';
      d.style.height = (18 + Math.random() * 64) + 'px';
      d.style.opacity = (0.6 + Math.random() * 0.4).toFixed(2);
      var dur = 1.1 + Math.random() * 1.6;
      d.style.animation = 'dripfall ' + dur + 's linear forwards';
      d.style.animationDelay = (Math.random() * 0.5) + 's';
      document.body.appendChild(d);
      (function (el) { setTimeout(function () { el.remove(); }, (dur + 0.8) * 1000); })(d);
    }
    if (eggToast) {
      eggToast.textContent = uiText('ui_egg');
      eggToast.classList.add('show');
      clearTimeout(verEgg._t);
      verEgg._t = setTimeout(function () { eggToast.classList.remove('show'); }, 2800);
    }
  });

  // ---- Init ----
  var savedTheme = 'hc', savedAccent = 'purple', savedLang = 'en';
  try {
    savedTheme  = localStorage.getItem('knotes-theme')  || savedTheme;
    savedAccent = localStorage.getItem('knotes-accent') || savedAccent;
    savedLang   = localStorage.getItem('knotes-lang')   || savedLang;
  } catch (e) {}
  var was = OLD[savedTheme];
  if (was) {
    savedTheme = was[0];
    savedAccent = was[1];
  } else if (OWN[savedTheme]) {
    try { savedAccent = localStorage.getItem(accentKey(savedTheme)); } catch (e) { savedAccent = null; }
    savedAccent = savedAccent || OWN[savedTheme].first;
  }
  curAccent = savedAccent;
  setTheme(savedTheme);
  if (!was) saveTheme(root.getAttribute('data-theme'));
  applyLang(savedLang);
  new MutationObserver(localizeChrome).observe(document.body, { childList:true, subtree:true });
})();
/* Top bar fit: the bar never wraps. When it runs out of room, the navigation links move into a More
   menu from the end, then the Download button drops its label, and last the icons after it join the
   menu from the end. Android's goes only after everything has moved closer together, and the Store's is the
   last one to leave. Re-measured on resize, font load and language changes. */
(function () {
  var bar = document.querySelector('.topbar');
  if (!bar || !window.MutationObserver) return;
  var nav = bar.querySelector('.tb-nav');
  var more = document.createElement('div');
  more.className = 'tb-more';
  more.hidden = true;
  var btn = document.createElement('button');
  btn.type = 'button';
  btn.className = 'tb-more-toggle';
  btn.setAttribute('aria-haspopup', 'true');
  btn.setAttribute('aria-expanded', 'false');
  btn.setAttribute('aria-label', 'More');
  btn.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="5" cy="12" r="2"/><circle cx="12" cy="12" r="2"/><circle cx="19" cy="12" r="2"/></svg>';
  var menu = document.createElement('div');
  menu.className = 'lang-menu tb-more-menu';
  menu.hidden = true;
  more.appendChild(btn);
  more.appendChild(menu);
  if (nav && nav.parentNode === bar) bar.insertBefore(more, nav.nextSibling); else bar.appendChild(more);

  function mark(el) {
    if (!el) return null;
    var m = document.createComment('tb-slot');
    el.parentNode.insertBefore(m, el.nextSibling);
    return { el: el, slot: m };
  }
  var links = nav ? [].slice.call(nav.children).map(mark) : [];
  var extras = [].slice.call(bar.querySelectorAll('.tb-store, .tb-linux, .tb-android, .tb-mcp-link')).filter(function (e) { return e.parentNode === bar; }).map(mark);
  // The Store button is the last to leave the bar, and on a phone Android's icon the last before it.
  function named(name) { return extras.filter(function (m) { return m.el.classList.contains(name); })[0]; }
  var android = named('tb-android'), store = named('tb-store');
  var all = links.concat(extras);
  var busy = false;

  // The items are measured against the bar's own padding. A bar that is too full spills over on both sides
  // on a phone, and scrollWidth counts only one of them and, in Chrome, none of the padding.
  function over() {
    var box = bar.getBoundingClientRect(), style = getComputedStyle(bar), scale = box.width / bar.offsetWidth || 1;
    var left = box.left + parseFloat(style.paddingLeft) * scale - 1, right = box.right - parseFloat(style.paddingRight) * scale + 1;
    return [].some.call(bar.children, function (c) {
      var r = c.getBoundingClientRect();
      // An open menu hangs under the bar and takes no room in it.
      return r.width > 0 && (r.left < left || r.right > right) && getComputedStyle(c).position !== 'absolute';
    });
  }
  function close() { menu.hidden = true; btn.setAttribute('aria-expanded', 'false'); }
  function fit() {
    busy = true;
    close();
    all.forEach(function (m) { m.slot.parentNode.insertBefore(m.el, m.slot); });
    bar.classList.remove('tb-dl-icon', 'tb-tight');
    more.hidden = true;
    if (over()) {
      more.hidden = false;
      for (var i = links.length - 1; i >= 0 && over(); i--) menu.insertBefore(links[i].el, menu.firstChild);
      if (over()) bar.classList.add('tb-dl-icon');
      for (var j = extras.length - 1; j >= 0 && over(); j--) if (extras[j] !== android && extras[j] !== store) menu.appendChild(extras[j].el);
      if (over()) bar.classList.add('tb-tight');
      if (android && over()) menu.appendChild(android.el);
      if (store && over()) menu.appendChild(store.el);
      extras.forEach(function (m) { if (m.el.parentNode === menu) menu.appendChild(m.el); });
      if (!menu.children.length) more.hidden = true;
    }
    observer.takeRecords();
    busy = false;
  }
  var queued = false;
  function queue() {
    if (queued) return;
    queued = true;
    requestAnimationFrame(function () { queued = false; fit(); });
  }
  var observer = new MutationObserver(function () { if (!busy) queue(); });
  observer.observe(bar, { subtree: true, childList: true, characterData: true });
  window.addEventListener('resize', queue);
  // Logos, flags and fonts change widths without a DOM change, so watch every item's size too.
  if (window.ResizeObserver) {
    // What is in the More menu gets its size when the menu opens, and measuring again would close it.
    var sizes = new ResizeObserver(function (seen) { if (!busy && seen.some(function (s) { return !menu.contains(s.target); })) queue(); });
    sizes.observe(bar);
    [].forEach.call(bar.children, function (c) { sizes.observe(c); });
  }
  window.addEventListener('load', queue);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(queue);
  btn.addEventListener('click', function (e) {
    e.stopPropagation();
    var open = menu.hidden;
    menu.hidden = !open;
    btn.setAttribute('aria-expanded', open ? 'true' : 'false');
  });
  document.addEventListener('click', function (e) { if (!menu.hidden && !more.contains(e.target)) close(); });
  document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !menu.hidden) { close(); btn.focus(); } });
  fit();
})();
/* Film Grain: the same switch as the app's theme menu and KillerTools, on the family Alt+Shift+G chord.
   On by default; off sets data-grain="off", which empties --grain on every grained surface. */
(function () {
  'use strict';
  var root = document.documentElement;
  var KEY = 'film-grain';
  var LABELS = {
    en: 'Film Grain', bn: 'ফিল্ম গ্রেইন', cs: 'Filmové zrno', de: 'Filmkorn', es: 'Grano de película',
    fr: 'Grain de film', hu: 'Filmszemcse', it: 'Grana pellicola', ja: 'フィルムグレイン',
    kk: 'Пленка түйіршігі', nb: 'Filmkorn', no: 'Filmkorn', pl: 'Ziarno filmowe', pt: 'Granulação de filme',
    ru: 'Зернистость плёнки', sl: 'Filmska zrnatost', tr: 'Film greni', uk: 'Зернистість плівки',
    vi: 'Hạt phim', 'zh-hant': '底片顆粒', 'zh-hans': '胶片颗粒', sv: 'Filmkorn', ko: '필름 그레인',
    ar: 'حبيبات الفيلم', he: 'גרגר פילם', fa: 'دانه فیلم', ur: 'فلمی دانے', hi: 'फ़िल्म ग्रेन', id: 'Butiran Film'
  };
  var box = null, text = null;
  function apply(on) {
    root.setAttribute('data-grain', on ? 'on' : 'off');
    if (box) box.checked = on;
  }
  function set(on) {
    apply(on);
    try { localStorage.setItem(KEY, on ? 'on' : 'off'); } catch (e) {}
  }
  function label() {
    var lang = (root.getAttribute('lang') || 'en').toLowerCase();
    if (lang.indexOf('zh') === 0) lang = /hant|tw|hk/.test(lang) ? 'zh-hant' : 'zh-hans';
    else lang = lang.split('-')[0];
    return LABELS[lang] || LABELS.en;
  }
  function localize() {
    if (!text) return;
    text.textContent = label();
    text.parentNode.title = label() + ' (Alt+Shift+G)';
  }
  var saved = 'on';
  try { saved = localStorage.getItem(KEY) || 'on'; } catch (e) {}
  apply(saved !== 'off');

  var group = document.querySelector('.topbar .tgrp');
  if (group) {
    var sep = document.createElement('div');
    sep.className = 'tgrp-sep';
    sep.setAttribute('aria-hidden', 'true');
    var row = document.createElement('label');
    row.className = 'tgrp-grain';
    box = document.createElement('input');
    box.type = 'checkbox';
    box.checked = saved !== 'off';
    box.addEventListener('change', function () { set(box.checked); });
    text = document.createElement('span');
    row.appendChild(box);
    row.appendChild(text);
    group.appendChild(sep);
    group.appendChild(row);
    localize();
    new MutationObserver(localize).observe(root, { attributes: true, attributeFilter: ['lang'] });
  }
  document.addEventListener('keydown', function (e) {
    if (e.altKey && e.shiftKey && !e.ctrlKey && !e.metaKey && e.code === 'KeyG') {
      e.preventDefault();
      if (!e.repeat) set(root.getAttribute('data-grain') === 'off');
    }
  });
})();
