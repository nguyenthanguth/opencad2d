using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The border polyline of a framed MTEXT of a drawing older than R2018 is no object to those that walk the drawing:
    /// <c>entnext</c> and <c>entlast</c>, TRIM with all edges, data extraction and the JSON export.
    /// </summary>
    public class MTextBorderPolylineReadersTests
    {
        [Theory]
        [InlineData("(progn (setq n 0 e (entnext)) (while e (setq n (1+ n) e (entnext e))) n)", "2")]
        [InlineData("(cdr (assoc 0 (entget (entlast))))", "\"MTEXT\"")]
        public void TheWalkOfTheDrawing_DoesNotMeetThePolyline(string expression, string answer)
        {
            CadCommandSession session = Session(Framed(out _));

            session.Feed(expression);

            Assert.Equal(answer, session.History.Last().Trim());
        }

        [Fact]
        public void DataExtraction_CountsNoPolyline()
        {
            CadDocument document = Framed(out _);

            string[] types = CadExtraction
                .Types(document, new CadExtractionSettings(), out _)
                .Where(t => t.Count > 0)
                .Select(t => t.Name)
                .ToArray();

            Assert.Equal(new[] { "Line", "MText" }, types.OrderBy(t => t));
        }

        [Fact]
        public void TheJsonExport_HasNoPolyline()
        {
            string json = CadDrawingJson.Write(Framed(out _), "Model");

            Assert.DoesNotContain("POLYLINE", json.ToUpperInvariant());
        }

        [Fact]
        public void TrimWithAllEdges_DoesNotCutAtTheFrame()
        {
            CadDocument document = Framed(out DxfMText text);
            var across = new DxfLine(
                text.Location + new GeoVector3(-20, -5, 0),
                text.Location + new GeoVector3(60, -5, 0)
            );
            document.ModelSpace.Block.AppendEntity(across);
            document.Regen();

            Run(
                Session(document),
                "TRIM",
                "mOde",
                "Standard",
                Enter,
                (GeoPoint2)P(across.EndPoint.X, across.EndPoint.Y),
                Enter
            );

            Assert.False(across.IsErased);
            Assert.Equal(80.0, across.StartPoint.DistanceTo(across.EndPoint), 6);
        }

        // As AutoCAD saves it before R2018: a line, then a framed MTEXT, then the rectangle of its frame, the last object.
        private static CadDocument Framed(out DxfMText mtext)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(300, 0, 0)));
            mtext = new DxfMText { Contents = "AB", TextHeight = 10.0 };
            db.ModelSpace.AppendEntity(mtext);
            mtext.ShowBorders = true;

            var rectangle = new DxfPolyline { Closed = true };
            rectangle.AddVertexAt(0, new GeoPoint2(-2, -12), 0, 0, 0);
            rectangle.AddVertexAt(1, new GeoPoint2(20, -12), 0, 0, 0);
            rectangle.AddVertexAt(2, new GeoPoint2(20, 2), 0, 0, 0);
            rectangle.AddVertexAt(3, new GeoPoint2(-2, 2), 0, 0, 0);
            db.ModelSpace.AppendEntity(rectangle);
            var data = mtext.XData.ToList();
            int end = data.FindIndex(v => v.Value == "ACAD_MTEXT_TEXT_BORDERS_END");
            data.InsertRange(end, new[] { new DxfTypedValue(1070, "5"), new DxfTypedValue(1005, rectangle.Handle) });
            mtext.XData = data.ToArray();
            string handle = mtext.Handle;

            CadDocument document = CadDocument.From(DxfDatabase.Parse(db.ToText()), "framed.dxf");
            mtext = (DxfMText)document.FindEntity(handle);
            return document;
        }
    }
}
