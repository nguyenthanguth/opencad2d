using System;
using System.Collections.Generic;
using System.Windows.Media;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The picture of a tool's panel folded to one button: its first item's, a vector picture as much as a bitmap.</summary>
    public class ToolPanelIconTests
    {
        private static ImageSource Vector()
        {
            var picture = new DrawingImage(
                new GeometryDrawing(Brushes.Red, null, new RectangleGeometry(new System.Windows.Rect(0, 0, 16, 16)))
            );
            picture.Freeze();
            return picture;
        }

        private static ToolRibbonPanelViewModel Panel(params object[] pictures)
        {
            var items = new List<ToolRibbonItemViewModel>();
            var read = new List<CadToolItem>();

            foreach (object picture in pictures)
            {
                var item = new CadToolItem
                {
                    Source = new object(),
                    Kind = CadToolItemKind.Button,
                    Text = "Do",
                    Image = picture,
                };
                var view = new ToolRibbonItemViewModel(null);
                view.Take(item, Array.Empty<ToolRibbonRowViewModel>());
                items.Add(view);
                read.Add(item);
            }

            var panel = new ToolRibbonPanelViewModel(new object(), false, null);
            panel.Take(
                new CadToolPanel
                {
                    Source = panel.Source,
                    Title = "Tools",
                    IsEnabled = true,
                },
                new[] { new ToolRibbonRowViewModel(items) },
                Array.Empty<ToolRibbonRowViewModel>()
            );
            return panel;
        }

        [Fact]
        public void AFoldedPanelOfVectorPictures_ShowsItsFirstItemsPicture()
        {
            ImageSource first = Vector();
            ToolRibbonPanelViewModel panel = Panel(null, first, Vector());

            Assert.Same(first, panel.IconImage);
        }

        [Fact]
        public void APictureGivenLater_IsToldToThePanelsButton()
        {
            ToolRibbonPanelViewModel panel = Panel(new object[] { null });
            var told = new List<string>();
            panel.PropertyChanged += (s, e) => told.Add(e.PropertyName);
            var item = new CadToolItem
            {
                Source = new object(),
                Kind = CadToolItemKind.Button,
                Text = "Do",
                Image = Vector(),
            };
            var view = new ToolRibbonItemViewModel(null);
            view.Take(item, Array.Empty<ToolRibbonRowViewModel>());

            panel.Take(
                new CadToolPanel
                {
                    Source = panel.Source,
                    Title = "Tools",
                    IsEnabled = true,
                },
                new[] { new ToolRibbonRowViewModel(new[] { view }) },
                Array.Empty<ToolRibbonRowViewModel>()
            );

            Assert.Same(item.Image, panel.IconImage);
            Assert.Contains("IconImage", told);
            Assert.Contains("IconGeometry", told);
        }

        [Fact]
        public void AFoldedPanelWithNoPicture_ShowsTheIconOfThePlugins()
        {
            ToolRibbonPanelViewModel panel = Panel(new object[] { null });

            Assert.Null(panel.IconImage);
            Assert.NotNull(panel.IconGeometry);
        }
    }
}
