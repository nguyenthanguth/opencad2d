using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021 writes into a dimension's block, read from its own with accoreconsole: the colour, linetype and
    /// lineweight of every part, the alignment code of the words, and the words put by hand of a radius and of an aligned
    /// dimension. The drawings here have no fonts, so words are measured 0.7 of their height a letter: "50.00" 2.5 high is
    /// 8.75 wide, as AutoCAD measures it with txt.shx.
    /// </summary>
    public class DimensionPictureAcadTests
    {
        private const double Gap = 0.625;

        private static CadCommandSession Metric(Action<DxfDimStyleTableRecord> set = null)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = Gap;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimdec = 2;
            style.Dimtad = 1;
            style.Dimtih = true;
            style.Dimtoh = true;
            style.Dimtofl = false;
            style.Dimatfit = 3;
            style.Dimzin = 0;
            style.Dimtolj = 1;
            style.Dimcen = 2.5;
            set?.Invoke(style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension Made(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static List<DxfEntity> Parts(DxfDimension dimension) =>
            dimension.DimBlock.Where(e => !e.IsErased).ToList();

        private static DxfMText Words(DxfDimension dimension) => Parts(dimension).OfType<DxfMText>().Single();

        private static bool HasLine(DxfDimension dimension, double x1, double y1, double x2, double y2) =>
            Parts(dimension)
                .OfType<DxfLine>()
                .Any(l =>
                    Apart(l.StartPoint, x1, y1) < 1E-3 && Apart(l.EndPoint, x2, y2) < 1E-3
                    || Apart(l.StartPoint, x2, y2) < 1E-3 && Apart(l.EndPoint, x1, y1) < 1E-3
                );

        private static double Apart(GeoPoint3 point, double x, double y) =>
            Math.Sqrt((point.X - x) * (point.X - x) + (point.Y - y) * (point.Y - y));

        private static void At(double x, double y, GeoPoint3 point) =>
            Assert.True(Apart(point, x, y) < 1E-3, $"({x}, {y}) expected, ({point.X}, {point.Y}) found");

        private static void Set(CadCommandSession session, DxfDimension dimension, string row, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(session.Document, new[] { dimension.Handle }, row, value);
            Assert.True(result.Succeeded);
        }

        // ------------------------------------------------------------------ the properties of the parts

        [Fact]
        public void WithTheColoursByBlock_EveryPartIsByBlock_AndTheWordsBeginWithTheAlignmentCode()
        {
            CadCommandSession session = Metric();

            Run(session, "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));

            DxfDimension dimension = Made(session);
            Assert.All(Parts(dimension), part => Assert.True(part.Color.IsByBlock, part.GetType().Name));
            Assert.All(Parts(dimension).OfType<DxfLine>(), line =>
                Assert.Equal(DxfLineWeight.ByBlock, line.LineWeight)
            );
            Assert.All(Parts(dimension).OfType<DxfSolid>(), solid =>
                Assert.Equal(DxfLineWeight.ByLayer, solid.LineWeight)
            );
            Assert.Equal("\\A1;60.00", Words(dimension).Contents);
        }

        [Fact]
        public void WithTheColoursAndLineweightsByLayer_TheLinesAreByLayer_AndThePointsStayByBlock()
        {
            CadCommandSession session = Metric(s =>
            {
                s.Dimclrd = DxfColor.ByLayer;
                s.Dimclre = DxfColor.ByLayer;
                s.Dimclrt = DxfColor.ByLayer;
                s.Dimlwd = DxfLineWeight.ByLayer;
                s.Dimlwe = DxfLineWeight.ByLayer;
            });

            Run(session, "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));

            DxfDimension dimension = Made(session);

            foreach (DxfEntity part in Parts(dimension))
            {
                Assert.Equal(part is DxfDBPoint, part.Color.IsByBlock);
                Assert.Equal(!(part is DxfDBPoint), part.Color.IsByLayer);
                Assert.Equal(DxfLineWeight.ByLayer, part.LineWeight);
            }
        }

        [Fact]
        public void ARedrawnDimension_KeepsTheColourAndLineweightOfTheStyleOnItsParts()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));
            DxfDimension dimension = Made(session);

            Set(session, dimension, "Arrow size", "3");

            Assert.All(Parts(dimension), part => Assert.True(part.Color.IsByBlock, part.GetType().Name));
            Assert.All(Parts(dimension).OfType<DxfLine>(), line =>
                Assert.Equal(DxfLineWeight.ByBlock, line.LineWeight)
            );
        }

        [Fact]
        public void TheTicksOfDimtsz_AreLinesOfTheLinetypeByLayer()
        {
            CadCommandSession session = Metric(s => s.Dimtsz = 1.5);

            Run(session, "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));

            Assert.All(Parts(Made(session)).OfType<DxfLine>(), line =>
                Assert.Equal("ByLayer", line.Linetype, ignoreCase: true)
            );
        }

        [Fact]
        public void AnExplodedDimension_GivesItsPartsItsLayerAndColour()
        {
            CadCommandSession session = Metric();
            session.Document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Blue" });
            session.Document.Database.Clayer = "Blue";
            Run(session, "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));
            DxfDimension dimension = Made(session);
            dimension.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            session.Document.Selection.Set(new[] { dimension.Handle });

            Run(session, "EXPLODE");

            List<DxfEntity> parts = session.Document.ModelSpace.Block.Where(e => !e.IsErased).ToList();
            Assert.Equal(6, parts.Count);
            Assert.All(parts, part =>
            {
                Assert.Equal("Blue", part.Layer);
                Assert.Equal(1, part.Color.ColorIndex);
                Assert.Equal(DxfLineWeight.ByLayer, part.LineWeight);
            });
        }

        [Fact]
        public void WithDimtolj0_TheWordsHaveNoAlignmentCode()
        {
            CadCommandSession session = Metric(s => s.Dimtolj = 0);

            Run(session, "DIMLINEAR", P(0, 0), P(60, 10), P(30, 30));

            Assert.Equal("60.00", Words(Made(session)).Contents);
        }

        // ------------------------------------------------------------------ a radius with words put by hand

        /// <summary>A radius of 15 about (50, 40) with its line put at (80, 55): its landing starts there.</summary>
        private static DxfDimension PutRadius(out CadCommandSession session)
        {
            session = Metric();
            session.Document.ModelSpace.Block.AppendEntity(
                new DxfCircle(new GeoPoint3(50, 40, 0), new GeoVector3(0, 0, 1), 15.0)
            );
            Run(session, "DIMRADIUS", P(65, 40), P(80, 55));
            return Made(session);
        }

        private static double WordsAlong(double height) => 80 + Gap + 6 * 0.7 * height / 2.0;

        [Theory]
        [InlineData("Text height", "5", 5.0)]
        [InlineData("Arrow size", "5", 2.5)]
        public void ARadiusWithPutWords_KeepsTheStartOfItsLanding_WhenItsSizesChange(
            string row,
            string value,
            double height
        )
        {
            DxfDimension dimension = PutRadius(out CadCommandSession session);
            At(WordsAlong(2.5), 55, dimension.TextPosition);

            Set(session, dimension, row, value);

            At(WordsAlong(height), 55, dimension.TextPosition);
            At(WordsAlong(height), 55 + Gap + height / 2.0, Words(dimension).Location);
            Assert.True(HasLine(dimension, 80, 55, 80 + 6 * 0.7 * height + Gap, 55), "the landing from (80, 55)");
        }

        [Fact]
        public void ARadiusWithPutWords_TurnedByTextRotation_StandsPastALandingAnArrowheadLong()
        {
            DxfDimension dimension = PutRadius(out CadCommandSession session);

            Set(session, dimension, "Text rotation", "30");

            Assert.True(HasLine(dimension, 80, 55, 82.5, 55), "the landing an arrowhead long");
            At(2.5 + WordsAlong(2.5), 55, Words(dimension).Location);
            At(2.5 + WordsAlong(2.5), 55, dimension.TextPosition);
        }

        /// <summary>"R15.00" 2.5 high is 10.5 wide: put at (100, 55) by hand, 20 along its landing from (80, 55).</summary>
        private static DxfDimension PulledRadius(out CadCommandSession session)
        {
            DxfDimension dimension = PutRadius(out session);
            Set(session, dimension, "Text position X", "100");
            At(100, 55, dimension.TextPosition);
            return dimension;
        }

        [Theory]
        [InlineData("Precision", "0.00", 2.5)]
        [InlineData("Text height", "5", 5.0)]
        [InlineData("Text height", "1.8", 1.8)]
        public void ARadiusWithWordsPulledOut_KeepsTheirPoint_AndRunsItsLandingToThem(
            string row,
            string value,
            double height
        )
        {
            DxfDimension dimension = PulledRadius(out CadCommandSession session);

            Set(session, dimension, row, value);

            At(100, 55, dimension.TextPosition);
            At(100, 55 + Gap + height / 2.0, Words(dimension).Location);
            Assert.True(HasLine(dimension, 80, 55, 100 + 6 * 0.7 * height / 2.0, 55), "the landing run out to them");
        }

        /// <summary>
        /// Words dragged by their grip, as AutoCAD 2021 records them (MoveGripPointsAt). Level words under DIMTOH end their
        /// landing at the dragged point: their own point is a gap and half their width beyond it, goes out further for a
        /// greater height and does not come back. With DIMTOH off, words along the line keep the dragged point; put inside
        /// the circle they are level (DIMTIH), an arrowhead further out.
        /// </summary>
        [Theory]
        // DIMTOH, the grip's place, then group 11 after the grip, after height 5 and after heights 4 and 2.5.
        [InlineData(true, 117, 64, 122.875, 64, 128.125, 64, 128.125, 64)]
        [InlineData(true, -17, 64, -22.875, 64, -28.125, 64, -28.125, 64)]
        [InlineData(false, 117, 64, 117, 64, 117, 64, 117, 64)]
        [InlineData(false, 100, 90, 100, 90, 100, 90, 100, 90)]
        // Height 4 then turns these along the line in AutoCAD 2021 (to 48.02, 38.02); not done here.
        [InlineData(false, 55, 45, 46.625, 45, 41.375, 45, double.NaN, double.NaN)]
        public void ARadiusWithWordsDraggedByTheirGrip_RecordsThemAsAutoCad_AndKeepsThemThere(
            bool dimtoh,
            double x,
            double y,
            double gripX,
            double gripY,
            double tallX,
            double tallY,
            double afterX,
            double afterY
        )
        {
            DxfDimension dimension = PulledRadius(out CadCommandSession session);
            dimension.Dimtoh = dimtoh;
            Assert.True(session.Document.GripDrag(dimension.Handle, 2, P(x, y)).Succeeded);
            At(gripX, gripY, dimension.TextPosition);

            foreach (string height in new[] { "5", "5" })
            {
                Set(session, dimension, "Text height", height);

                At(tallX, tallY, dimension.TextPosition);
            }

            foreach (string height in new[] { "4", "4", "2.5" })
            {
                if (!double.IsNaN(afterX))
                {
                    Set(session, dimension, "Text height", height);

                    At(afterX, afterY, dimension.TextPosition);
                }
            }
        }

        [Fact]
        public void ARadiusWhoseWordsMovedOutForTheirHeight_KeepsThemThere_WhenItIsSetBack()
        {
            DxfDimension dimension = PutRadius(out CadCommandSession session);

            Set(session, dimension, "Text height", "5");
            Set(session, dimension, "Text height", "2.5");

            // AutoCAD 2021 moves the words out for the height and does not bring them back.
            At(WordsAlong(5), 55, dimension.TextPosition);
            Assert.True(HasLine(dimension, 80, 55, WordsAlong(5) + 5.25, 55), "the landing to the words");
        }

        [Fact]
        public void ARadiusWithWordsPulledOut_TurnedByTextRotation_KeepsTheirPoint_ItsLandingShortOfThem()
        {
            DxfDimension dimension = PulledRadius(out CadCommandSession session);

            Set(session, dimension, "Text rotation", "30");

            At(100, 55, dimension.TextPosition);
            At(100, 55, Words(dimension).Location);
            Assert.True(HasLine(dimension, 80, 55, 100 - Gap - 5.25, 55), "the landing up to the turned words");
        }

        [Fact]
        public void ARadiusWithWordsPulledOut_TurnedAlongItsLine_KeepsTheirPoint()
        {
            DxfDimension dimension = PulledRadius(out CadCommandSession session);

            Set(session, dimension, "Text outside align", "Off");

            Assert.NotEqual(0.0, Words(dimension).Rotation, 3);
            At(100, 55, dimension.TextPosition);
        }

        // ------------------------------------------------------------------ words moved free of an aligned dimension

        [Theory]
        // DIMTIH levels words between the extension lines and nearer the line than DIMGAP, half their height and DIMEXE
        // (3.125) or an arrowhead; DIMTOH all the others.
        [InlineData(true, 25, 2, true)]
        [InlineData(true, 25, 3, true)]
        [InlineData(true, 25, -3, true)]
        [InlineData(true, 25, 3.25, false)]
        [InlineData(true, 25, 20, false)]
        [InlineData(true, 25, -6, false)]
        [InlineData(true, -2, 1, false)]
        [InlineData(false, 25, 2, false)]
        [InlineData(false, 25, 6, true)]
        [InlineData(false, -2, 1, true)]
        public void WordsMovedFreeOfADimension_AreLevelledByDimtihNearIt_ElseByDimtoh(
            bool inside,
            double along,
            double off,
            bool level
        )
        {
            CadCommandSession session = Metric(s =>
            {
                s.Dimtmove = 2;
                s.Dimtih = inside;
                s.Dimtoh = !inside;
            });
            Run(session, "DIMALIGNED", P(0, 0), P(40, 30), P(-9, 12));
            DxfDimension dimension = Made(session);

            Run(
                session,
                "DIMTEDIT",
                new[] { dimension.Handle },
                P(-9 + along * 0.8 - off * 0.6, 12 + along * 0.6 + off * 0.8)
            );

            Assert.Equal(level ? 0.0 : Math.Atan2(3, 4), Words(dimension).Rotation, 6);
        }

        [Fact]
        public void TheLandingUnderBoxedWords_EndsAGapPastThem()
        {
            CadCommandSession session = Metric(s => s.Dimgap = -Gap);
            Run(session, "DIMALIGNED", P(80, 0), P(120, 30), P(90, 30));
            DxfDimension dimension = Made(session);

            Set(session, dimension, "Text position X", "170");

            Assert.True(HasLine(dimension, 165, 29.4, 174.375, 29.4), "the landing");
        }

        // ------------------------------------------------------------------ an aligned dimension with words put by hand

        [Fact]
        public void LevelWordsPutPastAnAlignedDimension_StandOnALanding_AndTheLineRunsThroughItsStart()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMALIGNED", P(80, 0), P(120, 30), P(90, 30));
            var dimension = (DxfAlignedDimension)Made(session);

            Set(session, dimension, "Text position X", "170");

            // AutoCAD 2021: the landing from (165, 29.4) to (174.375, 29.4), the line through (136.488, 8.016).
            At(170, 29.4, dimension.TextPosition);
            At(136.488, 8.016, dimension.DimLinePoint);
            At(170, 31.275, Words(dimension).Location);
            Assert.Equal(0.0, Words(dimension).Rotation, 9);
            Assert.True(HasLine(dimension, 136.488, 8.016, 165, 29.4), "the line run on to the landing");
            Assert.True(HasLine(dimension, 165, 29.4, 174.375, 29.4), "the landing");
        }

        [Fact]
        public void LevelWordsPutPastAnAlignedDimension_MoveItsLine_AndNotThemselves_WhenTheirHeightChanges()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMALIGNED", P(80, 0), P(120, 30), P(90, 30));
            var dimension = (DxfAlignedDimension)Made(session);
            Set(session, dimension, "Text position X", "170");

            Set(session, dimension, "Text height", "5");

            // The words' point stays; the landing starts DIMGAP and half of 17.5 before it.
            At(170, 29.4, dimension.TextPosition);
            Assert.True(HasLine(dimension, 160.625, 29.4, 178.75, 29.4), "the landing of 5 high words");
            At(134.913, 10.116, dimension.DimLinePoint);
        }
    }
}
