using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// "L" (Last) at "Select objects:", <c>(ssget "L")</c> and the L of entsel: the last selectable object made is the one of
    /// the highest handle that is not erased, not on a layer that is off or frozen, and not paper viewport 1. Each ask walked
    /// every entity of the space and read the handle of each as a hex number, so that a loop of 200 objects made, each asked for
    /// with <c>(ssget "L")</c>, on a drawing of 30 000 lines walked 6 million entities. The handles of the space are now kept in the
    /// order of their value from one ask to the next, objects added to the end of the space put in as they come, and the one
    /// asked takes the first of them that qualifies.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp10SelectLastSpeedTests : IDisposable
    {
        private const int Lines = 30000;
        private const int Steps = 200;

        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>What the walk of every entity gave: the highest handle of an entity not erased, on a layer on and thawed, and not paper viewport 1.</summary>
        private static string Walked(CadDocument document)
        {
            DxfLayerTable layers = document.Database.LayerTable;
            string last = null;
            ulong highest = 0;

            foreach (DxfEntity entity in document.WorkingSpace.Block)
            {
                if (
                    entity.IsErased
                    || string.IsNullOrEmpty(entity.Handle)
                    || (entity is DxfViewport v && v.Number == 1)
                )
                {
                    continue;
                }

                string layer = entity.Layer;

                if (
                    !string.IsNullOrEmpty(layer)
                    && layers.Has(layer)
                    && (layers[layer].IsOff || layers[layer].IsFrozen)
                )
                {
                    continue;
                }

                ulong value = ulong.Parse(entity.Handle, System.Globalization.NumberStyles.HexNumber);

                if (last == null || value > highest)
                {
                    last = entity.Handle;
                    highest = value;
                }
            }

            return last;
        }

        private static CadDocument Drawn(int lines, out List<DxfLine> made)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });
            made = new List<DxfLine>(lines);

            for (int i = 0; i < lines; i++)
            {
                var line = new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0))
                {
                    Layer = i % 3 == 0 ? "A" : "0",
                };
                db.ModelSpace.AppendEntity(line);
                made.Add(line);
            }

            return CadDocument.From(db, "sp10.dxf");
        }

        [Fact]
        public void Last_IsTheHighestHandle_AfterObjectsAreAddedErasedAndTheirLayersSwitched()
        {
            CadDocument document = Drawn(60, out List<DxfLine> made);
            var random = new Random(20261220);
            Assert.Equal(Walked(document), document.LastSelectableHandle());

            for (int step = 0; step < 400; step++)
            {
                switch (random.Next(5))
                {
                    case 0:
                    case 1:
                        var line = new DxfLine(new GeoPoint3(step, 5, 0), new GeoPoint3(step, 6, 0))
                        {
                            Layer = new[] { "0", "A", "B" }[random.Next(3)],
                        };
                        document.Database.ModelSpace.AppendEntity(line);
                        made.Add(line);
                        break;
                    case 2:
                        DxfLine victim = made[random.Next(made.Count)];

                        if (!victim.IsErased)
                        {
                            victim.Erase();
                        }

                        break;
                    case 3:
                        DxfLayerTableRecord frozen = document.Database.LayerTable[random.Next(2) == 0 ? "A" : "B"];
                        frozen.IsFrozen = !frozen.IsFrozen;
                        break;
                    default:
                        DxfLayerTableRecord off = document.Database.LayerTable[random.Next(2) == 0 ? "A" : "B"];
                        off.IsOff = !off.IsOff;
                        break;
                }

                Assert.Equal(Walked(document), document.LastSelectableHandle());
            }
        }

        [Fact]
        public void Last_IsTheHighestHandleNotTheLastOfTheFile_WhereTheHandlesAreOutOfOrder()
        {
            var db = new DxfDatabase("AC1027");
            var lines = new List<DxfLine>();

            for (int i = 0; i < 8; i++)
            {
                var line = new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0));
                db.ModelSpace.AppendEntity(line);
                lines.Add(line);
            }

            // The handles of the eight lines in the order 3, 7, 1, 8, 2, 6, 4, 5 of their rank, as a file of another program gives them.
            string text = db.ToText();
            string[] handles = lines.Select(l => l.Handle).ToArray();
            string[] ranked = handles.OrderBy(h => Convert.ToUInt64(h, 16)).ToArray();
            int[] order = { 2, 6, 0, 7, 1, 5, 3, 4 };

            for (int i = 0; i < 8; i++)
            {
                text = Regex.Replace(text, "(  0\nLINE\n  5\n)" + handles[i] + "\n", "${1}T" + i + "\n");
            }

            for (int i = 0; i < 8; i++)
            {
                text = text.Replace("T" + i + "\n", ranked[order[i]] + "\n");
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "unordered.dxf");
            string[] read = document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToArray();
            Assert.NotEqual(read.OrderBy(h => Convert.ToUInt64(h, 16)).ToArray(), read);
            Assert.Equal(ranked[7], document.LastSelectableHandle());

            document.Database.ModelSpace.Cast<DxfEntity>().Single(e => e.Handle == ranked[7]).Erase();
            Assert.Equal(ranked[6], document.LastSelectableHandle());
            Assert.Equal(Walked(document), document.LastSelectableHandle());
        }

        [Fact]
        public void Last_OfAnEmptySpaceAndOfAnotherSpace_IsTheOneOfThatSpace()
        {
            CadDocument document = Drawn(5, out _);
            Assert.NotNull(CadLayouts.Add(document, "Sheet1", "ISO A1", true));
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            Assert.Equal(Walked(document), document.LastSelectableHandle());
            string inModel = document.LastSelectableHandle();

            document.CurrentSpace = layout;
            Assert.Equal(Walked(document), document.LastSelectableHandle());

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            layout.Block.AppendEntity(line);
            Assert.Equal(line.Handle, document.LastSelectableHandle());

            document.CurrentSpace = document.ModelSpace;
            Assert.Equal(inModel, document.LastSelectableHandle());
        }

        [Fact]
        public void MoveLast_MovesTheLineJustMade_AfterEachOfSeveralLines()
        {
            CadDocument document = Drawn(30, out List<DxfLine> made);
            CadCommandSession session = Session(document);

            for (int i = 0; i < 5; i++)
            {
                Run(session, "LINE", P(100 + i, 0), P(100 + i, 10), Enter);
                Run(session, "MOVE", "L", Enter, P(0, 0), P(0, 7));
                DxfLine newest = Assert.IsType<DxfLine>(document.ModelSpace.Block.Cast<DxfEntity>().Last());
                Assert.Equal(7.0, newest.StartPoint.Y, 9);
                Assert.Equal(0.0, made[made.Count - 1].StartPoint.Y, 9);
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwoHundredLinesEachAskedForByLast_OnADrawingOfThirtyThousandLines_TakeUnderTwoSeconds()
        {
            SpeedGuard.AssertWithin(
                2.0,
                () =>
                {
                    CadDocument document = Drawn(Lines, out _);
                    CadCommandSession session = Session(document);
                    document.LastSelectableHandle();
                    return (document, session);
                },
                state =>
                {
                    (CadDocument document, CadCommandSession session) = state;

                    for (int i = 0; i < Steps; i++)
                    {
                        var line = new DxfLine(new GeoPoint3(100 + i, 0, 0), new GeoPoint3(100 + i, 10, 0));
                        document.ApplyEdit("line", null, s => s.Append(document.ModelSpace, line));
                        Assert.Equal(
                            line.Handle,
                            Value(session, "(cdr (assoc 5 (entget (ssname (ssget \"L\") 0))))").Trim('"')
                        );
                    }
                }
            );
        }
    }
}
