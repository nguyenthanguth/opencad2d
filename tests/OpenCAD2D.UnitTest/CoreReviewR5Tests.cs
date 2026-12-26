using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the full review of the layers, layouts, views and output found: a maximized viewport written to a file or a
    /// plot, the viewport overrides of layers lost when a layout is deleted or copied, VPLAYER Newfrz taking back its
    /// command, layers frozen in a viewport that could not be deleted, a layer filter that grew without end, and two
    /// setters that did not refuse a null drawing as they say.
    /// </summary>
    public sealed class CoreReviewR5Tests
    {
        private static readonly DxfColor Red = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

        /// <summary>
        /// A rectangle (0, 0) to (2 000, 1 000) in model space, and on Layout1 two viewports, 200 by 100 about (110, 60) and
        /// 60 by 60 about (300, 60); a canvas of 1 000 by 600 pixels over the sheet.
        /// </summary>
        private static CadDocument WithViewports(out CadCommandSession session, out string first, out string second)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(270, 30), P(330, 90));
            List<DxfViewport> viewports = All<DxfViewport>(document.CurrentSpace);
            first = viewports[viewports.Count - 2].Handle;
            second = viewports[viewports.Count - 1].Handle;
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;
            return document;
        }

        private static string TempFile(string extension) =>
            Path.Combine(Path.GetTempPath(), "r5-" + Guid.NewGuid().ToString("N") + extension);

        private static CadPlotSettings Sheet() =>
            new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 400, 240),
                FitToPaper = true,
            };

        private static string Pdf(CadDocument document, CadSpace space)
        {
            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, space, Sheet(), DisplayBox.Empty);
                return Encoding.GetEncoding("iso-8859-1").GetString(memory.ToArray());
            }
        }

        #region A maximized viewport, saved and plotted

        [Fact]
        public void ASavedDrawing_HoldsTheViewportsAsTheyWereBeforeVpmax_AndTheDrawingStaysMaximized()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out string second);
            Run(session, "VPMAX", (object)new[] { first });
            Assert.False(Entity<DxfViewport>(document, second).On);
            string path = TempFile(".dxf");

            try
            {
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                DxfViewport one = Entity<DxfViewport>(reopened, first);
                DxfViewport two = Entity<DxfViewport>(reopened, second);
                Assert.Equal(200.0, one.Width, 9);
                Assert.Equal(100.0, one.Height, 9);
                Assert.Equal(110.0, one.CenterPoint.X, 9);
                Assert.Equal(60.0, one.CenterPoint.Y, 9);
                Assert.Equal(1000.0, one.ViewHeight, 9);
                Assert.True(two.On);

                // The drawing in the window is still the maximized one, and VPMIN still takes it back.
                DxfViewport now = Entity<DxfViewport>(document, first);
                Assert.True(now.Width > 300.0);
                Assert.False(Entity<DxfViewport>(document, second).On);
                Assert.Equal(first, document.MaximizedViewportHandle);
                Run(session, "VPMIN");
                Assert.Equal(200.0, Entity<DxfViewport>(document, first).Width, 9);
                Assert.True(Entity<DxfViewport>(document, second).On);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ACopyWrittenWithDxfout_HoldsTheViewportsAsTheyWereBeforeVpmax()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out string second);
            Run(session, "VPMAX", (object)new[] { first });
            string path = TempFile(".dxf");

            try
            {
                document.SaveCopy(path, null);

                CadDocument copy = CadDocument.Open(path);
                Assert.Equal(200.0, Entity<DxfViewport>(copy, first).Width, 9);
                Assert.True(Entity<DxfViewport>(copy, second).On);
                Assert.Equal(first, document.MaximizedViewportHandle);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void APlotOfAMaximizedLayout_IsThePlotOfTheLayoutAsItWas()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out _);
            CadSpace layout = document.CurrentSpace;
            string normal = Pdf(document, layout);
            Run(session, "VPMAX", (object)new[] { first });

            string whileMaximized = Pdf(document, layout);

            Assert.Equal(normal, whileMaximized);
            Assert.Equal(first, document.MaximizedViewportHandle);
            Assert.False(All<DxfViewport>(layout).Last().On);

            // The layout still draws as maximized in the window once the plot is written.
            Run(session, "VPMIN");
            Assert.Equal(normal, Pdf(document, layout));
        }

        [Fact]
        public void ThePlotAreaOfAMaximizedLayout_IsThatOfTheLayoutAsItWas()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out _);
            CadSpace layout = document.CurrentSpace;
            var settings = new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true };
            DisplayBox normal = CadPlotPage.Compute(document, layout, settings, DisplayBox.Empty).Area;
            Run(session, "VPMAX", (object)new[] { first });

            DisplayBox whileMaximized = CadPlotPage.Compute(document, layout, settings, DisplayBox.Empty).Area;

            Assert.Equal(normal.MinX, whileMaximized.MinX, 6);
            Assert.Equal(normal.MaxX, whileMaximized.MaxX, 6);
            Assert.Equal(normal.MinY, whileMaximized.MinY, 6);
            Assert.Equal(normal.MaxY, whileMaximized.MaxY, 6);
            Assert.Equal(first, document.MaximizedViewportHandle);
        }

        [Fact]
        public void ThePublishListOfAMaximizedDrawing_PlotsACopyOfTheLayoutAsItWas_AndTheLiveDrawingIsLeftAlone()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out string second);
            CadSpace layout = document.CurrentSpace;
            var list = new CadPublishList(document);
            list.AddCurrentDrawing();
            string normal = Pdf(document, layout);
            Run(session, "VPMAX", (object)new[] { first });
            CadUndoStep undo = document.NextUndo;
            CadPublishSheet sheet = list.Sheets.Single(s => s.LayoutName == layout.Name);

            using (list.UsingMinimizedCopies())
            {
                Assert.NotSame(document, sheet.Document);
                Assert.Equal(layout.Name, sheet.Space.Name);
                Assert.Equal(normal, Pdf(sheet.Document, sheet.Space));

                // No hold is open on the live drawing: it is maximized, and an edit of it now is not overwritten after.
                Assert.True(Entity<DxfViewport>(document, first).Width > 300.0);
                Assert.False(Entity<DxfViewport>(document, second).On);
            }

            Assert.Same(document, sheet.Document);
            Assert.Same(layout, sheet.Space);
            Assert.Same(undo, document.NextUndo);
            Assert.Equal(first, document.MaximizedViewportHandle);
            Assert.True(Entity<DxfViewport>(document, first).Width > 300.0);
        }

        [Fact]
        public void ThePublishListOfADrawingWithNothingMaximized_KeepsItsSheetsOnTheLiveDrawing()
        {
            CadDocument document = WithViewports(out _, out _, out _);
            var list = new CadPublishList(document);
            list.AddCurrentDrawing();

            using (list.UsingMinimizedCopies())
            {
                Assert.All(list.Sheets, s => Assert.Same(document, s.Document));
            }
        }

        [Fact]
        public async Task HoldsTakenOnWorkerThreads_NestInsideTheOneTheWindowTook_AndTheLayoutIsMaximizedAgainAfterTheLast()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out string second);
            Run(session, "VPMAX", (object)new[] { first });

            using (document.MinimizedForOutput())
            {
                await Task.WhenAll(
                    Enumerable
                        .Range(0, 16)
                        .Select(_ =>
                            Task.Run(() =>
                            {
                                for (int i = 0; i < 200; i++)
                                {
                                    using (document.MinimizedForOutput()) { }
                                }
                            })
                        )
                        .ToArray()
                );

                Assert.Equal(200.0, Entity<DxfViewport>(document, first).Width, 9);
                Assert.True(Entity<DxfViewport>(document, second).On);
            }

            Assert.True(Entity<DxfViewport>(document, first).Width > 300.0);
            Assert.False(Entity<DxfViewport>(document, second).On);
            Assert.Equal(first, document.MaximizedViewportHandle);
        }
        #endregion

        #region Viewport overrides kept when a layout is deleted or copied

        /// <summary>
        /// Layout1 and Layout2, the second with a viewport that freezes layer DIM and shows it red; the viewport's handle.
        /// </summary>
        private static CadDocument TwoLayouts(out CadCommandSession session, out string viewport)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0"); // LAYOUTCREATEVIEWPORT 1 gives a new layout a viewport of its own; this test adds its viewport itself, on an empty layout.
            Run(session, "-LAYOUT", "N", "Layout2");
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout2");
            Run(session, "MV", P(10, 10), P(110, 70));
            viewport = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number > 1).Handle;
            Assert.True(CadViewportLayerEditor.SetColor(document, viewport, "DIM", Red).Succeeded);
            Assert.True(
                CadViewportLayerEditor.SetFrozen(document, new[] { viewport }, new[] { "DIM" }, true).Succeeded
            );
            return document;
        }

        [Fact]
        public void DeletingTheLayoutThatHoldsPaperSpace_KeepsTheOverridesOfTheViewportsMovedIntoIt()
        {
            CadDocument document = TwoLayouts(out CadCommandSession session, out _);
            Run(session, "-LAYOUT", "D", "Layout1");

            CadSpace layout = Assert.Single(document.Spaces, s => !s.IsModel);
            Assert.Equal("Layout2", layout.Name);
            DxfViewport moved = All<DxfViewport>(layout).Single(v => v.Number > 1);
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            Assert.True(moved.IsLayerFrozenInViewport(dim));
            Assert.True(dim.HasViewportOverrides(moved));
            Assert.Equal(1, dim.GetViewportOverrides(moved).Color.ColorIndex);

            // Nothing is left that names a viewport that is gone.
            Assert.Equal(1, DxfViewportsWithOverrides(document, dim));
        }

        [Fact]
        public void ACopyOfALayout_GivesItsViewportsTheOverridesOfTheOriginals()
        {
            CadDocument document = TwoLayouts(out CadCommandSession session, out string viewport);
            Run(session, "-LAYOUT", "C", "Layout2", "Copy");

            CadSpace copy = document.Spaces.Single(s => s.Name == "Copy");
            DxfViewport copied = All<DxfViewport>(copy).Single(v => v.Number > 1);
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            Assert.NotEqual(viewport, copied.Handle);
            Assert.True(dim.HasViewportOverrides(copied));
            Assert.Equal(1, dim.GetViewportOverrides(copied).Color.ColorIndex);

            // The original keeps its own.
            Assert.True(dim.HasViewportOverrides(Entity<DxfViewport>(document, viewport)));
        }

        [Fact]
        public void ALayoutImportedFromAnotherDrawing_GivesItsViewportsNoOverride()
        {
            CadDocument source = TwoLayouts(out _, out _);
            DxfLayout from = source.Database.Layouts.Single(l => l.LayoutName == "Layout2");
            CadDocument target = Blank();
            Assert.True(CadLayerEditor.Add(target, "DIM").Succeeded);

            CadCommands.ImportLayout(target.Database, source.Database, from, "Imported");

            DxfLayout made = target.Database.Layouts.Single(l => l.LayoutName == "Imported");
            DxfViewport copied = made.BlockTableRecord.OfType<DxfViewport>().Single(v => v.Number > 1);
            DxfLayerTableRecord dim = target.Database.LayerTable["DIM"];
            // AutoCAD 2021 (accoreconsole): LAYOUT Template brings no override of a layer for a viewport.
            Assert.False(dim.HasViewportOverrides(copied));
        }

        [Theory]
        [InlineData("Layout1")]
        [InlineData("Layout2")]
        public void ADeletedLayout_TakesTheOverridesOfItsOwnViewportsWithIt(string deleted)
        {
            CadDocument document = TwoLayouts(out CadCommandSession session, out string viewport);

            if (deleted == "Layout1")
            {
                // The overrides are Layout1's alone: Layout2's viewport has none, Layout1 gets a viewport with one.
                Assert.True(CadViewportLayerEditor.RemoveOverrides(document, new[] { "DIM" }, viewport).Succeeded);
                document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout1");
                Run(session, "MV", P(10, 10), P(110, 70));
                string made = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number > 1).Handle;
                Assert.True(CadViewportLayerEditor.SetColor(document, made, "DIM", Red).Succeeded);
            }

            Run(session, "-LAYOUT", "D", deleted);

            Assert.False(document.Database.LayerTable["DIM"].HasOverrides);
        }

        /// <summary>How many viewports the overrides of a layer name, as far as the layer's own viewport list shows.</summary>
        private static int DxfViewportsWithOverrides(CadDocument document, DxfLayerTableRecord layer) =>
            document
                .Spaces.Where(s => !s.IsModel)
                .SelectMany(s => All<DxfViewport>(s))
                .Count(v => v.Number > 1 && layer.HasViewportOverrides(v));

        #endregion

        #region VPLAYER Newfrz

        [Fact]
        public void VplayerNewfrz_RefusesABadName_AndKeepsTheOptionsBeforeAndAfterIt()
        {
            CadDocument document = WithViewports(out CadCommandSession session, out string first, out string second);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);

            Run(session, "VPLAYER", "F", "DIM", "A", "N", "A<B", "F", "DIM", "A", Enter);

            Assert.False(session.IsRunning);
            Assert.Contains("Invalid layer name.", session.History);
            Assert.DoesNotContain("The command was taken back after an edit of it failed.", session.History);
            Assert.False(document.Database.LayerTable.Has("A<B"));
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            Assert.True(Entity<DxfViewport>(document, first).IsLayerFrozenInViewport(dim));
            Assert.True(Entity<DxfViewport>(document, second).IsLayerFrozenInViewport(dim));
        }

        [Fact]
        public void AddFrozenInAllViewports_RefusesANameAutoCadDoesNotTake_AndAddsNoLayer()
        {
            CadDocument document = WithViewports(out _, out _, out _);

            CadEditResult result = CadViewportLayerEditor.AddFrozenInAllViewports(document, "A*B");

            Assert.False(result.Succeeded);
            Assert.True(result.Refused);
            Assert.Equal("Invalid layer name.", result.Message);
            Assert.False(document.Database.LayerTable.Has("A*B"));
        }

        #endregion

        #region Layers frozen in a viewport, deleted

        [Fact]
        public void Laydel_DeletesALayerFrozenInAViewport_InOneStepThatUndoBrings_Back()
        {
            CadDocument document = WithViewports(out _, out string first, out _);
            Assert.True(CadLayerEditor.Add(document, "TMP").Succeeded);
            Assert.True(CadViewportLayerEditor.SetFrozen(document, new[] { first }, new[] { "TMP" }, true).Succeeded);
            CadUndoStep before = document.NextUndo;

            CadEditResult result = CadLayerEditor.DeleteWithObjects(document, new[] { "TMP" });

            Assert.True(result.Succeeded, result.Message);
            Assert.False(document.Database.LayerTable.Has("TMP"));
            Assert.NotSame(before, document.NextUndo);
            Assert.True(document.Undo());
            Assert.Same(before, document.NextUndo);
            Assert.True(document.Database.LayerTable.Has("TMP"));
            Assert.True(
                Entity<DxfViewport>(document, first).IsLayerFrozenInViewport(document.Database.LayerTable["TMP"])
            );
        }

        [Fact]
        public void Laymrg_MergesALayerFrozenInAViewport()
        {
            CadDocument document = WithViewports(out _, out string first, out _);
            Assert.True(CadLayerEditor.Add(document, "TMP").Succeeded);
            Assert.True(CadViewportLayerEditor.SetFrozen(document, new[] { first }, new[] { "TMP" }, true).Succeeded);

            CadEditResult result = CadLayerEditor.Merge(document, new[] { "TMP" }, "0");

            Assert.True(result.Succeeded, result.Message);
            Assert.False(document.Database.LayerTable.Has("TMP"));
        }

        [Fact]
        public void TheLayerManagersDelete_DeletesALayerFrozenInAViewport()
        {
            CadDocument document = WithViewports(out _, out string first, out _);
            Assert.True(CadLayerEditor.Add(document, "TMP").Succeeded);
            Assert.True(CadViewportLayerEditor.SetFrozen(document, new[] { first }, new[] { "TMP" }, true).Succeeded);

            CadEditResult result = CadLayerEditor.Delete(document, "TMP");

            Assert.True(result.Succeeded, result.Message);
            Assert.False(document.Database.LayerTable.Has("TMP"));
            Assert.Empty(Entity<DxfViewport>(document, first).GetFrozenLayers());
        }

        [Fact]
        public void LaywalkPurge_PurgesEachLayerOnItsOwn_AndTheListIsWhatWasDeleted()
        {
            CadDocument document = WithViewports(out _, out string first, out _);

            foreach (string name in new[] { "B", "TMP", "C" })
            {
                Assert.True(CadLayerEditor.Add(document, name).Succeeded);
            }

            Assert.True(CadViewportLayerEditor.SetFrozen(document, new[] { first }, new[] { "TMP" }, true).Succeeded);
            var request = new CadLayerWalkRequest(document);
            document.BeginGroup("LAYWALK");

            IReadOnlyList<string> purged = request.Purge(new[] { "B", "TMP", "C" });
            document.EndGroup();

            Assert.Equal(new[] { "B", "TMP", "C" }, purged);
            Assert.False(document.Database.LayerTable.Has("B"));
            Assert.False(document.Database.LayerTable.Has("TMP"));
            Assert.False(document.Database.LayerTable.Has("C"));
        }

        #endregion

        #region Layer filter expressions

        [Fact]
        public void AFilterOfThirtyGroupsOfTwo_IsRefusedBeyondTheCap_WithoutBuildingTheProduct()
        {
            string text = string.Join(" AND ", Enumerable.Repeat("(NAME==\"a\" OR NAME==\"b\")", 30));

            bool read = CadLayerExpression.TryParse(text, out CadLayerExpression expression);

            Assert.False(read);
            Assert.Null(expression);
        }

        [Fact]
        public void AFilterOfTenGroupsOfTwo_IsStillRead_AsItsThousandAndTwentyFourAlternatives()
        {
            string text = string.Join(" AND ", Enumerable.Repeat("(NAME==\"a\" OR NAME==\"b\")", 10));

            Assert.True(CadLayerExpression.TryParse(text, out CadLayerExpression expression));
            Assert.Equal(1024, expression.Alternatives.Count);
        }

        [Fact]
        public void AFilterNestedTwoHundredDeep_IsRefused_AndOneNestedTenDeepIsRead()
        {
            string Nested(int depth) => new string('(', depth) + "NAME==\"a\"" + new string(')', depth);

            Assert.False(CadLayerExpression.TryParse(Nested(200), out _));
            Assert.True(CadLayerExpression.TryParse(Nested(10), out CadLayerExpression ten));
            Assert.Single(ten.Alternatives);
        }

        #endregion

        #region A null drawing

        [Fact]
        public void TheViewportOverrideSetters_ThrowForANullDrawing()
        {
            Assert.Throws<ArgumentNullException>(() =>
                CadViewportLayerEditor.SetTransparency(null, "1", "A", new DxfTransparency(127))
            );
            Assert.Throws<ArgumentNullException>(() =>
                CadViewportLayerEditor.SetColor(null, "1", "A", DxfColor.FromRgb(10, 20, 30))
            );
        }

        #endregion
    }
}
