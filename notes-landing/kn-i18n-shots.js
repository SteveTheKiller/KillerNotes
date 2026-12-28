// The picture captions follow the pictures of 2.0.2: another theme or accent color in seven of them. It loads after
// kn-i18n-themes.js, because by then every text names the themes in its own language.
// Each row: the old and the new accent words of the tab card's, the syntax colors' and App Settings' picture.
(function () {
  var accents = {
    "it": ["verde acqua", "arancione", "rosso", "verde", "blu", "magenta"],
    "es": ["verde azulado", "naranja", "rojo", "verde", "azul", "magenta"],
    "fr": ["sarcelle", "orange", "rouge", "vert", "bleu", "magenta"],
    "de": ["Petrol-Akzent", "Orange-Akzent", "rotem", "grünem", "blauem Akzent", "Magenta-Akzent"],
    "pt": ["verde-azulado", "laranja", "vermelho", "verde", "azul", "magenta"],
    "nb": ["blågrønn", "oransje", "rød", "grønn", "blå", "magenta"],
    "sv": ["blågrön", "orange", "röd", "grön", "blå", "magenta"],
    "pl": ["morskim", "pomarańczowym", "czerwonym", "zielonym", "niebieskim akcentem", "akcentem w kolorze magenta"],
    "sl": ["modrozelenim", "oranžnim", "rdečim", "zelenim", "modrim", "škrlatnim"],
    "cs": ["modrozeleným", "oranžovým", "s červeným", "se zeleným", "modrým", "purpurovým"],
    "hu": ["kékeszöld", "narancssárga", "piros", "zöld", "kék", "bíbor"],
    "ja": ["ティール", "オレンジ", "赤", "緑", "青", "マゼンタ"],
    "tr": ["camgöbeği", "turuncu", "kırmızı", "yeşil", "mavi", "macenta"],
    "zh": ["藍綠色", "橙色", "紅色", "綠色", "藍色", "洋紅色"],
    "zh-cn": ["蓝绿色", "橙色", "红色", "绿色", "蓝色", "品红色"],
    "ko": ["청록색", "주황색", "빨간색", "녹색", "파란색", "자홍색"],
    "ru": ["бирюзовым", "оранжевым", "красным", "зелёным", "синим", "пурпурным"],
    "uk": ["бірюзовим", "помаранчевим", "з червоним", "із зеленим", "із синім", "з пурпуровим"],
    "kk": ["көкшіл-жасыл", "қызғылт сары", "қызыл", "жасыл", "көк", "қызғылт күлгін"],
    "vi": ["xanh mòng két", "cam", "đỏ", "xanh lá", "xanh dương", "đỏ tía"],
    "bn": ["টিল", "কমলা", "লাল", "সবুজ", "নীল", "ম্যাজেন্টা"],
    "hi": ["टील", "नारंगी", "लाल", "हरे", "नीले", "मैजेंटा"],
    "id": ["teal", "oranye", "merah", "hijau", "biru", "magenta"],
    "ar": ["أزرق مخضر", "برتقالي", "أحمر", "أخضر", "أزرق", "أرجواني فاتح"],
    "he": ["בטורקיז", "בכתום", "באדום", "בירוק", "כחולה", "במגנטה"],
    "fa": ["سبزآبی", "نارنجی", "قرمز", "سبز", "آبی", "سرخابی"],
    "ur": ["فیروزی", "نارنجی", "سرخ", "سبز", "نیلے", "میجنٹا"]
  };
  Object.keys(accents).forEach(function (locale) {
    var words = I18N[locale], row = accents[locale];
    if (!words) return;
    function change(key, from, to) { if (words[key]) words[key] = words[key].replace(from, to); }
    function theme(key, from, to) { change(key, words['theme_' + from], words['theme_' + to]); }
    theme('shot_tabs', 'dark', 'light');
    change('shot_tabs', row[0], row[1]);
    change('shot_syntax', row[2], row[3]);
    change('shot_settings', row[4], row[5]);
    theme('shot_tools', 'malaise', 'mourning');
    theme('shot_notecard', 'blood', 'greed');
    theme('shot_groups', 'ectoplasm', 'blood');
    // This one had an accent, Malaise has none: the words before the colon are the theme alone.
    change('shot_cards', /^.*?(?=\s*[:：])/, (locale === 'sv' ? 'Temat ' : '') + words.theme_malaise + (locale === 'ko' ? ' 테마' : ''));
  });
}());
