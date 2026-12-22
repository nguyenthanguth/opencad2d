using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package cmd9: -PURGE with Verify purges each name answered Yes at once, as AutoCAD 2021 does (measured with
    /// accoreconsole: Y on layer L1, Esc at L2 left L1 purged; one U then brought back all that the command had purged).
    /// </summary>
    public sealed class Cmd9OopsPurgeTests
    {
        private static CadDocument WithLayers(params string[] names)
        {
            var db = new DxfDatabase("AC1027");

            foreach (string name in names)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            return CadDocument.From(db, "cmd9-purge.dxf");
        }

        [Fact]
        public void PurgeVerify_YesThenEscape_KeepsThePurgeOfTheNameAnsweredYes()
        {
            CadDocument document = WithLayers("L1", "L2", "L3");

            CadCommandSession session = Run(Session(document), "-PURGE", "LA", "*", "Y", "Y");
            Assert.Equal("Purge layer \"L2\"? <N>", session.PromptText);
            session.Escape();

            Assert.False(session.IsRunning);
            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.True(document.Database.LayerTable.Has("L2"));
            Assert.True(document.Database.LayerTable.Has("L3"));
        }

        [Fact]
        public void PurgeVerify_ManyYesAnswersThenEscape_AreOneUndoStep()
        {
            CadDocument document = WithLayers("L1", "L2", "L3");

            CadCommandSession session = Run(Session(document), "-PURGE", "LA", "*", "Y", "Y", "Y");
            session.Escape();

            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.False(document.Database.LayerTable.Has("L2"));
            Assert.True(document.Database.LayerTable.Has("L3"));

            Assert.True(document.Undo());

            Assert.True(document.Database.LayerTable.Has("L1"));
            Assert.True(document.Database.LayerTable.Has("L2"));
            Assert.True(document.Database.LayerTable.Has("L3"));
        }

        [Fact]
        public void PurgeVerifyAll_YesNoYesThenEscape_PurgesTheTwoConfirmedAcrossKinds()
        {
            CadDocument document = WithLayers("L1", "L2", "L3");

            CadCommandSession session = Run(Session(document), "-PURGE", "A", "*", "Y", "Y", "N", "Y");
            session.Escape();

            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.True(document.Database.LayerTable.Has("L2"));
            Assert.False(document.Database.LayerTable.Has("L3"));
            Assert.True(document.Undo());
            Assert.True(document.Database.LayerTable.Has("L1"));
            Assert.True(document.Database.LayerTable.Has("L3"));
        }

        [Fact]
        public void PurgeVerifyAll_ABlockPurgedDoesNotOfferTheLayerOnlyItUsed()
        {
            // AutoCAD 2021: Y at block BB (the only user of layer LX), then "No unreferenced layers found." and LX stays.
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LX" });
            var block = new DxfBlockTableRecord { Name = "BB" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(
                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                    new GeometryHelper.Geometry.GeoPoint3(5, 0, 0)
                )
                {
                    Layer = "LX",
                }
            );
            CadDocument document = CadDocument.From(db, "cmd9-block.dxf");

            CadCommandSession session = Run(Session(document), "-PURGE", "A", "*", "Y", "Y", "N");

            // the last N answers Purge dimension style "Standard"?, offered as ISO-25 is current in this drawing
            Assert.False(session.IsRunning);
            Assert.False(db.BlockTable.Has("BB"));
            Assert.True(db.LayerTable.Has("LX"));
            Assert.Contains("No unreferenced layers found.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Purge layer", System.StringComparison.Ordinal));
        }
    }
}
