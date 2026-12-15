using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A command that changes every layer of a drawing of 800 layers is one edit and one announcement to the window, not one
    /// for each layer: LAYISO, LAYUNISO, LAYON and LAYTHW on such a drawing told the window 800 times, and the window read the
    /// layer list and the layer states again each time, which took 25 s on a drawing of 355 layers and 309 000 objects. What
    /// the layers end as, the one undo step and LAYERP stay as they were.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LayerIsolateSpeedTests
    {
        private const int Layers = 800;

        /// <summary>A drawing of 800 layers, L000 to L799 with a line each, and a TEXT on the layer DIM (the 801st) as the one picked.</summary>
        internal static CadDocument Big(
            Func<int, bool> off = null,
            Func<int, bool> locked = null,
            Func<int, bool> frozen = null
        )
        {
            var layers = new System.Text.StringBuilder(TestDrawings.Layer("DIM", 2));
            var entities = new List<string> { TestDrawings.Text(0, 0, 5, "NOTE", "DIM", handle: "T1") };

            for (int i = 0; i < Layers; i++)
            {
                string name = "L" + i.ToString("D3");
                layers.Append(TestDrawings.Layer(name, 1 + i % 7));
                entities.Add(TestDrawings.Line(0, i, 10, i, name, handle: "E" + i.ToString("X")));
            }

            DxfDatabase database = TestDrawings.Drawing(layers.ToString(), null, entities.ToArray());

            for (int i = 0; i < Layers; i++)
            {
                DxfLayerTableRecord layer = database.LayerTable["L" + i.ToString("D3")];
                layer.IsOff = off != null && off(i);
                layer.IsLocked = locked != null && locked(i);
                layer.IsFrozen = frozen != null && frozen(i);
            }

            return CadDocument.From(database, "big.dxf");
        }

        internal static int Count(CadDocument document, Action work)
        {
            int changes = 0;
            EventHandler<CadDocumentChangedEventArgs> count = (sender, e) => changes++;
            document.Changed += count;

            try
            {
                work();
            }
            finally
            {
                document.Changed -= count;
            }

            return changes;
        }

        internal static string Looks(CadDocument document) =>
            string.Join(
                ";",
                document
                    .Database.LayerTable.Select(l =>
                        l.Name + (l.IsOff ? "-off" : "") + (l.IsLocked ? "-lock" : "") + (l.IsFrozen ? "-frz" : "")
                    )
                    .OrderBy(s => s, StringComparer.Ordinal)
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void LayisoOnEightHundredLayers_IsOneAnnouncement_AndTakesUnderOneAndAHalfSeconds()
        {
            SpeedGuard.AssertWithin(
                1.5,
                () => Big(),
                document =>
                {
                    CadCommandSession session = Session(document);
                    int changes = Count(document, () => Run(session, "LAYISO", new[] { "T1" }, Enter));

                    Assert.True(changes <= 3, changes + " announcements.");
                    Assert.Equal(Layers + 1, document.Database.LayerTable.Count(l => l.IsOff));
                    Assert.False(document.Database.LayerTable["DIM"].IsOff);
                }
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void LayisoThatLocksEightHundredLayers_IsOneAnnouncement_AndTakesUnderOneAndAHalfSeconds()
        {
            SpeedGuard.AssertWithin(
                1.5,
                () =>
                {
                    CadCommandSession session = Session(Big());
                    Run(session, "LAYISO", "Settings", "Lock and fade", Enter, Esc);
                    return session;
                },
                session =>
                {
                    CadDocument document = session.Document;
                    int changes = Count(document, () => Run(session, "LAYISO", new[] { "T1" }, Enter));

                    Assert.True(changes <= 3, changes + " announcements.");
                    Assert.Equal(Layers + 1, document.Database.LayerTable.Count(l => l.IsLocked));
                    Assert.False(document.Database.LayerTable["DIM"].IsLocked);
                }
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void LayunisoAfterLayiso_IsOneAnnouncement_AndPutsEveryLayerBack()
        {
            CadDocument document = Big(off: i => i % 5 == 0);
            string before = Looks(document);
            CadCommandSession session = Session(document);
            Run(session, "LAYISO", new[] { "T1" }, Enter);

            int changes = Count(document, () => Run(session, "LAYUNISO"));

            Assert.True(changes <= 3, changes + " announcements.");
            Assert.Equal(before, Looks(document));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void LayonAndLaythw_OnEightHundredLayers_AreOneAnnouncementEach()
        {
            CadDocument document = Big(off: i => i % 2 == 0, frozen: i => i % 3 == 0);
            CadCommandSession session = Session(document);

            int on = Count(document, () => Run(session, "LAYON"));
            int thaw = Count(document, () => Run(session, "LAYTHW"));

            Assert.True(on <= 3, on + " announcements.");
            Assert.True(thaw <= 3, thaw + " announcements.");
            Assert.DoesNotContain(document.Database.LayerTable, l => l.IsOff || l.IsFrozen);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ThirtySingleLayerEditsOnEightHundredLayers_TakeUnderTwoSeconds_AndLayerpKeepsTheLastOne()
        {
            SpeedGuard.AssertWithin(
                2.0,
                () => Big(off: i => i < 30),
                document =>
                {
                    for (int i = 0; i < 30; i++)
                    {
                        Assert.True(CadLayerEditor.SetOn(document, "L" + i.ToString("D3"), true).Succeeded);
                    }

                    Assert.DoesNotContain(document.Database.LayerTable, l => l.IsOff);
                }
            );

            // LAYERP puts back the last single edit: the layers it kept are those the edit changed, found by name.
            CadDocument kept = Big();
            Assert.True(CadLayerEditor.SetOn(kept, "L007", false).Succeeded);
            Assert.True(CadLayerEditor.SetLocked(kept, "l009", true).Succeeded);
            CadCommandSession session = Session(kept);

            Run(session, "LAYERP");

            Assert.False(kept.Database.LayerTable["L009"].IsLocked);
            Assert.True(kept.Database.LayerTable["L007"].IsOff);
        }

        [Fact]
        public void LayisoAndLayunisoOnEightHundredLayers_AreOneUndoStepEach_AndLayerpTakesLayisoBack()
        {
            CadDocument document = Big(off: i => i % 5 == 0, locked: i => i % 7 == 0);
            string before = Looks(document);
            CadCommandSession session = Session(document);
            Run(session, "LAYISO", new[] { "T1" }, Enter);
            string isolated = Looks(document);
            Assert.NotEqual(before, isolated);

            Run(session, "LAYUNISO");
            Assert.Equal(before, Looks(document));

            Assert.True(document.Undo());
            Assert.Equal(isolated, Looks(document));
            Assert.True(document.Undo());
            Assert.Equal(before, Looks(document));
            Assert.True(document.Redo());
            Assert.Equal(isolated, Looks(document));

            Run(session, "LAYERP");
            Assert.Equal(before, Looks(document));
        }
    }
}
