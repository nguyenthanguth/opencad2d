using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Text a reader selects in a text box stays readable, as Windows draws it: the selection behind the words and the words
    /// over it in a light colour. The history above the command line selected solid blue (#1F4E79) with WPF's classic
    /// rendering, which paints the brush over the words, so a selected line vanished.
    /// </summary>
    public sealed class SelectedTextReadableTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static bool ClassicRenderingIsOn()
        {
            Type switches = typeof(TextBox).Assembly.GetType("MS.Internal.FrameworkAppContextSwitches");
            PropertyInfo property = switches.GetProperty(
                "UseAdornerForTextboxSelectionRendering",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
            );
            return (bool)property.GetValue(null);
        }

        private static double Luminance(byte r, byte g, byte b) => 0.299 * r + 0.587 * g + 0.114 * b;

        /// <summary>Draws the element and counts, inside a rectangle, the pixels of the selection's colour and the light pixels of words.</summary>
        private static void Count(
            FrameworkElement element,
            Rect inside,
            Color selection,
            string pngPath,
            out int selectionPixels,
            out int lightPixels
        )
        {
            int width = (int)Math.Ceiling(element.ActualWidth);
            int height = (int)Math.Ceiling(element.ActualHeight);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);

            if (pngPath != null)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (FileStream file = File.Create(pngPath))
                {
                    encoder.Save(file);
                }
            }

            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            selectionPixels = 0;
            lightPixels = 0;

            for (int y = (int)inside.Top; y < (int)inside.Bottom && y < height; y++)
            {
                for (int x = (int)inside.Left; x < (int)inside.Right && x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    byte a = pixels[i + 3];

                    if (a < 255)
                    {
                        continue;
                    }

                    if (
                        Math.Abs(r - selection.R) < 10
                        && Math.Abs(g - selection.G) < 10
                        && Math.Abs(b - selection.B) < 10
                    )
                    {
                        selectionPixels++;
                    }
                    else if (Luminance(r, g, b) > 150.0)
                    {
                        lightPixels++;
                    }
                }
            }
        }

        [Fact]
        public void CadAppHostRun_SetsTheSwitch_BeforeAnyTextBoxIsMade()
        {
            string before = null;
            string classic = null;
            string own = CadAppHost.ScreenshotSettingsPath;

            try
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    AppDomain domain = AppDomain.CreateDomain(
                        "selection-switch",
                        null,
                        new AppDomainSetup
                        {
                            ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
                            ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile,
                        }
                    );

                    try
                    {
                        // This assembly sets the switch as it loads; in this domain it does not, so that the run is what sets it.
                        domain.SetData(TextSelectionRendering.LeaveIt, true);
                        domain.SetData("folder", _folder.FullPath);
                        domain.DoCallBack(RunTheHostInThisDomain);
                        before = (string)domain.GetData("before");
                        classic = (string)domain.GetData("classic");
                    }
                    finally
                    {
                        AppDomain.Unload(domain);
                    }
                });
            }
            finally
            {
                if (Directory.Exists(Path.GetDirectoryName(own)))
                {
                    Directory.Delete(Path.GetDirectoryName(own), true);
                }
            }

            Assert.Equal("unset", before);
            Assert.Equal("False", classic);
        }

        private static void RunTheHostInThisDomain()
        {
            AppDomain domain = AppDomain.CurrentDomain;
            string folder = (string)domain.GetData("folder");
            MainViewModel.DefaultSettingsPath = Path.Combine(folder, "settings.json");
            domain.SetData(
                "before",
                AppContext.TryGetSwitch(CadTextSelection.AdornerSwitch, out bool set) ? set.ToString() : "unset"
            );

            // A screenshot makes the whole window, text boxes and all, and so reads the switch.
            int code = new CadAppHost("OpenCAD2D", folder).Run(
                new[] { "--screenshot", Path.Combine(folder, "switch.png") }
            );
            domain.SetData("classic", code == 0 ? ClassicRenderingIsOn().ToString() : "exit " + code);
        }

        [Fact]
        public void TheAppDrawsASelectionTheWayWindowsDoes_NotOverTheWords()
        {
            Assert.False(ClassicRenderingIsOn());
        }

        [Fact]
        public void TheHistoryAboveTheCommandLine_ShowsItsSelectedWordsOverTheSelection()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

                for (int i = 0; i < 6; i++)
                {
                    model.Say("Command: SELECTSIMILAR " + i);
                }

                var workspace = new CadWorkspace { DataContext = model };

                // In a message-only HwndSource, as WPF draws a selection only for text that is on a presentation source.
                using (
                    new HwndSource(
                        new HwndSourceParameters("HistorySelection")
                        {
                            ParentWindow = new IntPtr(-3),
                            Width = 1600,
                            Height = 960,
                            WindowStyle = 0,
                        }
                    )
                    {
                        RootVisual = workspace,
                    }
                )
                {
                    workspace.UpdateLayout();
                    ShowsItsSelectedWords(workspace.HistoryText);
                }
            });
        }

        private static void ShowsItsSelectedWords(TextBox box)
        {
            Assert.NotNull(box.SelectionTextBrush);
            Assert.InRange(box.SelectionOpacity, 0.3, 0.7);

            // On the input colour the box stands over in the app, so that the translucent selection is a solid colour to count.
            var input = Color.FromRgb(0x1A, 0x1E, 0x24);
            var accent = Color.FromRgb(0x3D, 0x9B, 0xFF);
            double a = box.SelectionOpacity;
            box.Background = new SolidColorBrush(input);
            var selected = Color.FromRgb(
                (byte)Math.Round(accent.R * a + input.R * (1 - a)),
                (byte)Math.Round(accent.G * a + input.G * (1 - a)),
                (byte)Math.Round(accent.B * a + input.B * (1 - a))
            );

            int start = box.Text.LastIndexOf("SELECTSIMILAR", StringComparison.Ordinal);
            box.Focus();
            box.Select(start, 13);
            box.UpdateLayout();
            Rect from = box.GetRectFromCharacterIndex(start);
            Rect to = box.GetRectFromCharacterIndex(start + 13);
            var inside = new Rect(from.Left, from.Top, to.Left - from.Left, from.Height);
            string png = Environment.GetEnvironmentVariable("OPENCAD2D_TEXTWIN_PNG");

            Count(box, inside, selected, png, out int selectionPixels, out int lightPixels);

            // The selection stands behind the words (most of the rectangle), and the words over it are light.
            Assert.True(selectionPixels > inside.Width * inside.Height / 2.0, "Selection pixels " + selectionPixels);
            Assert.True(lightPixels >= 30, "Light pixels of the words " + lightPixels);
        }

        [Theory]
        [InlineData("GhTextBox", "Dark")]
        [InlineData("SheetSetBox", "SheetSetDialogs")]
        public void TheSharedTextBoxStyles_KeepTheirSelectedWordsReadable(string key, string dictionary)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var resources = (ResourceDictionary)
                    Application.LoadComponent(
                        new Uri("/OpenCAD2D.Wpf;component/Themes/" + dictionary + ".xaml", UriKind.Relative)
                    );
                var box = new TextBox { Style = (Style)resources[key] };

                Assert.True(box.SelectionOpacity < 1.0, "The selection covers the words at " + box.SelectionOpacity);
                var text = Assert.IsType<SolidColorBrush>(box.SelectionTextBrush);
                Assert.True(
                    Luminance(text.Color.R, text.Color.G, text.Color.B) > 200.0,
                    "The selected words are " + text.Color
                );
            });
        }
    }
}
