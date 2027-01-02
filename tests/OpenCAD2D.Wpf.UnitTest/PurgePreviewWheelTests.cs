using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The wheel in the Purge dialog: over the table style's preview it zooms the sample, elsewhere the page scrolls.</summary>
    public sealed class PurgePreviewWheelTests
    {
        [Fact]
        public void TheWheelOverThePreviewZooms_AndBesideItScrollsThePage()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel
                    {
                        SettingsPath = Path.Combine(folder.FullPath, "settings.json"),
                        ShowMissingShx = null,
                    };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "purge.dxf"))
                    );
                    Assert.True(CadTableStyleEditor.Add(model.Document, "SCHEDULE", null).Succeeded);
                    PurgeViewModel purge = null;
                    model.ShowPurge = shown =>
                    {
                        purge = shown;
                        return true;
                    };
                    model.Execute("PURGE");
                    purge.Selected = purge.Nodes.Single(n => n.Name == "SCHEDULE");

                    var window = new PurgeWindow(purge);
                    FrameworkElement root = window.Body;

                    try
                    {
                        // 460 high, the body scrolls.
                        Arrange(root);
                        ScrollViewer scroll = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<ScrollViewer>()
                            .Single(s => s.Name == "BodyScroll");
                        TableStylePreview preview = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<TableStylePreview>()
                            .Single();
                        TextBlock note = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<TextBlock>()
                            .Single(t => t.Text == purge.PreviewNote);
                        Assert.True(scroll.ScrollableHeight > 0.0);

                        // What can be purged is written light on the dark list, not in the black a list box starts with.
                        TextBlock all = RibbonWave4Harness
                            .Descendants(root)
                            .OfType<TextBlock>()
                            .First(t => t.Name == "Name" && t.Text == purge.Nodes[0].Name);
                        Assert.Same(window.FindResource("GhText"), all.Foreground);
                        preview.Pointer = _ => new Point(preview.ActualWidth / 2.0, preview.ActualHeight / 2.0);

                        MouseWheelEventArgs over = Wheel(preview);
                        root.UpdateLayout();
                        Assert.True(over.Handled);
                        Assert.Equal(0.0, scroll.VerticalOffset);

                        Wheel(note);
                        root.UpdateLayout();
                        Assert.True(scroll.VerticalOffset > 0.0);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        private static void Arrange(FrameworkElement root)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                root.Measure(new Size(640, 460));
                root.Arrange(new Rect(0, 0, 640, 460));
                root.UpdateLayout();
            }
        }

        // A notch of the wheel towards the user, raised as the mouse raises it: down the tree first, then up.
        private static MouseWheelEventArgs Wheel(UIElement at)
        {
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
            };
            at.RaiseEvent(args);
            return args;
        }
    }
}
