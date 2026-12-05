using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for UI-05 (tall dialogs on small screens): <see cref="CadDialogFit"/> clamping to the owner
    /// monitor's work area, pinned header/footer with scrolling body, footer divider line while scrollable, and all ten
    /// tall and borderline dialogs. Window-free (no window shown).
    /// </summary>
    public sealed class TallDialogsFitTests
    {
        [Fact]
        public void CadDialogFit_PureFit_ClampsToSmallWorkArea_HonoursSecondMonitor_AndLeavesBigScreenUnchanged()
        {
            // Design 1040 x 760 on 1280 x 688 work area, owner centred -> (120, 0, 1040, 688).
            var smallPrimary = new Rect(0, 0, 1280, 688);
            Rect clamped = CadDialogFit.Fit(new Size(1040, 760), smallPrimary, smallPrimary);
            Assert.Equal(new Rect(120, 0, 1040, 688), clamped);

            // Second monitor at x = 1920 -> fitted rectangle lies completely inside it.
            var secondary = new Rect(1920, 0, 1280, 688);
            Rect onSecond = CadDialogFit.Fit(new Size(1040, 760), secondary, new Rect(1920, 0, 1280, 720));
            Assert.Equal(new Rect(2040, 0, 1040, 688), onSecond);
            Assert.True(onSecond.Left >= secondary.Left && onSecond.Right <= secondary.Right);
            Assert.True(onSecond.Top >= secondary.Top && onSecond.Bottom <= secondary.Bottom);

            // Design smaller than work area -> size unchanged, centred on owner.
            var large = new Rect(0, 0, 1920, 1040);
            var owner = new Rect(100, 50, 1400, 900);
            Rect unchanged = CadDialogFit.Fit(new Size(1040, 760), large, owner);
            Assert.Equal(1040, unchanged.Width, 6);
            Assert.Equal(760, unchanged.Height, 6);
            Assert.Equal(280, unchanged.Left, 6);
            Assert.Equal(120, unchanged.Top, 6);
        }

        [Fact]
        public void CadDialogFit_Apply_ClampsWindowToOwnerMonitorWorkArea_AndLeavesBigMonitorUnchanged()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var smallSecondary = new Rect(1920, 0, 1280, 688);
                var dialog = new Window
                {
                    Width = 1040,
                    Height = 760,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                };

                Window queried = null;
                CadDialogFit.Apply(dialog, w =>
                {
                    queried = w;
                    return smallSecondary;
                });

                Assert.Same(dialog, queried);
                Assert.Equal(1280, dialog.MaxWidth, 6);
                Assert.Equal(688, dialog.MaxHeight, 6);
                Assert.Equal(1040, dialog.Width, 6);
                Assert.Equal(688, dialog.Height, 6);
                Assert.Equal(2040, dialog.Left, 6);
                Assert.Equal(0, dialog.Top, 6);

                // Big monitor: design size stays 1040 x 760.
                var bigDialog = new Window
                {
                    Width = 1040,
                    Height = 760,
                    Left = 400,
                    Top = 100,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                };
                CadDialogFit.Apply(bigDialog, _ => new Rect(0, 0, 1920, 1040));
                Assert.Equal(1040, bigDialog.Width, 6);
                Assert.Equal(760, bigDialog.Height, 6);
                Assert.Equal(400, bigDialog.Left, 6);
                Assert.Equal(100, bigDialog.Top, 6);
            });
        }

        [Fact]
        public void PlotWindow_At688High_KeepsFooterInsideWindowAndScrollsBody_At900HighDoesNotScroll()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "plan.dxf"))
                    );

                    PlotDialogViewModel plotVm = null;
                    model.ShowPlot = vm =>
                    {
                        plotVm = vm;
                        return false;
                    };
                    model.Execute("PLOT");
                    Assert.NotNull(plotVm);

                    var window = new PlotWindow(plotVm);
                    FrameworkElement root = window.Body;

                    try
                    {
                        // State A: full size 1040 x 760 -> no scroll, transparent footer top border.
                        Layout(root, 1040, 760);

                        ScrollViewer scroll = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<ScrollViewer>()
                            .FirstOrDefault(s => s.Name == "BodyScroll");
                        Border footer = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<Border>()
                            .FirstOrDefault(b => DockPanel.GetDock(b) == Dock.Bottom);
                        Assert.NotNull(scroll);
                        Assert.NotNull(footer);
                        Assert.Equal(0.0, scroll.ScrollableHeight, 1);
                        Assert.Equal(Colors.Transparent, ((SolidColorBrush)footer.BorderBrush).Color);
                        SaveShotIfRequested(root, 1040, 760, "ui05-plot-760.png");

                        // Clamped to 688 high (1920x1080 at 150 %): footer fully inside [0, 688], all controls fit.
                        Layout(root, 1040, 688);
                        Point footerTop688 = footer.TranslatePoint(new Point(0, 0), root);
                        Point footerBottom688 = footer.TranslatePoint(new Point(0, footer.ActualHeight), root);
                        Assert.True(
                            footerTop688.Y >= 0 && footerBottom688.Y <= 688.5,
                            $"Footer out of bounds at 688: {footerTop688.Y}..{footerBottom688.Y}"
                        );
                        SaveShotIfRequested(root, 1040, 688, "ui05-plot-688.png");

                        // Below the body's natural height (~542 + header/footer ~92 = ~634), e.g. 560 high:
                        // footer stays pinned inside [0, 560], body scrolls, and the 1 px GhBorder footer line appears.
                        Layout(root, 1040, 560);
                        Assert.True(
                            scroll.ScrollableHeight > 0.0,
                            "Expected PlotWindow BodyScroll to scroll at 560 high, got ScrollableHeight="
                                + scroll.ScrollableHeight
                        );
                        Point footerTop = footer.TranslatePoint(new Point(0, 0), root);
                        Point footerBottom = footer.TranslatePoint(new Point(0, footer.ActualHeight), root);
                        Assert.True(
                            footerTop.Y >= 0 && footerBottom.Y <= 560.5,
                            $"Footer out of bounds at 560: {footerTop.Y}..{footerBottom.Y}"
                        );
                        Assert.Equal(new Thickness(0, 1, 0, 0), footer.BorderThickness);
                        Assert.Equal(Color.FromRgb(0x3A, 0x41, 0x4C), ((SolidColorBrush)footer.BorderBrush).Color);
                        SaveShotIfRequested(root, 1040, 560, "ui05-plot-560.png");

                        // At 900 high, the full body fits without scrolling and the divider goes transparent again.
                        Layout(root, 1040, 900);
                        Assert.Equal(0.0, scroll.ScrollableHeight, 1);
                        Assert.Equal(Colors.Transparent, ((SolidColorBrush)footer.BorderBrush).Color);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        [Fact]
        public void PurgeWindow_ShrinksItemTreeFirst_ThenScrollsBodyWithFooterPinned()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "purge.dxf"))
                    );

                    PurgeViewModel purgeVm = null;
                    model.ShowPurge = vm =>
                    {
                        purgeVm = vm;
                        return true;
                    };
                    model.Execute("PURGE");
                    Assert.NotNull(purgeVm);

                    var window = new PurgeWindow(purgeVm);
                    FrameworkElement root = window.Body;

                    try
                    {
                        // Full 700 high -> star-sized tree stretches, no outer scroll.
                        Layout(root, 640, 700);
                        ScrollViewer scroll = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<ScrollViewer>()
                            .FirstOrDefault(s => s.Name == "BodyScroll");
                        Border footer = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<Border>()
                            .FirstOrDefault(b => DockPanel.GetDock(b) == Dock.Bottom);
                        Assert.NotNull(scroll);
                        Assert.NotNull(footer);
                        Assert.Equal(0.0, scroll.ScrollableHeight, 1);

                        // Clamped to 600 high -> tree shrinks first, still no outer scroll.
                        Layout(root, 640, 600);
                        Assert.Equal(0.0, scroll.ScrollableHeight, 1);

                        // Very small 460 high -> body hits min height and scrolls while footer remains pinned inside.
                        Layout(root, 640, 460);
                        Assert.True(scroll.ScrollableHeight > 0.0, "Expected outer scroll at 460 high");
                        Point footerBottom = footer.TranslatePoint(new Point(0, footer.ActualHeight), root);
                        Assert.True(footerBottom.Y <= 460.5, "Footer overflowed at 460: " + footerBottom.Y);
                        Assert.Equal(Color.FromRgb(0x3A, 0x41, 0x4C), ((SolidColorBrush)footer.BorderBrush).Color);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        [Theory]
        [InlineData("AppLoadWindow.xaml")]
        [InlineData("BlocksPaletteWindow.xaml")]
        [InlineData("ExternalReferencesWindow.xaml")]
        [InlineData("PlotWindow.xaml")]
        [InlineData("PurgeWindow.xaml")]
        [InlineData("QuickCalcWindow.xaml")]
        [InlineData("FindReplaceWindow.xaml")]
        [InlineData("LayerTranslatorWindow.xaml")]
        [InlineData("PlotStyleEditorWindow.xaml")]
        [InlineData("SelectionFiltersWindow.xaml")]
        public void AllTenTallAndBorderlineDialogs_EnableCadDialogFitAndExposeBodyScrollViewer(string fileName)
        {
            string path = Path.Combine(DialogXaml.SourceFolder(), "Controls", fileName);
            XDocument doc = XDocument.Load(path);
            XElement root = doc.Root;
            Assert.NotNull(root);

            XAttribute fitAttr = root.Attributes().FirstOrDefault(a => a.Name.LocalName == "CadDialogFit.IsOn");
            Assert.NotNull(fitAttr);
            Assert.Equal("True", fitAttr.Value);

            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            bool hasBodyScroll = doc.Descendants()
                .Any(e => e.Name.LocalName == "ScrollViewer" && (string)e.Attribute(x + "Name") == "BodyScroll");
            Assert.True(hasBodyScroll, fileName + " is missing ScrollViewer x:Name=\"BodyScroll\"");
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                element.Measure(new Size(width, height));
                element.Arrange(new Rect(0, 0, width, height));
                element.UpdateLayout();
            }
        }

        private static void SaveShotIfRequested(FrameworkElement root, double width, double height, string fileName)
        {
            string dir = Environment.GetEnvironmentVariable("UICD_SHOTS_DIR");

            if (string.IsNullOrWhiteSpace(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            int w = (int)Math.Ceiling(width);
            int h = (int)Math.Ceiling(height);
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream stream = File.Create(Path.Combine(dir, fileName)))
            {
                encoder.Save(stream);
            }
        }
    }
}
