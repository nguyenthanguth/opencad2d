namespace OpenCAD2D
{
    /// <summary>
    /// How <see cref="CadRender"/> draws a space with no window: which space, what part of it, how large and on what
    /// ground. Every property has a default that gives the picture of ZOOM Extents on a canvas of 1 600 pixels along its
    /// longer side, on the canvas's black.
    /// </summary>
    public sealed class CadRenderOptions
    {
        /// <summary>
        /// Gets or sets the layout drawn: its name as its tab shows it, letters of either case the same, or "Model" for model
        /// space; null, the default, for the space the drawing was left in.
        /// </summary>
        public string Layout { get; set; }

        /// <summary>
        /// Gets or sets the part of the space drawn, in its own units (model units, or millimetres of paper on a layout),
        /// fitted to the picture with no margin and centred; empty, the default, for the extents of the space with the 5 per
        /// cent margin ZOOM Extents leaves, a layout's sheet of paper among them.
        /// </summary>
        public DisplayBox Box { get; set; } = DisplayBox.Empty;

        /// <summary>
        /// Gets or sets the width of the picture in pixels. Nought, the default, takes it from <see cref="Height"/> where
        /// that is given, and else from <see cref="Dpi"/> on a layout or 1 600 pixels along the longer side in model space.
        /// </summary>
        public int Width { get; set; }

        /// <summary>
        /// Gets or sets the height of the picture in pixels. Nought, the default, takes it from <see cref="Width"/> where
        /// that is given, and else as <see cref="Width"/> does.
        /// </summary>
        public int Height { get; set; }

        /// <summary>
        /// Gets or sets the pixels to an inch of paper, 96 by default, for a layout drawn at no size of its own: a sheet of
        /// A3, 420 by 297 mm, is 1 587 by 1 123 pixels at 96 and 4 961 by 3 508 at 300 (a layout whose paper units
        /// are inches, 16.54 by 11.69, the same). It has no effect in model space, nor where <see cref="Width"/> or
        /// <see cref="Height"/> is given; the widths of lines stay the canvas's, in pixels.
        /// </summary>
        public double Dpi { get; set; } = 96.0;

        /// <summary>
        /// Gets or sets the colour of model space's ground as 0xRRGGBB: 0, the default, is the black of the canvas; 0xFFFFFF
        /// is white, on which the colour 7 is drawn black. The paper of a layout is white whatever this is.
        /// </summary>
        public int Background { get; set; }

        /// <summary>
        /// Gets or sets whether every text is drawn in its letters, however small: false, the default, is the canvas's level of
        /// detail, where a text under 5 pixels high is a solid bar of its colour (a note 150 mm high on a sheet 64 m across at
        /// 1 800 pixels is 4.2 pixels, so a bar); true draws the letters of the 150 mm note, readable once the picture is
        /// zoomed in on. Text of the same size draws more slowly, so a picture of a drawing of very many small texts takes longer.
        /// </summary>
        public bool EveryTextInLetters { get; set; }

        /// <summary>
        /// Gets or sets the pixel height below which text is drawn as the canvas draws small text (a solid bar of its colour);
        /// text at or above this height is drawn in its letters. Null, the default, keeps the canvas's threshold (5 pixels); 0
        /// draws every text in its letters, as <see cref="EveryTextInLetters"/> true does. Negative, NaN or infinite values are
        /// refused.
        /// </summary>
        public double? SmallTextPixels { get; set; }

        /// <summary>
        /// Gets or sets whether the picture shows what a plot draws: the layers whose Plot is off left out (Defpoints, and the
        /// frame of a viewport on one, though the viewport still shows its model space), every colour through the plot style table
        /// (<see cref="PlotStyle"/>), transparent only where the page setup plots transparency, on white paper whatever <see cref="Background"/> is. False, the default, is the canvas's
        /// picture, which draws every layer. A layout whose viewport frame is on Defpoints has the frame in the default picture
        /// and not in the preview; a layer set to plot nothing is drawn by one and not by the other. The size, the part and the
        /// level of detail are the canvas's either way (lines are the canvas's pixels, not the plotter's millimetres).
        /// </summary>
        public bool PlotPreview { get; set; }

        /// <summary>
        /// Gets or sets the plot style table a <see cref="PlotPreview"/> draws through, by its file name as
        /// <c>monochrome.ctb</c> (read from the document's <see cref="CadDocument.PlotStyleFolder"/>); empty for none, the colours
        /// of the objects; null, the default, for the table the page setup of the space has. A name that is none of the folder's tables nor one the presenter makes is not refused: the preview is drawn as a plot naming a missing table plots (a name with <c>monochrome</c> or <c>grayscale</c> in it as those tables, any other in the colours of the objects). It has no effect without
        /// <see cref="PlotPreview"/>.
        /// </summary>
        public string PlotStyle { get; set; }
    }
}
