using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for eligible LOW (size S) audit23 findings in Controls, Rendering, and Tools (#62–#69).
    /// Every test runs without showing any OS window or dialog and without touching %AppData%\OpenCAD2D.
    /// </summary>
    public sealed class Audit23LowUiTests
    {
        private static void OnSta(Action action, int timeoutMs = 15000)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            })
            {
                IsBackground = true,
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(timeoutMs), "STA test thread timed out.");

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }

        // ---- #62: HatchSettingsWindow.OnOk refuses to close while Model.Message is non-empty ----

        [Fact]
        public void Audit23_62_HatchSettingsWindow_OnOk_DoesNotCloseWhenModelHasErrorMessage()
        {
            OnSta(() =>
            {
                var doc = CadDocument.From(CadTemplate.CreateMetric(), "h.dxf");
                var vm = new HatchSettingsViewModel(doc, new CadHatchSettings(), false);
                vm.GapTolerance = "99999";
                Assert.False(string.IsNullOrEmpty(vm.Message));

                var window = new HatchSettingsWindow(vm);
                MethodInfo onOk = typeof(HatchSettingsWindow).GetMethod(
                    "OnOk",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );

                // If OnOk tries to set DialogResult = true on an unshown Window, WPF throws InvalidOperationException.
                onOk.Invoke(window, new object[] { window, new RoutedEventArgs() });
            });
        }

        // ---- #64: CadStylePreview.ArrowheadEntry matches standard arrowhead names case-insensitively ----

        [Fact]
        public void Audit23_64_CadStylePreview_ArrowheadEntry_MatchesStandardNameCaseInsensitively()
        {
            OnSta(() =>
            {
                bool copyCalled = false;
                var picture = CadStylePreview.ArrowheadEntry(
                    "closed filled",
                    () =>
                    {
                        copyCalled = true;
                        return new DxfDatabase("AC1027");
                    },
                    "Test"
                );

                Assert.NotNull(picture);
                Assert.False(copyCalled, "Standard arrowhead name matched case-insensitively must not clone database.");
            });
        }

        // ---- #66: CadPrintWriter rejects overflowing huge sheet & PlotPrintJob rejects Infinity ----

        [Fact]
        public void Audit23_66_PlotPrintJobRejectsInfinity_AndCreatePageRejectsOverflowSheet()
        {
            OnSta(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    new PlotPrintJob("t", CadPaper.Default, double.PositiveInfinity, 100.0, 1, new DrawingVisual())
                );

                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
                CadDocument doc = CadDocument.From(db, "huge.dxf");
                var settings = new CadPlotSettings
                {
                    Paper = new CadPaper("Huge", 1E200, 1E200, 0.0, 0.0, 0.0, 0.0),
                    Area = CadPlotArea.Extents,
                    FitToPaper = true,
                };

                Assert.Throws<InvalidOperationException>(() =>
                    CadPrintWriter.CreatePage(doc, doc.ModelSpace, settings, default, out _)
                );
            });
        }

        // ---- #67: CadPublisher.IsPublishFailure catches NotSupportedException (e.g. colon in path on net48) ----

        [Fact]
        public void Audit23_67_CadPublisher_IsPublishFailure_IncludesNotSupportedException()
        {
            MethodInfo isFailure = typeof(CadPublisher).GetMethod(
                "IsPublishFailure",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(isFailure);
            Assert.True((bool)isFailure.Invoke(null, new object[] { new NotSupportedException("bad colon") }));
        }

        // ---- #68: PythonInstallation handles huge minor tag and invalid InstallPath without crashing ----

        [Fact]
        public void Audit23_68_PythonInstallation_Find_HandlesOverflowVersionTagAndInvalidPath()
        {
            var entries = new[]
            {
                new PythonRegistration
                {
                    Tag = "3.999999999999",
                    Version = "3.999999999999",
                    InstallPath = @"C:\bad|path",
                },
            };

            PythonInstallation found = PythonInstallation.Find(
                configured: null,
                registered: entries,
                bundledFolder: null
            );

            Assert.False(found.IsUsable);
        }

        // ---- #69: Empty closed DisplayPolyline2 in CadGhost.Shape does not inject (0,0), while 1-point dots are kept ----

        [Fact]
        public void Audit23_69_CadGhost_DoesNotInjectOriginForEmptyClosedPolyline_AndKeepsOnePointDots()
        {
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var emptyClosed = new DisplayPolyline2(Array.Empty<double>(), true, style, "1", "0");
            var dot = new DisplayPolyline2(new[] { 10.0, 20.0 }, false, style, "2", "0");

            MethodInfo shape = typeof(CadGhost).GetMethod("Shape", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(shape);

            var emptyPaths = new List<double[]>();
            var rays = new List<DisplayRay2>();
            shape.Invoke(null, new object[] { emptyClosed, 0.1, emptyPaths, rays });
            Assert.Empty(emptyPaths);

            var dotPaths = new List<double[]>();
            shape.Invoke(null, new object[] { dot, 0.1, dotPaths, rays });
            Assert.Equal(new[] { 10.0, 20.0 }, Assert.Single(dotPaths));
        }

        [Fact]
        public void Audit23_69_TableStyleFieldLinks_Find_MatchesKeyPropertyDirectly()
        {
            OnSta(() =>
            {
                var root = new StackPanel();
                var button = new Button();
                TableStyleFieldLinks.SetKey(button, "Border:Outside");
                root.Children.Add(button);

                MethodInfo find = typeof(TableStyleFieldLinks).GetMethod(
                    "Find",
                    BindingFlags.Static | BindingFlags.NonPublic
                );
                Assert.NotNull(find);
                var found = (FrameworkElement)find.Invoke(null, new object[] { root, "Border:Outside" });

                Assert.Same(button, found);
            });
        }
    }
}
