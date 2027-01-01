using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>One line of the details pane of the External References palette: its label and its value.</summary>
    public sealed class ReferenceDetailViewModel
    {
        internal ReferenceDetailViewModel(string key, string value, bool isPath)
        {
            Key = key;
            Value = value ?? string.Empty;
            IsPath = isPath;
        }

        /// <summary>Gets the label: Reference Name, Status, Size, Type, Date, Saved Path, Found At, Path type.</summary>
        public string Key { get; }

        /// <summary>Gets the value.</summary>
        public string Value { get; }

        /// <summary>Gets whether the value is a path, set in the monospaced font.</summary>
        public bool IsPath { get; }
    }

    /// <summary>
    /// One row of the External References palette: the drawing itself (Opened, Current) first, then each external reference
    /// and image with its status, size and type, as AutoCAD's palette lists them.
    /// </summary>
    public sealed class ReferenceRowViewModel
    {
        internal ReferenceRowViewModel(CadExternalReference reference, bool tree = false)
        {
            Reference = reference;
            Name = reference.Name;
            StatusText = reference.StatusText;
            TypeName = reference.IsNested && !tree ? CadTexts.Get("ui.xref.nested") : reference.TypeName;
            SizeText = Size(reference.Size);
            Indent = tree ? 16 * (reference.Depth + 1) : 0;
        }

        internal ReferenceRowViewModel(CadDocument document)
        {
            Name = Path.GetFileNameWithoutExtension(document.Title);
            StatusText = CadTexts.Get("ui.xref.opened");
            TypeName = CadTexts.Get("ui.xref.current");
            IsCurrent = true;
            long size = -1;

            try
            {
                size =
                    document.HasFile
                    && CadShareProbe.Shared.Answers(document.FileName)
                    && File.Exists(document.FileName)
                        ? new FileInfo(document.FileName).Length
                        : -1;
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                )
            {
                size = -1;
            }

            SizeText = Size(size);
        }

        /// <summary>Gets the reference of the row; null for the drawing itself.</summary>
        public CadExternalReference Reference { get; }

        /// <summary>Gets the name shown.</summary>
        public string Name { get; }

        /// <summary>Gets the status in the palette's words.</summary>
        public string StatusText { get; }

        /// <summary>Gets the type: Current, Attach, Overlay, or the kind of picture; Nested for a nested reference in the list view.</summary>
        public string TypeName { get; }

        /// <summary>Gets the indent of the name in the tree view: 16 under the drawing, 16 more for each level a reference is nested; 0 in the list view.</summary>
        public double Indent { get; }

        /// <summary>Gets whether the row is a nested reference, which the drawing of another reference places.</summary>
        public bool IsNested => Reference != null && Reference.IsNested;

        /// <summary>Gets the size of its file, as 48 KB or 1.2 MB; empty where no file was found.</summary>
        public string SizeText { get; }

        /// <summary>Gets whether the row is the drawing itself.</summary>
        public bool IsCurrent { get; }

        /// <summary>Gets whether the row is an image.</summary>
        public bool IsImage => Reference != null && Reference.IsImage;

        /// <summary>Gets whether the row is the definition of a PDF underlay.</summary>
        public bool IsPdf => Reference != null && Reference.IsPdf;

        /// <summary>Gets the colour of the status: green Loaded, red Not Found, amber Unloaded, Needs Reloading and Orphaned, the text's otherwise.</summary>
        public Brush StatusBrush
        {
            get
            {
                switch (Reference?.Status)
                {
                    case CadReferenceStatus.Loaded:
                        return Frozen(0x3F, 0xB9, 0x50);
                    case CadReferenceStatus.NotFound:
                    case CadReferenceStatus.Unresolved:
                        return Frozen(0xF8, 0x51, 0x49);
                    case CadReferenceStatus.Unloaded:
                    case CadReferenceStatus.NeedsReloading:
                    case CadReferenceStatus.Orphaned:
                        return Frozen(0xD2, 0x99, 0x22);
                    default:
                        return Frozen(0xE6, 0xE9, 0xED);
                }
            }
        }

        /// <summary>Gets the colour of the icon: red for a reference not found.</summary>
        public Brush IconBrush =>
            Reference?.Status == CadReferenceStatus.NotFound ? Frozen(0xF8, 0x51, 0x49) : Frozen(0xC9, 0xD1, 0xDB);

        /// <summary>Gets the outline of the icon: a sheet for a drawing, a sheet ticked for the drawing itself, a picture for an image.</summary>
        public System.Windows.Media.Geometry Icon =>
            System.Windows.Media.Geometry.Parse(
                IsCurrent ? "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M9 14l2 2 4-4"
                : IsPdf
                    ? "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M8 13h2a1.2 1.2 0 0 1 0 2.4H8zM8 13v5M13 13v5M13 13h1.5a2 2 0 0 1 0 5H13"
                : IsImage ? "M3 5h18v14H3zM7 15l3-4 3 3 2-2 3 3M8 9h.01"
                : "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5"
            );

        /// <summary>A size as the palette shows it: kilobytes rounded up below a megabyte, megabytes to one place above.</summary>
        internal static string Size(long bytes)
        {
            if (bytes < 0)
            {
                return string.Empty;
            }

            return bytes < 1024 * 1024
                ? ((bytes + 1023) / 1024).ToString(CultureInfo.InvariantCulture) + " KB"
                : (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>
    /// AutoCAD's External References palette, which XREF (XR), EXTERNALREFERENCES (ER) and IMAGE (IM) show: the drawing and
    /// its references with their status, the details of the one selected, and what can be done with it, each through the
    /// command AutoCAD runs (-XREF, -IMAGE, XATTACH, IMAGEATTACH), so that each change is an undo step of the drawing.
    /// </summary>
    public sealed class ExternalReferencesViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private ReferenceRowViewModel _selected;
        private IReadOnlyList<ReferenceRowViewModel> _selectedRows = new ReferenceRowViewModel[0];
        private bool _isTreeView;
        private bool _isPreview;
        private ImageSource _preview;

        /// <summary>Makes the palette over the window's view model, listing the drawing shown.</summary>
        /// <param name="model">The window's view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public ExternalReferencesViewModel(MainViewModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            AttachDxfCommand = new DelegateCommand(_ => _model.StartCommand("XATTACH"), _ => Document != null);
            AttachImageCommand = new DelegateCommand(_ => _model.StartCommand("IMAGEATTACH"), _ => Document != null);
            AttachPdfCommand = new DelegateCommand(_ => _model.StartCommand("PDFATTACH"), _ => Document != null);
            OpenCommand = new DelegateCommand(_ => Open(), _ => IsReference && Selected.Reference.FoundAt != null);
            UnloadCommand = new DelegateCommand(_ => Run("Unload"), _ => OwnRows.Count > 0);
            ReloadCommand = new DelegateCommand(_ => Run("Reload"), _ => OwnRows.Count > 0);
            DetachCommand = new DelegateCommand(_ => Run("Detach"), _ => OwnRows.Count > 0);
            RefreshCommand = new DelegateCommand(_ => Refresh());
            ReloadAllCommand = new DelegateCommand(_ => ReloadAll(), _ => Document != null);
            MakeAbsoluteCommand = new DelegateCommand(_ => SetPathType(CadPathType.Full), _ => HasFoundOwnRow);
            MakeRelativeCommand = new DelegateCommand(
                _ => SetPathType(CadPathType.Relative),
                _ => HasFoundOwnRow && Document?.HasFile == true
            );
            RemovePathCommand = new DelegateCommand(_ => SetPathType(CadPathType.None), _ => HasFoundOwnRow);
            BindCommand = new DelegateCommand(_ => Bind(), _ => SelectedRows.Any(IsBindable));
            Refresh();
        }

        /// <summary>Gets the document listed; null where none is shown.</summary>
        public CadDocument Document => _model.Document;

        /// <summary>Gets or sets the dispatcher of the window that shows the palette, which a drawing is read and drawn off the thread of for its preview; the application's where it is not set, and none (the drawing is read and drawn at once, as there is no window to hold) where there is no application.</summary>
        internal Dispatcher PreviewDispatcher { get; set; }

        /// <summary>Gets the rows: the drawing itself, then its external references, then its images.</summary>
        public ObservableCollection<ReferenceRowViewModel> Rows { get; } =
            new ObservableCollection<ReferenceRowViewModel>();

        /// <summary>Gets or sets the row selected, whose details are shown.</summary>
        public ReferenceRowViewModel Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    _preview = null;
                    Raise(nameof(Details));
                    Raise(nameof(Preview));
                    Raise(nameof(IsReference));
                    Raise(nameof(IsOwn));
                    RaiseCommands();
                }
            }
        }

        /// <summary>
        /// Gets or sets the rows selected, Ctrl and Shift adding to them as in AutoCAD's palette, which Bind… binds together;
        /// the row <see cref="Selected"/> alone where they do not hold it.
        /// </summary>
        public IReadOnlyList<ReferenceRowViewModel> SelectedRows
        {
            get =>
                _selectedRows.Contains(_selected) ? _selectedRows
                : _selected == null ? new ReferenceRowViewModel[0]
                : new[] { _selected };
            set
            {
                _selectedRows = value ?? new ReferenceRowViewModel[0];
                RaiseCommands();
            }
        }

        /// <summary>Gets whether the row selected is a reference or an image rather than the drawing itself.</summary>
        public bool IsReference => _selected?.Reference != null;

        /// <summary>
        /// Gets or sets whether the rows are shown as a tree under the drawing rather than as a list: each nested reference
        /// under the one whose drawing places it, of its own type, where the list shows it once, of the type Nested.
        /// </summary>
        public bool IsTreeView
        {
            get => _isTreeView;
            set
            {
                if (Set(ref _isTreeView, value))
                {
                    Refresh();
                }
            }
        }

        /// <summary>Gets whether the row selected is a reference or image of the drawing's own, which Unload, Reload, Detach and Change Path act on; false for the drawing itself or a nested reference.</summary>
        public bool IsOwn => IsReference && !_selected.IsNested;

        /// <summary>The rows selected that are a reference or image of the drawing's own, in the palette's order: what Unload, Reload, Detach and Change Path act on.</summary>
        private IReadOnlyList<ReferenceRowViewModel> OwnRows =>
            SelectedRows.Where(r => r.Reference != null && !r.IsNested).OrderBy(r => Rows.IndexOf(r)).ToList();

        private bool HasFoundOwnRow => OwnRows.Any(r => r.Reference.FoundAt != null);

        /// <summary>Gets or sets whether the lower pane shows a preview of the row selected rather than its details.</summary>
        public bool IsPreview
        {
            get => _isPreview;
            set
            {
                if (Set(ref _isPreview, value))
                {
                    Raise(nameof(Preview));
                }
            }
        }

        /// <summary>Gets the details of the row selected: name, status, size, type, date, saved path, where it was found and its path type.</summary>
        public IReadOnlyList<ReferenceDetailViewModel> Details
        {
            get
            {
                var details = new List<ReferenceDetailViewModel>();
                ReferenceRowViewModel row = _selected;

                if (row == null)
                {
                    return details;
                }

                CadExternalReference reference = row.Reference;
                string found = reference == null ? Document?.FileName : reference.FoundAt;
                DateTime? date = reference?.Date;

                if (reference == null && found != null && CadShareProbe.Shared.Answers(found) && File.Exists(found))
                {
                    date = File.GetLastWriteTime(found);
                }

                details.Add(new ReferenceDetailViewModel(CadTexts.Get("ui.xref.reference-name"), row.Name, false));
                details.Add(new ReferenceDetailViewModel(CadTexts.Get("ui.xref.status"), row.StatusText, false));
                details.Add(new ReferenceDetailViewModel(CadTexts.Get("ui.xref.size"), row.SizeText, false));
                details.Add(new ReferenceDetailViewModel(CadTexts.Get("ui.xref.type"), row.TypeName, false));
                details.Add(
                    new ReferenceDetailViewModel(
                        CadTexts.Get("ui.xref.date"),
                        date?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                        false
                    )
                );
                details.Add(
                    new ReferenceDetailViewModel(
                        CadTexts.Get("ui.xref.saved-path"),
                        reference?.SavedPath ?? string.Empty,
                        true
                    )
                );

                // A reference not found on a share that does not answer may well be there.
                string silent =
                    found == null && reference != null ? CadShareProbe.Shared.Silence(reference.SavedPath) : null;
                details.Add(
                    new ReferenceDetailViewModel(
                        CadTexts.Get("ui.xref.found-at"),
                        found ?? silent ?? string.Empty,
                        true
                    )
                );

                if (reference != null)
                {
                    details.Add(
                        new ReferenceDetailViewModel(
                            CadTexts.Get("ui.xref.path-type"),
                            PathTypeName(reference.PathType),
                            false
                        )
                    );
                }

                return details;
            }
        }

        /// <summary>
        /// Gets the preview of the row selected: the drawing referenced drawn, or the picture; null where there is none, and for a
        /// drawing that has to be read and drawn while the palette is shown, until it is: the file is then read and drawn on another
        /// thread, so that the window is not held (a drawing of 100 000 lines took 0.25 s), and <see cref="Preview"/> is raised when
        /// the picture is made. A file that was read before and has not been written since gives its picture at once, whichever row
        /// was selected between.
        /// </summary>
        public ImageSource Preview
        {
            get
            {
                if (!_isPreview || _selected?.Reference?.FoundAt == null)
                {
                    return null;
                }

                if (_preview != null)
                {
                    return _preview;
                }

                string path = _selected.Reference.FoundAt;
                bool image = _selected.IsImage;
                bool pdf = _selected.IsPdf;
                CadFonts fonts = Document?.Fonts;

                if (!image && !pdf)
                {
                    ReferenceRowViewModel row = _selected;
                    ImageSource drawing = XrefPreviewCache.Drawing(
                        path,
                        fonts,
                        420,
                        240,
                        PreviewDispatcher,
                        picture => Drawn(row, picture),
                        () => ReferenceEquals(_selected, row) && _isPreview
                    );
                    return drawing == null ? null : (_preview = drawing);
                }

                XrefPreviewCache.Key key = XrefPreviewCache.KeyOf(path, pdf ? 2 : 1, fonts, 420, 240);
                ImageSource kept = XrefPreviewCache.Find(key);

                if (kept != null)
                {
                    return _preview = kept;
                }

                return _preview = XrefPreviewCache.Add(key, PreviewOf(path, image, fonts, 420, 240, pdf));
            }
        }

        /// <summary>The picture of a drawing read and drawn on another thread, shown where its row is still the one selected.</summary>
        private void Drawn(ReferenceRowViewModel row, ImageSource picture)
        {
            if (picture != null && ReferenceEquals(_selected, row) && _isPreview && _preview == null)
            {
                _preview = picture;
                Raise(nameof(Preview));
            }
        }

        /// <summary>Gets the command of Attach DWG… (XATTACH).</summary>
        public ICommand AttachDxfCommand { get; }

        /// <summary>Gets the command of Attach Image… (IMAGEATTACH).</summary>
        public ICommand AttachImageCommand { get; }

        /// <summary>Gets the command of Attach PDF… (PDFATTACH).</summary>
        public ICommand AttachPdfCommand { get; }

        /// <summary>Gets the command of Open: the drawing referenced opened as another drawing of the window, the picture in its own program.</summary>
        public ICommand OpenCommand { get; }

        /// <summary>Gets the command of Unload (-XREF Unload, -IMAGE Unload).</summary>
        public ICommand UnloadCommand { get; }

        /// <summary>Gets the command of Reload (-XREF Reload, -IMAGE Reload).</summary>
        public ICommand ReloadCommand { get; }

        /// <summary>Gets the command of Detach (-XREF Detach, -IMAGE Detach).</summary>
        public ICommand DetachCommand { get; }

        /// <summary>Gets the command of Refresh: the rows read again, each file looked for anew.</summary>
        public ICommand RefreshCommand { get; }

        /// <summary>Gets the command of Reload All References.</summary>
        public ICommand ReloadAllCommand { get; }

        /// <summary>Gets the command of Change Path › Make Absolute (-XREF pathType Full).</summary>
        public ICommand MakeAbsoluteCommand { get; }

        /// <summary>Gets the command of Change Path › Make Relative (-XREF pathType Relative), for a drawing saved.</summary>
        public ICommand MakeRelativeCommand { get; }

        /// <summary>Gets the command of Change Path › Remove Path (-XREF pathType None).</summary>
        public ICommand RemovePathCommand { get; }

        /// <summary>
        /// Gets the command of Bind…: the Bind Xrefs/DGN Underlays dialog for the drawings selected, then -XREF Bind with them.
        /// Offered where the rows selected hold a drawing loaded (Needs Reloading counts as loaded), a nested one too, which
        /// -XREF Bind then refuses; greyed for a selection of only drawings unloaded or not found, or of images.
        /// </summary>
        public ICommand BindCommand { get; }

        /// <summary>Reads the rows again, the row selected kept by its name where it is still there.</summary>
        public void Refresh()
        {
            string selected = _selected?.Name;
            bool wasCurrent = _selected?.IsCurrent == true;
            Rows.Clear();
            CadDocument document = Document;

            if (document != null)
            {
                Rows.Add(new ReferenceRowViewModel(document));
                var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (CadExternalReference reference in document.Xrefs.GetReferences())
                {
                    // The list shows a reference nested in two places once; the tree under each.
                    if (_isTreeView || !reference.IsNested || listed.Add(reference.Name))
                    {
                        Rows.Add(new ReferenceRowViewModel(reference, _isTreeView));
                    }
                }
            }

            ReferenceRowViewModel keep = wasCurrent
                ? Rows.FirstOrDefault()
                : Rows.FirstOrDefault(r =>
                    !r.IsCurrent && string.Equals(r.Name, selected, StringComparison.OrdinalIgnoreCase)
                );
            ReferenceRowViewModel next = keep ?? Rows.FirstOrDefault(r => !r.IsCurrent) ?? Rows.FirstOrDefault();
            _selected = null;

            if (next != null)
            {
                Selected = next;
            }
            else
            {
                Raise(nameof(Details));
                Raise(nameof(Preview));
                Raise(nameof(IsReference));
                Raise(nameof(IsOwn));
                RaiseCommands();
            }
        }

        private void RaiseCommands() =>
            DelegateCommand.RaiseCanExecuteChanged(
                AttachDxfCommand,
                AttachImageCommand,
                AttachPdfCommand,
                OpenCommand,
                UnloadCommand,
                ReloadCommand,
                DetachCommand,
                ReloadAllCommand,
                MakeAbsoluteCommand,
                MakeRelativeCommand,
                RemovePathCommand,
                BindCommand
            );

        /// <summary>Gives a new path to the reference selected (Change Path › Select New Path): -XREF Path or -IMAGE Path with it.</summary>
        /// <param name="path">The new path.</param>
        public void SetPath(string path)
        {
            if (!IsOwn || string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            ApplyPath(_selected, path);
            Refresh();
        }

        private void ApplyPath(ReferenceRowViewModel row, string path) =>
            _model.RunWithAnswers(
                row.IsPdf ? "-PDFUNDERLAY"
                    : row.IsImage ? "-IMAGE"
                    : "-XREF",
                "P",
                Pattern(row.Name),
                path,
                string.Empty
            );

        /// <summary>The words of the palette for a path type: Relative path, Full path, No path.</summary>
        internal static string PathTypeName(CadPathType type) =>
            type == CadPathType.Relative ? CadTexts.Get("ui.xref.relative-path")
            : type == CadPathType.Full ? CadTexts.Get("ui.xref.full-path")
            : CadTexts.Get("ui.xref.no-path");

        /// <summary>The picture of a file: a drawing's model space drawn, or the picture read at the width asked; null where it cannot be read.</summary>
        internal static ImageSource PreviewOf(
            string path,
            bool image,
            CadFonts fonts,
            int width,
            int height,
            bool pdf = false
        )
        {
            try
            {
                if (pdf)
                {
                    return CadStylePreview.PdfPage(path, 1, width, height);
                }

                if (image)
                {
                    return LoadRasterPreview(path, width, convertToBgra32: false);
                }

                return CadStylePreview.Drawing(CadDrawingFile.Open(path), fonts, width, height);
            }
            catch (Exception exception) when (!CadCrashLog.IsFatal(exception))
            {
                GeometryHelperLog.Debug("ExternalReferencesViewModel: no preview of " + path + ": " + exception);
                return null;
            }
        }

        private void Open()
        {
            CadExternalReference reference = _selected?.Reference;

            if (reference?.FoundAt == null)
            {
                return;
            }

            if (reference.IsImage || reference.IsPdf)
            {
                try
                {
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo(reference.FoundAt) { UseShellExecute = true }
                    );
                }
                catch (Exception exception)
                    when (exception is System.ComponentModel.Win32Exception
                        || exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is InvalidOperationException
                    )
                {
                    _model.Say(CadTexts.Format("ui.xref.cannot-open", reference.FoundAt, exception.Message));
                }

                return;
            }

            _model.Open(reference.FoundAt);
        }

        /// <summary>
        /// Unload, Reload or Detach on every row selected that is the drawing's own: one -XREF for the references and one
        /// -IMAGE for the images, the names whole under the back quote; a selection of both is one undo step. Detach names
        /// the nested rows selected too, which -XREF Detach refuses in AutoCAD's words; Unload and Reload leave them out.
        /// </summary>
        private void Run(string option)
        {
            IReadOnlyList<ReferenceRowViewModel> own = OwnRows;

            if (own.Count == 0)
            {
                return;
            }

            string answer =
                option == "Unload" ? "U"
                : option == "Reload" ? "R"
                : "D";
            IEnumerable<ReferenceRowViewModel> xrefRows = option == "Detach" ? SelectedRows : own;
            string xrefs = Patterns(xrefRows.Where(r => r.Reference != null && !r.IsImage && !r.IsPdf));
            string images = Patterns(own.Where(r => r.IsImage));
            string pdfs = Patterns(own.Where(r => r.IsPdf));
            bool both = (xrefs.Length > 0 ? 1 : 0) + (images.Length > 0 ? 1 : 0) + (pdfs.Length > 0 ? 1 : 0) > 1;
            RunGrouped(both, () =>
            {
                if (xrefs.Length > 0)
                {
                    _model.RunWithAnswers("-XREF", answer, xrefs);
                }

                if (images.Length > 0)
                {
                    _model.RunWithAnswers("-IMAGE", answer, images);
                }

                if (pdfs.Length > 0)
                {
                    _model.RunWithAnswers("-PDFUNDERLAY", answer, pdfs);
                }
            });
            Refresh();
        }

        private void RunGrouped(bool group, Action body)
        {
            if (group)
            {
                Document.BeginGroup("-XREF");
            }

            try
            {
                body();
            }
            finally
            {
                if (group)
                {
                    Document.EndGroup();
                }
            }
        }

        /// <summary>The names of the rows, in the palette's order, each once, as a list of patterns that take each whole.</summary>
        private string Patterns(IEnumerable<ReferenceRowViewModel> rows) =>
            string.Join(
                ",",
                rows.OrderBy(r => Rows.IndexOf(r))
                    .Select(r => Pattern(r.Name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
            );

        /// <summary>
        /// A name as a pattern that matches it and nothing else: a back quote put before each character AutoCAD reads as a
        /// wildcard, so that <c>a#1</c> is taken as those three characters and not as a followed by a digit, and <c>~t</c>
        /// as itself and not as anything but t.
        /// </summary>
        internal static string Pattern(string name)
        {
            var text = new System.Text.StringBuilder(name.Length + 2);

            foreach (char ch in name)
            {
                if ("#@.*?~[]-`".IndexOf(ch) >= 0)
                {
                    text.Append('`');
                }

                text.Append(ch);
            }

            return text.ToString();
        }

        /// <summary>Whether a row is a drawing Bind… binds: loaded, or changed on disk since it was read.</summary>
        private static bool IsBindable(ReferenceRowViewModel row) =>
            row.Reference != null
            && !row.IsImage
            && !row.IsPdf
            && (
                row.Reference.Status == CadReferenceStatus.Loaded
                || row.Reference.Status == CadReferenceStatus.NeedsReloading
            );

        /// <summary>
        /// Bind…: the drawings selected, in the palette's order, each once, those unloaded or not found among them, so that
        /// -XREF Bind refuses them all as it refuses them typed.
        /// </summary>
        private void Bind()
        {
            List<string> names = SelectedRows
                .Where(r => r.Reference != null && !r.IsImage && !r.IsPdf)
                .OrderBy(r => Rows.IndexOf(r))
                .Select(r => r.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (names.Count == 0)
            {
                return;
            }

            _model.BindXrefs(names);
            Refresh();
        }

        private void ReloadAll()
        {
            bool xrefs = Rows.Any(r => r.Reference != null && !r.IsNested && !r.IsImage && !r.IsPdf);
            bool images = Rows.Any(r => r.IsImage && !r.IsNested);
            bool pdfs = Rows.Any(r => r.IsPdf && !r.IsNested);
            int kinds = (xrefs ? 1 : 0) + (images ? 1 : 0) + (pdfs ? 1 : 0);

            if (kinds == 0)
            {
                return;
            }

            RunGrouped(kinds > 1, () =>
            {
                if (xrefs)
                {
                    _model.RunWithAnswers("-XREF", "R", "*");
                }

                if (images)
                {
                    _model.RunWithAnswers("-IMAGE", "R", "*");
                }

                if (pdfs)
                {
                    _model.RunWithAnswers("-PDFUNDERLAY", "R", "*");
                }
            });
            Refresh();
        }

        private void SetPathType(CadPathType type)
        {
            if (type == CadPathType.Relative && Document?.HasFile != true)
            {
                return;
            }

            List<ReferenceRowViewModel> own = OwnRows.Where(r => r.Reference.FoundAt != null).ToList();

            if (own.Count == 0)
            {
                return;
            }

            string xrefs = Patterns(own.Where(r => !r.IsImage && !r.IsPdf));
            List<ReferenceRowViewModel> others = own.Where(r => r.IsImage || r.IsPdf).ToList();
            int runs = (xrefs.Length > 0 ? 1 : 0) + others.Count;
            string drawingFolder = Document.HasFile ? Path.GetDirectoryName(Document.FileName) : null;

            RunGrouped(runs > 1, () =>
            {
                if (xrefs.Length > 0)
                {
                    _model.RunWithAnswers("-XREF", "T", xrefs, type.ToString());
                }

                // -IMAGE and -PDFUNDERLAY have no path type of their own: Path is given the path the type writes.
                foreach (ReferenceRowViewModel row in others)
                {
                    string path = CadXrefManager.PathFor(row.Reference.FoundAt, type, drawingFolder);

                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        ApplyPath(row, path);
                    }
                }
            });
            Refresh();
        }
    }

    /// <summary>
    /// AutoCAD's Attach External Reference and Attach Image dialogs, which XATTACH (XA) and IMAGEATTACH (IAT) show, over the
    /// request the command hands the window: the file and its name, the reference type of a drawing, the path type, and the
    /// insertion point, scale and rotation, each given or asked on the command line after OK.
    /// </summary>
    public sealed class AttachReferenceViewModel : ObservableObject
    {
        private readonly string[] _pathTypes =
        {
            CadTexts.Get("ui.xref.relative-path"),
            CadTexts.Get("ui.xref.full-path"),
            CadTexts.Get("ui.xref.no-path"),
        };
        private string _x;
        private string _y;
        private string _z;
        private string _scaleX;
        private string _scaleY;
        private string _scaleZ;
        private string _angle;
        private ImageSource _preview;
        private string _refusal = string.Empty;
        private ShownNumber _shownX;
        private ShownNumber _shownY;
        private ShownNumber _shownZ;
        private ShownNumber _shownScaleX;
        private ShownNumber _shownScaleY;
        private ShownNumber _shownScaleZ;
        private ShownNumber _shownAngle;

        /// <summary>Makes the dialog over a request.</summary>
        /// <param name="request">The request of XATTACH or IMAGEATTACH.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public AttachReferenceViewModel(CadAttachRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            _x = BlockNumbers.Text(request.Point.X);
            _y = BlockNumbers.Text(request.Point.Y);
            _z = BlockNumbers.Text(request.Point.Z);
            _scaleX = BlockNumbers.Text(request.Scale.X);
            _scaleY = BlockNumbers.Text(request.Scale.Y);
            _scaleZ = BlockNumbers.Text(request.Scale.Z);
            double degrees = request.Rotation * 180.0 / Math.PI;
            _angle = BlockNumbers.Plain(degrees);
            _shownX = new ShownNumber(_x, request.Point.X);
            _shownY = new ShownNumber(_y, request.Point.Y);
            _shownZ = new ShownNumber(_z, request.Point.Z);
            _shownScaleX = new ShownNumber(_scaleX, request.Scale.X);
            _shownScaleY = new ShownNumber(_scaleY, request.Scale.Y);
            _shownScaleZ = new ShownNumber(_scaleZ, request.Scale.Z);
            _shownAngle = new ShownNumber(_angle, request.Rotation);
        }

        /// <summary>Gets the request.</summary>
        public CadAttachRequest Request { get; }

        /// <summary>Gets the title: Attach External Reference, Attach Image, or Attach PDF Underlay.</summary>
        public string Title =>
            IsPdf ? CadTexts.Get("ui.xref.title.attach-pdf-underlay")
            : IsImage ? CadTexts.Get("ui.xref.title.attach-image")
            : CadTexts.Get("ui.xref.title.attach-external-reference");

        /// <summary>Gets whether a picture is attached.</summary>
        public bool IsImage => Request.Kind == CadAttachKind.Image;

        /// <summary>Gets whether a PDF is attached.</summary>
        public bool IsPdf => Request.Kind == CadAttachKind.Pdf;

        /// <summary>Gets whether a drawing is attached.</summary>
        public bool IsXref => Request.Kind == CadAttachKind.Xref;

        /// <summary>Gets the kinds of file offered, as the dialog's note says them.</summary>
        public string FilesNote =>
            IsPdf ? CadTexts.Get("ui.xref.files-of-type-pdf-pdf-the")
            : IsImage ? CadTexts.Get("ui.xref.files-of-type-all-image-files")
            : CadTexts.Get("ui.xref.files-of-type-drawing-dwg-of");

        /// <summary>Gets the filter of the Browse dialog: for a drawing, DWG first as AutoCAD's, then DXF.</summary>
        public string BrowseFilter =>
            IsPdf ? CadTexts.Get("ui.xref.pdf-files-pdf-pdf-all-files")
            : IsImage ? CadImageFile.OpenFilter
            : CadDrawingFile.OpenFilter;

        /// <summary>Gets or sets the full path of the file chosen; set, the dialog reads it and shows what it found.</summary>
        public string FileName
        {
            get => Request.FileName;
            set
            {
                Request.FileName = value;
                _preview = null;

                foreach (
                    string name in new[]
                    {
                        nameof(FileName),
                        nameof(Name),
                        nameof(Names),
                        nameof(SavedPath),
                        nameof(FoundIn),
                        nameof(UnitText),
                        nameof(UnitSecond),
                        nameof(Error),
                        nameof(CanOk),
                        nameof(Preview),
                        nameof(Pages),
                        nameof(PageCount),
                    }
                )
                {
                    Raise(name);
                }
            }
        }

        /// <summary>Gets or sets the name the reference or image is given; the file's name until set.</summary>
        public string Name
        {
            get => Request.Name;
            set
            {
                Request.Name = value ?? string.Empty;
                Raise(nameof(Name));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets the names the Name box offers: the one chosen, then those of the drawing's references or images of the same kind.</summary>
        public IReadOnlyList<string> Names
        {
            get
            {
                var names = new List<string>();

                if (!string.IsNullOrEmpty(Request.Name))
                {
                    names.Add(Request.Name);
                }

                foreach (CadExternalReference reference in Request.Document.Xrefs.GetReferences())
                {
                    if (
                        reference.IsImage == IsImage
                        && reference.IsPdf == IsPdf
                        && !names.Contains(reference.Name, StringComparer.OrdinalIgnoreCase)
                    )
                    {
                        names.Add(reference.Name);
                    }
                }

                return names;
            }
        }

        /// <summary>Gets or sets whether the drawing is attached (Attachment) rather than overlaid.</summary>
        public bool IsAttachment
        {
            get => !Request.IsOverlay;
            set
            {
                Request.IsOverlay = !value;
                Raise(nameof(IsAttachment));
                Raise(nameof(IsOverlay));
            }
        }

        /// <summary>Gets or sets whether the drawing is overlaid.</summary>
        public bool IsOverlay
        {
            get => Request.IsOverlay;
            set => IsAttachment = !value;
        }

        /// <summary>Gets the path types the Path type box offers.</summary>
        public IReadOnlyList<string> PathTypes => _pathTypes;

        /// <summary>Gets or sets the path type chosen, in the dialog's words.</summary>
        public string PathType
        {
            get => ExternalReferencesViewModel.PathTypeName(Request.PathType);
            set
            {
                Request.PathType =
                    value == "Full path" ? CadPathType.Full
                    : value == "No path" ? CadPathType.None
                    : CadPathType.Relative;
                Raise(nameof(PathType));
                Raise(nameof(SavedPath));
            }
        }

        /// <summary>Gets the note under the path type.</summary>
        public string PathNote => CadTexts.Get("ui.xref.relative-needs-this-drawing-saved-first");

        /// <summary>Gets or sets whether the insertion point is asked on the command line after OK.</summary>
        public bool SpecifyPointOnScreen
        {
            get => Request.SpecifyPointOnScreen;
            set
            {
                Refuse(string.Empty);
                Request.SpecifyPointOnScreen = value;
                Raise(nameof(SpecifyPointOnScreen));
                Raise(nameof(IsPointTyped));
            }
        }

        /// <summary>Gets whether the insertion point is typed in the dialog.</summary>
        public bool IsPointTyped => !Request.SpecifyPointOnScreen;

        /// <summary>Gets or sets the X of the insertion point, as typed.</summary>
        public string X
        {
            get => _x;
            set
            {
                Refuse(string.Empty);
                Set(ref _x, value);
            }
        }

        /// <summary>Gets or sets the Y of the insertion point, as typed.</summary>
        public string Y
        {
            get => _y;
            set
            {
                Refuse(string.Empty);
                Set(ref _y, value);
            }
        }

        /// <summary>Gets or sets the Z of the insertion point, as typed.</summary>
        public string Z
        {
            get => _z;
            set
            {
                Refuse(string.Empty);
                Set(ref _z, value);
            }
        }

        /// <summary>Gets or sets whether the scale is asked on the command line after OK.</summary>
        public bool SpecifyScaleOnScreen
        {
            get => Request.SpecifyScaleOnScreen;
            set
            {
                Refuse(string.Empty);
                Request.SpecifyScaleOnScreen = value;
                Raise(nameof(SpecifyScaleOnScreen));
                Raise(nameof(IsScaleTyped));
                Raise(nameof(IsScaleYZTyped));
            }
        }

        /// <summary>Gets whether the scale is typed in the dialog.</summary>
        public bool IsScaleTyped => !Request.SpecifyScaleOnScreen;

        /// <summary>Gets whether the scales along Y and Z are typed: the scale typed, and not alike along every axis.</summary>
        public bool IsScaleYZTyped => !Request.SpecifyScaleOnScreen && !Request.UniformScale;

        /// <summary>Gets or sets the label of the first scale box: X: for a drawing, Scale: for a picture.</summary>
        public string ScaleLabel => IsXref ? "X:" : CadTexts.Get("ui.xref.scale");

        /// <summary>Gets or sets the scale along X, as typed; the scale of a picture.</summary>
        public string ScaleX
        {
            get => _scaleX;
            set
            {
                Refuse(string.Empty);
                if (Set(ref _scaleX, value) && Request.UniformScale)
                {
                    Set(ref _scaleY, value, nameof(ScaleY));
                    Set(ref _scaleZ, value, nameof(ScaleZ));
                }
            }
        }

        /// <summary>Gets or sets the scale along Y, as typed.</summary>
        public string ScaleY
        {
            get => _scaleY;
            set
            {
                Refuse(string.Empty);
                Set(ref _scaleY, value);
            }
        }

        /// <summary>Gets or sets the scale along Z, as typed.</summary>
        public string ScaleZ
        {
            get => _scaleZ;
            set
            {
                Refuse(string.Empty);
                Set(ref _scaleZ, value);
            }
        }

        /// <summary>Gets or sets whether the drawing is scaled alike along every axis (Uniform Scale).</summary>
        public bool UniformScale
        {
            get => Request.UniformScale;
            set
            {
                Request.UniformScale = value;
                Raise(nameof(UniformScale));
                Raise(nameof(IsScaleYZTyped));

                if (value)
                {
                    ScaleX = _scaleX;
                }
            }
        }

        /// <summary>Gets or sets whether the rotation is asked on the command line after OK.</summary>
        public bool SpecifyRotationOnScreen
        {
            get => Request.SpecifyRotationOnScreen;
            set
            {
                Refuse(string.Empty);
                Request.SpecifyRotationOnScreen = value;
                Raise(nameof(SpecifyRotationOnScreen));
                Raise(nameof(IsRotationTyped));
            }
        }

        /// <summary>Gets whether the rotation is typed in the dialog.</summary>
        public bool IsRotationTyped => !Request.SpecifyRotationOnScreen;

        /// <summary>Gets or sets the rotation in degrees, as typed.</summary>
        public string Angle
        {
            get => _angle;
            set
            {
                Refuse(string.Empty);
                Set(ref _angle, value);
            }
        }

        /// <summary>Gets the title of the unit group: Block Unit for a drawing, Resolution for a picture.</summary>
        public string UnitTitle =>
            IsPdf ? CadTexts.Get("ui.xref.title.page")
            : IsImage ? CadTexts.Get("ui.xref.title.resolution")
            : CadTexts.Get("ui.xref.title.block-unit");

        /// <summary>Gets the unit: of the drawing chosen for a reference, of this drawing for a picture.</summary>
        public string UnitText =>
            IsPdf ? CadTexts.Get("ui.xref.inches")
            : Request.Units == DxfUnits.Undefined ? CadTexts.Get("ui.xref.unitless")
            : Request.Units.ToString();

        /// <summary>Gets the label of the second line of the unit group: Factor: for a drawing, Size: for a picture.</summary>
        public string UnitSecondLabel => IsXref ? CadTexts.Get("ui.xref.factor") : CadTexts.Get("ui.xref.size-2");

        /// <summary>
        /// Gets the second line of the unit group: the factor of a drawing's unit, 1.0000; of a picture its pixels and what a
        /// pixel is at scale 1, "40 × 30 px · 1 px = 0.2646 mm", or "width 1 unit" for one of no resolution.
        /// </summary>
        public string UnitSecond
        {
            get
            {
                if (IsPdf)
                {
                    return Request.PageCount == 0
                        ? string.Empty
                        : CadTexts.Plural(
                            "ui.xref.in-pages",
                            Request.PageCount,
                            Request.PageWidth(1).ToString("0.####", CultureInfo.InvariantCulture),
                            Request.PageHeight(1).ToString("0.####", CultureInfo.InvariantCulture),
                            Request.PageCount.ToString(CultureInfo.InvariantCulture)
                        );
                }

                if (!IsImage)
                {
                    return Request.UnitFactor.ToString("0.0000", CultureInfo.InvariantCulture);
                }

                if (Request.PixelWidth <= 0)
                {
                    return string.Empty;
                }

                string pixels = CadTexts.Format(
                    "ui.xref.px",
                    Request.PixelWidth.ToString(CultureInfo.InvariantCulture),
                    Request.PixelHeight.ToString(CultureInfo.InvariantCulture)
                );
                return Request.HasResolution
                    ? CadTexts.Format(
                        "ui.xref.1-px",
                        pixels,
                        (Request.BaseWidth / Request.PixelWidth).ToString("0.####", CultureInfo.InvariantCulture),
                        UnitShort(Request.Units)
                    )
                    : CadTexts.Format("ui.xref.width-1-unit", pixels);
            }
        }

        /// <summary>Gets where the file chosen was found, its full path.</summary>
        public string FoundIn => Request.FileName ?? string.Empty;

        /// <summary>Gets the path that is written for it.</summary>
        public string SavedPath => Request.SavedPath;

        /// <summary>Gets why the file chosen cannot be attached, else why OK was refused; empty where neither.</summary>
        public string Error => Request.Error ?? (_refusal.Length > 0 ? _refusal : string.Empty);

        /// <summary>Gets whether OK can be pressed: a file chosen that can be attached, and a name.</summary>
        public bool CanOk =>
            Request.FileName != null
            && Request.Error == null
            && (IsPdf ? Request.SelectedPages.Count > 0 : !string.IsNullOrWhiteSpace(Request.Name));

        /// <summary>Gets the preview of the file chosen: the drawing drawn, or the picture; null before one is chosen.</summary>
        public ImageSource Preview
        {
            get
            {
                if (_preview != null || Request.FileName == null || Request.Error != null)
                {
                    return _preview;
                }

                _preview =
                    IsPdf
                        ? CadStylePreview.PdfPage(
                            Request.FileName,
                            Request.SelectedPages.Count > 0 ? Request.SelectedPages[0] : 1,
                            200,
                            150
                        )
                    : IsImage ? ExternalReferencesViewModel.PreviewOf(Request.FileName, true, null, 200, 150)
                    : Request.Drawing == null ? null
                    : CadStylePreview.Drawing(Request.Drawing, Request.Document.Fonts, 200, 150);
                return _preview;
            }
        }

        /// <summary>Gets the pages of the PDF chosen, each with its thumbnail drawn when the list asks for it; none before a PDF is chosen.</summary>
        public IReadOnlyList<PdfPageRowViewModel> Pages
        {
            get
            {
                var rows = new List<PdfPageRowViewModel>();

                for (int page = 1; page <= Request.PageCount; page++)
                {
                    rows.Add(new PdfPageRowViewModel(Request, page));
                }

                return rows;
            }
        }

        /// <summary>Gets how many pages the PDF chosen has.</summary>
        public int PageCount => Request.PageCount;

        /// <summary>Makes the pages given the ones attached, as the list's selection changes; the first page where none is chosen.</summary>
        /// <param name="numbers">The numbers of the pages chosen, from 1.</param>
        public void SelectPages(IEnumerable<int> numbers)
        {
            Request.SelectedPages.Clear();
            Request.SelectedPages.AddRange(
                numbers.Where(n => n >= 1 && n <= Request.PageCount).OrderBy(n => n).Distinct()
            );
            _preview = null;
            Raise(nameof(Preview));
            Raise(nameof(CanOk));
        }

        /// <summary>Gets the units the Unit box offers, as the scale prompt's Unit option does.</summary>
        public IReadOnlyList<string> Units { get; } =
            new[]
            {
                CadTexts.Get("ui.xref.unitless"),
                CadTexts.Get("ui.xref.millimeter"),
                CadTexts.Get("ui.xref.centimeter"),
                CadTexts.Get("ui.xref.meter"),
                CadTexts.Get("ui.xref.kilometer"),
                CadTexts.Get("ui.xref.inch"),
                CadTexts.Get("ui.xref.foot"),
                CadTexts.Get("ui.xref.yard"),
                CadTexts.Get("ui.xref.mile"),
            };

        /// <summary>
        /// Gets or sets the unit the PDF page's inches are read as, which sets the scale as the scale prompt's Unit option does:
        /// Inch in a drawing of millimetres makes it 25.4. Unitless until set.
        /// </summary>
        public string SelectedUnit
        {
            get => _unit;
            set
            {
                _unit = value ?? "Unitless";
                string key =
                    _unit == "Millimeter" ? "MM"
                    : _unit == "Mile" ? "MILe"
                    : _unit;
                double factor = CadCommands.PdfUnitScale(key, Request.Document.Database.Insunits);
                // The factor is often under 1 (0.001 for millimetres in a drawing of metres), so the box shows it to four places
                // and OK reads the factor itself while the box still says what it said.
                string text = BlockNumbers.Plain(factor);
                ScaleX = text;
                _shownScaleX = new ShownNumber(text, factor);
                Raise(nameof(SelectedUnit));
            }
        }

        private string _unit = "Unitless";

        /// <summary>
        /// Writes what the dialog holds into the request and says what it was closed with. A number still as the box first
        /// showed it is the request's own number, not the shown text read back. A scale typed as 0, or a scale box that holds no
        /// number ("2,5x", an empty box), is refused in the words of AutoCAD's own dialogs: nothing is written, the request
        /// keeps its action, <see cref="Error"/> says "Invalid scale factor. Please enter non-zero numbers." for an external
        /// reference and "Invalid scale factor." for an image or a PDF, and the result is false, rather than read as 1. The
        /// insertion point boxes and the angle box are refused the same way, with "Invalid insertion point." and "Invalid rotation
        /// setting.", rather than read as 0, unless that one is asked on the command line.
        /// </summary>
        /// <param name="action">OK or Cancel.</param>
        /// <returns>False where OK was refused and the dialog stays open; true otherwise.</returns>
        public bool Close(CadDialogAction action)
        {
            if (action == CadDialogAction.Ok)
            {
                bool zero = false;
                bool unread = false;
                double x = Scale(_scaleX, _shownScaleX, 1.0, ref zero, ref unread);
                bool own = Request.UniformScale || !IsXref;
                double y = own ? x : Scale(_scaleY, _shownScaleY, x, ref zero, ref unread);
                double z = own ? x : Scale(_scaleZ, _shownScaleZ, x, ref zero, ref unread);

                if ((unread || zero) && !Request.SpecifyScaleOnScreen)
                {
                    Refuse(
                        IsXref
                            ? CadTexts.Get("ui.xref.invalid-scale-factor-please-enter-non")
                            : CadTexts.Get("ui.xref.invalid-scale-factor")
                    );
                    return false;
                }

                bool pointRead =
                    BlockNumbers.TryRead(_x, _shownX, out _)
                    & BlockNumbers.TryRead(_y, _shownY, out _)
                    & BlockNumbers.TryRead(_z, _shownZ, out _);

                if (!pointRead && !Request.SpecifyPointOnScreen)
                {
                    Refuse(CadTexts.Get("ui.xref.invalid-insertion-point"));
                    return false;
                }

                bool angleRead = _angle == _shownAngle.Text || BlockNumbers.TryRead(_angle, out _);

                if (!angleRead && !Request.SpecifyRotationOnScreen)
                {
                    Refuse(CadTexts.Get("ui.xref.invalid-rotation-setting"));
                    return false;
                }

                Refuse(string.Empty);
                Request.Point = new GeoPoint3(Read(_x, _shownX, 0.0), Read(_y, _shownY, 0.0), Read(_z, _shownZ, 0.0));
                double fx = x == 0.0 ? 1.0 : x;
                Request.Scale = new GeoVector3(fx, y == 0.0 ? fx : y, z == 0.0 ? fx : z);
                Request.Rotation =
                    _angle == _shownAngle.Text ? _shownAngle.Value
                    : BlockNumbers.TryRead(_angle, out double degrees) ? degrees * Math.PI / 180.0
                    : 0.0;
            }

            Request.Action = action;
            return true;
        }

        private void Refuse(string message)
        {
            if (_refusal == message)
            {
                return;
            }

            _refusal = message;
            Raise(nameof(Error));
        }

        private static double Read(string text, ShownNumber shown, double fallback) =>
            BlockNumbers.TryRead(text, shown, out double value) ? value : fallback;

        private static double Scale(string text, ShownNumber shown, double fallback, ref bool zero, ref bool unread)
        {
            bool read = BlockNumbers.TryRead(text, shown, out double value);
            unread |= !read;
            value = read ? value : fallback;
            zero |= value == 0.0;
            return value;
        }

        private static string UnitShort(DxfUnits units)
        {
            switch (units)
            {
                case DxfUnits.Millimeters:
                    return "mm";
                case DxfUnits.Centimeters:
                    return "cm";
                case DxfUnits.Meters:
                    return "m";
                case DxfUnits.Kilometers:
                    return "km";
                case DxfUnits.Inches:
                    return "in";
                case DxfUnits.Feet:
                    return "ft";
                case DxfUnits.Yards:
                    return "yd";
                case DxfUnits.Miles:
                    return "mi";
                default:
                    return "units";
            }
        }
    }

    /// <summary>One page of the list of the Attach PDF Underlay dialog: its number, its size and its thumbnail, drawn when first shown.</summary>
    public sealed class PdfPageRowViewModel : ObservableObject
    {
        private readonly CadAttachRequest _request;
        private ImageSource _thumbnail;

        internal PdfPageRowViewModel(CadAttachRequest request, int number)
        {
            _request = request;
            Number = number;
        }

        /// <summary>Gets the number of the page, from 1.</summary>
        public int Number { get; }

        /// <summary>Gets the title the list shows: Page 1.</summary>
        public string Title => CadTexts.Format("ui.xref.title.page-2", Number.ToString(CultureInfo.InvariantCulture));

        /// <summary>Gets the size the list shows under the title, in inches to two places: 2.78 x 1.39 in.</summary>
        public string Size =>
            CadTexts.Format(
                "ui.xref.x-in",
                _request.PageWidth(Number).ToString("0.##", CultureInfo.InvariantCulture),
                _request.PageHeight(Number).ToString("0.##", CultureInfo.InvariantCulture)
            );

        /// <summary>Gets the thumbnail of the page, drawn the first time it is asked for.</summary>
        public ImageSource Thumbnail =>
            _thumbnail ?? (_thumbnail = CadStylePreview.PdfPage(_request.FileName, Number, 90, 70));
    }

    /// <summary>
    /// AutoCAD's Bind Xrefs/DGN Underlays dialog, which the palette's Bind… shows: the bind type, Bind or Insert, started from
    /// BINDTYPE, and the drawings to bind. OK writes the type back to BINDTYPE and binds them as -XREF Bind binds them.
    /// </summary>
    public sealed class XrefBindViewModel : ObservableObject
    {
        private bool _isInsert;

        /// <summary>Makes the dialog for the drawings selected.</summary>
        /// <param name="names">The names of the drawings to bind, in the palette's order.</param>
        /// <param name="bindType">BINDTYPE: 0 Bind, 1 Insert.</param>
        /// <exception cref="ArgumentNullException">Thrown when the names are null.</exception>
        public XrefBindViewModel(IReadOnlyList<string> names, int bindType)
        {
            Names = names ?? throw new ArgumentNullException(nameof(names));
            _isInsert = bindType == 1;
        }

        /// <summary>Gets the names of the drawings to bind.</summary>
        public IReadOnlyList<string> Names { get; }

        /// <summary>Gets the line under the bind type: "Binding: grid-base", the names parted by commas.</summary>
        public string NamesText => CadTexts.Format("ui.xref.binding", string.Join(", ", Names));

        /// <summary>
        /// Gets or sets whether the records of each drawing are renamed after it, as BINDTYPE 0 binds: layer WALL of grid-base
        /// becomes grid-base$0$WALL.
        /// </summary>
        public bool IsBind
        {
            get => !_isInsert;
            set => IsInsert = !value;
        }

        /// <summary>
        /// Gets or sets whether the records of each drawing are merged by name, as if it were detached and inserted, as
        /// BINDTYPE 1 binds: WALL stays WALL, the drawing's own kept.
        /// </summary>
        public bool IsInsert
        {
            get => _isInsert;
            set
            {
                if (Set(ref _isInsert, value))
                {
                    Raise(nameof(IsBind));
                }
            }
        }

        /// <summary>Gets the bind type chosen, as BINDTYPE holds it: 0 Bind, 1 Insert.</summary>
        public int BindType => _isInsert ? 1 : 0;

        /// <summary>Gets what the dialog was closed with: Cancel until OK is pressed.</summary>
        public CadDialogAction Action { get; private set; }

        /// <summary>Says what the dialog was closed with.</summary>
        /// <param name="action">OK or Cancel; the close button and Esc are Cancel.</param>
        public void Close(CadDialogAction action) => Action = action;
    }

    /// <summary>
    /// The box Bind… shows where -XREF Bind bound nothing: the lines it wrote on the command line, in AutoCAD 2021's words, and
    /// what to do next.
    /// </summary>
    public sealed class XrefBindRefusedViewModel
    {
        /// <summary>Makes the box.</summary>
        /// <param name="lines">The lines -XREF Bind wrote.</param>
        /// <param name="hint">What to do next.</param>
        /// <exception cref="ArgumentNullException">Thrown when the lines are null.</exception>
        public XrefBindRefusedViewModel(IReadOnlyList<string> lines, string hint)
        {
            Lines = lines ?? throw new ArgumentNullException(nameof(lines));
            Hint = hint ?? string.Empty;
        }

        /// <summary>
        /// Gets the lines -XREF Bind wrote: "Xref "column" is nested and cannot be bound.", or "Cannot bind unloaded xref(s).
        /// Reload them first:" with a line for each unloaded, or "xref "detail-B" is currently not found. Reload or detach
        /// before binding."
        /// </summary>
        public IReadOnlyList<string> Lines { get; }

        /// <summary>Gets what to do next, ending "The same lines are on the command line."</summary>
        public string Hint { get; }
    }
}
