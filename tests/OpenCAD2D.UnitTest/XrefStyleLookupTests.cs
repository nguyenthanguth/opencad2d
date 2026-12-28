using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The records of the styles of an external reference are made when first looked for, not as the drawing opens, which then
    /// reads no reference; saved again and again they do not grow; and Detach leaves nothing pointing at a record it took.
    /// </summary>
    public sealed class XrefStyleLookupTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c45r-" + Guid.NewGuid().ToString("N"));

        public XrefStyleLookupTests() => Directory.CreateDirectory(_folder);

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

        // x.dwg: the text style XS and the dimension style XSD written in by a text, XSUN nothing is written in.
        private string Reference()
        {
            DxfDatabase x = CadTemplate.CreateMetric();
            x.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "XS", XScale = 0.8 });
            x.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "XSUN" });
            x.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "XSD", Dimtxt = 4.0 });
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "in x",
                Height = 3.0,
            };
            x.ModelSpace.AppendEntity(text);
            text.TextStyleName = "XS";
            string path = Path.Combine(_folder, "x.dwg");
            CadDrawingFile.Save(x, path);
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

        private string Host(string name)
        {
            CadDocument document = Attached(out _);
            string path = Path.Combine(_folder, name);
            document.SaveAs(path);
            return path;
        }

        private static bool Has(CadDocument document, string style) => document.Database.TextStyleTable.Has(style);

        private static string Lisp(CadCommandSession session, string code) => Run(session, code).History.Last().Trim();

        [Fact]
        public void Opening_ReadsNoReference_AndTheFirstLookFindsTheStyles()
        {
            string path = Host("host.dwg");

            CadDocument opened = CadDocument.Open(path);

            Assert.False(Has(opened, "x|XSUN"));
            CadCommandSession session = Session(opened);
            Assert.Contains("x|XSUN", Lisp(session, "(tblsearch \"STYLE\" \"x|XSUN\")"));
            Assert.True(Has(opened, "x|XSUN"));
            Assert.True(opened.Database.DimStyleTable.Has("x|XSD"));
            Assert.False(opened.IsModified);
        }

        [Fact]
        public void TheFirstCommand_MakesThem_AndUndoKeepsThem()
        {
            string path = Host("host.dxf");
            CadDocument opened = CadDocument.Open(path);

            Run(Session(opened), "LINE", P(0, 0), P(10, 0), Enter);

            Assert.True(Has(opened, "x|XSUN"));
            Assert.True(opened.Undo());
            Assert.True(Has(opened, "x|XSUN"));
        }

        [Fact]
        public void AnEditWithoutACommand_MakesThemFirst_AndUndoKeepsThem()
        {
            string path = Host("host.dwg");
            CadDocument opened = CadDocument.Open(path);

            opened.ApplyEdit("LINE", Array.Empty<CadEditRecord>(), scope =>
                scope.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)))
            );

            Assert.True(Has(opened, "x|XSUN"));
            Assert.True(opened.Undo());
            Assert.True(Has(opened, "x|XSUN"));
        }

        [Theory]
        [InlineData("damaged")]
        [InlineData("gone")]
        public void AReferenceThatCannotBeRead_DoesNotStopACommand(string how)
        {
            string path = Host("host.dwg");
            string reference = Path.Combine(_folder, "x.dwg");

            if (how == "gone")
            {
                File.Delete(reference);
            }
            else
            {
                File.WriteAllBytes(reference, new byte[] { 1, 2, 3 });
            }

            CadDocument opened = CadDocument.Open(path);
            Run(Session(opened), "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Single(opened.Database.ModelSpace.OfType<DxfLine>());
        }

        [Fact]
        public void SavedOpenedAndSavedAgainTenTimes_NoRecordGrows()
        {
            CadDocument document = Attached(out CadCommandSession session);
            Run(session, "DIMLINEAR", P(0, 60), P(100, 60), P(50, 80));
            Lisp(session, "(setq d (entget (entlast))) (entmod (subst '(3 . \"x|XSD\") (assoc 3 d) d))");
            Lisp(session, "(entmake '((0 . \"TEXT\") (10 0.0 80.0 0.0) (40 . 2.5) (1 . \"T\") (7 . \"x|XS\")))");
            string[] versions = { "AC1015", "AC1024", "AC1032" };
            string path = Path.Combine(_folder, "round.dwg");
            document.SaveAs(path);
            string first = null;

            for (int i = 0; i < 12; i++)
            {
                CadDocument opened = CadDocument.Open(path);
                Run(Session(opened), "REGEN");
                path = Path.Combine(_folder, "round" + i + (i % 2 == 0 ? ".dxf" : ".dwg"));
                opened.SaveAs(path, versions[(i / 2) % 3], null);

                DxfDatabase back = CadDrawingFile.Open(path);
                string now = string.Join(
                    ", ",
                    back.TextStyleTable.Select(s => s.Name)
                        .Concat(back.DimStyleTable.Select(s => s.Name))
                        .OrderBy(n => n, StringComparer.Ordinal)
                );
                first = first ?? now;
                Assert.Equal(first, now);
                Assert.Equal("x|XS", back.ModelSpace.OfType<DxfDBText>().Single().TextStyleName);
                Assert.Equal("x$0$XSD", back.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
            }
        }

        [Fact]
        public void OpenedWithANestedReference_EachStyleHasOneRecord()
        {
            // a.dwg attaches x.dwg; the host, attaching a.dwg, holds a block of the nested x too, as AutoCAD 2021 writes it.
            string nested = Reference();
            string outer = Path.Combine(_folder, "a.dwg");
            CadDocument a = Blank();
            a.SaveAs(outer);
            a = CadDocument.Open(outer);
            Run(Session(a), "-XREF", "Attach", nested, P(0, 0), "1", "1", "0");
            a.Save();
            CadDocument document = Blank();
            Run(Session(document), "-XREF", "Attach", outer, P(1000, 0), "1", "1", "0");
            string path = Path.Combine(_folder, "host.dwg");
            document.SaveAs(path);

            CadDocument opened = CadDocument.Open(path);
            Run(Session(opened), "REGEN");

            foreach (
                DxfSymbolTable table in new DxfSymbolTable[]
                {
                    opened.Database.TextStyleTable,
                    opened.Database.DimStyleTable,
                }
            )
            {
                string[] names = table.Cast<DxfSymbolTableRecord>().Select(r => r.Name).ToArray();
                Assert.Contains("x|Standard", names);
                Assert.Equal(names.Distinct(StringComparer.OrdinalIgnoreCase), names);
            }
        }

        // The first command reads the reference for its styles; the file saved again after it, Reload reads it anew.
        [Fact]
        public void AReferenceChangedAfterTheFirstCommand_IsReadAnewByReload()
        {
            string path = Host("host.dwg");
            CadDocument opened = CadDocument.Open(path);
            CadCommandSession session = Session(opened);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string reference = Path.Combine(_folder, "x.dwg");
            DxfDatabase x = CadDrawingFile.Open(reference);
            x.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "LATE" });
            CadDrawingFile.Save(x, reference);
            File.SetLastWriteTimeUtc(reference, DateTime.UtcNow.AddSeconds(5));

            Run(session, "-XREF", "Reload", "x");

            Assert.True(Has(opened, "x|LATE"));
            Assert.Contains("\"x\" loaded: " + Path.GetFullPath(reference), session.History);
        }

        [Fact]
        public void Detach_LeavesNoStylePointingAtARecordItTook()
        {
            string reference = Reference();
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "Attach", reference, P(1000, 0), "1", "1", "0");
            document.Database.DimStyleTable["Standard"].Dimtxsty = document.Database.TextStyleTable["x|XS"];

            var notes = new DxfMLeaderStyle();
            document.Database.MLeaderStyleDictionary.SetAt("notes", notes);
            notes.TextStyle = document.Database.TextStyleTable["x|XS"];

            Run(session, "-XREF", "Detach", "x");

            Assert.False(Has(document, "x|XS"));
            Assert.Equal("Standard", document.Database.DimStyleTable["Standard"].Dimtxsty?.Name);
            Assert.Equal("Standard", notes.TextStyle?.Name);
        }
    }
}
