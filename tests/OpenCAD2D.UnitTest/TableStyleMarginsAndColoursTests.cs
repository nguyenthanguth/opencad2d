using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the app does with a library that gives a table style's true colours, writes its margins into its map and scales a
    /// table's margins.
    /// </summary>
    public class TableStyleMarginsAndColoursTests
    {
        private static readonly DxfColor Teal = DxfColor.FromRgb(10, 120, 130);

        // A drawing of millimetres with a table style S of margins 3 and a table of it of one column 60 wide.
        private static CadDocument Styled(string version, out string table)
        {
            var database = new DxfDatabase(version) { Insunits = DxfUnits.Millimeters };
            database.Measurement = DxfMeasurementValue.Metric;
            CadDocument document = CadDocument.From(database, "t.dxf");
            Assert.True(CadTableStyleEditor.AddStandard(document).Succeeded);
            Assert.True(CadTableStyleEditor.Add(document, "S", "Standard").Succeeded);
            Apply(document, s => s.HorizontalMargin = s.VerticalMargin = 3.0);
            var made = new DxfTable(GeoPoint3.Origin, 3, 1, 20, 60);
            document.ApplyEdit("TABLE", null, s =>
            {
                s.Append(document.ModelSpace, made);
                made.TableStyle = CadTableStyleEditor.Find(document.Database, "S");
                made.SetTextString(2, 0, "some words");
                CadTableEditor.Redraw(made, document);
            });
            table = made.Handle;
            return document;
        }

        private static void Apply(CadDocument document, Action<CadTableStyleSettings> change)
        {
            CadTableStyleSettings settings = CadTableStyleSettings.Of(CadTableStyleEditor.Find(document.Database, "S"));
            change(settings);
            CadEditResult result = CadTableStyleEditor.Apply(document, "S", settings);
            Assert.True(result.Succeeded, result.Message);
        }

        private static DxfTableStyle Style(CadDocument document) => CadTableStyleEditor.Find(document.Database, "S");

        private static DxfTable Table(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfTable>().Last(t => !t.IsErased);

        private static CadDocument Again(CadDocument document) =>
            CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");

        [Fact]
        public void MarginsOfAStyleSetAfterReopening_MoveTheWords()
        {
            CadDocument made = Styled("AC1027", out _);
            // A cell style added makes the style the map AutoCAD keeps the margins in.
            made.ApplyEdit("TABLESTYLE", null, x => Style(made).AddCellStyle("Notes", "Data"));
            CadDocument document = Again(made);

            Apply(document, s => s.HorizontalMargin = s.VerticalMargin = 8.0);

            foreach (CadDocument seen in new[] { document, Again(document) })
            {
                Assert.All(Table(seen).BlockTableRecord.OfType<DxfMText>(), words =>
                    Assert.Equal(44.0, words.Width, 6)
                );
            }
        }

        [Theory]
        [InlineData("AC1027")]
        [InlineData("AC1032")]
        public void ATrueColourOfAStyle_IsKeptWhereItWasNotChanged(string version)
        {
            CadDocument document = Styled(version, out _);
            document.ApplyEdit("TABLESTYLE", null, s =>
            {
                Style(document).SetColor(Teal, DxfRowType.DataRow);
                Style(document).SetBackgroundColor(Teal, DxfRowType.HeaderRow);
                Style(document).SetGridColor(Teal, DxfGridLineType.AllGridLines, DxfRowType.TitleRow);
            });

            Apply(document, s => s.HorizontalMargin = 4.0);
            Apply(document, s => s.Data.TextHeight = 5.0);

            DxfTableStyle style = Style(Again(document));
            Assert.Equal(DxfColorMethod.ByColor, style.Color(DxfRowType.DataRow).ColorMethod);
            Assert.Equal(Teal.ColorValue, style.Color(DxfRowType.DataRow).ColorValue);
            Assert.Equal(Teal.ColorValue, style.BackgroundColor(DxfRowType.HeaderRow).ColorValue);
            Assert.Equal(
                Teal.ColorValue,
                style.GridColor(DxfGridLineType.HorizontalTop, DxfRowType.TitleRow).ColorValue
            );
        }

        [Fact]
        public void ATrueColourGivenToAStyleOfADrawingOfAutoCad2000_IsItsNearestIndex()
        {
            CadDocument document = Styled("AC1015", out _);

            Apply(document, s =>
            {
                s.Data.TextColor = Teal;
                s.Header.FillColor = Teal;
            });

            Assert.Equal(DxfColorMethod.ByAci, Style(document).Color(DxfRowType.DataRow).ColorMethod);
            Assert.Equal(Teal.ColorIndex, Style(document).Color(DxfRowType.DataRow).ColorIndex);
            Assert.Equal(Teal.ColorIndex, Style(document).BackgroundColor(DxfRowType.HeaderRow).ColorIndex);
        }

        [Fact]
        public void MarginsOfAKindOfRowOfItsOwn_AreKeptWhereTheMarginsAreNotChanged()
        {
            CadDocument made = Styled("AC1027", out _);
            // A cell style added makes the style the map AutoCAD keeps them in.
            made.ApplyEdit("TABLESTYLE", null, x => Style(made).AddCellStyle("Notes", "Data"));
            // The header's cell style given margins of 12 of its own, as AutoCAD 2021's Table Style dialog gives them.
            string[] lines = made.Database.ToText().Replace("\r", string.Empty).Split('\n');
            int map = Array.IndexOf(lines, "CELLSTYLEMAP");
            int name = Array.IndexOf(lines, "_HEADER", map);
            int margins = Array.LastIndexOf(lines, "CELLMARGIN_BEGIN", name);

            for (int k = 0; k < 4; k++)
            {
                lines[margins + 2 + (2 * k)] = "12.0";
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "m.dxf");

            Apply(document, s => s.Data.TextHeight = 5.0);

            string[] after = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            name = Array.IndexOf(after, "_HEADER", Array.IndexOf(after, "CELLSTYLEMAP"));
            margins = Array.LastIndexOf(after, "CELLMARGIN_BEGIN", name);
            Assert.Equal("12.0", after[margins + 2]);
        }

        [Theory]
        [InlineData("AC1027", true)]
        [InlineData("AC1015", false)]
        public void ATrueColourFill_IsKept_AndInADrawingOfAutoCad2000ItsNearestIndex(string version, bool kept)
        {
            CadDocument document = Styled(version, out string table);
            var cell = new DxfCellRange(2, 0, 2, 0);

            CadEditResult filled = CadTableEditor.SetBackground(document, table, cell, Teal);
            CadEditResult bordered = CadTableEditor.SetCellBorders(
                document,
                table,
                cell,
                DxfGridLineType.AllGridLines,
                true,
                DxfLineWeight.ByLayer,
                Teal
            );

            Assert.True(filled.Succeeded, filled.Message);
            Assert.True(bordered.Succeeded, bordered.Message);
            DxfColor held = Table(document).BackgroundColor(2, 0);
            Assert.Equal(kept ? DxfColorMethod.ByColor : DxfColorMethod.ByAci, held.ColorMethod);
            Assert.Equal(Teal.ColorIndex, held.ColorIndex);
        }

        [Fact]
        public void ACellOfTrueColoursPastedIntoADrawingOfAutoCad2000_TakesTheNearestIndex()
        {
            CadDocument from = Styled("AC1032", out string source);
            var cell = new DxfCellRange(2, 0, 2, 0);
            Assert.True(CadTableEditor.SetBackground(from, source, cell, Teal).Succeeded);
            from.ApplyEdit("TABLE", null, s => Table(from).SetContentColor(2, 0, Teal));
            CadTableCellClip clip = CadTableEditor.Copy(Table(from), cell);
            CadDocument document = Styled("AC1015", out string target);

            CadEditResult pasted = CadTableEditor.Paste(document, target, cell, clip);

            Assert.True(pasted.Succeeded, pasted.Message);
            Assert.Equal(DxfColorMethod.ByAci, Table(document).BackgroundColor(2, 0).ColorMethod);
            Assert.Equal(Teal.ColorIndex, Table(document).ContentColor(2, 0).ColorIndex);
        }

        [Theory]
        [InlineData("2")]
        [InlineData("0.5")]
        public void ScaleWithCopy_ScalesTheMarginsOfTheCopy_AsScaleDoes(string factor)
        {
            CadDocument document = Again(Styled("AC1032", out _));
            string table = Table(document).Handle;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "SCALE", new[] { table }, Enter, P(0, 0), "Copy", factor);

            double by = double.Parse(factor, System.Globalization.CultureInfo.InvariantCulture);

            foreach (CadDocument seen in new[] { document, Again(document) })
            {
                DxfTable[] tables = seen.ModelSpace.Block.OfType<DxfTable>().Where(t => !t.IsErased).ToArray();
                Assert.Equal(2, tables.Length);
                Assert.Equal(3.0, tables[0].HorizontalCellMargin, 6);
                Assert.Equal(3.0 * by, tables[1].HorizontalCellMargin, 6);
                Assert.Equal(3.0 * by, tables[1].VerticalCellMargin, 6);
                Assert.All(tables[1].BlockTableRecord.OfType<DxfMText>(), words =>
                    Assert.Equal(54.0 * by, words.Width, 6)
                );
            }
        }

        [Fact]
        public void CopyOfATable_GivesItNoMarginsOfItsOwn()
        {
            CadDocument document = Styled("AC1032", out string table);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "COPY", new[] { table }, Enter, P(0, 0), P(100, 0), Enter);
            Apply(document, s => s.HorizontalMargin = 4.0);

            Assert.All(document.ModelSpace.Block.OfType<DxfTable>().Where(t => !t.IsErased), t =>
                Assert.Equal(4.0, t.HorizontalCellMargin, 6)
            );
        }
    }
}
