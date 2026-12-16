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
    /// Purge Layers of LAYWALK deletes the layers it is given in one edit: one scan of the drawing for the layers it is drawn on,
    /// one copy of the drawing kept for undo, one announcement to the window and one undo step, where each layer deleted on its
    /// own read the drawing again and kept another copy (20 empty layers of a drawing of 309 000 objects: 25.7 s). The layers
    /// deleted, the layers kept and the file written are what deleting them one by one gives.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LayerWalkPurgeSpeedTests
    {
        private const int UsedLayers = 5;
        private const int EmptyLayers = 30;

        /// <summary>A drawing of <paramref name="lines"/> lines on the layers U0 to U4, and the empty layers E00 to E29.</summary>
        private static CadDocument Big(int lines)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < UsedLayers; i++)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "U" + i, ColorIndex = 1 + i });
            }

            for (int i = 0; i < EmptyLayers; i++)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "E" + i.ToString("D2"), ColorIndex = 1 + i % 7 });
            }

            for (int i = 0; i < lines; i++)
            {
                double x = (i % 400) * 10.0;
                double y = (i / 400) * 10.0;
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                    {
                        Layer = "U" + i % UsedLayers,
                    }
                );
            }

            return CadDocument.From(db, "walk.dxf");
        }

        private static List<string> Empty(int count) =>
            Enumerable.Range(0, count).Select(i => "E" + i.ToString("D2")).ToList();

        private static int Announcements(CadDocument document, Action work)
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

        [Fact]
        [Trait("Category", "Timing")]
        public void PurgingTwentyOfThirtyEmptyLayers_OfADrawingOfOneHundredThousandLines_TakesUnderSixTenthsOfASecond()
        {
            SpeedGuard.AssertWithin(
                0.6,
                () => Big(100000),
                document =>
                {
                    var request = new CadLayerWalkRequest(document);
                    IReadOnlyList<string> purged = request.Purge(Empty(20));

                    Assert.Equal(Empty(20), purged);
                    Assert.Equal(UsedLayers + 1 + EmptyLayers - 20, document.Database.LayerTable.Count());
                }
            );
        }

        [Fact]
        public void PurgingManyLayers_IsOneAnnouncement_AndOneUndoStepThatBringsEveryLayerBack()
        {
            CadDocument document = Big(2000);
            string before = document.Database.ToText();
            var request = new CadLayerWalkRequest(document);
            IReadOnlyList<string> purged = null;

            int changes = Announcements(document, () => purged = request.Purge(Empty(20)));

            Assert.Equal(Empty(20), purged);
            Assert.Equal(1, changes);
            Assert.False(document.Database.LayerTable.Has("E00"));
            Assert.True(document.Database.LayerTable.Has("E20"));

            Assert.True(document.Undo());

            Assert.Equal(before, document.Database.ToText());
            Assert.Equal(
                Empty(EmptyLayers),
                document.Database.LayerTable.Where(l => l.Name[0] == 'E').Select(l => l.Name).OrderBy(n => n)
            );
        }

        [Fact]
        public void PurgingInTheCommandsGroup_IsOneUndoStep_ForTheWholeCommand()
        {
            // A guard, not a proof of the fix: the command's open group made the purge one undo step before it as well.
            CadDocument document = Big(2000);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "LAYWALK")
                {
                    var request = (CadLayerWalkRequest)e.Payload;
                    Assert.True(request.Walk(new[] { "U1" }));
                    Assert.Equal(Empty(20), request.Purge(Empty(20)));
                    e.Handled = true;
                }
            };

            Run(session, "LAYWALK");

            Assert.False(document.Database.LayerTable.Has("E00"));
            Assert.DoesNotContain(document.Database.LayerTable, l => l.IsOff);

            Run(session, "U");

            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void PurgedInOneEdit_TheLayersKeptAndTheFileWritten_AreWhatDeletingThemOneByOneGives()
        {
            CadDocument bulk = Big(300);
            CadDocument oneByOne = Big(300);

            // A layer in use, the current layer, layer 0 and a name nobody has are kept, in the middle of the layers deleted.
            bulk.Database.Clayer = "E03";
            oneByOne.Database.Clayer = "E03";
            var names = new List<string> { "E05", "U2", "E03", "0", "nothing", "e07", "E01", "Defpoints", "E05" };

            IReadOnlyList<string> purged = new CadLayerWalkRequest(bulk).Purge(names);

            var each = new List<string>();

            foreach (string name in names)
            {
                if (
                    !string.IsNullOrEmpty(name)
                    && oneByOne.Database.LayerTable.Has(name)
                    && CadLayerEditor.Delete(oneByOne, oneByOne.Database.LayerTable[name].Name).Succeeded
                )
                {
                    each.Add(name == "e07" ? "E07" : name);
                }
            }

            Assert.Equal(new[] { "E05", "E07", "E01" }, purged);
            Assert.Equal(each, purged);
            Assert.Equal(
                oneByOne.Database.LayerTable.Select(l => l.Name).OrderBy(n => n, StringComparer.Ordinal),
                bulk.Database.LayerTable.Select(l => l.Name).OrderBy(n => n, StringComparer.Ordinal)
            );
            Assert.Equal(oneByOne.Database.ToText(), bulk.Database.ToText());
        }

        [Fact]
        public void APurgeThatDeletesNothing_WritesNoUndoStep_AndSaysNothing()
        {
            CadDocument document = Big(100);
            var request = new CadLayerWalkRequest(document);

            int changes = Announcements(document, () => Assert.Empty(request.Purge(new[] { "U0", "0", "nothing" })));

            Assert.Equal(0, changes);
            Assert.False(document.CanUndo);
            Assert.Null(request.Message);
        }

        [Fact]
        public void ALayerAViewportFreezes_IsThawedThereAndDeleted_WithTheOthers_InOneUndoStep()
        {
            var db = new DxfDatabase("AC1027");

            foreach (string name in new[] { "A", "B", "C" })
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" });
            CadDocument document = CadDocument.From(db, "vp.dxf");
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            string handle = null;
            document.ApplyEdit("VPORTS", null, s =>
            {
                var viewport = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = new GeoPoint2(5, 2.5),
                    ViewHeight = 20,
                    On = true,
                };
                s.Append(layout, viewport);
                viewport.FreezeLayersInViewport(new[] { s.Database.LayerTable["A"], s.Database.LayerTable["C"] });
                handle = viewport.Handle;
            });
            string before = document.Database.ToText();

            IReadOnlyList<string> purged = new CadLayerWalkRequest(document).Purge(new[] { "A", "B", "C" });

            Assert.Equal(new[] { "A", "B", "C" }, purged);
            Assert.Equal(new[] { "0" }, document.Database.LayerTable.Select(l => l.Name));
            Assert.Empty(Entity<DxfViewport>(document, handle).GetFrozenLayers());

            Assert.True(document.Undo());

            Assert.Equal(before, document.Database.ToText());
            Assert.Equal(2, Entity<DxfViewport>(document, handle).GetFrozenLayers().Count());
        }

        [Fact]
        public void TwoLayersNamedAlikeButForCase_OneFrozenInAViewport_AreBothDeleted_AndTheViewportThawed()
        {
            // The text of a drawing holds two layers whose names differ in case only; a name finds the first of them for both.
            var made = new DxfDatabase("AC1027");
            made.LayerTable.Add(new DxfLayerTableRecord { Name = "aa", ColorIndex = 1 });
            made.LayerTable.Add(new DxfLayerTableRecord { Name = "AB", ColorIndex = 2 });
            made.LayerTable.Add(new DxfLayerTableRecord { Name = "bb", ColorIndex = 3 });
            string text = made.ToText().Replace("  2\nAB\n", "  2\nAA\n");
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "twins.dxf");
            Assert.Equal(
                2,
                document.Database.LayerTable.Count(l => string.Equals(l.Name, "aa", StringComparison.OrdinalIgnoreCase))
            );
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            string handle = null;
            document.ApplyEdit("VPORTS", null, s =>
            {
                var viewport = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = new GeoPoint2(5, 2.5),
                    ViewHeight = 20,
                    On = true,
                };
                s.Append(layout, viewport);
                viewport.FreezeLayersInViewport(new[] { s.Database.LayerTable.First(l => l.Name == "AA") });
                handle = viewport.Handle;
            });
            string before = document.Database.ToText();
            var request = new CadLayerWalkRequest(document);

            IReadOnlyList<string> purged = request.Purge(new[] { "aa", "AA", "bb" });

            Assert.Null(request.Message);
            Assert.Equal(3, purged.Count);
            Assert.Equal(new[] { "0" }, document.Database.LayerTable.Select(l => l.Name));
            Assert.Empty(Entity<DxfViewport>(document, handle).GetFrozenLayers());

            Assert.True(document.Undo());

            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TheListAfterAPurge_HasNoPurgedLayer_AndTheWalkForgetsIt()
        {
            CadDocument document = Big(100);
            var request = new CadLayerWalkRequest(document);
            Assert.True(request.Walk(new[] { "U0", "E04" }));

            IReadOnlyList<string> purged = request.Purge(new[] { "E04", "E05", "U1" });

            Assert.Equal(new[] { "E04", "E05" }, purged);
            Assert.DoesNotContain(request.Rows, r => r.Name == "E04" || r.Name == "E05");
            Assert.Equal(UsedLayers + 1 + EmptyLayers - 2, request.Rows.Count);
            Assert.True(request.Restore());
            Assert.DoesNotContain(document.Database.LayerTable, l => l.IsOff);
        }
    }
}
