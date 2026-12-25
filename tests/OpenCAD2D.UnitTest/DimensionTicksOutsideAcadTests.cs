using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A linear dimension of oblique ticks too short for its words, as AutoCAD 2021 draws it in accoreconsole under DIMTAD 0:
    /// the ticks stay on the extension lines and the line is drawn outside them, an arrowhead long, DIMDLE left out.
    /// </summary>
    public class DimensionTicksOutsideAcadTests
    {
        private static List<DxfEntity> Parts(double length, double gap, params (string Name, string Value)[] variables)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "ticks.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMTAD", "0");
            Run(session, "DIMDEC", "0");
            Run(session, "DIMTXT", "2.5");
            Run(session, "DIMASZ", "2.5");
            Run(session, "DIMEXO", "0.625");
            Run(session, "DIMEXE", "1.25");
            Run(session, "DIMGAP", gap.ToString(CultureInfo.InvariantCulture));

            foreach ((string name, string value) in variables)
            {
                Run(session, name, value);
            }

            string end = length.ToString(CultureInfo.InvariantCulture) + ",0";
            Run(session, "DIMLINEAR", "0,0", end, "1,8");
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);
            return document.ModelSpace.Block.Where(e => !e.IsErased).ToList();
        }

        // The stretches of the parts' lines along the dimension line, y = 8, from left to right.
        private static List<(double From, double To)> Along(List<DxfEntity> parts) =>
            parts
                .OfType<DxfLine>()
                .Where(l => Math.Abs(l.StartPoint.Y - 8.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 8.0) < 1E-6)
                .Select(l => (From: Math.Min(l.StartPoint.X, l.EndPoint.X), To: Math.Max(l.StartPoint.X, l.EndPoint.X)))
                .OrderBy(s => s.From)
                .ThenBy(s => s.To)
                .ToList();

        private static bool Has(List<(double From, double To)> along, double from, double to) =>
            along.Any(s => Math.Abs(s.From - from) < 0.01 && Math.Abs(s.To - to) < 0.01);

        [Theory]
        [InlineData("DIMBLK", "_ARCHTICK")]
        [InlineData("DIMTSZ", "1.25")]
        public void TicksTooCloseForTheWordsHaveTheLineOutsideThemWithNoDimdle(string name, string value)
        {
            List<(double From, double To)> along = Along(Parts(3.0, 0.625, (name, value), ("DIMDLE", "1.25")));

            Assert.True(Has(along, -2.5, 0.0));
            Assert.True(Has(along, 3.0, 5.5));
            Assert.DoesNotContain(along, s => s.From < -2.51 || s.To > 5.51);
        }

        [Theory]
        [InlineData("DIMBLK", "_ARCHTICK")]
        [InlineData("DIMTSZ", "1.25")]
        public void WordsPushedOutStandAnArrowheadFurtherWhereTheTicksHaveNoRoomEither(string name, string value)
        {
            List<DxfEntity> parts = Parts(2.4, 1.25, (name, value));

            Assert.True(Has(Along(parts), 2.4, 7.4));
            DxfMText words = parts.OfType<DxfMText>().Single();
            Assert.Equal(9.478, words.Location.X, 2);
        }

        [Theory]
        [InlineData(4.5, "5")]
        [InlineData(5.5, "6")]
        public void AHalfIsWrittenUpwards(double length, string expected)
        {
            DxfMText words = Parts(length, 0.625).OfType<DxfMText>().Single();

            Assert.EndsWith(expected, words.Contents);
        }
    }
}
