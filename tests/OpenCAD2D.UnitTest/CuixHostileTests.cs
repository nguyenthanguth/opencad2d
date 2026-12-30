using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Plugins;
using OpenCAD2D.Tests;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Customization files that are hostile or damaged (M32): they end in words, quickly and without much memory, and nothing
    /// is written beside them.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class CuixHostileTimingTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m32h-" + Guid.NewGuid().ToString("N"));

        public CuixHostileTimingTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string At(string name) => Path.Combine(_folder, name);

        private static string Times(string text, int count)
        {
            var made = new StringBuilder(text.Length * count);

            for (int i = 0; i < count; i++)
            {
                made.Append(text);
            }

            return made.ToString();
        }

        private static CadCuix Within(string path, double seconds)
        {
            var watch = Stopwatch.StartNew();
            bool read = CadCuix.TryRead(path, out CadCuix cuix, out string refused);
            watch.Stop();
            Assert.True(read || !string.IsNullOrEmpty(refused));
            Assert.True(watch.Elapsed.TotalSeconds < seconds, watch.Elapsed.TotalSeconds + " s");
            return cuix;
        }

        [Fact]
        public void APanelFullOfJunk_ReferencedTwentyThousandTimes_IsReadQuickly()
        {
            var file = new CuixFiles("JUNK")
                .Macro("ID_A", "A", "^C^CLINE")
                .Panel("p", "Junk", Times("<x/>", 100000), CuixFiles.Row(CuixFiles.Button("ID_A")))
                .Tab("T", "Tab", Enumerable.Repeat("p", 20000).ToArray());

            CadCuix cuix = Within(file.Write(At("junk.cuix")), 2);

            Assert.NotNull(cuix);
            Assert.NotEmpty(cuix.Faults);
        }

        [Fact]
        public void AMenuFullOfJunk_ReferencedTwentyThousandTimes_IsReadQuickly()
        {
            var file = new CuixFiles("JUNK")
                .Macro("ID_A", "A", "^C^CLINE")
                .Menu("PM_Junk", "Junk", null, Times("<x/>", 100000), CuixFiles.Item("A", "ID_A"))
                .Menu("PM_Top", "Top", null, Times(CuixFiles.Submenu("PM_Junk"), 20000));

            CadCuix cuix = Within(file.Write(At("junk.cuix")), 2);

            Assert.NotNull(cuix);
            Assert.Single(cuix.Menus);
        }

        [Fact]
        public void ADeeplyNestedPart_IsLeftOutInWords_AndTheProgramStays()
        {
            // 20,000 elements one inside the other, 140 KB, ended the program with a stack overflow.
            string deep = Times("<a>", 100000) + Times("</a>", 100000);
            var file = new CuixFiles("DEEP")
                .Macro("ID_A", "A", "^C^CLINE")
                .Panel("p", "P", CuixFiles.Row(CuixFiles.Button("ID_A")))
                .Tab("T", "Tab", "p")
                .Menu("PM", "M", null, "<PopMenuItem UID=\"I\"><NameRef>" + deep + "</NameRef></PopMenuItem>");

            CadCuix cuix = Within(file.Write(At("deep.cuix")), 2);

            Assert.Single(cuix.Tabs);
            Assert.Empty(cuix.Menus);
            Assert.Contains(cuix.Faults, f => f.StartsWith("PopMenuRoot.cui cannot be read", StringComparison.Ordinal));

            var group = new CuixFiles("DEEP").Part("MenuGroup.cui", "<MenuGroup Name=\"D\">" + deep + "</MenuGroup>");
            Assert.False(CadCuix.TryRead(group.Write(At("group.cuix")), out _, out string refused));
            Assert.Contains("nested too deep", refused);
        }

        [Fact]
        public void APartOfMoreThanAMillionElements_IsLeftOut()
        {
            var many = new CuixFiles("MANY").Part(
                "ToolbarRoot.cui",
                "<ToolbarRoot>" + Times("<Toolbar/>", 1000001) + "</ToolbarRoot>"
            );

            CadCuix cuix = Within(many.Write(At("many.cuix")), 5);

            Assert.Contains(cuix.Faults, f => f.Contains("more than a million elements"));
        }

        [Fact]
        public void APanelNamedByTwoTabs_IsReadOnce_AndEachTabHasButtonsOfItsOwn()
        {
            var file = new CuixFiles("TWO")
                .Macro("ID_A", "A", "^C^CLINE")
                .Panel(
                    "p",
                    "P",
                    CuixFiles.Row(
                        CuixFiles.Button("ID_A"),
                        CuixFiles.Split("S", "SplitFollow", CuixFiles.Button("ID_A"))
                    ),
                    CuixFiles.Row(CuixFiles.SubPanel(CuixFiles.Row(CuixFiles.Button("ID_A"))))
                )
                .Tab("T1", "One", "p")
                .Tab("T2", "Two", "p");

            CadCuix cuix = Within(file.Write(At("two.cuix")), 2);

            CadCuixPanel first = cuix.Tabs[0].Panels.Single();
            CadCuixPanel second = cuix.Tabs[1].Panels.Single();
            Assert.NotSame(first, second);
            Assert.Equal(first.Rows.Count, second.Rows.Count);
            Assert.NotSame(first.Rows[0][0], second.Rows[0][0]);
            Assert.NotSame(first.Rows[0][1].Items[0], second.Rows[0][1].Items[0]);
            Assert.NotSame(first.Rows[1][0].Rows[0][0], second.Rows[1][0].Rows[0][0]);
            Assert.Same(first.Rows[0][0].Macro, second.Rows[0][0].Macro);
        }

        [Fact]
        public void TwoThousandDamagedFiles_EndInWords()
        {
            byte[] sound = File.ReadAllBytes(CuixFiles.Steelwork().Write(At("sound.cuix")));
            var random = new Random(32);
            string path = At("mutant.cuix");
            double worst = 0;
            int read = 0;

            for (int n = 0; n < 2000; n++)
            {
                byte[] bytes = (byte[])sound.Clone();

                switch (n % 4)
                {
                    case 0:
                        for (int i = random.Next(1, 9); i > 0; i--)
                        {
                            bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                        }

                        break;
                    case 1:
                        Array.Resize(ref bytes, random.Next(bytes.Length));
                        break;
                    case 2:
                        // A field of a header made huge.
                        int at = random.Next(bytes.Length - 4);
                        bytes[at] = bytes[at + 1] = bytes[at + 2] = 0xFF;
                        bytes[at + 3] = (byte)(random.Next(2) == 0 ? 0x7F : 0xFF);
                        break;
                    default:
                        int from = random.Next(bytes.Length);
                        int to = random.Next(bytes.Length);
                        Array.Copy(bytes, from, bytes, to, Math.Min(64, bytes.Length - Math.Max(from, to)));
                        break;
                }

                File.WriteAllBytes(path, bytes);
                var watch = Stopwatch.StartNew();
                Exception thrown = Record.Exception(() =>
                {
                    if (CadCuix.TryRead(path, out _, out string refused))
                    {
                        read++;
                    }
                    else
                    {
                        Assert.False(string.IsNullOrEmpty(refused));
                    }
                });
                Assert.True(thrown == null, "mutant " + n + ": " + thrown);
                worst = Math.Max(worst, watch.Elapsed.TotalSeconds);
            }

            Assert.InRange(worst, 0, 2);
            Assert.InRange(read, 1, 1999);
            Assert.Equal(
                new[] { "mutant.cuix", "sound.cuix" },
                Directory.GetFiles(_folder).Select(Path.GetFileName).OrderBy(f => f)
            );
        }

        [Theory]
        [InlineData("<?xml version=\"1.0\" encoding=\"utf-16\"?><MenuGroup Name=\"X\"/>")]
        [InlineData("<?xml version=\"1.0\" encoding=\"no-such\"?><MenuGroup Name=\"X\"/>")]
        [InlineData("<MenuGroup Name=\"X\">&#0;</MenuGroup>")]
        [InlineData("")]
        public void AWrongEncodingOrAnEmptyPart_IsRefusedInWords(string group)
        {
            var file = new CuixFiles("X").Part("MenuGroup.cui", Encoding.UTF8.GetBytes(group));

            Assert.False(CadCuix.TryRead(file.Write(At("x.cuix")), out _, out string refused));
            Assert.NotEmpty(refused);
        }

        [Fact]
        public void NamesOfTenThousandLetters_AreCut()
        {
            string name = new string('N', 10000);
            var file = new CuixFiles(name, name)
                .Macro(name, name, "^C^CLINE")
                .Menu("PM", name, null, CuixFiles.Item(name, name));

            CadCuix cuix = Within(file.Write(At("long.cuix")), 2);

            Assert.InRange(cuix.Name.Length, 1, 512);
            Assert.InRange(cuix.DisplayName.Length, 1, 512);
            Assert.InRange(cuix.Menus.Single().Title.Length, 1, 512);
            Assert.InRange(cuix.Menus.Single().Items.Single().Text.Length, 1, 512);
        }
    }
}
