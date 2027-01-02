using System;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// One row of the Publish dialog's sheet list: a space of a drawing, Model or a layout, with the name it goes by in the
    /// list, the page setup it is plotted with and how far it is ready to be. A drawing that is open is plotted as it stands,
    /// with its unsaved edits; any other is read from its file when the sheet is added, held while the list has room for it
    /// and read again where it was let go.
    /// </summary>
    public sealed class CadPublishSheet
    {
        /// <summary>The status of a sheet that is ready to publish.</summary>
        public static readonly string Loaded = CadTexts.Get("cmd.publish-sheet.loaded");

        /// <summary>The status of a sheet whose drawing file is not there.</summary>
        public static readonly string DrawingNotFound = CadTexts.Get("cmd.publish-sheet.drawing-not-found");

        /// <summary>The status of a sheet whose drawing file could not be read.</summary>
        public static readonly string DrawingFailedToLoad = CadTexts.Get("cmd.publish-sheet.drawing-failed-to-load");

        /// <summary>The status of a sheet whose drawing has no Model or layout of the name the sheet gives.</summary>
        public static readonly string LayoutNotFound = CadTexts.Get("cmd.publish-sheet.layout-not-found");

        /// <summary>The status of a sheet whose page setup is not in the drawing it is taken from.</summary>
        public static readonly string PageSetupNotFound = CadTexts.Get("cmd.publish-sheet.page-setup-not-found");

        /// <summary>The name of model space as a sheet names it.</summary>
        public const string ModelName = "Model";

        private CadDocument _document;
        private CadSpace _space;
        private bool _hasSpace;

        internal CadPublishSheet(string name, string drawingFile, string layoutName)
        {
            Name = name;
            DrawingFile = drawingFile ?? string.Empty;
            LayoutName = layoutName;
            PageSetup = string.Empty;
            PageSetupFile = string.Empty;
            Status = DrawingNotFound;
        }

        /// <summary>Gets the name in the list, the drawing's name and the layout's joined by a hyphen: <c>plan-level2-Layout1</c>.</summary>
        public string Name { get; internal set; }

        /// <summary>Gets the full path of the drawing's file; empty for a drawing that is open and has no file yet.</summary>
        public string DrawingFile { get; }

        /// <summary>Gets the name of the space: <c>Model</c>, or the layout's name.</summary>
        public string LayoutName { get; }

        /// <summary>Gets whether the sheet is model space.</summary>
        public bool IsModel => string.Equals(LayoutName, ModelName, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Gets the name of the page setup the sheet is plotted with; empty for its own, the page setup its layout is set to,
        /// which the list shows as <c>&lt;Default: …&gt;</c>.
        /// </summary>
        public string PageSetup { get; internal set; }

        /// <summary>Gets the file the page setup was imported from; empty for one of the sheet's own drawing.</summary>
        public string PageSetupFile { get; internal set; }

        /// <summary>
        /// Gets the drawing the sheet is of, null where it was not read. A drawing the list read from its file and has let
        /// go since is read again here, so that the object may not be the one given before.
        /// </summary>
        public CadDocument Document
        {
            get => Source != null ? Source.Open() : _document;
            internal set
            {
                _document = value;
                Source = null;
            }
        }

        /// <summary>
        /// Gets the space the sheet plots, null where its drawing was not read or has no such space; of a drawing let go, a
        /// space of the drawing as <see cref="Document"/> reads it again.
        /// </summary>
        public CadSpace Space
        {
            get
            {
                if (Source == null)
                {
                    return _space;
                }

                return _hasSpace ? SpaceOf(Source.Open(), LayoutName) : null;
            }
            internal set => _space = value;
        }

        /// <summary>The drawing of a file the list read, which may be let go; null for a drawing that is open.</summary>
        internal CadPublishDrawing Source { get; private set; }

        /// <summary>The drawing where it is held, read by nothing here.</summary>
        internal CadDocument Held => Source != null ? Source.Document : _document;

        /// <summary>Whether the sheet's drawing was read.</summary>
        internal bool HasDrawing => Source != null || _document != null;

        /// <summary>Whether the sheet's drawing was read and has the space.</summary>
        internal bool HasSpace => Source != null ? _hasSpace : _space != null;

        /// <summary>The drawing's name, as its title says it; null where it was not read.</summary>
        internal string Title => Source?.Title ?? _document?.Title;

        /// <summary>What was noted for a publish while the drawing was held; null where nothing was.</summary>
        internal CadSheetFacts Facts { get; set; }

        /// <summary>One object for the sheet's layout however often its drawing is read; null for a drawing that is open.</summary>
        internal object LayoutKey => Source?.KeyOf(LayoutName);

        /// <summary>Makes the sheet one of a drawing the list read from its file.</summary>
        internal void Take(CadPublishDrawing source)
        {
            _document = null;
            _space = null;
            Source = source;
            _hasSpace = source.Has(LayoutName);
            Facts = null;
        }

        /// <summary>Takes the drawing of another sheet, with what was noted of it.</summary>
        internal void TakeAs(CadPublishSheet other)
        {
            _document = other._document;
            _space = other._space;
            _hasSpace = other._hasSpace;
            Source = other.Source;
            Facts = other.Facts;
        }

        /// <summary>The Model or the layout of a name in a drawing; null where it has none, or there is no drawing.</summary>
        internal static CadSpace SpaceOf(CadDocument document, string layoutName) =>
            document == null ? null
            : string.Equals(layoutName, ModelName, StringComparison.OrdinalIgnoreCase) ? document.ModelSpace
            : document.Spaces.FirstOrDefault(s =>
                !s.IsModel && string.Equals(s.Name, layoutName, StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>Gets or sets a change made to the sheet's settings each time <see cref="CadPublishList.Plan"/> reads them, for a sheet plotted by a window, a sheet or a scale of its own and not by its page setup alone; null for none.</summary>
        internal Action<CadPlotSettings> Adjust { get; set; }

        /// <summary>Gets how far the sheet is ready: <see cref="Loaded"/>, or the reason it is not.</summary>
        public string Status { get; internal set; }

        /// <summary>Gets whether the sheet can be published: its space was read and its page setup is there.</summary>
        public bool IsLoaded => HasSpace && Status == Loaded;

        /// <inheritdoc/>
        public override string ToString() => Name;
    }
}
