using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// A sheet of paper a plot is laid on, as the Paper size list of AutoCAD's Plot dialog offers it: its name, its size in
    /// millimetres as the name gives it, width then height, and the margins its plotter cannot print in. ISO A3 is 420 by 297
    /// with margins of 5 at the sides and 17 above and below, a printable area of 410 by 263.
    /// </summary>
    public sealed class CadPaper
    {
        /// <summary>Makes a sheet.</summary>
        /// <param name="name">The name shown, as "ISO A3".</param>
        /// <param name="width">The width in millimetres, as the name gives it.</param>
        /// <param name="height">The height in millimetres.</param>
        /// <param name="marginLeft">The margin at the left, in millimetres.</param>
        /// <param name="marginBottom">The margin at the bottom.</param>
        /// <param name="marginRight">The margin at the right.</param>
        /// <param name="marginTop">The margin at the top.</param>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is blank, a size is not a finite number above nought, a
        /// margin is not a finite number of nought or more, or the margins leave no room on the sheet.</exception>
        public CadPaper(
            string name,
            double width,
            double height,
            double marginLeft,
            double marginBottom,
            double marginRight,
            double marginTop
        )
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (name.Trim().Length == 0)
            {
                throw new ArgumentException("A sheet has a name.", nameof(name));
            }

            if (!(width > 0.0) || !(height > 0.0) || double.IsInfinity(width) || double.IsInfinity(height))
            {
                throw new ArgumentException(
                    "A sheet is of finite sizes above nought: "
                        + width.ToString(CultureInfo.InvariantCulture)
                        + " by "
                        + height.ToString(CultureInfo.InvariantCulture)
                        + ".",
                    nameof(width)
                );
            }

            foreach (double margin in new[] { marginLeft, marginBottom, marginRight, marginTop })
            {
                if (!(margin >= 0.0) || double.IsInfinity(margin))
                {
                    throw new ArgumentException(
                        "A margin is a finite number of millimetres, nought or more.",
                        nameof(marginLeft)
                    );
                }
            }

            if (!(marginLeft + marginRight < width) || !(marginBottom + marginTop < height))
            {
                throw new ArgumentException(
                    "The margins leave no room on a sheet "
                        + width.ToString(CultureInfo.InvariantCulture)
                        + " by "
                        + height.ToString(CultureInfo.InvariantCulture)
                        + ".",
                    nameof(marginLeft)
                );
            }

            Name = name.Trim();
            Width = width;
            Height = height;
            MarginLeft = marginLeft;
            MarginBottom = marginBottom;
            MarginRight = marginRight;
            MarginTop = marginTop;
        }

        /// <summary>The fewest pixels a side of an image may have: 16.</summary>
        public const int MinPixels = 16;

        /// <summary>The most pixels a side of an image may have: 8 000.</summary>
        public const int MaxPixels = 8000;

        // The words after the size of an image in the list, "Full HD"; null for a sheet in millimetres.
        private readonly string _note;

        // AutoCAD's canonical media name where it differs from the default MM form (inch sheets such as
        // ARCH_full_bleed_D_(36.00_x_24.00_Inches)); null otherwise.
        private readonly string _canonicalName;

        /// <summary>A sheet of AutoCAD's DWG To PDF.pc3 with an explicit canonical name.</summary>
        private CadPaper(
            string name,
            double width,
            double height,
            double marginLeft,
            double marginBottom,
            double marginRight,
            double marginTop,
            string canonicalName
        )
            : this(name, width, height, marginLeft, marginBottom, marginRight, marginTop)
        {
            _canonicalName = canonicalName;
        }

        /// <summary>A size of an image: its sides in pixels, no margins.</summary>
        private CadPaper(int width, int height, string note)
            : this(
                width.ToString(CultureInfo.InvariantCulture) // not translated: a paper size's name
                    + " x "
                    + height.ToString(CultureInfo.InvariantCulture)
                    + " Pixels",
                width,
                height,
                0.0,
                0.0,
                0.0,
                0.0
            )
        {
            IsPixels = true;
            _note = note;
        }

        /// <summary>Gets the name shown, as "ISO A3", or for an image "1920 x 1080 Pixels".</summary>
        public string Name { get; }

        /// <summary>
        /// Gets whether this is the size of an image for the raster devices, OpenCAD2D PNG and JPG: its width and height
        /// are then pixels rather than millimetres, and it has no margins, the whole image being printable.
        /// </summary>
        public bool IsPixels { get; }

        /// <summary>Gets the width in millimetres, as the name gives it: 420 for ISO A3.</summary>
        public double Width { get; }

        /// <summary>Gets the height in millimetres: 297 for ISO A3.</summary>
        public double Height { get; }

        /// <summary>Gets the margin at the left of the sheet as named, in millimetres.</summary>
        public double MarginLeft { get; }

        /// <summary>Gets the margin at the bottom, in millimetres.</summary>
        public double MarginBottom { get; }

        /// <summary>Gets the margin at the right, in millimetres.</summary>
        public double MarginRight { get; }

        /// <summary>Gets the margin at the top, in millimetres.</summary>
        public double MarginTop { get; }

        /// <summary>Gets the name as the Paper size list shows it: <c>ISO A3 (420.00 x 297.00 MM)</c>, <c>ARCH full bleed D (36.00 x 24.00 Inches)</c>, or for an image <c>1920 x 1080 Pixels (Full HD)</c>.</summary>
        public string Label =>
            _custom ? CadTexts.Get("cmd.paper.custom")
            : IsPixels ? Name + " (" + _note + ")"
            : _canonicalName != null ? _canonicalName.Replace('_', ' ')
            : Name + " (" + Mm(Width) + " x " + Mm(Height) + " MM)"; // not translated: a paper size's name

        /// <summary>
        /// Gets the name as a DXF keeps it in a layout's group 4, AutoCAD's <c>CanonicalMediaName</c>: the name's spaces as
        /// underscores, then the size, <c>ISO_A3_(420.00_x_297.00_MM)</c> or <c>ARCH_full_bleed_D_(36.00_x_24.00_Inches)</c>.
        /// An image is named the same way, <c>1920_x_1080_Pixels_(1920.00_x_1080.00_MM)</c>, the DXF layer taking a name that
        /// ends in a size alone; the layout keeps its units as pixels (group 72 = 2), which <see cref="CadPlotSettings.Read"/>
        /// reads back as the image's size.
        /// </summary>
        public string CanonicalName => _canonicalName ?? MmCanonicalName;

        /// <summary>Gets the millimetre-suffixed canonical name accepted by <see cref="GeometryHelper.Dxf.DxfPlotSettings.CanonicalMediaName"/>.</summary>
        internal string MmCanonicalName => Name.Replace(' ', '_') + "_(" + Mm(Width) + "_x_" + Mm(Height) + "_MM)";

        /// <summary>
        /// Gets the sizes of an image the raster devices offer, in the order of the list: 1280 by 720 (HD), 1600 by 1200
        /// (UXGA), 1920 by 1080 (Full HD), 2560 by 1440 (QHD) and 3840 by 2160 (4K UHD).
        /// </summary>
        public static IReadOnlyList<CadPaper> PixelSizes { get; } =
            Array.AsReadOnly(
                new[]
                {
                    new CadPaper(1280, 720, "HD"),
                    new CadPaper(1600, 1200, "UXGA"),
                    new CadPaper(1920, 1080, "Full HD"), // not translated: a paper size's name
                    new CadPaper(2560, 1440, "QHD"),
                    new CadPaper(3840, 2160, "4K UHD"), // not translated: a paper size's name
                }
            );

        /// <summary>Gets the size of an image a raster device starts on: 1920 by 1080 pixels, Full HD.</summary>
        public static CadPaper DefaultPixels => PixelSizes[2];

        /// <summary>Gets the last entry of the Paper size list of a raster device, "Custom…", which asks for a width and a height; it is no size to plot on.</summary>
        public static CadPaper CustomPixelsChoice { get; } =
            new CadPaper(MinPixels, MinPixels, null) { _custom = true };

        // Whether this is the Custom… entry.
        private bool _custom;

        /// <summary>Gets whether this is <see cref="CustomPixelsChoice"/>.</summary>
        public bool IsCustomChoice => _custom;

        /// <summary>
        /// Makes a size of an image of the user's own, as Custom Image Size makes it: <c>2480 x 1754 Pixels (Custom)</c>.
        /// </summary>
        /// <param name="width">The width in pixels, <see cref="MinPixels"/> to <see cref="MaxPixels"/>.</param>
        /// <param name="height">The height in pixels, as the width.</param>
        /// <returns>The size: the listed one where it is one of <see cref="PixelSizes"/>.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a side is outside 16 to 8 000.</exception>
        public static CadPaper Pixels(int width, int height)
        {
            if (width < MinPixels || width > MaxPixels)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(width),
                    width,
                    "A side of an image is 16 to 8 000 pixels."
                );
            }

            if (height < MinPixels || height > MaxPixels)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(height),
                    height,
                    "A side of an image is 16 to 8 000 pixels."
                );
            }

            foreach (CadPaper listed in PixelSizes)
            {
                if ((int)listed.Width == width && (int)listed.Height == height)
                {
                    return listed;
                }
            }

            return new CadPaper(width, height, "Custom"); // not translated: a paper size's name
        }

        /// <summary>
        /// Gets the sheets the built-in PDF plotter offers, in the order of the list: first the 5 landscape ISO sheets —
        /// ISO A0 (1 189 by 841, AutoCAD's portrait ISO A0 turned 90° so margins are 17 at the sides and 5 above and
        /// below) and ISO A1 to A4 (841 by 594 to 297 by 210, with <c>DWG To PDF.pc3</c>'s margins of 5 at the sides and
        /// 17 above and below) — followed by the remaining 89 media of AutoCAD 2021's <c>DWG To PDF.pc3</c> in AutoCAD's
        /// order (ISO, ARCH and ANSI full bleed with 0 margins; ISO, ARCH and ANSI expand with 5/10/5/10 mm margins; and
        /// portrait ISO, ARCH and ANSI standard sheets with 5/17/5/17 mm margins).
        /// </summary>
        public static IReadOnlyList<CadPaper> Standard { get; } =
            Array.AsReadOnly(
                new[]
                {
                    // Landscape ISO A0..A4 kept first (indices 0..4, ISO A3 Default at index 3). AutoCAD 2021's
                    // DWG To PDF.pc3 only defines portrait ISO A0 (841 x 1189, margins 5/17/5/17); turned landscape
                    // its margins are 17 mm left/right and 5 mm bottom/top. ISO A1..A4 are native landscape media
                    // with 5 mm left/right and 17 mm bottom/top.
                    MmSheet("ISO A0", 1189.0, 841.0, 17.0, 5.0),
                    MmSheet("ISO A1", 841.0, 594.0, 5.0, 17.0),
                    MmSheet("ISO A2", 594.0, 420.0, 5.0, 17.0),
                    MmSheet("ISO A3", 420.0, 297.0, 5.0, 17.0),
                    MmSheet("ISO A4", 297.0, 210.0, 5.0, 17.0),
                    // AutoCAD 2021 DWG To PDF.pc3 media in AutoCAD's order (excluding the 4 landscape ISO A1..A4
                    // entries whose canonical name and label match entries 1..4 above).
                    MmSheet("ISO full bleed B5", 250.0, 176.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B5", 176.0, 250.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B4", 353.0, 250.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B4", 250.0, 353.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B3", 500.0, 353.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B3", 353.0, 500.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B2", 707.0, 500.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B2", 500.0, 707.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B1", 1000.0, 707.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B1", 707.0, 1000.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B0", 1414.0, 1000.0, 0.0, 0.0),
                    MmSheet("ISO full bleed B0", 1000.0, 1414.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A5", 210.0, 148.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A5", 148.0, 210.0, 0.0, 0.0),
                    MmSheet("ISO full bleed 2A0", 1189.0, 1682.0, 0.0, 0.0),
                    MmSheet("ISO full bleed 4A0", 1682.0, 2378.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A4", 297.0, 210.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A4", 210.0, 297.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A3", 420.0, 297.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A3", 297.0, 420.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A2", 594.0, 420.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A2", 420.0, 594.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A1", 841.0, 594.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A1", 594.0, 841.0, 0.0, 0.0),
                    MmSheet("ISO full bleed A0", 841.0, 1189.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed E1", 30.0, 42.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed E", 36.0, 48.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed D", 36.0, 24.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed D", 24.0, 36.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed C", 24.0, 18.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed C", 18.0, 24.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed B", 18.0, 12.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed B", 12.0, 18.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed A", 12.0, 9.0, 0.0, 0.0),
                    InchSheet("ARCH full bleed A", 9.0, 12.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed F", 28.0, 40.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed E", 34.0, 44.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed D", 34.0, 22.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed D", 22.0, 34.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed C", 22.0, 17.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed C", 17.0, 22.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed B", 17.0, 11.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed B", 11.0, 17.0, 0.0, 0.0),
                    InchSheet("ANSI full bleed A", 11.0, 8.5, 0.0, 0.0),
                    InchSheet("ANSI full bleed A", 8.5, 11.0, 0.0, 0.0),
                    MmSheet("ISO expand A0", 841.0, 1189.0, 5.0, 10.0),
                    MmSheet("ISO A0", 841.0, 1189.0, 5.0, 17.0),
                    MmSheet("ISO expand A1", 841.0, 594.0, 5.0, 10.0),
                    MmSheet("ISO expand A1", 594.0, 841.0, 5.0, 10.0),
                    MmSheet("ISO A1", 594.0, 841.0, 5.0, 17.0),
                    MmSheet("ISO expand A2", 594.0, 420.0, 5.0, 10.0),
                    MmSheet("ISO expand A2", 420.0, 594.0, 5.0, 10.0),
                    MmSheet("ISO A2", 420.0, 594.0, 5.0, 17.0),
                    MmSheet("ISO expand A3", 420.0, 297.0, 5.0, 10.0),
                    MmSheet("ISO expand A3", 297.0, 420.0, 5.0, 10.0),
                    MmSheet("ISO A3", 297.0, 420.0, 5.0, 17.0),
                    MmSheet("ISO expand A4", 297.0, 210.0, 5.0, 10.0),
                    MmSheet("ISO expand A4", 210.0, 297.0, 5.0, 10.0),
                    MmSheet("ISO A4", 210.0, 297.0, 5.0, 17.0),
                    InchSheet("ARCH expand E1", 30.0, 42.0, 5.0, 10.0),
                    InchSheet("ARCH E1", 30.0, 42.0, 5.0, 17.0),
                    InchSheet("ARCH expand E", 36.0, 48.0, 5.0, 10.0),
                    InchSheet("ARCH E", 36.0, 48.0, 5.0, 17.0),
                    InchSheet("ARCH expand D", 36.0, 24.0, 5.0, 10.0),
                    InchSheet("ARCH expand D", 24.0, 36.0, 5.0, 10.0),
                    InchSheet("ARCH D", 36.0, 24.0, 5.0, 17.0),
                    InchSheet("ARCH D", 24.0, 36.0, 5.0, 17.0),
                    InchSheet("ARCH expand C", 24.0, 18.0, 5.0, 10.0),
                    InchSheet("ARCH expand C", 18.0, 24.0, 5.0, 10.0),
                    InchSheet("ARCH C", 24.0, 18.0, 5.0, 17.0),
                    InchSheet("ARCH C", 18.0, 24.0, 5.0, 17.0),
                    InchSheet("ANSI expand E", 34.0, 44.0, 5.0, 10.0),
                    InchSheet("ANSI E", 34.0, 44.0, 5.0, 17.0),
                    InchSheet("ANSI expand D", 34.0, 22.0, 5.0, 10.0),
                    InchSheet("ANSI expand D", 22.0, 34.0, 5.0, 10.0),
                    InchSheet("ANSI D", 34.0, 22.0, 5.0, 17.0),
                    InchSheet("ANSI D", 22.0, 34.0, 5.0, 17.0),
                    InchSheet("ANSI expand C", 22.0, 17.0, 5.0, 10.0),
                    InchSheet("ANSI expand C", 17.0, 22.0, 5.0, 10.0),
                    InchSheet("ANSI C", 22.0, 17.0, 5.0, 17.0),
                    InchSheet("ANSI C", 17.0, 22.0, 5.0, 17.0),
                    InchSheet("ANSI expand B", 17.0, 11.0, 5.0, 10.0),
                    InchSheet("ANSI expand B", 11.0, 17.0, 5.0, 10.0),
                    InchSheet("ANSI B", 17.0, 11.0, 5.0, 17.0),
                    InchSheet("ANSI B", 11.0, 17.0, 5.0, 17.0),
                    InchSheet("ANSI expand A", 11.0, 8.5, 5.0, 10.0),
                    InchSheet("ANSI expand A", 8.5, 11.0, 5.0, 10.0),
                    InchSheet("ANSI A", 11.0, 8.5, 5.0, 17.0),
                    InchSheet("ANSI A", 8.5, 11.0, 5.0, 17.0),
                }
            );

        /// <summary>Gets the sheet of a plot when nothing else is given: ISO A3.</summary>
        public static CadPaper Default => Standard[3];

        /// <summary>
        /// Gets whether another sheet is this one: the same name, letters of either case the same, and the same size and margins
        /// to a thousandth of a millimetre.
        /// </summary>
        /// <param name="other">The other sheet.</param>
        /// <returns>True when it is.</returns>
        public bool IsSameAs(CadPaper other)
        {
            return other != null
                && IsPixels == other.IsPixels
                && _custom == other._custom
                && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase)
                && Near(Width, other.Width)
                && Near(Height, other.Height)
                && Near(MarginLeft, other.MarginLeft)
                && Near(MarginBottom, other.MarginBottom)
                && Near(MarginRight, other.MarginRight)
                && Near(MarginTop, other.MarginTop);
        }

        /// <summary>
        /// Ensures a sheet appears once in a plotter's paper list: returns the matching entry where the list already has
        /// the same sheet (<see cref="IsSameAs"/>); replaces an entry of the same <see cref="Label"/> (letters of either
        /// case the same) in place so a layout's own margins do not show a duplicate label beside the plotter's sheet;
        /// otherwise appends the sheet.
        /// </summary>
        /// <param name="papers">The list to update.</param>
        /// <param name="sheet">The sheet to include.</param>
        /// <returns>The sheet kept in the list.</returns>
        internal static CadPaper IncludeIn(List<CadPaper> papers, CadPaper sheet)
        {
            foreach (CadPaper existing in papers)
            {
                if (existing.IsSameAs(sheet))
                {
                    return existing;
                }
            }

            int sameLabel = papers.FindIndex(p =>
                string.Equals(p.Label, sheet.Label, StringComparison.OrdinalIgnoreCase)
            );

            if (sameLabel >= 0)
            {
                papers[sameLabel] = sheet;
            }
            else
            {
                papers.Add(sheet);
            }

            return sheet;
        }

        /// <summary>
        /// The sheet of a list that is the size of a wanted one in either turn, to a millimetre: A3 upright (297 by 420) for a
        /// wanted ISO A3 on its side (420 by 297); else the list's first. The Plot dialog and -PLOT move a plot to the sheets of a
        /// printer with it.
        /// </summary>
        /// <param name="papers">The sheets, at least one.</param>
        /// <param name="wanted">The sheet the plot was on.</param>
        /// <returns>The sheet.</returns>
        internal static CadPaper ClosestIn(IReadOnlyList<CadPaper> papers, CadPaper wanted)
        {
            foreach (CadPaper paper in papers)
            {
                bool sameWay =
                    Math.Abs(paper.Width - wanted.Width) <= 1.0 && Math.Abs(paper.Height - wanted.Height) <= 1.0;
                bool turned =
                    Math.Abs(paper.Width - wanted.Height) <= 1.0 && Math.Abs(paper.Height - wanted.Width) <= 1.0;

                if (sameWay || turned)
                {
                    return paper;
                }
            }

            return papers[0];
        }

        /// <inheritdoc/>
        public override string ToString() => Label;

        /// <summary>
        /// The sheet a layout names: the standard one of its name and margins, else one made of what the layout says, its name
        /// read off the group 4 it keeps (<c>ISO_full_bleed_A3_(420.00_x_297.00_MM)</c> as "ISO full bleed A3"); null where the
        /// layout gives no size.
        /// </summary>
        internal static CadPaper FromLayout(
            string canonical,
            double width,
            double height,
            double left,
            double bottom,
            double right,
            double top
        )
        {
            string trimmed = (canonical ?? string.Empty).Trim();

            if (!(width > 0.0) || !(height > 0.0) || !Guard.IsFinite(width) || !Guard.IsFinite(height))
            {
                return null;
            }

            string name = trimmed;
            int bracket = name.LastIndexOf("_(", StringComparison.Ordinal);
            name = (bracket > 0 ? name.Substring(0, bracket) : name).Replace('_', ' ').Trim();

            try
            {
                var paper = new CadPaper(name.Length == 0 ? "Custom" : name, width, height, left, bottom, right, top);

                if (trimmed.Length > 0)
                {
                    foreach (CadPaper standard in Standard)
                    {
                        if (
                            string.Equals(standard.CanonicalName, trimmed, StringComparison.OrdinalIgnoreCase)
                            && standard.IsSameAs(paper)
                        )
                        {
                            return standard;
                        }
                    }
                }

                foreach (CadPaper standard in Standard)
                {
                    if (standard.IsSameAs(paper))
                    {
                        return standard;
                    }
                }

                return paper;
            }
            catch (ArgumentException)
            {
                // Margins that leave no room, as a layout of another plotter may give: the sheet's own margins of 5.
                return width > 10.0 && height > 10.0
                    ? new CadPaper(name.Length == 0 ? "Custom" : name, width, height, 5.0, 5.0, 5.0, 5.0)
                    : null;
            }
        }

        private static CadPaper MmSheet(
            string name,
            double width,
            double height,
            double sideMargin,
            double topBottomMargin
        ) => new CadPaper(name, width, height, sideMargin, topBottomMargin, sideMargin, topBottomMargin);

        private static CadPaper InchSheet(
            string name,
            double widthInches,
            double heightInches,
            double sideMargin,
            double topBottomMargin
        ) =>
            new CadPaper(
                name,
                Math.Round(widthInches * 25.4, 6),
                Math.Round(heightInches * 25.4, 6),
                sideMargin,
                topBottomMargin,
                sideMargin,
                topBottomMargin,
                name.Replace(' ', '_') + "_(" + Mm(widthInches) + "_x_" + Mm(heightInches) + "_Inches)"
            );

        private static string Mm(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

        private static bool Near(double a, double b) => Math.Abs(a - b) <= 1E-3;
    }
}
