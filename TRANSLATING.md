# Adding or Improving a KillerNotes Translation

The translatable strings live in `Strings/` - one XAML `ResourceDictionary` per language. The phone app's own strings are in `Screens/Strings/`, with the same file names and rules. A few texts that differ on Linux are in `Linux/words.py`.

## File format

Each language is a single XAML `ResourceDictionary` in the `Strings/` folder, named with the BCP 47 tag:

- `Strings/en-US.xaml` - English (US) - the base; every other file layers over it
- `Strings/ar.xaml` - Arabic (machine translation, review welcome)
- `Strings/bn.xaml` - Bengali
- `Strings/cs-CZ.xaml` - Czech
- `Strings/de-DE.xaml` - German
- `Strings/es.xaml` - Spanish
- `Strings/fa-IR.xaml` - Persian (machine translation, review welcome)
- `Strings/fr-FR.xaml` - French
- `Strings/he-IL.xaml` - Hebrew (machine translation, review welcome)
- `Strings/hi-IN.xaml` - Hindi (machine translation, review welcome)
- `Strings/hu-HU.xaml` - Hungarian
- `Strings/id-ID.xaml` - Indonesian (machine translation, review welcome)
- `Strings/it-IT.xaml` - Italian
- `Strings/ja-JP.xaml` - Japanese
- `Strings/kk-KZ.xaml` - Kazakh
- `Strings/ko-KR.xaml` - Korean
- `Strings/nb-NO.xaml` - Norwegian (Bokmål)
- `Strings/pl-PL.xaml` - Polish
- `Strings/pt-BR.xaml` - Portuguese (Brazil)
- `Strings/ru-RU.xaml` - Russian
- `Strings/sl-SI.xaml`: Slovenian
- `Strings/sv-SE.xaml` - Swedish
- `Strings/tr-TR.xaml` - Turkish
- `Strings/uk-UA.xaml` - Ukrainian
- `Strings/ur-PK.xaml` - Urdu (machine translation, review welcome)
- `Strings/vi-VN.xaml` - Vietnamese
- `Strings/zh-CN.xaml` - Simplified Chinese
- `Strings/zh-TW.xaml` - Traditional Chinese

## How to contribute

### Improving an existing translation

1. Open the file for your language and edit the text **between** the `<sys:String>` tags.
2. **Never change the `x:Key` values** - the app looks strings up by key at runtime.
3. Open a pull request.

### Adding a new language

1. Copy `Strings/en-US.xaml`, rename it to your BCP 47 tag, translate the values.
2. You don't have to translate every key - any key you leave out falls back to English, so a partial file is fine.
3. A new language also needs the maintainer to wire it in (the `Locale` enum + loader in `Services/LocaleManager.cs` and the language menu), so note that in your PR.

## Rules

- **Never change `x:Key` values.**
- **Keep product/feature names as-is:** Killculator, Sketch, Killer Tools.
- **Keep any `{0}` / `{1}` format placeholders** intact and in a sensible order for your language.
- **Keep XML entities** (`&amp;`, `&#xNNNN;`) as they are.
- **Use plain hyphens (`-`), never em or en dashes,** even where your language's typography would normally call for one. This is a house style rule applied across every app and every language, so it deliberately overrides local convention. If you think it is wrong for your language, say so in the pull request rather than working around it.
- The file must be valid XML - paste it into any XML validator to check.
- **Right-to-left languages need nothing extra.** A language Windows reads right to left, such as Arabic, Hebrew, Persian or Urdu, turns the whole interface around on its own. Translate "left" and "right" as the reader will see them in that layout, which is the mirror image of English: the sidebar's default side, for one, is on the right. Notes are not part of this; each line of a note reads in the direction of its own text.

## Notes

- Missing keys always fall back to `Strings/en-US.xaml`, so you never have to keep a file fully in sync.
- The Chinese and Bengali files are a machine-assisted first pass - native corrections are very welcome.

## Questions

Open a GitHub issue or comment on your pull request.
