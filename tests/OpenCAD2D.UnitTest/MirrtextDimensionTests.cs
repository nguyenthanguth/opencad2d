using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MIRROR of dimensions, as AutoCAD 2021 runs it under MIRRTEXT 0 and 1 alike (probed in its console): the points
    /// mirrored, the plane kept the drawing's, the words reading as before.
    /// </summary>
    public class MirrtextDimensionTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ALinearDimensionWithItsTextOverridden_MirroredAcrossAnUpright_KeepsTheDrawingsPlane(bool mirrtext)
        {
            CadDocument document = Blank();
            document.Database.Mirrtext = mirrtext;
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, -20), P(30, -20), "T", "ABC", P(15, -30));
            string source = All<DxfRotatedDimension>(document.ModelSpace).Single().Handle;

            Run(session, "MIRROR", new[] { source }, Enter, P(100, -100), P(100, 100), Enter);

            // AutoCAD 2021: origins (200, -20) and (170, -20), the line through (170, -30), at 180 degrees, normal (0, 0, 1).
            DxfRotatedDimension copy = All<DxfRotatedDimension>(document.ModelSpace).Single(d => d.Handle != source);
            Near(new GeoPoint3(200, -20, 0), copy.XLine1Point, 1E-9);
            Near(new GeoPoint3(170, -20, 0), copy.XLine2Point, 1E-9);
            Near(new GeoPoint3(170, -30, 0), copy.DimLinePoint, 1E-9);
            GeoVector3 normal = copy.Normal;
            Near(new GeoPoint3(0, 0, 1), new GeoPoint3(normal.X, normal.Y, normal.Z), 1E-12);
            Assert.Equal(Math.PI, copy.Rotation, 9);
            Assert.Equal("ABC", copy.DimensionText);
        }

        [Fact]
        public void AnObliqueLinearDimension_MirroredUnderMirrtextZero_ReflectsExtensionLinesAndTextPosition()
        {
            // AutoCAD 2021 (MIRRTEXT 0): DIMLINEAR (0,0)-(100,0) with line at y 20, slanted by DIMEDIT O 15, mirrored about
            // x = 200 gives normal (0, 0, 1), XLine1 (400, 0), XLine2 (300, 0), rotation pi, text position (275.359, 20), and
            // extension lines running at 165 deg.
            CadDocument document = Blank();
            document.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            string source = All<DxfRotatedDimension>(document.ModelSpace).Single().Handle;
            Run(session, "DIMEDIT", "O", new[] { source }, Enter, "15");

            Run(session, "MIRROR", new[] { source }, Enter, P(200, 0), P(200, 100), Enter);

            DxfRotatedDimension copy = All<DxfRotatedDimension>(document.ModelSpace).Single(d => d.Handle != source);
            GeoVector3 normal = copy.Normal;
            Near(new GeoPoint3(0, 0, 1), new GeoPoint3(normal.X, normal.Y, normal.Z), 1E-12);
            Near(new GeoPoint3(400, 0, 0), copy.XLine1Point, 1E-6);
            Near(new GeoPoint3(300, 0, 0), copy.XLine2Point, 1E-6);
            Assert.Equal(Math.PI, copy.Rotation, 6);
            Near(new GeoPoint3(275.359, 20, 0), copy.TextPosition, 1E-3);

            double expectedRadians = 165.0 * Math.PI / 180.0;
            Assert.Contains(copy.DimBlock.OfType<DxfLine>(), line =>
            {
                double dx = line.EndPoint.X - line.StartPoint.X;
                double dy = line.EndPoint.Y - line.StartPoint.Y;
                return Math.Abs(dy) > 1.0 && Math.Abs(Math.Atan2(dy, dx) - expectedRadians) < 1E-3;
            });
        }
    }
}
