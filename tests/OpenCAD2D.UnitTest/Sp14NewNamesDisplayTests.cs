using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.Sp04TableRecordDisplayTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A hatch made on a layer the drawing lacks (MCP's <c>add_hatch</c> from handles) and a layer made frozen in every viewport
    /// (VPLAYER New frozen) wrote a plain change of a table, which dropped every display list and the index of handles at the next
    /// frame. The layer is now told as added, which draws nothing again of what was drawn: the entities already drawn keep their
    /// items, and the drawing is as a regeneration draws it, after the edit, its undo and its redo, in every space.
    /// </summary>
    public sealed class Sp14NewNamesDisplayTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>A circle in model space, which a hatch is made inside of, drawn before the lists are taken.</summary>
        private static void WithCircle(CadDocument document)
        {
            document.Database.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(300, 300, 0), new GeoVector3(0, 0, 1), 20.0)
            );
            document.Regen();
        }

        private static bool HatchOnNewLayer(CadDocument document)
        {
            string circle = document.Database.ModelSpace.OfType<DxfCircle>().Single().Handle;
            CadMake.Run(
                document,
                "hatchFromHandles",
                new CadMakeArgs().Set("handles", new[] { circle }).Set("pattern", "ANSI31").Set("layer", "Fresh")
            );
            return document.Database.LayerTable.Has("Fresh");
        }

        /// <summary>A viewport on the layout, which VPLAYER New frozen freezes the new layer in, drawn before the lists are taken.</summary>
        private static void WithViewport(CadDocument document)
        {
            CadSpace sheet = document.Spaces.Single(s => !s.IsModel);
            sheet.Block.AppendEntity(
                new DxfViewport
                {
                    CenterPoint = new GeoPoint3(60, 40, 0),
                    Width = 100,
                    Height = 60,
                    ViewCenter = new GeoPoint2(25, 110),
                    ViewHeight = 120,
                    On = true,
                }
            );
            document.Regen();
        }

        private static void AssertKeepsItems(CadDocument document, Func<CadDocument, bool> edit, string step)
        {
            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
            }

            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            DisplayItem2 first = before.Items[0];
            DisplayItem2 last = before.Items[before.Items.Count - 1];
            Assert.True(edit(document), step);
            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.True(
                after.Items.Any(i => ReferenceEquals(i, first)) && after.Items.Any(i => ReferenceEquals(i, last)),
                step + ": the items drawn before were drawn again"
            );
        }

        [Fact]
        public void AHatchOnALayerTheDrawingLacks_KeepsWhatWasDrawn_AndDrawsAsARegenerationDraws()
        {
            CadDocument document = Open();
            WithCircle(document);
            AssertKeepsItems(document, HatchOnNewLayer, "Hatch on a new layer");
            Check("Hatch on a new layer", HatchOnNewLayer, false, true, WithCircle);
        }

        [Fact]
        public void ALayerMadeFrozenInEveryViewport_KeepsWhatWasDrawn_AndDrawsAsARegenerationDraws()
        {
            CadDocument document = Open();
            WithViewport(document);
            AssertKeepsItems(
                document,
                d => Done(CadViewportLayerEditor.AddFrozenInAllViewports(d, "Fresh")),
                "VPLAYER New frozen"
            );
            Check(
                "VPLAYER New frozen",
                d => Done(CadViewportLayerEditor.AddFrozenInAllViewports(d, "Fresh")),
                false,
                true,
                WithViewport
            );
        }

        [Fact]
        public void TheRecordsOfTheseEdits_TellTheLayerAdded()
        {
            CadDocument hatched = Open();
            WithCircle(hatched);
            Assert.True(HatchOnNewLayer(hatched));
            CadEditRecord made = Assert.Single(hatched.NextUndo.Records, r =>
                r.Kind == CadEditRecordKind.TableChanged && r.NewValue == "Fresh"
            );
            Assert.True(made.AddsLayer);

            CadDocument frozen = Open();
            WithViewport(frozen);
            Assert.True(Done(CadViewportLayerEditor.AddFrozenInAllViewports(frozen, "Fresh")));
            made = Assert.Single(frozen.NextUndo.Records, r =>
                r.Kind == CadEditRecordKind.TableChanged && r.NewValue == "Fresh"
            );
            Assert.True(made.AddsLayer);
        }
    }
}
