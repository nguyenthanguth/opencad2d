using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The faults of the second review of the Wpf controls M to Z, the DCL host, the themes, the Wpf tools and the app (V12): a
    /// sheet set publish that shared the drawings with the work the Remote channel sends and with autosave, a closed Sheet Set
    /// Manager palette that went on following its model, and a style preview drawn twice for each zoom.
    /// </summary>
    public sealed class ReviewV12WpfTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        /// <summary>Lets the dispatcher run what is queued on it, at every priority down to Background.</summary>
        private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

        // ----- L1: a publish holds back the work sent from other threads, and autosave -----

        private SheetSetManagerViewModel TowerPalette(MainViewModel model)
        {
            string drawing = Path.Combine(_folder.FullPath, "a101.dwg");
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Layouts.Single(l => l.LayoutName == "Layout1").LayoutName = "Sheet";
            CadDocument.From(database, drawing).SaveAs(drawing);
            string dst = Path.Combine(_folder.FullPath, "Tower.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dst, "Example Tower", null);
            file.Change(set =>
            {
                set.PublishOptions.PromptForName = false;
                CadSheetSetSheet sheet = set.NewSubset("Architectural", null, false)
                    .ImportLayouts(drawing, new[] { "Sheet" }, false)[0];
                sheet.Number = "A-101";
                sheet.Title = "Ground Floor Plan";
            });
            var palette = new SheetSetManagerViewModel(model);
            Assert.True(palette.OpenSet(dst));
            return palette;
        }

        [Fact]
        public void WorkSentFromAnotherThreadWhileASheetSetPublishRuns_WaitsForThePublishToEnd()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                bool ran = false;
                bool ranInsidePublish = true;
                Task sent = null;
                model.RunSheetSetPublish = (list, printers) =>
                {
                    // The publish window is modal, so the dispatcher goes on while it runs: the work is queued from a thread
                    // of its own, as the Remote channel's is, and the dispatcher is given the time to run it.
                    WpfTestSync.WaitForBackgroundPost(
                        () => sent = OwnThread.Run(() => host.Invoke(() => ran = true)),
                        "Remote host Invoke during sheet set publish"
                    );
                    Pump();
                    ranInsidePublish = ran;
                    return new CadPublishResult();
                };
                SheetSetManagerViewModel palette = TowerPalette(model);

                model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

                Assert.False(ranInsidePublish);
                DateTime timeout = DateTime.UtcNow.AddSeconds(30);

                while (!sent.IsCompleted && DateTime.UtcNow < timeout)
                {
                    Pump();
                    Thread.Sleep(10);
                }

                Assert.True(sent.IsCompleted);
                Assert.True(ran);
            });
        }

        [Fact]
        public void AnAutosaveWhileASheetSetPublishRuns_WritesNothing_AndOneAfterItDoes()
        {
            OnSta(() =>
            {
                string path = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
                var model = new MainViewModel();
                model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
                Assert.True(model.Open(path));
                Assert.True(
                    model
                        .Document.ApplyEdit("LINE", null, scope =>
                            scope.Append(
                                model.Document.ModelSpace,
                                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0))
                            )
                        )
                        .Succeeded
                );
                int during = -1;
                model.RunSheetSetPublish = (list, printers) =>
                {
                    during = model.Autosave().Count;
                    return new CadPublishResult();
                };
                SheetSetManagerViewModel palette = TowerPalette(model);

                model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

                Assert.Equal(0, during);
                Assert.Single(model.Autosave());
            });
        }

        // ----- L2: a closed Sheet Set Manager palette lets its model go -----

        [Fact]
        public void AClosedSheetSetManagerPalette_DoesNotFollowTheModelsTabAnyMore()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var palette = new SheetSetManagerViewModel(new MainViewModel());
                var window = new SheetSetManagerWindow(palette);
                var host = (Panel)window.FindName("TabHost");

                palette.Tab = "Sheet Views";
                Assert.IsType<SheetViewsTab>(Assert.Single(host.Children));

                window.Close();
                palette.Tab = "Model Views";

                Assert.IsType<SheetViewsTab>(Assert.Single(host.Children));
            });
        }

        // ----- L3: the style preview is drawn once for a zoom -----

        [Fact]
        public void TheStylePreview_IsDrawnOnceForAZoom_NotAgainForTheZoomPercentItReports()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "preview.dxf");
                var editor = new DimStyleEditViewModel(
                    document,
                    DimStyleEditMode.Modify,
                    CadDimStyleEditor.Current(document.Database)
                );
                editor.Tab = "Lines";
                var view = new StylePreviewView { Model = editor.PreviewModel, DpiOverride = 1.0 };
                view.Measure(new Size(432, 340));
                view.Arrange(new Rect(0, 0, 432, 340));
                view.Redraw();
                Pump();

                view.ZoomAtDip(new Point(100, 100), 1.2);
                var drawn = view.Picture;
                Pump();

                Assert.Equal(120.0, editor.PreviewModel.ZoomPercent);
                Assert.Same(drawn, view.Picture);
            });
        }
    }
}
