using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -PURGE All and the PURGE dialog on a drawing of 4 000 block definitions in use, 180 more unused and nested three deep, and
    /// 100 unused layers, with 100 000 lines. What each kind of object uses was counted by a walk of every record of the file, once for each of the
    /// eleven kinds and again for each pass, and a pass of -PURGE All is repeated until nothing more is purged (three passes
    /// for blocks nested three deep). The uses are now counted once for the kinds of a pass.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp12PurgeAllSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// <paramref name="used"/> blocks of one line each, placed in model space; <paramref name="chains"/> chains of three
        /// unused blocks (C, B holding an INSERT of C, A holding an INSERT of B, A placed nowhere) whose innermost block draws on a layer
        /// nothing else draws on; <paramref name="layers"/> layers nothing is on; and <paramref name="lines"/> lines.
        /// </summary>
        private static CadDocument Drawn(int used, int chains, int layers, int lines)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < layers; i++)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "FREE" + i });
            }

            for (int i = 0; i < used; i++)
            {
                var block = new DxfBlockTableRecord { Name = "USED" + i, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, i % 7, 0)));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(i, 0, 0), block));
            }

            for (int i = 0; i < chains; i++)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "CHAIN" + i });
                var c = new DxfBlockTableRecord { Name = "C" + i, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(c);
                c.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)) { Layer = "CHAIN" + i });
                var b = new DxfBlockTableRecord { Name = "B" + i, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(b);
                b.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), c));
                var a = new DxfBlockTableRecord { Name = "A" + i, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(a);
                a.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), b));
            }

            for (int i = 0; i < lines; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 5, 0), new GeoPoint3(i, 6, 0)));
            }

            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "FREESTYLE" });
            return CadDocument.From(db, "sp12.dxf");
        }

        private static List<string> Names(DxfDatabase db) =>
            db
                .BlockTable.Select(b => "B:" + b.Name)
                .Concat(db.LayerTable.Select(l => "L:" + l.Name))
                .Concat(db.TextStyleTable.Select(t => "S:" + t.Name))
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void PurgeAll_PurgesChainsOfNestedBlocksAndTheLayersTheyFree_InThreePasses()
        {
            CadDocument document = Drawn(3, 2, 4, 5);
            CadCommandSession session = Session(document);
            Run(session, "-PURGE", "A", "*", "N");

            Assert.False(session.IsRunning);
            List<string> left = Names(document.Database);
            Assert.DoesNotContain(left, n => n.StartsWith("B:A") || n.StartsWith("B:B") || n.StartsWith("B:C"));
            Assert.DoesNotContain(left, n => n.StartsWith("L:FREE") || n.StartsWith("L:CHAIN"));
            Assert.DoesNotContain("S:FREESTYLE", left);
            Assert.Equal(new[] { "B:USED0", "B:USED1", "B:USED2" }, left.Where(n => n.StartsWith("B:USED")));
            Assert.Contains("L:0", left);
            Assert.Contains("S:Standard", left);

            // The messages: what was purged, kind by kind, once for the whole of the passes.
            Assert.Contains("Deleting block \"A0\".", session.History);
            Assert.Contains("Deleting block \"B1\".", session.History);
            Assert.Contains("Deleting block \"C1\".", session.History);
            Assert.Contains("6 blocks deleted.", session.History);
            Assert.Contains("6 layers deleted.", session.History);
            Assert.Contains("1 text style deleted.", session.History);
            Assert.Equal(1, session.History.Count(h => h == "6 blocks deleted."));

            Assert.True(document.Undo());
            Assert.Equal(3 + 6, document.Database.BlockTable.Count(b => !b.IsLayout && !b.Name.StartsWith("*")));
        }

        [Fact]
        public void PurgeAllWithVerify_OffersWhatIsUnusedAtTheStart_KindByKind()
        {
            CadDocument document = Drawn(3, 2, 4, 5);
            CadCommandSession session = Session(document);
            Run(session, "-PURGE", "A", "*", "Y");

            // One pass: only the outer block of a chain is unused now.
            Assert.StartsWith("Purge block \"A0\"?", session.Prompt.Text);
            Run(session, "Y", "Y", Esc);
            Assert.False(document.Database.BlockTable.Has("A0"));
            Assert.False(document.Database.BlockTable.Has("A1"));
            Assert.True(document.Database.BlockTable.Has("B0"));
        }

        [Fact]
        public void PurgeDialog_ListsWhatIsUnused_AsEachKindFinds()
        {
            CadDocument document = Drawn(3, 2, 4, 5);
            CadPurgeRequest shown = null;
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    shown = (CadPurgeRequest)e.Payload;
                    e.Handled = true;
                }
            };
            Run(session, "PURGE");

            Assert.NotNull(shown);
            Assert.Equal(
                new[] { "A0", "A1" },
                Assert.Single(shown.Purgeable, k => k.Name == "Blocks").Items.Select(i => i.Name)
            );
            Assert.Equal(
                new[] { "FREE0", "FREE1", "FREE2", "FREE3" },
                Assert.Single(shown.Purgeable, k => k.Name == "Layers").Items.Select(i => i.Name)
            );
            Assert.Equal(
                new[] { "FREESTYLE" },
                Assert.Single(shown.Purgeable, k => k.Name == "Text Styles").Items.Select(i => i.Name)
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void PurgeAll_OfFourThousandUsedBlocksAndTwoHundredUnused_TakesUnderTwoAndAHalfSeconds()
        {
            SpeedGuard.AssertWithin(
                2.5,
                () => Session(Drawn(4000, 60, 100, 100000)),
                session =>
                {
                    Run(session, "-PURGE", "A", "*", "N");
                    Assert.False(session.IsRunning);
                }
            );
        }
    }
}
