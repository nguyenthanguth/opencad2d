using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LayerIsolateSpeedTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The edits that change many layers at once (<see cref="CadLayerEditor"/> given a list of names), as LAYISO, LAYUNISO, LAYON
    /// and LAYTHW make them: one edit, one record for each layer once, a name found as the table writes it, and the same
    /// refusals as a layer changed alone. The times they save are in <see cref="LayerIsolateSpeedTests"/>.
    /// </summary>
    public sealed class LayerBatchEditTests
    {
        [Fact]
        public void ManyLayersChangedTogether_AreOneEditWithARecordForEach_AndOneUndoStep()
        {
            CadDocument document = Big(off: i => i < 3);
            var names = new[] { "L000", "l001", " L002 ", "L003" };
            CadEditResult result = null;

            int changes = Count(document, () => result = CadLayerEditor.SetOn(document, names, true));

            Assert.True(result.Succeeded);
            Assert.Equal(1, changes);
            Assert.Equal(
                new[] { "On L000", "On L001", "On L002", "On L003" },
                result.Records.Select(r => r.Property).ToArray()
            );
            Assert.Equal(new[] { "No", "No", "No", "Yes" }, result.Records.Select(r => r.OldValue).ToArray());
            Assert.DoesNotContain(document.Database.LayerTable, l => l.IsOff);
            Assert.True(document.Undo());
            Assert.Equal(3, document.Database.LayerTable.Count(l => l.IsOff));
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ManyLayersWithOneThatIsNotALayer_AreRefused_AndNoneIsChanged()
        {
            CadDocument document = Big();
            string before = Looks(document);

            CadEditResult off = CadLayerEditor.SetOn(document, new[] { "L000", "Nowhere", "L001" }, false);
            CadEditResult locked = CadLayerEditor.SetLocked(document, new[] { "L000", null }, true);

            Assert.False(off.Succeeded);
            Assert.Equal("Cannot find layer \"Nowhere\".", off.Message);
            Assert.False(locked.Succeeded);
            Assert.Equal(before, Looks(document));
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ManyLayersFrozenWithTheCurrentOneAmongThem_AreRefused_AsOneLayerIs()
        {
            CadDocument document = Big();
            string before = Looks(document);

            CadEditResult result = CadLayerEditor.SetFrozen(document, new[] { "L001", "0" }, true);

            Assert.False(result.Succeeded);
            Assert.Equal("Cannot freeze layer \"0\".  It is the CURRENT layer.", result.Message);
            Assert.Equal(before, Looks(document));
            Assert.True(CadLayerEditor.SetFrozen(document, new[] { "L001", "L002" }, true).Succeeded);
            Assert.True(CadLayerEditor.SetFrozen(document, new[] { "L001", "L002" }, false).Succeeded);
            Assert.Equal(before, Looks(document));
        }

        /// <summary>A drawing of the layers L000 to L019 and the ones given, and a TEXT on DIM.</summary>
        private static CadDocument WithLayers(params string[] extra)
        {
            var layers = new System.Text.StringBuilder(TestDrawings.Layer("DIM", 2));
            var entities = new List<string> { TestDrawings.Text(0, 0, 5, "NOTE", "DIM", handle: "T1") };

            foreach (string name in extra)
            {
                layers.Append(TestDrawings.Layer(name, 3));
            }

            for (int i = 0; i < 20; i++)
            {
                layers.Append(TestDrawings.Layer("L" + i.ToString("D3"), 1));
            }

            return CadDocument.From(TestDrawings.Drawing(layers.ToString(), null, entities.ToArray()), "names.dxf");
        }

        [Fact]
        public void TwoLayersWhoseNamesDifferInCaseOnly_AreOneRecord_AsTheTableFindsOne()
        {
            CadDocument document = WithLayers("aa", "AA");
            Assert.Equal(
                2,
                document.Database.LayerTable.Count(l => string.Equals(l.Name, "aa", StringComparison.OrdinalIgnoreCase))
            );

            CadEditResult both = CadLayerEditor.SetLocked(document, new[] { "aa", "AA" }, true);
            CadEditResult again = CadLayerEditor.SetLocked(document, new[] { "AA", "aa", "Aa" }, false);

            Assert.True(both.Succeeded);
            Assert.Equal(new[] { "Lock aa" }, both.Records.Select(r => r.Property).ToArray());
            Assert.Equal(new[] { "Lock aa" }, again.Records.Select(r => r.Property).ToArray());

            CadCommandSession session = Session(document);
            int changes = Count(document, () => Run(session, "LAYISO", new[] { "T1" }, Enter));
            Assert.True(changes <= 3, changes + " announcements.");
            Assert.True(document.Database.LayerTable.First(l => l.Name == "aa").IsOff);
        }

        [Fact]
        public void FreezingTheCurrentLayerAmongMany_IsRefusedWithTheNameTheTableWritesIt()
        {
            CadDocument document = Big();
            document.Database.Clayer = "l001";

            CadEditResult many = CadLayerEditor.SetFrozen(document, new[] { "L002", "l001" }, true);
            CadEditResult one = CadLayerEditor.SetFrozen(document, "l001", true);

            Assert.False(many.Succeeded);
            Assert.Equal("Cannot freeze layer \"L001\".  It is the CURRENT layer.", many.Message);
            Assert.Equal(one.Message, many.Message);
            Assert.False(document.Database.LayerTable["L002"].IsFrozen);
        }

        [Fact]
        public void LayisoAndLayunisoWithVpfreezeInALayoutViewport_OnEightHundredLayers_AreFewAnnouncements()
        {
            CadDocument blank = Blank();

            for (int i = 0; i < 800; i++)
            {
                blank.Database.LayerTable.Add(
                    new DxfLayerTableRecord { Name = "V" + i.ToString("D3"), ColorIndex = 7 }
                );
            }

            Assert.True(CadLayerEditor.Add(blank, "WALLS").Succeeded);
            var wallLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)) { Layer = "WALLS" };
            blank.Database.ModelSpace.AppendEntity(wallLine);
            CadDocument document = CadDocument.From(blank.Database, "vpfreeze.dxf");
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            Run(session, "MVIEW", P(10, 10), P(190, 140));
            Run(session, "MSPACE");
            DxfViewport viewport = document.ActiveViewport;
            Assert.NotNull(viewport);

            int isolate = Count(document, () =>
                Run(session, "LAYISO", "Settings", "Off", "Vpfreeze", new[] { wallLine.Handle }, Enter)
            );

            Assert.True(isolate <= 3, isolate + " announcements.");
            Assert.True(viewport.IsLayerFrozenInViewport(document.Database.LayerTable["V799"]));
            Assert.False(viewport.IsLayerFrozenInViewport(document.Database.LayerTable["WALLS"]));
            Assert.DoesNotContain(document.Database.LayerTable, l => l.IsOff);

            int restore = Count(document, () => Run(session, "LAYUNISO"));

            Assert.True(restore <= 3, restore + " announcements.");
            Assert.False(viewport.IsLayerFrozenInViewport(document.Database.LayerTable["V799"]));
        }

        [Theory]
        [InlineData("ON", "Yes")]
        [InlineData("OFF", "No")]
        [InlineData("F", "Frozen")]
        [InlineData("T", "Thawed")]
        [InlineData("LO", "Locked")]
        [InlineData("U", "Unlocked")]
        public void LayerCommandOptionOnEveryLayer_IsOneAnnouncement_AndOneUndoStep(string option, string kind)
        {
            CadDocument document = Big(
                off: i => kind == "Yes",
                locked: i => kind == "Unlocked",
                frozen: i => kind == "Thawed"
            );
            document.Database.Clayer = "0";
            CadCommandSession session = Session(document);
            string before = Looks(document);

            int changes = Count(document, () => Run(session, "-LAYER", option, "L*", Enter));

            Assert.True(changes <= 3, changes + " announcements.");
            Assert.NotEqual(before, Looks(document));
            Assert.Equal(
                800,
                document.Database.LayerTable.Count(l =>
                    kind switch
                    {
                        "Yes" => !l.IsOff,
                        "No" => l.IsOff,
                        "Frozen" => l.IsFrozen,
                        "Thawed" => !l.IsFrozen,
                        "Locked" => l.IsLocked,
                        _ => !l.IsLocked,
                    } && l.Name.StartsWith("L", StringComparison.Ordinal)
                )
            );
            Assert.True(document.Undo());
            Assert.Equal(before, Looks(document));
        }

        [Fact]
        public void LayerCommandFreezeOfEveryLayerWithTheCurrentOne_FreezesTheOthers_AndSaysWhyNotTheCurrent()
        {
            CadDocument document = Big();
            document.Database.Clayer = "L005";
            CadCommandSession session = Session(document);

            int changes = Count(document, () => Run(session, "-LAYER", "F", "L*", Enter));

            Assert.True(changes <= 3, changes + " announcements.");
            Assert.Contains(session.History, s =>
                s.Contains("Cannot freeze layer \"L005\".  It is the CURRENT layer.")
            );
            Assert.False(document.Database.LayerTable["L005"].IsFrozen);
            Assert.True(document.Database.LayerTable["L006"].IsFrozen);
            Assert.Equal(799, document.Database.LayerTable.Count(l => l.IsFrozen));
        }
    }
}
