using System;
using System.Collections.Generic;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What an attach dialog attaches: a DXF as an external reference (XATTACH), a picture as an image (IMAGEATTACH), or a PDF as underlays (PDFATTACH).</summary>
    public enum CadAttachKind
    {
        /// <summary>A DXF drawing, attached or overlaid as an external reference.</summary>
        Xref,

        /// <summary>A picture file, PNG, JPEG or BMP, attached as an image.</summary>
        Image,

        /// <summary>A PDF file, one or more of its pages, attached as underlays (PDFATTACH).</summary>
        Pdf,
    }

    /// <summary>
    /// The Attach External Reference and Attach Image dialogs of XATTACH and IMAGEATTACH, as data the command and the window
    /// share: the file, its name and path type, and the insertion point, scale and rotation, each given or asked on the command
    /// line after OK. Setting <see cref="FileName"/> reads what the dialog shows of the file: a picture's pixels and size, a
    /// drawing's unit.
    /// </summary>
    public sealed class CadAttachRequest
    {
        private string _fileName;
        private readonly DxfUnits _defaultSourceUnits = DxfUnits.Undefined;
        private readonly DxfUnits _defaultTargetUnits = DxfUnits.Undefined;

        /// <summary>Makes the request of a document, as the dialog opens: the point asked, scale 1, no rotation, a relative path.</summary>
        /// <param name="document">The document.</param>
        /// <param name="kind">What is attached.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadAttachRequest(CadDocument document, CadAttachKind kind)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Kind = kind;
        }

        internal CadAttachRequest(CadDocument document, CadAttachKind kind, CadCommandSession session)
            : this(document, kind)
        {
            if (session != null)
            {
                _defaultSourceUnits = CadCommands.DefaultSourceUnits(session);
                _defaultTargetUnits = CadCommands.DefaultTargetUnits(session);
                PathType = CadCommands.DefaultRefPathType(session);
            }
        }

        /// <summary>Gets the document attached to.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets what is attached.</summary>
        public CadAttachKind Kind { get; }

        /// <summary>
        /// Gets or sets the full path of the file chosen. Set, the name becomes the file's name without its extension, and the
        /// file is read: a picture's pixels and resolution, a drawing's unit; <see cref="Error"/> says why one cannot be attached.
        /// </summary>
        public string FileName
        {
            get => _fileName;
            set
            {
                _fileName = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                Error = null;
                Drawing = null;
                PixelWidth = 0;
                PixelHeight = 0;
                MillimetresPerPixelX = 0.0;
                MillimetresPerPixelY = 0.0;
                ResolutionUnits = DxfUnit.None;
                BaseWidth = 0.0;
                BaseHeight = 0.0;
                HasResolution = false;
                Pdf = null;
                PageCount = 0;
                SelectedPages.Clear();
                UnitFactor = 1.0;
                Units =
                    Kind == CadAttachKind.Image
                        ? CadCommands.ImageUnits(Document.Database)
                        : Document.Database.Insunits;

                if (_fileName == null)
                {
                    Name = string.Empty;
                    return;
                }

                try
                {
                    _fileName = Path.GetFullPath(_fileName);
                    Name = Path.GetFileNameWithoutExtension(_fileName);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is PathTooLongException
                    )
                {
                    _fileName = null;
                    Error = CadTexts.Get("cmd.common.invalid-file-name");
                    Name = string.Empty;
                    return;
                }

                if (Kind == CadAttachKind.Image)
                {
                    ReadPicture();
                }
                else if (Kind == CadAttachKind.Pdf)
                {
                    ReadPdf();
                }
                else
                {
                    ReadDrawing();
                }
            }
        }

        /// <summary>Gets or sets the name: of the external reference's block, or of the image definition; the file's name until set.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets whether the drawing is overlaid rather than attached (Reference Type); not for an image.</summary>
        public bool IsOverlay { get; set; }

        /// <summary>Gets or sets how the path is written; Relative until set, as AutoCAD 2021's dialog opens.</summary>
        public CadPathType PathType { get; set; } = CadPathType.Relative;

        /// <summary>
        /// Gets the path written for the file: as <see cref="PathType"/> says, from the drawing's folder for Relative, the full
        /// path while the drawing has no file yet; empty while no file is chosen.
        /// </summary>
        public string SavedPath =>
            _fileName == null ? string.Empty : CadXrefManager.PathFor(_fileName, PathType, Document.DrawingFolder);

        /// <summary>Gets whether Relative is asked of a drawing not saved yet, which is written with the full path instead.</summary>
        public bool IsRelativeFallingBack => PathType == CadPathType.Relative && Document.DrawingFolder == null;

        /// <summary>Gets or sets whether the insertion point is asked on the command line; true until set.</summary>
        public bool SpecifyPointOnScreen { get; set; } = true;

        /// <summary>Gets or sets the insertion point where it is not asked.</summary>
        public GeoPoint3 Point { get; set; }

        /// <summary>Gets or sets whether the scale is asked on the command line.</summary>
        public bool SpecifyScaleOnScreen { get; set; }

        /// <summary>Gets or sets the scale along X, Y and Z where it is not asked; 1, 1, 1 until set. An image takes X alone.</summary>
        public GeoVector3 Scale { get; set; } = new GeoVector3(1.0, 1.0, 1.0);

        /// <summary>Gets or sets whether the external reference is scaled alike along every axis (Uniform Scale); true until set.</summary>
        public bool UniformScale { get; set; } = true;

        /// <summary>Gets or sets whether the rotation is asked on the command line.</summary>
        public bool SpecifyRotationOnScreen { get; set; }

        /// <summary>Gets or sets the rotation where it is not asked, in radians.</summary>
        public double Rotation { get; set; }

        /// <summary>Gets the pixels across of the picture read; nought before.</summary>
        public int PixelWidth { get; private set; }

        /// <summary>Gets the pixels up of the picture read; nought before.</summary>
        public int PixelHeight { get; private set; }

        /// <summary>
        /// Gets the width of the picture at scale 1 in the drawing's units, as AutoCAD 2021 sizes it: its pixels over its
        /// resolution where the file gives one and the drawing has a unit (40 pixels of 96 dots an inch are 10.5833 mm), else
        /// 1, as AutoCAD sizes a picture of no resolution one unit wide.
        /// </summary>
        public double BaseWidth { get; private set; }

        /// <summary>Gets the height of the picture at scale 1 in the drawing's units, in the measure of its width.</summary>
        public double BaseHeight { get; private set; }

        /// <summary>Gets whether the picture read gives its resolution, which sizes it in the drawing's unit.</summary>
        public bool HasResolution { get; private set; }

        /// <summary>Gets the millimetres a pixel is across from the picture's own header; nought where none is given.</summary>
        internal double MillimetresPerPixelX { get; private set; }

        /// <summary>Gets the millimetres a pixel is up from the picture's own header; nought where none is given.</summary>
        internal double MillimetresPerPixelY { get; private set; }

        /// <summary>Gets the resolution unit read from the picture's header, for IMAGEDEF group 281.</summary>
        internal DxfUnit ResolutionUnits { get; private set; }

        /// <summary>Gets the unit: of the drawing read for an external reference (Block Unit), of this drawing for an image.</summary>
        public DxfUnits Units { get; private set; }

        /// <summary>Gets the factor an external reference is scaled by, from its drawing's unit to this drawing's (Factor); 1 for an image.</summary>
        public double UnitFactor { get; private set; } = 1.0;

        /// <summary>Gets the drawing read for an external reference, to preview it; null for an image or a file that cannot be read.</summary>
        public DxfDatabase Drawing { get; private set; }

        private string _errorText;

        /// <summary>Gets why the file chosen cannot be attached, in AutoCAD's words; null where it can.</summary>
        public string Error
        {
            get => _errorText;
            private set => _errorText = CadTexts.Lasting(value); // shown long after it was made
        }

        /// <summary>Gets the PDF read for a PDFATTACH, to draw the thumbnails of its pages; null for any other attach or a file that cannot be read.</summary>
        internal PdfDocument Pdf { get; private set; }

        /// <summary>Gets how many pages the PDF chosen has; nought before one is chosen.</summary>
        public int PageCount { get; private set; }

        /// <summary>
        /// Gets the pages chosen, by number from 1, in the order they are attached: page 1 once a PDF is chosen, as AutoCAD 2021
        /// selects the first page; the dialog changes the list, a typed -PDFATTACH sets the one page it asks for.
        /// </summary>
        public List<int> SelectedPages { get; } = new List<int>();

        /// <summary>Gets the width of a page of the PDF chosen in inches, as AutoCAD 2021 measures it (a point is 1/72 of an inch); nought for a page it has not.</summary>
        public double PageWidth(int page) =>
            Pdf != null && page >= 1 && page <= PageCount ? Pdf.Pages[page - 1].WidthInches : 0.0;

        /// <summary>Gets the height of a page of the PDF chosen in inches.</summary>
        public double PageHeight(int page) =>
            Pdf != null && page >= 1 && page <= PageCount ? Pdf.Pages[page - 1].HeightInches : 0.0;

        /// <summary>Gets or sets what the window's dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }

        private void ReadDrawing()
        {
            string silent = CadShareProbe.Shared.Silence(_fileName);

            if (silent != null)
            {
                Error = silent;
                return;
            }

            if (!File.Exists(_fileName))
            {
                Error = CadTexts.Format("error.attach-request.cannot-be-found", _fileName);
                return;
            }

            // Drop any stale or failed cache entry unless an active loaded xref in this drawing already uses this file.
            bool alreadyLoaded = false;

            foreach (DxfBlockTableRecord block in Document.Database.BlockTable)
            {
                if (
                    block.IsFromExternalReference
                    && !block.IsLayout
                    && !Document.Xrefs.IsUnloaded(block.Name)
                    && string.Equals(
                        Document.Xrefs.Locate(block.PathName),
                        _fileName,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    alreadyLoaded = true;
                    break;
                }
            }

            if (
                !alreadyLoaded
                || (Document.Xrefs.TryGetLoaded(_fileName, out CadXrefContent cached) && cached.Database == null)
            )
            {
                Document.Xrefs.Forget(_fileName);
            }

            CadXrefContent content = Document.Xrefs.Read(_fileName);

            if (content.Database == null)
            {
                Error = CadTexts.Format("error.attach-request.error-unable-to-load", _fileName);
                return;
            }

            Drawing = content.Database;
            Units = content.Database.Insunits;
            UnitFactor = CadCommands.UnitFactor(
                Units,
                Document.Database.Insunits,
                _defaultSourceUnits,
                _defaultTargetUnits
            );
        }

        private void ReadPdf()
        {
            if (!string.Equals(Path.GetExtension(_fileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                Error = CadTexts.Get("error.attach-request.you-have-selected-an-invalid-or");
                return;
            }

            string silent = CadShareProbe.Shared.Silence(_fileName);

            if (silent != null)
            {
                Error = silent;
                return;
            }

            if (!File.Exists(_fileName))
            {
                Error = CadTexts.Get("error.attach-request.pdf-not-found");
                return;
            }

            Pdf = CadPdfCache.Get(_fileName, out string why);

            if (Pdf == null)
            {
                Error =
                    why != null && why.Contains("password")
                        ? CadTexts.Get("error.attach-request.the-pdf-is-protected-by-a")
                        : CadTexts.Get("error.attach-request.you-have-selected-an-invalid-or");
                return;
            }

            PageCount = Pdf.Pages.Count;
            SelectedPages.Add(1);
            BaseWidth = Pdf.Pages[0].WidthInches;
            BaseHeight = Pdf.Pages[0].HeightInches;
        }

        /// <summary>
        /// The width and height of a picture at scale 1 in a drawing's units, as AutoCAD 2021 sizes it: its pixels times its
        /// pixel size in millimetres over the drawing unit's millimetres where both are known, else 1 wide in its pixel aspect.
        /// </summary>
        internal static bool ImageBaseSize(
            double pixelWidth,
            double pixelHeight,
            double mmPerPixelX,
            double mmPerPixelY,
            DxfUnits units,
            out double baseWidth,
            out double baseHeight
        )
        {
            double unit = CadCommands.UnitMillimetres(units);
            bool hasResolution = pixelWidth > 0.0 && mmPerPixelX > 0.0 && mmPerPixelY > 0.0 && unit > 0.0;

            if (hasResolution)
            {
                baseWidth = pixelWidth * mmPerPixelX / unit;
                baseHeight = pixelHeight * mmPerPixelY / unit;
            }
            else
            {
                baseWidth = 1.0;
                baseHeight = pixelWidth > 0.0 ? pixelHeight / pixelWidth : 1.0;
            }

            return hasResolution;
        }

        private void ReadPicture()
        {
            if (!CadImageFile.IsPicture(_fileName))
            {
                Error = CadTexts.Get("error.attach-request.only-bmp-dib-gif-jpeg-pcx");
                return;
            }

            string silent = CadShareProbe.Shared.Silence(_fileName);

            if (silent != null)
            {
                Error = silent;
                return;
            }

            if (!File.Exists(_fileName))
            {
                Error = CadTexts.Get("error.attach-request.image-not-found");
                return;
            }

            if (!CadImageFile.TryDescribe(_fileName, out CadRaster picture))
            {
                Error = CadTexts.Get("error.attach-request.invalid-image-file");
                return;
            }

            PixelWidth = picture.Width;
            PixelHeight = picture.Height;
            MillimetresPerPixelX = picture.MillimetresX;
            MillimetresPerPixelY = picture.MillimetresY;
            ResolutionUnits = picture.ResolutionUnits;
            DxfUnits imageUnits = CadCommands.ImageUnits(Document.Database);
            Units = imageUnits;
            HasResolution = ImageBaseSize(
                picture.Width,
                picture.Height,
                picture.MillimetresX,
                picture.MillimetresY,
                imageUnits,
                out double baseWidth,
                out double baseHeight
            );
            BaseWidth = baseWidth;
            BaseHeight = baseHeight;
        }

        /// <summary>Populates this request from an existing image definition in the drawing so -IMAGE Attach can place another instance by name.</summary>
        internal void UseExistingImage(string name, DxfRasterImageDef definition)
        {
            Error = null;
            Name = name;
            _fileName = Document.Xrefs.Locate(definition.SourceFileName) ?? definition.SourceFileName;
            GeoVector2 pixels = definition.Size;
            GeoVector2 mm = definition.ResolutionMMPerPixel;
            PixelWidth = (int)Math.Round(pixels.X);
            PixelHeight = (int)Math.Round(pixels.Y);
            MillimetresPerPixelX = mm.X;
            MillimetresPerPixelY = mm.Y;
            ResolutionUnits = definition.ResolutionUnits;
            DxfUnits imageUnits = CadCommands.ImageUnits(Document.Database);
            Units = imageUnits;
            HasResolution = ImageBaseSize(
                pixels.X,
                pixels.Y,
                mm.X,
                mm.Y,
                imageUnits,
                out double baseWidth,
                out double baseHeight
            );
            BaseWidth = baseWidth;
            BaseHeight = baseHeight;
        }
    }
}
