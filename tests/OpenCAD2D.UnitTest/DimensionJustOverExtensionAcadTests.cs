using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words over an extension line (DIMJUST 3 and 4) of a dimension run every way, and that line under DIMFXLON, as
    /// AutoCAD 2021 draws them in accoreconsole with arial.ttf.
    /// </summary>
    public class DimensionJustOverExtensionAcadTests
    {
        private static List<DxfEntity> Parts(
            string command,
            string first,
            string second,
            string line,
            params (string Name, string Value)[] variables
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "just.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMTXT", "2.5");
            Run(session, "DIMASZ", "2.5");
            Run(session, "DIMEXO", "0.625");
            Run(session, "DIMEXE", "1.25");
            Run(session, "DIMGAP", "0.625");
            Run(session, "DIMDEC", "0");
            Run(session, "DIMTIH", "0");
            Run(session, "DIMTOH", "0");

            foreach ((string name, string value) in variables)
            {
                Run(session, name, value);
            }

            Run(session, command, first, second, line);
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);
            return document.ModelSpace.Block.Where(e => !e.IsErased).ToList();
        }

        private static string Text(double x, double y) =>
            x.ToString("R", CultureInfo.InvariantCulture) + "," + y.ToString("R", CultureInfo.InvariantCulture);

        // Along: how far the words stand from the first point the way the points run, a dimension 8 long turned by the
        // angle, its line to the left of the points where off is positive.
        [Theory]
        [InlineData(0, 3, 1, -1.9)]
        [InlineData(90, 3, 1, -1.9)]
        [InlineData(180, 3, 1, 1.9)]
        [InlineData(270, 3, 1, 1.9)]
        [InlineData(30, -3, 3, -1.9)]
        [InlineData(90, 3, 4, 1.9)]
        [InlineData(270, 3, 4, -1.9)]
        [InlineData(0, 3, 2, -1.9)]
        [InlineData(0, -3, 2, 1.9)]
        [InlineData(180, -3, 2, 1.9)]
        public void TheWordsStandOnTheSideOfTheExtensionLineAutoCadTakes(int angle, int off, int tad, double expected)
        {
            double ux = Math.Cos(angle * Math.PI / 180.0);
            double uy = Math.Sin(angle * Math.PI / 180.0);
            List<DxfEntity> parts = Parts(
                "DIMALIGNED",
                "0,0",
                Text(8.0 * ux, 8.0 * uy),
                Text(4.0 * ux - off * uy, 4.0 * uy + off * ux),
                ("DIMJUST", "3"),
                ("DIMTAD", tad.ToString(CultureInfo.InvariantCulture))
            );

            DxfMText words = parts.OfType<DxfMText>().Single();
            Assert.Equal(expected, words.Location.X * ux + words.Location.Y * uy, 1);
        }

        [Fact]
        public void TheExtensionLineUnderTheWordsKeepsItsFixedLengthFromItsFarEnd()
        {
            List<DxfEntity> parts = Parts(
                "DIMLINEAR",
                "0,0",
                "0,8",
                "-3,4",
                ("DIMJUST", "3"),
                ("DIMTAD", "1"),
                ("DIMFXLON", "1"),
                ("DIMFXL", "5")
            );

            Assert.Contains(parts.OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.Y) < 1E-6
                && Math.Abs(l.EndPoint.Y) < 1E-6
                && Math.Abs(Math.Min(l.StartPoint.X, l.EndPoint.X) + 7.147) < 0.01
                && Math.Abs(Math.Max(l.StartPoint.X, l.EndPoint.X) + 0.897) < 0.01
            );
        }

        // A plane seen from below (normal -Z, group 51 of a half turn), as AutoCAD 2021 draws it under UCS X 180: the words'
        // point it records.
        [Theory]
        [InlineData(0, 1, -1.9)]
        [InlineData(30, 1, -1.9)]
        [InlineData(90, 1, 1.9)]
        [InlineData(180, 1, 1.9)]
        [InlineData(0, 2, 1.9)]
        [InlineData(90, 2, 1.9)]
        public void SeenFromBelowTheWordsStandWhereAutoCadPutsThem(int angle, int tad, double expected)
        {
            double ux = Math.Cos(angle * Math.PI / 180.0);
            double uy = Math.Sin(angle * Math.PI / 180.0);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "below.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMEXE", "1.25"),
                    ("DIMGAP", "0.625"),
                    ("DIMDEC", "0"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMJUST", "3"),
                    ("DIMTAD", tad.ToString(CultureInfo.InvariantCulture)),
                }
            )
            {
                Run(session, name, value);
            }

            // The points mirrored in the x axis, which the turn about it puts back.
            Run(
                session,
                "DIMALIGNED",
                "0,0",
                Text(8.0 * ux, -8.0 * uy),
                Text(4.0 * ux - 3.0 * uy, -(4.0 * uy + 3.0 * ux))
            );
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            dimension.TransformBy(GeoTransform3.RotationX(Math.PI));
            dimension.HorizontalRotation = Math.PI;
            Assert.True(dimension.Normal.Z < 0.0);
            Assert.True(CadDimensionPicture.Redraw(dimension));

            Assert.Equal(expected, dimension.TextPosition.X * ux + dimension.TextPosition.Y * uy, 1);
        }
    }
}
