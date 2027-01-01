using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of PLOTSTYLE's dialog, as AutoCAD 2021's Current Plot Style (no objects selected, "Current plot style:") and
    /// Select Plot Style (objects selected, "Original:"): ByLayer, ByBlock, Normal and the styles of the active plot style
    /// table, the table of the current layout, and its editor. Nothing changes until <see cref="Accept"/>.
    /// </summary>
    public sealed class PlotStyleSelectViewModel : ObservableObject
    {
        private readonly string _originalTable;
        private string _table;
        private string _style;

        /// <summary>Makes the dialog's logic over what PLOTSTYLE asks.</summary>
        /// <param name="request">The drawing and the objects selected.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public PlotStyleSelectViewModel(CadPlotStyleRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            CadDocument document = request.Document;
            Original =
                request.Handles.Count == 0
                    ? CadCurrentPlotStyle.Text(document.Database)
                    : CadProperties.SharedGeneral(document, request.Handles)?.PlotStyle ?? CadCurrentPlotStyle.ByLayer;
            _originalTable = CadCurrentPlotStyle.TableName(document);
            _table = _originalTable.Length == 0 ? PlotDialogViewModel.NoStyleSheet : _originalTable;
            StyleSheets = PlotDialogViewModel.StyleSheetsOf(document.PlotStyleFolder, true, _originalTable);
            Styles = CadCurrentPlotStyle.Names(document, _originalTable);
            _style = Listed(Original);
        }

        /// <summary>Gets what PLOTSTYLE asked, which <see cref="Accept"/> fills.</summary>
        public CadPlotStyleRequest Request { get; }

        /// <summary>Gets the dialog's title: "Current Plot Style", or "Select Plot Style" with objects selected.</summary>
        public string Title =>
            Request.Handles.Count == 0
                ? CadTexts.Get("ui.plot-style-select.title.current-plot-style")
                : CadTexts.Get("ui.plot-style-select.title.select-plot-style");

        /// <summary>Gets the words before <see cref="Original"/>: "Current plot style:", or "Original:" with objects selected.</summary>
        public string Label =>
            Request.Handles.Count == 0
                ? CadTexts.Get("ui.plot-style-select.current-plot-style")
                : CadTexts.Get("ui.plot-style-select.original");

        /// <summary>Gets the plot style the dialog opened on: CPLOTSTYLE, or that of the objects selected, *VARIES* where they differ.</summary>
        public string Original { get; }

        /// <summary>Gets the list: ByLayer, ByBlock, Normal and the styles of <see cref="StyleSheet"/>.</summary>
        public IReadOnlyList<string> Styles { get; private set; }

        /// <summary>Gets or sets the style chosen of <see cref="Styles"/>; null for none, which leaves the plot style as it is.</summary>
        public string SelectedStyle
        {
            get => _style;
            set => Set(ref _style, value);
        }

        /// <summary>Gets the plot style tables to choose from, as the Plot dialog lists them: None and the .stb files.</summary>
        public IReadOnlyList<string> StyleSheets { get; private set; }

        /// <summary>Gets or sets the active plot style table by its file name, or None; the list of styles follows it.</summary>
        public string StyleSheet
        {
            get => _table;
            set
            {
                if (value != null && StyleSheets.Contains(value) && Set(ref _table, value))
                {
                    RaiseStyles();
                }
            }
        }

        /// <summary>Gets what the table is attached to, the layout whose table changes: "Attached to: Model", also in the Block Editor, or the name of the layout.</summary>
        public string AttachedTo =>
            CadTexts.Format(
                "ui.plot-style-select.attached-to",
                (
                    CadPlotSettings.LayoutOf(Request.Document, Request.Document.CurrentSpace)?.LayoutName
                    ?? Request.Document.CurrentSpace.Name
                )
            );

        /// <summary>Gets whether Editor... can be pressed: the table chosen is a file of the plot style folder.</summary>
        public bool CanEditStyleSheet =>
            PlotDialogViewModel.IsEditableStyleSheet(Request.Document.PlotStyleFolder, TableName);

        /// <summary>Gets or sets how the window shows the Plot Style Table Editor: true when the table was saved. Null for none, when Editor... does nothing.</summary>
        public Func<PlotStyleEditorViewModel, bool> ShowStyleEditor { get; set; }

        private string TableName => _table == PlotDialogViewModel.NoStyleSheet ? string.Empty : _table;

        /// <summary>Editor...: the Plot Style Table Editor over the table chosen; the list of styles is read again after.</summary>
        /// <returns>True when the editor was shown.</returns>
        public bool EditStyleSheet()
        {
            if (ShowStyleEditor == null || !CanEditStyleSheet)
            {
                return false;
            }

            string folder = Request.Document.PlotStyleFolder;
            CadPlotStyleSheet sheet = CadPlotStyleFolder.Load(folder, TableName);

            if (sheet == null)
            {
                return false;
            }

            ShowStyleEditor(new PlotStyleEditorViewModel(sheet, folder));

            // Save As of the editor may have made a table.
            StyleSheets = PlotDialogViewModel.StyleSheetsOf(folder, true, TableName);
            Raise(nameof(StyleSheets));
            Raise(nameof(StyleSheet));
            RaiseStyles();
            return true;
        }

        /// <summary>OK: hands PLOTSTYLE the table and the plot style where they are not those the dialog opened on.</summary>
        public void Accept()
        {
            Request.StyleSheet = string.Equals(TableName, _originalTable, StringComparison.OrdinalIgnoreCase)
                ? null
                : TableName;
            Request.PlotStyle =
                SelectedStyle == null || string.Equals(SelectedStyle, Original, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : SelectedStyle;
            Request.Action = CadDialogAction.Ok;
        }

        private string Listed(string name) =>
            Styles.FirstOrDefault(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>The table or what it holds has changed: the list is read again and the choice kept where it is still in it.</summary>
        private void RaiseStyles()
        {
            string chosen = _style;
            Styles = CadCurrentPlotStyle.Names(Request.Document, TableName);
            Raise(nameof(Styles));
            _style = Listed(chosen);
            Raise(nameof(SelectedStyle));
            Raise(nameof(CanEditStyleSheet));
        }
    }
}
