using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.TestDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What an edit of a large drawing costs beyond its own change (Plan L + E, P10): a layer added that nothing uses draws
    /// nothing again, and the drawing kept for undo is saved into a buffer made as long as the last one was.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class EditSpeedLayerAndKeepTests
    {
        private readonly ITestOutputHelper _output;

        public EditSpeedLayerAndKeepTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static CadDocument Open(string text) =>
            CadDocument.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(text)), "layer.dxf");

        private static List<string> State(CadDocument document)
        {
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            return DisplayPatchTests.Describe(list);
        }

        private static void AssertSameAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();
            List<string> expected = State(whole);
            List<string> got = State(patched);
            Assert.True(
                expected.Count == got.Count,
                step + ": " + got.Count + " lines where a REGEN gives " + expected.Count
            );

            for (int i = 0; i < expected.Count; i++)
            {
                if (!string.Equals(expected[i], got[i], StringComparison.Ordinal))
                {
                    Assert.Fail(step + ": line " + i + "\n  patched " + got[i] + "\n  regen   " + expected[i]);
                }
            }
        }

        /// <summary>The edit the remote server makes for a layer given with its look and a line drawn on it: the layer first, then the line.</summary>
        private static CadEditResult AddLayerAndLine(CadDocument document, string layer, int color, bool off)
        {
            return document.ApplyEdit(
                "LAYER",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, layer)
                    {
                        AddsLayer = true,
                    },
                },
                s =>
                {
                    s.Database.LayerTable.Add(
                        new DxfLayerTableRecord
                        {
                            Name = layer,
                            ColorIndex = color,
                            IsOff = off,
                        }
                    );
                    s.Append(
                        s.Document.ModelSpace,
                        new DxfLine(new GeoPoint3(-50, -50, 0), new GeoPoint3(-20, -50, 0)) { Layer = layer }
                    );
                }
            );
        }

        [Fact]
        public void ALayerAdded_LeavesEveryDisplayListAsItWas_AndStillTellsTheTablesChanged()
        {
            CadDocument document = Open(BigDrawing.Text(900));
            var before = document.Spaces.ToDictionary(s => s, s => document.GetDisplay(s));
            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Assert.True(CadLayerEditor.Add(document, "Fresh").Succeeded);

            Assert.NotNull(seen);
            Assert.True(seen.TablesChanged);
            Assert.Empty(seen.Spaces);

            foreach (KeyValuePair<CadSpace, DisplayList2> pair in before)
            {
                Assert.Same(pair.Value, document.GetDisplay(pair.Key));
            }
        }

        [Fact]
        public void ALineDrawnOnTheNewLayerAtOnce_IsDrawnAsTheLayerSays_LikeARegen()
        {
            string text = BigDrawing.Text(900);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            patched.GetDisplay(patched.ModelSpace);

            Assert.True(AddLayerAndLine(patched, "Fresh", 1, false).Succeeded);
            Assert.True(AddLayerAndLine(whole, "Fresh", 1, false).Succeeded);
            Assert.Contains(patched.GetDisplay(patched.ModelSpace).Items, i => i.Layer == "Fresh");
            AssertSameAsRegen(patched, whole, "line on the new layer");
        }

        [Fact]
        public void ALineOnTheNewLayerSwitchedOff_IsNotDrawn_LikeARegen()
        {
            string text = BigDrawing.Text(900);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            patched.GetDisplay(patched.ModelSpace);

            Assert.True(AddLayerAndLine(patched, "Hidden", 3, true).Succeeded);
            Assert.True(AddLayerAndLine(whole, "Hidden", 3, true).Succeeded);
            Assert.DoesNotContain(patched.GetDisplay(patched.ModelSpace).Items, i => i.Layer == "Hidden");
            AssertSameAsRegen(patched, whole, "line on a layer added off");
        }

        [Fact]
        public void ALayerAddedAfterEntitiesNamedItBeforeThereWasOne_DrawsThemAsTheLayerSays_LikeARegen()
        {
            string layers = Layer("Steel", 1);
            DxfDatabase database = Drawing(
                layers,
                string.Empty,
                Line(0, 0, 100, 0, "Steel", handle: "B1"),
                Line(0, 10, 100, 10, "Ghost", handle: "B2"),
                Line(0, 20, 100, 20, "Steel", handle: "B3")
            );
            var stream = new MemoryStream();
            database.Save(stream);
            string text = Encoding.UTF8.GetString(stream.ToArray());
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            Assert.Contains(patched.GetDisplay(patched.ModelSpace).Items, i => i.Layer == "Ghost");

            // The layer is born off: the entity that named it is drawn no more.
            CadEditResult a = patched.ApplyEdit(
                "LAYER",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, "Ghost")
                    {
                        AddsLayer = true,
                    },
                },
                s =>
                    s.Database.LayerTable.Add(
                        new DxfLayerTableRecord
                        {
                            Name = "Ghost",
                            ColorIndex = 2,
                            IsOff = true,
                        }
                    )
            );
            CadEditResult b = whole.ApplyEdit(
                "LAYER",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, "Ghost")
                    {
                        AddsLayer = true,
                    },
                },
                s =>
                    s.Database.LayerTable.Add(
                        new DxfLayerTableRecord
                        {
                            Name = "Ghost",
                            ColorIndex = 2,
                            IsOff = true,
                        }
                    )
            );
            Assert.True(a.Succeeded && b.Succeeded);
            Assert.DoesNotContain(patched.GetDisplay(patched.ModelSpace).Items, i => i.Layer == "Ghost");
            AssertSameAsRegen(patched, whole, "layer added that an entity named");
        }

        [Fact]
        public void ALayerAddedAndTakenBackByUndo_LeavesTheListsAsTheyWere_LikeARegen()
        {
            string text = BigDrawing.Text(900);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            Assert.True(CadLayerEditor.Add(patched, "Fresh").Succeeded);
            Assert.True(patched.Undo());
            Assert.False(patched.Database.LayerTable.Has("Fresh"));
            AssertSameAsRegen(patched, whole, "added and undone");
            Assert.True(patched.Redo());
            Assert.True(patched.Database.LayerTable.Has("Fresh"));
            Assert.True(CadLayerEditor.Add(whole, "Fresh").Succeeded);
            AssertSameAsRegen(patched, whole, "redone");
            Assert.NotNull(before);
        }

        [Fact]
        public void ALayerLookChangedAfterALayerWasAdded_StillDrawsTheEntitiesOnIt_LikeARegen()
        {
            string text = BigDrawing.Text(900);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(CadLayerEditor.Add(d, "Fresh").Succeeded);
                Assert.True(CadLayerEditor.SetColor(d, "Steel", 5).Succeeded);
            }

            AssertSameAsRegen(patched, whole, "a layer added, then Steel recoloured");
        }

        /// <summary>
        /// A layer added to a drawing of 100 000 entities with its model space drawn, then model space asked for again: the
        /// list is the one drawn, in no time, where a layer added dropped it and drew all 100 000 again (some 190 ms under .NET
        /// Framework 4.8, a whole rebuild; the same edit on the maintainer's 10 700 model entities and 50 951 blocks took 10.2
        /// s). The limit is a tenth of the whole drawing, best of three runs.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void ALayerAddedToADrawingOfAHundredThousandEntities_DrawsNothingAgain()
        {
            var wholes = new List<double>();
            var added = new List<double>();

            for (int run = 0; run < 3; run++)
            {
                CadDocument document = CadDocument.From(DxfDatabase.Parse(BigDrawing.Text(100000)), "speed-100k.dxf");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                wholes.Add(watch.Elapsed.TotalMilliseconds);
                Assert.True(CadLayerEditor.Add(document, "Fresh").Succeeded);
                GC.Collect();
                watch.Restart();
                DisplayList2 again = document.GetDisplay(document.ModelSpace);
                added.Add(watch.Elapsed.TotalMilliseconds);
                Assert.Same(list, again);
            }

            double whole = wholes.Min();
            double after = added.Min();
            _output.WriteLine(
                "whole " + whole.ToString("0") + " ms, after a layer added " + after.ToString("0.0") + " ms"
            );
            Assert.True(
                after < whole / 10 + 5,
                "after " + SpeedGuard.Describe(added) + " against the whole " + SpeedGuard.Describe(wholes)
            );
        }

        /// <summary>A line added at the end of model space: the saved file is then the bytes before it, its record and the bytes after, where a buffer grown by doubling is doubled at the last small write.</summary>
        private static CadEditResult AddLine(CadDocument document, double y)
        {
            return document.ApplyEdit("LINE", null, s =>
                s.Append(s.Document.ModelSpace, new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)))
            );
        }

        [Fact]
        public void ThePictureOfAnOleFrame_IsReadOnceForTheFrame_AndSharedByEveryListThatDrawsIt()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            DisplayImage2 first = Assert.Single(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayImage2>());
            Assert.True(first.Picture.Length > 0);

            // A layer's colour changed makes a new builder and the list is drawn whole again: the frame is not read again.
            document.Regen();
            DisplayImage2 again = Assert.Single(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayImage2>());

            Assert.Same(first.Picture, again.Picture);
            Assert.Equal(first.PictureKey, again.PictureKey);
            Assert.NotNull(frame);
        }

        [Fact]
        public void TheStateKeptForUndo_IsSavedIntoABufferAsLongAsTheLastOnePlusAThirtySecond()
        {
            CadDocument document = Open(BigDrawing.Text(20000));

            Assert.True(AddLine(document, -100).Succeeded);
            int first = document.NewestKept.Length;
            Assert.True(AddLine(document, -200).Succeeded);
            CadDocument.KeptState second = document.NewestKept;
            _output.WriteLine(
                "buffer " + second.Capacity + " for " + second.Length + " bytes, the one before " + first
            );

            // Within a thirty-second and 64 KB of the bytes the save before wrote; a buffer grown by doubling is up to twice them.
            Assert.True(second.Capacity >= second.Length, second.Capacity + " < " + second.Length);
            Assert.True(
                second.Capacity <= first + (first >> 5) + 65536,
                "buffer " + second.Capacity + " for " + second.Length + " bytes, the one before " + first
            );
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1000, 1000 + 31 + 65536)]
        [InlineData(800000000, 800000000 + 25000000 + 65536)]
        [InlineData(2147000000, 0x7FFFFFC7)]
        [InlineData(2147483647, 0x7FFFFFC7)]
        public void TheBufferForTheNextSave_IsTheLastLengthAndAThirtySecond_AndNeverNegativeOrLongerThanAnArray(
            int last,
            int expected
        )
        {
            int room = CadDocument.SaveBufferFor(last);

            Assert.True(room >= 0, "capacity " + room);
            Assert.Equal(expected, room);
        }

        [Fact]
        public void TheStateKeptForUndo_HoldsExactlyTheBytesTheDrawingSavesAs()
        {
            CadDocument document = Open(BigDrawing.Text(5000));

            for (int i = 0; i < 3; i++)
            {
                Assert.True(AddLine(document, -100 * (i + 1)).Succeeded);
                var saved = new MemoryStream();
                document.Database.Save(saved);
                byte[] expected = saved.ToArray();
                byte[] kept = document.NewestKept.Bytes.Unpack();
                Assert.Equal(expected.Length, kept.Length);
                Assert.True(expected.SequenceEqual(kept), "the kept state differs after edit " + (i + 1));
            }
        }
    }
}
