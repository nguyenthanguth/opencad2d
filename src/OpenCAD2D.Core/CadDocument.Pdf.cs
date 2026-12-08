namespace OpenCAD2D
{
    public sealed partial class CadDocument
    {
        private int _pdfFrame = 1;

        /// <summary>
        /// Gets or sets whether the frames of PDF underlays are drawn and plotted, as AutoCAD's PDFFRAME: 0 for no frame, 1, the
        /// default, for frames shown and plotted, 2 for frames shown and left off a plot. Kept in the drawing's
        /// <c>AcDbVariableDictionary</c> where supported, falling back to memory on older versions. A display list already made
        /// keeps its frames until <see cref="Regen"/>.
        /// </summary>
        public int PdfFrame
        {
            get => CadCommands.CanWriteDictionaryVariable(Database) ? Database.PdfFrame : _pdfFrame;
            set
            {
                _pdfFrame = value;

                if (CadCommands.CanWriteDictionaryVariable(Database) && value >= 0 && value <= 2)
                {
                    Database.PdfFrame = value;
                }
            }
        }

        /// <summary>
        /// Gets or sets whether object snaps find the geometry of PDF underlays, as AutoCAD's PDFOSNAP: true, the default, where the
        /// snaps End, Mid, Cen, Int and the others take the lines and curves a PDF draws, false where they pass over them. It lasts
        /// as long as the document is open.
        /// </summary>
        public bool PdfOsnap { get; set; } = true;

        /// <summary>Gets or sets whether object snapping is enabled for underlays in general, as AutoCAD's UOSNAP (default true).</summary>
        internal bool UnderlayOsnap { get; set; } = true;

        /// <summary>The property of the record of a change of <see cref="PdfFrame"/>, which an undo or a redo puts back by its replay.</summary>
        internal const string PdfFrameProperty = "PDFFRAME";

        /// <summary>The property of the record of a change of <see cref="PdfOsnap"/>, which an undo or a redo puts back by its replay.</summary>
        internal const string PdfOsnapProperty = "PDFOSNAP";
    }
}
