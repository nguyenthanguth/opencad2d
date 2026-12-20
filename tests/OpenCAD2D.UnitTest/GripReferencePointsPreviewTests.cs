using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A grip edit's ROTATE and SCALE Reference answered by Points, as the ROTATE and SCALE commands' are: the second point of
    /// "Specify new angle" or "Specify new length" previews the objects turned or scaled by what the two points give, and the
    /// edit then makes what was previewed.
    /// </summary>
    public class GripReferencePointsPreviewTests
    {
        private static CadCommandSession LineWithGripEdit(out CadDocument document, out DxfLine line)
        {
            line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(line);
            document = CadDocument.From(database, "gripref.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // The grip of the start point is the base point: ROTATE and SCALE are the third and fourth modes after STRETCH.
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));
            return session;
        }

        private static GeoPoint2 Moved(Affine2 m, double x, double y) => new GeoPoint2(m.X(x, y), m.Y(x, y));

        /// <summary>With a reference angle of 0 and the new angle by two points (0, 0) and (0, 50), the line turns 90 degrees: its end goes to (0, 100).</summary>
        [Fact]
        public void GripRotate_ReferenceNewAngleByPoints_PreviewsTheLineTurnedByTheTwoPoints()
        {
            CadCommandSession session = LineWithGripEdit(out CadDocument document, out DxfLine line);
            Run(session, Enter, Enter, "R", "0", "P", P(0, 0));
            Assert.StartsWith(" Specify second point", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            Assert.Equal(new[] { line.Handle }, preview.Handles);
            GeoPoint2 cursor = P(0, 50);
            GeoPoint2 shownEnd = Moved(Assert.Single(preview.Moves(cursor)), 100, 0);
            Assert.Equal(0.0, shownEnd.X, 9);
            Assert.Equal(100.0, shownEnd.Y, 9);

            Run(session, cursor);
            var turned = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(shownEnd.X, turned.EndPoint.X, 9);
            Assert.Equal(shownEnd.Y, turned.EndPoint.Y, 9);
        }

        /// <summary>With a reference length of 10 and the new length by two points (0, 0) and (30, 0), the line is scaled by 3: its end goes to (300, 0).</summary>
        [Fact]
        public void GripScale_ReferenceNewLengthByPoints_PreviewsTheLineScaledByTheTwoPoints()
        {
            CadCommandSession session = LineWithGripEdit(out CadDocument document, out DxfLine line);
            Run(session, Enter, Enter, Enter, "R", "10", "P", P(0, 0));
            Assert.StartsWith(" Specify second point", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            GeoPoint2 cursor = P(30, 0);
            GeoPoint2 shownEnd = Moved(Assert.Single(preview.Moves(cursor)), 100, 0);
            Assert.Equal(300.0, shownEnd.X, 9);
            Assert.Equal(0.0, shownEnd.Y, 9);

            Run(session, cursor);
            var scaled = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(shownEnd.X, scaled.EndPoint.X, 9);
            Assert.Equal(shownEnd.Y, scaled.EndPoint.Y, 9);
        }
    }
}
