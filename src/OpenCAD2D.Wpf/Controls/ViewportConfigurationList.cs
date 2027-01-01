using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One entry of the View tab's Viewport Configuration list: its name, the tiles of its picture and the line that makes the
    /// configuration, as the list sends it to the command line.
    /// </summary>
    public sealed class ViewportConfigurationItem
    {
        internal ViewportConfigurationItem(string name, string commandLine, params Rect[] tiles)
        {
            Name = name;
            CommandLine = commandLine;
            Tiles = Array.AsReadOnly(tiles);
        }

        /// <summary>Gets the name AutoCAD 2021 gives it, "Four: Right".</summary>
        public string Name { get; }

        /// <summary>Gets the command line the entry starts: "-VPORTS 3 Right", the command with the answers it is given.</summary>
        public string CommandLine { get; }

        /// <summary>
        /// Gets the tiles of its picture on the frame of the picture, a square 16 wide with its corner at (0, 0): a Two: Vertical is
        /// two tiles 8 wide and 16 high, a Four: Right one tile 11 wide and three 5 wide and a third of 16 high.
        /// </summary>
        public IReadOnlyList<Rect> Tiles { get; }
    }

    /// <summary>
    /// The twelve configurations of the View tab's Viewport Configuration list in the order of AutoCAD 2021's, each with the
    /// picture the list shows beside its name: the tiles filled #4A5361 with an edge #C9D1DB a pixel wide, on a 24 grid with the
    /// frame, 16 square, drawn from (4, 4), as the app UI design's board shows them. The pictures are geometry, not bitmaps.
    /// </summary>
    public static class ViewportConfigurationList
    {
        /// <summary>The side of the grid a picture is drawn on, and the size it is shown at, in pixels.</summary>
        public const double PictureSize = 24.0;

        /// <summary>Where the frame of the tiles starts on the grid, in both directions.</summary>
        public const double FrameStart = 4.0;

        /// <summary>The side of the frame of the tiles.</summary>
        public const double FrameSize = 16.0;

        private const double Third = FrameSize / 3.0;

        private static readonly Dictionary<string, DrawingImage> Pictures = new Dictionary<string, DrawingImage>(
            StringComparer.Ordinal
        );

        /// <summary>Gets the twelve entries in the order of the list: Single, then Two, Three and Four.</summary>
        public static IReadOnlyList<ViewportConfigurationItem> Items { get; } =
            Array.AsReadOnly(
                new[]
                {
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.single"),
                        "-VPORTS SI",
                        new Rect(0, 0, 16, 16)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.two-vertical"),
                        "-VPORTS 2 Vertical",
                        new Rect(0, 0, 8, 16),
                        new Rect(8, 0, 8, 16)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.two-horizontal"),
                        "-VPORTS 2 Horizontal",
                        new Rect(0, 0, 16, 8),
                        new Rect(0, 8, 16, 8)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.three-right"),
                        "-VPORTS 3 Right",
                        new Rect(0, 0, 8, 8),
                        new Rect(0, 8, 8, 8),
                        new Rect(8, 0, 8, 16)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.three-left"),
                        "-VPORTS 3 Left",
                        new Rect(0, 0, 8, 16),
                        new Rect(8, 0, 8, 8),
                        new Rect(8, 8, 8, 8)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.three-above"),
                        "-VPORTS 3 Above",
                        new Rect(0, 0, 16, 8),
                        new Rect(0, 8, 8, 8),
                        new Rect(8, 8, 8, 8)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.three-below"),
                        "-VPORTS 3 Below",
                        new Rect(0, 0, 8, 8),
                        new Rect(8, 0, 8, 8),
                        new Rect(0, 8, 16, 8)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.three-vertical"),
                        "-VPORTS 3 Vertical",
                        new Rect(0, 0, Third, 16),
                        new Rect(Third, 0, Third, 16),
                        new Rect(2 * Third, 0, Third, 16)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.three-horizontal"),
                        "-VPORTS 3 Horizontal",
                        new Rect(0, 0, 16, Third),
                        new Rect(0, Third, 16, Third),
                        new Rect(0, 2 * Third, 16, Third)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.four-equal"),
                        "-VPORTS 4",
                        new Rect(0, 0, 8, 8),
                        new Rect(8, 0, 8, 8),
                        new Rect(0, 8, 8, 8),
                        new Rect(8, 8, 8, 8)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.four-right"),
                        "-VPORTS 4Right",
                        new Rect(0, 0, 11, 16),
                        new Rect(11, 0, 5, Third),
                        new Rect(11, Third, 5, Third),
                        new Rect(11, 2 * Third, 5, Third)
                    ),
                    new ViewportConfigurationItem(
                        CadTexts.Get("ui.viewport-configuration.four-left"),
                        "-VPORTS 4Left",
                        new Rect(0, 0, 5, Third),
                        new Rect(0, Third, 5, Third),
                        new Rect(0, 2 * Third, 5, Third),
                        new Rect(5, 0, 11, 16)
                    ),
                }
            );

        /// <summary>
        /// Gets the picture of an entry: its tiles as rectangles of one geometry on the 24 grid, filled #4A5361 and edged #C9D1DB a
        /// pixel wide with mitred corners, frozen so that any thread may show it.
        /// </summary>
        /// <param name="name">The name of an entry of <see cref="Items"/>, or its command line.</param>
        /// <returns>The picture; null for a name that is none of them.</returns>
        public static DrawingImage PictureOf(string name)
        {
            ViewportConfigurationItem item = Items.FirstOrDefault(i =>
                string.Equals(i.Name, name, StringComparison.Ordinal)
                || string.Equals(i.CommandLine, name, StringComparison.Ordinal)
            );

            if (item == null)
            {
                return null;
            }

            lock (Pictures)
            {
                if (!Pictures.TryGetValue(item.Name, out DrawingImage picture))
                {
                    Pictures[item.Name] = picture = Draw(item);
                }

                return picture;
            }
        }

        private static DrawingImage Draw(ViewportConfigurationItem item)
        {
            var tiles = new GeometryGroup { FillRule = FillRule.Nonzero };

            foreach (Rect tile in item.Tiles)
            {
                tiles.Children.Add(
                    new RectangleGeometry(new Rect(FrameStart + tile.X, FrameStart + tile.Y, tile.Width, tile.Height))
                );
            }

            var fill = new SolidColorBrush(Color.FromRgb(0x4A, 0x53, 0x61));
            var edge = new Pen(new SolidColorBrush(Color.FromRgb(0xC9, 0xD1, 0xDB)), 1.0)
            {
                LineJoin = PenLineJoin.Miter,
            };
            var group = new DrawingGroup
            {
                ClipGeometry = new RectangleGeometry(new Rect(0, 0, PictureSize, PictureSize)),
            };
            group.Children.Add(
                new GeometryDrawing(
                    Brushes.Transparent,
                    null,
                    new RectangleGeometry(new Rect(0, 0, PictureSize, PictureSize))
                )
            );
            group.Children.Add(new GeometryDrawing(fill, edge, tiles));
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }
    }

    /// <summary>Turns the name of an entry of <see cref="ViewportConfigurationList"/> into its picture, for the image beside the name in the list.</summary>
    public sealed class ViewportPictureConverter : IValueConverter
    {
        /// <summary>Turns a name, or a command line, into its picture.</summary>
        /// <param name="value">The name or command line, as a text; anything else counts as no name.</param>
        /// <param name="targetType">Not used.</param>
        /// <param name="parameter">Not used.</param>
        /// <param name="culture">Not used.</param>
        /// <returns>The picture; null for a name that is none of the list's.</returns>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            ViewportConfigurationList.PictureOf(value as string);

        /// <summary>Not supported: the name is read, never written back.</summary>
        /// <param name="value">Not used.</param>
        /// <param name="targetType">Not used.</param>
        /// <param name="parameter">Not used.</param>
        /// <param name="culture">Not used.</param>
        /// <returns>Nothing; it throws.</returns>
        /// <exception cref="NotSupportedException">Always.</exception>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
