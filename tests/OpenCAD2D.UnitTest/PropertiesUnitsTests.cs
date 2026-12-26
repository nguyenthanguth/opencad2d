using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The rows of Properties are written in the drawing's units, LUNITS, LUPREC, AUNITS and AUPREC, as AutoCAD's palette
    /// writes them, and what is typed is read in the same units; factors and areas stay decimal.
    /// </summary>
    public class PropertiesUnitsTests
    {
        private static CadDocument Document(short lunits, short luprec, short aunits, short auprec, out DxfLine line)
        {
            CadDocument document = Blank();
            document.Database.Lunits = lunits;
            document.Database.Luprec = luprec;
            document.Database.Aunits = aunits;
            document.Database.Auprec = auprec;
            line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(14.5, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return document;
        }

        private static string Shown(CadDocument document, DxfEntity entity, string label) =>
            CadProperties
                .Describe(document, null, new[] { entity.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label)
                .Value;

        private static void Typed(CadDocument document, DxfEntity entity, string label, string value) =>
            Assert.True(CadPropertyEditor.SetTyped(document, new[] { entity.Handle }, label, value).Succeeded);

        private static void Set(CadDocument document, DxfEntity entity, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        [Theory]
        [InlineData(2, 4, "14.5000")]
        [InlineData(2, 2, "14.50")]
        [InlineData(2, 0, "15")]
        [InlineData(1, 2, "1.45E+01")]
        [InlineData(4, 4, "1'-2 1/2\"")]
        public void A_length_row_is_written_as_the_drawing_writes_lengths(short lunits, short luprec, string text)
        {
            CadDocument document = Document(lunits, luprec, 0, 0, out DxfLine line);

            Assert.Equal(text, Shown(document, line, "End X"));
        }

        [Fact]
        public void A_factor_stays_decimal_in_an_architectural_drawing()
        {
            CadDocument document = Document(4, 2, 0, 0, out DxfLine line);

            Assert.Equal("1.00", Shown(document, line, "Linetype scale"));
        }

        [Fact]
        public void What_an_architectural_drawing_shows_is_read_back()
        {
            CadDocument document = Document(4, 4, 0, 0, out DxfLine line);

            Set(document, line, "End X", "2'-3 1/2\"");

            Assert.Equal(27.5, line.EndPoint.X, 9);
        }

        [Fact]
        public void A_value_typed_stays_exact_however_few_places_are_shown()
        {
            CadDocument document = Document(2, 0, 0, 0, out DxfLine line);

            Set(document, line, "End X", "12.3456789");

            Assert.Equal(12.3456789, line.EndPoint.X, 12);
            Assert.Equal("12", Shown(document, line, "End X"));
        }

        [Fact]
        public void An_angle_row_is_written_and_read_in_the_drawings_angle_units()
        {
            CadDocument document = Document(2, 4, 3, 4, out _);
            var arc = new DxfArc
            {
                Center = new GeoPoint3(0, 0, 0),
                Radius = 10,
                StartAngle = 0.5,
                EndAngle = 2.0,
            };
            document.Database.ModelSpace.AppendEntity(arc);

            Assert.Equal("0.5000r", Shown(document, arc, "Start angle"));
            Assert.Equal("1.5000r", Shown(document, arc, "Total angle"));

            Typed(document, arc, "Start angle", "1");

            Assert.Equal(1.0, arc.StartAngle, 9);
        }

        [Fact]
        public void A_dimension_row_is_read_in_the_drawings_units()
        {
            CadDocument document = Document(4, 4, 0, 0, out _);
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 0), P(30, 0), P(15, 10));
            DxfDimension dimension = All<DxfDimension>(document.ModelSpace).Single();

            Set(document, dimension, "Arrow size", "1'");

            Assert.Equal(12.0, dimension.Dimasz, 9);
            Assert.Equal("1'", Shown(document, dimension, "Arrow size").Replace("-0\"", string.Empty));
        }

        [Fact]
        public void Quick_select_still_reads_numbers_to_four_places()
        {
            CadDocument document = Document(4, 4, 0, 0, out DxfLine line);

            Assert.Equal("14.5000", CadProperties.RowValue(document, line, "End X"));
        }
    }
}
