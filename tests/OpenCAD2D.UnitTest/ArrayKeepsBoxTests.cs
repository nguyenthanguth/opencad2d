using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ARRAYRECT sizes its columns and rows by the box of the objects and takes the middle of it for the base point of an
    /// associative array. The box of 1 000 INSERTs took 5.6 s to find, and was found again at the end of the command for the
    /// base point (11.4 s the command took with it, 8.2 s without): now the box found when the command starts is the one the
    /// base point is taken from. Here the array comes out as it did, bit for bit, the base point and the spacings those of
    /// the boxes <c>GeometricExtents</c> gives, over INSERTs of text, arcs, attributes and nested blocks, turned and scaled
    /// unevenly. Two tests read the process's log through its writer, so the class runs alone in the serial collection,
    /// never beside another test that swaps the log's writer.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ArrayKeepsBoxTests
    {
        private const double Degree = Math.PI / 180.0;

        /// <summary>The INSERTs: of lines, of arcs and circles, of text, of an attribute, of a block of a block; turned, scaled unevenly or mirrored.</summary>
        private static CadDocument Inserts(out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");
            DxfBlockTableRecord lines = Block(database, "LINES");
            lines.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 10, 0)));
            lines.AppendEntity(new DxfLine(new GeoPoint3(30, 10, 0), new GeoPoint3(25, 40, 0)));
            DxfBlockTableRecord arcs = Block(database, "ARCS");
            arcs.AppendEntity(
                new DxfArc(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 20.0, 20.0 * Degree, 140.0 * Degree)
            );
            arcs.AppendEntity(new DxfCircle(new GeoPoint3(30, 5, 0), new GeoVector3(0, 0, 1), 7.5));
            DxfBlockTableRecord words = Block(database, "WORDS");
            words.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    TextString = "Abc 123",
                    Height = 4.0,
                }
            );
            words.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(10, 20, 0),
                    Contents = "Two\\Plines",
                    TextHeight = 3.0,
                }
            );
            DxfBlockTableRecord tagged = Block(database, "TAGGED");
            tagged.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var definition = new DxfAttributeDefinition(new GeoPoint3(2, 6, 0), "A", "TAG", "Tag", null);
            definition.Height = 3.0;
            tagged.AppendEntity(definition);
            DxfBlockTableRecord nested = Block(database, "NESTED");
            var inner = new DxfBlockReference(new GeoPoint3(5, 5, 0), arcs) { Rotation = 25.0 * Degree };
            nested.AppendEntity(inner);
            nested.AppendEntity(new DxfBlockReference(new GeoPoint3(-20, 0, 0), lines));

            var made = new List<DxfBlockReference>();
            var places = new[]
            {
                (lines, 100.0, 0.0, 0.0, 1.0, 1.0),
                (arcs, 200.0, 0.0, 33.0, 1.0, 1.0),
                (words, 300.0, 0.0, 0.0, 2.0, 0.5),
                (words, 400.0, 0.0, 71.0, 1.5, 1.5),
                (tagged, 500.0, 0.0, 12.0, 1.0, 1.0),
                (nested, 600.0, 0.0, 45.0, 1.0, 3.0),
                (nested, 700.0, 100.0, 0.0, -1.0, 1.0),
                (lines, 800.0, 100.0, 90.0, -2.0, 0.7),
            };

            foreach ((DxfBlockTableRecord block, double x, double y, double turn, double sx, double sy) in places)
            {
                var insert = new DxfBlockReference(new GeoPoint3(x, y, 0), block);
                database.ModelSpace.AppendEntity(insert);
                insert.ScaleFactors = new GeoVector3(sx, sy, 1.0);
                insert.Rotation = turn * Degree;

                if (block == tagged)
                {
                    var value = new DxfAttributeReference();
                    value.SetAttributeFromBlock(definition, insert.BlockTransform);
                    value.TextString = "T-1";
                    insert.AttributeCollection.AppendAttribute(value);
                }

                made.Add(insert);
            }

            handles = made.Select(i => i.Handle).ToList();
            return CadDocument.From(database, "inserts.dxf");
        }

        private static DxfBlockTableRecord Block(DxfDatabase database, string name)
        {
            var block = new DxfBlockTableRecord { Name = name };
            database.BlockTable.Add(block);
            return block;
        }

        /// <summary>The box of the objects as the command finds it from the first: those with none left out.</summary>
        private static GeoAabb3 Box(CadDocument document, IEnumerable<string> handles)
        {
            GeoAabb3 box = GeoAabb3.Empty;

            foreach (string handle in handles)
            {
                try
                {
                    GeoAabb3 one = document.FindEntity(handle).GeometricExtents;
                    box = box.IsEmpty ? one : box.Union(one);
                }
                catch (InvalidOperationException) { }
            }

            return box;
        }

        private static DxfBlockReference TheInsert(CadDocument document, IEnumerable<string> arrayed) =>
            Assert.Single(All<DxfBlockReference>(document.ModelSpace), i => !arrayed.Contains(i.Handle));

        private static CadAssocArray TheArray(CadDocument document, DxfBlockReference insert)
        {
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return CadArrays.ReadArray(document, record, out _);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        [InlineData(5)]
        [InlineData(7)]
        public void AnAssociativeArrayOfInserts_TakesItsBaseAndSpacingsFromTheBoxOfTheirGeometricExtents(int count)
        {
            CadDocument document = Inserts(out List<string> all);
            List<string> chosen = count == 0 ? all : all.Take(count).ToList();
            GeoAabb3 box = Box(document, chosen);

            Run(
                Session(document),
                "ARRAYRECT",
                chosen.ToArray(),
                Enter,
                "COL",
                "3",
                Enter,
                "R",
                "2",
                Enter,
                Enter,
                Enter
            );

            DxfBlockReference insert = TheInsert(document, all);
            CadAssocArray array = TheArray(document, insert);
            Assert.Equal((box.Min.X + box.Max.X) / 2.0, insert.Position.X);
            Assert.Equal((box.Min.Y + box.Max.Y) / 2.0, insert.Position.Y);
            Assert.Equal((box.Min.Z + box.Max.Z) / 2.0, insert.Position.Z);
            Assert.Equal(1.5 * (box.Max.X - box.Min.X), array.ColumnSpacing);
            Assert.Equal(1.5 * (box.Max.Y - box.Min.Y), array.RowSpacing);
            Assert.Equal(3, array.Columns);
            Assert.Equal(2, array.Rows);
        }

        [Fact]
        public void AnArrayOfInserts_NotAssociative_PutsEachCopyOneSpacingAlongFromTheBoxOfTheirGeometricExtents()
        {
            CadDocument document = Inserts(out List<string> all);
            List<string> chosen = all.Take(5).ToList();
            GeoAabb3 box = Box(document, chosen);
            double across = 1.5 * (box.Max.X - box.Min.X);
            double up = 1.5 * (box.Max.Y - box.Min.Y);
            List<GeoPoint3> was = chosen.Select(h => ((DxfBlockReference)document.FindEntity(h)).Position).ToList();

            Run(
                Session(document),
                "ARRAYRECT",
                chosen.ToArray(),
                Enter,
                "AS",
                "N",
                "COL",
                "2",
                Enter,
                "R",
                "2",
                Enter,
                Enter,
                Enter
            );

            List<DxfBlockReference> made = All<DxfBlockReference>(document.ModelSpace);
            Assert.Equal(all.Count + 5 * 3, made.Count);

            foreach (DxfBlockReference insert in made.Skip(all.Count))
            {
                GeoPoint3 first = was[0];
                bool placed = was.Any(p =>
                    (Math.Abs(insert.Position.X - (p.X + across)) <= 1E-9 && Math.Abs(insert.Position.Y - p.Y) <= 1E-9)
                    || (Math.Abs(insert.Position.X - p.X) <= 1E-9 && Math.Abs(insert.Position.Y - (p.Y + up)) <= 1E-9)
                    || (
                        Math.Abs(insert.Position.X - (p.X + across)) <= 1E-9
                        && Math.Abs(insert.Position.Y - (p.Y + up)) <= 1E-9
                    )
                );
                Assert.True(placed, "the copy at " + insert.Position + " of the first at " + first);
            }
        }

        /// <summary>How many times ARRAYRECT of three INSERTs and an INSERT with no box says it leaves the last out, once for each time it finds the box of the objects.</summary>
        private static int TimesTheBoxWasFound(bool associative)
        {
            CadDocument document = Inserts(out List<string> all);
            DxfBlockTableRecord empty = Block(document.Database, "EMPTY");
            var hollow = new DxfBlockReference(new GeoPoint3(900, 0, 0), empty);
            document.Database.ModelSpace.AppendEntity(hollow);
            List<string> chosen = all.Take(3).Concat(new[] { hollow.Handle }).ToList();
            string said = "ARRAY: the box of " + hollow.Handle + " is left out";
            int left = 0;
            Action<GeometryHelperLogLevel, string, Exception> before = GeometryHelperLog.Writer;
            GeometryHelperLog.Writer = (level, text, exception) =>
            {
                if (text.StartsWith(said, StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref left);
                }

                before?.Invoke(level, text, exception);
            };

            try
            {
                CadCommandSession session = Session(document);
                Run(session, "ARRAYRECT", chosen.ToArray(), Enter);

                if (!associative)
                {
                    Run(session, "AS", "N");
                }

                Run(session, "COL", "3", Enter, "R", "2", Enter, Enter, Enter);
                Assert.False(session.IsRunning);
            }
            finally
            {
                GeometryHelperLog.Writer = before;
            }

            return left;
        }

        [Fact]
        public void TheBoxOfTheObjectsOfAnAssociativeArray_IsFoundOnce_AndTheBaseTakenFromIt()
        {
            Assert.Equal(1, TimesTheBoxWasFound(associative: true));
        }

        [Fact]
        public void TheBoxOfTheObjectsOfAnArrayOfCopies_IsFoundOnce()
        {
            Assert.Equal(1, TimesTheBoxWasFound(associative: false));
        }

        [Fact]
        public void TheBoxOfAnInsertTheDisplayDraws_IsNotAlwaysItsGeometricExtents()
        {
            // Why the box is not taken from the display list: what is drawn of a turned INSERT of text, arcs or an attribute is
            // not in the same box to the last digit, so that the base point of an array would move.
            CadDocument document = Inserts(out List<string> all);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            int differing = 0;

            foreach (string handle in all)
            {
                GeoAabb3 geometric = document.FindEntity(handle).GeometricExtents;
                DisplayBox drawn = DisplayBox.Empty;

                foreach (DisplayItem2 item in list.Items.Where(i => i.Handle == handle))
                {
                    drawn = drawn.IsEmpty ? item.Bounds : drawn.Union(item.Bounds);
                }

                if (
                    drawn.MinX != geometric.Min.X
                    || drawn.MinY != geometric.Min.Y
                    || drawn.MaxX != geometric.Max.X
                    || drawn.MaxY != geometric.Max.Y
                )
                {
                    differing++;
                }
            }

            Assert.True(differing > 0);
        }
    }
}
