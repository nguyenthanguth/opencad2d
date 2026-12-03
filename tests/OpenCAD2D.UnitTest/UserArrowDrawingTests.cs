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
    /// A dimension and a multileader whose arrow is a block of the drawing (a user arrow, as "User Arrow..." of the style dialogs
    /// sets): the block drawn at the arrow's tip, scaled by the arrow size and turned along the line, as AutoCAD 2021 draws it
    /// (an INSERT of the block), in the drawing and in the samples of the style dialogs.
    /// </summary>
    public class UserArrowDrawingTests
    {
        /// <summary>A block V of an open arrow one unit long, tip at the origin, its body towards -X: two lines.</summary>
        private static DxfBlockTableRecord AddV(DxfDatabase database)
        {
            var block = new DxfBlockTableRecord { Name = "V", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(-1, 0.2, 0), new GeoPoint3(0, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(-1, -0.2, 0), new GeoPoint3(0, 0, 0)));
            return block;
        }

        private static List<DxfBlockReference> Inserts(IEnumerable<DxfEntity> entities) =>
            entities.OfType<DxfBlockReference>().Where(i => !i.IsErased && i.Name == "V").ToList();

        private static double Turned(double angle, double expected) =>
            Math.Abs(Math.IEEERemainder(angle - expected, 2.0 * Math.PI));

        [Fact]
        public void ADimensionWhoseArrowIsAUserBlock_DrawsTheBlockAtEachTip_ScaledByTheArrowSize_AndTurnedToPointTheWay()
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;
            DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
            style.Dimasz = 2.5;
            style.Dimtad = 1;
            style.Dimblk = AddV(database);
            StandardCurrent(database);

            Run(Session(document), "DLI", P(0, 0), P(100, 0), P(50, -20));

            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last();
            List<DxfBlockReference> inserts = Inserts(dimension.DimBlock);
            Assert.Equal(2, inserts.Count);
            Assert.DoesNotContain(dimension.DimBlock, e => e is DxfSolid && !e.IsErased);

            // Tips at the ends of the dimension line, the block's -X side running in along it: the first arrow points left, the
            // second right.
            DxfBlockReference first = inserts.Single(i => i.Position.X < 50);
            DxfBlockReference second = inserts.Single(i => i.Position.X > 50);
            Assert.Equal(new GeoPoint3(0, -20, 0), first.Position);
            Assert.Equal(new GeoPoint3(100, -20, 0), second.Position);
            Assert.Equal(new GeoVector3(2.5, 2.5, 2.5), first.ScaleFactors);
            Assert.Equal(new GeoVector3(2.5, 2.5, 2.5), second.ScaleFactors);
            // As stored, from 0 up to a full turn as AutoCAD writes it: 180, not -180.
            Assert.Equal(Math.PI, first.Rotation, 9);
            Assert.Equal(0.0, second.Rotation, 9);

            // The dimension line starts at the back of each arrow, 2.5 in from its tip, as for AutoCAD's own arrowheads.
            DxfLine line = Assert.Single(dimension.DimBlock.OfType<DxfLine>(), l =>
                !l.IsErased && Math.Abs(l.StartPoint.Y + 20) < 1E-9 && Math.Abs(l.EndPoint.Y + 20) < 1E-9
            );
            Assert.Equal(2.5, Math.Min(line.StartPoint.X, line.EndPoint.X), 9);
            Assert.Equal(97.5, Math.Max(line.StartPoint.X, line.EndPoint.X), 9);
        }

        [Fact]
        public void TheTurnOfAUserArrowInAnAlignedDimension_IsStoredFromZeroUpToAFullTurn()
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;
            database.DimStyleTable["Standard"].Dimblk = AddV(database);
            StandardCurrent(database);

            Run(Session(document), "DAL", P(0, 0), P(30, 40), P(35, 10));

            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last();
            List<DxfBlockReference> inserts = Inserts(dimension.DimBlock);
            Assert.Equal(2, inserts.Count);

            // The line runs at atan2(40, 30) = 0.927295; the first arrow points back along it, 4.068888 and not -2.214297.
            double along = Math.Atan2(40, 30);
            Assert.Contains(inserts, i => Math.Abs(i.Rotation - (along + Math.PI)) < 1E-9);
            Assert.Contains(inserts, i => Math.Abs(i.Rotation - along) < 1E-9);
            Assert.All(inserts, i => Assert.InRange(i.Rotation, 0.0, 2.0 * Math.PI - 1E-12));
        }

        [Fact]
        public void AMultileaderWhoseArrowIsAUserBlock_DrawsTheBlockAtTheArrow_ScaledByTheArrowSizeAndTurnedAlongTheLine()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfBlockTableRecord block = AddV(document.Database);
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), "B-12");

            DxfMLeader mleader = document.ModelSpace.Block.OfType<DxfMLeader>().Single();
            mleader.ArrowSymbol = block;
            mleader.ArrowSize = 4;
            DxfBlockReference insert = Assert.Single(Inserts(mleader.Explode()));

            // At the arrow's point, 4 big, its body towards the landing: turned half a turn from the line's way, 33.69 degrees.
            Assert.Equal(new GeoPoint3(0, 0, 0), insert.Position);
            Assert.Equal(new GeoVector3(4, 4, 4), insert.ScaleFactors);
            Assert.True(Turned(insert.Rotation, Math.Atan2(20, 30) + Math.PI) < 1E-6);
        }

        [Fact]
        public void TheSampleDimensionsOfTheStyleDialog_DrawAUserArrowFromTheDrawingEdited()
        {
            CadDocument document = Blank();
            AddV(document.Database);
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable["Standard"]
            );
            values["Dimblk"] = "V";
            values["Dimblk1"] = "V";
            values["Dimblk2"] = "V";
            string before = document.Database.ToText();

            DxfDatabase sample = CadDimStyleEditor.Samples(document.Database, values);

            Assert.True(sample.BlockTable.Has("V"));
            Assert.Equal(2, sample.BlockTable["V"].OfType<DxfLine>().Count());
            Assert.Contains(sample.ModelSpace.OfType<DxfDimension>(), d => Inserts(d.DimBlock).Count > 0);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TheSampleMultileaderOfTheStyleDialog_DrawsAUserArrowFromTheDrawingEdited()
        {
            CadDocument document = BlankWithMLeaderStyle();
            AddV(document.Database);
            var settings = new CadMLeaderStyleSettings { Arrowhead = "V", ArrowSize = 4 };
            string before = document.Database.ToText();

            DxfDatabase sample = CadMLeaderStyleEditor.Sample(document.Database, settings);

            DxfMLeader mleader = sample.ModelSpace.OfType<DxfMLeader>().Single();
            Assert.Equal("V", mleader.ArrowSymbol?.Name);
            DxfBlockReference insert = Assert.Single(Inserts(mleader.Explode()));
            Assert.Equal(new GeoVector3(4, 4, 4), insert.ScaleFactors);
            Assert.Equal(before, document.Database.ToText());
        }
    }
}
