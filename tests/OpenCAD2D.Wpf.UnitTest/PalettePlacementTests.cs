using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The palettes that open where and as big as they were left (DesignCenter, External References, QuickCalc, Sheet Set
    /// Manager and Blocks), each given a window handle and never shown, and the smallest size of those that are resized.
    /// </summary>
    public sealed class PalettePlacementTests
    {
        private static MainViewModel Open(TestFolder folder)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "plan.dxf")));
            return model;
        }

        private static void Handle(Window window) => new WindowInteropHelper(window).EnsureHandle();

        private static Window Palette(string name, Window owner, MainViewModel model)
        {
            switch (name)
            {
                case "DesignCenter":
                    return DesignCenterWindow.Open(owner, model, new DesignCenterViewModel(model), Handle);
                case "Xref":
                    return ExternalReferencesWindow.Open(owner, model, new ExternalReferencesViewModel(model), Handle);
                case "QuickCalc":
                    return QuickCalcWindow.Open(owner, model, new QuickCalcViewModel(null, null), Handle);
                case "SheetSet":
                    return SheetSetManagerWindow.Open(owner, model, new SheetSetManagerViewModel(model), Handle);
                default:
                    return BlocksPaletteWindow.Open(owner, model, model.NewBlocksPalette(), Handle);
            }
        }

        private static CadWindowPlacement Kept(string name, GlobalSettings settings) =>
            name == "DesignCenter" ? settings.DesignCenterWindow
            : name == "Xref" ? settings.ExternalReferencesWindow
            : name == "QuickCalc" ? settings.QuickCalcWindow
            : name == "SheetSet" ? settings.SheetSetWindow
            : settings.BlocksPaletteWindow;

        [Theory]
        [InlineData("DesignCenter", 700, 540)]
        [InlineData("Xref", 500, 500)]
        [InlineData("QuickCalc", 340, 480)]
        [InlineData("SheetSet", 360, 500)]
        [InlineData("Blocks", 480, 520)]
        public void APaletteOpensWhereAndAsBigAsItWasClosed(string name, double width, double height)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = Open(folder);
                    Window first = Palette(name, null, model);

                    // First opening: in the middle of the owner, as the design has it.
                    Assert.Equal(WindowStartupLocation.CenterOwner, first.WindowStartupLocation);
                    first.Left = 100;
                    first.Top = 80;
                    first.Width = width;
                    first.Height = height;
                    first.Close();

                    Window second = Palette(name, null, model);

                    try
                    {
                        Assert.Equal(WindowStartupLocation.Manual, second.WindowStartupLocation);
                        Assert.Equal(100, second.Left, 0);
                        Assert.Equal(80, second.Top, 0);
                        Assert.Equal(width, second.Width, 0);
                        Assert.Equal(height, second.Height, 0);
                        Assert.NotNull(Kept(name, GlobalSettings.Load(model.SettingsPath)));
                    }
                    finally
                    {
                        second.Close();
                    }
                }
            });
        }

        // A window closed with its owner raises no Closing of its own, so a palette left open as the app quits asks the owner.
        [Theory]
        [InlineData("DesignCenter")]
        [InlineData("Blocks")]
        public void APaletteLeftOpenAsItsOwnerCloses_IsRememberedToo(string name)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = Open(folder);
                    var owner = new Window();
                    Handle(owner);
                    Window palette = Palette(name, owner, model);
                    palette.Left = 120;
                    palette.Top = 90;

                    owner.Close();

                    CadWindowPlacement kept = Kept(name, GlobalSettings.Load(model.SettingsPath));
                    Assert.NotNull(kept);
                    Assert.Equal(120, kept.Left / kept.DpiScale, 0);
                    Assert.Equal(90, kept.Top / kept.DpiScale, 0);
                }
            });
        }

        [Theory]
        [InlineData("DesignCenter")]
        [InlineData("Xref")]
        [InlineData("QuickCalc")]
        [InlineData("Blocks")]
        public void AtItsSmallestSize_NothingOfThePaletteIsCutOff_AndItsListTakesTheExtraRoom(string name)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = Open(folder);
                    Window window = Palette(name, null, model);

                    try
                    {
                        Assert.Equal(ResizeMode.CanResize, window.ResizeMode);
                        Assert.True(window.MinWidth > 0 && window.MinWidth <= window.Width);
                        Assert.True(window.MinHeight > 0 && window.MinHeight <= 560);
                        var root = (FrameworkElement)window.Content;

                        // The Blocks palette at its widest: a box each for the X, Y and Z scale.
                        if (window is BlocksPaletteWindow blocks)
                        {
                            blocks.Model.ScaleKind = "Scale";
                        }

                        Layout(root, window.MinWidth, window.MinHeight);
                        double small = ListOf(name, root).ActualHeight;
                        List<string> outside = Outside(root, window.MinWidth);
                        Assert.True(outside.Count == 0, "Cut off: " + string.Join(", ", outside));
                        Assert.True(small >= 80, "The list is " + small + " high at the smallest size.");

                        Layout(root, window.MinWidth, 900);
                        Assert.True(ListOf(name, root).ActualHeight > small + 100);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        // 1366 by 768 at 150 % leaves a work area 485 high, less than the design's smallest DesignCenter.
        [Fact]
        public void OnAWorkArea485High_DesignCenterFitsInIt_WithNothingCutOff()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = Open(folder);
                    var window = new DesignCenterWindow(new DesignCenterViewModel(model));

                    try
                    {
                        CadDialogFit.Apply(window, w => new Rect(0, 0, 910, 485));

                        Assert.True(window.MinHeight <= 485, "MinHeight " + window.MinHeight);
                        Assert.True(window.Height <= 485, "Height " + window.Height);
                        var root = (FrameworkElement)window.Content;
                        Layout(root, window.MinWidth, 485);
                        Assert.True(ListOf("DesignCenter", root).ActualHeight >= 80);

                        foreach (Button button in RibbonWave4Harness.Descendants(root).OfType<Button>())
                        {
                            if (button.ActualHeight > 0 && !Collapsed(button, root) && !Scrolled(button, root))
                            {
                                Rect bounds = button
                                    .TransformToAncestor(root)
                                    .TransformBounds(new Rect(button.RenderSize));
                                Assert.True(bounds.Bottom <= 485.5, button.Content + " ends at " + bounds.Bottom);
                            }
                        }
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        // The 6 pixels at each edge resize the palette; a scroll bar that stands in them takes the mouse there.
        [Theory]
        [InlineData("DesignCenter")]
        [InlineData("Xref")]
        [InlineData("QuickCalc")]
        [InlineData("Blocks")]
        public void AScrollBarOfAResizedPalette_TakesTheMouseOverTheResizeBand(string name)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = Open(folder);
                    Window window = Palette(name, null, model);

                    try
                    {
                        var root = (FrameworkElement)window.Content;
                        Layout(root, window.MinWidth, window.MinHeight);
                        var viewers = RibbonWave4Harness.Descendants(root).OfType<ScrollViewer>().ToList();
                        Assert.NotEmpty(viewers);

                        foreach (ScrollViewer viewer in viewers)
                        {
                            viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
                        }

                        Layout(root, window.MinWidth, window.MinHeight);
                        var bars = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<System.Windows.Controls.Primitives.ScrollBar>()
                            .Where(b => b.ActualWidth > 0 && b.ActualHeight > 0 && !Collapsed(b, root))
                            .ToList();
                        Assert.NotEmpty(bars);
                        Assert.All(bars, b =>
                            Assert.True(System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(b))
                        );
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        private static bool Scrolled(DependencyObject element, DependencyObject root)
        {
            for (
                element = System.Windows.Media.VisualTreeHelper.GetParent(element);
                element != null && element != root;
                element = System.Windows.Media.VisualTreeHelper.GetParent(element)
            )
            {
                if (element is ScrollViewer)
                {
                    return true;
                }
            }

            return false;
        }

        private static FrameworkElement ListOf(string name, FrameworkElement root)
        {
            IEnumerable<FrameworkElement> all = RibbonWave4Harness.Descendants(root).OfType<FrameworkElement>();

            switch (name)
            {
                case "DesignCenter":
                    return all.First(e => e.Name == "ItemList");
                case "Xref":
                    return all.First(e => e.Name == "References");
                case "QuickCalc":
                    return all.OfType<ListBox>().First();
                default:
                    return all.First(e => e.Name == "TilesScroll");
            }
        }

        // The controls a user works that end past the palette's right edge.
        private static List<string> Outside(FrameworkElement root, double width)
        {
            var outside = new List<string>();

            foreach (Control control in RibbonWave4Harness.Descendants(root).OfType<Control>())
            {
                if (
                    !(
                        control is System.Windows.Controls.Primitives.ButtonBase
                        || control is TextBox
                        || control is ComboBox
                    )
                    || Collapsed(control, root)
                    || control.ActualWidth <= 0
                )
                {
                    continue;
                }

                Rect bounds = control.TransformToAncestor(root).TransformBounds(new Rect(control.RenderSize));

                if (bounds.Right > width + 0.5)
                {
                    outside.Add(
                        control.GetType().Name
                            + " "
                            + System.Windows.Automation.AutomationProperties.GetName(control)
                            + " at "
                            + bounds.Right.ToString("0")
                    );
                }
            }

            return outside;
        }

        // A box in a row that is hidden is not on the palette, whatever size it was last arranged at.
        private static bool Collapsed(DependencyObject element, DependencyObject root)
        {
            for (
                ;
                element != null && element != root;
                element = System.Windows.Media.VisualTreeHelper.GetParent(element)
            )
            {
                if (element is UIElement ui && ui.Visibility != Visibility.Visible)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                element.Measure(new Size(width, height));
                element.Arrange(new Rect(0, 0, width, height));
                element.UpdateLayout();
            }
        }
    }
}
