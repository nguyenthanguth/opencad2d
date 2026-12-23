using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Insertion cycling, AutoCAD 2021's Ctrl while INSERT drags a dynamic block: the insertion point goes from the block's base
    /// point through the grips that cycle, in their order, and back.
    /// </summary>
    public class BlockInsertionCyclingTests
    {
        /// <summary>A block BAR of a line 100 long with a linear parameter from its start to its end, and a plain block PLAIN.</summary>
        private static CadCommandSession Bar(out CadDocument document)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in new[] { "BAR", "PLAIN" })
            {
                var block = new DxfBlockTableRecord
                {
                    Name = name,
                    Origin = new GeoPoint3(0, 0, 0),
                    Units = DxfUnits.Millimeters,
                };
                database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

                if (name == "BAR")
                {
                    DxfBlockLinearParameter length = block.AddLinearParameter(
                        "Length",
                        "",
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(100, 0, 0),
                        -10,
                        null
                    );
                    block.AddStretchAction(length, new GeoPoint2(90, -5), new GeoPoint2(110, 5), block);
                }
            }

            document = CadDocument.From(database, "bar.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "ATTDIA", "0");
        }

        /// <summary>Where the block's origin comes with the cursor at a point.</summary>
        private static GeoPoint2 Placed(CadCommandSession session, double x, double y)
        {
            Affine2 dragged = session.Prompt.Drag.Transform(P(x, y));
            return new GeoPoint2(dragged.X(0, 0), dragged.Y(0, 0));
        }

        [Fact]
        public void EachCycle_BringsTheNextGripToTheCursor_AndTheInsertIsPlacedSo()
        {
            CadCommandSession session = Bar(out CadDocument document);
            Run(session, "-INSERT", "BAR");
            Assert.Equal(0.0, Placed(session, 500, 500).X - 500.0, 9);

            Assert.True(session.Prompt.Drag.CycleInsertionPoint());

            Assert.Equal(400.0, Placed(session, 500, 500).X, 9);
            Run(session, P(500, 500), "1", "1", "0");
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace)[0];
            Assert.Equal(400.0, insert.Position.X, 9);
            Assert.Equal(500.0, insert.Position.Y, 9);
        }

        [Fact]
        public void TheCycle_ComesRoundToTheBasePoint_AndHoldsThroughAKeyword()
        {
            CadCommandSession session = Bar(out _);
            Run(session, "-INSERT", "BAR");
            session.Prompt.Drag.CycleInsertionPoint();

            Run(session, "Rotate", "90");

            // The grip at (100, 0), turned a quarter turn, is at the cursor still.
            Assert.Equal(400.0, Placed(session, 500, 500).Y, 9);
            session.Prompt.Drag.CycleInsertionPoint();
            Assert.Equal(500.0, Placed(session, 500, 500).Y, 9);
        }

        [Fact]
        public void ABlockOfNoCyclingGrip_HasNothingToCycle()
        {
            CadCommandSession session = Bar(out _);
            Run(session, "-INSERT", "PLAIN");

            Assert.False(session.Prompt.Drag.CycleInsertionPoint());
        }
    }
}
