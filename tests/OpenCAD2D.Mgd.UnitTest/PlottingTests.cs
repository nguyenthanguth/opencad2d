using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.PlottingServices;
using Xunit;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The devices, the page info and the order of the plot engine, in a drawing in the background and with no window.
    /// What is refused is what AutoCAD 2021 refused, measured in accoreconsole.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PlottingTests : IDisposable
    {
        private readonly Database _db = new Database(true, true);
        private readonly Database _was = HostApplicationServices.WorkingDatabase;

        public PlottingTests() => HostApplicationServices.WorkingDatabase = _db;

        public void Dispose()
        {
            HostApplicationServices.WorkingDatabase = _was;
            _db.Dispose();
        }

        private static void Refused(Runtime.ErrorStatus status, Action call) =>
            Assert.Equal(status, Assert.Throws<Runtime.Exception>(call).ErrorStatus);

        private ObjectId Model => new LayoutManager(_db).GetLayoutId("Model");

        private PlotSettings Pdf()
        {
            var setup = new PlotSettings(true);
            PlotSettingsValidator validator = PlotSettingsValidator.Current;
            validator.SetPlotConfigurationName(setup, "DWG To PDF.pc3", "ISO_A4_(210.00_x_297.00_MM)");
            validator.SetPlotType(setup, PlotType.Extents);
            validator.SetStdScaleType(setup, StdScaleType.ScaleToFit);
            return setup;
        }

        private PlotInfo Valid()
        {
            var info = new PlotInfo { Layout = Model, OverrideSettings = Pdf() };
            new PlotInfoValidator().Validate(info);
            return info;
        }

        [Fact]
        public void ThePdfDevice_AndItsSheets()
        {
            Assert.Throws<Runtime.Exception>(() => PlotConfigManager.SetCurrentConfig("nothing.pc3"));
            Refused(Runtime.ErrorStatus.DeviceNotFound, () => PlotConfigManager.SetCurrentConfig("nothing.pc3"));
            Refused(Runtime.ErrorStatus.NullPtr, () => PlotConfigManager.SetCurrentConfig(string.Empty));
            PlotConfig config = PlotConfigManager.SetCurrentConfig("dwg to pdf.PC3");
            Assert.Equal("DWG To PDF.pc3", config.DeviceName);
            Assert.Same(config, PlotConfigManager.CurrentConfig);
            Assert.Equal(1, config.DeviceType);
            Assert.True(config.IsPlotToFile);
            Assert.Equal(PlotToFileCapability.MustPlotToFile, config.PlotToFileCapability);
            Assert.Equal(".pdf", config.DefaultFileExtension);
            Refused(Runtime.ErrorStatus.NotApplicable, () => config.IsPlotToFile = false);
            Assert.Equal("ISO A4 (210.00 x 297.00 MM)", config.GetLocalMediaName("ISO_A4_(210.00_x_297.00_MM)"));
            Assert.Equal(string.Empty, config.GetLocalMediaName("bad"));

            // AutoCAD 2021: page 210 by 297, printable from (5, 17) to (205, 280).
            MediaBounds a4 = config.GetMediaBounds("ISO_A4_(210.00_x_297.00_MM)");
            Assert.Equal(new MediaBounds(new Point2d(210, 297), new Point2d(5, 17), new Point2d(205, 280)), a4);
            Assert.True(a4.IsEqualTo(a4));
            Assert.Equal(default, config.GetMediaBounds("bad"));
            Assert.Contains("ISO_A4_(210.00_x_297.00_MM)", config.CanonicalMediaNames.Cast<string>());
            Assert.Equal(".png", PlotConfigManager.SetCurrentConfig("PublishToWeb PNG.pc3").DefaultFileExtension);
            Assert.Equal(
                new[] { "None", "DWG To PDF.pc3", "PublishToWeb PNG.pc3", "PublishToWeb JPG.pc3" },
                Enumerable
                    .Range(0, PlotConfigManager.Devices.Count)
                    .Select(i => PlotConfigManager.Devices[i].DeviceName)
            );
            Assert.Contains("monochrome.ctb", PlotConfigManager.ColorDependentPlotStyles.Cast<string>());
            Assert.Equal(
                "PublishToWeb PNG.pc3",
                PlotConfigManager.get_StdConfigNames(StdConfiguration.PublishToWebPng)
            );
        }

        [Fact]
        public void AShadedPlot_SetsWhatAutoCadSets()
        {
            var setup = new PlotSettings(true);

            foreach (
                (PlotSettingsShadePlotType type, bool raster, bool wire, bool hidden) in new[]
                {
                    (PlotSettingsShadePlotType.AsDisplayed, false, true, false),
                    (PlotSettingsShadePlotType.Wireframe, false, true, false),
                    (PlotSettingsShadePlotType.Hidden, false, false, true),
                    (PlotSettingsShadePlotType.Rendered, true, false, false),
                }
            )
            {
                setup.SetShadePlot(type, ObjectId.Null);
                Assert.Equal(type, setup.ShadePlot);
                Assert.Equal((raster, wire, hidden), (setup.PlotAsRaster, setup.PlotWireframe, setup.PlotHidden));
            }

            Refused(Runtime.ErrorStatus.InvalidInput, () => setup.ShadePlot = PlotSettingsShadePlotType.VisualStyle);
            // AutoCAD 2021 (M34's review, q7) takes an object given with Hidden and drops it.
            setup.SetShadePlot(PlotSettingsShadePlotType.Hidden, _db.LayerZero);
            Assert.True(setup.ShadePlotId.IsNull);
            Assert.False(setup.PlotTransparency);
            setup.PlotTransparency = true;
            Assert.True(setup.PlotTransparency);
        }

        [Fact]
        public void APage_IsValidatedAsAutoCadValidatesIt()
        {
            var validator = new PlotInfoValidator();
            Assert.Equal(MatchingPolicy.MatchEnabled, validator.MediaMatchingPolicy);
            Assert.Equal(500, validator.MediaMatchingThreshold);
            var info = new PlotInfo();
            Refused(Runtime.ErrorStatus.NullObjectId, () => validator.Validate(info));
            info.Layout = Model;

            // A drawing made in code has no device.
            Refused(Runtime.ErrorStatus.NonePlotDevice, () => validator.Validate(info));
            Assert.False(info.IsValidated);
            info.OverrideSettings = Pdf();
            validator.Validate(info);
            Assert.True(info.IsValidated);
            Assert.Equal("DWG To PDF.pc3", info.ValidatedConfig.DeviceName);
            Assert.Equal("ISO_A4_(210.00_x_297.00_MM)", info.ValidatedSettings.CanonicalMediaName);
            Assert.NotSame(info.OverrideSettings, info.ValidatedSettings);
            Assert.NotEqual(0, info.MergeStatus & (int)MergeStatus.PlotConfigurationName);
            Assert.NotEqual(0, info.MergeStatus & (int)MergeStatus.Scale);

            var other = new PlotInfo
            {
                Layout = new LayoutManager(_db).GetLayoutId("Layout1"),
                OverrideSettings = Pdf(),
            };
            Refused(Runtime.ErrorStatus.LayoutNotCurrent, () => validator.Validate(other));

            // Sheets of one size may share a document, whatever their turn and table; others may not.
            PlotInfo same = Valid();
            Assert.True(info.IsCompatibleDocument(same));
            PlotSettings larger = Pdf();
            PlotSettingsValidator.Current.SetCanonicalMediaName(larger, "ISO_A3_(420.00_x_297.00_MM)");
            var a3 = new PlotInfo { Layout = Model, OverrideSettings = larger };
            validator.Validate(a3);
            Assert.False(info.IsCompatibleDocument(a3));
            Assert.False(new PlotInfo().IsCompatibleDocument(info));
            info.Layout = Model;
            Assert.False(info.IsValidated);
        }

        [Fact]
        public void TheEngine_RefusesACallOutOfOrder()
        {
            PlotInfo info = Valid();
            var page = new PlotPageInfo();
            Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);

            using (PlotEngine engine = PlotFactory.CreatePublishEngine())
            {
                Assert.Equal(ProcessPlotState.ForegroundPlotting, PlotFactory.ProcessPlotState);
                Refused(Runtime.ErrorStatus.PlotAlreadyStarted, () => PlotFactory.CreatePublishEngine());
                Refused(Runtime.ErrorStatus.PlotAlreadyStarted, () => PlotFactory.CreatePreviewEngine(1));

                void Order(Action call) => Refused(Runtime.ErrorStatus.InvalidEngineState, call);

                Order(() => engine.BeginDocument(info, "a", null, 1, true, "a.pdf"));
                Order(() => engine.BeginPage(page, info, true, null));
                Order(() => engine.BeginGenerateGraphics(null));
                Order(() => engine.EndGenerateGraphics(null));
                Order(() => engine.EndPage(null));
                Order(() => engine.EndDocument(null));
                Order(() => engine.EndPlot(null));
                engine.BeginPlot(null, null);
                Order(() => engine.BeginPlot(null, null));
                Order(() => engine.BeginPage(page, info, true, null));
                Order(() => engine.EndDocument(null));
                Assert.Throws<ArgumentNullException>(() => engine.BeginDocument(null, "a", null, 1, true, "a.pdf"));
                Refused(Runtime.ErrorStatus.InvalidPlotInfo, () =>
                    engine.BeginDocument(new PlotInfo(), "a", null, 1, true, "a.pdf")
                );
                Refused(Runtime.ErrorStatus.MustPlotToFile, () =>
                    engine.BeginDocument(info, "a", null, 1, false, "a.pdf")
                );

                // No window: there is no writer of PDFs, said in words, and the engine stays where it was.
                var refused = Assert.Throws<Runtime.Exception>(() =>
                    engine.BeginDocument(info, "a", null, 1, true, "a.pdf")
                );
                Assert.Equal(Runtime.ErrorStatus.NotApplicable, refused.ErrorStatus);
                Assert.Contains("window", refused.Message);
                engine.EndPlot(null);
                engine.Destroy();
                engine.Destroy();
                Assert.True(engine.IsDisposed);
                Assert.Throws<NullReferenceException>(() => engine.BeginPlot(null, null));
            }

            Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);
        }

        [Fact]
        public void TheProgressDialog_WithNoWindow_NeverCancels()
        {
            using var dialog = new PlotProgressDialog(false, 2, true);
            Assert.False(dialog.IsSingleSheetPlot);
            Assert.False(dialog.IsVisible);
            Assert.False(dialog.IsPlotCancelled);
            Assert.False(dialog.IsSheetCancelled);
            Assert.Equal(
                (0, 100, 0, 100),
                (
                    dialog.LowerPlotProgressRange,
                    dialog.UpperPlotProgressRange,
                    dialog.LowerSheetProgressRange,
                    dialog.UpperSheetProgressRange
                )
            );

            // A position set while hidden is not kept, as in AutoCAD 2021.
            dialog.PlotProgressPos = 50;
            Assert.Equal(0, dialog.PlotProgressPos);
            dialog.set_PlotMsgString(PlotMessageIndex.DialogTitle, "Batch");
            Assert.Equal("Batch", dialog.get_PlotMsgString(PlotMessageIndex.DialogTitle));
            Refused(Runtime.ErrorStatus.InvalidInput, () =>
                dialog.set_PlotMsgString(PlotMessageIndex.MessageCount, "x")
            );
            dialog.OnBeginPlot();
            dialog.IsVisible = true;
            dialog.OnBeginSheet();
            dialog.Heartbeat();
            dialog.OnEndSheet();
            dialog.PlotCancelStatus = PlotCancelStatus.CanceledByCaller;
            Assert.True(dialog.IsPlotCancelled);
            Assert.True(dialog.IsSheetCancelled);
            dialog.OnEndPlot();
            dialog.Destroy();
            Assert.Throws<NullReferenceException>(() => dialog.OnBeginPlot());
        }

        [Fact]
        public void ADrawingMadeInCode_HasNoThumbnail() => Assert.Null(_db.ThumbnailBitmap);
    }
}
