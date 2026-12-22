#if NET   // Windows has its own spell checker
using System.Text;
using KillerNotes.Spelling;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// The reader for Hunspell dictionaries, with small ones written here by the rules of Hunspell's own manual.
    /// </summary>
    public sealed class SpellingTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("kn-spelling").FullName;

        public void Dispose() => Directory.Delete(_folder, true);

        private SpellingDictionary Dictionary(string rules, string words, Encoding? encoding = null)
        {
            string path = Path.Combine(_folder, "test");
            string[] lines = words.Split(' ');
            File.WriteAllText(path + ".aff", rules.Replace("\r", ""), encoding ?? new UTF8Encoding(false));
            File.WriteAllText(path + ".dic", lines.Length + "\n" + string.Join('\n', lines) + "\n", encoding ?? new UTF8Encoding(false));
            return SpellingDictionary.Load(path + ".aff", path + ".dic");
        }

        private static void Right(SpellingDictionary dictionary, string words)
        {
            foreach (string word in words.Split(' ')) Assert.True(dictionary.IsRight(word), word);
        }

        private static void Wrong(SpellingDictionary dictionary, string words)
        {
            foreach (string word in words.Split(' ')) Assert.False(dictionary.IsRight(word), word);
        }

        // ---- Words and their endings ----

        [Fact]
        public void AWordInTheListIsRightAndAnotherIsNot()
        {
            var dictionary = Dictionary("SET UTF-8\n", "hello café");
            Right(dictionary, "hello café cafe\u0301");   // the accent typed apart too
            Wrong(dictionary, "helo cafe hell hellos");
        }

        [Fact]
        public void CapitalsFollowTheWordInTheList()
        {
            var dictionary = Dictionary("SET UTF-8\nKEEPCASE K\n", "hello London kg/K McDonald");
            Right(dictionary, "hello Hello HELLO London LONDON kg McDonald");
            Wrong(dictionary, "hEllo london Kg KG mcdonald Mcdonald");
        }

        [Fact]
        public void EndingsAndBeginningsGoOnTheWordsThatTakeThem()
        {
            var dictionary = Dictionary("""
                SET UTF-8
                PFX A Y 1
                PFX A 0 re .
                SFX B Y 2
                SFX B 0 ed [^y]
                SFX B y ied y
                SFX N N 1
                SFX N 0 ing .
                """, "work/AB try/B play/A rest/AN");
            Right(dictionary, "work rework worked reworked try tried replay rest resting rerest");
            Wrong(dictionary, "tryed retry played working worksed reresting");   // N does not go with a beginning
        }

        [Fact]
        public void AnEndingCanTakeAnother()
        {
            var dictionary = Dictionary("""
                SET UTF-8
                SFX Y Y 1
                SFX Y 0 s .
                SFX X Y 1
                SFX X 0 able/Y .
                """, "drink/X");
            Right(dictionary, "drink drinkable drinkables");
            Wrong(dictionary, "drinks drinkablesable");
        }

        [Theory]
        [InlineData("FLAG long", "Aa", "Bb", "work/AaBb")]
        [InlineData("FLAG num", "101", "65000", "work/101,65000")]
        [InlineData("FLAG UTF-8", "Ω", "я", "work/Ωя")]
        [InlineData("AF 2\nAF AB\nAF B", "A", "B", "work/1")]
        public void FlagsComeInFourForms(string form, string prefix, string suffix, string word)
        {
            var dictionary = Dictionary($"SET UTF-8\n{form}\nPFX {prefix} Y 1\nPFX {prefix} 0 re .\nSFX {suffix} Y 1\nSFX {suffix} 0 ed .\n", word);
            Right(dictionary, "work rework worked reworked");
            Wrong(dictionary, "wok rework1");
        }

        [Fact]
        public void AStemThatIsNoWordNeedsAnEndingAndAForbiddenWordIsWrong()
        {
            var dictionary = Dictionary("""
                SET UTF-8
                NEEDAFFIX X
                FORBIDDENWORD F
                SFX S Y 1
                SFX S 0 s .
                """, "pant/XS foot/S foots/F");
            Right(dictionary, "pants foot");
            Wrong(dictionary, "pant foots");
        }

        [Fact]
        public void ACircumfixGoesOnBothEndsOrNeither()
        {
            var dictionary = Dictionary("""
                SET UTF-8
                CIRCUMFIX X
                PFX A Y 1
                PFX A 0 leg/X .
                SFX C Y 1
                SFX C 0 obb/AX .
                SFX B Y 1
                SFX B 0 bb .
                """, "nagy/C");
            Right(dictionary, "nagy legnagyobb");
            Wrong(dictionary, "nagyobb legnagy");
        }

        [Fact]
        public void AnOlderDictionaryHasItsOwnEncoding()
        {
            var cyrillic = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;
            var dictionary = Dictionary("SET microsoft-cp1251\nSFX Ж Y 1\nSFX Ж 0 и .\n", "кот кит/Ж", cyrillic);
            Right(dictionary, "кот кит Кит КОТ кити");
            Wrong(dictionary, "коти кат");
        }

        [Fact]
        public void LettersTheDictionaryWritesAnotherWayAreChangedFirst()
        {
            var dictionary = Dictionary("SET UTF-8\nIGNORE \u064E\u0650\nICONV 1\nICONV ’ '\n", "don't كتاب");
            Right(dictionary, "don't don’t كِتاب");
            Wrong(dictionary, "dont");
        }

        // ---- Words made of words ----

        [Fact]
        public void WordsThatMayBeJoinedAreRightTogether()
        {
            var dictionary = Dictionary("""
                SET UTF-8
                COMPOUNDBEGIN b
                COMPOUNDEND e
                ONLYINCOMPOUND o
                COMPOUNDMIN 3
                SFX S Y 1
                SFX S 0 n .
                """, "haus/be tür/eS arbeits/bo platz/e");
            Right(dictionary, "haustür haustürn Haustür arbeitsplatz haushaus");
            Wrong(dictionary, "türhaus arbeits platzhaus haustürplatz hausn");
        }

        [Fact]
        public void JoiningCanHaveItsLimits()
        {
            var dictionary = Dictionary("""
                SET UTF-8
                COMPOUNDFLAG c
                COMPOUNDWORDMAX 2
                CHECKCOMPOUNDDUP
                CHECKCOMPOUNDTRIPLE
                CHECKCOMPOUNDCASE
                """, "ball/c lampe/c tor/c Uhr/c");
            Right(dictionary, "balltor torball lampetor");
            Wrong(dictionary, "torballlampe balltorlampe torUhr balllampe torTor tortor");
        }

        [Fact]
        public void ATripledLetterMayBeWrittenTwice()
        {
            var dictionary = Dictionary("SET UTF-8\nCOMPOUNDFLAG c\nCHECKCOMPOUNDTRIPLE\nSIMPLIFIEDTRIPLE\n", "glass/c sko/c");
            Right(dictionary, "glassko");
            Wrong(dictionary, "glasssko");
        }

        [Fact]
        public void ARuleCanSayWhichWordsJoinInWhichOrder()
        {
            var dictionary = Dictionary("SET UTF-8\nCOMPOUNDMIN 1\nCOMPOUNDRULE 1\nCOMPOUNDRULE ab*c?\n", "foo/a bar/b baz/c");
            Right(dictionary, "foobar foobarbar foobarbaz foobaz");
            Wrong(dictionary, "barfoo bazfoo foobazbar barbaz");
        }

        [Fact]
        public void AWordJoinedWithAHyphenIsRightWhenItsPartsAre()
        {
            var dictionary = Dictionary("SET UTF-8\n", "well known e-mail");
            Right(dictionary, "well-known e-mail");
            Wrong(dictionary, "well-knwon e-known");
        }

        [Fact]
        public async Task AWordOfManyWrongPartsIsReadQuickly()
        {
            var dictionary = Dictionary("SET UTF-8\n", "well known");
            string word = string.Join('-', Enumerable.Repeat("qx", 33));
            Assert.False(await Task.Run(() => dictionary.IsRight(word)).WaitAsync(TimeSpan.FromSeconds(5)));
            Right(dictionary, "well-well-known-well");   // a part met again is still right
        }

        // ---- The words of a line ----

        private static string Marked(string text, params SpellingDictionary[] dictionaries) =>
            string.Join(" ", new SpellingChecker(dictionaries).Misspelled(text).Select(m => text.Substring(m.Start, m.Length)));

        // What Windows' own checker does with each of these.
        [Theory]
        [InlineData("teh cat", "teh")]
        [InlineData("(teh) \"teh\" teh. teh-", "teh teh teh teh")]
        [InlineData("TEH XQZT", "")]
        [InlineData("teh2 h3llo 12th", "")]
        [InlineData("http://exampel.com www.exampel.com me@exampel.com C:\\Usres\\foo", "")]
        [InlineData("well-knwon cat", "knwon")]
        [InlineData("cat's 'cat' cat\u2019s", "")]
        [InlineData("#hastag cat", "")]
        [InlineData("i x cat", "")]
        [InlineData("teh\uFFFCcat\tteh", "teh teh")]   // a picture between them
        [InlineData("", "")]
        public void OnlyWordsAreMarked(string text, string marked) =>
            Assert.Equal(marked, Marked(text, Dictionary("SET UTF-8\n", "the cat well known cat's cat\u2019s")));

        [Fact]
        public void AWordIsRightInAnyOfTheLanguagesAndOneInAnotherAlphabetIsLeftAlone()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "a"));
            var english = Dictionary("SET UTF-8\n", "house teh");
            var german = Dictionary("SET UTF-8\n", "Haus der straße");
            Assert.Equal("huose", Marked("house Haus huose дом 東京", english, german));
            Assert.Equal("", Marked("huose"));   // no dictionary, no marks
        }

        // ---- Where dictionaries are ----

        private void Install(params string[] files)
        {
            foreach (string file in files)
            {
                string path = Path.Combine(_folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".aff", "SET UTF-8\n");
                File.WriteAllText(path + ".dic", "1\nword\n");
            }
        }

        private string Found(params string[] languages) => string.Join(" ",
            SpellingFolders.Find([Path.Combine(_folder, "one"), Path.Combine(_folder, "two")], languages).Select(f => Path.GetRelativePath(_folder, f).Replace('\\', '/')));

        [Fact]
        public void TheDictionaryOfTheCountryIsTakenBeforeAnotherOfTheLanguage()
        {
            Install("one/en_US", "one/en_GB", "two/de_DE_frami", "two/de_AT", "two/dict-fr/fr", "one/hyph_fr_FR", "two/nb_NO");
            Assert.Equal("one/en_GB", Found("en-GB"));
            Assert.Equal("one/en_US", Found("en-AU"));
            Assert.Equal("two/de_DE_frami", Found("de"));
            Assert.Equal("two/de_AT", Found("de-AT"));
            Assert.Equal("two/dict-fr/fr", Found("fr-FR"));
            Assert.Equal("two/nb_NO", Found("no"));
            Assert.Equal("", Found("sl-SI"));
            Assert.Equal("one/en_US two/de_DE_frami", Found("en-US", "de-DE", "en-US"));
        }

        [Theory]
        [InlineData("de_AT.UTF-8", null, null, "de-AT")]
        [InlineData("C.UTF-8", null, null, "")]
        [InlineData("en_US.UTF-8", "sv_SE.UTF-8", null, "sv-SE")]
        [InlineData("en_US.UTF-8", null, "fr_CA:fr:en", "fr-CA fr en")]
        [InlineData("sr_RS@latin", null, null, "sr-RS")]
        [InlineData(null, null, null, "")]
        public void TheDesktopSaysItsLanguages(string? lang, string? all, string? list, string languages) =>
            Assert.Equal(languages, string.Join(" ", SpellingFolders.Languages(name => name switch { "LANG" => lang, "LC_ALL" => all, "LANGUAGE" => list, _ => null })));

        [Fact]
        public void ASharpSIsTwoCapitals()
        {
            var dictionary = Dictionary("SET UTF-8\nKEEPCASE k\nCHECKSHARPS\n", "straße");
            Right(dictionary, "straße Straße STRASSE");
            Wrong(dictionary, "strasse");
        }
    }
}
#endif
