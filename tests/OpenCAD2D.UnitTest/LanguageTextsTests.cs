using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using OpenCAD2D.TextGuard;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of the app by key (app-languages.md): the engine gets English, which remembers where it came from, and the
    /// screen asks for it in its language; whatever does not fit is English.
    /// </summary>
    // Two of its tests measure what the process holds, which every test running beside them adds to: it runs by itself, in
    // the collection of the guard.
    [Collection(LanguageGuardCollection.Name)]
    public sealed class LanguageTextsTests
    {
        public LanguageTextsTests() => LanguageTables.Add();

        private static CadLanguage Language(string tag) => CadLanguage.Find(tag);

        [Fact]
        public void TheTenLanguagesStandInThePlansOrderUnderTheirOwnNames()
        {
            Assert.Equal(
                new[] { "en", "zh-CN", "es", "pt-BR", "fr", "de", "ja", "ko", "ru", "vi" },
                CadLanguage.All.Select(l => l.Tag)
            );
            Assert.Equal(
                new[]
                {
                    "English",
                    "简体中文",
                    "Español",
                    "Português (Brasil)",
                    "Français",
                    "Deutsch",
                    "日本語",
                    "한국어",
                    "Русский",
                    "Tiếng Việt",
                },
                CadLanguage.All.Select(l => l.Name)
            );
            Assert.Same(CadLanguage.All[0], CadLanguage.English);
            Assert.Same(CadLanguage.All[1], Language("ZH-cn"));
            Assert.Null(Language("it"));
            Assert.Null(Language(null));
        }

        [Theory]
        [InlineData("en-US", "en")]
        [InlineData("en-GB", "en")]
        [InlineData("zh-CN", "zh-CN")]
        [InlineData("zh-SG", "zh-CN")]
        [InlineData("zh-Hans", "zh-CN")]
        [InlineData("zh-Hans-HK", "zh-CN")]
        [InlineData("zh-TW", "en")]
        [InlineData("zh-HK", "en")]
        [InlineData("zh-MO", "en")]
        [InlineData("zh-Hant", "en")]
        [InlineData("es-ES", "es")]
        [InlineData("es-MX", "es")]
        [InlineData("pt-BR", "pt-BR")]
        [InlineData("pt-PT", "pt-BR")]
        [InlineData("fr-CA", "fr")]
        [InlineData("de-AT", "de")]
        [InlineData("ja-JP", "ja")]
        [InlineData("ko-KR", "ko")]
        [InlineData("ru-RU", "ru")]
        [InlineData("vi-VN", "vi")]
        [InlineData("it-IT", "en")]
        [InlineData("pl-PL", "en")]
        [InlineData("", "en")]
        public void TheLanguageOfWindowsGivesOneOfTheTenElseEnglish(string windows, string tag)
        {
            Assert.Equal(tag, CadLanguage.ForWindows(CultureInfo.GetCultureInfo(windows)).Tag);
        }

        // The samples are CLDR's cardinal rules for whole numbers, as ICU gives them (Intl.PluralRules of Node).
        [Theory]
        [InlineData("en", "one:1|other:0,2,11,21,101,1000000")]
        [InlineData("de", "one:1|other:0,2,11,21,101,1000000")]
        [InlineData("es", "one:1|many:1000000,2000000|other:0,2,11,21,100,1000001,100000")]
        [InlineData("fr", "one:0,1|many:1000000,3000000|other:2,11,21,100,1000001,1500000")]
        [InlineData("pt-BR", "one:0,1|many:1000000,3000000|other:2,11,21,100,1000001")]
        [InlineData("zh-CN", "other:0,1,2,5,21,1000000")]
        [InlineData("ja", "other:0,1,2,5,21,1000000")]
        [InlineData("ko", "other:0,1,2,5,21,1000000")]
        [InlineData("vi", "other:0,1,2,5,21,1000000")]
        [InlineData(
            "ru",
            "one:1,21,31,101,1001|few:2,3,4,22,23,24,102|many:0,5,6,10,11,12,13,14,15,20,25,100,111,112,1000000"
        )]
        public void EachLanguageChoosesThePluralFormAsCldrDoes(string tag, string samples)
        {
            foreach (string group in samples.Split('|'))
            {
                string[] parts = group.Split(':');

                foreach (string number in parts[1].Split(','))
                {
                    long count = long.Parse(number, CultureInfo.InvariantCulture);
                    Assert.Equal(number + " " + parts[0], number + " " + Language(tag).PluralForm(count));
                }
            }
        }

        [Fact]
        public void TheEngineGetsEnglishAndTheScreenTheLanguageAskedFor()
        {
            string text = CadTexts.Get("test.plain");

            Assert.Equal("Layer", text);
            Assert.True(CadTexts.HasSource(text));
            Assert.Equal("Lớp", CadTexts.In(text, Language("vi")));
            Assert.Same(text, CadTexts.In(text, CadLanguage.English));
        }

        [Fact]
        public void TwoKeysOfOneEnglishTextAreNotMixedUp()
        {
            string a = CadTexts.Get("test.same.a");
            string b = CadTexts.Get("test.same.b");

            Assert.Equal("Open", a);
            Assert.Equal("Open", b);
            Assert.NotSame(a, b);
            Assert.Equal("Mở", CadTexts.In(a, Language("vi")));
            Assert.Equal("Đang mở", CadTexts.In(b, Language("vi")));
        }

        [Fact]
        public void ALiteralOrInternedTextNeverGetsASource()
        {
            CadTexts.Get("test.same.a");
            string literal = "Open";

            Assert.False(CadTexts.HasSource(literal));
            Assert.False(CadTexts.HasSource(string.Intern(new string("Open".ToCharArray()))));
            Assert.Same(literal, CadTexts.In(literal, Language("vi")));
            Assert.Null(CadTexts.In(null, Language("vi")));
            Assert.False(CadTexts.HasSource(null));
        }

        [Fact]
        public void ArgumentsThatAreTextsWithASourceAreTranslatedInsideTheSentence()
        {
            string nested = CadTexts.Format("test.in", CadTexts.Get("test.plain"), "plan.dxf");
            string twice = CadTexts.Format("test.in", nested, 12.5);

            Assert.Equal("Layer in plan.dxf", nested);
            Assert.Equal("plan.dxf chứa Lớp", CadTexts.In(nested, Language("vi")));
            Assert.Equal("Layer in plan.dxf in 12.5", twice);
            Assert.Equal("12.5 chứa plan.dxf chứa Lớp", CadTexts.In(twice, Language("vi")));
        }

        [Fact]
        public void NumbersKeepTheDotWhateverTheCultureOfTheThread()
        {
            CultureInfo was = CultureInfo.CurrentCulture;

            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                string text = CadTexts.Format("test.number", 2.5);

                Assert.Equal("Length = 2.50", text);
                Assert.Equal("Dài = 2.50", CadTexts.In(text, Language("vi")));
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
            }
        }

        [Fact]
        public void AnArgumentThatChangesLaterLeavesTheSentenceAsItWas()
        {
            var name = new System.Text.StringBuilder("A");
            string text = CadTexts.Format("test.in", name, "B");
            name.Append("changed");

            Assert.Equal("B chứa A", CadTexts.In(text, Language("vi")));
        }

        [Fact]
        public void ACountChoosesTheFormOfEachLanguage()
        {
            string one = CadTexts.Plural("test.object", 1);
            string two = CadTexts.Plural("test.object", 2);
            string five = CadTexts.Plural("test.object", 5);
            string twentyOne = CadTexts.Plural("test.object", 21);

            Assert.Equal("1 object", one);
            Assert.Equal("2 objects", two);
            Assert.Equal("1 đối tượng", CadTexts.In(one, Language("vi")));
            Assert.Equal("1 объект", CadTexts.In(one, Language("ru")));
            Assert.Equal("2 объекта", CadTexts.In(two, Language("ru")));
            Assert.Equal("5 объектов", CadTexts.In(five, Language("ru")));
            Assert.Equal("21 объект", CadTexts.In(twentyOne, Language("ru")));
            Assert.Equal("One object found on 0", CadTexts.Plural("test.found", 1, "0"));
            Assert.Equal("Thấy 1 đối tượng trên 0", CadTexts.In(CadTexts.Plural("test.found", 1, "0"), Language("vi")));
        }

        [Fact]
        public void KeywordsAndDefaultsArePlacedWhereTheSentenceSays()
        {
            string next = CadTexts.Prompt("test.next", "[Close/Undo]", null);
            string zoom = CadTexts.Prompt("test.zoom", "[All/Extents]", "<real time>");

            Assert.Equal("Specify next point or [Close/Undo]", next);
            Assert.Equal("Chỉ điểm tiếp theo hoặc [Close/Undo]", CadTexts.In(next, Language("vi")));
            Assert.Equal("Enter a scale factor or [All/Extents] <real time>", zoom);
            Assert.Equal("Nhập hệ số tỉ lệ hoặc [All/Extents] <real time>", CadTexts.In(zoom, Language("vi")));
        }

        [Fact]
        public void APromptAndItsAnswerPutTogetherKeepTheSourceOfThePrompt()
        {
            string line = CadTexts.Join(CadTexts.Get("test.first"), " ", "5,5");

            Assert.Equal("Specify first point 5,5", line);
            Assert.Equal("Chỉ điểm đầu 5,5", CadTexts.In(line, Language("vi")));
            Assert.Equal(
                "Chỉ điểm đầu 5,5 Lớp",
                CadTexts.In(CadTexts.Join(line, " ", CadTexts.Get("test.plain")), Language("vi"))
            );

            string plain = CadTexts.Join("Command:", " ", "LINE");
            Assert.Equal("Command: LINE", plain);
            Assert.False(CadTexts.HasSource(plain));

            string first = CadTexts.Get("test.first");
            Assert.Same(first, CadTexts.Join(string.Empty, first));
            string literal = "Command:";
            Assert.Same(literal, CadTexts.Join(literal, null));
            Assert.False(CadTexts.HasSource(literal));
        }

        [Theory]
        [InlineData("test.plain")] // The translation is empty.
        [InlineData("test.same.a")] // A brace is left open.
        public void ATextThatDoesNotFitIsShownInEnglish(string key)
        {
            string english = CadTexts.Get(key);

            Assert.Equal(english, CadTexts.In(english, Language("de")));
        }

        [Fact]
        public void PlaceholdersThatDoNotFitGiveEnglish()
        {
            string fewer = CadTexts.Format("test.in", "a", "b"); // {1} is left out.
            string more = CadTexts.Format("test.number", 1.0); // {3} is not given.
            string keywords = CadTexts.Prompt("test.next", "[Undo]", null); // {options} is left out.
            string one = CadTexts.Plural("test.object", 1); // The form one may leave the count out.
            string five = CadTexts.Plural("test.object", 5); // The form other may too: it is the count alone that may go.

            Assert.Equal(fewer, CadTexts.In(fewer, Language("de")));
            Assert.Equal(more, CadTexts.In(more, Language("de")));
            Assert.Equal(keywords, CadTexts.In(keywords, Language("de")));
            Assert.Equal("Ein Objekt", CadTexts.In(one, Language("de")));
            Assert.Equal("Objekte", CadTexts.In(five, Language("de")));
        }

        [Fact]
        public void ALanguageWithNoFileOrNoKeyShowsEnglish()
        {
            string plain = CadTexts.Get("test.plain");
            string count = CadTexts.Plural("test.object", 1);

            Assert.Equal("Layer", CadTexts.In(plain, Language("ko")));
            Assert.Equal("1 object", CadTexts.In(count, Language("ko")));
        }

        [Fact]
        public void AKeyEnglishLacksShowsNeitherTheKeyNorAnEmptyText()
        {
            Assert.Equal("First point", CadTexts.Get("test.nowhere.first-point"));
            Assert.Equal("Nowhere", CadTexts.Format("test.nowhere", 1));
            Assert.Equal("Nowhere", CadTexts.Plural("test.nowhere", 2));
        }

        [Fact]
        public void AFileThatCannotBeReadGivesNothingAndNeverThrows()
        {
            var english = new Dictionary<string, string> { ["a"] = "A" };

            foreach (string broken in new[] { "", "{", "[1]", "not json", "{\"a\":1}", "{\"a\":\"\"}", "null" })
            {
                Assert.Empty(CadTexts.ReadTable(LanguageTables.Bytes(broken), english));
            }

            Assert.Empty(CadTexts.ReadTable(null, english));
            Assert.Equal("B", CadTexts.ReadTable(LanguageTables.Bytes("\uFEFF{\"a\":\"B\"}"), english)["a"]);

            // A key English lacks is left out; the plural forms of a key English has are not.
            var forms = new Dictionary<string, string> { ["n.one"] = "{0} n", ["n.other"] = "{0} ns" };
            Assert.Equal(
                new[] { "n.few", "n.many" },
                CadTexts
                    .ReadTable(
                        LanguageTables.Bytes("{\"n.few\":\"{0}\",\"n.many\":\"{0}\",\"b\":\"B\",\"m.few\":\"x\"}"),
                        forms
                    )
                    .Keys.OrderBy(k => k, StringComparer.Ordinal)
            );
        }

        [Fact]
        public async Task TextsAreMadeAndShownFromManyThreadsAtOnce()
        {
            CadLanguage vi = Language("vi");
            Task[] tasks = Enumerable
                .Range(0, 8)
                .Select(t =>
                    Task.Run(() =>
                    {
                        for (int i = 0; i < 5000; i++)
                        {
                            string line = CadTexts.Join(CadTexts.Format("test.in", i, t), " ", "x");
                            Assert.Equal(t + " chứa " + i + " x", CadTexts.In(line, vi));
                            Assert.Same(CadTexts.Get("test.plain"), CadTexts.Get("test.plain"));
                        }
                    })
                )
                .ToArray();

            await Task.WhenAll(tasks);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference FormatAndDrop(int count)
        {
            string last = null;

            for (int i = 0; i < count; i++)
            {
                last = CadTexts.Format("test.in", i, "x");
            }

            return new WeakReference(last);
        }

        [Fact]
        public void AMillionFormattedLinesLeaveNoMemoryBehind()
        {
            FormatAndDrop(1000);
            long before = Settled();
            WeakReference last = FormatAndDrop(1_000_000);
            long after = Settled();

            Assert.False(last.IsAlive);

            // Other tests run beside this one; a line kept costs more than 100 bytes, a million 100 MB.
            Assert.InRange(after - before, long.MinValue, 40_000_000);
        }

        [Theory]
        [InlineData("test.code", "Type {0} or { to start", "Gõ {0} hoặc { để bắt đầu")]
        [InlineData("test.brace", "Type {{ to start", "Gõ {{ để bắt đầu")]
        public void ATextGotAsItIsKeepsItsBracesInEveryLanguage(string key, string english, string vietnamese)
        {
            string text = CadTexts.Get(key);

            Assert.Equal(english, text);
            Assert.Equal(vietnamese, CadTexts.In(text, Language("vi")));
        }

        [Fact]
        public void ALineJoinedOnToManyTimesHoldsNoEarlierCopyOfItself()
        {
            const int Times = 15_000;
            long before = Settled();
            string line = CadTexts.Get("test.first");

            for (int i = 0; i < Times; i++)
            {
                line = CadTexts.Join(line, ".");
            }

            // The line is 30 KB; its earlier copies together are 225 MB.
            Assert.InRange(Settled() - before, long.MinValue, 60_000_000);

            string shown = null;
            var small = new System.Threading.Thread(() => shown = CadTexts.In(line, Language("vi")), 256 * 1024);
            small.Start();
            small.Join();
            Assert.Equal("Chỉ điểm đầu" + new string('.', Times), shown);
        }

        private static long Settled()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            return GC.GetTotalMemory(true);
        }

        [Fact]
        public void EveryFileOfTheAppIsFlatSortedJsonInUtf8WithLfAndNoByteOrderMark()
        {
            var assembly = typeof(CadTexts).Assembly;
            string[] names = assembly
                .GetManifestResourceNames()
                .Where(n => n.StartsWith("OpenCAD2D.Languages.", StringComparison.Ordinal))
                .ToArray();

            Assert.Contains("OpenCAD2D.Languages.en.json", names);

            foreach (string name in names)
            {
                var bytes = new MemoryStream();

                using (Stream stream = assembly.GetManifestResourceStream(name))
                {
                    stream.CopyTo(bytes);
                }

                string tag = name.Substring("OpenCAD2D.Languages.".Length).Replace(".json", string.Empty);
                Assert.NotNull(Language(tag));

                byte[] file = bytes.ToArray();
                Assert.False(file.Length > 2 && file[0] == 0xEF, name + " has a byte order mark");
                Assert.DoesNotContain((byte)'\r', file);

                // One key and its text a line, as the tool that writes them lays them out.
                string text = System.Text.Encoding.UTF8.GetString(file);
                string[] lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                Assert.True(text == "{}\n" || (lines[0] == "{" && lines[lines.Length - 1] == "}"), name);
                var keys = new List<string>();

                for (int i = 1; i < lines.Length - 1; i++)
                {
                    Match line = Regex.Match(lines[i], "^  \"([a-z0-9]+(?:[.-][a-z0-9]+)*)\": \".+\"(,?)$");
                    Assert.True(
                        line.Success && (line.Groups[2].Value == ",") == (i < lines.Length - 2),
                        name + " " + lines[i]
                    );
                    keys.Add(line.Groups[1].Value);
                }

                Assert.Equal(keys.Distinct().OrderBy(k => k, StringComparer.Ordinal), keys);
                Assert.Equal(keys.Count, CadTexts.ReadTable(file, null).Count);
            }
        }

        [Fact]
        public void EveryKeyTheCodeAsksForIsInTheEnglishFile()
        {
            string root = AppContext.BaseDirectory;

            while (!File.Exists(Path.Combine(root, "OpenCAD2D.slnx")))
            {
                root = Path.GetDirectoryName(root);
            }

            Dictionary<string, string> english = CadTexts.ReadTable(
                File.ReadAllBytes(Path.Combine(root, "src", "OpenCAD2D.Core", "Languages", "en.json")),
                null
            );
            var asked = new Regex(
                "CadTexts\\s*\\.\\s*(Get|Format|Plural|Prompt)\\(\\s*\"([^\"]+)\"|(?:\\{local:(?:T|En)\\s+(?:Key=)?|\\bFormatKey=)([^},\\s]+)"
            );
            var missing = new List<string>();

            foreach (
                string path in Directory.EnumerateFiles(Path.Combine(root, "src"), "*", SearchOption.AllDirectories)
            )
            {
                if (
                    !(
                        path.EndsWith(".cs", StringComparison.Ordinal)
                        || path.EndsWith(".xaml", StringComparison.Ordinal)
                    ) || path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                )
                {
                    continue;
                }

                foreach (Match match in asked.Matches(File.ReadAllText(path)))
                {
                    string key = match.Groups[2].Value + match.Groups[3].Value;

                    if (match.Groups[1].Value == "Plural")
                    {
                        key += ".other";
                    }

                    if (!english.ContainsKey(key))
                    {
                        missing.Add(key + " in " + Path.GetFileName(path));
                    }
                }
            }

            Assert.Empty(missing);
        }

        [Fact]
        public void TheAppsOwnFilesReadLineByLineAsTheParserReadsThem()
        {
            foreach (string tag in new[] { "en", "vi" })
            {
                byte[] file = File.ReadAllBytes(
                    Path.Combine(CadSource.Root(), "src", "OpenCAD2D.Core", "Languages", tag + ".json")
                );
                Dictionary<string, string> lines = CadTexts.ReadLines(Encoding.UTF8.GetString(file));

                Assert.NotNull(lines);
                Assert.Equal(
                    CadTexts.ReadTable(file, null).OrderBy(p => p.Key, StringComparer.Ordinal),
                    lines.OrderBy(p => p.Key, StringComparer.Ordinal)
                );
            }

            Assert.Equal("a \"b\"\n", CadTexts.ReadLines("{\n  \"k\": \"a \\\"b\\\"\\n\"\n}\n")["k"]);

            foreach (
                string other in new[]
                {
                    "{\"k\": \"v\"}",
                    "{\n  \"k\": \"v\",\n}\n",
                    "{\n  \"k\": \"v\"\n  \"l\": \"w\"\n}\n",
                    "{\n  \"k\": \"a\"b\"\n}\n",
                    "{\n  \"k\": 1\n}\n",
                    "{\r\n  \"k\": \"v\"\r\n}\r\n",
                }
            )
            {
                Assert.Null(CadTexts.ReadLines(other));
            }
        }
    }
}
