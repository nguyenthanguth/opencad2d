using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The stretch preview of hot grips copies the entities into a scratch drawing with GeometryHelper's WblockCloneObjects,
    /// which now ties the copy of an associative dimension to the copy of its line: the picture of a line and its tied
    /// dimension both stretched is the same at one cursor point whether it is drawn first or after others.
    /// </summary>
    public sealed class GripStretchPreviewDimAssocTests
    {
        private static CadDocument Drawing(out DxfLine line, out DxfRotatedDimension dimension)
        {
            var db = new DxfDatabase("AC1027");
            line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0)));
            dimension = new DxfRotatedDimension(
                0.0,
                line.StartPoint,
                line.EndPoint,
                new GeoPoint3(50, 20, 0),
                string.Empty,
                db.DimStyleTable["Standard"]
            )
            {
                DimBlock = picture,
            };
            db.ModelSpace.AppendEntity(dimension);
            dimension.SetDimAssoc(
                new[]
                {
                    new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, line.Handle, 0, 0.0, line.StartPoint, null),
                    new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, line.Handle, 0, 1.0, line.EndPoint, null),
                }
            );
            return CadDocument.From(db, "dimassoc-preview.dxf");
        }

        private static CadCommandSession StartGrip(CadDocument document, params KeyValuePair<string, int>[] hot)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripEdit(hot));
            return session;
        }

        [Fact]
        public void StretchPreview_OfALineAndItsTiedDimension_IsTheSameAtOnePointWhenDrawnAgain()
        {
            CadDocument doc = Drawing(out DxfLine line, out DxfRotatedDimension dimension);
            doc.Selection.Set(new[] { line.Handle, dimension.Handle });
            CadCommandSession session = StartGrip(
                doc,
                new KeyValuePair<string, int>(line.Handle, 1),
                new KeyValuePair<string, int>(dimension.Handle, 1)
            );
            Assert.NotNull(session.Prompt.Preview);

            List<string> first = PreviewTests.Shapes(session.Prompt.Preview.Items(P(130, 0)));
            List<string> second = PreviewTests.Shapes(session.Prompt.Preview.Items(P(160, 0)));
            List<string> again = PreviewTests.Shapes(session.Prompt.Preview.Items(P(130, 0)));

            Assert.NotEmpty(first);
            Assert.Equal(first, again);
            Assert.NotEqual(first, second);
            Assert.Contains(first, s => s.Contains("130.000000"));
            Assert.Contains(second, s => s.Contains("160.000000"));
            Run(session, Esc);
        }
    }
}
