using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.PlottingServices;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>300 lists of random names in several languages, written and read again.</summary>
    public sealed class DsdReviewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "dsd" + Guid.NewGuid().ToString("N"));

        public DsdReviewTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static readonly string[] Letters =
        {
            "a",
            "B",
            "7",
            " ",
            "é",
            "ß",
            "±",
            "°",
            "Ø",
            "€",
            "đ",
            "ễ",
            "ở",
            "ư",
            "한",
            "글",
            "図",
            "面",
            "の",
            "😀",
            "=",
            "[",
            "]",
            ";",
            "#",
            "%",
            "'",
            ",",
            "(",
            "&",
            "^",
            "~",
            "{",
            "}",
            "Ã",
            "©",
            "`",
            "+",
        };

        private static string Name(Random random) =>
            string.Concat(Enumerable.Range(0, random.Next(1, 14)).Select(_ => Letters[random.Next(Letters.Length)]))
                .Trim() + "x";

        internal static DsdData Random(int seed, string there)
        {
            var random = new Random(seed);
            string Some(int of = 2) => random.Next(of) == 0 ? string.Empty : Name(random);
            string Drawing() =>
                (
                    random.Next(3) == 0 ? "C:\\" + Name(random) + "\\"
                    : random.Next(2) == 0 ? "..\\"
                    : string.Empty
                )
                + Name(random)
                + ".dwg";
            var sheets = new DsdEntryCollection();

            for (int i = 0, count = random.Next(1, 6); i < count; i++)
            {
                string setup = Some();
                sheets.Add(
                    new DsdEntry
                    {
                        Title = i + " " + Name(random),
                        DwgName = Drawing(),
                        Layout = Name(random),
                        Nps = setup,
                        NpsSourceDwg = setup.Length > 0 && random.Next(2) == 0 ? there : string.Empty,
                    }
                );
            }

            var data = new DsdData
            {
                SheetType = (SheetType)random.Next(7),
                DestinationName = random.Next(2) == 0 ? string.Empty : Drawing(),
                ProjectPath = random.Next(2) == 0 ? string.Empty : "C:\\" + Name(random) + "\\",
                Password = "secret" + seed,
                LogFilePath = Some(),
                CategoryName = Some(),
                SheetSetName = Some(),
                SelectionSetName = Some(),
                IsSheetSet = random.Next(2) == 0,
                IsHomogeneous = random.Next(2) == 0,
                NoOfCopies = random.Next(100),
                PlotStampOn = random.Next(2) == 0,
                PromptForDwfName = random.Next(2) == 0,
            };
            data.SetDsdEntryCollection(sheets);
            return data;
        }

        // Every member in ASCII, a line each.
        internal static string Dump(DsdData d)
        {
            static string A(object value) =>
                string.Concat(
                    Convert
                        .ToString(value, System.Globalization.CultureInfo.InvariantCulture)
                        .Select(c => c < 127 && c >= 32 && c != '\\' ? c.ToString() : "\\x" + ((int)c).ToString("X4"))
                );
            var text = new StringBuilder();
            text.Append(
                string.Join(
                    "\t",
                    A((int)d.SheetType),
                    A(d.DestinationName),
                    A(d.ProjectPath),
                    A(d.LogFilePath),
                    A(d.CategoryName),
                    A(d.SheetSetName),
                    A(d.SelectionSetName),
                    A(d.IsSheetSet),
                    A(d.IsHomogeneous),
                    A(d.NoOfCopies),
                    A(d.PlotStampOn),
                    A(d.PromptForDwfName)
                )
            );

            foreach (DsdEntry e in d.GetDsdEntryCollection())
            {
                text.Append(
                    "\n  " + string.Join("\t", A(e.Title), A(e.DwgName), A(e.Layout), A(e.Nps), A(e.NpsSourceDwg))
                );
            }

            return text.ToString();
        }

        [Fact]
        public void ListsOfRandomNames_AreReadAsTheyWereWritten_AndNoPasswordIsInThem()
        {
            string there = Path.Combine(_folder, "there.dwg");
            var wrong = new List<string>();

            for (int seed = 0; seed < 300; seed++)
            {
                DsdData written = Random(seed, there);
                string file = Path.Combine(_folder, seed + ".dsd");
                written.WriteDsd(file);
                var read = new DsdData();
                read.ReadDsd(file);

                // A list names its sheets' sections with round brackets for square ones, as AutoCAD 2021 writes it.
                DsdEntryCollection sheets = written.GetDsdEntryCollection();

                foreach (DsdEntry sheet in sheets)
                {
                    sheet.Title = sheet.Title.Replace('[', '(').Replace(']', ')');
                }

                written.SetDsdEntryCollection(sheets);

                if (Dump(read) != Dump(written) || read.Password.Length > 0)
                {
                    wrong.Add(seed + ":\n" + Dump(written) + "\nread\n" + Dump(read));
                }

                Assert.DoesNotContain("secret", File.ReadAllText(file, Encoding.Latin1));
            }

            Assert.True(wrong.Count == 0, wrong.Count + " lists\n" + string.Join("\n", wrong.Take(5)));
        }
    }
}
