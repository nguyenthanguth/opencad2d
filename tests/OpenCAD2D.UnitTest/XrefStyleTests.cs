using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The text styles and dimension styles of an external reference (<c>x|XS</c>) a drawing is given, against AutoCAD 2021
    /// (measured with accoreconsole): made on attaching, opening and reloading, flagged 48; shown by the lists that show
    /// them and by tblsearch; refused where a name is typed; taken by entmake and entmod; written to a file only where
    /// something uses them, a dimension style never under its own name, for AutoCAD opens no such DXF.
    /// </summary>
    public sealed class XrefStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c45-" + Guid.NewGuid().ToString("N"));

        public XrefStyleTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        // x.dwg: the text styles XS (3 high, 0.8 wide), XSUN nothing is written in and XSDT of the dimension style XSD
        // (text 4 high), a text in XS.
        private string Reference(double height = 3.0, bool unused = true)
        {
            DxfDatabase x = CadTemplate.CreateMetric();
            x.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "XS",
                    TextSize = height,
                    XScale = 0.8,
                }
            );

            if (unused)
            {
                x.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "XSUN" });
            }

            var dimensionText = new DxfTextStyleTableRecord { Name = "XSDT" };
            x.TextStyleTable.Add(dimensionText);
            x.DimStyleTable.Add(
                new DxfDimStyleTableRecord
                {
                    Name = "XSD",
                    Dimtxt = 4.0,
                    Dimtxsty = dimensionText,
                }
            );
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "in x",
                Height = 3.0,
            };
            x.ModelSpace.AppendEntity(text);
            text.TextStyleName = "XS";
            x.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            string path = Path.Combine(_folder, "x.dwg");
            CadDrawingFile.Save(x, path);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(height));
            return path;
        }

        private CadDocument Attached(out CadCommandSession session)
        {
            string reference = Reference();
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "-XREF", "Attach", reference, P(1000, 0), "1", "1", "0");
            return document;
        }

        private static string Lisp(CadCommandSession session, string code) => Run(session, code).History.Last().Trim();

        private static string[] Names(DxfSymbolTable table) =>
            table
                .Cast<DxfSymbolTableRecord>()
                .Select(r => r.Name)
                .Where(n => n.Contains("|"))
                .OrderBy(n => n)
                .ToArray();

        private static DxfDBText Text(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfDBText>().Single();

        private static void MakeText(CadCommandSession session) =>
            Assert.DoesNotContain(
                "error",
                Lisp(session, "(entmakex '((0 . \"TEXT\") (10 0.0 80.0 0.0) (40 . 2.5) (1 . \"T\") (7 . \"x|XS\")))")
            );

        [Fact]
        public void Attach_MakesARecordOfEveryStyle_UsedOrNot()
        {
            CadDocument document = Attached(out _);
            DxfDatabase db = document.Database;

            Assert.Equal(new[] { "x|Annotative", "x|Standard", "x|XS", "x|XSDT", "x|XSUN" }, Names(db.TextStyleTable));
            Assert.Equal(new[] { "x|Annotative", "x|ISO-25", "x|Standard", "x|XSD" }, Names(db.DimStyleTable));
            DxfTextStyleTableRecord xs = db.TextStyleTable["x|XS"];
            Assert.True(xs.IsDependent);
            Assert.True(xs.IsResolved);
            Assert.Equal(3.0, xs.TextSize);
            Assert.Equal(0.8, xs.XScale);
            Assert.Equal(4.0, db.DimStyleTable["x|XSD"].Dimtxt);
            Assert.Equal("x|XSDT", db.DimStyleTable["x|XSD"].Dimtxsty.Name);
        }

        [Fact]
        public void UndoOfTheAttach_TakesThemOut_AndRedoBringsThemBack()
        {
            CadDocument document = Attached(out _);

            Assert.True(document.Undo());
            Assert.Empty(Names(document.Database.TextStyleTable));
            Assert.True(document.Redo());
            Assert.Contains("x|XS", Names(document.Database.TextStyleTable));
            Assert.Contains("x|XSD", Names(document.Database.DimStyleTable));
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void TheSavedDrawing_HoldsNoUnusedOne_AndOpenedHasThemAgain(string kind)
        {
            CadDocument document = Attached(out _);
            string path = Path.Combine(_folder, "host." + kind);

            document.SaveAs(path);

            Assert.Empty(Names(CadDrawingFile.Open(path).TextStyleTable));
            Assert.Empty(Names(CadDrawingFile.Open(path).DimStyleTable));
            // Made when first looked for, so that opening alone reads no reference.
            CadDocument again = CadDocument.Open(path);
            Lisp(Session(again), "(tblsearch \"STYLE\" \"x|XSUN\")");
            Assert.Contains("x|XSUN", Names(again.Database.TextStyleTable));
            Assert.Contains("x|XSD", Names(again.Database.DimStyleTable));
            Assert.Contains("x|XSUN", Names(document.Database.TextStyleTable));
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void AStyleSomethingIsWrittenIn_IsWrittenFlagged48_AndTheTextKeepsIt(string kind)
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);
            Assert.Equal("x|XS", Text(document).TextStyleName);
            string path = Path.Combine(_folder, "used." + kind);

            document.SaveAs(path);

            DxfDatabase back = CadDrawingFile.Open(path);
            Assert.Equal(new[] { "x|XS" }, Names(back.TextStyleTable));
            Assert.True(back.TextStyleTable["x|XS"].IsDependent);
            Assert.Equal("x|XS", back.ModelSpace.OfType<DxfDBText>().Single().TextStyleName);
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void ADimensionInAStyleOfTheReference_IsWrittenInABoundOne(string kind)
        {
            CadDocument document = Attached(out CadCommandSession session);
            Run(session, "DIMLINEAR", P(0, 60), P(100, 60), P(50, 80));
            Assert.DoesNotContain(
                "error",
                Lisp(session, "(setq d (entget (entlast))) (entmod (subst '(3 . \"x|XSD\") (assoc 3 d) d))")
            );
            DxfDimension made = document.Database.ModelSpace.OfType<DxfDimension>().Single();
            Assert.Equal("x|XSD", made.DimensionStyleName);
            string path = Path.Combine(_folder, "dim." + kind);

            document.SaveAs(path);

            DxfDatabase back = CadDrawingFile.Open(path);
            string style = back.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName;
            Assert.Equal("x$0$XSD", style);
            Assert.Equal(4.0, back.DimStyleTable[style].Dimtxt);
            Assert.Empty(Names(back.DimStyleTable));
            Assert.Equal("x|XSD", made.DimensionStyleName);
        }

        [Fact]
        public void ATypedNameOfOne_IsRefusedInAutoCadsWords_AndSetvarTakesNone()
        {
            CadDocument document = Attached(out CadCommandSession session);
            string textStyle = document.Database.Textstyle;
            string dimStyle = document.Database.Dimstyle;

            Run(session, "-STYLE", "x|XS");
            Assert.Contains("Invalid text style name.", session.History);
            Run(session, Esc, "-DIMSTYLE", "Restore", "x|XSD");
            Assert.Contains("Invalid style name.", session.History);
            Run(session, Esc, "-DIMSTYLE", "Save", "x|XSD");
            Run(session, Esc, "-RENAME", "Style", "x|XS", "other");
            Run(session, Esc, "SETVAR", "TEXTSTYLE", "x|XS");
            Run(session, Esc, "SETVAR", "DIMTXSTY", "x|XS");
            Run(session, Esc);
            Lisp(session, "(setvar \"TEXTSTYLE\" \"x|XS\")");

            Assert.Equal(textStyle, document.Database.Textstyle);
            Assert.Equal(dimStyle, document.Database.Dimstyle);
            Assert.True(document.Database.TextStyleTable.Has("x|XS"));
            Assert.False(CadTextStyleEditor.SetCurrent(document, "x|XS").Succeeded);
            Assert.False(CadDimStyleEditor.SetCurrent(document, "x|XSD").Succeeded);
            Assert.Equal(textStyle, document.Database.Textstyle);
        }

        [Fact]
        public void TheTypedLists_ShowDimensionStylesAsAutoCadDoes_AndNoTextStyle()
        {
            Attached(out CadCommandSession session);

            Run(session, "-STYLE", "?", "*");
            Assert.DoesNotContain(session.History, l => l.Contains("x|XS"));
            Run(session, Esc, "-DIMSTYLE", "?", "*");
            Run(session, Esc);
            Assert.Contains(session.History, l => l.Contains("x|XSD"));
            Assert.Equal("\"x|XS\"", Lisp(session, "(cdr (assoc 2 (tblsearch \"STYLE\" \"x|XS\")))"));
            Assert.Equal("48", Lisp(session, "(cdr (assoc 70 (tblsearch \"DIMSTYLE\" \"x|XSD\")))"));
        }

        [Fact]
        public void PurgeListsNoneOfThem()
        {
            CadDocument document = Attached(out CadCommandSession session);

            Run(session, "-PURGE", "textSTyles", "*", "No");
            Run(session, "-PURGE", "Dimstyles", "*", "No");

            Assert.Contains("x|XSUN", Names(document.Database.TextStyleTable));
            Assert.Contains("x|XSD", Names(document.Database.DimStyleTable));
        }

        [Fact]
        public void Unload_KeepsTheUsedOne_AndReloadBringsTheOthersBack()
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);

            Run(session, "-XREF", "Unload", "x");

            Assert.Equal(new[] { "x|XS" }, Names(document.Database.TextStyleTable));
            Assert.False(document.Database.TextStyleTable["x|XS"].IsResolved);
            Assert.Empty(Names(document.Database.DimStyleTable));
            Assert.Equal("x|XS", Text(document).TextStyleName);

            Run(session, "-XREF", "Reload", "x");

            Assert.Equal(
                new[] { "x|Annotative", "x|Standard", "x|XS", "x|XSDT", "x|XSUN" },
                Names(document.Database.TextStyleTable)
            );
            Assert.True(document.Database.TextStyleTable["x|XS"].IsResolved);
            Assert.Equal("x|XS", Text(document).TextStyleName);
            Assert.True(document.Undo());
            Assert.Equal(new[] { "x|XS" }, Names(document.Database.TextStyleTable));
        }

        [Fact]
        public void Reload_TakesTheFilesStylesAnew_AndDropsTheOnesGone()
        {
            CadDocument document = Attached(out CadCommandSession session);
            Reference(7.0, unused: false);

            Run(session, "-XREF", "Reload", "x");

            Assert.Equal(7.0, document.Database.TextStyleTable["x|XS"].TextSize);
            Assert.False(document.Database.TextStyleTable.Has("x|XSUN"));
        }

        [Fact]
        public void Detach_TakesThemOut_AndATextInOneGoesToStandard_UndoBringsBoth()
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);

            Run(session, "-XREF", "Detach", "x");

            Assert.Empty(Names(document.Database.TextStyleTable));
            Assert.Empty(Names(document.Database.DimStyleTable));
            Assert.Equal("Standard", Text(document).TextStyleName);
            Assert.True(document.Undo());
            Assert.Equal("x|XS", Text(document).TextStyleName);
            Assert.Contains("x|XSD", Names(document.Database.DimStyleTable));
        }

        [Theory]
        [InlineData("0", "x$0$XS", "x$0$XSD")]
        [InlineData("1", "XS", "XSD")]
        public void BindAndInsert_NameThem_AndTheTextFollows(string bindType, string style, string dimensionStyle)
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);

            Run(session, "SETVAR", "BINDTYPE", bindType, "-XREF", "Bind", "x");

            Assert.Equal(style, Text(document).TextStyleName);
            Assert.True(document.Database.TextStyleTable.Has(style));
            Assert.True(document.Database.DimStyleTable.Has(dimensionStyle));
            Assert.Empty(Names(document.Database.TextStyleTable));
            string path = Path.Combine(_folder, "bound.dxf");
            document.SaveAs(path);
            Assert.True(CadDrawingFile.Open(path).DimStyleTable.Has(dimensionStyle));
        }

        [Fact]
        public void Xbind_MakesAStyleTheDrawingsOwn()
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);

            Run(session, "-XBIND", "Style", "x|XS", "-XBIND", "Dimstyle", "x|XSD");

            Assert.Equal("x$0$XS", Text(document).TextStyleName);
            Assert.False(document.Database.TextStyleTable["x$0$XS"].IsDependent);
            string path = Path.Combine(_folder, "xbound.dxf");
            document.SaveAs(path);
            DxfDatabase back = CadDrawingFile.Open(path);
            Assert.True(back.TextStyleTable.Has("x$0$XS"));
            Assert.True(back.DimStyleTable.Has("x$0$XSD"));
        }

        // AutoCAD 2021 reads no MTEXT of a DXF in a style of a reference: it is written in a bound one there.
        [Theory]
        [InlineData("dwg", "x|XS")]
        [InlineData("dxf", "x$0$XS")]
        public void AnMTextInAStyleOfTheReference_IsBoundInADxfAlone(string kind, string written)
        {
            CadDocument document = Attached(out CadCommandSession session);
            Run(session, "-MTEXT", P(0, 90), P(20, 80), "M", Enter);
            DxfMText words = document.Database.ModelSpace.OfType<DxfMText>().Single();
            words.TextStyleName = "x|XS";
            string path = Path.Combine(_folder, "mtext." + kind);

            document.SaveAs(path);

            DxfDatabase back = CadDrawingFile.Open(path);
            Assert.Equal(written, back.ModelSpace.OfType<DxfMText>().Single().TextStyleName);
            Assert.True(back.TextStyleTable.Has(written));
            Assert.Equal("x|XS", words.TextStyleName);
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void ATextInOne_WrittenByWblock_OrPasted_HasItsStyle(string kind)
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);

            // On a layer of the reference too: the file and the drawing pasted into hold a layer for it.
            Lisp(
                session,
                "(setq e (entget (handent \""
                    + Text(document).Handle
                    + "\"))) (entmod (subst '(8 . \"x|WALL\") (assoc 8 e) e))"
            );
            Assert.Equal("x|WALL", Text(document).Layer);
            var clipboard = new CadMemoryClipboard();
            session.Clipboard = clipboard;
            string text = Text(document).Handle;
            string path = Path.Combine(_folder, "wb." + kind);

            // Copied first: WBLOCK takes the objects out of the drawing.
            Run(session, "COPYCLIP", new[] { text }, Enter);
            Run(session, "-WBLOCK", path, Enter, "0,0", new[] { text }, Enter);

            DxfDatabase back = CadDrawingFile.Open(path);
            string written = back.ModelSpace.OfType<DxfDBText>().Single().TextStyleName;
            Assert.True(back.TextStyleTable.Has(written), written);
            CadDocument other = Blank();
            CadCommandSession there = Session(other);
            there.Clipboard = clipboard;
            Run(there, "PASTECLIP", "0,0");
            string pasted = other.Database.ModelSpace.OfType<DxfDBText>().Single().TextStyleName;
            Assert.True(other.Database.TextStyleTable.Has(pasted), pasted);
            string saved = Path.Combine(_folder, "pasted." + kind);
            other.SaveAs(saved);
            DxfDatabase again = CadDrawingFile.Open(saved);
            Assert.True(again.TextStyleTable.Has(again.ModelSpace.OfType<DxfDBText>().Single().TextStyleName));
        }

        [Fact]
        public void AuditFindsNothing()
        {
            CadDocument document = Attached(out CadCommandSession session);
            MakeText(session);

            Run(session, "AUDIT", "No");

            Assert.Contains(session.History, l => l.Contains("Total errors found 0"));
        }

        [Fact]
        public void TheReferencesOwnFile_IsNotWritten()
        {
            string reference = Reference();
            byte[] before = File.ReadAllBytes(reference);
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "Attach", reference, P(1000, 0), "1", "1", "0");
            MakeText(session);

            document.SaveAs(Path.Combine(_folder, "host.dwg"));

            Assert.Equal(before, File.ReadAllBytes(reference));
        }
    }
}
