using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper;
using GeometryHelper.Dxf;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The previews of the style dialogs: a drawing of their own (a sample text, sample dimensions) drawn by the canvas's own
    /// renderer, in the fonts of the drawing the dialog edits, scaled to fit a picture of a size, as AutoCAD's dialogs show
    /// theirs, so that an SHX font, a slant or an arrowhead looks as the drawing will.
    /// </summary>
    public static partial class CadStylePreview
    {
        /// <summary>The sample text of the Text Style dialog, as AutoCAD's.</summary>
        public const string SampleText = "AaBbCcD 123";

        /// <summary>
        /// Draws the sample text of a style's settings: a drawing of its own with the style and one TEXT of it, its width,
        /// slant, backwards and upside down as the style says, as TEXT writes it.
        /// </summary>
        /// <param name="settings">The settings of the style.</param>
        /// <param name="fonts">The fonts of the drawing edited.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture.</returns>
        public static BitmapSource Text(CadTextStyleSettings settings, CadFonts fonts, int width, int height) =>
            Text(settings, fonts, width, height, null);

        // As the other, with the folder of the drawing edited, whose fonts its words are drawn in; null for a drawing of no file.
        internal static BitmapSource Text(
            CadTextStyleSettings settings,
            CadFonts fonts,
            int width,
            int height,
            string drawingFolder
        )
        {
            var database = new DxfDatabase("AC1027");

            try
            {
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Preview" });
                DxfTextStyleTableRecord style = database.TextStyleTable["Preview"];
                style.FileName = settings.FileName ?? string.Empty;
                style.BigFontFileName = settings.BigFontFileName ?? string.Empty;
                style.XScale = settings.WidthFactor > 0.0 ? settings.WidthFactor : 1.0;
                style.ObliquingAngle =
                    Math.Max(-85.0, Math.Min(85.0, settings.ObliqueAngle * 180.0 / Math.PI)) * Math.PI / 180.0;
                style.Font = settings.Font;
                var text = new DxfDBText
                {
                    Position = new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    TextString = SampleText,
                    TextStyleName = "Preview",
                    WidthFactor = style.XScale,
                    Oblique = style.ObliquingAngle,
                    IsMirroredInX = settings.Backwards,
                    IsMirroredInY = settings.UpsideDown,
                };
                database.ModelSpace.AppendEntity(text);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug("CadStylePreview: the sample text was not drawn: " + exception.Message);
            }

            // The box of a TrueType text is the canvas's to measure, not the display list's: the sample is fitted to the box its
            // letters take, about three quarters of the height each, mirrored as it is.
            double across =
                SampleText.Length * 10.0 * 0.75 * (settings.WidthFactor > 0.0 ? settings.WidthFactor : 1.0)
                + 10.0 * Math.Abs(Math.Tan(Math.Min(1.5, Math.Abs(settings.ObliqueAngle))));
            var fit = new DisplayBox(
                settings.Backwards ? -across : 0.0,
                settings.UpsideDown ? -10.0 : -3.0,
                settings.Backwards ? 0.0 : across,
                settings.UpsideDown ? 3.0 : 10.0
            );
            return Draw(database, fonts, width, height, fit, drawingFolder: drawingFolder);
        }

        /// <summary>Draws the sample dimensions of a dimension style's variables, as <see cref="CadDimStyleEditor.Samples"/> makes them.</summary>
        /// <param name="source">The drawing edited, whose text styles the samples take.</param>
        /// <param name="values">The variables by name.</param>
        /// <param name="fonts">The fonts of the drawing edited.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture; of the parts alone where the variables do not make a style.</returns>
        public static BitmapSource Dimensions(
            DxfDatabase source,
            System.Collections.Generic.IDictionary<string, object> values,
            CadFonts fonts,
            int width,
            int height
        )
        {
            DxfDatabase database;

            try
            {
                database = CadDimStyleEditor.Samples(source, values);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug("CadStylePreview: the sample dimensions were not drawn: " + exception.Message);
                database = new DxfDatabase("AC1027");
            }

            return Draw(database, fonts, width, height, new DisplayBox(0.0, 0.0, 0.0, 0.0));
        }

        /// <summary>
        /// Draws the sample multileader of a multileader style's settings, as <see cref="CadMLeaderStyleEditor.Sample"/> makes
        /// it: the words "Default Text" in the style, its arrow down on the left and its landing up on the right, made as
        /// MLEADER makes one, in the font of the text style the settings name in the drawing edited.
        /// </summary>
        /// <param name="source">The drawing edited, whose text style's font the words take.</param>
        /// <param name="settings">The settings of the style.</param>
        /// <param name="fonts">The fonts of the drawing edited.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture; of the parts alone where the settings do not make a style.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public static BitmapSource MLeader(
            DxfDatabase source,
            CadMLeaderStyleSettings settings,
            CadFonts fonts,
            int width,
            int height
        )
        {
            return Draw(
                CadMLeaderStyleEditor.Sample(source, settings),
                fonts,
                width,
                height,
                new DisplayBox(0.0, 0.0, 0.0, 0.0)
            );
        }

        /// <summary>
        /// Draws a block of a drawing as the Blocks palette shows it: an INSERT of it at the origin, copied with the block into a
        /// drawing of its own, zoomed to what it draws, white on the black ground of the canvas. The drawing given gets the INSERT
        /// copied (an entity added to its model space), so a copy of the drawing edited is given, not the drawing itself.
        /// </summary>
        /// <param name="scratch">A copy of the drawing the block is in, which the INSERT is added to.</param>
        /// <param name="name">The name of the block.</param>
        /// <param name="fonts">The fonts of the drawing.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing has no block of the name.</exception>
        public static BitmapSource Block(DxfDatabase scratch, string name, CadFonts fonts, int width, int height)
        {
            if (scratch == null)
            {
                throw new ArgumentNullException(nameof(scratch));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (!scratch.BlockTable.Has(name))
            {
                throw new ArgumentException("The drawing has no block " + name + ".", nameof(name));
            }

            var carrier = new DxfBlockReference(
                new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                scratch.BlockTable[name]
            );
            scratch.ModelSpace.AppendEntity(carrier);
            var database = new DxfDatabase("AC1027");
            CadCommands.TakeRecordsForPicture(database, scratch);
            scratch.WblockCloneObjects(new[] { carrier }, database.ModelSpace);
            return Draw(database, fonts, width, height, new DisplayBox(0.0, 0.0, 0.0, 0.0));
        }

        /// <summary>
        /// Draws an arrowhead as the arrowhead lists of AutoCAD's dialogs show it: a leader two arrows long pointing left, its
        /// arrow one long, as a leader draws it, white on the black ground of the canvas. One of AutoCAD's arrowheads (as
        /// <see cref="CadArrowheads.Names"/> lists them) is drawn in a drawing of its own; a user arrow is the block of its name
        /// in the drawing given, which gets the leader added to its model space, so a copy of the drawing edited is given.
        /// </summary>
        /// <param name="scratch">A copy of the drawing a user arrow's block is in; null for AutoCAD's arrowheads.</param>
        /// <param name="name">The name of the arrowhead, as "Closed filled", or of a user arrow's block.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture; of the line alone where the drawing has no block of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null, or the drawing is null for a user arrow.</exception>
        public static BitmapSource Arrowhead(DxfDatabase scratch, string name, int width, int height)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            bool own = CadArrowheads.Names.Contains(name, StringComparer.OrdinalIgnoreCase);

            if (!own && scratch == null)
            {
                throw new ArgumentNullException(nameof(scratch));
            }

            DxfDatabase database = own ? new DxfDatabase("AC1027") : scratch;
            DxfBlockTableRecord block = CadArrowheads.Ensure(database, name);
            var leader = new DxfLeader();
            leader.AppendVertex(new GeometryHelper.Geometry.GeoPoint3(0, 0, 0));
            leader.AppendVertex(new GeometryHelper.Geometry.GeoPoint3(2, 0, 0));
            database.ModelSpace.AppendEntity(leader);
            leader.Dimasz = 1.0;
            leader.Dimscale = 1.0;

            if (block != null)
            {
                leader.Dimldrblk = block;
            }

            // The user arrow's drawing is drawn whole: only the leader is wanted, so the rest is fitted out of the picture.
            var fit = new DisplayBox(-0.55, -0.6, 2.0, 0.6);
            return own ? Draw(database, null, width, height, fit) : DrawLeader(database, leader, width, height, fit);
        }

        /// <summary>
        /// The picture of an entry of an arrowhead list, 22 by 12 pixels, as <see cref="Arrowhead"/> draws it: one of AutoCAD's
        /// arrowheads in a drawing of its own, a user arrow's block from the drawing <paramref name="drawing"/> gives, copied
        /// alone with what it brings (its layers, linetypes and styles, the blocks it holds) into a small drawing, so that a
        /// drawing of 300 000 lines is neither copied nor changed; null where it cannot be drawn, said at Debug as the dialog's.
        /// </summary>
        internal static BitmapSource ArrowheadEntry(string name, Func<DxfDatabase> drawing, string dialog)
        {
            try
            {
                return CadArrowheads.Names.Contains(name, StringComparer.OrdinalIgnoreCase)
                    ? Arrowhead(null, name, 22, 12)
                    : Arrowhead(UserArrowOnly(drawing(), name), name, 22, 12);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Debug(dialog + ": the arrowhead " + name + " was not drawn: " + exception.Message);
                return null;
            }
        }

        /// <summary>A drawing of its own with the block of a user arrow copied into it, as it is in <paramref name="drawing"/>; no block where the drawing has none of the name.</summary>
        private static DxfDatabase UserArrowOnly(DxfDatabase drawing, string name)
        {
            var small = new DxfDatabase("AC1027");

            if (drawing.BlockTable.Has(name) && !drawing.BlockTable[name].IsLayout)
            {
                CadMeasure.CopyBlock(drawing, small, drawing.BlockTable[name]);
            }

            return small;
        }

        /// <summary>Draws one leader of a drawing alone, in a drawing of its own made by copying it with its block.</summary>
        private static BitmapSource DrawLeader(
            DxfDatabase database,
            DxfLeader leader,
            int width,
            int height,
            DisplayBox fit
        )
        {
            var alone = new DxfDatabase("AC1027");
            database.WblockCloneObjects(new DxfEntity[] { leader }, alone.ModelSpace);
            return Draw(alone, null, width, height, fit);
        }

        /// <summary>
        /// Draws a multiline of a multiline style's settings, as the Multiline Style dialog previews one: a line with a bend,
        /// justified at zero, at scale 1, its four segments as long as the style is wide and more, made as MLINE makes one in
        /// a drawing of its own. An element drawn with a linetype the preview's drawing has not is drawn continuous.
        /// </summary>
        /// <param name="settings">The settings of the style.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public static BitmapSource Mline(DxfMlineStyleSettings settings, int width, int height)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            var database = new DxfDatabase("AC1027");
            var drawn = new DxfMlineStyleSettings
            {
                Description = string.Empty,
                Filled = settings.Filled,
                FillColor = settings.FillColor,
                StartAngle = settings.StartAngle,
                EndAngle = settings.EndAngle,
                ShowMiters = settings.ShowMiters,
                StartSquareCap = settings.StartSquareCap,
                StartInnerArcs = settings.StartInnerArcs,
                StartRoundCap = settings.StartRoundCap,
                EndSquareCap = settings.EndSquareCap,
                EndInnerArcs = settings.EndInnerArcs,
                EndRoundCap = settings.EndRoundCap,
            };
            drawn.Elements.Clear();

            foreach (DxfMlineStyleElement element in settings.Elements)
            {
                string linetype = database.LinetypeTable.Has(element.Linetype ?? string.Empty)
                    ? element.Linetype
                    : "BYLAYER";
                drawn.Elements.Add(new DxfMlineStyleElement(element.Offset, element.Color, linetype));
            }

            double span =
                settings.Elements.Count == 0
                    ? 1.0
                    : settings.Elements.Max(e => e.Offset) - settings.Elements.Min(e => e.Offset);
            double unit = span > 1E-9 ? span : 1.0;
            var builder = new DxfMlineBuilder(database.AddMlineStyle("PREVIEW", drawn))
            {
                Justification = DxfMlineJustification.Zero,
            };

            foreach (var point in new[] { (0.0, 0.0), (5.0, 0.0), (8.0, -2.5), (12.0, -2.5) })
            {
                builder.Points.Add(new GeometryHelper.Geometry.GeoPoint3(point.Item1 * unit, point.Item2 * unit, 0.0));
            }

            database.ModelSpace.AppendEntity(builder.Build());
            return Draw(database, null, width, height, new DisplayBox(0.0, -3.5 * unit, 12.0 * unit, 1.0 * unit));
        }

        /// <summary>The picture of model space of a drawing, as the attach dialog and the External References palette preview an external reference.</summary>
        internal static BitmapSource Drawing(DxfDatabase database, CadFonts fonts, int width, int height) =>
            Draw(database, fonts, width, height, DisplayBox.Empty);

        /// <summary>The picture of a layout of a drawing, as the Sheet Set Manager previews a sheet: its paper drawn white with what is on it, zoomed to fit; model space where the drawing has no layout of that name.</summary>
        internal static BitmapSource Layout(
            DxfDatabase database,
            string layoutName,
            CadFonts fonts,
            int width,
            int height
        ) => Draw(database, fonts, width, height, DisplayBox.Empty, 0xD0D4DA, 1, layoutName);

        /// <summary>
        /// The thumbnail of a page of a PDF, as the Attach PDF Underlay dialog lists it: the page drawn by the presenter's own display
        /// of PDF underlays, at scale 1 on white, filling the picture; null where the file cannot be read or has not the page.
        /// </summary>
        internal static BitmapSource PdfPage(string path, int page, int width, int height)
        {
            try
            {
                PdfDocument pdf = CadPdfCache.Get(path, out _);

                if (pdf == null || page < 1 || page > pdf.Pages.Count)
                {
                    return null;
                }

                var database = new DxfDatabase("AC1032");
                DxfDBDictionary underlays = DxfPdfDefinition.CreatePdfDictionary(database);
                var definition = new DxfPdfDefinition(
                    path,
                    page.ToString(System.Globalization.CultureInfo.InvariantCulture)
                );
                underlays.SetAt("page", definition);
                database.ModelSpace.AppendEntity(new DxfPdfUnderlay(definition));
                PdfPage size = pdf.Pages[page - 1];
                return Draw(
                    database,
                    null,
                    width,
                    height,
                    new DisplayBox(0.0, 0.0, size.WidthInches, size.HeightInches),
                    0xFFFFFF,
                    0
                );
            }
            catch (Exception exception)
                when (exception is System.IO.IOException
                    || exception is InvalidOperationException
                    || exception is ArgumentException
                )
            {
                return null;
            }
        }

        // The display's box of a TrueType text is a guess of 0.6 of its height a letter, past which "UNIT" in Times reaches: the
        // box grown by the letters of each text, so that a picture holds the whole of a word. Items of layers that are off,
        // which DisplayList2.ExtentsBounds takes, stay out.
        private static DisplayBox InkBounds(DisplayList2 display)
        {
            DisplayBox bounds = display.Bounds;

            foreach (DisplayItem2 item in display.Items)
            {
                if (item is DisplayText2)
                {
                    bounds = bounds.Union(CadTextExtents.Of(item));
                }
            }

            return bounds;
        }

        /// <summary>Draws model space of a drawing, zoomed to what it draws and a box given, white on the black ground of the canvas.</summary>
        private static BitmapSource Draw(
            DxfDatabase database,
            CadFonts fonts,
            int width,
            int height,
            DisplayBox fit,
            int background = 0x000000,
            int pdfFrame = 1,
            string layoutName = null,
            string drawingFolder = null
        )
        {
            CadDocument document =
                drawingFolder == null
                    ? CadDocument.From(database, "preview.dxf")
                    : CadDocument.From(database, System.IO.Path.Combine(drawingFolder, "preview.dxf"), true);
            document.PdfFrame = pdfFrame;

            if (fonts != null)
            {
                document.Fonts = fonts;
            }

            var view = new CadView(width, height);
            CadSpace space =
                layoutName == null
                    ? document.ModelSpace
                    : document.Spaces.FirstOrDefault(s =>
                        !s.IsModel && string.Equals(s.Name, layoutName, StringComparison.OrdinalIgnoreCase)
                    ) ?? document.ModelSpace;
            // A whole drawing shown as a reference's preview (no box given) is fitted by the display's box, as before.
            DisplayBox bounds =
                !space.IsModel ? space.PaperBounds
                : fit.IsEmpty ? document.GetDisplay(space).Bounds
                : InkBounds(document.GetDisplay(space));
            bounds = bounds.IsEmpty ? fit : bounds.Union(fit);

            if (!bounds.IsEmpty)
            {
                view.ZoomTo(bounds, 0.08);
            }

            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var bitmap = new WriteableBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32, null);
            bitmap.Lock();

            try
            {
                using (SKSurface surface = SKSurface.Create(info, bitmap.BackBuffer, bitmap.BackBufferStride))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(
                        surface.Canvas,
                        document,
                        space,
                        view,
                        new CanvasOptions { Background = background }
                    );
                    surface.Canvas.Flush();
                }

                bitmap.AddDirtyRect(new System.Windows.Int32Rect(0, 0, width, height));
            }
            finally
            {
                bitmap.Unlock();
            }

            bitmap.Freeze();
            return bitmap;
        }
    }
}
