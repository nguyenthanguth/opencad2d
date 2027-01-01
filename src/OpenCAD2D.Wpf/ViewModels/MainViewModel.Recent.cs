using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A file of Recent Documents, as the application menu and the start screen list it: its name, folder and when it was
    /// opened, its pin, and, read only once asked for, its version, date, size and preview picture.
    /// </summary>
    public sealed class RecentDocumentViewModel : ObservableObject
    {
        private readonly Func<DateTime> _now;
        private readonly object _readLock = new object();
        private volatile Task _reading;
        private volatile string _versionText;
        private volatile string _modifiedText;
        private volatile string _sizeText;
        private volatile ImageSource _thumbnail;

        internal RecentDocumentViewModel(
            GlobalRecentFile file,
            Func<DateTime> now,
            Action<RecentDocumentViewModel> open,
            Action<RecentDocumentViewModel> pin
        )
        {
            Path = file.Path;
            IsPinned = file.IsPinned;
            Opened = file.Opened;
            _now = now;
            OpenCommand = new DelegateCommand(_ => open(this));
            PinCommand = new DelegateCommand(_ => pin(this));
        }

        /// <summary>Gets the full path of the file.</summary>
        public string Path { get; }

        /// <summary>Gets the name of the file, as plan-level2.dxf.</summary>
        public string Name => CadSettingsFile.FileNameOf(Path);

        /// <summary>Gets the folder of the file, as D:\Projects\House.</summary>
        public string Folder
        {
            get
            {
                int at = Path.LastIndexOfAny(new[] { '\\', '/' });
                return at > 0 ? Path.Substring(0, at) : string.Empty;
            }
        }

        /// <summary>The bytes of the file, as read with <see cref="SizeText"/>; -1 until then and where it is gone.</summary>
        internal long Length => System.Threading.Interlocked.Read(ref _length);

        private long _length = -1;

        /// <summary>Gets whether the file is pinned.</summary>
        public bool IsPinned { get; }

        /// <summary>Gets whether it is the first file not pinned after pinned ones, drawn below a rule in the application menu.</summary>
        public bool IsFirstAfterPinned { get; internal set; }

        /// <summary>Gets "Unpin" or "Pin", what the pin button does.</summary>
        public string PinText => IsPinned ? CadTexts.Get("ui.main.unpin") : CadTexts.Get("ui.main.pin");

        /// <summary>Gets when the file was last opened, in UTC.</summary>
        public DateTime Opened { get; }

        /// <summary>Gets when the file was last opened, in words: "today 09:14", "yesterday 16:40", or the date, "2026-10-30".</summary>
        public string OpenedText
        {
            get
            {
                DateTime local = Opened.ToLocalTime();
                DateTime today = _now().Date;
                string time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
                return local.Date == today ? CadTexts.Format("ui.main.today", time)
                    : local.Date == today.AddDays(-1) ? CadTexts.Format("ui.main.yesterday", time)
                    : local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// Gets the version of the file in words, as "AutoCAD 2018 DXF (AC1032)": read from the top of the file on a worker
        /// thread the first time it is asked for, null until then, and raised as changed once read.
        /// </summary>
        public string VersionText
        {
            get
            {
                Read();
                return _versionText;
            }
        }

        /// <summary>
        /// Gets when the file was last written, as "2026-11-10 09:14"; "not found" where the file is gone. Read on a worker
        /// thread the first time it is asked for, null until then, and raised as changed once read.
        /// </summary>
        public string ModifiedText
        {
            get
            {
                Read();
                return _modifiedText;
            }
        }

        /// <summary>
        /// Gets the size of the file, as "1.2 MB" or "412 KB"; empty where the file is gone. Read on a worker thread the first
        /// time it is asked for, null until then, and raised as changed once read.
        /// </summary>
        public string SizeText
        {
            get
            {
                Read();
                return _sizeText;
            }
        }

        /// <summary>
        /// Gets the preview picture the file keeps (its THUMBNAILIMAGE section), read from its end on a worker thread the first
        /// time it is asked for and raised as changed once read; null for none, or until then.
        /// </summary>
        public ImageSource Thumbnail
        {
            get
            {
                Read();
                return _thumbnail;
            }
        }

        /// <summary>Gets whether the file keeps a preview picture.</summary>
        public bool HasThumbnail => Thumbnail != null;

        /// <summary>
        /// Gets the picture of its card and row on the Start tab: the preview the file keeps (<see cref="Thumbnail"/>), else, for a
        /// drawing of <see cref="LargestDrawn"/> bytes at most, its model space drawn on another thread, two files at a time, and
        /// raised as changed once drawn; null for a larger one, one that does not read, or until then.
        /// </summary>
        public ImageSource Picture
        {
            get
            {
                _wantsPicture = true;
                Read();

                if (_reading.IsCompleted)
                {
                    Draw();
                }

                return _thumbnail ?? _drawn;
            }
        }

        /// <summary>Gets whether it has a picture to show (<see cref="Picture"/>).</summary>
        public bool HasPicture => Picture != null;

        /// <summary>Gets what the pin of its card is called, as "Pin plan.dxf".</summary>
        public string PinName => CadTexts.Join(PinText, " ", Name);

        // The largest file drawn for a card: a DXF of 50 000 lines, 4.9 MB, drawn in 0.2 s (a DWG of 3 MB 1 s) off the window's thread.
        internal const long LargestDrawn = 5 * 1024 * 1024;

        private static readonly TaskScheduler Drawers = new ConcurrentExclusiveSchedulerPair(
            TaskScheduler.Default,
            2
        ).ConcurrentScheduler;

        private volatile bool _wantsPicture;
        private volatile ImageSource _drawn;
        private long _written;
        private long _drawnWritten;
        private long _drawnLength;
        private int _drawing;

        /// <summary>Takes over the picture drawn for the row that stood for the file before, kept while the file is as it was.</summary>
        internal void Keep(RecentDocumentViewModel before)
        {
            _drawn = before._drawn;
            _drawnWritten = before._drawnWritten;
            _drawnLength = before._drawnLength;
        }

        // Draws the file for its card where it keeps no preview, is small enough and was not drawn as it now is.
        private void Draw()
        {
            long length = Length;

            if (
                !_wantsPicture
                || _thumbnail != null
                || length <= 0
                || length > LargestDrawn
                || (_drawn != null && _drawnLength == length && _drawnWritten == _written)
                || System.Threading.Interlocked.Exchange(ref _drawing, 1) != 0
            )
            {
                return;
            }

            long written = _written;
            Task.Factory.StartNew(
                () =>
                {
                    ImageSource picture = ExternalReferencesViewModel.PreviewOf(Path, false, null, 400, 168);
                    _drawn = picture;
                    _drawnLength = length;
                    _drawnWritten = written;

                    // One that does not read is not tried again for this row.
                    if (picture != null)
                    {
                        System.Threading.Interlocked.Exchange(ref _drawing, 0);
                        Raise(nameof(Picture));
                        Raise(nameof(HasPicture));
                    }
                },
                System.Threading.CancellationToken.None,
                TaskCreationOptions.None,
                Drawers
            );
        }

        /// <summary>Gets the command that opens the file.</summary>
        public ICommand OpenCommand { get; }

        /// <summary>Gets the command that pins or unpins the file.</summary>
        public ICommand PinCommand { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;

        /// <summary>Reads a file's modified date and size on the worker thread (a seam for tests).</summary>
        internal Func<string, (string Modified, string Size)> DetailsReader { get; set; } = ReadDetails;

        internal Func<byte[], ImageSource> ThumbnailDecoder { get; set; } = DecodeThumbnail;

        /// <summary>
        /// The reading of the file's version, modified date, size and preview, started on a worker thread the first time any of
        /// them is asked for, so that a list of files on a slow share does not hold the window; each is cached and raised as
        /// changed once read.
        /// </summary>
        internal Task WhenRead()
        {
            Read();
            return _reading;
        }

        private static (string Modified, string Size) ReadDetails(string path)
        {
            CadFileProbe probe = CadPaths.ProbeFile(path);

            if (probe == CadFileProbe.Inaccessible)
            {
                return (CadTexts.Get("ui.main.unavailable"), string.Empty);
            }

            if (probe == CadFileProbe.Missing)
            {
                return (CadTexts.Get("ui.main.not-found-2"), string.Empty);
            }

            try
            {
                var info = new FileInfo(CadSettingsFile.LongIfNeeded(path));

                if (!info.Exists)
                {
                    return (CadTexts.Get("ui.main.not-found-2"), string.Empty);
                }

                string modified = info.LastWriteTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                long bytes = info.Length;
                string size =
                    bytes >= 1024 * 1024
                        ? CadTexts.Format(
                            "ui.main.mb",
                            (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture)
                        )
                        : CadTexts.Format(
                            "ui.main.kb",
                            Math.Max(1L, (bytes + 1023) / 1024).ToString(CultureInfo.InvariantCulture)
                        );
                return (modified, size);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is SecurityException
                )
            {
                GeometryHelperLog.Debug(
                    "RecentDocumentViewModel: the details of " + path + " could not be read: " + exception.Message
                );
                return (CadTexts.Get("ui.main.unavailable"), string.Empty);
            }
        }

        private static long LengthOf(string path, string modified)
        {
            if (modified == "not found" || modified == "unavailable")
            {
                return -1;
            }

            try
            {
                var info = new FileInfo(CadSettingsFile.LongIfNeeded(path));
                return info.Exists ? info.Length : -1;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is SecurityException
                )
            {
                return -1;
            }
        }

        private static long WrittenOf(string path)
        {
            try
            {
                return File.GetLastWriteTimeUtc(CadSettingsFile.LongIfNeeded(path)).Ticks;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is SecurityException
                )
            {
                return 0;
            }
        }

        private static ImageSource DecodeThumbnail(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            {
                BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                frame.Freeze();
                return frame;
            }
        }

        private long _retryAfterTicks;

        private void Read()
        {
            if (_reading != null && (_retryAfterTicks == 0 || DateTime.UtcNow.Ticks < _retryAfterTicks))
            {
                return;
            }

            lock (_readLock)
            {
                if (_reading != null && (_retryAfterTicks == 0 || DateTime.UtcNow.Ticks < _retryAfterTicks))
                {
                    return;
                }

                _retryAfterTicks = 0;
                // A thread of its own: a share that is gone holds one for 20 s, and 25 of them are not to hold up the pool's
                // threads the files of this computer are read on.
                _reading = Task.Factory.StartNew(
                    () =>
                    {
                        (string modifiedText, string sizeText) = DetailsReader(Path);
                        CadFileHeader header = CadFileHeader.Read(Path);
                        ImageSource thumbnail = null;

                        if (header.Thumbnail != null)
                        {
                            try
                            {
                                thumbnail = ThumbnailDecoder(header.Thumbnail);
                            }
                            catch (Exception exception)
                                when (exception is NotSupportedException
                                    || exception is FileFormatException
                                    || exception is ArgumentException
                                    || exception is InvalidOperationException
                                    || exception is COMException
                                    || exception is IOException
                                )
                            {
                                GeometryHelperLog.Debug(
                                    "RecentDocumentViewModel: the preview of "
                                        + Path
                                        + " does not read: "
                                        + exception.Message
                                );
                            }
                        }

                        long length = LengthOf(Path, modifiedText);
                        _written = length < 0 ? 0 : WrittenOf(Path);
                        System.Threading.Interlocked.Exchange(ref _length, length);
                        _versionText = header.VersionText;
                        _modifiedText = modifiedText;
                        _sizeText = sizeText;
                        _thumbnail = thumbnail;

                        if (string.Equals(modifiedText, "unavailable", StringComparison.Ordinal))
                        {
                            _retryAfterTicks = DateTime.UtcNow.AddSeconds(5).Ticks;
                        }

                        Raise(nameof(VersionText));
                        Raise(nameof(ModifiedText));
                        Raise(nameof(SizeText));
                        Raise(nameof(Thumbnail));
                        Raise(nameof(HasThumbnail));
                        Raise(nameof(Picture));
                        Raise(nameof(HasPicture));
                        Draw();
                    },
                    System.Threading.CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default
                );
            }
        }
    }

    /// <summary>
    /// An item of the application menu: a command of its left column (New, Open, Save, Save As, Import, Export, Print,
    /// Close), or an entry of the list one of them shows (PNG, Plot, Page Setup), with its words, icon and what it runs.
    /// </summary>
    public sealed class AppMenuItemViewModel : ObservableObject
    {
        private bool _isShown;

        internal AppMenuItemViewModel(
            string key,
            string name,
            string iconKey,
            string description,
            Action run,
            bool isEnabled = true,
            IReadOnlyList<AppMenuItemViewModel> items = null,
            bool runFirst = true
        )
        {
            Key = key;
            Name = name ?? string.Empty;
            IconKey = iconKey;
            Description = description ?? string.Empty;
            IsEnabled = isEnabled && (run != null || (items != null && items.Any(i => i.IsEnabled)));
            Items = items ?? Array.Empty<AppMenuItemViewModel>();
            Action action = run ?? (runFirst ? Items.FirstOrDefault(i => i.IsEnabled)?.Run : null);
            Command = new DelegateCommand(_ => action?.Invoke(), _ => IsEnabled && action != null);
            Run = run;
        }

        /// <summary>Gets the key of the item, as "export"; null for an entry of a list.</summary>
        public string Key { get; }

        /// <summary>Gets the words, as "Save As" or "PNG"; empty for a rule between groups.</summary>
        public string Name { get; }

        /// <summary>Gets its icon: a key of the icon set, as GhIconSaveAs, or path data on a grid of 24; null for none.</summary>
        public string IconKey { get; }

        /// <summary>Gets the line under an entry's name, as "An image of the drawing area as shown (PNGOUT)".</summary>
        public string Description { get; }

        /// <summary>Gets whether it can be chosen; an entry not built yet is shown greyed.</summary>
        public bool IsEnabled { get; }

        /// <summary>Gets whether it is a rule between groups.</summary>
        public bool IsSeparator => Name.Length == 0;

        /// <summary>Gets whether its list is the one shown at the right, the item then drawn chosen.</summary>
        public bool IsShown
        {
            get => _isShown;
            internal set => Set(ref _isShown, value);
        }

        /// <summary>Gets the entries of the list it shows where the pointer rests on it; empty for an item with none.</summary>
        public IReadOnlyList<AppMenuItemViewModel> Items { get; }

        /// <summary>Gets whether it shows a list, drawn with ▸.</summary>
        public bool HasItems => Items.Count > 0;

        /// <summary>Gets what choosing it does: its own action, or the first entry of its list that can be chosen, or nothing where the item only opens its list.</summary>
        public ICommand Command { get; }

        internal Action Run { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// The application menu of the G button, as AutoCAD 2021's: a search box for the commands, the column of New, Open, Save,
    /// Save As, Import, Export, Print, Drawing Utilities and Close, and at the right Recent Documents, or the list of the item
    /// the pointer rests on; Options and Exit at the foot.
    /// </summary>
    /// <remarks>
    /// Import's Other Formats runs IMPORT, AutoCAD 2021's PDF and DGN having no command here. Export lists AutoCAD 2021's
    /// entries that have a command here in its order: DWF (EXPORTDWF) and DWFx (EXPORTDWFX), greyed with the ribbon's reason as
    /// there is no DWF writer yet, then PDF (EXPORTPDF), PNG, JPG and BMP (PNGOUT, JPGOUT, BMPOUT), Block or objects to a DXF
    /// (WBLOCK) and Other Formats (EXPORT); a click on Export itself runs EXPORTPDF. Drawing Utilities lists Drawing Properties
    /// (DWGPROPS), Units (UNITS), Audit (AUDIT), Status (STATUS), Purge (PURGE), Recover (RECOVER) and Open the Drawing Recovery
    /// Manager (DRAWINGRECOVERY), and a click on Drawing Utilities itself only shows its list without running a default command;
    /// New and Open list Sheet Set (NEWSHEETSET, OPENSHEETSET) after Drawing. Entries of AutoCAD's menu that have no command here
    /// (Import's PDF and DGN, Export's 3D DWF, DGN and FBX, Publish, Recover with Xrefs, Manage Plotters; Drawing Standards
    /// stands under Save As in AutoCAD and is the Standards keyword of SAVEAS here) are left out, not listed greyed.
    /// </remarks>
    public sealed class AppMenuViewModel : ObservableObject
    {
        // The icons of the design (AppMenu), as path data on a grid of 24.
        private const string IconNew =
            "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M12 11v6M9 14h6";
        private const string IconOpen = "M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";
        private const string IconSave = "M5 3h11l3 3v15H5zM8 3v5h7V3M8 21v-7h8v7";
        private const string IconSaveAs = "M5 3h11l3 3v7M8 3v5h7V3M5 3v18h7M15 21l6-6-2-2-6 6v2z";
        private const string IconExport = "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h4M14 3v5h5v4M15 18h7M19 15l3 3-3 3";
        private const string IconImport =
            "M14 3H7a2 2 0 0 0-2 2v4M14 3l5 5v11a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2v-2M14 3v5h5M2 13h9M8 10l3 3-3 3";
        private const string IconDwf =
            "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M8 17l2-5 2 3 2-3 2 5";
        private const string IconPrint =
            "M7 9V3h10v6M7 17H5a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2h-2M7 14h10v7H7z";
        private const string IconClose =
            "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M9.5 12.5l5 5M14.5 12.5l-5 5";
        private const string IconDxf =
            "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M12 11v6M9 14l3 3 3-3";
        private const string IconPdf =
            "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M9 13h6M9 17h6";
        private const string IconImage = "M4 5h16v14H4zM4 15l5-5 4 4 3-3 4 4M15 9h.01";
        private const string IconBlock = "M4 7l8-4 8 4v10l-8 4-8-4zM4 7l8 4 8-4M12 11v10";
        private const string IconOther = "M5 12h.01M12 12h.01M19 12h.01";
        private const string IconPreview = "M10 10m-6 0a6 6 0 1 0 12 0a6 6 0 1 0-12 0M14.5 14.5 20 20";
        private const string IconSetup = "M4 4h16v16H4zM8 8h8M8 12h8M8 16h5";
        private const string IconBatch = "M7 3h12v14M4 6h12v15H4z";
        private const string IconStyles =
            "M12 3a9 9 0 1 0 0 18c1 0 2-1 1-2-1-2 0-3 2-3h3a3 3 0 0 0 3-3 9 9 0 0 0-9-10zM7 12h.01M9 7h.01M15 7h.01";

        private readonly MainViewModel _model;
        private string _searchText = string.Empty;
        private AppMenuItemViewModel _shown;
        private IReadOnlyList<CommandSuggestionViewModel> _results = Array.Empty<CommandSuggestionViewModel>();

        internal AppMenuViewModel(MainViewModel model, string appName)
        {
            _model = model;
            ExitText = CadTexts.Format(
                "ui.main.exit-2",
                (string.IsNullOrWhiteSpace(appName) ? "OpenCAD2D" : appName.Trim())
            );
            bool open = model.HasDocument;
            Items = new[]
            {
                new AppMenuItemViewModel(
                    "new",
                    CadTexts.Get("ui.main.new-of-the-menu"),
                    IconNew,
                    null,
                    null,
                    true,
                    NewItems(model)
                ),
                new AppMenuItemViewModel(
                    "open",
                    CadTexts.Get("ui.main.open-3"),
                    IconOpen,
                    null,
                    null,
                    true,
                    new[]
                    {
                        Entry(
                            CadTexts.Get("ui.main.drawing"),
                            IconOpen,
                            CadTexts.Get("ui.main.open-a-dwg-or-dxf-file"),
                            () => model.OpenCommand.Execute(null)
                        ),
                        Entry(
                            CadTexts.Get("ui.main.sheet-set"),
                            IconBatch,
                            CadTexts.Get("ui.main.open-a-sheet-set-in-the"),
                            Start("OPENSHEETSET")
                        ),
                    }
                ),
                new AppMenuItemViewModel(
                    "save",
                    CadTexts.Get("ui.main.save"),
                    IconSave,
                    CadTexts.Get("ui.main.save-the-drawing-qsave-ctrl-s"),
                    () => model.Save(),
                    open
                ),
                new AppMenuItemViewModel(
                    "saveas",
                    CadTexts.Get("ui.main.save-as-2"),
                    IconSaveAs,
                    null,
                    null,
                    true,
                    new[]
                    {
                        Entry(
                            CadTexts.Get("ui.main.drawing"),
                            IconDxf,
                            CadTexts.Get("ui.main.save-the-drawing-as-a-dwg"),
                            Start("SAVEAS"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.drawing-template"),
                            IconSaveAs,
                            CadTexts.Get("ui.main.save-as-a-template-for-new"),
                            () => _model.SaveAsTemplate(),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.other-formats"),
                            IconOther,
                            CadTexts.Get("ui.main.save-in-another-format-bitmap-metafile"),
                            Start("EXPORT"),
                            open
                        ),
                    }
                ),
                Rule(),
                new AppMenuItemViewModel(
                    "import",
                    CadTexts.Get("ui.main.import"),
                    IconImport,
                    null,
                    null,
                    true,
                    new[]
                    {
                        Entry(
                            CadTexts.Get("ui.main.other-formats"),
                            IconImport,
                            CadTexts.Get("ui.main.a-dwg-or-dxf-drawing-brought"),
                            Start("IMPORT"),
                            open
                        ),
                    }
                ),
                new AppMenuItemViewModel(
                    "export",
                    CadTexts.Get("ui.main.export-2"),
                    IconExport,
                    null,
                    open ? Start("EXPORTPDF") : null,
                    open,
                    new[]
                    {
                        Entry("DWF", IconDwf, CadTexts.Get("ui.main.there-is-no-dwf-writer-yet"), null, false),
                        Entry(
                            CadTexts.Get("ui.main.dwfx"),
                            IconDwf,
                            CadTexts.Get("ui.main.there-is-no-dwfx-writer-yet"),
                            null,
                            false
                        ),
                        Entry(
                            "PDF",
                            IconPdf,
                            CadTexts.Get("ui.main.the-current-layout-or-the-display"),
                            Start("EXPORTPDF"),
                            open
                        ),
                        Entry(
                            "PNG",
                            IconImage,
                            CadTexts.Get("ui.main.an-image-of-the-drawing-area"),
                            Start("PNGOUT"),
                            open
                        ),
                        Entry(
                            "JPG",
                            IconImage,
                            CadTexts.Get("ui.main.an-image-of-the-drawing-area-2"),
                            Start("JPGOUT"),
                            open
                        ),
                        Entry(
                            "BMP",
                            IconImage,
                            CadTexts.Get("ui.main.an-image-of-the-drawing-area-3"),
                            Start("BMPOUT"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.block-or-objects-to-a-dxf"),
                            IconBlock,
                            CadTexts.Get("ui.main.write-a-block-or-the-objects"),
                            Start("WBLOCK"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.other-formats"),
                            IconOther,
                            CadTexts.Get("ui.main.export-to-another-format-bitmap-metafile"),
                            Start("EXPORT"),
                            open
                        ),
                    }
                ),
                new AppMenuItemViewModel(
                    "print",
                    CadTexts.Get("ui.main.print"),
                    IconPrint,
                    null,
                    null,
                    true,
                    new[]
                    {
                        Entry(
                            CadTexts.Get("ui.main.plot-2"),
                            IconPrint,
                            CadTexts.Get("ui.main.plot-the-model-or-a-layout"),
                            Start("PLOT"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.batch-plot"),
                            IconBatch,
                            CadTexts.Get("ui.main.plot-several-drawings-and-layouts-at"),
                            Start("PUBLISH"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.plot-preview"),
                            IconPreview,
                            CadTexts.Get("ui.main.see-the-drawing-as-it-will"),
                            Start("PREVIEW"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.page-setup"),
                            IconSetup,
                            CadTexts.Get("ui.main.control-the-page-layout-plot-device"),
                            Start("PAGESETUP"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.manage-plot-styles"),
                            IconStyles,
                            CadTexts.Get("ui.main.edit-and-make-plot-style-tables"),
                            Start("STYLESMANAGER"),
                            open
                        ),
                    }
                ),
                new AppMenuItemViewModel(
                    "utilities",
                    CadTexts.Get("ui.main.drawing-utilities"),
                    IconSetup,
                    null,
                    null,
                    true,
                    new[]
                    {
                        Entry(
                            CadTexts.Get("ui.main.drawing-properties"),
                            IconSetup,
                            CadTexts.Get("ui.main.the-summary-statistics-and-custom-properties"),
                            Start("DWGPROPS"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.units"),
                            IconSetup,
                            CadTexts.Get("ui.main.the-units-of-length-and-angle"),
                            () => _model.StartButtonCommand("UNITS"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.audit"),
                            IconSetup,
                            CadTexts.Get("ui.main.check-the-drawing-for-errors-and"),
                            Start("AUDIT"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.status"),
                            IconSetup,
                            CadTexts.Get("ui.main.report-the-state-of-the-drawing"),
                            Start("STATUS"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.purge"),
                            IconSetup,
                            CadTexts.Get("ui.main.remove-the-named-objects-nothing-uses"),
                            Start("PURGE"),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.recover"),
                            IconSetup,
                            CadTexts.Get("ui.main.open-a-drawing-that-is-damaged"),
                            Start("RECOVER")
                        ),
                        Entry(
                            CadTexts.Get("ui.main.open-the-drawing-recovery-manager"),
                            IconSetup,
                            CadTexts.Get("ui.main.list-and-open-the-copies-autosave"),
                            Start("DRAWINGRECOVERY")
                        ),
                    },
                    runFirst: false
                ),
                Rule(),
                new AppMenuItemViewModel(
                    "close",
                    CadTexts.Get("ui.main.close"),
                    IconClose,
                    null,
                    null,
                    true,
                    new[]
                    {
                        Entry(
                            CadTexts.Get("ui.main.current-drawing"),
                            IconClose,
                            CadTexts.Get("ui.main.close-the-drawing-shown-close"),
                            () => model.CloseDocument(),
                            open
                        ),
                        Entry(
                            CadTexts.Get("ui.main.all-drawings"),
                            IconClose,
                            CadTexts.Get("ui.main.close-every-drawing-open-asking-once"),
                            () => model.CloseAllDocuments(),
                            open
                        ),
                    }
                ),
            };
            OptionsCommand = new DelegateCommand(_ => Done(() => model.RequestSettings(null)));
            ExitCommand = new DelegateCommand(_ => Done(() => ExitRequested?.Invoke(this, EventArgs.Empty)));
            PropertyChangedEventManager.AddHandler(
                _model,
                OnModelPropertyChanged,
                nameof(MainViewModel.RecentDocuments)
            );
        }

        /// <summary>Raised when an item has been chosen: the window closes the menu.</summary>
        public event EventHandler Chosen;

        /// <summary>Raised by Exit: the window closes, asking first about the drawings not saved.</summary>
        public event EventHandler ExitRequested;

        /// <summary>Gets the items of the left column, a rule between groups.</summary>
        public IReadOnlyList<AppMenuItemViewModel> Items { get; }

        /// <summary>Gets or sets the item whose list is shown at the right; null for Recent Documents.</summary>
        public AppMenuItemViewModel ShownItem
        {
            get => _shown;
            set
            {
                if (Set(ref _shown, value != null && value.HasItems ? value : null))
                {
                    foreach (AppMenuItemViewModel item in Items)
                    {
                        item.IsShown = item == _shown;
                    }

                    Raise(nameof(IsRecentShown));
                    Raise(nameof(ShownTitle));
                }
            }
        }

        /// <summary>Gets whether the right shows Recent Documents.</summary>
        public bool IsRecentShown => _shown == null && !IsSearching;

        /// <summary>Gets the title of the list shown at the right, as "Export a copy of the drawing to other file formats".</summary>
        public string ShownTitle
        {
            get
            {
                switch (_shown?.Key)
                {
                    case "new":
                        return CadTexts.Get("ui.main.title.make-a-new-drawing");
                    case "open":
                        return CadTexts.Get("ui.main.title.open-a-drawing");
                    case "saveas":
                        return CadTexts.Get("ui.main.title.save-a-copy-of-the-drawing");
                    case "import":
                        return CadTexts.Get("ui.main.title.import-files-of-other-formats");
                    case "export":
                        return CadTexts.Get("ui.main.title.export-a-copy-of-the-drawing");
                    case "print":
                        return CadTexts.Get("ui.main.title.plot-a-drawing");
                    case "utilities":
                        return CadTexts.Get("ui.main.title.drawing-utilities-properties-units-audit-status");
                    case "close":
                        return CadTexts.Get("ui.main.title.close-drawings");
                    default:
                        return string.Empty;
                }
            }
        }

        /// <summary>Gets the recent files the right shows, the pinned ones first: the window's list as the application menu keeps it (<see cref="MainViewModel.MenuDocuments"/>).</summary>
        public IReadOnlyList<RecentDocumentViewModel> RecentDocuments => _model.MenuDocuments;

        /// <summary>Gets or sets the text of the search box; the right then lists the commands whose name or description holds it.</summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (Set(ref _searchText, value ?? string.Empty))
                {
                    string query = _searchText.Trim();
                    SearchResults =
                        query.Length == 0 ? Array.Empty<CommandSuggestionViewModel>() : _model.SearchCommands(query);
                    Raise(nameof(IsSearching));
                    Raise(nameof(IsRecentShown));
                }
            }
        }

        /// <summary>Gets whether the search box holds text.</summary>
        public bool IsSearching => !string.IsNullOrWhiteSpace(_searchText);

        /// <summary>Gets the commands the search found, as the command line's AutoComplete orders them.</summary>
        public IReadOnlyList<CommandSuggestionViewModel> SearchResults
        {
            get => _results;
            private set => Set(ref _results, value);
        }

        /// <summary>Gets the command of Options at the foot: Global settings.</summary>
        public ICommand OptionsCommand { get; }

        /// <summary>Gets the command of Exit at the foot.</summary>
        public ICommand ExitCommand { get; }

        /// <summary>Gets the words of Exit, with the name of the app: "Exit OpenCAD2D".</summary>
        public string ExitText { get; }

        /// <summary>Opens a file of Recent Documents; the menu closes.</summary>
        /// <param name="document">The file.</param>
        public void OpenRecent(RecentDocumentViewModel document)
        {
            if (document != null)
            {
                Done(() => _model.OpenRecent(document));
            }
        }

        /// <summary>Runs a command the search found.</summary>
        /// <param name="row">The row.</param>
        public void RunSearchResult(CommandSuggestionViewModel row)
        {
            if (row != null)
            {
                Done(() => _model.RunSuggestion(row));
            }
        }

        /// <summary>Chooses an item: its action, or the first entry of its list, closing the menu; an item that only opens its list shows that list.</summary>
        /// <param name="item">The item.</param>
        public void Choose(AppMenuItemViewModel item)
        {
            if (item == null)
            {
                return;
            }

            if (item.Command.CanExecute(null))
            {
                Done(() => item.Command.Execute(null));
            }
            else if (item.IsEnabled && item.HasItems)
            {
                ShownItem = item;
            }
        }

        private static IReadOnlyList<AppMenuItemViewModel> NewItems(MainViewModel model)
        {
            var items = new List<AppMenuItemViewModel>
            {
                Entry(
                    CadTexts.Get("ui.main.drawing"),
                    IconNew,
                    CadTexts.Get("ui.main.a-new-drawing-from-a-template"),
                    () => model.NewDrawingChoosingTemplate()
                ),
                Entry(
                    CadTexts.Get("ui.main.sheet-set"),
                    IconBatch,
                    CadTexts.Get("ui.main.make-a-sheet-set-from-an"),
                    () => model.StartCommand("NEWSHEETSET")
                ),
            };

            CadNewDocumentOffer offer = model.NewDocumentOffer;

            if (offer != null)
            {
                items.Add(
                    Entry(offer.Name, IconNew, offer.Description, () => model.NewOfferedDocumentCommand.Execute(null))
                );
            }

            return items;
        }

        private static AppMenuItemViewModel Entry(
            string name,
            string icon,
            string description,
            Action run,
            bool isEnabled = true
        ) => new AppMenuItemViewModel(null, name, icon, description, run, isEnabled);

        private static AppMenuItemViewModel Rule() =>
            new AppMenuItemViewModel(null, string.Empty, null, null, null, false);

        private Action Start(string command) => () => _model.StartCommand(command);

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e) =>
            Raise(nameof(RecentDocuments));

        private void Done(Action action)
        {
            PropertyChangedEventManager.RemoveHandler(
                _model,
                OnModelPropertyChanged,
                nameof(MainViewModel.RecentDocuments)
            );
            Chosen?.Invoke(this, EventArgs.Empty);
            action();
        }
    }

    /// <summary>The recent files of the window, kept in the settings file, and the application menu.</summary>
    public sealed partial class MainViewModel
    {
        private IReadOnlyList<RecentDocumentViewModel> _recentDocuments = Array.Empty<RecentDocumentViewModel>();
        private bool _isRecentLarge;

        /// <summary>
        /// Gets the files of Recent Documents, as the application menu and the start screen list them: the pinned ones first
        /// in the order pinned, then the others by the date opened, newest first, <see cref="GlobalSettings.RecentFilesShown"/>
        /// in all unless more are pinned. A file opened by any way (the Open dialog, a drop, the command line of the app, the
        /// lists themselves) goes to the top.
        /// </summary>
        public IReadOnlyList<RecentDocumentViewModel> RecentDocuments => _recentDocuments;

        /// <summary>Gets the pinned files of <see cref="RecentDocuments"/>.</summary>
        public IReadOnlyList<RecentDocumentViewModel> PinnedDocuments =>
            _recentDocuments.Where(d => d.IsPinned).ToList();

        /// <summary>Gets the files of <see cref="RecentDocuments"/> not pinned.</summary>
        public IReadOnlyList<RecentDocumentViewModel> UnpinnedDocuments =>
            _recentDocuments.Where(d => !d.IsPinned).ToList();

        /// <summary>Gets whether a file is pinned, so that the PINNED heading shows.</summary>
        public bool HasPinnedDocuments => _recentDocuments.Any(d => d.IsPinned);

        /// <summary>Gets whether a file not pinned is listed, so that the RECENT heading shows.</summary>
        public bool HasUnpinnedDocuments => _recentDocuments.Any(d => !d.IsPinned);

        /// <summary>Gets whether any recent file is listed.</summary>
        public bool HasRecentDocuments => _recentDocuments.Count > 0;

        /// <summary>Gets or sets whether the start screen shows the recent files as large pictures rather than a list; a list by default.</summary>
        public bool IsRecentLarge
        {
            get => _isRecentLarge;
            set => Set(ref _isRecentLarge, value);
        }

        /// <summary>Gets the command of the start screen's list button: Recent Documents as a list.</summary>
        public ICommand ShowRecentAsListCommand =>
            _recentListCommand ?? (_recentListCommand = new DelegateCommand(_ => IsRecentLarge = false));

        /// <summary>Gets the command of the start screen's pictures button: Recent Documents as large pictures.</summary>
        public ICommand ShowRecentLargeCommand =>
            _recentLargeCommand ?? (_recentLargeCommand = new DelegateCommand(_ => IsRecentLarge = true));

        private DelegateCommand _recentListCommand;
        private DelegateCommand _recentLargeCommand;

        /// <summary>Gets or sets the clock the "today" and "yesterday" of the lists are told by; the machine's local time by default.</summary>
        internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

        /// <summary>Makes the application menu of the G button, its items as the drawing shown allows.</summary>
        /// <param name="appName">The name of the app, which Exit names: "OpenCAD2D"; null for "OpenCAD2D".</param>
        /// <returns>The menu.</returns>
        public AppMenuViewModel CreateAppMenu(string appName = null) => new AppMenuViewModel(this, appName);

        /// <summary>
        /// Opens a file of Recent Documents. One no longer on the disk, and not open, is taken off the list, the command line
        /// saying so, as AutoCAD drops a missing file when it is chosen.
        /// </summary>
        /// <param name="document">The file.</param>
        /// <returns>True when it is shown.</returns>
        public bool OpenRecent(RecentDocumentViewModel document)
        {
            if (document == null)
            {
                return false;
            }

            bool open = _files.Values.Any(f =>
                f.Document != null && (SamePath(f.Path, document.Path) || SamePath(f.Document.FileName, document.Path))
            );

            if (!open)
            {
                CadFileProbe probe = CadPaths.ProbeFile(document.Path);

                if (probe == CadFileProbe.Inaccessible)
                {
                    Say(CadTexts.Format("ui.main.cannot-access", document.Path));
                    return false;
                }

                if (probe == CadFileProbe.Missing)
                {
                    if (document.IsPinned)
                    {
                        Say(CadTexts.Format("ui.main.cannot-find", document.Path));
                        return false;
                    }

                    Say(CadTexts.Format("ui.main.cannot-find-it-is-taken-off", document.Path));

                    if (_settings.RemoveRecentFile(document.Path))
                    {
                        RebuildRecent();
                        SettingsChanged?.Invoke(this, EventArgs.Empty);
                    }

                    return false;
                }
            }

            return Open(document.Path);
        }

        /// <summary>Pins a file of Recent Documents, or unpins it; the settings file keeps the pins, which the start screen and the menu share.</summary>
        /// <param name="document">The file.</param>
        /// <param name="pinned">Whether to pin it.</param>
        public void PinRecent(RecentDocumentViewModel document, bool pinned)
        {
            if (document != null && _settings.SetFilePinned(document.Path, pinned))
            {
                RebuildRecent();
                SettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Closes every drawing open, as Close › All Drawings of the application menu: one with changes not saved asked about
        /// alone, several once together; Cancel closes none.
        /// </summary>
        /// <returns>Whether they were closed.</returns>
        public bool CloseAllDocuments() => CloseFiles(_files.Values.ToList());

        /// <summary>
        /// The commands and variables the application menu's search lists for a text: first those whose name holds it, as the
        /// command line's AutoComplete orders them; then, below a rule, the commands whose name and description together hold
        /// every word of it ("draw circle" finds CIRCLE and ARC by their descriptions), the commands whose description holds the
        /// words as typed first, then by name. The description is the one the Command Aliases and Keys dialog of Options shows; a command
        /// with none is found by its name alone. No more than 100 rows; none where no drawing is open.
        /// </summary>
        internal IReadOnlyList<CommandSuggestionViewModel> SearchCommands(string text)
        {
            const int MostRows = 100;

            if (_current == null)
            {
                return Array.Empty<CommandSuggestionViewModel>();
            }

            CadCommandRegistry registry = _current.Session.Registry;
            string typed = text.Trim();
            List<CommandSuggestionViewModel> rows = Suggest(registry, typed);
            string[] words = typed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var named = new HashSet<string>(
                rows.Where(r => !r.IsHeader && !r.IsVariable).Select(r => r.Command),
                StringComparer.OrdinalIgnoreCase
            );
            var found = new List<KeyValuePair<CadCommand, string>>();

            foreach (CadCommand command in registry.Commands)
            {
                string description = GlobalSettingsViewModel.DescriptionOf(command.Name);

                if (
                    description.Length > 0
                    && words.Length > 0
                    && !named.Contains(command.Name)
                    && words.All(w =>
                        description.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0
                        || CadUiLanguage.Show(description).IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0
                        || command.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0
                    )
                )
                {
                    found.Add(new KeyValuePair<CadCommand, string>(command, description));
                }
            }

            bool first = rows.Count > 0;

            foreach (
                KeyValuePair<CadCommand, string> each in found
                    .OrderBy(f => f.Value.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1)
                    .ThenBy(f => f.Key.Name, StringComparer.Ordinal)
            )
            {
                if (rows.Count >= MostRows)
                {
                    break;
                }

                rows.Add(
                    new CommandSuggestionViewModel(
                        each.Key.Name,
                        each.Key.Name,
                        false,
                        0,
                        0,
                        each.Value,
                        null,
                        first,
                        IconOf(each.Key.Name)
                    )
                );
                first = false;
            }

            return rows;
        }

        /// <summary>A file opened: first among the recent files, kept in the settings file.</summary>
        private void NoteRecentFile(string full)
        {
            _settings.NoteFileOpened(full, DateTime.UtcNow);
            RebuildRecent();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Gets the recent files the application menu lists: the pinned ones, then the others newest first, as many in all as
        /// Options' Application Menu "Number of recently-used files" says (<see cref="GlobalSettings.RecentFilesInMenu"/>, 9 by
        /// default) unless more are pinned.
        /// </summary>
        public IReadOnlyList<RecentDocumentViewModel> MenuDocuments => _menuDocuments;

        private IReadOnlyList<RecentDocumentViewModel> _menuDocuments = Array.Empty<RecentDocumentViewModel>();

        /// <summary>Makes the rows of Recent Documents again from the settings in use.</summary>
        private void RebuildRecent()
        {
            int pinned = _settings.RecentFiles.Count(f => f.IsPinned);
            var drawn = new Dictionary<string, RecentDocumentViewModel>(StringComparer.OrdinalIgnoreCase);

            foreach (RecentDocumentViewModel row in _recentDocuments)
            {
                drawn[row.Path] = row;
            }

            _recentDocuments = RecentRows(_settings.RecentFilesCount);

            foreach (RecentDocumentViewModel row in _recentDocuments)
            {
                if (drawn.TryGetValue(row.Path, out RecentDocumentViewModel before))
                {
                    row.Keep(before);
                }
            }

            _menuDocuments = RecentRows(_settings.RecentFilesInMenu);

            if (pinned > 0 && pinned < _recentDocuments.Count)
            {
                _recentDocuments[pinned].IsFirstAfterPinned = true;
            }

            Raise(nameof(RecentDocuments));
            Raise(nameof(MenuDocuments));
            Raise(nameof(PinnedDocuments));
            Raise(nameof(UnpinnedDocuments));
            Raise(nameof(HasPinnedDocuments));
            Raise(nameof(HasUnpinnedDocuments));
            Raise(nameof(HasRecentDocuments));
            RaiseStartLists();

            if (RecentSort == 2)
            {
                SortAgainOnceRead();
            }
        }

        // The pinned files, then the others newest first, up to the count in all unless more are pinned.
        private List<RecentDocumentViewModel> RecentRows(int count)
        {
            int pinned = _settings.RecentFiles.Count(f => f.IsPinned);
            return _settings
                .RecentFiles.Where(f => f.IsPinned)
                .Concat(_settings.RecentFiles.Where(f => !f.IsPinned).Take(Math.Max(0, count - pinned)))
                .Select(f => new RecentDocumentViewModel(f, Now, d => OpenRecent(d), d => PinRecent(d, !d.IsPinned)))
                .ToList();
        }
    }
}
