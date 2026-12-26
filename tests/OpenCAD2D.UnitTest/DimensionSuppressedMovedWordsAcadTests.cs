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
    /// Linear dimensions with DIMSD1 or DIMSD2 whose words were put by hand, or were moved past or over the line by the fit,
    /// the lines of their pictures as AutoCAD 2021 drew them in accoreconsole: a line from (0, 500) to (length, 500), words
    /// 100 high in arial.ttf, arrowheads of 50, DIMGAP 30.
    /// </summary>
    public class DimensionSuppressedMovedWordsAcadTests
    {
        /// <summary>The dimension line's pieces along it, "from..to" of each, the least first.</summary>
        private static string Spans(
            double length,
            int tad,
            int move,
            double? along,
            double across,
            string suppressed,
            double turn = 0.0
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "sd.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            document.Database.TextStyleTable["Standard"].XScale = 1.0;
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxsty = document.Database.TextStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 100.0;
            style.Dimasz = 50.0;
            style.Dimgap = 30.0;
            style.Dimexe = 40.0;
            style.Dimexo = 20.0;
            style.Dimdec = 0;
            style.Dimtad = tad;
            style.Dimtmove = move;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = false;
            style.Dimatfit = 3;
            style.Dimsd1 = suppressed[0] == '1';
            style.Dimsd2 = suppressed[1] == '1';
            StandardCurrent(document.Database);

            var u = new GeoVector2(Math.Cos(turn * Math.PI / 180.0), Math.Sin(turn * Math.PI / 180.0));
            var v = new GeoVector2(-u.Y, u.X);
            GeoPoint2 At(double a, double c) => new GeoPoint2(a * u.X + c * v.X, a * u.Y + c * v.Y);
            string words = length.ToString("0", CultureInfo.InvariantCulture);
            List<DxfEntity> picture = CadCommands.Linear(
                style,
                1.0,
                100.0,
                At(0, 0),
                At(length, 0),
                At(0, 500),
                At(length, 500),
                words,
                placed: along.HasValue ? At(along.Value, 500 + across) : (GeoPoint2?)null
            );
            var spans = new List<double[]>();

            foreach (DxfLine line in picture.OfType<DxfLine>())
            {
                double Along(GeoPoint3 p) => p.X * u.X + p.Y * u.Y;
                double Across(GeoPoint3 p) => p.X * v.X + p.Y * v.Y;

                // The dimension line and what lies on it; not the extension lines, nor a leader's slanting parts.
                if (Math.Abs(Across(line.StartPoint) - 500) < 0.5 && Math.Abs(Across(line.EndPoint) - 500) < 0.5)
                {
                    double a = Along(line.StartPoint);
                    double b = Along(line.EndPoint);
                    spans.Add(new[] { Math.Min(a, b), Math.Max(a, b) });
                }
            }

            return string.Join(
                " ",
                spans
                    .OrderBy(s => s[0])
                    .ThenBy(s => s[1])
                    .Select(s => string.Format(CultureInfo.InvariantCulture, "{0:0}..{1:0}", s[0], s[1]))
            );
        }

        [Theory]
        // Words put past the second extension line and the line run on to them.
        [InlineData(0, 0, 4200, 0, "10", "3300..3350 3400..4021")]
        [InlineData(0, 0, 4200, 0, "01", "50..4021")]
        [InlineData(0, 0, 4200, 0, "11", "")]
        // And past the first one.
        [InlineData(0, 0, -800, 0, "10", "-621..3350")]
        [InlineData(0, 0, -800, 0, "01", "-621..0 50..100")]
        // Over the line under DIMTAD 1, near an end: the half left reaches under them.
        [InlineData(1, 0, 40, 0, "10", "-139..3350")]
        [InlineData(1, 0, 3360, 0, "01", "50..3539")]
        // Off the line under DIMTMOVE 2.
        [InlineData(0, 2, 1700, 400, "10", "3350..3400")]
        [InlineData(0, 2, 1700, 400, "01", "50..3400")]
        [InlineData(0, 2, 4200, 0, "10", "3300..3350")]
        [InlineData(0, 2, -800, 0, "01", "0..100 50..3400")]
        // Under DIMTMOVE 1 the line is drawn whole again where a leader holds the words.
        [InlineData(0, 1, -800, 0, "10", "0..3400 3350..3400")]
        // On the line near an end: the arrowheads turn out.
        [InlineData(0, 0, 200, 0, "10", "-100..3400 3450..3500")]
        [InlineData(0, 0, 200, 0, "01", "-100..-50")]
        public void MovedWords(int tad, int move, double along, double across, string suppressed, string expected)
        {
            Assert.Equal(expected, Spans(3400, tad, move, along, across, suppressed));
        }

        [Theory]
        // The fit moves the words past an end of a short line.
        [InlineData(0, 200, "01", 0.0, "-50..0 50..100")]
        // Over the line under DIMTMOVE 2.
        [InlineData(2, 200, "01", 0.0, "0..100 50..200")]
        [InlineData(2, 200, "10", 0.0, "150..200")]
        // A line that reads the other way, 150 degrees: the same as a level one.
        [InlineData(0, 100, "10", 150.0, "-471..100 150..200")]
        [InlineData(0, 100, "01", 150.0, "-100..-50")]
        public void FittedWords(int move, double length, string suppressed, double turn, string expected)
        {
            Assert.Equal(expected, Spans(length, 0, move, null, 0, suppressed, turn));
        }
    }
}
