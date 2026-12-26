using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// VPLAYER over many layers and viewports, as AutoCAD 2021 makes it: one change announced and one undo step for the whole
    /// of an option, however many layers and viewports it names, and the same overrides, freezes and defaults in the drawing
    /// as the layers and viewports taken one pair at a time. Each option is run on a drawing of 20 layers and 4 viewports and
    /// its result is read against a second drawing the same way made, changed one pair (or one layer, or one viewport) at a
    /// time through the editor's single calls. So <c>AssertSameAsOneAtATime</c> compares the batch with the single-pair calls
    /// under the new code; that the new code gives what the old did was shown by an MD5 of the drawing's text after each of a
    /// run of VPLAYER steps, the same on the code before and after the change, and not by a test here.
    /// </summary>
    // Its timing test sits in the speed collection, which runs alone after the rest.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ViewportLayerBatchTests
    {
        private const int Layers = 20;
        private const int Viewports = 4;

        private readonly ITestOutputHelper _output;

        public ViewportLayerBatchTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// A drawing of <paramref name="layers"/> layers L00, L01, ... (L00 and the even ones after it of the colour 1, the odd of
        /// 3) each with <paramref name="linesEach"/> lines in model space, and on Layout1 four viewports 50 by 60 across the
        /// sheet; the session left on the layout's paper.
        /// </summary>
        private static CadDocument Plan(
            out CadCommandSession session,
            out List<string> viewports,
            int layers,
            int linesEach
        )
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < layers; i++)
            {
                db.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = "L" + i.ToString("00", CultureInfo.InvariantCulture),
                        ColorIndex = (short)(i % 2 == 0 ? 1 : 3),
                    }
                );

                for (int k = 0; k < linesEach; k++)
                {
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(i * 100, k * 10, 0), new GeoPoint3(i * 100 + 80, k * 10 + 5, 0))
                        {
                            Layer = "L" + i.ToString("00", CultureInfo.InvariantCulture),
                        }
                    );
                }
            }

            CadDocument document = CadDocument.From(db, "vplayer-batch.dxf");
            session = Session(document);
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0");
            document.CurrentSpace = document.Spaces[1];

            for (int v = 0; v < Viewports; v++)
            {
                Run(session, "MV", P(10 + v * 60, 10), P(60 + v * 60, 70));
            }

            viewports = All<DxfViewport>(document.CurrentSpace)
                .Where(v => v.Number != 1)
                .Select(v => v.Handle)
                .ToList();
            Assert.Equal(Viewports, viewports.Count);
            return document;
        }

        private static string LayerName(int index) => "L" + index.ToString("00", CultureInfo.InvariantCulture);

        /// <summary>What the drawing says of the layers in the viewports, read in a fixed order.</summary>
        private static string Digest(CadDocument document)
        {
            var text = new StringBuilder();

            foreach (
                DxfLayerTableRecord layer in document
                    .Database.LayerTable.OrderBy(l => l.Name, StringComparer.Ordinal)
                    .ToList()
            )
            {
                text.Append(layer.Name).Append(" new=").Append(layer.ViewportVisibilityDefault).AppendLine();

                foreach (DxfViewport viewport in CadViewportLayerEditor.AllLayoutViewports(document))
                {
                    DxfLayerViewportProperties look = layer.GetViewportOverrides(viewport);
                    text.Append("  ")
                        .Append(viewport.Handle)
                        .Append(" frozen=")
                        .Append(viewport.IsLayerFrozenInViewport(layer))
                        .Append(" color=")
                        .Append(look.IsColorOverridden ? look.Color.ToString() : "-")
                        .Append(" ltype=")
                        .Append(look.IsLinetypeOverridden ? look.Linetype : "-")
                        .Append(" lw=")
                        .Append(look.IsLineWeightOverridden ? look.LineWeight.ToString() : "-")
                        .Append(" tr=")
                        .Append(look.IsTransparencyOverridden ? look.Transparency.ToString() : "-")
                        .AppendLine();
                }
            }

            foreach (DxfViewport viewport in CadViewportLayerEditor.AllLayoutViewports(document))
            {
                text.Append(viewport.Handle)
                    .Append(" frozen: ")
                    .Append(string.Join(",", viewport.GetFrozenLayers().Select(l => l.Name)))
                    .AppendLine();
            }

            return text.ToString();
        }

        /// <summary>Counts the changes announced from now on.</summary>
        private sealed class Counter
        {
            public int Changes;
        }

        private static Counter CountChanges(CadDocument document)
        {
            var counter = new Counter();
            document.Changed += (sender, args) => counter.Changes++;
            return counter;
        }

        /// <summary>Runs a VPLAYER option's answers and the Enter that ends the command, and counts the changes announced meanwhile.</summary>
        private static int Vplayer(CadDocument document, CadCommandSession session, params object[] answers)
        {
            Counter counter = CountChanges(document);
            Run(session, "VPLAYER");
            Run(session, answers);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            return counter.Changes;
        }

        /// <summary>The same two drawings made one way and read both ways: the command on the first, the single calls on the second.</summary>
        private static void AssertSameAsOneAtATime(
            Action<CadDocument, List<string>> prepare,
            object[] answers,
            Action<CadDocument, List<string>> oneAtATime,
            out int changes
        )
        {
            CadDocument byCommand = Plan(out CadCommandSession session, out List<string> viewports, Layers, 1);
            prepare(byCommand, viewports);
            CadDocument bySingles = Plan(out _, out List<string> sameViewports, Layers, 1);
            Assert.Equal(viewports, sameViewports);
            prepare(bySingles, sameViewports);
            Assert.Equal(Digest(byCommand), Digest(bySingles));

            changes = Vplayer(byCommand, session, answers);
            oneAtATime(bySingles, sameViewports);

            string after = Digest(byCommand);
            Assert.Equal(Digest(bySingles), after);
            Assert.Equal(byCommand.Database.ToText(), bySingles.Database.ToText());
            Assert.NotEqual(string.Empty, after);
        }

        // AutoCAD 2021 (accoreconsole): VPLAYER All in paper space writes the override on the sheet's own viewport, number 1,
        // as on the floating ones, for colour, linetype, lineweight and transparency alike.
        private static IEnumerable<string> SheetFirst(CadDocument document, List<string> viewports) =>
            new[] { CadViewportLayerEditor.SheetViewport(document.CurrentSpace).Handle }.Concat(viewports);

        private static void NoPreparation(CadDocument document, List<string> viewports) { }

        /// <summary>Overrides the colour of every layer in the first two viewports and the lineweight of the odd layers in the last, so that there is something to take out.</summary>
        private static void SomeOverrides(CadDocument document, List<string> viewports)
        {
            DxfColor green = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);

            for (int i = 0; i < Layers; i++)
            {
                Assert.True(CadViewportLayerEditor.SetColor(document, viewports[0], LayerName(i), green).Succeeded);
                Assert.True(CadViewportLayerEditor.SetColor(document, viewports[1], LayerName(i), green).Succeeded);

                if (i % 2 == 1)
                {
                    Assert.True(
                        CadViewportLayerEditor
                            .SetLineWeight(document, viewports[3], LayerName(i), DxfLineWeight.LineWeight050)
                            .Succeeded
                    );
                }
            }
        }

        [Fact]
        public void VplayerColor_OverLayersAndViewports_IsOneChangeAndTheSameOverrides()
        {
            DxfColor red = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

            AssertSameAsOneAtATime(
                NoPreparation,
                new object[] { "Color", "1", "L*", "All" },
                (document, viewports) =>
                {
                    foreach (string viewport in SheetFirst(document, viewports))
                    {
                        for (int i = 0; i < Layers; i++)
                        {
                            Assert.True(
                                CadViewportLayerEditor.SetColor(document, viewport, LayerName(i), red).Succeeded
                            );
                        }
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerColor_OneUndoTakesBackEveryOverride()
        {
            CadDocument document = Plan(out CadCommandSession session, out _, Layers, 1);
            string before = Digest(document);

            int changes = Vplayer(document, session, "Color", "1", "L*", "All");

            Assert.Equal(1, changes);
            Assert.NotEqual(before, Digest(document));
            Assert.Equal("VPLAYER", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(before, Digest(document));
            Assert.NotEqual("VPLAYER", document.NextUndo.Name);
        }

        [Fact]
        public void VplayerLtype_OverLayersAndViewports_IsOneChangeAndTheSameOverrides()
        {
            AssertSameAsOneAtATime(
                NoPreparation,
                new object[] { "Ltype", "Continuous", "L1*", "All" },
                (document, viewports) =>
                {
                    foreach (string viewport in SheetFirst(document, viewports))
                    {
                        for (int i = 10; i < Layers; i++)
                        {
                            Assert.True(
                                CadViewportLayerEditor
                                    .SetLinetype(document, viewport, LayerName(i), "Continuous")
                                    .Succeeded
                            );
                        }
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerLWeight_OverLayersAndViewports_IsOneChangeAndTheSameOverrides()
        {
            AssertSameAsOneAtATime(
                NoPreparation,
                new object[] { "LWeight", "0.35", "L*", "All" },
                (document, viewports) =>
                {
                    foreach (string viewport in SheetFirst(document, viewports))
                    {
                        for (int i = 0; i < Layers; i++)
                        {
                            Assert.True(
                                CadViewportLayerEditor
                                    .SetLineWeight(document, viewport, LayerName(i), DxfLineWeight.LineWeight035)
                                    .Succeeded
                            );
                        }
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerTransparency_OverLayersAndViewports_IsOneChangeAndTheSameOverrides()
        {
            var half = new DxfTransparency((byte)Math.Floor(255.0 * 50 / 100.0));

            AssertSameAsOneAtATime(
                NoPreparation,
                new object[] { "TRansparency", "50", "L*", "All" },
                (document, viewports) =>
                {
                    foreach (string viewport in SheetFirst(document, viewports))
                    {
                        for (int i = 0; i < Layers; i++)
                        {
                            Assert.True(
                                CadViewportLayerEditor.SetTransparency(document, viewport, LayerName(i), half).Succeeded
                            );
                        }
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerRemoveOverrides_OneProperty_InAllViewports_IsOneChangeAndTheSameOverrides()
        {
            AssertSameAsOneAtATime(
                SomeOverrides,
                new object[] { "reMoveoverrides", "Color", "L*", "All" },
                (document, viewports) =>
                {
                    foreach (string viewport in viewports)
                    {
                        Assert.True(
                            CadViewportLayerEditor
                                .RemovePropertyOverride(
                                    document,
                                    Enumerable.Range(0, Layers).Select(LayerName).ToList(),
                                    viewport,
                                    "Color",
                                    "VPLAYER"
                                )
                                .Succeeded
                        );
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerRemoveOverrides_All_InAllViewports_IsOneChangeAndTheSameOverrides()
        {
            AssertSameAsOneAtATime(
                SomeOverrides,
                new object[] { "reMoveoverrides", "All", "L*", "All" },
                (document, viewports) =>
                {
                    foreach (string viewport in viewports)
                    {
                        Assert.True(
                            CadViewportLayerEditor
                                .RemoveOverrides(
                                    document,
                                    Enumerable.Range(0, Layers).Select(LayerName).ToList(),
                                    viewport
                                )
                                .Succeeded
                        );
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerVpvisdflt_OverLayers_IsOneChangeAndTheSameDefaults()
        {
            AssertSameAsOneAtATime(
                NoPreparation,
                new object[] { "Vpvisdflt", "L0*", "Frozen" },
                (document, viewports) =>
                {
                    for (int i = 0; i < 10; i++)
                    {
                        Assert.True(
                            CadViewportLayerEditor.SetFrozenInNewViewports(document, LayerName(i), true).Succeeded
                        );
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        /// <summary>The layers L00 to L06 take the default of freezing in new viewports, and L02 and L11 are frozen in the second viewport and L05 in the third.</summary>
        private static void MixedDefaults(CadDocument document, List<string> viewports)
        {
            for (int i = 0; i < 7; i++)
            {
                Assert.True(CadViewportLayerEditor.SetFrozenInNewViewports(document, LayerName(i), true).Succeeded);
            }

            Assert.True(
                CadViewportLayerEditor
                    .SetFrozen(document, new[] { viewports[1] }, new[] { "L02", "L11" }, true)
                    .Succeeded
            );
            Assert.True(
                CadViewportLayerEditor.SetFrozen(document, new[] { viewports[2] }, new[] { "L05" }, true).Succeeded
            );
        }

        [Fact]
        public void VplayerReset_LayersOfDifferentDefaults_IsOneChangeAndTheSameFreezes()
        {
            AssertSameAsOneAtATime(
                MixedDefaults,
                new object[] { "Reset", "L*", "All" },
                (document, viewports) =>
                {
                    for (int i = 0; i < Layers; i++)
                    {
                        string layer = LayerName(i);
                        bool frozen = document.Database.LayerTable[layer].ViewportVisibilityDefault;
                        Assert.True(
                            CadViewportLayerEditor
                                .SetFrozen(
                                    document,
                                    CadViewportLayerEditor.AllLayoutViewports(document).Select(v => v.Handle).ToList(),
                                    new[] { layer },
                                    frozen,
                                    "VPLAYER",
                                    allowPaperViewport: true
                                )
                                .Succeeded
                        );
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);
        }

        [Fact]
        public void VplayerNewfrz_SeveralNames_IsOneChangeAndTheSameLayers_AndEachRefusedNameIsSaid()
        {
            AssertSameAsOneAtATime(
                NoPreparation,
                new object[] { "Newfrz", "N1,N2,N3" },
                (document, viewports) =>
                {
                    foreach (string name in new[] { "N1", "N2", "N3" })
                    {
                        Assert.True(
                            CadViewportLayerEditor.AddFrozenInAllViewports(document, name, "VPLAYER").Succeeded
                        );
                    }
                },
                out int changes
            );

            Assert.Equal(1, changes);

            // A name the drawing has, one given twice and one that is not a name are each said, and the others are added.
            CadDocument document = Plan(out CadCommandSession session, out _, 3, 1);
            Counter counter = CountChanges(document);
            Run(session, "VPLAYER", "Newfrz", "L01,NEW,new,A<B,NEW2", Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(1, counter.Changes);
            Assert.True(document.Database.LayerTable.Has("NEW"));
            Assert.True(document.Database.LayerTable.Has("NEW2"));
            Assert.Contains("Layer \"L01\" already exists.", session.History);
            Assert.Contains("Layer \"new\" already exists.", session.History);
            Assert.Contains("Invalid layer name.", session.History);
        }

        [Fact]
        public void RemovePropertyOverride_All_WithNoViewport_TakesTheOverridesOutInEveryViewport()
        {
            CadDocument document = Plan(out _, out List<string> viewports, Layers, 1);
            SomeOverrides(document, viewports);
            Assert.True(document.Database.LayerTable["L00"].HasOverrides);

            CadEditResult result = CadViewportLayerEditor.RemovePropertyOverride(
                document,
                Enumerable.Range(0, Layers).Select(LayerName).ToList(),
                (string)null,
                "All"
            );

            Assert.True(result.Succeeded);
            Assert.NotEmpty(result.Records);

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                Assert.False(layer.HasOverrides);
            }

            // A property of one kind is asked of a viewport: with none it is refused as a handle that finds none, as it was.
            CadEditResult refused = CadViewportLayerEditor.RemovePropertyOverride(
                document,
                new[] { "L00" },
                (string)null,
                "Color"
            );
            Assert.False(refused.Succeeded);
            Assert.Equal("The drawing has no viewport .", refused.Message);
        }

        [Fact]
        public void VplayerOverride_OnNoViewport_AnnouncesNothing()
        {
            CadDocument document = Plan(out CadCommandSession session, out _, 3, 1);
            string before = Digest(document);

            int changes = Vplayer(document, session, "Color", "1", "L*", "Select", Enter);

            Assert.Equal(0, changes);
            Assert.Equal(before, Digest(document));
        }

        [Fact]
        public void TheEditorsBatchOverloads_RefuseAsAWhole_AndWriteNothingWhereOnePairIsRefused()
        {
            CadDocument document = Plan(out _, out List<string> viewports, 3, 1);
            string before = Digest(document);
            DxfColor red = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            Counter counter = CountChanges(document);

            Assert.False(
                CadViewportLayerEditor.SetColor(document, viewports, new[] { "L00", "NOSUCH" }, red).Succeeded
            );
            Assert.False(
                CadViewportLayerEditor
                    .SetColor(document, new[] { viewports[0], "FFFF" }, new[] { "L00" }, red)
                    .Succeeded
            );
            Assert.False(
                CadViewportLayerEditor.SetColor(document, viewports, new[] { "L00" }, DxfColor.ByLayer).Succeeded
            );
            Assert.Equal(before, Digest(document));
            Assert.Equal(0, counter.Changes);

            // The same viewport and layer twice, in other case, is one record each.
            CadEditResult twice = CadViewportLayerEditor.SetColor(
                document,
                new[] { viewports[0], viewports[0] },
                new[] { "L00", "l00" },
                red
            );
            Assert.True(twice.Succeeded);
            Assert.Single(twice.Records);
            Assert.Equal(1, counter.Changes);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void VplayerColor_OverManyLayersAndViewports_TakesTheTimeOfOneEdit()
        {
            const int layers = 40;
            var times = new List<double>();
            int changes = 0;

            TimeSpan best = SpeedGuard.AssertWithin(
                0.5,
                () =>
                {
                    CadDocument document = Plan(out CadCommandSession session, out _, layers, 500);
                    document.GetDisplay(document.Spaces[1]);
                    return (document, session);
                },
                state =>
                {
                    var watch = Stopwatch.StartNew();
                    changes = Vplayer(state.document, state.session, "Color", "1", "L*", "All");
                    watch.Stop();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                },
                attempts: 5
            );

            _output.WriteLine(
                $"VPLAYER Color over {layers} layers x {Viewports} viewports: {SpeedGuard.Describe(times)}, best {best.TotalMilliseconds:0} ms, {changes} change(s)"
            );
            Assert.Equal(1, changes);
        }
    }
}
