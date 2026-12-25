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
    /// Jogged radius dimensions drawn again from the records AutoCAD 2021 wrote in accoreconsole (ISO-25, arial.ttf), their
    /// centres moved to the origin, the lines of their pictures as AutoCAD drew them.
    /// </summary>
    public class DimensionJoggedRecordAcadTests
    {
        private static DxfRadialDimensionLarge Drawn(
            Action<DxfDimStyleTableRecord> set,
            (double X, double Y) chord,
            (double X, double Y) over,
            (double X, double Y) jog,
            (double X, double Y) text,
            double turned = 0.0,
            bool standard = false,
            string arrows = null
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "iso.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimdec = 2;
            style.Dimzin = 8;
            set(style);
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            if (arrows != null)
            {
                Run(session, "DIMBLK", arrows);
            }

            double radius = Math.Sqrt(chord.X * chord.X + chord.Y * chord.Y);
            Run(session, "CIRCLE", "0,0", radius.ToString("R", CultureInfo.InvariantCulture));
            string circle = session.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;
            Run(session, "DIMJOGGED", new[] { circle }, P(over.X, over.Y), P(text.X, text.Y), P(jog.X, jog.Y));
            DxfRadialDimensionLarge jogged = session
                .Document.ModelSpace.Block.OfType<DxfRadialDimensionLarge>()
                .Single();
            jogged.ChordPoint = new GeoPoint3(chord.X, chord.Y, 0.0);
            jogged.OverrideCenter = new GeoPoint3(over.X, over.Y, 0.0);
            jogged.JogPoint = new GeoPoint3(jog.X, jog.Y, 0.0);
            jogged.TextRotation = turned;
            jogged.TextPosition = new GeoPoint3(text.X, text.Y, 0.0);
            jogged.UsingDefaultTextPosition = standard;
            Assert.True(CadDimensionPicture.Redraw(jogged));
            return jogged;
        }

        private static void Lines(DxfDimension dimension, params double[] expected)
        {
            List<DxfLine> lines = dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased).ToList();
            string drawn = string.Join(
                "; ",
                lines.Select(l =>
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "({0:0.###}, {1:0.###})-({2:0.###}, {3:0.###})",
                        l.StartPoint.X,
                        l.StartPoint.Y,
                        l.EndPoint.X,
                        l.EndPoint.Y
                    )
                )
            );
            bool At(GeoPoint3 p, int i) => Math.Abs(p.X - expected[i]) < 0.02 && Math.Abs(p.Y - expected[i + 1]) < 0.02;

            Assert.True(lines.Count == expected.Length / 4, drawn);

            for (int i = 0; i < expected.Length; i += 4)
            {
                Assert.True(
                    lines.Any(l =>
                        At(l.StartPoint, i) && At(l.EndPoint, i + 2) || At(l.StartPoint, i + 2) && At(l.EndPoint, i)
                    ),
                    drawn
                );
            }
        }

        [Fact]
        public void LevelWordsReachingBackPastTheJogLeaveALineAnArrowheadLong()
        {
            DxfRadialDimensionLarge jogged = Drawn(
                style => style.Dimtih = true,
                (-19.863, 2.334),
                (-3.639, 1.661),
                (-12.784, 2.119),
                (-17.877, 2.1)
            );

            Lines(
                jogged,
                -13.321,
                2.799,
                -3.639,
                1.661,
                -13.321,
                2.799,
                -12.247,
                1.439,
                -14.73,
                1.731,
                -12.247,
                1.439,
                -17.877,
                2.1,
                -17.38,
                2.042
            );
        }

        [Fact]
        public void WordsTurnedToAnAngleStandOnTheLineAndBreakIt()
        {
            DxfRadialDimensionLarge jogged = Drawn(
                _ => { },
                (-4.341, 39.764),
                (-4.947, 6.287),
                (-4.971, 26.021),
                (-3.256, 29.823),
                turned: 0.00872664625997165
            );

            Lines(
                jogged,
                -7.307,
                27.897,
                -4.947,
                6.287,
                -7.307,
                27.897,
                -2.636,
                24.146,
                -3.048,
                27.923,
                -2.636,
                24.146,
                -4.069,
                37.279,
                -3.463,
                31.723
            );
        }

        [Fact]
        public void WordsReachingBackPastTheJogStandWhollyOnTheChordsSideOfTheirPoint()
        {
            DxfRadialDimensionLarge jogged = Drawn(
                style =>
                {
                    style.Dimlunit = 4;
                    style.Dimzin = 2;
                    style.Dimfrac = 1;
                },
                (-19.326, -5.149),
                (-5.337, -5.959),
                (-12.743, -5.664),
                (-14.05, -3.743),
                turned: 0.00872664625997165
            );

            Lines(
                jogged,
                -14.297,
                -8.346,
                -5.337,
                -5.959,
                -14.297,
                -8.346,
                -11.189,
                -2.981,
                -14.05,
                -3.743,
                -11.189,
                -2.981,
                -19.326,
                -5.149,
                -16.91,
                -4.505
            );
        }

        [Fact]
        public void DimdleRunsTheLineOnPastATickArrowhead()
        {
            DxfRadialDimensionLarge jogged = Drawn(
                style =>
                {
                    style.Dimscale = 0.5;
                    style.Dimdle = 1.25;
                },
                (-4.508, -19.485),
                (1.667, -3.636),
                (-1.762, -13.037),
                (-4.057, -17.537),
                arrows: "_ARCHTICK"
            );

            Assert.Contains(jogged.DimBlock.OfType<DxfLine>(), l =>
                l.EndPoint.DistanceTo(new GeoPoint3(-4.649, -20.094, 0.0)) < 0.02
                || l.StartPoint.DistanceTo(new GeoPoint3(-4.649, -20.094, 0.0)) < 0.02
            );
        }

        [Fact]
        public void ABasicBoxStandsTheWordsAGapFurtherOffTheRadius()
        {
            DxfRadialDimensionLarge jogged = Drawn(
                style => style.Dimgap = -0.625,
                (-3.664, 19.662),
                (-3.255, 7.308),
                (-2.96, 10.805),
                (-2.748, 14.746)
            );

            DxfMText words = jogged.DimBlock.OfType<DxfMText>().Single();
            Assert.InRange(words.Location.X, -0.284, -0.244);
            Assert.InRange(words.Location.Y, 15.189, 15.229);
        }

        [Fact]
        public void WordsAtTheirDefaultPlaceAreDrawnWhereTheirRecordHasThemAndStayThere()
        {
            DxfRadialDimensionLarge jogged = Drawn(
                _ => { },
                (-25.712, 30.642),
                (-8.66, 5.0),
                (-18.002, 18.793),
                (-30.99, 39.89),
                standard: true
            );
            Assert.True(CadDimensionPicture.Redraw(jogged));

            GeoPoint3 at = jogged.DimBlock.OfType<DxfMText>().Single().Location;
            Assert.InRange(at.X, -31.04, -30.94);
            Assert.InRange(at.Y, 39.84, 39.94);
        }
    }
}
