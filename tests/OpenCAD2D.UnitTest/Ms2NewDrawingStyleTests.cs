using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package ms2, the styles of a new drawing held against AutoCAD 2021's acadiso.dwt and acad.dwt saved as DXF
    /// (<c>.claude/scratch/ms1</c>), and what -PURGE All deletes of them (ms1 m4a, and <c>.claude/tmp/ms2</c> p1 for acad.dwt).
    /// </summary>
    public sealed class Ms2NewDrawingStyleTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfDatabase New(bool metric) =>
            metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial();

        [Theory]
        [InlineData(true, new[] { "Annotative", "ISO-25", "Standard" })]
        [InlineData(false, new[] { "Annotative", "Standard" })]
        public void ANewDrawing_HasAutoCadsDimensionStyles(bool metric, string[] names)
        {
            DxfDatabase database = New(metric);

            Assert.Equal(
                names,
                database
                    .DimStyleTable.Cast<DxfDimStyleTableRecord>()
                    .Select(s => s.Name)
                    .OrderBy(n => n, StringComparer.Ordinal)
            );
            Assert.Equal(metric ? "ISO-25" : "Standard", database.Dimstyle);

            // Annotative is the current style of a new drawing with DIMSCALE 0, made annotative.
            DxfDimStyleTableRecord made = database.DimStyleTable["Annotative"];
            Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
            var expected = CadDimStyleEditor.Read(database.DimStyleTable[database.Dimstyle]);
            expected["Dimscale"] = 0.0;
            Assert.Equal(expected, CadDimStyleEditor.Read(made));
            Assert.Equal(new[] { "1070:388", "1040:1.5" }, Groups(made, "ACAD_DSTYLE_DIMJAG"));
            Assert.Equal(new[] { "1070:392", "1070:0" }, Groups(made, "ACAD_DSTYLE_DIMTALN"));
        }

        private static string[] Groups(DxfDBObject record, string application) =>
            (record.GetXDataForApplication(application) ?? Array.Empty<DxfTypedValue>())
                .Skip(1)
                .Select(g =>
                    g.TypeCode
                    + ":"
                    + Convert
                        .ToDouble(g.Value, System.Globalization.CultureInfo.InvariantCulture)
                        .ToString(System.Globalization.CultureInfo.InvariantCulture)
                )
                .ToArray();

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ANewDrawing_HasArialAsATrueTypeFont_InItsTextStyles(bool metric)
        {
            DxfDatabase database = New(metric);

            foreach (string name in new[] { "Standard", "Annotative" })
            {
                Assert.Equal(new DxfFontDescriptor("Arial", false, false, 0, 34), database.TextStyleTable[name].Font);
                Assert.Equal("arial.ttf", database.TextStyleTable[name].FileName);
            }
        }

        [Theory]
        [InlineData(true, 4.0)]
        [InlineData(false, 0.18)]
        public void ANewDrawing_DescribesItsStylesStandard_AsAutoCadsTemplates(bool metric, double alignSpace)
        {
            CadDocument document = CadDocument.From(New(metric), "new.dxf");
            CadCommandSession session = Session(document);
            string dictionary = "(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLEADERSTYLE\")))";

            foreach (string name in new[] { "Standard", "Annotative" })
            {
                string style = "(dictsearch " + dictionary + " \"" + name + "\")";
                Assert.Equal("\"Standard\"", Value(session, "(cdr (assoc 3 " + style + "))"));
                Assert.Equal(
                    "T",
                    Value(
                        session,
                        "(equal (cdr (assoc 46 "
                            + style
                            + ")) "
                            + alignSpace.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                            + " 1e-9)"
                    )
                );
            }

            Assert.Equal("Standard", CadTableStyleEditor.Find(document.Database, "Standard").Description);
        }

        [Theory]
        [InlineData(true, new[] { "Annotative", "Standard" })]
        [InlineData(false, new[] { "Annotative" })]
        public void PurgeAll_OfANewDrawing_DeletesWhatAutoCadDeletes(bool metric, string[] dimensionStyles)
        {
            CadDocument document = CadDocument.From(New(metric), "new.dxf");
            CadCommandSession session = Run(Session(document), "-PURGE", "All", "*", "No");

            Assert.False(session.IsRunning);
            string[] expected = new[] { "Deleting text style \"Annotative\"." }
                .Concat(dimensionStyles.Select(n => "Deleting dimension style \"" + n + "\"."))
                .Concat(new[] { "Deleting multileader style \"Annotative\"." })
                .ToArray();
            Assert.Equal(
                expected,
                session.History.Select(l => l.Trim()).Where(l => l.StartsWith("Deleting ", StringComparison.Ordinal))
            );
            Assert.Equal(
                new[] { metric ? "ISO-25" : "Standard" },
                document.Database.DimStyleTable.Cast<DxfDimStyleTableRecord>().Select(s => s.Name)
            );

            // one undo step brings every style back, and the drawing is still written and read as it was
            Run(session, "U");
            Assert.Equal(metric ? 3 : 2, document.Database.DimStyleTable.Cast<DxfDimStyleTableRecord>().Count());
            Run(session, "REDO");
            using (var written = new System.IO.MemoryStream())
            {
                document.Database.Save(written);
                written.Position = 0;
                Assert.Single(DxfDatabase.Open(written).DimStyleTable.Cast<DxfDimStyleTableRecord>());
            }
        }

        [Fact]
        public void PurgeDimstyles_KeepsStandard_WhereADimensionIsDrawnInIt()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");
            CadCommandSession session = Run(
                Session(document),
                "-DIMSTYLE",
                "Restore",
                "Standard",
                "DIMLINEAR",
                "0,0",
                "10,0",
                "5,5",
                "-DIMSTYLE",
                "Restore",
                "ISO-25",
                "-PURGE",
                "Dimstyles",
                "*",
                "No"
            );

            Assert.False(session.IsRunning);
            Assert.True(document.Database.DimStyleTable.Has("Standard"));
            Assert.False(document.Database.DimStyleTable.Has("Annotative"));
        }
    }
}
