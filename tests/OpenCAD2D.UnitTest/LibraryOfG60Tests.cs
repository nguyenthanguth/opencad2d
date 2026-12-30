using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the app does with the library of G60 (M34): texts that name no style, and what is erased and brought back.</summary>
    public sealed class LibraryOfG60Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // A file whose first text style is MY, twice as wide as Standard, and whose TEXT names no style (no group 7).
        private static CadDocument Unnamed(out string handle)
        {
            var database = new DxfDatabase("AC1032");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "OTHER", FileName = "txt" });
            var text = new DxfDBText
            {
                TextString = "WWWW",
                Height = 10,
                TextStyleName = "OTHER",
            };
            database.ModelSpace.AppendEntity(text);
            handle = text.Handle;
            string written = database.ToText().Replace("\r\n", "\n");
            written = written.Replace("\n  7\nOTHER\n", "\n");

            // Standard and OTHER change names: the first record is then MY, and Standard comes after it.
            written = written
                .Replace("\n  2\nStandard\n 70\n", "\n  2\nMY\n 70\n")
                .Replace("\n  2\nOTHER\n 70\n", "\n  2\nStandard\n 70\n");
            written = written.Replace("\n$TEXTSTYLE\n  7\nStandard\n", "\n$TEXTSTYLE\n  7\nMY\n");
            DxfDatabase read = DxfDatabase.Parse(written);
            read.TextStyleTable["MY"].XScale = 2;
            return CadDocument.From(read, "unnamed.dxf");
        }

        private static string Property(CadDocument document, string handle, string label) =>
            CadProperties
                .Describe(document, document.ModelSpace, new[] { handle })
                .Groups.SelectMany(g => g.Rows)
                .First(r => r.Label == label)
                .Value;

        [Fact]
        public void ATextThatNamesNoStyle_IsOfTheFirstStyle_Everywhere()
        {
            CadDocument document = Unnamed(out string handle);
            CadCommandSession session = Session(document);
            Run(session, "REGEN");

            Assert.Equal("MY", ((DxfDBText)document.FindEntity(handle)).TextStyleName);
            Assert.Equal("MY", Property(document, handle, "Style"));
            Assert.Contains(
                "(7 . \"MY\")",
                LispEntityTests.Value(session, "(assoc 7 (entget (handent \"" + handle + "\")))")
            );
            Assert.Single(CadFind.Find(document, "WWWW", null, CadFindScope.EntireDrawing));

            // The canvas writes it in MY's font, not in Standard's.
            document.Database.TextStyleTable["MY"].FileName = "arial.ttf";
            DisplayText2 drawn = new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .Single();
            Assert.Equal("arial.ttf", drawn.FontName, ignoreCase: true);

            // MY is used by the text: PURGE leaves it.
            Run(session, "-PURGE", "ST", "*", "N");
            Assert.True(document.Database.TextStyleTable.Has("MY"));
        }

        [Fact]
        public void ATextThatNamesNoStyle_IsSavedAsItWasRead_AfterAnEditElsewhere()
        {
            CadDocument document = Unnamed(out string handle);
            CadCommandSession session = Session(document);
            string before = Record(document.Database.ToText(), handle);

            Run(session, "LINE", P(0, 0), P(5, 5), Enter);
            Assert.Equal(before, Record(document.Database.ToText(), handle));
            Assert.DoesNotContain("\n  7\n", before);

            Run(session, "U");
            Assert.Equal(before, Record(document.Database.ToText(), handle));
            Run(session, "REDO");
            Assert.Equal(before, Record(document.Database.ToText(), handle));
            Assert.Equal("MY", ((DxfDBText)document.FindEntity(handle)).TextStyleName);
        }

        [Fact]
        public void ATextThatNamesNoStyle_FollowsItsStyleRenamed()
        {
            CadDocument document = Unnamed(out string handle);
            CadCommandSession session = Session(document);

            Run(session, "-RENAME", "S", "MY", "NEW");

            Assert.Equal("NEW", ((DxfDBText)document.FindEntity(handle)).TextStyleName);
            Run(session, "U");
            Assert.Equal("MY", ((DxfDBText)document.FindEntity(handle)).TextStyleName);
        }

        // AutoCAD 2021 (M34's review, q6/g.log, h.log): entmod of a style's group 3 keeps the typeface it has, none too,
        // for a TrueType file as well.
        [Fact]
        public void AnEntmodOfAStylesFontFile_GivesItNoTypeface()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord { Name = "PLAIN", FileName = "romans.shx" }
            );
            // Where the drawing finds its fonts the library takes times.ttf's typeface, which entmod is not to.
            document.Database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            CadCommandSession session = Session(document);
            Run(session, "REGEN");

            LispEntityTests.Value(
                session,
                "(entmod (append (entget (tblobjname \"STYLE\" \"PLAIN\")) (list (cons 3 \"times.ttf\"))))"
            );

            DxfTextStyleTableRecord style = document.Database.TextStyleTable["PLAIN"];
            Assert.Equal("times.ttf", style.FileName);
            Assert.Equal(string.Empty, style.Font.TypeFace);
        }

        // The groups of the record of a handle, as written.
        private static string Record(string text, string handle)
        {
            text = text.Replace("\r\n", "\n");
            int at = text.IndexOf("\n  5\n" + handle + "\n", text.IndexOf("ENTITIES", StringComparison.Ordinal));
            int start = text.LastIndexOf("\n  0\n", at, StringComparison.Ordinal);
            return text.Substring(start, text.IndexOf("\n  0\n", at, StringComparison.Ordinal) - start);
        }

        // AutoCAD 2021 keeps an erased entity in its place: ERASE, SAVE, ERASE, U, U and OOPS give the order back.
        [Fact]
        public void WhatIsBroughtBack_KeepsItsDrawOrder()
        {
            CadDocument document = Blank();
            var handles = new string[4];

            for (int i = 0; i < 4; i++)
            {
                var line = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0));
                document.Database.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
            }

            string path = Path.Combine(Path.GetTempPath(), "order-" + Guid.NewGuid().ToString("N") + ".dxf");
            CadCommandSession session = Session(document);
            string Order() => string.Join(" ", document.Database.ModelSpace.Select(e => e.Handle));
            string all = string.Join(" ", handles);

            try
            {
                Run(session, "ERASE", new[] { handles[0] }, Enter);
                document.SaveAs(path);
                Run(session, "ERASE", new[] { handles[2] }, Enter);
                Run(session, "OOPS");
                Assert.Equal(string.Join(" ", handles.Skip(1)), Order());
                Run(session, "U", "U");
                Assert.Equal(string.Join(" ", handles.Skip(1)), Order());
                Run(session, "U");
                Assert.Equal(all, Order());
                Run(session, "REDO");
                Assert.Equal(string.Join(" ", handles.Skip(1)), Order());
                // OOPS after that REDO brings nothing, in AutoCAD 2021 as here.
                Run(session, "OOPS");
                Assert.Equal(string.Join(" ", handles.Skip(1)), Order());
                Run(session, "U", "U");
                Assert.Equal(all, Order());
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
