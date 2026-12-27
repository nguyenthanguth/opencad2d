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
    // What the second review of C19 found, each against AutoCAD 2021's console (27 December): one arrowhead that takes
    // room beside one that does not, DIMJOGLINE's jog beside words put by hand, STRETCH of words under DIMTMOVE 1 and 2,
    // SCALE of a dimension, and EXPLODE's layers.
    public class DimensionSecondReviewC19Tests
    {
        private static CadCommandSession Drawing(params (string Name, object Value)[] variables)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "review.dxf");
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" }
            );
            CadCommandSession session = Session(document);
            var values = new SortedDictionary<string, object>(
                CadDimStyleEditor.Read(document.Database.DimStyleTable[CadDimStyleEditor.Current(document.Database)])
            );
            values["Dimtxsty"] = "Probe";
            values["Dimtad"] = 0;
            values["Dimtih"] = false;
            values["Dimtoh"] = false;
            values["Dimtmove"] = 0;
            values["Dimdec"] = 2;
            values["Dimtix"] = false;
            values["Dimdsep"] = '.';
            CadDimStyleEditor.Add(document, "Probe", CadDimStyleEditor.Current(document.Database), values);
            CadDimStyleEditor.SetCurrent(document, "Probe");

            foreach ((string name, object value) in variables)
            {
                Run(session, name, value.ToString());
            }

            return session;
        }

        private static DxfDimension Dimension(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last(d => !d.IsErased);

        private static DxfMText Words(CadCommandSession session) =>
            Dimension(session).DimBlock.OfType<DxfMText>().First(t => !t.IsErased);

        private static DxfDimension Level(CadCommandSession session, double length, double height)
        {
            Run(session, "DIMALIGNED", P(0, 0), P(length, 0), P(length / 2.0, height));
            return Dimension(session);
        }

        // The stretches of the dimension line, each as its two ends along x, in order.
        private static List<string> Along(CadCommandSession session, double height) =>
            Dimension(session)
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .Where(l => Math.Abs(l.StartPoint.Y - height) < 1E-6 && Math.Abs(l.EndPoint.Y - height) < 1E-6)
                .Select(l =>
                    Text(Math.Min(l.StartPoint.X, l.EndPoint.X)) + ".." + Text(Math.Max(l.StartPoint.X, l.EndPoint.X))
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        private static string Text(double value) =>
            (Math.Round(value, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);

        [Theory]
        // AutoCAD 2021, a closed filled arrowhead and None, 2.5 long: on a line of 3.8 the arrowhead stays in and the words
        // go past the line; on 8 both stay in, the words in the middle of what the arrowhead leaves.
        [InlineData(3.8, 9.20)]
        [InlineData(8.0, 5.25)]
        [InlineData(6.5, 3.25)]
        public void OneArrowheadThatTakesRoomWantsTheRoomOfOne(double length, double words)
        {
            CadCommandSession session = Drawing(("DIMSAH", 1), ("DIMBLK1", "."), ("DIMBLK2", "_NONE"));
            Level(session, length, 12);

            Assert.Equal(words, Words(session).Location.X, 2);
        }

        [Theory]
        // AutoCAD 2021 on a line of 70, the words put at x, the jog by Enter or at x (its middle).
        [InlineData(0, 6.0, null, 37.95)]
        [InlineData(0, 20.0, 24.0, 24.28)]
        [InlineData(0, 35.0, 35.0, 30.72)]
        [InlineData(0, 3.0, 24.0, null)]
        [InlineData(0, 6.0, -2.0, null)]
        [InlineData(0, 72.0, 75.0, null)]
        [InlineData(1, 10.0, null, 18.75)]
        [InlineData(1, -25.0, null, 51.25)]
        [InlineData(1, -25.0, 66.0, 65.63)]
        public void TheJogStandsBesideWordsPutByHandAsAutoCad(int tad, double words, double? jog, double? middle)
        {
            CadCommandSession session = Drawing(("DIMTAD", tad));
            DxfDimension made = Level(session, 70, 15);
            Run(session, "DIMTEDIT", new[] { made.Handle }, P(words, 15));
            Run(session, "DIMJOGLINE", new[] { made.Handle }, jog.HasValue ? (object)P(jog.Value, 15) : Enter);

            List<double> corners = Dimension(session)
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .SelectMany(l => new[] { l.StartPoint, l.EndPoint })
                .Where(p => Math.Abs(Math.Abs(p.Y - 15) - 1.875) < 1E-6)
                .Select(p => p.X)
                .ToList();

            if (middle.HasValue)
            {
                Assert.Equal(middle.Value, (corners.Min() + corners.Max()) / 2.0, 1);
            }
            else
            {
                Assert.Empty(corners);
            }
        }

        [Fact]
        public void ATickedJogIsKeptHalfItsHeightFromTheExtensionLine()
        {
            // AutoCAD 2021 (J093): _ARCHTICK takes no room, so a jog put before the first extension line starts on it.
            CadCommandSession session = Drawing(("DIMBLK", "_ARCHTICK"));
            DxfDimension made = Level(session, 96, 15);
            Run(session, "DIMJOGLINE", new[] { made.Handle }, P(-1, 15));

            Assert.DoesNotContain("0..2.5", Along(session, 15));
            Assert.Contains(Dimension(session).DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Math.Abs(l.StartPoint.X) < 1E-6
                && Math.Abs(l.StartPoint.Y - 15) < 1E-6
                && Math.Abs(l.EndPoint.X - 1.25) < 1E-6
            );
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void StretchTakesWordsAtTheirDefaultPlaceUnderDimTMove(int move)
        {
            // AutoCAD 2021 (W001, W002): a window on the words alone moves them, the line stays, and they are put by hand.
            CadCommandSession session = Drawing(("DIMTMOVE", move));
            Level(session, 60, 20);

            Run(session, "STRETCH", "C", P(29.7, 19.7), P(30.3, 20.3), Enter, P(0, 0), P(5, 6));

            DxfDimension now = Dimension(session);
            Assert.False(now.UsingDefaultTextPosition);
            Assert.Equal(35.0, now.TextPosition.X, 6);
            Assert.Equal(26.0, now.TextPosition.Y, 6);
            Assert.Equal(20.0, ((DxfAlignedDimension)now).DimLinePoint.Y, 6);
        }

        [Theory]
        [InlineData("ALIGNED")]
        [InlineData("level words")]
        public void AScaledDimensionIsDrawnAgain_ReadingWhatItMeasuresNow(string which)
        {
            // AutoCAD 2021: 60 scaled by a half reads 30, its extension lines 0.625 off its points as its style says.
            CadCommandSession session = which == "ALIGNED" ? Drawing() : Drawing(("DIMTIH", 1), ("DIMTOH", 1));
            DxfDimension made = Level(session, 60, 20);

            Run(session, "SCALE", new[] { made.Handle }, Enter, P(0, 0), "0.5");

            Assert.EndsWith("30", Words(session).Contents);
            Assert.Contains(Dimension(session).DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Math.Abs(l.StartPoint.Y - 0.625) < 1E-6 && Math.Abs(l.EndPoint.Y - 11.25) < 1E-6
            );
            Run(session, "UNDO", "1");
            Assert.EndsWith("60", Words(session).Contents);
            Run(session, "REDO");
            Assert.EndsWith("30", Words(session).Contents);
        }

        [Theory]
        [InlineData("EXPLODE")]
        [InlineData("XPLODE")]
        public void ThePartsOfAnExplodedDimensionAreOnItsLayer(string command)
        {
            CadCommandSession session = Drawing();
            Run(session, "-LAYER", "M", "Dims", Enter);
            DxfDimension made = Level(session, 60, 20);
            Assert.Equal("Dims", made.Layer);
            Run(session, "CLAYER", "0");

            if (command == "EXPLODE")
            {
                Run(session, command, new[] { made.Handle }, Enter);
            }
            else
            {
                Run(session, command, new[] { made.Handle }, Enter, "Inherit");
            }

            List<DxfEntity> parts = session.Document.ModelSpace.Block.Where(e => !e.IsErased).ToList();
            Assert.DoesNotContain(parts, e => e is DxfDimension);
            Assert.NotEmpty(parts);
            Assert.All(parts.Where(e => !(e is DxfDBPoint)), e => Assert.Equal("Dims", e.Layer));
        }

        [Theory]
        // AutoCAD 2021, "150.00°" over the arc of an angle of 150 degrees: between the rays from a radius of 6.6, past them
        // below it; the arrowheads in from 7.7.
        [InlineData(6.2, false, false)]
        [InlineData(6.8, true, false)]
        [InlineData(7.5, true, false)]
        [InlineData(7.8, true, true)]
        public void TheWordsOfAWideAngleFitByTheChordAlone(double radius, bool between, bool arrowsIn)
        {
            CadCommandSession session = Drawing(("DIMTAD", 1), ("DIMADEC", 2));
            GeoPoint2 Ray(double degrees, double out_) =>
                P(out_ * Math.Cos(degrees * Math.PI / 180.0), out_ * Math.Sin(degrees * Math.PI / 180.0));

            Run(
                session,
                "DIMANGULAR",
                Enter,
                P(0, 0),
                Ray(100, radius * 1.2),
                Ray(250, radius * 0.5),
                Ray(175, radius)
            );

            DxfMText words = Words(session);
            double at = Math.Atan2(words.Location.Y, words.Location.X) * 180.0 / Math.PI;
            Assert.Equal(between, Math.Abs(Math.Abs(at) - 175.0) < 1.0);
            // With its arrowheads in the arc is drawn in one piece.
            Assert.Equal(arrowsIn, Dimension(session).DimBlock.OfType<DxfArc>().Count(a => !a.IsErased) == 1);
        }

        [Fact]
        public void TheExtensionLineOfAnAngleSmallerThanDimExeRunsPastTheVertex()
        {
            // AutoCAD 2021, DIMSCALE 20: an arc 15 from the vertex has its first extension line from 12.5 short of the point
            // 80 out to 25 past the arc, 10 beyond the vertex.
            CadCommandSession session = Drawing(("DIMSCALE", 20));

            Run(session, "DIMANGULAR", Enter, P(0, 0), P(80, 0), P(-40, 69.282032), P(7.5, 12.990381));

            Assert.Contains(Dimension(session).DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Math.Abs(l.StartPoint.X - 67.5) < 1E-6 && Math.Abs(l.EndPoint.X + 10) < 1E-6
            );
        }

        [Fact]
        public void WordsPutByHandGoWithTheLineTheirDimensionMeasures()
        {
            // AutoCAD 2021, a line from (14.838, 16.41) to (55.9466, 16.41) measured along x and turned 137 degrees alone:
            // words put by hand inside it keep their share of the way from its middle, 47.47 going to 8.64.
            CadCommandSession session = Drawing(("DIMASSOC", 2));
            Run(session, "LINE", P(14.838, 16.41), P(55.9466, 16.41), Enter);
            string line = session.Document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            Run(session, "DIMLINEAR", Enter, new[] { line }, "R", "0", P(35.3923, 7.7743));
            Run(session, "DIMTEDIT", new[] { Dimension(session).Handle }, P(47.4714, 9.8136));

            Run(session, "ROTATE", new[] { line }, Enter, P(14.838, 16.41), "137");

            Assert.Equal(8.64, Dimension(session).TextPosition.X, 2);
            Run(session, "UNDO", "1");
            Assert.Equal(47.4714, Dimension(session).TextPosition.X, 2);
        }
    }
}
