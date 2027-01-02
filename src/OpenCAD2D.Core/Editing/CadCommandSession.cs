using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>How a command ended.</summary>
    public enum CadCommandOutcome
    {
        /// <summary>It ran to its end.</summary>
        Completed,

        /// <summary>Esc ended it; what it had made before stays, as AutoCAD keeps the lines a LINE drew.</summary>
        Cancelled,

        /// <summary>It failed: its edits were taken back.</summary>
        Failed,
    }

    /// <summary>A request of a command to the window: open Properties, the Layer manager, Global settings, save, or show a drawing RECOVER opened.</summary>
    public sealed class CadUiRequestEventArgs : EventArgs
    {
        internal CadUiRequestEventArgs(string name, CadDocument document = null, object payload = null)
        {
            Name = name;
            Document = document;
            Payload = payload;
        }

        /// <summary>Gets the plot PLOT, PREVIEW, PAGESETUP or -PLOT hands the window, the <see cref="Payload"/> of those requests; null for every other request.</summary>
        public CadPlotJob Plot => Payload as CadPlotJob;

        /// <summary>
        /// Gets the image PNGOUT, JPGOUT or BMPOUT hands the window, the <see cref="Payload"/> of those requests and of
        /// IMAGEOUT; null for every other request.
        /// </summary>
        public CadImageJob Image => Payload as CadImageJob;

        /// <summary>Gets the file EXPORT or -EXPORT asks for, the <see cref="Payload"/> of those requests; null for every other request.</summary>
        public CadExportJob Export => Payload as CadExportJob;

        /// <summary>Gets what AutoLISP's <c>getfiled</c> asks, the <see cref="Payload"/> of the GETFILED request; null for every other request.</summary>
        public CadGetFileRequest GetFile => Payload as CadGetFileRequest;

        /// <summary>Gets what AutoLISP's <c>acad_colordlg</c> asks, the <see cref="Payload"/> of the ACADCOLORDLG request; null for every other request.</summary>
        public CadColorDialogRequest ColorDialog => Payload as CadColorDialogRequest;

        /// <summary>
        /// Gets what is asked: PROPERTIES, LAYER, OPTIONS, QSAVE, RECOVER, PLOT, PREVIEW, PAGESETUP, -PLOT to write a plot to a
        /// file, PNGOUT, JPGOUT or BMPOUT for the file of an image, IMAGEOUT to draw the image and write it, EXPORT or -EXPORT
        /// for the file of an export, or MATCHPROP for its Property Settings dialog, which sets the session's
        /// <see cref="CadCommandSession.MatchProperties"/>; or ALERT, a message AutoLISP's <c>alert</c> asks the window to show with an OK button, its text the <see cref="Payload"/>: a window that shows it sets <see cref="Handled"/>, and a command line with no window writes the text as lines; or GETFILED, the file dialog AutoLISP's <c>getfiled</c> asks the window to show, its <see cref="CadGetFileRequest"/> the <see cref="Payload"/> (<see cref="GetFile"/>): a window that shows it sets <see cref="Handled"/> and puts the path chosen in <see cref="Answer"/>; or ACADCOLORDLG, the Select Color dialog AutoLISP's <c>acad_colordlg</c> asks the window to show, its <see cref="CadColorDialogRequest"/> the <see cref="Payload"/> (<see cref="ColorDialog"/>): a window that shows it sets <see cref="Handled"/> and puts the index colour chosen in <see cref="Answer"/>; or ACTIVEXSAVEAS, AutoLISP's <c>vla-SaveAs</c> asking the window to save the drawing as its Save As does, with no question, its <see cref="CadExportJob"/> the <see cref="Payload"/> (<see cref="Export"/>): a window that shows the drawing saves it, sets <see cref="Handled"/> and leaves <see cref="Answer"/> null, or puts there why it was not saved.
        /// </summary>
        public string Name { get; }

        /// <summary>Gets the document to show, for RECOVER the drawing recovered; null for the other requests.</summary>
        public CadDocument Document { get; }

        /// <summary>
        /// Gets what the command hands its dialog, which the window fills and closes with an action: a
        /// <see cref="CadBlockDefinitionRequest"/> for BLOCK, <see cref="CadInsertRequest"/> for INSERT,
        /// <see cref="CadWriteBlockRequest"/> for WBLOCK, <see cref="CadAttributeDefinitionRequest"/> for ATTDEF and
        /// <see cref="CadAttributeEditRequest"/> for EATTEDIT, <see cref="CadAttributeManagerRequest"/> for BATTMAN,
        /// <see cref="CadAttributeValuesRequest"/> for ATTDIA (the Edit Attributes dialog of INSERT),
        /// <see cref="CadPurgeRequest"/> for PURGE and <see cref="CadGroupManagerRequest"/> for CLASSICGROUP; for REDEFINE,
        /// which INSERT asks when the block chosen from another drawing has a namesake in this one, the name of the block, "Yes"
        /// in <see cref="Answer"/> redefining it; for PURGEITEM, which PURGE asks before each object it purges, the question,
        /// "Yes" or "No" in <see cref="Answer"/>, null stopping the purge; for ALERT the text of the message; null for the other requests.
        /// </summary>
        public object Payload { get; }

        /// <summary>Gets or sets whether the window did what was asked; a LAYER not handled runs its prompts on the command line.</summary>
        public bool Handled { get; set; }

        /// <summary>
        /// Gets or sets what the window's dialog answered, for a command that goes on with it: for PASTESPEC the paste chosen,
        /// PASTECLIP, PASTEBLOCK, PASTEORIG or TEXT; for REDEFINE Yes or No; for QSELECT "Select objects" where Quick Select's
        /// button of that name closed it, so that the command asks the objects and shows it again; for GETFILED the path chosen, the
        /// value <c>getfiled</c> gives; for ACADCOLORDLG the index colour chosen, 0 to 256, the value <c>acad_colordlg</c> gives; null where it was cancelled or asks nothing.
        /// </summary>
        public string Answer { get; set; }
    }

    /// <summary>
    /// The command line of one document, as AutoCAD's: a command started by its name or alias, its prompts answered by points
    /// picked on the canvas, text typed, objects selected, Enter and Esc, with the history of what was asked and answered. It
    /// knows no window: the canvas and the command line call <see cref="Feed(GeoPoint2)"/>, <see cref="Feed(string)"/>,
    /// <see cref="FeedSelection(IEnumerable{string}, bool)"/>, <see cref="Enter"/> and <see cref="Escape"/>, and a test calls them the same way.
    /// </summary>
    /// <remarks>
    /// Every edit a command makes is one undo step: the session opens a group of edits on the command's first edit and closes
    /// it when the command ends. Esc ends a command keeping what it made, as AutoCAD keeps the segments a LINE drew; MOVE,
    /// COPY and the other commands that edit at their end change nothing when Esc ends them first. A command that throws has
    /// its edits taken back.
    /// </remarks>
    public sealed partial class CadCommandSession
    {
        // "Command:" and the space after it, as the lines of the history start: English here, as the engine decides by it
        // (D1), and remembering its key, so that the screen shows it in its language.
        private static readonly string CommandWord = CadTexts.Get("cmd.common.command");

        private static readonly string CommandLead = CadTexts.Lasting(CadTexts.Join(CommandWord, " "));

        private readonly List<string> _history = new List<string>();
        private CadPlotStamp _plotStamp = new CadPlotStamp();

        // The handles gathered in the order they were taken, which the sorted set loses; MLEADERCOLLECT lays out by it.
        private readonly List<string> _pickOrder = new List<string>();
        private readonly SortedSet<string> _gathered = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<KeyValuePair<string, GeoPoint2>> _clicks = new List<KeyValuePair<string, GeoPoint2>>();

        // How each object gathered was taken, for ssnamex; none for method 0. Handed to Previous whole, then made anew.
        private Dictionary<string, CadSelectionHow> _how = NewHow();
        private readonly SortedSet<string> _whole = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>One window or crossing box drawn during "Select objects:", shared by reference across every handle it took so crossing boxes deduplicate in O(1) without coordinate equality.</summary>
        private sealed class SelectionBox
        {
            internal SelectionBox(DisplayBox box, bool crossing)
            {
                Box = box;
                Crossing = crossing;
            }

            internal DisplayBox Box { get; }
            internal bool Crossing { get; }
        }

        // The objects a window or crossing box took, each with the box and whether it crossed, and those another option took
        // whole all the same: -ATTEDIT takes only the attributes a window took. Crossing polygons and objects first selected
        // non-crossing are tracked for STRETCH.
        private readonly List<KeyValuePair<string, SelectionBox>> _windows =
            new List<KeyValuePair<string, SelectionBox>>();
        private readonly SortedSet<string> _unwindowed = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Tuple<string, IReadOnlyList<GeoPoint2>>> _crossingPolygons =
            new List<Tuple<string, IReadOnlyList<GeoPoint2>>>();
        private readonly SortedSet<string> _firstNotCrossing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        // How many picks and options of this selection have found something, filtered or locked or not: once one has, the next
        // that does says ", N total", even where the set is empty again (AutoCAD 2021, ss2: "5,0" "U" "5,5" says
        // "1 found, 1 total").
        private int _gatherPicks;

        // Set where "N found" is written: what answers a "Select objects:" so, "0 found" too, is taken and not refused.
        private bool _saidFound;
        private IEnumerator<CadPrompt> _body;
        private CadCommandContext _context;

        // The snap of the point being fed by Feed(CadSnapResult), which the point answer carries; null otherwise.
        private CadSnapResult _snapFed;

        // The prompt and the point typed at "Select objects:", written in place of the prompt alone as the point picks; null else.
        private string _typedPick;

        // A point a modifier gave is picking at "Select objects:": its line is written already, so the pick writes none of its own.
        private bool _quietPick;
        private CadCommand _gripCommand;
        private IReadOnlyList<KeyValuePair<string, int>> _hotGrips = Array.Empty<KeyValuePair<string, int>>();

        // The grip whose options Ctrl cycles through while its grip command runs (its handle, its index and the place of the option
        // now on in the enabled items of its menu); null for none, as for several hot grips or a grip with one option.
        private string _cycleHandle;
        private int _cycleGrip;
        private int _cycleAt;
        private bool _grouped;
        private List<string> _script;
        private bool _scriptIsResume;
        private List<string> _pausedScript;
        private List<string> _lastScriptLines;
        private string _lastScriptPath;
        private bool _scriptStepRefused;
        private bool _watchingStartRefusal;
        private bool _startRefused;
        private readonly HashSet<string> _undefined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _feedingTypedLine;

        /// <summary>Gets or sets the delay handler used by <c>DELAY</c> (defaults to <see cref="Thread.Sleep(int)"/>).</summary>
        internal Action<int> DelayAction { get; set; } = Thread.Sleep;

        /// <summary>Pauses for <paramref name="milliseconds"/> for the <c>DELAY</c> command.</summary>
        internal void WaitDelay(int milliseconds) => DelayAction?.Invoke(milliseconds);

        /// <summary>Gets whether an AutoLISP <c>command</c>/<c>vl-cmdf</c> call is currently feeding input.</summary>
        internal bool IsLispFeeding => _lispFeeding;

        /// <summary>Gets whether a programmatic caller (Remote/MCP/tool) is currently feeding input.</summary>
        internal bool IsProgramFeeding => _programFeeding;

        /// <summary>
        /// Gets or sets whether a command typed that changed nothing (DIST, LIST, ID, ZOOM Extents) or that Esc ended before it did
        /// still makes an undo step of no edits, as every command does in AutoCAD 2021, so that U takes it back and writes its
        /// name; true. The sessions the engine runs for its own work, and the MCP server's, keep it false: a command run for a
        /// program leaves nothing for a U to take back but what it changed. A command a Remote client types is run for a program
        /// too (<see cref="FeedForProgram"/>) and makes none.
        /// </summary>
        internal bool StepsEmptyCommands { get; set; } = true;

        // MULTIPLE: the command it repeats until Esc, and whether the run of it now going has asked anything (a command that
        // ends without one is not started again).
        private string _repeat;
        private bool _repeatAsked;

        /// <summary>
        /// Makes the command line of a document. Its system variables become the ones the document's fields read
        /// (<see cref="CadDocument.FieldVariable"/>): a second session made for the same document takes that over.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="registry">The commands it knows; those of <see cref="CadCommandRegistry.CreateDefault"/> where null.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadCommandSession(CadDocument document, CadCommandRegistry registry = null)
            : this(document, registry, attachFieldVariable: true) { }

        /// <summary>Makes a command session, optionally attaching its system-variable reader to <see cref="CadDocument.FieldVariable"/>.</summary>
        internal CadCommandSession(CadDocument document, CadCommandRegistry registry, bool attachFieldVariable)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Registry = registry ?? CadCommandRegistry.CreateDefault();
            Editor = new CadEditor(this);
            Documents = new CadDocuments(null, document);

            if (attachFieldVariable)
            {
                // Held weakly: the document outlives its sessions, and a strong hold kept every closed session alive.
                var owner = new WeakReference<CadCommandSession>(this);
                Func<string, string> fallback = null;
                Document.FieldVariable = name =>
                    owner.TryGetTarget(out CadCommandSession live)
                        ? CadCommands.VariableLookup(live)(name)
                        : (fallback ?? (fallback = CadCommands.VariableLookup(document)))(name);
                Document.ReshapeTold = line =>
                {
                    if (owner.TryGetTarget(out CadCommandSession live))
                    {
                        live.TellReshaped(line);
                    }
                };
                Document.ProgressOf = () => owner.TryGetTarget(out CadCommandSession live) ? live.Progress : null;
                Document.VariablesTeller = change =>
                {
                    if (owner.TryGetTarget(out CadCommandSession live))
                    {
                        live.TellingVariables(change);
                    }
                    else
                    {
                        change();
                    }
                };
                Document.ObjectHandlerErrorWriter = line =>
                {
                    if (owner.TryGetTarget(out CadCommandSession live))
                    {
                        live.WriteEventLine(line);
                    }
                };
            }
        }

        /// <summary>Raised when the prompt changes: a command started, a prompt answered, a command ended.</summary>
        public event EventHandler PromptChanged;

        /// <summary>
        /// Raised when a line the command line writes to the history is the refusal of an answer the user gave, typed or picked:
        /// "Invalid point.", "Requires numeric value." or the like (the lines <c>RefusalPrefixes</c> lists). It is not raised for
        /// the same words written while a preview tries an answer at each cursor move (<see cref="CadPreview"/>), while a value
        /// is set for a window (the answer of <see cref="CadEditor.SetVariable"/>) or while nothing is written (the session is
        /// quiet). The window beeps on it where Options' Beep on error in user input is on.
        /// </summary>
        public event EventHandler InputRefused;

        /// <summary>
        /// Raised when a system variable is changed through SETVAR, a typed variable name, AutoLISP <c>setvar</c>, or
        /// <see cref="CadEditor.SetVariable"/> (including app-kept variables set over Remote), carrying the variable's name, after
        /// the value is written and after <see cref="SystemVariableChanging"/>; also for a variable a command changes by itself (see
        /// <see cref="SystemVariableChanging"/>). A value the variable refuses raises nothing; a
        /// handler that throws is written to the command line and does not reach the caller.
        /// </summary>
        public event EventHandler<string> SystemVariableChanged;

        /// <summary>Gets whether any LISP reactor or <see cref="SystemVariableChanging"/> or <see cref="SystemVariableChanged"/> listener observes variable changes.</summary>
        internal bool HasSysVarObservers =>
            AddedReactors.Count > 0
            || SystemVariableChanged != null
            || SystemVariableChanging != null
            || CadCodeHost.VariableTold != null;

        /// <summary>
        /// Handles supplied by the Hatch Editor ribbon tab so <c>-HATCHEDIT</c> can apply a single-step option (Origin,
        /// Associative) to every selected hatch while command-line <c>-HATCHEDIT</c> remains strictly single-object.
        /// Consumed and cleared immediately when <c>-HATCHEDIT</c> starts.
        /// </summary>
        internal IReadOnlyList<string> BatchHatchHandles { get; set; }

        /// <summary>Raised when a command asks the window for something: PROPERTIES, LAYER, OPTIONS, QSAVE.</summary>
        public event EventHandler<CadUiRequestEventArgs> UiRequested;

        /// <summary>
        /// Raised, on the thread of the drawing, when a call of <see cref="Editor"/> has moved the view the window shows: the
        /// window shows the new view at once, and no longer fits it to the space's extents when its canvas changes size.
        /// </summary>
        internal event EventHandler ViewChanged;

        /// <summary>Tells the window that the view it shows was moved by <see cref="Editor"/>.</summary>
        internal void RaiseViewChanged() => ViewChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>
        /// Gets the editor of this session: its view, the selection by area, the system variables and the named views, as a
        /// plugin, a program driving the app through Remote, or a Python script uses them. Made once, with the session.
        /// </summary>
        public CadEditor Editor { get; }

        /// <summary>
        /// Gets the drawings open in the app, as AutoCAD's <c>DocumentManager</c> lists them: listed, opened, made, shown and
        /// closed. The window gives its sessions the drawings of the window; a session with no window lists its own drawing
        /// alone and refuses the calls that change what is open (see <see cref="CadDocuments.HasWindow"/>).
        /// </summary>
        public CadDocuments Documents { get; internal set; }

        /// <summary>Gets the commands it knows.</summary>
        public CadCommandRegistry Registry { get; }

        /// <summary>Gets or sets the view of the canvas, which ZOOM and PAN change; null where there is none, as in a test.</summary>
        public CadView View { get; set; }

        /// <summary>
        /// The view the window keeps of a space other than the one <see cref="View"/> shows, as a plot of that space's display
        /// takes it (-PLOT of another layout, or of Model, from where it is, as AutoCAD plots the last view of the space asked
        /// for). It looks the view up and makes none: it gives null for a space the window has not shown, and the plot then takes
        /// the space's extents, as it does where the window gives none (a test).
        /// </summary>
        internal Func<CadSpace, CadView> ViewOfSpace { get; set; }

        private readonly ConditionalWeakTable<CadSpace, CadView> _consoleViews =
            new ConditionalWeakTable<CadSpace, CadView>();
        private readonly Dictionary<string, CadView> _layoutConsoleViews = new Dictionary<string, CadView>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>Gets or initializes the headless console view of <paramref name="space"/> without applying any pending view.</summary>
        internal CadView ConsoleViewOf(CadSpace space)
        {
            if (!_consoleViews.TryGetValue(space, out CadView view))
            {
                string layoutHandle = !space.IsModel ? space.Layout?.Handle : null;

                if (string.IsNullOrEmpty(layoutHandle) || !_layoutConsoleViews.TryGetValue(layoutHandle, out view))
                {
                    view = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
                    CadZoom.FitInitialView(Document, space, view, headless: true);

                    if (!string.IsNullOrEmpty(layoutHandle))
                    {
                        _layoutConsoleViews[layoutHandle] = view;
                    }
                }

                _consoleViews.Add(space, view);
            }

            return view;
        }

        /// <summary>
        /// The view ZOOM, PAN, -VIEW and headless <c>(osnap)</c> work on: <see cref="View"/> where the window gave one, else
        /// one 942 by 534 pixel view per space of this session's own initialized through <see cref="CadZoom.FitInitialView"/>
        /// (model space from the saved <c>*Active</c> VPORT or 10 units high about the origin; each layout from its saved
        /// paper-space viewport 1 or its <see cref="CadSpace.PaperBounds"/>; Block Editor spaces from their extents) with any
        /// cross-space <see cref="CadSpace.PendingView"/> applied via <see cref="CadZoom.ApplyPendingView"/>. <see cref="View"/>
        /// stays null, and what a drawing with no view does by that (a size in pixels it has none of) is as it was.
        /// </summary>
        internal CadView CommandView
        {
            get
            {
                if (View != null)
                {
                    return View;
                }

                CadSpace space = Document.CurrentSpace ?? Document.ModelSpace;
                CadView view = ConsoleViewOf(space);
                CadZoom.ApplyPendingView(Document, space, view);
                return view;
            }
        }

        /// <summary>
        /// The view the corners of a selection window are listed by (<see cref="CadSelectionHow.Box"/>): the canvas's; with no
        /// canvas the console's of the space, but for a layout only where one is made already, since making it sets the page of
        /// a layout up in the drawing; null where there is none, and the corners are then those given.
        /// </summary>
        internal CadView CornerView
        {
            get
            {
                if (View != null)
                {
                    return WorkView;
                }

                CadSpace space = Document.CurrentSpace ?? Document.ModelSpace;

                if (space.IsModel)
                {
                    return CommandView;
                }

                return _consoleViews.TryGetValue(space, out CadView made) ? made : null;
            }
        }

        /// <summary>The view of the canvas in the units of the space worked in: through the viewport worked in, in model units; else <see cref="View"/>.</summary>
        internal CadView WorkView =>
            View != null && Document.ActiveViewport is DxfViewport viewport
                ? CadViewports.ModelView(View, viewport)
                : View;

        /// <summary>
        /// Gets or sets how near a picked point must come to an object to pick it, in drawing units: the pick box in pixels
        /// divided by the view's pixels per unit. 3 until set.
        /// </summary>
        public double PickAperture { get; set; } = 3.0;

        /// <summary>
        /// Gets or sets the drawing units to one pixel of the view the canvas shows, which the grips of an xline and a ray stand
        /// off their base point by (see <see cref="CadGrips.OfAt"/>); nought, where no view is known.
        /// </summary>
        internal double GripUnitsPerPixel { get; set; }

        internal int GripSize { get; set; } = 5;

        /// <summary>Gets or sets the tolerance of the commands' checks, as whether two points given are one; <see cref="GeometryHelper.Tolerance.Default"/> until set.</summary>
        public Tolerance Tolerance { get; set; } = Tolerance.Default;

        /// <summary>
        /// Gets or sets the clipboard COPYCLIP, CUTCLIP and COPYBASE put objects on and the PASTE commands take them from: one in
        /// memory of this session's own until set; the window sets the Windows clipboard, so that objects go between its drawings
        /// and other copies of the app.
        /// </summary>
        public ICadClipboard Clipboard { get; set; } = new CadMemoryClipboard();

        /// <summary>
        /// Gets or sets the custom dictionary file SPELL starts with, AutoCAD's <c>sample.cus</c> form of words one to a line:
        /// read where it exists, and the file Add to Dictionary appends to, made where it is not there; null, until set, for
        /// none, SPELL then asking for one as before. The window sets the file in its settings folder.
        /// </summary>
        public string SpellDictionaryPath { get; set; }

        /// <summary>
        /// Gets or sets the progress meter a command shows long work on (<see cref="CadCommandContext.Progress"/>): one of this
        /// session's own, shown nowhere, until set; the window sets the one of its status bar.
        /// </summary>
        public CadProgress Progress { get; set; } = new CadProgress();

        /// <summary>
        /// Gets or sets the settings OVERKILL and -OVERKILL keep from one run to the next, as AutoCAD keeps them: the
        /// tolerance, the properties ignored, and what is done with polylines and with overlaps. The defaults until changed.
        /// </summary>
        public CadOverkillSettings Overkill { get; set; } = new CadOverkillSettings();

        /// <summary>
        /// Gets or sets the properties MATCHPROP copies, synchronised with AutoCAD's MATCHMODE system variable (default
        /// 262143): every one until changed, as in AutoCAD. With Layer alone left checked, MATCHPROP moves the objects to the
        /// source's layer and keeps their colour.
        /// </summary>
        public CadMatchProperties MatchProperties
        {
            get => CadPropertyMatcher.FromMode(CadCommands.MatchMode(this));
            // Keep the MATCHMODE bits the flags do not model (Material, Shadow display, Center object).
            set =>
                Remembered[CadCommands.MatchModeKey] =
                    (CadCommands.MatchMode(this) & ~CadPropertyMatcher.ToMode(CadMatchProperties.All))
                    | CadPropertyMatcher.ToMode(value);
        }

        /// <summary>
        /// Gets what the Block Attribute Manager of BATTMAN keeps from one run to the next, as its Settings dialog sets it:
        /// the columns of its grid, tags given twice drawn in red, and whether Apply brings the INSERTs in line at once.
        /// </summary>
        public CadAttributeManagerSettings AttributeManager { get; } = new CadAttributeManagerSettings();

        /// <summary>Gets or sets where the cursor is, in drawing units, so that a number typed at a point prompt is a distance along the rubber band, as AutoCAD's direct distance entry.</summary>
        public GeoPoint2? Cursor { get; set; }

        // What a tool that follows the cursor made of its last move or of the last point taken; null where none does.
        internal CadPointSeen PointSeen { get; private set; }

        // Where the cursor last was, and the object it was on: what Rollover tells of once.
        private GeoPoint2? _watched;
        private string _rolledOnto;

        // The cursor left the drawing: what a tool drew and said at its last move goes with it. False where nothing stood.
        internal bool LeaveWatched()
        {
            bool stood = PointSeen != null;
            PointSeen = null;
            _watched = null;
            return stood;
        }

        // The cursor moved over the drawing: the point it stands for, as a tool's PointFilter makes it.
        internal GeoPoint2 WatchCursor(CadPointAt at, string under)
        {
            if (CadPointWatch.Current is not { } watch)
            {
                PointSeen = null;
                return at.Computed;
            }

            _watched = at.Raw;

            if (!string.Equals(under, _rolledOnto, StringComparison.OrdinalIgnoreCase))
            {
                _rolledOnto = under;

                if (under != null)
                {
                    watch.Rolled(this, under);
                }
            }

            PointSeen = watch.See(this, at);
            return PointSeen?.Point ?? at.Computed;
        }

        // A point is about to be taken: false where a tool asks for another.
        private bool WatchTaken(ref GeoPoint2 point, bool typed)
        {
            if (CadPointWatch.Current is not { } watch)
            {
                return true;
            }

            CadPointSeen seen = watch.See(
                this,
                new CadPointAt
                {
                    Raw = typed ? point : _watched ?? point,
                    Computed = point,
                    Snap = _snapFed?.Kind ?? CadSnapKind.None,
                    Aperture = SnapAperture,
                    Taken = true,
                    Typed = typed,
                }
            );
            PointSeen = seen;

            if (seen == null)
            {
                return true;
            }

            point = seen.Point;
            return !seen.Retry;
        }

        /// <summary>Gets the command running, or null.</summary>
        public CadCommand Current { get; private set; }

        /// <summary>Gets whether a command is running.</summary>
        public bool IsRunning => Current != null;

        /// <summary>Gets the prompt waiting for an answer, or null when no command runs.</summary>
        public CadPrompt Prompt { get; private set; }

        /// <summary>Gets the text the command line shows: the prompt's, or empty when no command runs; <c>(_&gt;</c> while a line of AutoLISP waits for its closing parenthesis.</summary>
        public string PromptText => _lispPrompt ?? Prompt?.Text ?? string.Empty;

        /// <summary>Gets the lines of the history, the oldest first: each command, each prompt with its answer, each message.</summary>
        public IReadOnlyList<string> History => _history;

        /// <summary>Gets the objects a "Select objects:" prompt has gathered so far, in ordinal order, so the canvas can highlight them.</summary>
        public IReadOnlyCollection<string> Gathering => _gathered;

        /// <summary>Gets the name of the command run last, which Enter with no command running runs again.</summary>
        public string LastCommandName { get; private set; }

        /// <summary>Gets how the command run last ended; null before any.</summary>
        public CadCommandOutcome? LastOutcome { get; private set; }

        /// <summary>Gets the last point given to a prompt, which a typed @dx,dy is measured from (AutoCAD's LASTPOINT).</summary>
        public GeoPoint2 LastPoint
        {
            get => _lastPoint2d;
            internal set
            {
                _lastPoint2d = value;
                _beforeDeferred = null;

                if (Prompt?.SnapsFromLastPoint == true)
                {
                    Prompt.SnapFromLastPoint(value);
                }
            }
        }

        private GeoPoint2 _lastPoint2d = GeoPoint2.Origin;

        // The last point as it stood before points TAN or PER deferred took its place.
        private GeoPoint2? _beforeDeferred;

        /// <summary>
        /// The point TAN and PER on an ellipse or a spline are measured from where the others defer, and a typed @dx,dy counts
        /// from: the last point given, a deferred one not counted, as AutoCAD 2021 leaves LASTPOINT where it was for it.
        /// </summary>
        internal GeoPoint2 CurveFrom => _beforeDeferred ?? LastPoint;

        /// <summary>The world Z coordinate of <see cref="LastPoint"/>, kept alongside it for 3D typed points, ID and LASTPOINT.</summary>
        internal double LastPointZ { get; set; }

        /// <summary>Gets <see cref="LastPoint"/> in 3D world coordinates.</summary>
        internal GeoPoint3 LastPoint3 => new GeoPoint3(LastPoint.X, LastPoint.Y, LastPointZ);

        /// <summary>Sets <see cref="LastPoint"/> and <see cref="LastPointZ"/> together.</summary>
        internal void SetLastPoint(GeoPoint3 point)
        {
            LastPoint = new GeoPoint2(point.X, point.Y);
            LastPointZ = point.Z;
        }

        /// <summary>
        /// Gets the direction an angle override typed at the prompt holds the next point to, in radians counter-clockwise from
        /// the world's X axis; null where none was typed. &lt;30 typed at a prompt for a point that has a base point, as LINE's
        /// next point, is AutoCAD's angle override: "Angle Override: 30" is written, the prompt is asked again, and a distance
        /// typed then runs along the line at 30 degrees, counted as the angle of @100&lt;30 is, from ANGBASE and clockwise with
        /// ANGDIR 1; &lt;&lt;30 counts it from east, counter-clockwise. A point typed is taken as typed. The window holds the
        /// cursor on it through <see cref="ObjectSnap.AngleOverride"/>. It ends with the prompt's answer.
        /// </summary>
        public double? AngleOverride { get; private set; }

        /// <summary>
        /// Gets the user coordinate system the prompts work in, the document's <see cref="CadUcsManager.Working"/>: a point typed
        /// as <c>x,y</c>, <c>@dx,dy</c> or <c>@distance&lt;angle</c> is in it, one typed after a <c>*</c> in the world's, and an
        /// angle given is measured from its X axis. Points given to the commands are world points all the same: in a system
        /// turned a quarter turn, <c>@100&lt;0</c> from (0, 0) is the world point (0, 100).
        /// </summary>
        public CadUcs Ucs => Document.Ucs.Working;

        /// <summary>Starts a command by its name or alias, ending any command running first as Esc would, as often as it takes (a form waiting at its prompt, then the command it interrupted).</summary>
        /// <param name="typed">The name or alias: MOVE, M.</param>
        /// <returns>False, with "Unknown command" in the history, where the registry knows no such command; false, with "Not
        /// allowed in the Block Editor.", for a command that leaves the block while the Block Editor is open (BEDIT, XREF,
        /// LAYOUT, PLOT and the others).</returns>
        public bool Start(string typed)
        {
            ThrowIfInEventHandler(nameof(Start));
            return Start(typed, null);
        }

        /// <summary>Starts a command, wrapped in the overrides of a tool of a palette where one is given.</summary>
        private bool Start(string typed, CadTool tool)
        {
            if (_lispText != null)
            {
                CancelLisp();
            }

            if (!EndCommands(CadEndReason.NextCommand))
            {
                RunAfterCode(() => Start(typed, tool));
                return true;
            }

            string raw = (typed ?? string.Empty).Trim();
            Write(CadTexts.Join(CommandLead, raw));

            bool apostrophe = raw.Length > 1 && raw[0] == '\'';
            _apostropheTyped = apostrophe;
            string afterQuote = apostrophe ? raw.Substring(1) : raw;

            // The _ (global/English) and . (built-in bypass of UNDEFINE) in front of a name: _REGEN, .U and _.-BLOCK
            // are REGEN, U and -BLOCK, and an unknown one is refused without them.
            string name = StripPrefixes(afterQuote, out bool forceBuiltIn);

            CadCommand command = ResolveCommand(
                name,
                forceBuiltIn,
                apostrophe,
                out bool runLispCommand,
                out bool cannotBeTransparent
            );

            if (cannotBeTransparent)
            {
                Write(CannotInvokeTransparently);
                Changed();
                return false;
            }

            // A c: command is the evaluation of its function, not a command with prompts: it runs here and asks as it goes.
            if (runLispCommand)
            {
                StartLispCommand(name);
                return true;
            }

            if (command == null)
            {
                // An unknown command closes the group a form left open: AutoCAD 2021's UNDO 3 passes it.
                Document.GroupLeftOpen = null;

                // AutoCAD 2021 names the command in capitals, as typed in any case: Unknown command "WORLD" (q3, runs/tca).
                RaiseUnknownCommand(name.ToUpperInvariant());
                Write(CadTexts.Format("cmd.common.unknown-command", UnknownName(name).ToUpperInvariant()));
                Changed();

                // What vlr-unknownCommand sent is typed now that the line is done.
                TypeSentIfIdle();
                return false;
            }

            if (!string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                Write(command.Name);
            }

            // The Block Editor refuses what leaves the block or works on another space, as AutoCAD's.
            if (Document.BlockEditor != null && CadCommands.LeavesBlockEditor(command.Name))
            {
                Write(CadBlockEditor.NotAllowedSaid);
                Changed();
                return false;
            }

            // The edit of a reference in place refuses what opens another or saves the drawing with it open.
            if (Document.RefEdit != null && CadCommands.LeavesRefEdit(command.Name))
            {
                Write(Document.RefEdit.NotAllowedFor(command.Name));
                Changed();
                return false;
            }

            // A dry run refuses every command that saves, exports, or plots the drawing to a file.
            if (CadCommands.RefusedInDryRun(command.Name) && Document.RefuseIfDryRun(out string dryRun))
            {
                Write(dryRun);
                Changed();
                return false;
            }

            // A host that runs a plan refuses some commands by name as they start, on whatever line of its text they stand.
            string refusedAtStart = RefuseCommandStart?.Invoke(command.Name);

            if (refusedAtStart != null)
            {
                LastStartRefusal = refusedAtStart;
                Write(refusedAtStart);
                Changed();
                return false;
            }

            string previousLast = LastCommandName;
            string candidateLast = forceBuiltIn ? "." + command.Name : command.Name;
            LastCommandName = candidateLast;

            bool wasWatchingStart = _watchingStartRefusal;
            bool wasStartRefused = _startRefused;
            _watchingStartRefusal = true;
            _startRefused = false;

            try
            {
                Run(tool == null ? command : CadToolRun.Wrap(command, tool), PreSelectedFor(command), named: true);

                if (command.NoHistory)
                {
                    LastCommandName = previousLast;
                }
            }
            finally
            {
                bool startRefused = _startRefused;
                _watchingStartRefusal = wasWatchingStart;
                _startRefused = wasStartRefused;

                // Commands refused on startup (such as MSPACE/PSPACE/VPSCALE/MVIEW/VPCLIP in the Model tab) must not
                // overwrite the last command repeated by Enter, matching AutoCAD 2021.
                if (
                    startRefused
                    && Current == null
                    && string.Equals(LastCommandName, candidateLast, StringComparison.Ordinal)
                )
                {
                    LastCommandName = previousLast;
                }
            }

            return true;
        }

        // The lines about reshaped blocks the running command, or the routine or typed form going on, has written: each once
        // for it.
        private readonly HashSet<string> _reshapeTold = new HashSet<string>(StringComparer.Ordinal);

        private void TellReshaped(string line)
        {
            // A form typed runs no command: what it wrote is forgotten where it ends (CloseLispStep).
            if (!IsRunning && !(_lisp?.IsEvaluating ?? false))
            {
                _reshapeTold.Clear();
            }

            if (_reshapeTold.Add(line))
            {
                Write(line);
            }
        }

        /// <summary>
        /// Strips leading <c>_</c> (global/English) and <c>.</c> (built-in bypass of UNDEFINE) prefixes from a command name,
        /// reporting whether a <c>.</c> prefix was present: <c>_.LINE</c> returns <c>LINE</c> with <paramref name="forceBuiltIn"/> true.
        /// </summary>
        internal static string StripPrefixes(string name, out bool forceBuiltIn)
        {
            forceBuiltIn = false;

            while (name.Length > 1 && (name[0] == '_' || name[0] == '.'))
            {
                if (name[0] == '.')
                {
                    forceBuiltIn = true;
                }

                name = name.Substring(1);
            }

            return name;
        }

        /// <summary>A command name without the <c>_</c> (the international prefix) and <c>.</c> (the one that bypasses UNDEFINE) in front of it: <c>_.LINE</c> is <c>LINE</c>.</summary>
        private static string WithoutPrefixes(string name) => StripPrefixes(name, out _);

        // The commands that start undefined (CommandFlags.Undefined) and that REDEFINE has given back.
        private readonly HashSet<string> _redefined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Marks a built-in command or system variable name undefined in this session (bypassed only with a leading dot).</summary>
        internal void Undefine(string name)
        {
            _redefined.Remove(name);
            _undefined.Add(name);
        }

        /// <summary>Restores a previously undefined built-in command or system variable name in this session.</summary>
        internal void Redefine(string name)
        {
            _undefined.Remove(name);
            _redefined.Add(name);
        }

        // Whether UNDEFINE, or the command itself, keeps its name from running it.
        private bool Hides(CadCommand command) =>
            IsUndefined(command.Name) || (command.StartsUndefined && !_redefined.Contains(command.Name));

        // The command a name stands for, aliases aside: a command of the name, else a tool's GROUP.NAME. Where UNDEFINE has
        // taken the app's command, a tool's of the name runs, as in AutoCAD 2021.
        private CadCommand CommandNamed(string name, bool forceBuiltIn)
        {
            CadCommand command = Demanded(Registry.FindByName(name));

            if (command == null)
            {
                CadCommand grouped = Registry.FindGrouped(name);

                // UNDEFINE of the app's command of the name leaves GROUP.NAME.
                bool appHasName = grouped != null && Registry.FindByName(grouped.Name)?.IsTool == false;
                return grouped != null && !forceBuiltIn && !appHasName && Hides(grouped) ? null : grouped;
            }

            if (forceBuiltIn || !Hides(command))
            {
                return command;
            }

            CadCommand tool = command.IsTool ? null : Registry.FindTool(command.Name);
            return tool == null || tool.StartsUndefined ? null : tool;
        }

        // A bundle's command loads its .dll at its first start, as AutoCAD's LoadOnCommandInvocation; null where that was
        // refused, the reason written, so that nothing runs and it is not the command Enter repeats.
        private CadCommand Demanded(CadCommand command)
        {
            if (command?.Demand == null)
            {
                return command;
            }

            command.Demand(this);
            CadCommand real = Registry.FindByName(command.Name);
            return real?.Demand == null ? real : null;
        }

        // What "Unknown command" names: after GROUP. the name alone, where tools have groups.
        private string UnknownName(string typed) =>
            Registry.HasGroups ? typed.Substring(typed.LastIndexOf('.') + 1) : typed;

        /// <summary>Gets whether the named built-in command or system variable is currently undefined in this session.</summary>
        internal bool IsUndefined(string name) => !string.IsNullOrEmpty(name) && _undefined.Contains(name);

        /// <summary>
        /// Resolves a prefix-stripped command name against built-in commands, AutoLISP <c>c:</c> commands, aliases and system
        /// variables, respecting <c>UNDEFINE</c> unless <paramref name="forceBuiltIn"/> is set (leading <c>.</c>) and transparent
        /// restrictions when invoked with a leading apostrophe at the idle <c>Command:</c> prompt.
        /// </summary>
        private CadCommand ResolveCommand(
            string name,
            bool forceBuiltIn,
            bool apostrophe,
            out bool runLispCommand,
            out bool cannotBeTransparent
        )
        {
            runLispCommand = false;
            cannotBeTransparent = false;

            CadCommand command = CommandNamed(name, forceBuiltIn);

            if (apostrophe)
            {
                if (command != null)
                {
                    if (command.IsTool ? command.IsTransparent : IsTransparentName(Registry, name))
                    {
                        return command;
                    }

                    if (!forceBuiltIn && IsLispCommand(name))
                    {
                        runLispCommand = true;
                        return null;
                    }

                    cannotBeTransparent = true;
                    return null;
                }

                if (IsLispCommand(name))
                {
                    runLispCommand = true;
                    return null;
                }

                CadCommand byAlias = Registry.Find(name);

                if (byAlias != null && (forceBuiltIn || !Hides(byAlias)) && IsTransparentName(Registry, name))
                {
                    return byAlias;
                }

                CadSystemVariable transparentVariable = Registry.FindVariable(name);

                if (transparentVariable != null && (forceBuiltIn || !IsUndefined(transparentVariable.Name)))
                {
                    return new CadCommand(transparentVariable.Name, c =>
                        CadCommands.TypedVariable(c, transparentVariable)
                    );
                }

                return null;
            }

            if (command == null && IsLispCommand(name))
            {
                runLispCommand = true;
                return null;
            }

            if (command == null && Registry.FindByName(name) == null)
            {
                CadCommand byAlias = Demanded(Registry.Find(name));

                if (byAlias != null && (forceBuiltIn || !Hides(byAlias)))
                {
                    command = byAlias;
                }
            }

            // A system variable's name typed alone asks its new value, as SETVAR does, where no command has the name.
            if (command == null && Registry.FindVariable(name) is CadSystemVariable variable)
            {
                if (forceBuiltIn || !IsUndefined(variable.Name))
                {
                    command = new CadCommand(variable.Name, c => CadCommands.TypedVariable(c, variable));
                }
            }

            return command;
        }

        /// <summary>
        /// Checks whether <paramref name="typed"/> resolves to a runnable command, alias, variable or LISP <c>c:</c> command
        /// (respecting <c>UNDEFINE</c> and <c>_</c>/<c>.</c> prefixes), formatting AutoCAD's upper-cased prefix-free
        /// <c>Unknown command</c> line in <paramref name="unknownMessage"/> when it does not.
        /// </summary>
        internal bool IsKnownCommand(string typed, out string unknownMessage)
        {
            string trimmed = (typed ?? string.Empty).Trim();
            string name = StripPrefixes(trimmed, out bool forceBuiltIn);
            CadCommand command = ResolveCommand(name, forceBuiltIn, false, out bool runLispCommand, out _);

            if (command != null || runLispCommand)
            {
                unknownMessage = null;
                return true;
            }

            unknownMessage = CadTexts.Format("cmd.common.unknown-command", UnknownName(name).ToUpperInvariant());
            return false;
        }

        // Two parts of a line of counts, "2 found, 5 total", each said in the screen's language.
        private static string AndSay(string said, string more) => CadTexts.Join(said, ", ", more);

        private static string Total(int count) => CadTexts.Format("cmd.common.total", count);

        private static bool IsStartRefusal(string line) =>
            !string.IsNullOrEmpty(line)
            && line.StartsWith("** ", StringComparison.Ordinal)
            && (
                line.IndexOf("not allowed", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("only valid", StringComparison.OrdinalIgnoreCase) >= 0
            );

        /// <summary>Whether a command started now takes no selection made before it: set by <see cref="WithoutPreSelection{T}"/>.</summary>
        private bool _ignoreSelection;

        /// <summary>Whether the command running was started with no selection implied, and so leaves the selection made before it as the user left it.</summary>
        private bool _keepsSelection;

        /// <summary>
        /// Gets or sets <see cref="_keepsSelection"/> for a tool's command, which reads the selection by itself; cleared where the
        /// tool selects objects of its own.
        /// </summary>
        internal bool KeepsSelection
        {
            get => _keepsSelection;
            set => _keepsSelection = value;
        }

        /// <summary>
        /// Runs what starts a command, which asks "Select objects:" as with PICKFIRST 0 whatever is selected: a program that types
        /// a command and answers its prompts (the Remote channel's <c>ignoreSelection</c>) does not want the user's selection taken
        /// as its objects. The selection and its grips stay as they are.
        /// </summary>
        /// <typeparam name="T">What the start returns.</typeparam>
        /// <param name="start">What starts the command.</param>
        /// <returns>What it returned.</returns>
        internal T WithoutPreSelection<T>(Func<T> start)
        {
            bool was = _ignoreSelection;
            _ignoreSelection = true;

            try
            {
                return start();
            }
            finally
            {
                _ignoreSelection = was;
            }
        }

        /// <summary>The objects selected before a command that works on a selection, which it takes instead of asking "Select objects:".</summary>
        private List<string> PreSelectedFor(CadCommand command)
        {
            var preSelected = new List<string>();

            // With PICKFIRST 0 a command asks for its objects whatever was selected before it, as AutoCAD's.
            if (command.UsesSelection && Document.PickFirst != 0 && !_ignoreSelection)
            {
                foreach (
                    string handle in new SortedSet<string>(Document.Selection.Handles, StringComparer.OrdinalIgnoreCase)
                )
                {
                    if (Document.FindEntity(handle) != null || Document.BlockEditor?.ElementOf(handle) != null)
                    {
                        preSelected.Add(handle);
                    }
                }
            }

            return preSelected;
        }

        /// <summary>
        /// Starts a command of the host's own that is in no registry and is not typed, as the remote channel's picks are: it
        /// asks its prompts on this command line and ends like any command, and is not the command Enter runs again.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>False, starting nothing, where a command is running already.</returns>
        internal bool Begin(CadCommand command)
        {
            if (IsRunning)
            {
                return false;
            }

            Run(command, PreSelectedFor(command));
            return true;
        }

        /// <summary>
        /// Starts a command that is not in the registry, as a host does for the question of a script: its prompts, Esc, the
        /// rubber band and the object snaps are those of any command. Leaves <see cref="LastCommandName"/> as it was, so Enter
        /// repeats the last command the user ran. Refused while a command runs.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>False where a command was running and nothing was started.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the command is null.</exception>
        public bool Start(CadCommand command)
        {
            ThrowIfInEventHandler(nameof(Start));

            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (IsRunning)
            {
                return false;
            }

            Run(command, Array.Empty<string>());
            return true;
        }

        /// <summary>
        /// Starts a grip edit, as a click on a grip starts AutoCAD's with no command running: the grips given are hot, the first
        /// the one clicked, and the command line asks "** STRETCH **" and "Specify stretch point or [Base point/Copy/Undo/eXit]:".
        /// Enter or Space goes on to MOVE, ROTATE, SCALE and MIRROR and back to STRETCH; STRETCH, MOVE, ROTATE, SCALE and MIRROR,
        /// or ST, MO, RO, SC and MI, typed go to that mode. STRETCH moves the hot grips together by the way from the base point,
        /// the first hot grip until Base point gives another; the other modes move, turn, scale or mirror the objects selected.
        /// Copy leaves the originals and asks again until eXit, Enter or Esc, as does a first point picked with Ctrl held
        /// (<see cref="Feed(GeoPoint2, bool, bool)"/>). The whole grip edit is one undo step; the command run last stays the one
        /// Enter runs again. With one hot grip that has a menu of two items or more, <see cref="CycleGripOption"/> goes on to its
        /// next option.
        /// </summary>
        /// <param name="hotGrips">The hot grips, each the handle of an entity and the index of its grip as <see cref="CadGrips.Of"/> gives it.</param>
        /// <returns>False, starting nothing, where a command is running or no grip given is one of an entity of the drawing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the grips are null.</exception>
        public bool StartGripEdit(IEnumerable<KeyValuePair<string, int>> hotGrips)
        {
            ThrowIfInEventHandler(nameof(StartGripEdit));

            if (hotGrips == null)
            {
                throw new ArgumentNullException(nameof(hotGrips));
            }

            if (IsRunning)
            {
                return false;
            }

            var hot = new List<KeyValuePair<string, int>>();

            foreach (KeyValuePair<string, int> grip in hotGrips)
            {
                DxfEntity entity = Document.FindEntity(grip.Key);

                if (entity == null || grip.Value < 0 || hot.Contains(grip))
                {
                    continue;
                }

                CadGrip found = CadGrips.FindShown(Document, entity, grip.Value, GripUnitsPerPixel, GripSize);

                if (found != null && found.Kind != CadGripKind.SplineMethod)
                {
                    hot.Add(grip);
                }
            }

            if (hot.Count == 0)
            {
                return false;
            }

            // One hot grip with a menu of two or more items can be cycled with Ctrl, from its Stretch, the first item.
            _gripCommand = new CadCommand("GRIP", c => CadCommands.GripEdit(c, hot));
            _hotGrips = hot;
            _cycleHandle = null;

            // A tool's items are chosen from the menu alone: Ctrl cycles the app's.
            if (hot.Count == 1 && EnabledGripItems(hot[0].Key, hot[0].Value).Count(item => item.Item == null) >= 2)
            {
                _cycleHandle = hot[0].Key;
                _cycleGrip = hot[0].Value;
                _cycleAt = 0;
            }

            Run(_gripCommand, Array.Empty<string>());
            return true;
        }

        /// <summary>
        /// Starts an item of a multi-functional grip's hover menu (<see cref="CadGripMenus.Of"/>), as a choice in AutoCAD 2021's
        /// menu starts it. Stretch and Stretch Vertex are the grip edit of <see cref="StartGripEdit"/>, asking "** STRETCH **"
        /// as AutoCAD's table of the polyline's grip modes does. Add Vertex asks "** ADD VERTEX **" and "Specify new vertex
        /// point or [Base point/Copy/Undo/eXit]:", the polyline drawn with the vertex at the cursor, and puts the vertex after
        /// the grip's vertex (with Copy on it asks again, each vertex after the last, until eXit or Enter; Undo takes the last
        /// one back). Convert to Arc asks "** CONVERT TO ARC **" and "Specify midpoint of arc segment:" and makes the segment the arc
        /// through the point; Convert to Line makes the arc
        /// segment straight at once, asking nothing. Remove Vertex takes the vertex out at once, asking nothing (a spline's fit point or control vertex likewise).
        /// A line's or an arc's end offers Lengthen ("** LENGTHEN **",
        /// "Specify end point:"), the middle of an arc Radius ("** RADIUS **", "Specify radius:"), a hatch Hatch Scale, Hatch Angle
        /// and Origin Point, a spline's point its own Add Vertex ("** ADD FIT POINT **" or "** ADD CONTROL VERTEX **"). Lengthen
        /// and Radius also have Copy and Undo. A linear dimension's grips offer Continue Dimension and Baseline Dimension (the
        /// row DIMCONTINUE or DIMBASELINE makes), its arrowheads Flip Arrow ("** FLIP ARROW**", "Pick to flip arrowhead:"), the
        /// grip of its words Move Text Only, Move with Leader, Move with Dim Line, Above Dim Line, Center Vertically and Reset
        /// Text Position. Every item is one undo step, and Esc at a prompt changes nothing.
        /// </summary>
        /// <param name="handle">The handle of the polyline, line, arc, spline or hatch.</param>
        /// <param name="gripIndex">The index of its grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <param name="action">The item.</param>
        /// <returns>False, starting nothing, where a command is running or the grip's menu has no such item or has it grey.</returns>
        public bool StartGripAction(string handle, int gripIndex, CadGripAction action)
        {
            ThrowIfInEventHandler(nameof(StartGripAction));

            if (IsRunning)
            {
                return false;
            }

            List<CadGripMenuItem> items = EnabledGripItems(handle, gripIndex);
            int at = items.FindIndex(item => item.Item == null && item.Action == action);
            return at >= 0 && StartGripOption(handle, gripIndex, action, at, false);
        }

        // What a tool adds to the right-click menu while the grips it gave are hot, as AutoCAD 2021's GripData.OnRightClick.
        internal IReadOnlyList<CadToolGripItem> HotGripItems()
        {
            var hot = new List<CadToolGrip>();

            if (CadObjectOverrules.Current != null)
            {
                foreach (KeyValuePair<string, int> grip in HotGrips)
                {
                    if (
                        Document.FindEntity(grip.Key) is DxfEntity entity
                        && CadGrips.FindByIndex(CadGrips.ShownAt(Document, entity, GripUnitsPerPixel), grip.Value)?.Tool
                            is { } tool
                    )
                    {
                        hot.Add(tool);
                    }
                }
            }

            return hot.Count == 0 ? Array.Empty<CadToolGripItem>() : hot[0].RightClick(Document, hot);
        }

        // A choice in the menu the window shows: a tool's item is told from the others by its place.
        internal bool ChooseGripItem(string handle, int gripIndex, CadGripMenuItem chosen)
        {
            if (chosen.Item == null)
            {
                return StartGripAction(handle, gripIndex, chosen.Action);
            }

            if (IsRunning)
            {
                return false;
            }

            chosen.Item.Choose?.Invoke();
            return !chosen.Item.Stretches || StartGripEdit(new[] { new KeyValuePair<string, int>(handle, gripIndex) });
        }

        /// <summary>Gets whether the command running is a grip edit (<see cref="StartGripEdit"/>), whose hot grips the canvas keeps showing.</summary>
        public bool IsGripEditing => Current != null && ReferenceEquals(Current, _gripCommand);

        /// <summary>Gets the hot grips of the running grip edit (empty while no grip edit runs).</summary>
        internal IReadOnlyList<KeyValuePair<string, int>> HotGrips =>
            IsGripEditing ? _hotGrips : Array.Empty<KeyValuePair<string, int>>();

        /// <summary>
        /// Ctrl cycling of a multi-functional grip, as AutoCAD 2021's help describes it: with the grip hot and the first point not
        /// yet given, each press goes to the next option of the grip's menu (<see cref="CadGripMenus.Of"/>, the grey items
        /// left out) and back to the first after the last. The vertex of a polyline goes from Stretch ("** STRETCH **") to Add
        /// Vertex ("** ADD VERTEX **"), Remove Vertex ("** REMOVE VERTEX **", "Pick to remove vertex:") and Stretch again; the
        /// middle of a straight segment from Stretch to Add Vertex, Convert to Arc and Stretch (Convert to Line, "Pick to
        /// convert to line segment:", for an arc segment). The option left is dropped as Esc would drop it, writing nothing,
        /// and the grip stays hot. Nothing cycles once the grip edit has changed the drawing (Add Vertex with Copy on, a vertex
        /// made), with several hot grips, or for a grip whose menu has fewer than two items; the host decides whether Ctrl is
        /// heard (the canvas by GRIPMULTIFUNCTIONAL's bit 1).
        /// </summary>
        /// <returns>False where nothing cycled.</returns>
        public bool CycleGripOption()
        {
            ThrowIfInEventHandler(nameof(CycleGripOption));

            if (!IsGripEditing || _cycleHandle == null || _grouped || Prompt == null || Prompt.IsWaiting)
            {
                return false;
            }

            string handle = _cycleHandle;
            int grip = _cycleGrip;
            List<CadGripMenuItem> items = EnabledGripItems(handle, grip);

            if (items.Count < 2)
            {
                return false;
            }

            int next = (_cycleAt + 1) % items.Count;
            Finish(CadCommandOutcome.Cancelled);
            return StartGripOption(handle, grip, items[next].Action, next, true);
        }

        /// <summary>The items of a grip's menu that can be chosen, in the order of the menu.</summary>
        private List<CadGripMenuItem> EnabledGripItems(string handle, int gripIndex)
        {
            var items = new List<CadGripMenuItem>();

            foreach (CadGripMenuItem item in CadGripMenus.Of(Document, handle, gripIndex))
            {
                if (item.Enabled)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        /// <summary>Runs an item of a grip's menu as the grip command, and keeps the grip for Ctrl to cycle from the item's place.</summary>
        private bool StartGripOption(string handle, int gripIndex, CadGripAction action, int at, bool cycled)
        {
            _gripCommand = new CadCommand("GRIP", c => CadCommands.GripAction(c, handle, gripIndex, action, cycled));
            _hotGrips = new[] { new KeyValuePair<string, int>(handle, gripIndex) };
            _cycleHandle = handle;
            _cycleGrip = gripIndex;
            _cycleAt = at;
            Run(_gripCommand, Array.Empty<string>());
            return true;
        }

        /// <summary>
        /// Goes on with the body of the command running, as if its prompt had been answered with nothing and no word written:
        /// how a host that holds a command for work of its own (a run of a tool) ends the command's wait at its waiting prompt
        /// (<see cref="CadPrompt.ForWaiting"/>) to give it the next step, or ends it. Does nothing where the command is not the
        /// one running, or another command runs inside it.
        /// </summary>
        /// <param name="command">The command the host holds.</param>
        /// <returns>False where nothing was resumed.</returns>
        internal bool Resume(CadCommand command)
        {
            if (!ReferenceEquals(Current, command) || _body == null || _suspended.Count > 0)
            {
                return false;
            }

            _context.Input = CadInput.Nothing;
            Advance();
            return true;
        }

        /// <summary>
        /// Runs a command's body from its first prompt. A command that was named, by the user or by a routine, and not one the host
        /// started for its own work (a carrier of a routine's question, the implied window, a grip), makes an undo step when it
        /// ends even if it changed nothing (see <see cref="StepsEmptyCommands"/>), unless a program typed it.
        /// </summary>
        private void Run(CadCommand command, IReadOnlyList<string> preSelected, bool named = false)
        {
            // A line of AutoLISP still waiting, as a grip taken at its "(_>" finds it, is cancelled as a command typed cancels it.
            if (_lispText != null)
            {
                CancelLisp();
            }

            ReleaseLispHold();
            // A layout tab, a save and a closing end the commands for good: what that set for a tool's code is over once
            // another command starts.
            _ending = null;
            Document.EnsureReferenceStyles();
            _stepBeforeCommand = Document.LastStep;
            _previousBeforeCommand = _previous;
            Current = command;
            _reshapeTold.Clear();
            _keepsSelection = _ignoreSelection;
            _context = new CadCommandContext(this, command, preSelected)
            {
                StepsWhenEmpty = named && StepsEmptyCommands && !_programFeeding,
                BlockEditorAtStart = Document.BlockEditor,
                RefEditAtStart = Document.RefEdit,
                KeptAtStart = CadCommands.TakeKeptValues(this),
            };
            ClearGathering();
            LeaveQuiescence();
            RaiseCommandStarts(command);
            StartBody(command);
        }

        // Whether the next Advance is the first of a command's body, which answers no prompt.
        private bool _firstAdvance;

        private void StartBody(CadCommand command)
        {
            try
            {
                if (!command.AsksOnly)
                {
                    Document.KeepLeftOpen();
                }

                _body = command.Body(_context).GetEnumerator();
            }
            catch (Exception exception)
            {
                Fail(exception);
                return;
            }

            _firstAdvance = true;
            Advance();
        }

        /// <summary>
        /// Answers the prompt with a point picked on the canvas (already snapped). At "Select objects:" it picks the object
        /// nearest the point within <see cref="PickAperture"/>.
        /// </summary>
        /// <param name="point">The point, in drawing units.</param>
        /// <returns>Whether the prompt took it.</returns>
        public bool Feed(GeoPoint2 point) => Feed(point, false);

        // While the point of the tooltip's two fields is fed: whether it was typed relative to the point before it.
        private bool? _fieldsRelative;

        /// <summary>
        /// Feeds the point of the dynamic input's two fields where both were typed: a point as <see cref="Feed(GeoPoint2)"/>
        /// takes it, known to be typed, so that a plot window's corner is not mapped through a viewport as a pick is.
        /// </summary>
        internal bool FeedFields(GeoPoint2 point, bool relative)
        {
            _fieldsRelative = relative;

            try
            {
                return Feed(point);
            }
            finally
            {
                _fieldsRelative = null;
            }
        }

        /// <summary>
        /// Answers the prompt with a point picked on the canvas, as <see cref="Feed(GeoPoint2)"/> does, saying whether Shift was
        /// held: at a prompt for one object the answer carries it (<see cref="CadInput.Shift"/>), as TRIM extends an object
        /// picked with Shift held, and EXTEND trims one; at "Select objects:" the object picked is taken out of the objects
        /// gathered, as AutoCAD takes it out; a point prompt carries it too, as EXOFFSET goes on from the copy at a side picked
        /// with Shift held. At any other prompt Shift changes nothing.
        /// </summary>
        /// <param name="point">The point, in drawing units.</param>
        /// <param name="shift">Whether Shift was held as the point was picked.</param>
        /// <returns>Whether the prompt took it.</returns>
        public bool Feed(GeoPoint2 point, bool shift) => Feed(point, shift, false);

        /// <summary>
        /// Answers the prompt with a point picked on the canvas, as <see cref="Feed(GeoPoint2, bool)"/> does, saying whether Ctrl
        /// was held too: at a prompt for a point, a distance or an angle the answer carries it (<see cref="CadInput.Control"/>), as
        /// ARC draws an arc whose end is picked with Ctrl held clockwise rather than counter-clockwise, and a grip edit takes its
        /// first point picked with Ctrl held as Copy.
        /// </summary>
        /// <param name="point">The point, in drawing units.</param>
        /// <param name="shift">Whether Shift was held as the point was picked.</param>
        /// <param name="control">Whether Ctrl was held as the point was picked.</param>
        /// <returns>Whether the prompt took it.</returns>
        public bool Feed(GeoPoint2 point, bool shift, bool control)
        {
            ThrowIfInEventHandler(nameof(Feed));

            if (Prompt == null || Prompt.IsWaiting || !point.IsValid)
            {
                return false;
            }

            // grread: the click is the answer, as the cursor was, with no snap.
            if (IsGrRead)
            {
                return FeedGrRead(new GrEvent(GrClick, 0, point));
            }

            // The prompt of a point modifier, asked inside an option's, takes its point as any modifier's does.
            if (_option != null && _modifiers.Count == 0)
            {
                return OptionPoint(point, Prompt.Text);
            }

            if (_multiple != null && Prompt.Kind == CadPromptKind.Selection)
            {
                // Multiple: the points are kept, and the objects at them found at Enter.
                WritePick();
                _trackPoints.Clear();
                _multiple.Add(point);

                // Each of its points is LASTPOINT, the last one staying, unless a routine's ssget asks (AutoCAD 2021, c52).
                if (!ProgramSelects)
                {
                    SetLastPoint(new GeoPoint3(point.X, point.Y, CadCommands.DrawingElevation(this)));
                }

                Changed();
                return true;
            }

            switch (Prompt.Kind)
            {
                case CadPromptKind.Point:
                case CadPromptKind.Distance:
                case CadPromptKind.Angle:
                    if (Prompt.Kind == CadPromptKind.Distance && Prompt.NumericOnly)
                    {
                        return Invalid(Refused(Prompt));
                    }

                    return AnswerPoint(point, Prompt.Text, control, shift: shift);
                case CadPromptKind.Selection:
                case CadPromptKind.Entity:
                    // A pick is a point given, whatever it hits: a window's corners are offered at the next point prompt.
                    RememberPoint(point);

                    // And LASTPOINT, at a command's selection or its pick of one object, not at a routine's ssget or entsel
                    // (AutoCAD 2021, c52). The corners of a window or polygon an option asks set nothing. CAL reads LASTPOINT at
                    // its picks: per and tan reach from it.
                    if (
                        Prompt.Kind == CadPromptKind.Selection
                            ? !ProgramSelects
                            : !IsAsked(Prompt) && Current?.Name != "CAL"
                    )
                    {
                        SetLastPoint(new GeoPoint3(point.X, point.Y, CadCommands.DrawingElevation(this)));
                    }

                    IReadOnlyList<string> picked = Document
                        .GetPickIndex(Document.WorkingSpace)
                        .Pick(point.X, point.Y, PickAperture);

                    // The tracking a temporary track point gave was for this point.
                    _trackPoints.Clear();

                    // Dimension commands in Paper Space can pick model-space entities through an active viewport.
                    string pickedViewport = null;

                    if (
                        picked.Count == 0
                        && Prompt.Kind == CadPromptKind.Entity
                        && Prompt.PicksThroughViewports
                        && CadViewportSnap.PickThrough(
                            Document,
                            Document.WorkingSpace,
                            point,
                            PickAperture,
                            out string modelPicked,
                            out DxfViewport throughViewport
                        )
                    )
                    {
                        picked = new[] { modelPicked };
                        pickedViewport = throughViewport.Handle;
                    }

                    if (Prompt.PicksPast != null && picked.Count > 1)
                    {
                        picked = picked
                            .OrderBy(h => Document.FindEntity(h) is DxfEntity e && Prompt.PicksPast(e) ? 1 : 0)
                            .ToList();
                    }

                    // In the Block Editor a parameter or an action is picked by its glyph, as an object is.
                    if (picked.Count == 0 && Prompt.Kind == CadPromptKind.Selection && !Prompt.ObjectsOnly)
                    {
                        CadAuthoringElement element = CadBlockAuthoring.ElementAt(
                            Document.BlockEditor,
                            point,
                            PickAperture
                        );

                        if (element != null)
                        {
                            picked = new[] { element.Handle };
                        }
                    }

                    if (picked.Count == 0)
                    {
                        if (
                            Prompt.Kind == CadPromptKind.Selection
                            && Prompt.OpensWindowOnMiss
                            && StartWindowInSelection(point)
                        )
                        {
                            return true;
                        }

                        // TRIM and EXTEND in Quick mode: a click on nothing is the first point of a fence, as AutoCAD 2021's.
                        if (Prompt.Kind == CadPromptKind.Entity && Prompt.StartsFenceOnMiss)
                        {
                            return Answer(
                                new CadInput(CadInputKind.Point, point, 0.0, null, null) { Snap = _snapFed },
                                PickEcho,
                                point
                            );
                        }

                        WritePick();

                        // "+." with :S, and ":E:S", give nil at a pick on nothing (AutoCAD 2021, fp3 a10, a11 G6), the prompt is not asked again.
                        if (Prompt.Kind == CadPromptKind.Selection && (PointOnlyAsk || MissEndsAsk) && _single)
                        {
                            EndSelection(true);
                            return true;
                        }

                        // entsel gives nil at once for a pick on nothing: the routine goes on, the prompt is not asked again.
                        if (Prompt.Kind == CadPromptKind.Entity && IsAsked(Prompt))
                        {
                            if (Asking != null)
                            {
                                Asking.Missed = true;
                            }

                            return Answer(CadInput.Nothing, null, null);
                        }

                        if (!Prompt.QuietMiss)
                        {
                            _saidFound = Prompt.MissText == null;
                            string nothing =
                                Prompt.Kind == CadPromptKind.Entity
                                    ? CadTexts.Get("cmd.common.nothing-selected")
                                    : CadCommandContext.Found(0);

                            // With PICKADD 0 a miss of ":E" counts and says the total (AutoCAD 2021, c52).
                            if (Document.PickAdd == 0 && EdgeAsk && _gatherPicks++ > 0)
                            {
                                nothing = AndSay(nothing, Total(_gathered.Count));
                            }

                            Write(Prompt.MissText ?? nothing);
                        }
                        Changed();
                        return false;
                    }

                    if (Prompt.Kind == CadPromptKind.Entity && Document.FindEntity(picked[0]) != null)
                    {
                        // The point the object was picked at goes with it, as UCS OBject takes the end of a line nearer the pick.
                        return Answer(
                            new CadInput(CadInputKind.Selection, point, 0.0, null, new[] { picked[0] })
                            {
                                Shift = shift,
                                IsPickedAt = true,
                                ViewportHandle = pickedViewport,
                            },
                            PickEcho,
                            null
                        );
                    }

                    return TakeSelection(
                        Asking?.Aperture == true ? picked : new[] { picked[0] },
                        point,
                        shift,
                        null,
                        false
                    );
                case CadPromptKind.String when Prompt.TakesPointAtText:
                    // TEXT: a click while a line is typed ends it and starts the next line at the point, as AutoCAD 2021's.
                    return Answer(
                        new CadInput(CadInputKind.Point, point, 0.0, null, null) { Control = control, Snap = _snapFed },
                        Prompt.Text,
                        point
                    );
                default:
                    return Invalid(CadTexts.Get("cmd.command-session.point-is-not-valid-here"));
            }
        }

        /// <summary>
        /// Answers the prompt with a point an object snap gave on the canvas, as <see cref="Feed(GeoPoint2, bool, bool)"/> answers
        /// with its point, keeping which snap and which object gave it: a dimension made with DIMASSOC 2 ties the point to the
        /// object, as AutoCAD ties a point picked with ENDpoint, MIDpoint, CENter, QUAdrant, NODe or NEArest. The end of a line
        /// snapped with ENDpoint at the first prompt of DIMLINEAR ties the dimension's first point to that end.
        /// </summary>
        /// <param name="snapped">The snap's result, as <see cref="ObjectSnap.Snap"/> gives it.</param>
        /// <param name="control">Whether Ctrl was held as the point was picked.</param>
        /// <returns>Whether the prompt took it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the result is null.</exception>
        public bool Feed(CadSnapResult snapped, bool control) => Feed(snapped, false, control);

        // A snapped point as above, saying whether Shift was held too: EXOFFSET goes on from the copy at such a pick.
        internal bool Feed(CadSnapResult snapped, bool shift, bool control)
        {
            ThrowIfInEventHandler(nameof(Feed));
            _snapFed = snapped ?? throw new ArgumentNullException(nameof(snapped));

            try
            {
                return Feed(snapped.Point, shift, control);
            }
            finally
            {
                _snapFed = null;
            }
        }

        /// <summary>
        /// Takes text typed on the command line and Enter: with no command running, the name of one to start (or Enter alone
        /// running the last again); else the answer to the prompt, a keyword by its capital letters, a number, a point as
        /// <c>x,y</c>, <c>@dx,dy</c>, <c>@distance&lt;angle</c> or <c>distance&lt;angle</c>, a number alone at a point prompt
        /// being a distance along the rubber band towards the cursor. At "Select objects:" the options of AutoCAD 2021: ALL
        /// every object of the space, Window, Crossing and BOX by two corners, Fence, WPolygon and CPolygon by points until
        /// Enter, Last the object made last, Previous the objects the command before took, Group by name, Remove and Add to
        /// take out and put in, Undo the last change, Multiple points until Enter, SIngle to end with the first objects taken,
        /// AUto; a point typed there picks as a click does, "Select objects: 50,0" then "1 found", and where it hits nothing
        /// starts the window as AutoCAD 2021 does, "Select objects: -50,-50" then "Specify opposite corner:"; anything else is
        /// "*Invalid selection*" with the options listed. A point modifier, FROM, M2P, TT, TK or a point filter, starts at a
        /// prompt for a point or for objects (<see cref="StartPointModifier"/>). A point typed after an object snap override is
        /// snapped to the object under it, or refused where none is found (<see cref="SnapOverride"/>).
        /// 'PAN or 'ZOOM typed at any prompt but one for text runs inside the command waiting (<see cref="IsTransparent"/>).
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>Whether it was taken.</returns>
        public bool Feed(string text)
        {
            ThrowIfInEventHandler(nameof(Feed));

            // A command at work for a program takes nothing typed: only Esc ends it.
            if (Prompt != null && Prompt.IsWaiting)
            {
                return KeptForCode(() => Feed(text));
            }

            // grread takes the text as the keys of a line typed, whatever it looks like.
            if (IsGrRead)
            {
                return FeedGrReadText(text ?? string.Empty);
            }

            if (string.IsNullOrEmpty(text) || (string.IsNullOrWhiteSpace(text) && !KeepsWhitespaceLine))
            {
                Enter();
                return true;
            }

            // A routine of AutoLISP waits for an answer: what looks like AutoLISP there is plain input, and a space may end it.
            if (!_refeeding && !_lispFeeding && FeedLispAsk(text, out bool asked))
            {
                return asked;
            }

            // AutoLISP: a line that starts with ( or !, or goes on one that waited for its closing parenthesis, except at a
            // prompt for text (unless TEXTEVAL is 1, matching AutoCAD 2021) or at a typed/app-fed name prompt that keeps
            // spaces (matching AutoCAD 2021 where typed -INSERT takes "(strcat \"A\" \"B\")" and "!blk" literally while .scr
            // scripts still evaluate them). An argument of command is text to the prompt, never AutoLISP.
            bool evalText = Prompt?.Kind == CadPromptKind.String && EvaluatesTypedText;

            if (
                !_refeeding
                && !_lispFeeding
                && IsLispInput(text)
                && (Prompt?.Kind != CadPromptKind.String || evalText)
                && !(_feedingTypedLine && Prompt != null && Prompt.KeepsSpacesWhenTyped)
            )
            {
                return FeedLisp(text);
            }

            if (Prompt == null)
            {
                return Start(text);
            }

            if (TryTransparent(text))
            {
                return true;
            }

            // An option's point prompt (a corner of a window, a point of a fence) takes the modifiers as any prompt for a point.
            if (_option != null && _modifiers.Count == 0)
            {
                return (!_refeeding && StartPointModifier(text)) || OptionText(text.Trim());
            }

            if (_clarifyFor != null)
            {
                return AnswerClarify(text.Trim());
            }

            // Text for a command (a TEXT, a layer name) shows \U+0111 as the character; what a get function of AutoLISP is typed stays.
            string typed =
                Prompt.Kind != CadPromptKind.String ? text.Trim()
                : ReferenceEquals(Prompt, _lispAskPrompt) ? text
                : LispPrinter.Store(text);
            string echo = _refeeding ? null : Prompt.Echo(typed);

            // A tool's keyword comes before the options of "Select objects:", "al" for Alpha and not for ALL (AutoCAD 2021).
            if (Prompt.Kind == CadPromptKind.Selection && Asking?.Word is Func<string, bool> word && typed.Length > 0)
            {
                _wordEcho = echo;

                if (word(typed))
                {
                    return true;
                }

                _wordEcho = null;
            }

            if (Prompt.Kind != CadPromptKind.String)
            {
                string keyword = Prompt.MatchKeyword(typed, out IReadOnlyList<string> ambiguous);

                if (keyword != null)
                {
                    return Answer(
                        new CadInput(CadInputKind.Keyword, default, 0.0, keyword, null) { Typed = typed },
                        echo,
                        null
                    );
                }

                if (ambiguous != null && !IsValueOverAmbiguousKeyword(typed))
                {
                    return StartClarify(ambiguous, echo);
                }
            }

            // Text a modifier handed on to the prompt it was typed at is text there, not a modifier to start.
            if (!_refeeding && StartPointModifier(typed))
            {
                return true;
            }

            switch (Prompt.Kind)
            {
                case CadPromptKind.String:
                {
                    string candidate = ReferenceEquals(Prompt, _lispAskPrompt) ? typed : typed.Trim();
                    string value = UnquoteToken(candidate, typed);

                    if (
                        !ReferenceEquals(Prompt, _lispAskPrompt)
                        && value.Length == 0
                        && !Prompt.TakesSpaces
                        && IsQuotedToken(candidate)
                    )
                    {
                        return AnswerEmpty(echo);
                    }

                    return Answer(new CadInput(CadInputKind.Text, default, 0.0, value, null), echo, null);
                }
                case CadPromptKind.Integer:
                    if (int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole))
                    {
                        return Answer(new CadInput(CadInputKind.Number, default, whole, typed, null), echo, null);
                    }

                    return Invalid(
                        Prompt.Refusal
                            ?? (
                                Prompt.Keywords.Count > 0
                                    ? CadTexts.Get("cmd.command-session.requires-an-integer-value-or-option")
                                    : CadTexts.Get("cmd.common.requires-integer")
                            ),
                        echo
                    );
                case CadPromptKind.Keyword:
                    if (Prompt.AcceptsText)
                    {
                        string value = Prompt.KeepsSpacesWhenTyped ? UnquoteToken(typed, typed) : typed;

                        if (value.Length == 0 && Prompt.KeepsSpacesWhenTyped && IsQuotedToken(typed))
                        {
                            return AnswerEmpty(echo);
                        }

                        return Answer(new CadInput(CadInputKind.Text, default, 0.0, value, null), echo, null);
                    }

                    return Invalid(Prompt.Refusal ?? CadTexts.Get("cmd.common.invalid-option"), echo);
                case CadPromptKind.Selection:
                case CadPromptKind.Entity:
                    if (SingleAsk)
                    {
                        string option = SingleOptions.MatchKeyword(typed, out IReadOnlyList<string> several);

                        if (option != null)
                        {
                            return SelectOption(option, echo);
                        }

                        if (several != null)
                        {
                            return StartClarify(several, echo);
                        }
                    }
                    else if (Prompt.Kind == CadPromptKind.Selection && TypedOption(typed, echo) is bool taken)
                    {
                        return taken;
                    }

                    // entsel and single-object prompts expecting Last (such as HATCHEDIT / -HATCHEDIT) take L for the object made last.
                    if (
                        Prompt.Kind == CadPromptKind.Entity
                        && (
                            ReferenceEquals(Prompt, _lispAskPrompt)
                            || (
                                Prompt.Expected != null
                                && Prompt.Expected.IndexOf("Last", StringComparison.OrdinalIgnoreCase) >= 0
                            )
                        )
                        && (
                            string.Equals(typed.TrimStart('_'), "L", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(typed.TrimStart('_'), "Last", StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    {
                        return AnswerLispLast(echo);
                    }

                    if (
                        TryPoint(typed, out GeoPoint2 pickedAt)
                        || (Prompt.Kind == CadPromptKind.Selection && TryDistancePoint(typed, null, out pickedAt))
                    )
                    {
                        // After an object snap override the point is the snap of the object under it, or no snap is found.
                        TypedSnapResult snapped = SnapTyped(ref pickedAt, echo, out string absent, allowRunning: false);

                        if (snapped == TypedSnapResult.Asking)
                        {
                            return true;
                        }

                        if (snapped == TypedSnapResult.Missing)
                        {
                            Echo(echo);
                            Write(absent);
                            return Prompt.Kind == CadPromptKind.Selection
                                ? InvalidSelection(null)
                                : InvalidObject(null);
                        }

                        // A point typed picks as a click does, written after the prompt as typed; one on nothing starts the
                        // window, as AutoCAD 2021's "Select objects: 150,150" then "Specify opposite corner:".
                        if (Prompt.Kind == CadPromptKind.Selection && StartWindowAt(pickedAt, echo))
                        {
                            return true;
                        }

                        _typedPick = echo;

                        try
                        {
                            return Feed(pickedAt) || Prompt?.Kind == CadPromptKind.Selection;
                        }
                        finally
                        {
                            _typedPick = null;
                        }
                    }

                    if (Prompt.Kind == CadPromptKind.Entity && Prompt.EndsOnNumber && TryNumber(typed, out _))
                    {
                        return Answer(new CadInput(CadInputKind.Text, default, 0.0, typed, null), echo, null);
                    }

                    if (Prompt.Kind == CadPromptKind.Selection && Asking?.UnknownWord is Func<string, bool> unknown)
                    {
                        _wordEcho = echo;

                        if (unknown(typed))
                        {
                            return true;
                        }

                        _wordEcho = null;
                    }

                    return Prompt.Kind == CadPromptKind.Selection ? InvalidSelection(echo) : InvalidObject(echo);
                case CadPromptKind.Point:
                    if (TryAngleOverride(typed, echo))
                    {
                        return true;
                    }

                    if (TryNeeded(typed, out GeoPoint2 needed, out double neededZ))
                    {
                        return Answer(
                            new CadInput(CadInputKind.Point, needed, 0.0, typed, null) { TypedZ = neededZ },
                            echo,
                            needed
                        );
                    }

                    if (TryPoint(typed, out GeoPoint2 point, out double? worldZ))
                    {
                        TypedSnapResult snapped = SnapTyped(
                            ref point,
                            echo,
                            out string none,
                            out CadSnapResult snapResult
                        );

                        if (snapped == TypedSnapResult.Asking)
                        {
                            return true;
                        }

                        if (snapped == TypedSnapResult.Missing)
                        {
                            Echo(echo);
                            Write(none);

                            // The opposite corner of the implied window is refused as a window's corner is.
                            return Invalid(
                                ReferenceEquals(Prompt, _windowFirst)
                                    ? CadTexts.Get("cmd.common.invalid-window")
                                    : PointRefusal()
                            );
                        }

                        return Answer(
                            new CadInput(CadInputKind.Point, point, 0.0, typed, null)
                            {
                                Snap = snapResult,
                                TypedZ = snapResult == null ? worldZ : null,
                            },
                            echo,
                            point
                        );
                    }

                    if (TryDirectDistance(typed, out GeoPoint2 from, out double along))
                    {
                        double fromZ = Prompt.BasePointZ
                            ?? (
                                Prompt.BasePoint == null || (from - LastPoint).Length <= Tolerance.EqualPoint
                                    ? LastPointZ
                                    : CadCommands.DrawingElevation(this)
                            );
                        bool planar =
                            AngleOverride.HasValue
                            || !Cursor.HasValue
                            || IsTrackingOn()
                            || (Prompt.BasePoint.HasValue && Document.Database.Orthomode);
                        GeoPoint3 reached = AlongTheBand(from, fromZ, along, planar);

                        if (!reached.IsValid)
                        {
                            return Invalid(PointRefusal(), echo);
                        }

                        var reached2 = new GeoPoint2(reached.X, reached.Y);
                        return Answer(
                            new CadInput(CadInputKind.Point, reached2, 0.0, typed, null) { TypedZ = reached.Z },
                            echo,
                            reached2
                        );
                    }

                    if (Prompt.AcceptsText)
                    {
                        return Answer(new CadInput(CadInputKind.Text, default, 0.0, typed, null), echo, null);
                    }

                    if (_modifiers.Count > 0)
                    {
                        return MissModifier(typed, echo);
                    }

                    return Invalid(PointRefusal(), echo);
                case CadPromptKind.Distance:
                    if (TryLength(typed, out double distance))
                    {
                        return AnswerDistance(distance, default, typed, echo, null);
                    }

                    if (
                        !Prompt.NumericOnly
                        && Prompt.BasePoint != null
                        && TryPoint(typed, out GeoPoint2 far, out double? farZ)
                    )
                    {
                        if (!TrySnapTypedPoint(ref far, echo, Refused(Prompt), out CadSnapResult snap, out bool result))
                        {
                            return result;
                        }

                        double fromZ = Prompt.BasePointZ ?? CadCommands.DrawingElevation(this);
                        double toZ = CadCommands.PointElevation(
                            this,
                            new CadInput(CadInputKind.Point, far, 0.0, typed, null)
                            {
                                Snap = snap,
                                TypedZ = snap == null ? farZ : null,
                            }
                        );
                        return AnswerDistance(
                            MeasuredDistance(Prompt, Prompt.BasePoint.Value, fromZ, far, toZ),
                            far,
                            typed,
                            echo,
                            far
                        );
                    }

                    // AutoCAD 2021's words: a distance asked with no base point is given by a number or two points.
                    if (!Prompt.NumericOnly && TryPoint(typed, out GeoPoint2 first, out double? firstZ))
                    {
                        if (
                            !TrySnapTypedPoint(
                                ref first,
                                echo,
                                Refused(Prompt),
                                out CadSnapResult snap,
                                out bool result
                            )
                        )
                        {
                            return result;
                        }

                        double z = CadCommands.PointElevation(
                            this,
                            new CadInput(CadInputKind.Point, first, 0.0, typed, null)
                            {
                                Snap = snap,
                                TypedZ = snap == null ? firstZ : null,
                            }
                        );
                        return StartSecondPoint(first, echo, z);
                    }

                    if (Prompt.AcceptsText)
                    {
                        return Answer(new CadInput(CadInputKind.Text, default, 0.0, typed, null), echo, null);
                    }

                    return Invalid(Refused(Prompt), echo);
                case CadPromptKind.Angle:
                    if (TryAngle(typed, Prompt, out double radians))
                    {
                        return AnswerAngle(radians, default, typed, echo, null);
                    }

                    if (Prompt.BasePoint != null && TryPoint(typed, out GeoPoint2 toward2))
                    {
                        if (!TrySnapTypedPoint(ref toward2, echo, Refused(Prompt), out bool result))
                        {
                            return result;
                        }

                        GeoVector2 way = toward2 - Prompt.BasePoint.Value;
                        return AnswerAngle(PickedAngle(Prompt, way), toward2, typed, echo, toward2);
                    }

                    if (Prompt.BasePoint == null && TryPoint(typed, out GeoPoint2 from2))
                    {
                        if (!TrySnapTypedPoint(ref from2, echo, Refused(Prompt), out bool result))
                        {
                            return result;
                        }

                        return StartSecondPoint(from2, echo);
                    }

                    if (Prompt.AcceptsText)
                    {
                        return Answer(new CadInput(CadInputKind.Text, default, 0.0, typed, null), echo, null);
                    }

                    // AutoCAD 2021's words: an angle asked with no base point is given by a number or two points.
                    return Invalid(Refused(Prompt), echo);
                default:
                    return Invalid(CadTexts.Get("cmd.command-session.invalid-input"), echo);
            }
        }

        /// <summary>
        /// Answers the prompt for one object of TRIM or EXTEND in Quick mode with a path dragged on empty space, as AutoCAD 2021
        /// takes a press and drag there: a fence along the path, which trims or extends each object it crosses where it
        /// crosses it, in one step. A path of points a pixel or two apart is thinned to what changes it by more than a quarter of
        /// <see cref="PickAperture"/>, so that hundreds of points cost a few segments. Refused
        /// (false, nothing changes) at any other prompt, in Standard mode, and for fewer than two points.
        /// </summary>
        /// <param name="path">The points of the path, in drawing units, in the order dragged.</param>
        /// <returns>Whether the prompt took it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        internal bool FeedPath(IReadOnlyList<GeoPoint2> path)
        {
            ThrowIfInEventHandler(nameof(FeedPath));

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (
                Prompt == null
                || Prompt.IsWaiting
                || Prompt.Kind != CadPromptKind.Entity
                || !Prompt.StartsFenceOnMiss
                || _option != null
                || _modifiers.Count > 0
                || path.Count < 2
            )
            {
                return false;
            }

            var kept = new GeoPoint2[path.Count];

            for (int i = 0; i < kept.Length; i++)
            {
                if (!path[i].IsValid)
                {
                    return false;
                }

                kept[i] = path[i];
            }

            return Answer(new CadInput(CadInputKind.Point, kept[0], 0.0, null, null) { Path = kept }, null, kept[0]);
        }

        /// <summary>
        /// Answers "Select objects:" with objects picked by a click, a window or a crossing box, or with Shift held takes them
        /// out of those gathered: "1 found, 1 removed, 2 total". At "Remove objects:" they are taken out either way. At a prompt
        /// for one object, the first.
        /// </summary>
        /// <param name="handles">The handles.</param>
        /// <param name="remove">Whether they are taken out, as a pick or a box with Shift held takes them out.</param>
        /// <returns>Whether the prompt took them.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        public bool FeedSelection(IEnumerable<string> handles, bool remove = false)
        {
            ThrowIfInEventHandler(nameof(FeedSelection));
            return TakeSelection(handles, null, remove, null, false);
        }

        /// <summary>
        /// Answers "Select objects:" with the objects a window or crossing box dragged on the canvas took, as
        /// <see cref="FeedSelection(IEnumerable{string}, bool)"/> does, the box kept with them: -ATTEDIT then takes only the
        /// attributes of an INSERT that lie inside the window, or that the crossing box touches, as AutoCAD's does.
        /// </summary>
        /// <param name="handles">The handles the box took.</param>
        /// <param name="window">The box, in the coordinates of the space.</param>
        /// <param name="crossing">Whether the box was a crossing one (dragged right to left), which takes what it touches.</param>
        /// <param name="remove">Whether they are taken out, as a box with Shift held takes them out.</param>
        /// <returns>Whether the prompt took them.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        public bool FeedSelection(IEnumerable<string> handles, DisplayBox window, bool crossing, bool remove = false)
        {
            ThrowIfInEventHandler(nameof(FeedSelection));
            return TakeSelection(handles, null, remove, window, crossing);
        }

        /// <summary>Answers "Select objects:" with objects, a click's point with them where one picked them, or a window's box, or takes them out.</summary>
        private bool TakeSelection(
            IEnumerable<string> handles,
            GeoPoint2? clicked,
            bool remove,
            DisplayBox? window,
            bool crossing
        )
        {
            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            if (Prompt == null || Prompt.IsWaiting)
            {
                return false;
            }

            if (window.HasValue)
            {
                RememberWindow(window.Value);
            }

            var found = new List<string>();

            foreach (string handle in handles)
            {
                if (Document.FindEntity(handle) != null || Document.BlockEditor?.ElementOf(handle) != null)
                {
                    found.Add(handle);
                }
            }

            if (Prompt.Kind == CadPromptKind.Entity)
            {
                if (found.Count == 0)
                {
                    return Invalid(CadTexts.Get("cmd.common.nothing-selected"));
                }

                return Answer(
                    new CadInput(CadInputKind.Selection, clicked ?? default, 0.0, null, new[] { found[0] })
                    {
                        IsPickedAt = clicked.HasValue,
                        IsNamed = _fedNamed || !clicked.HasValue,
                    },
                    Prompt.Text,
                    null
                );
            }

            if (Prompt.Kind != CadPromptKind.Selection)
            {
                if (_lispFeeding)
                {
                    return Invalid(RefusalFor(), Prompt.Text);
                }

                return Prompt.NumericOnly ? Invalid(Refused(Prompt)) : false;
            }

            // A box that ends the implied window was written with the window's prompt (EndWindow).
            if (!_windowWritten)
            {
                WritePick();
            }

            _windowWritten = false;
            // An ssget of points alone ("+.") takes what is picked, not its group (AutoCAD 2021).
            int groupCount = 0;
            var gathered = new List<string>(PointOnlyAsk ? found : Document.WithGroups(found, out groupCount));
            // A tool's question takes an object of another space handed to it (AutoCAD 2021), a routine's ssget does not.
            List<string> leftOut =
                (_lispFeeding || _fedValue) && Asking?.AllSpaces != true ? LeaveOtherSpaces(gathered) : null;

            if (clicked.HasValue && !ProgramSelects)
            {
                SetLastPoint(new GeoPoint3(clicked.Value.X, clicked.Value.Y, CadCommands.DrawingElevation(this)));
            }

            // With PICKADD 0 what is picked last replaces those gathered, and Shift adds to them, as AutoCAD's; an ssget of
            // ":E" gathers them all the same (AutoCAD 2021, c52).
            if (Document.PickAdd == 0 && !_removing && !EdgeAsk)
            {
                if (!remove)
                {
                    ReplaceWithPickAdd0();
                }

                remove = false;
                _pointPicked = true;
            }

            if (remove || _removing)
            {
                return SayLeftOut(Gather(gathered, true, groupCount), leftOut);
            }

            // How they were taken, for ssnamex: the pick, the box, or what the set a routine hands over was taken by.
            CadSelectionHow taken =
                clicked.HasValue ? CadSelectionHow.Pick(clicked.Value)
                : window.HasValue
                    ? CadSelectionHow.Box(
                        window.Value.MinX,
                        window.Value.MinY,
                        window.Value.MaxX,
                        window.Value.MaxY,
                        crossing,
                        CornerView
                    )
                : null;
            IReadOnlyDictionary<string, CadSelectionHow> fed = _fedHow;

            // The object a click picked is kept with the click's point, as -ATTEDIT takes the one attribute clicked; any
            // other way of selecting takes an object whole.
            SelectionBox windowBox = window.HasValue ? new SelectionBox(window.Value, crossing) : null;

            foreach (string handle in gathered)
            {
                if (clicked.HasValue && string.Equals(handle, found[0], StringComparison.OrdinalIgnoreCase))
                {
                    _clicks.Add(new KeyValuePair<string, GeoPoint2>(handle, clicked.Value));

                    if (!_gathered.Contains(handle))
                    {
                        _firstNotCrossing.Add(handle);
                    }
                }
                else
                {
                    _whole.Add(handle);

                    if (windowBox != null)
                    {
                        _windows.Add(new KeyValuePair<string, SelectionBox>(handle, windowBox));

                        if (!crossing && !_gathered.Contains(handle))
                        {
                            _firstNotCrossing.Add(handle);
                        }
                    }
                    else
                    {
                        _unwindowed.Add(handle);

                        if (!_gathered.Contains(handle))
                        {
                            _firstNotCrossing.Add(handle);
                        }
                    }
                }
            }

            // A set or an entity name handed to the prompt is method 6 where nothing else was recorded (AutoCAD 2021, c52).
            var given = (_lispFeeding || _fedValue) && taken == null ? CadSelectionHow.Given : null;

            return SayLeftOut(
                Gather(
                    gathered,
                    false,
                    groupCount,
                    how: fed == null ? _ => taken ?? given : h => HowOf(fed, h) ?? given
                ),
                leftOut
            );
        }

        /// <summary>
        /// Takes out of what a routine hands to "Select objects:" the objects of other spaces and the viewport of the sheet
        /// itself, as AutoCAD 2021 does; gives the lines it says of them.
        /// </summary>
        private List<string> LeaveOtherSpaces(List<string> handles)
        {
            string current = Document.WorkingSpace.Name;
            int elsewhere = handles.RemoveAll(h => Document.FindSpace(h) is CadSpace space && space.Name != current);
            int sheet = handles.RemoveAll(h => Document.FindEntity(h) is DxfViewport viewport && viewport.Number == 1);
            var said = new List<string>();

            if (elsewhere > 0)
            {
                said.Add(CadTexts.Plural("cmd.common.not-in-current-space", elsewhere));
            }

            if (sheet > 0)
            {
                said.Add(
                    CadTexts.Format(
                        "cmd.command-session.was-the-paper-space-viewport",
                        sheet.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            return said;
        }

        /// <summary>Writes what <see cref="LeaveOtherSpaces"/> says, after the count of what was taken.</summary>
        private bool SayLeftOut(bool took, List<string> said)
        {
            said?.ForEach(Write);
            return took;
        }

        /// <summary>
        /// Enter or Space with nothing typed: the prompt's default, the end of a selection, the end of a command that draws on
        /// until Enter (LINE); with no command running, the command run last again.
        /// </summary>
        public void Enter()
        {
            ThrowIfInEventHandler(nameof(Enter));

            // A line of AutoLISP waiting for its closing parenthesis takes the new line into its text.
            if (_lispText != null)
            {
                EnterLisp();
                return;
            }

            if (Prompt == null)
            {
                if (LastCommandName != null)
                {
                    Start(LastCommandName);
                }

                return;
            }

            if (Prompt.IsWaiting)
            {
                KeptForCode(Enter);
                return;
            }

            // grread: Enter is the key 13.
            if (IsGrRead)
            {
                FeedKey(13);
                return;
            }

            if (_option != null && _modifiers.Count == 0)
            {
                OptionEnter();
                return;
            }

            if (_clarifyFor != null)
            {
                Invalid(CadTexts.Get("cmd.common.invalid-option"), Prompt.Text.TrimEnd());
                return;
            }

            if (Prompt.Kind == CadPromptKind.Selection && _multiple != null)
            {
                MultipleEnter();
                return;
            }

            if (Prompt.Kind == CadPromptKind.Selection)
            {
                EndSelection();
                return;
            }

            AnswerEmpty(Prompt.Text);
        }

        /// <summary>
        /// Answers the current prompt with an empty answer (default keyword if any, else <see cref="CadInput.Nothing"/>); a prompt
        /// that refuses an empty answer (<see cref="CadPrompt.RefusesEmpty"/>) and has no default, keyword or value, is refused
        /// with its words for a text it cannot take, and asks again.
        /// </summary>
        private bool AnswerEmpty(string echo)
        {
            string keyword = Prompt.MatchKeyword(Prompt.Default);

            if (Prompt.RefusesEnter || (Prompt.RefusesEmpty && string.IsNullOrEmpty(Prompt.Default)))
            {
                return Invalid(RefusalFor(), echo);
            }

            return Answer(
                keyword != null ? new CadInput(CadInputKind.Keyword, default, 0.0, keyword, null) : CadInput.Nothing,
                echo,
                null
            );
        }

        /// <summary>
        /// Esc: ends the command running, keeping what it made, with "*Cancel*" in the history; while a line of AutoLISP waits for
        /// its closing parenthesis it drops that line alone and the command goes on asking, as AutoCAD does; at a question of an
        /// AutoLISP routine (<c>getpoint</c>, <c>entsel</c>) the routine gets <c>Function cancelled</c>, as it would in AutoCAD.
        /// </summary>
        public void Escape()
        {
            ThrowIfInEventHandler(nameof(Escape));

            if (_lispText != null)
            {
                CancelLisp();
                return;
            }

            if (!IsRunning)
            {
                return;
            }

            // Esc ends real-time pan and zoom as Enter does: the view stays as it was left, and no *Cancel* is written.
            if (Prompt != null && Prompt.Realtime != CadRealtimeMode.None)
            {
                Enter();
                return;
            }

            ForgetGrRead();
            string cancel = CadTexts.Get("cmd.common.cancel");
            Write(Prompt != null && !Prompt.IsWaiting ? Prompt.Echo(cancel) : cancel);

            // A prompt that goes on from Esc (-LAYER's, after its option) is answered, not ended: what a selection gathered is
            // dropped, and so is the option of the selection (Window's corners) that Esc was pressed in, as AutoCAD 2021 goes back
            // from "Specify first corner:" straight to the option prompt. Not where a routine waits at it with PAUSE, or started
            // the command with command: Esc cancels the routine then, as before.
            // A tool's selection is still the tool's at "Remove objects:", where the prompt shown is the session's own.
            CadPrompt asking = _option != null || (_removing && _asked?.CodeRun != null) ? _asked : Prompt;

            if (
                asking != null
                && asking.ReturnsOnEscape
                && !(asking.IsAskedByCode && _ending != null)
                && _modifiers.Count == 0
                && !RunsForLisp
                // A question of a tool's [LispFunction] is answered too: the function goes on with Cancel.
                && (!IsLispWaiting || _lispAsk?.Kind == LispAskKind.Code)
            )
            {
                if (asking.Kind == CadPromptKind.Selection)
                {
                    ClearGathering();
                    ResetOptions();
                }

                _context.Input = CadInput.Escaped;
                Advance();
                return;
            }

            Finish(CadCommandOutcome.Cancelled);
        }

        /// <summary>
        /// Ends the command running with no line written, as a grip's radius of nought ends it: what AutoCAD 2021 writes there
        /// is not known.
        /// </summary>
        internal void EndQuietly() => Finish(CadCommandOutcome.Cancelled);

        /// <summary>Writes a line into the history.</summary>
        /// <param name="line">The line.</param>
        public void Write(string line)
        {
            // Text sent without echo: the prompt is written, not what answers it, nor the command's name.
            if (_mutedSent && line != null)
            {
                line =
                    line.StartsWith("Command: ", StringComparison.Ordinal) ? CommandWord
                    : Prompt != null && line.StartsWith(Prompt.Text + " ", StringComparison.Ordinal) ? Prompt.Text
                    : line;
            }

            NotePossibleRefusal(line);

            if (_watchingStartRefusal && IsStartRefusal(line))
            {
                _startRefused = true;
            }

            // A value set for a window (SetVariableFromText) takes the lines the command writes as its answer.
            if (_captured != null)
            {
                _captured.Add(line ?? string.Empty);
                return;
            }

            if (Quiet)
            {
                return;
            }

            // A refusal the user is shown: not one a preview or a value set for a window makes while it tries an answer.
            if (InputRefused != null && IsRefusalLine(line))
            {
                InputRefused(this, EventArgs.Empty);
            }

            // The implied window asks at the Command prompt or at "Select objects:", and its answer is written after those
            // words, as AutoCAD writes it.
            if (IsWindowOpen && line != null && line.StartsWith(Prompt.Text, StringComparison.Ordinal))
            {
                line = CadTexts.Join(WindowAfter, " ", line);
            }

            // The prompt of a get function that waits, and what answers it, go on the line the routine left open (Aq: x).
            if (
                HasOpenLine
                && line != null
                && Prompt != null
                && ReferenceEquals(Prompt, _lispAskPrompt)
                // With no message the answer follows the prompt of the routine's command (AutoCAD 2021, c56).
                && (_lispAsk.Message != null || _shownPrompt != null)
                && line.StartsWith(Prompt.Text, StringComparison.Ordinal)
            )
            {
                ContinueOpenLine(line, closes: true);
                return;
            }

            _history.Add(CadTexts.Keep(line ?? string.Empty));
        }

        /// <summary>Whether lines written are dropped, as they are while a preview runs the command's code at the cursor.</summary>
        internal bool Quiet { get; set; }

        /// <summary>
        /// Gets or sets whether the save being made is the one a tool asks for inside its run, which the window's save does not
        /// end the command for, as it ends the command a user's Ctrl+S finds running.
        /// </summary>
        internal bool SavingForRun { get; set; }

        /// <summary>
        /// Ctrl+Shift+A: switches the picking of groups whole (<see cref="CadDocument.PickStyle"/>) off where it is on and on
        /// where it is off, writing "&lt;Group off&gt;" or "&lt;Group on&gt;" as AutoCAD does; a command running goes on.
        /// </summary>
        public void TogglePickStyle()
        {
            bool on = (Document.PickStyle & 1) == 0;
            Document.PickStyle = on ? Document.PickStyle | 1 : Document.PickStyle & ~1;
            Write(on ? CadTexts.Get("cmd.command-session.group-on") : CadTexts.Get("cmd.command-session.group-off"));
            Changed();
        }

        /// <summary>
        /// Switches selection cycling (<see cref="CadDocument.SelectionCycling"/>) off by negating its value (1 ↔ -1,
        /// 2 ↔ -2, and 0 → 2), preserving the list-box choice as AutoCAD 2021's Ctrl+W does, and writes
        /// "&lt;Selection Cycling off&gt;" or "&lt;Selection Cycling on&gt;".
        /// </summary>
        public void ToggleSelectionCycling()
        {
            int current = Document.SelectionCycling;
            bool on = current <= 0;
            Document.SelectionCycling = current == 0 ? 2 : -current;
            Write(
                on
                    ? CadTexts.Get("cmd.command-session.selection-cycling-on")
                    : CadTexts.Get("cmd.command-session.selection-cycling-off")
            );
            Changed();
        }

        /// <summary>The views ZOOM Previous goes back to: a list for each space and for each viewport of a layout.</summary>
        internal CadViewHistory Views => Document.ViewHistory;

        /// <summary>The system variable SETVAR was given last, which it offers next.</summary>
        internal string LastVariable { get; set; }

        /// <summary>The block INSERT placed last, which -INSERT offers next, as AutoCAD's INSNAME.</summary>
        internal string LastBlock { get; set; }

        /// <summary>The block BREAKLINE draws as its symbol; null for its own zigzag.</summary>
        internal string BreakLineBlock { get; set; }

        /// <summary>The image definition -IMAGE Attach placed last, offered next while it remains in the drawing.</summary>
        internal string LastImage { get; set; }

        private string _dimLayer;
        private string _textLayer;

        /// <summary>The layer new dimensions are put on, as AutoCAD's DIMLAYER that DIM's LAyer sets; null for the current layer.</summary>
        internal string DimLayer
        {
            get => CadCommands.ReadDrawingLayerVariable(Document.Database, "DIMLAYER", _dimLayer);
            set
            {
                _dimLayer = string.IsNullOrEmpty(value) || value == "." ? null : value;

                if (CadCommands.CanWriteDictionaryVariable(Document.Database))
                {
                    Document.Database.SetVariable("DIMLAYER", _dimLayer ?? ".");
                }
            }
        }

        /// <summary>The layer new text (TEXT and MTEXT) is put on, as AutoCAD's TEXTLAYER; null for the current layer.</summary>
        internal string TextLayer
        {
            get => CadCommands.ReadDrawingLayerVariable(Document.Database, "TEXTLAYER", _textLayer);
            set
            {
                _textLayer = string.IsNullOrEmpty(value) || value == "." ? null : value;

                if (CadCommands.CanWriteDictionaryVariable(Document.Database))
                {
                    Document.Database.SetVariable("TEXTLAYER", _textLayer ?? ".");
                }
            }
        }

        internal void SetDimLayerMemory(string value) => _dimLayer = value;

        internal void SetTextLayerMemory(string value) => _textLayer = value;

        /// <summary>
        /// REVCLOUDARCSTYLE: the style of the arcs REVCLOUD draws, "Normal" or "Calligraphy" as its Style option sets it. SETVAR
        /// takes any text, as AutoCAD's does, and REVCLOUD draws Calligraphy only for exactly "Calligraphy" (not "calligraphy",
        /// not "Calli", not "1").
        /// </summary>
        internal string RevCloudArcStyle { get; set; } = "Normal";

        /// <summary>
        /// Gets the values the commands remember from one run to the next, by name, as TEXT the angle last typed
        /// ("text.rotation"); a host sets a default here, as a height of the text of the dimensions DIM* makes in place of the
        /// style's DIMTXT ("dim.text.height"). The height of TEXT and MTEXT is not here: it is the drawing's <c>$TEXTSIZE</c>,
        /// and their width factor and slant are the current text style's.
        /// </summary>
        public Dictionary<string, double> Remembered { get; } =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gets or sets the plot stamp -PLOTSTAMP sets, off until <see cref="CadPlotStamp.On"/> is set; PLOT, -PLOT, EXPORTPDF
        /// and -EXPORT hand a copy of it to the PDF they write while it is on, as AutoCAD stamps every plot. A session starts
        /// with a stamp of its own; a host that has several drawings gives them one to share.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the stamp set is null.</exception>
        public CadPlotStamp PlotStamp
        {
            get => _plotStamp;
            set => _plotStamp = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>
        /// Gets whether a command asks the window for a file by its file dialog, as AutoCAD's FILEDIA 1, the default; FILEDIA 0
        /// typed makes PNGOUT, JPGOUT, BMPOUT and the window's SAVEAS ask "Enter file name:" or "Save drawing as" on the
        /// command line instead, as AutoCAD does in a script. It is false whatever FILEDIA says while a command is run by a
        /// routine of AutoLISP (<c>command</c>, <c>command-s</c>, <c>vl-cmdf</c>), by a script, or by a program (a Remote
        /// client, a Python tool, MCP, a file dropped), as AutoCAD 2021 asks on the command line then: <c>(command "_.SAVEAS"
        /// "2018" "D:/out.dwg")</c> saves the file and opens no dialog with FILEDIA 1. Every command that has a file dialog
        /// asks this. The one command a routine starts after <c>(initdia)</c> is the way back: it asks the dialog as FILEDIA says,
        /// as a command typed at the prompt does.
        /// </summary>
        public bool FileDialogs => FileDialogsOn && AtTheScreen;

        /// <summary>
        /// Gets whether the command running may show a dialog: it is the user's own at the screen, run by no routine of
        /// AutoLISP, script or program, nor nested in the command of a tool, or it is the one a routine starts after
        /// <c>(initdia)</c>. A tool's nested command asks its first prompt before anything feeds it.
        /// </summary>
        internal bool AtTheScreen =>
            _initDialogsRunning || (!RunsForLisp && !_lispFeeding && !_scriptFeeding && !_programFeeding && !IsNested);

        // The requests that show a dialog whose command goes on at the command line, or names its command line form, where
        // nothing answers. A routine, a script or a program is not shown them, as AutoCAD 2021's scripts and (command) show
        // no dialog. Palettes opened and closed, and dialogs a command has no other way to do its work, are shown as before.
        private static readonly HashSet<string> DialogsWithPrompts = new HashSet<string>(StringComparer.Ordinal)
        {
            "ATTDEF",
            "ATTDIA",
            "ATTEDIT",
            "ATTEXT",
            "BATTORDER",
            "BCLOSE",
            "BCYCLEORDER",
            "BEDIT",
            "BLOCK",
            "BLOOKUPTABLE",
            "BOUNDARY",
            "BSAVEAS",
            "BTABLE",
            "BVSTATE",
            "CHECKSTANDARDS",
            "CLASSICGROUP",
            "COLOR",
            "CONSTRAINTSETTINGS",
            "DATAEXTRACTION",
            "DIMINSPECT",
            "DIMSTYLE",
            "EATTEDIT",
            "HATCHEDIT",
            "HATCHSETTINGS",
            "HYPERLINK",
            "IMAGEADJUST",
            "IMAGEATTACH",
            "INSERT",
            "LAYER",
            "LAYERSTATE",
            "LINETYPE",
            "LWEIGHT",
            "MATCHPROP",
            "MLEDIT",
            "MLSTYLE",
            "OBJECTSCALE",
            "OVERKILL",
            "PDFATTACH",
            "PDFIMPORT",
            "PDFLAYERS",
            "PLOT",
            "PLOTSTAMP",
            "PLOTSTYLE",
            "PTYPE",
            "PURGE",
            "QLEADER",
            "REDEFINE",
            "REFEDIT",
            "RENAME",
            "SCALELISTEDIT",
            "SELECTSIMILAR",
            "SPELL",
            "STANDARDS",
            "STYLE",
            "STYLESMANAGER",
            "TABLE",
            "TEXTEDIT",
            "UNITS",
            "VIEW",
            "VPORTS",
            "WBLOCK",
            "XATTACH",
            "XBIND",
        };

        /// <summary>Gets or sets PDFIMPORTIMAGEPATH, where PDFIMPORT writes the pictures of a page: beside the drawing where it names no drive.</summary>
        internal string PdfImageFolder { get; set; } = "PDF Images"; // not translated: a folder name

        /// <summary>Gets FILEDIA as it was set, 1 unless it was set to 0, which <see cref="FileDialogs"/> goes by except while a routine, a script or a program runs a command.</summary>
        internal bool FileDialogsOn => !(Remembered.TryGetValue("filedia", out double value) && value == 0.0);

        /// <summary>Gets whether the objects a command drags are drawn under the cursor, as AutoCAD's DRAGMODE: true only for 2 (automatic, the start). 1 drags only where DRAG is typed, a keyword OpenCAD2D has none of, so it drags nothing, as AutoCAD does without it; 0 never. Nothing is drawn of the objects MOVE, COPY, ROTATE, SCALE, MIRROR and a grip edit carry, nor of the block INSERT carries.</summary>
        internal bool DragsObjects =>
            !Remembered.TryGetValue(CadCommands.DragModeKey, out double value) || value >= 2.0;

        /// <summary>Gets whether a preview of the result of TRIM, EXTEND, BREAK, OFFSET, FILLET, CHAMFER and BLEND is drawn, as AutoCAD's COMMANDPREVIEW: true unless it is 0.</summary>
        internal bool PreviewsResults =>
            !(Remembered.TryGetValue(CadCommands.CommandPreviewKey, out double value) && value == 0.0);

        /// <summary>
        /// Gets the way the last segment drawn ran at its end, a line or an arc of LINE, ARC or a continued arc, as a unit
        /// vector: what ARC's Enter continues along, and what the window counts polar angles from under POLARMODE 1; null
        /// where none has been drawn. After a line from (0, 0) to (30, 40) it is (0.6, 0.8).
        /// </summary>
        public GeoVector2? LastSegment =>
            Remembered.TryGetValue("draw.last", out double drawn)
            && drawn != 0.0
            && Remembered.TryGetValue("draw.last.dx", out double dx)
            && Remembered.TryGetValue("draw.last.dy", out double dy)
                ? new GeoVector2(dx, dy)
                : (GeoVector2?)null;

        /// <summary>
        /// Opens the undo step of the command running now, so that a setting changed through
        /// <see cref="CadDocument.ApplySetting"/> by the window while the command asks (GRID turning the grid on after its
        /// spacing) joins the command's step; does nothing where no command runs.
        /// </summary>
        public void OpenUndoStep()
        {
            if (IsRunning)
            {
                EnsureGroup(Current.Name);
            }
        }

        /// <summary>Whether an undo step of the session's own is open now: the running command's, or a routine's.</summary>
        internal bool IsGrouped => _grouped;

        internal void EnsureGroup(string name)
        {
            if (!_grouped)
            {
                Document.BeginGroup(JoinOuterTransparentGroup(name));
                _grouped = true;
            }
        }

        /// <summary>Closes the command's undo step opened so far, so that the edits it makes next are a step of their own, as TEXTEDIT makes one step of each text.</summary>
        internal void CloseGroup()
        {
            if (_grouped)
            {
                Document.EndGroup();
                _grouped = false;
                ClearSuspendedGrouped();
            }
        }

        /// <summary>Cancels the command's open undo step, rolling back any edits made in it so far.</summary>
        internal void CancelGroup()
        {
            if (_grouped)
            {
                Document.CancelGroup();
                _grouped = false;
                ClearSuspendedGrouped();
            }
        }

        private void ClearSuspendedGrouped()
        {
            foreach (Suspended frame in _suspended)
            {
                frame.Grouped = false;
            }
        }

        /// <summary>
        /// Records a view move of <paramref name="space"/>; when the view actually moved inside a running command
        /// (including a transparent <c>'ZOOM</c> or <c>'PAN</c>), opens the command's undo step lazily so the view move
        /// joins it, as AutoCAD 2021 undoes a transparent zoom or pan together with the command it ran in.
        /// </summary>
        internal CadEditResult RecordSpaceView(
            CadSpace space,
            CadView view,
            DisplayBox before,
            string name,
            bool realTime,
            DisplayBox? taken = null
        )
        {
            // Inside real-time pan or zoom the view moves of a nested 'ZOOM (Zoom Window, Zoom Extents) are no entries of their own:
            // the command records the whole session once, from the view it began with to the view it ends with.
            if (
                taken == null
                && _suspended.Count > 0
                && _suspended.Peek().Prompt is CadPrompt waiting
                && waiting.Realtime != CadRealtimeMode.None
            )
            {
                // The command's undo step is open for what the zoom writes with it, the extents.
                if (!before.IsEmpty && !CadDocument.IsSameViewBox(before, view.VisibleBox))
                {
                    EnsureGroup(name);
                }

                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (IsRunning && !before.IsEmpty && !CadDocument.IsSameViewBox(before, view.VisibleBox))
            {
                EnsureGroup(name);
            }

            return Document.RecordSpaceView(space, view, before, name, realTime, taken);
        }

        /// <summary>
        /// Makes an edit inside the one <see cref="CadCommandContext.ApplyTogether"/> is making: the changes planned asked through
        /// the gate and recorded, the action run at once on the scope of that edit, and what it recorded given back. It is for
        /// edits that add entities and then change what they added (a dimension made, then tied to its objects): a change planned
        /// to an entity the drawing already held needs what <see cref="CadDocument.ApplyEdit"/> does around it (the owner, the
        /// hatch and layer bookkeeping) before the action, which a joined edit does not do, so one is refused with an exception.
        /// A planned record with no handle (a table or a setting) is let through and gets none of that bookkeeping either: it is not
        /// for work that changes layers or settings.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when a change is planned to an entity this edit did not add.</exception>
        internal CadEditResult Join(
            CadEditScope scope,
            IReadOnlyList<CadEditRecord> planned,
            Action<CadEditScope> apply
        )
        {
            planned = planned ?? Array.Empty<CadEditRecord>();

            foreach (CadEditRecord record in planned)
            {
                if (record.Handle != null && !AddedBy(scope, record.Handle))
                {
                    throw new InvalidOperationException(
                        "An edit joined to another only changes the entities it added." // not translated: for programmers
                    );
                }
            }

            string refused = Document.CheckEdit(planned);

            if (refused != null)
            {
                LastRefusal = refused;
                Write(refused);
                return CadEditResult.Refuse(refused);
            }

            int first = scope.Records.Count;

            foreach (CadEditRecord record in planned)
            {
                scope.Record(record);
            }

            apply(scope);
            var made = new List<CadEditRecord>(scope.Records.Count - first);

            for (int i = first; i < scope.Records.Count; i++)
            {
                made.Add(scope.Records[i]);
            }

            Document.KeepHandles(made, scope);
            return CadEditResult.Done(made);
        }

        private static bool AddedBy(CadEditScope scope, string handle)
        {
            foreach (CadEditRecord made in scope.Records)
            {
                if (
                    made.Kind == CadEditRecordKind.Added
                    && string.Equals(made.Handle, handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return true;
                }
            }

            return false;
        }

        internal CadEditResult Apply(
            string name,
            IReadOnlyList<CadEditRecord> planned,
            Action<CadEditScope> apply,
            bool deferNotices = false,
            bool quietIfEmpty = false
        )
        {
            EnsureGroup(name);

            Tolerance previousTolerance = Document.EditTolerance;
            double previousGapPixel = Document.EditGapPixel;
            Func<double> previousClimb = Document.EditClimb;
            Document.EditTolerance = Tolerance;
            Document.EditClimb = () => CadCommands.ClimbAllowed(this);
            Document.EditGapPixel =
                WorkView is CadView view && view.PixelsPerUnit > 0.0 ? 1.0 / view.PixelsPerUnit : 0.0;
            CadEditResult result;
            Document.SolveStopped = false;

            try
            {
                result = quietIfEmpty
                    ? Document.ApplyEditUnlessEmpty(name, planned, apply)
                    : Document.ApplyEdit(name, planned, apply);
            }
            finally
            {
                Document.EditTolerance = previousTolerance;
                Document.EditGapPixel = previousGapPixel;
                Document.EditClimb = previousClimb;
            }

            if (!result.Succeeded)
            {
                LastRefusal = result.Message;

                if (!result.IsStopped)
                {
                    Write(result.Message);
                }
                // Esc stopped the solve of the constraints, of which the command knows nothing: it ends cancelled here.
                else if (Document.SolveStopped)
                {
                    throw new OperationCanceledException();
                }
            }
            else if (!deferNotices && result.Notices != null)
            {
                foreach (string notice in result.Notices)
                {
                    Write(notice);
                }
            }

            return result;
        }

        /// <summary>
        /// Gets or sets a function a host gives to refuse a command by its name as it starts: it returns the words of the refusal,
        /// which are written to the command line and kept in <see cref="LastStartRefusal"/>, or null to let the command start.
        /// Null (the default) refuses none.
        /// </summary>
        internal Func<string, string> RefuseCommandStart { get; set; }

        /// <summary>The words of the last command <see cref="RefuseCommandStart"/> refused, for the host to read after the line it typed; null until one is.</summary>
        internal string LastStartRefusal { get; set; }

        /// <summary>The words of the last edit <see cref="Apply"/> was refused, which <see cref="CadEditor"/> turns into the exception of its call; null until one is.</summary>
        internal string LastRefusal { get; set; }

        internal bool Request(string name, CadDocument document = null, object payload = null) =>
            Ask(name, document, payload).Handled;

        /// <summary>Asks the window for something and gives back what it did and answered.</summary>
        internal CadUiRequestEventArgs Ask(string name, CadDocument document = null, object payload = null)
        {
            if (CadCommands.RefusedInDryRun(name) && (document ?? Document).RefuseIfDryRun(out string dryRun))
            {
                Write(dryRun);
                return new CadUiRequestEventArgs(name, document, payload);
            }

            // The fields of a drawing about to be plotted are evaluated again where FIELDEVAL has the plot bit.
            if (name == "-PLOT" && document != null)
            {
                document.UpdateFields(CadFieldContexts.Plot, CadCommands.VariableLookup(this));
            }

            var args = new CadUiRequestEventArgs(name, document, payload);

            if (!AtTheScreen && DialogsWithPrompts.Contains(name))
            {
                return args;
            }

            // The INSERT a block tool of a palette starts is answered from the tool, not shown the Blocks palette.
            if (AnswersToolInsert(name, payload))
            {
                args.Handled = true;
                return args;
            }

            UiRequested?.Invoke(this, args);
            return args;
        }

        /// <summary>Forgets the objects "Select objects:" gathered and the clicks that picked them.</summary>
        private void ClearGathering()
        {
            _gathered.Clear();
            _pickOrder.Clear();
            _clicks.Clear();
            _how.Clear();
            _whole.Clear();
            _windows.Clear();
            _unwindowed.Clear();
            _crossingPolygons.Clear();
            _firstNotCrossing.Clear();
            _gatherPicks = 0;
            _pickAdd0Replaced = null;
            _pointPicked = false;
        }

        /// <summary>The echo of the word a tool's hook is looking at, written before what the hook makes the line say.</summary>
        private string _wordEcho;

        /// <summary>Writes the line of the word a tool's hook looks at, once.</summary>
        internal void EchoWord()
        {
            Echo(_wordEcho);
            _wordEcho = null;
        }

        /// <summary>Refuses the word a tool's hook looked at, as any word that names nothing.</summary>
        internal void RefuseWord() => InvalidSelection(null);

        /// <summary>Shows the prompt again after a tool's hook took a word.</summary>
        internal void WordTaken() => Changed();

        /// <summary>Adds the objects a tool gives at a word typed, and says how many: "8 found".</summary>
        /// <param name="handles">The objects.</param>
        /// <param name="how">How each is said to be taken.</param>
        internal void AddChosen(IReadOnlyList<string> handles, Func<string, CadSelectionHow> how) =>
            Gather(new List<string>(handles), false, how: how);

        /// <summary>
        /// Gives up what "Select objects:" gathered, as where a tool's handler throws; the Previous selection stays as it was
        /// (AutoCAD 2021).
        /// </summary>
        internal void LeaveSelection()
        {
            ClearGathering();
            ResetOptions();
            Answer(CadInput.Nothing, null, null);
        }

        /// <summary>
        /// The end of "Select objects:": the objects gathered answer it, kept for Previous. <paramref name="silent"/> writes no echo
        /// of the end, as the one pick or window of <c>ssget</c> with <c>:S</c> ends the selection with nothing written after it.
        /// </summary>
        private void EndSelection(bool silent = false)
        {
            // With a tool's duplicates, AutoCAD 2021 gives nothing where Undo left no object selected, else every entry.
            if (Asking?.Duplicates == true)
            {
                if (_gathered.Count == 0)
                {
                    _pickOrder.Clear();
                }
                else
                {
                    _gathered.UnionWith(_pickOrder);
                }
            }

            var handles = new List<string>(_gathered);
            var pickOrder = new List<string>(_pickOrder);
            List<KeyValuePair<string, GeoPoint2>> clicks = _clicks.FindAll(p =>
                _gathered.Contains(p.Key) && !_whole.Contains(p.Key)
            );
            var windows = new List<Tuple<string, DisplayBox, bool>>();
            var crossingBoxes = new List<DisplayBox>();
            var seenCrossingBoxes = new HashSet<SelectionBox>();

            foreach (KeyValuePair<string, SelectionBox> entry in _windows)
            {
                if (!_gathered.Contains(entry.Key))
                {
                    continue;
                }

                if (!_unwindowed.Contains(entry.Key))
                {
                    windows.Add(Tuple.Create(entry.Key, entry.Value.Box, entry.Value.Crossing));
                }

                if (entry.Value.Crossing && seenCrossingBoxes.Add(entry.Value))
                {
                    crossingBoxes.Add(entry.Value.Box);
                }
            }

            var crossingPolygons = new List<IReadOnlyList<GeoPoint2>>();
            var seenCrossingPolygons = new HashSet<IReadOnlyList<GeoPoint2>>();

            foreach (Tuple<string, IReadOnlyList<GeoPoint2>> p in _crossingPolygons)
            {
                if (_gathered.Contains(p.Item1) && seenCrossingPolygons.Add(p.Item2))
                {
                    crossingPolygons.Add(p.Item2);
                }
            }

            var wholeByFirstPick = new List<string>();

            foreach (string handle in _firstNotCrossing)
            {
                if (_gathered.Contains(handle))
                {
                    wholeByFirstPick.Add(handle);
                }
            }
            string echo = silent ? null : Prompt.Text;
            Dictionary<string, CadSelectionHow> how = TakeHow();
            ClearGathering();

            // Previous gives the set in the order it was made, as AutoCAD's does: a window's objects newest first.
            RememberSelection(pickOrder.Count == handles.Count ? pickOrder : handles, how);
            ResetOptions();
            Answer(
                new CadInput(CadInputKind.Selection, default, 0.0, null, handles)
                {
                    Clicks = clicks,
                    Windows = windows,
                    CrossingBoxes = crossingBoxes,
                    CrossingPolygons = crossingPolygons,
                    WholeByFirstPick = wholeByFirstPick,
                    PickOrder = pickOrder,
                },
                echo,
                null
            );
        }

        /// <summary>
        /// Gets, while <see cref="CadPrompt.AfterFound"/> runs for a prompt that leaves locked objects out, how many of the
        /// objects just found lie on a locked layer; null at other times.
        /// </summary>
        internal int? LockedAmongFound { get; private set; }

        /// <summary>
        /// Ends a "Select objects:" whose objects are gathered, without another Enter, as GROUP does once it is named: the objects,
        /// kept for Previous; empty where none is gathered, the selection then going on.
        /// </summary>
        internal IReadOnlyList<string> TakeGathered()
        {
            var handles = new List<string>(_gathered);

            if (handles.Count > 0)
            {
                RememberSelection(_pickOrder.Count == handles.Count ? _pickOrder : handles, TakeHow());
                ClearGathering();
            }

            return handles;
        }

        /// <summary>
        /// Adds objects to those gathered, "2 found (1 duplicate), 1 group, 3 total", or takes them out, "1 found, 1 removed, 2 total";
        /// the change kept for Undo. With SIngle, the first objects added end the selection.
        /// </summary>
        private bool Gather(
            List<string> handles,
            bool remove,
            int groupCount = 0,
            int selectedPrefix = 0,
            Func<string, CadSelectionHow> how = null
        )
        {
            bool hit = handles.Count > 0;

            // An interactive ssget with a filter counts only the objects that match it; a command selection prompt with
            // FiltersSelection (such as DIMBREAK Multiple's "Select dimensions:") likewise drops unlocked non-matching
            // objects before "N found", keeping locked-layer objects for AfterFound ("1 was on a locked layer.") as
            // AutoCAD 2021 does.
            LispAsk asking = Asking;

            if (!remove && asking?.Accepts != null)
            {
                handles = handles.FindAll(h => asking.Accepts(h));
            }
            else if (!remove && Prompt != null && Prompt.FiltersSelection && Prompt.EntityFilter != null)
            {
                Func<string, bool> held = Prompt.AfterFound != null ? Document.RefEditLockTest() : null;
                handles = handles.FindAll(h =>
                {
                    DxfEntity entity = Document.FindEntity(h);
                    return entity != null
                        && (
                            Prompt.EntityFilter(entity)
                            || (
                                Prompt.AfterFound != null
                                && CadCommandContext.IsOnLockedLayer(Document, entity, h, held)
                            )
                        );
                });
            }

            // With :L the objects on a locked layer are found, and said to be, but not taken: AutoCAD 2021 (console, l2p pb).
            int found = handles.Count;
            int locked = 0;
            int elsewhere = 0;

            if (!remove && asking?.Locked != null)
            {
                List<string> open = handles.FindAll(h => !asking.Locked(h));
                locked = handles.Count - open.Count;
                handles = open;
            }

            if (!remove && asking?.Elsewhere != null)
            {
                List<string> here = handles.FindAll(h => !asking.Elsewhere(h));
                elsewhere = handles.Count - here.Count;
                handles = here;
            }

            // A tool's handlers are offered what would change the set, as AutoCAD 2021 offers it: not what is in it already (but
            // with duplicates), and, taking out, only what is in it. What they take out of what is added is said to be.
            int filtered = 0;

            if (asking?.Offered != null)
            {
                ICollection<string> held = asking.Duplicates
                    ? new HashSet<string>(_pickOrder, StringComparer.OrdinalIgnoreCase)
                    : (ICollection<string>)_gathered;
                List<string> offered =
                    remove ? handles.FindAll(held.Contains)
                    : asking.Duplicates ? handles
                    : handles.FindAll(h => !held.Contains(h));
                List<string> kept = asking.Offered(remove, offered, _pickOrder.ToArray(), h =>
                    how?.Invoke(h) ?? HowOf(_how, h)
                );

                if (asking.Abandoned)
                {
                    LeaveSelection();
                    return true;
                }

                // Most handlers change nothing, and then nothing is to be worked out.
                if (!kept.SequenceEqual(offered))
                {
                    var keeps = new HashSet<string>(kept, StringComparer.OrdinalIgnoreCase);
                    var offers = new HashSet<string>(offered, StringComparer.OrdinalIgnoreCase);
                    filtered = remove ? 0 : offered.FindAll(h => !keeps.Contains(h)).Count;
                    handles = handles.FindAll(h => !offers.Contains(h) || keeps.Contains(h));
                    handles.AddRange(kept.Where(h => !offers.Contains(h)));
                }
            }

            List<string> beforeFilter = !remove && Prompt?.FilterFound != null ? new List<string>(handles) : null;
            List<string> deferredFilter = null;

            if (beforeFilter != null)
            {
                deferredFilter = handles;

                try
                {
                    handles = Prompt.FilterFound(new List<string>(handles));
                }
                catch (OperationCanceledException exception)
                {
                    // A filter that works each object out, as EXPLODE's, heard Esc: the command ends here.
                    Fail(exception);
                    return true;
                }
            }

            // The one pick or window of ssget with :S ends the selection, and it writes neither "found" nor the end; an object the
            // filter refuses, or a window that finds nothing, is the one all the same, and the end is nil (AutoCAD 2021, fp3 a9).
            bool asksSingle = !remove && IsAsked(Prompt) && asking != null && asking.Single;
            bool quiet = asksSingle;

            // With PICKADD 0 an option that finds nothing counts too: the next says ", N total" (AutoCAD 2021, ss3).
            bool counts = hit || Document.PickAdd == 0;
            bool totalled = counts && _gatherPicks > 0;

            if (counts)
            {
                _gatherPicks++;
            }

            bool addingToGroup = !remove && Prompt != null && !Prompt.RemovesFromGroup && Prompt.GroupMembers != null;
            int duplicates = 0;
            var changed = new List<string>();

            // The commands that say "1 was on a locked layer." leave it out of the set as it is picked, so the total does not
            // count it (ss3). The objects are tested here, once, and AfterFound is told how many there were.
            List<string> onLocked = null;

            if (!remove && Prompt != null && Prompt.LeavesOutLocked)
            {
                Func<string, bool> held = Document.RefEditLockTest();
                onLocked = (deferredFilter ?? handles).FindAll(h =>
                    CadCommandContext.IsOnLockedLayer(Document, Document.FindEntity(h), h, held)
                );
            }

            HashSet<string> leftOut =
                onLocked?.Count > 0 ? new HashSet<string>(onLocked, StringComparer.OrdinalIgnoreCase) : null;
            HashSet<string> met = leftOut == null ? null : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // With duplicates the set is a list: the entries added to it or taken out of it are what Undo takes back.
            List<string> entries = asking?.Duplicates == true ? new List<string>() : null;

            bool takingEntries = remove && entries != null;

            if (takingEntries)
            {
                // One of an object's entries goes, and the object stays while another is left (AutoCAD 2021).
                entries.AddRange(TakeEntries(handles));
                var left = new HashSet<string>(_pickOrder, StringComparer.OrdinalIgnoreCase);
                changed.AddRange(entries.Where(h => !left.Contains(h) && _gathered.Remove(h)));
            }

            foreach (string handle in takingEntries ? new List<string>() : handles)
            {
                if (addingToGroup && Prompt.GroupMembers.Contains(handle))
                {
                    duplicates++;
                }
                else if (leftOut != null && leftOut.Contains(handle) && !_gathered.Contains(handle))
                {
                    // Recorded for Undo, as AutoCAD records the pick, and never taken.
                    if (met.Add(handle))
                    {
                        changed.Add(handle);
                    }
                    else
                    {
                        duplicates++;
                    }
                }
                else if (remove ? _gathered.Remove(handle) : _gathered.Add(handle))
                {
                    changed.Add(handle);

                    if (!remove)
                    {
                        _pickOrder.Add(handle);
                        RecordHow(handle, how?.Invoke(handle));
                        entries?.Add(handle);
                    }
                }
                else if (!remove)
                {
                    duplicates++;

                    if (entries != null)
                    {
                        _pickOrder.Add(handle);
                        entries.Add(handle);
                    }
                }
            }

            if (remove)
            {
                ForgetGathered(changed);
            }

            List<string> stepped = entries ?? changed;

            List<string> replaced = _pickAdd0Replaced;
            _pickAdd0Replaced = null;

            // A pick of duplicates alone is a step of Undo too, one that changes nothing, and so is taking out what is not in
            // the set (AutoCAD 2021, c52).
            if (
                stepped.Count > 0
                || (replaced != null && replaced.Count > 0)
                || (remove ? handles.Count > 0 : duplicates > 0)
            )
            {
                _steps.Add(
                    new KeyValuePair<List<string>, List<string>>(
                        remove ? new List<string>() : stepped,
                        remove ? stepped : (replaced ?? new List<string>())
                    )
                );
            }

            // Multiple says how many points it took only where they found something: two points on nothing are "0 found"
            // (AutoCAD 2021, ms1 m1b), three points of which one is on an object "3 selected, 1 found" (m1b, case 4); with
            // PICKADD 0 the points are said all the same (c52).
            string filteredText = null;
            string foundText = CadCommandContext.Found(found);

            if (selectedPrefix > 0 && (found > 0 || Document.PickAdd == 0))
            {
                foundText = AndSay(CadTexts.Format("cmd.common.selected", selectedPrefix), foundText);
            }

            if (Prompt != null && Prompt.RemovesFromGroup)
            {
                if (found > 0)
                {
                    foundText = AndSay(
                        foundText,
                        changed.Count > 0
                            ? CadTexts.Format("cmd.common.removed", changed.Count)
                            : CadTexts.Get("cmd.common.unable-to-remove")
                    );

                    if (totalled && Prompt.GroupMembers != null)
                    {
                        int remaining = Math.Max(0, Prompt.GroupMembers.Count - _gathered.Count);
                        foundText = AndSay(foundText, Total(remaining));
                    }
                }
            }
            else if (addingToGroup)
            {
                if (duplicates > 0)
                {
                    foundText = CadTexts.Join(foundText, " ", CadTexts.Format("cmd.common.duplicate", duplicates));
                }

                if (groupCount > 0)
                {
                    foundText = AndSay(foundText, CadTexts.Plural("cmd.common.groups", groupCount));
                }

                if (totalled)
                {
                    foundText = AndSay(foundText, Total(Prompt.GroupMembers.Count + _gathered.Count));
                }
            }
            else if (remove)
            {
                if (stepped.Count > 0)
                {
                    foundText = AndSay(foundText, CadTexts.Format("cmd.common.removed", stepped.Count));
                }

                if (groupCount > 0)
                {
                    foundText = AndSay(foundText, CadTexts.Plural("cmd.common.groups", groupCount));
                }

                if (totalled)
                {
                    foundText = AndSay(
                        foundText,
                        Total(asking?.Duplicates == true ? _pickOrder.Count : _gathered.Count)
                    );
                }
            }
            else
            {
                if (duplicates > 0)
                {
                    foundText = CadTexts.Join(foundText, " ", CadTexts.Format("cmd.common.duplicate", duplicates));
                }

                // Where a tool's handler took some out, the groups and the total are said after that, on a line of its own.
                string said = filtered > 0 ? CadTexts.Plural("cmd.common.filtered-out", filtered) : foundText;

                if (groupCount > 0)
                {
                    said = AndSay(said, CadTexts.Plural("cmd.common.groups", groupCount));
                }

                if (totalled)
                {
                    // Duplicates that are kept count too: "11 found (1 duplicate), 12 total".
                    said = AndSay(said, Total(asking?.Duplicates == true ? _pickOrder.Count : _gathered.Count));
                }

                if (filtered > 0)
                {
                    filteredText = said;
                }
                else
                {
                    foundText = said;
                }
            }

            if (!quiet)
            {
                _saidFound = true;
                Write(foundText);
            }

            if (filteredText != null)
            {
                Write(filteredText);
            }

            if (locked > 0)
            {
                Write(CadCommandContext.LockedLine(locked));
            }

            if (elsewhere > 0)
            {
                Write(CadTexts.Plural("cmd.common.not-in-current-space", elsewhere));
            }

            // A command's selection says the objects on a locked layer here, right after "found", as AutoCAD 2021 says them; the
            // :L of an interactive ssget is said above.
            if (!remove)
            {
                LockedAmongFound = onLocked?.Count;
                try
                {
                    Prompt?.AfterFound?.Invoke(deferredFilter ?? handles);
                }
                catch (OperationCanceledException exception)
                {
                    // Work done as objects are found, as MATCHPROP's, heard Esc: the command ends here.
                    Fail(exception);
                    return true;
                }
                finally
                {
                    LockedAmongFound = null;
                }
            }

            if (
                _single
                && !remove
                && (found > 0 || asksSingle)
                && Prompt != null
                && Prompt.Kind == CadPromptKind.Selection
            )
            {
                // AutoCAD 2021 writes no "Select objects:" line after what SIngle found.
                EndSelection(true);
                return true;
            }

            Changed();
            return found > 0;
        }

        /// <summary>
        /// Answers a prompt for a point, a distance or an angle with a point: a distance or an angle measured from the prompt's
        /// base point, or with none the first of two points (<see cref="StartSecondPoint"/>). With no echo the history is left as it is, as for the point a modifier (FROM, M2P) gives.
        /// </summary>
        private bool AnswerPoint(
            GeoPoint2 point,
            string echo,
            bool control = false,
            double? typedZ = null,
            bool typed = false,
            bool shift = false
        )
        {
            if (Prompt.Kind != CadPromptKind.Point && !WatchTaken(ref point, typed))
            {
                return false;
            }

            switch (Prompt.Kind)
            {
                case CadPromptKind.Point:
                    return Answer(
                        new CadInput(CadInputKind.Point, point, 0.0, null, null)
                        {
                            Control = control,
                            Shift = shift,
                            Snap = _snapFed,
                            TypedZ = typedZ,
                            IsTypedPoint = typed,
                        },
                        echo,
                        point
                    );
                case CadPromptKind.Distance:
                    double pickedZ = CadCommands.PointElevation(
                        this,
                        new CadInput(CadInputKind.Point, point, 0.0, null, null) { Snap = _snapFed, TypedZ = typedZ }
                    );

                    if (Prompt.BasePoint == null)
                    {
                        return StartSecondPoint(point, echo, pickedZ);
                    }

                    return AnswerDistance(
                        MeasuredDistance(
                            Prompt,
                            Prompt.BasePoint.Value,
                            Prompt.BasePointZ ?? CadCommands.DrawingElevation(this),
                            point,
                            pickedZ
                        ),
                        point,
                        null,
                        echo,
                        point,
                        control
                    );
                default:
                    if (Prompt.BasePoint == null)
                    {
                        return StartSecondPoint(point, echo);
                    }

                    GeoVector2 way = point - Prompt.BasePoint.Value;
                    return AnswerAngle(PickedAngle(Prompt, way), point, null, echo, point, control);
            }
        }

        /// <summary>
        /// Answers a distance prompt with a typed or measured distance, refusing values that break
        /// <see cref="CadPrompt.NumberFlags"/> with AutoCAD 2021's wording.
        /// </summary>
        private bool AnswerDistance(
            double distance,
            GeoPoint2 point,
            string text,
            string echo,
            GeoPoint2? recentPoint,
            bool control = false
        )
        {
            if (!Guard.IsFinite(distance))
            {
                return Invalid(Refused(Prompt), echo);
            }

            string refusal = CadPrompt.NumberRefusal(Prompt.NumberFlags, distance);

            if (refusal != null)
            {
                return Invalid(refusal, echo);
            }

            return Answer(
                new CadInput(CadInputKind.Number, point, distance, text, null) { Control = control },
                echo,
                recentPoint
            );
        }

        /// <summary>
        /// Answers an angle prompt with a typed or measured angle, refusing values whose normalized angle breaks
        /// <see cref="CadPrompt.NumberFlags"/> with AutoCAD 2021's wording.
        /// </summary>
        private bool AnswerAngle(
            double radians,
            GeoPoint2 point,
            string text,
            string echo,
            GeoPoint2? recentPoint,
            bool control = false
        )
        {
            if (Prompt.NumberFlags != 0)
            {
                string refusal = CadPrompt.NumberRefusal(Prompt.NumberFlags, MeasuredAngle(Prompt, radians, text));

                if (refusal != null)
                {
                    return Invalid(refusal, echo);
                }
            }

            return Answer(
                new CadInput(CadInputKind.Number, point, radians, text, null)
                {
                    Control = control,
                    IsPickedAt = recentPoint.HasValue,
                },
                echo,
                recentPoint
            );
        }

        /// <summary>Gets whether a vector between two points is one whose components and length are numbers (the difference of two coordinates overflows where the points lie 1.8e308 or more apart, as -1e308 and 1e308 do).</summary>
        private static bool IsMeasurable(GeoVector2 way) =>
            Guard.IsFinite(way.X) && Guard.IsFinite(way.Y) && Guard.IsFinite(way.Length);

        private bool Answer(CadInput input, string echo, GeoPoint2? point)
        {
            // A tool's PointFilter and PointMonitor are told of every point taken, typed or picked, and may move it.
            if (input.Kind == CadInputKind.Point && CadPointWatch.Current != null)
            {
                GeoPoint2 taken = input.Point;

                if (!WatchTaken(ref taken, input.Text != null || input.IsTypedPoint))
                {
                    return false;
                }

                point = point.HasValue ? taken : point;
                input.Point = taken;
            }

            if (_fieldsRelative.HasValue && input.IsPoint)
            {
                input.IsTypedPoint = true;
                input.IsTypedRelative = _fieldsRelative.Value;
            }

            // A second point so far from the first that the distance between them is no number (-1e308,0 to 1e308,0) gives what
            // asks nothing to measure: refused as a distance that is none, and the pair restarted.
            if (
                _secondFor != null
                && _secondFrom.HasValue
                && _modifiers.Count == 0
                && input.IsPoint
                && !IsMeasurable(input.Point - _secondFrom.Value)
            )
            {
                return RestartSecondPoint(Refused(_secondFor), echo);
            }

            // A second-point prompt whose outer prompt restricts zero/negative numbers refuses a point whose measured
            // distance or angle breaks those bits and restarts the pair with the first point cleared.
            if (
                _secondFor != null
                && _secondFrom.HasValue
                && _secondFor.NumberFlags != 0
                && _modifiers.Count == 0
                && input.IsPoint
            )
            {
                GeoVector2 way = input.Point - _secondFrom.Value;
                double measured =
                    _secondFor.Kind == CadPromptKind.Angle
                        ? MeasuredAngle(_secondFor, PickedAngle(_secondFor, way))
                        : MeasuredDistance(
                            _secondFor,
                            _secondFrom.Value,
                            _secondFromZ,
                            input.Point,
                            CadCommands.PointElevation(this, input)
                        );
                string refusal = CadPrompt.NumberRefusal(_secondFor.NumberFlags, measured);

                if (refusal != null)
                {
                    return RestartSecondPoint(refusal, echo);
                }
            }

            // "Specify second point:" of a distance or an angle given by two points hands the prompt that asked its answer.
            if (_secondFor != null && _modifiers.Count == 0)
            {
                StageRecent(input, point);
                return TakeSecondPoint(input, echo);
            }

            // LIMCHECK 1 refuses a point outside the limits, as AutoCAD does at a prompt of a command that draws.
            if (
                input.IsPoint
                && point.HasValue
                && Prompt.Kind == CadPromptKind.Point
                && !Prompt.Tracks
                && _modifiers.Count == 0
                && CadLimits.Refuses(this, point.Value)
            )
            {
                return Invalid(CadLimits.Outside, echo);
            }

            // The points a prompt that follows the cursor takes are not written, as AutoCAD writes none of the path.
            if (
                echo != null
                && !(Prompt.Tracks && input.IsPoint)
                && !(Prompt.Unwritten && echo == Prompt.Text)
                && !Prompt.WithoutHistoryLine
            )
            {
                Write(echo);
            }

            if (point.HasValue)
            {
                GeoPoint2 before = CurveFrom;
                LastPoint = point.Value;
                LastPointZ = CadCommands.PointElevation(this, input);

                if (input.Snap?.DeferredSnap != null)
                {
                    _beforeDeferred = before;
                }
            }

            AngleOverride = null;

            // The prompt of a point modifier (Base point:, First point of mid:) takes the answer in place of the command.
            if (_modifiers.Count > 0)
            {
                RememberAnswer(input, point);
                return TakeModifierInput(input);
            }

            StageRecent(input, point);
            _trackPoints.Clear();

            if (input.IsPoint && point.HasValue)
            {
                _context.PointHeights.Add(new GeoPoint3(point.Value.X, point.Value.Y, LastPointZ));
            }

            _context.Input = input;
            Advance();
            return true;
        }

        // The prompt waiting for clarification after an ambiguous initget keyword prefix ("Ambiguous response, please clarify...").
        private CadPrompt _clarifyFor;

        /// <summary>Gets whether the current prompt for text evaluates a "(" or "!" typed at it as AutoLISP: TEXTEVAL is non-zero and the prompt is not one that takes its text as typed.</summary>
        private bool EvaluatesTypedText => IsTextEvalEnabled && Prompt != null && !Prompt.TakesTextLiterally;

        /// <summary>Gets whether TEXTEVAL is non-zero (evaluating Lisp expressions typed at string prompts).</summary>
        private bool IsTextEvalEnabled =>
            Remembered.TryGetValue(CadCommands.TextEvalKey, out double textEval) && textEval != 0.0;

        /// <summary>
        /// Whether <paramref name="typed"/> parses directly as a value for the active prompt so an ambiguous prefix of
        /// numeric <c>initget</c> keywords (such as <c>(initget "10 12")</c> with <c>1</c>) takes the value instead of
        /// opening <c>"Ambiguous response, please clarify..."</c>.
        /// </summary>
        private bool IsValueOverAmbiguousKeyword(string typed)
        {
            if (
                ReferenceEquals(Prompt, _lispAskPrompt)
                && _lispAsk != null
                && (_lispAsk.Kind == LispAskKind.Integer || _lispAsk.Kind == LispAskKind.Real)
            )
            {
                return TryLispNumber(_lispAsk, typed, out _);
            }

            switch (Prompt.Kind)
            {
                case CadPromptKind.Distance:
                    return TryLength(typed, out _);
                case CadPromptKind.Angle:
                    return TryAngle(typed, Prompt, out _);
                case CadPromptKind.Point:
                    return TryPoint(typed, out _) || TryDirectDistance(typed, out _, out _);
                default:
                    return false;
            }
        }

        // Whether the point asked for is a tool's, whose question may take any text.
        private bool AsksToolsPoint => Prompt.IsAskedByCode && Prompt.Kind == CadPromptKind.Point;

        /// <summary>
        /// Whether <paramref name="typed"/> is a direct-distance length at the active point prompt, returning the origin
        /// it is measured from (<see cref="CadPrompt.BasePoint"/> or <see cref="LastPoint"/> when
        /// <see cref="CadPrompt.FromLastPoint"/> is set) and the parsed distance.
        /// </summary>
        private bool TryDirectDistance(string typed, out GeoPoint2 from, out double distance)
        {
            // With no base point, SETVAR's point and AutoLISP getpoint take a number as a distance from the last point,
            // as AutoCAD 2021 does. A number AutoLISP's command gives is a distance too where there is a cursor, at the
            // first point as well; with none it is no point (q2: a console where nothing was zoomed), and where it may be a
            // value of the prompt's own (a scale, a height) it stays one. initget bit 128 on getpoint/getcorner also takes
            // a plain number as arbitrary text, and so does a tool's point question that takes any.
            bool argument = _lispFeeding && (Cursor == null || Prompt.AcceptsText);
            GeoPoint2? measured = Prompt.BasePoint
                ?? (Prompt.FromLastPoint || _lispFeeding ? LastPoint : (GeoPoint2?)null);

            if (
                !argument
                && !(Prompt.AcceptsText && (ReferenceEquals(Prompt, _lispAskPrompt) || AsksToolsPoint))
                && measured != null
                && TryLength(typed, out distance)
            )
            {
                from = measured.Value;
                return true;
            }

            from = default;
            distance = 0.0;
            return false;
        }

        /// <summary>Enters AutoCAD 2021's ambiguous-keyword clarification prompt ("A or B? ").</summary>
        private bool StartClarify(IReadOnlyList<string> candidates, string echo)
        {
            if (echo != null)
            {
                Write(echo);
            }

            Write(CadTexts.Get("cmd.command-session.ambiguous-response-please-clarify"));
            _clarifyFor = _clarifyFor ?? Prompt;

            var labels = new List<string>(candidates.Count);

            for (int i = 0; i < candidates.Count; i++)
            {
                string item = candidates[i];
                string display = null;

                if (
                    _lispAsk?.KeywordMap != null
                    && _lispAsk.KeywordMap.TryGetValue(item, out string mapped)
                    && mapped.Length > 0
                )
                {
                    display = mapped;
                }
                else
                {
                    display = item.Length > 1 && item[0] == '_' ? item.Substring(1) : item;
                }

                labels.Add(display);
            }

            string choices = null;

            foreach (string label in labels)
            {
                choices =
                    choices == null
                        ? label
                        : CadTexts.Join(CadTexts.Join(choices, " ", CadTexts.Get("cmd.common.or")), " ", label);
            }

            Prompt = CadPrompt.ForKeyword(CadTexts.Join(choices, "? "), Array.Empty<string>()).AsRaw();
            Changed();
            return true;
        }

        /// <summary>Handles a typed answer at the ambiguous-keyword clarification prompt.</summary>
        private bool AnswerClarify(string typed)
        {
            string echo = _refeeding ? null : Prompt.Echo(typed);
            CadPrompt outer = _clarifyFor;

            if (outer.Kind == CadPromptKind.Selection)
            {
                return ClarifySelection(typed, echo);
            }

            string keyword = outer.MatchKeyword(typed, out IReadOnlyList<string> ambiguous);

            if (keyword != null)
            {
                _clarifyFor = null;
                Prompt = outer;
                return Answer(
                    new CadInput(CadInputKind.Keyword, default, 0.0, keyword, null) { Typed = typed },
                    echo,
                    null
                );
            }

            if (ambiguous != null)
            {
                return StartClarify(ambiguous, echo);
            }

            _clarifyFor = null;
            Prompt = outer;
            return Invalid(CadTexts.Get("cmd.common.invalid-option"), echo);
        }

        /// <summary>
        /// The answer to "ALL or AUto?" of <c>(ssget ":S")</c>, or to a command's "SIngle or SUbobject?": any option of the
        /// list is taken, one that starts two asks again, and anything else, a point too, is an invalid selection back at
        /// "Select objects:" (AutoCAD 2021, ss1 c1 to c22 and ss3).
        /// </summary>
        private bool ClarifySelection(string typed, string echo)
        {
            Prompt = _clarifyFor;
            _clarifyFor = null;
            string option = (SingleAsk ? SingleOptions : Options).MatchKeyword(
                typed,
                out IReadOnlyList<string> several
            );

            if (several != null)
            {
                return StartClarify(several, echo);
            }

            return option != null ? SelectOption(option, echo) : InvalidSelection(echo);
        }

        /// <summary>The words a prompt for a point says to what is no point: its own, "Point or option keyword required." where it has options, else "Invalid point.".</summary>
        private string PointRefusal() =>
            Prompt.Refusal
            ?? (
                Prompt.Keywords.Count > 0
                    ? CadTexts.Get("cmd.common.point-or-option")
                    : CadTexts.Get("cmd.common.invalid-point")
            );

        /// <summary>The words the current prompt says to text it cannot take: those of a point, an option keyword, or a distance or angle.</summary>
        private string RefusalFor() =>
            Prompt.Kind == CadPromptKind.Point ? PointRefusal()
            : Prompt.Kind == CadPromptKind.Keyword ? (Prompt.Refusal ?? CadTexts.Get("cmd.common.invalid-option"))
            : Refused(Prompt);

        private bool Invalid(string message, string echo = null)
        {
            if (echo != null)
            {
                Write(echo);
            }

            if (!string.IsNullOrEmpty(message))
            {
                Write(message);
            }

            Changed();
            return false;
        }

        private void Advance()
        {
            _ownerThread = Environment.CurrentManagedThreadId;

            // The prompt still set is the one this answers, unless the body is just starting.
            bool starting = _firstAdvance;
            _firstAdvance = false;

            if (!starting && Prompt != null && _context != null)
            {
                RaisePrompted(Prompt, _context.Input);
            }

            IEnumerator<CadPrompt> advancing = _body;
            PendingRecent pending = TakePendingRecent();
            bool wasWatching = _watchingRefusal;
            bool wasRefused = _stepRefused;
            _watchingRefusal = pending != null || _scriptFeeding;
            _stepRefused = false;
            bool more;
            bool refused = false;

            try
            {
                more = MoveNextWatched(advancing);
            }
            catch (Exception exception)
            {
                if (ReferenceEquals(advancing, _retiredBody))
                {
                    _retiredBody = null;
                    GeometryHelperLog.Warn("CadCommandSession: the wait of a routine failed.", exception);
                    return;
                }

                Fail(exception);
                return;
            }
            finally
            {
                refused = _stepRefused;
                _watchingRefusal = wasWatching;
                _stepRefused = wasRefused;

                if (_scriptFeeding && refused)
                {
                    _scriptStepRefused = true;
                }
            }

            if (pending != null && !refused)
            {
                RememberAnswer(pending);
            }

            // The wait of a routine that ran a command meanwhile gave its place to that command: nothing is left to do for it.
            if (ReferenceEquals(advancing, _retiredBody))
            {
                _retiredBody = null;
                PumpScript();
                return;
            }

            if (!more)
            {
                Finish(CadCommandOutcome.Completed);
                return;
            }

            Prompt = _body.Current
                ?? throw new InvalidOperationException("The command " + Current.Name + " asked a null prompt."); // not translated: for programmers

            if (
                Prompt.BasePoint.HasValue
                && !Prompt.BasePointZ.HasValue
                && (Prompt.BasePoint.Value - LastPoint).Length <= Tolerance.EqualPoint
            )
            {
                Prompt.FromZ(LastPointZ);
            }

            // PER and TAN at a point prompt with nothing to draw them from are drawn from the last point, as AutoCAD 2021 draws
            // them at RECTANG's first corner; not where the prompt takes the object to work the point out later.
            if (
                Prompt.Kind == CadPromptKind.Point
                && !Prompt.BasePoint.HasValue
                && (!Prompt.SnapFrom.HasValue || Prompt.SnapsFromLastPoint)
                && !Prompt.SupportsDeferredSnap
                && Prompt.DeferredFrom == null
                && !Prompt.TouchesOnly
                && !Prompt.NoSnapFromLastPoint
            )
            {
                Prompt.SnapFromLastPoint(LastPoint);
            }

            _repeatAsked = true;

            // A transparent command's prompts are written after ">>", as AutoCAD's; a form of AutoLISP typed at a prompt asks without them.
            if (_suspended.Count > 0 && !_suspended.Peek().Silent)
            {
                Prompt.Transparently();
            }

            if (
                (Prompt.Kind == CadPromptKind.Selection || Prompt.Kind == CadPromptKind.Entity)
                && _suspended.Count > 0
                && _suspended.Peek().TakeOuterGatheringClear()
            )
            {
                ClearGathering();
                _steps.Clear();
            }

            if (Prompt.Kind == CadPromptKind.Selection)
            {
                ResetOptions();
                Prompt.WatchGathering(() => _gathered.Count > 0);

                // A selection asked anew with nothing gathered counts afresh: GROUP, a pick, U, N and a name, and the next
                // pick says "1 found" alone (AutoCAD 2021, ss2 z grp).
                if (_gathered.Count == 0)
                {
                    _gatherPicks = 0;
                    _pointPicked = false;
                }

                // ssget with ":S": one pick or one window ends the selection.
                _single = Prompt.OneSelection || (IsAsked(Prompt) && Asking.Single);
            }

            RaisePrompting(Prompt);
            Changed();

            // The command a routine's PAUSE waits at asked its next prompt: the routine goes on with its next argument. A
            // tool's code still at work has asked nothing yet.
            if (
                _lispPause
                && !_pauseUntilEnd
                && _pauseCommand != null
                && ReferenceEquals(Current, _pauseCommand)
                && Prompt?.IsCodeAtWork != true
            )
            {
                ResumePause(CadCommandOutcome.Completed);
            }

            // The command a macro's backslash waits at asked its next prompt: the macro goes on with its next token.
            if (MacroWaitsAt(Current))
            {
                ResumeMacro();
            }

            if (_sentCommands.Count > 0)
            {
                TypeSentAtQuestion();
            }
        }

        private void Fail(Exception exception)
        {
            // A long work stopped by Esc ends its command as cancelled, what it had done taken back.
            // Such a command leaves the undo and the redo as they were: it makes no empty step, which would forget the redo.
            bool stopped = exception is OperationCanceledException;
            _stoppedWork = stopped;

            if (stopped)
            {
                Write(CadTexts.Get("cmd.common.cancel"));
            }
            else
            {
                GeometryHelperLog.Warn("CadCommandSession: the command " + Current.Name + " failed.", exception);
                Write(CadTexts.Format("cmd.command-session.error", exception.Message));
            }

            if (_grouped && !SharesGroup && Current?.KeepsWorkWhenItFails != true)
            {
                Document.CancelGroup();
                _grouped = false;
            }

            Finish(stopped ? CadCommandOutcome.Cancelled : CadCommandOutcome.Failed);
        }

        // Whether the command ending was a long work stopped by Esc, or one its window's dialog was left without doing.
        private bool _stoppedWork;

        /// <summary>
        /// Ends the command running as cancelled, leaving the undo and the redo as they were: what a window says where its
        /// dialog was cancelled, or the work it ran stopped, and nothing was done. Nothing outside a command.
        /// </summary>
        internal void LeaveNoStep() => _stoppedWork |= Current != null;

        // How many commands are ending: what a reactor sends from there is typed once the last one has ended.
        private int _finishing;

        private void Finish(CadCommandOutcome outcome)
        {
            _finishing++;

            try
            {
                FinishCommand(outcome);
            }
            finally
            {
                _finishing--;
            }

            // A routine that waited ends inside the command that asked for it: what it sent is typed once that command is over.
            if (_finishing == 0 && Current == null)
            {
                TypeSentCommands();
            }
        }

        private void FinishCommand(CadCommandOutcome outcome)
        {
            // A transparent command gives the prompt back to the command it interrupted.
            if (_suspended.Count > 0)
            {
                EndTransparent(outcome);
                return;
            }

            // The body ends first: what its finally blocks put back (ADDSELECTED's layer and colour) is part of the command's
            // step, not a change of its own after it, which a later U would undo.
            try
            {
                _body?.Dispose();
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "CadCommandSession: the command " + Current?.Name + " failed to end.",
                    exception
                );
            }

            // Every command that ends makes a step in AutoCAD 2021, an empty one where it changed nothing, and Esc makes it as well.
            // Not U, UNDO and REDO, which leave the list as it is; not a command that was refused as it started, which AutoCAD does
            // not take as run; not one that failed, whose group was taken back; not one that made steps of its own outside its group
            // (a dialog's, TEXTEDIT's), which are its steps; not one that opened or closed the Block Editor or a reference edit,
            // whose session's steps are one.
            bool stopped = _stoppedWork;
            _stoppedWork = false;

            if (stopped)
            {
                outcome = CadCommandOutcome.Cancelled;
                _commandStepRoutine = null;
            }

            string emptyStep = stopped ? null : StepWhenEmpty(outcome);

            // What the command leaves for its next run is part of its step. U, UNDO and REDO make none and record nothing.
            if ((_grouped || emptyStep != null) && _context?.KeptAtStart != null)
            {
                CadCommands.KeepKeptValues(_context, _context.KeptAtStart);
            }

            if (_grouped)
            {
                if (emptyStep != null)
                {
                    Document.EndCommandGroup(emptyStep);
                }
                else
                {
                    Document.EndGroup();
                }

                _grouped = false;
            }
            else if (emptyStep != null)
            {
                Document.CommitEmptyStep(emptyStep);
            }

            // A tool's command of NoUndoMarker is taken back with the step before it, as in AutoCAD 2021.
            if (
                Current?.NoUndoMarker == true
                && _stepBeforeCommand != null
                && Document.LastStep != null
                && !ReferenceEquals(Document.LastStep, _stepBeforeCommand)
            )
            {
                Document.LastStep.JoinsPrevious = true;
            }

            // A stopped work leaves a typed form's group open as it was, as it leaves the undo.
            if (!stopped)
            {
                JoinTypedFormsToCommand(outcome);
            }

            // Any completed command other than U/UNDO/REDO/MREDO clears pending redo, as AutoCAD 2021 does (ID, DIST, REGEN, ZOOM P);
            // one refused as it started (CHSPACE on the Model tab) was not run, and REDO still brings back what U took.
            if (
                outcome == CadCommandOutcome.Completed
                && !_startRefused
                && Current != null
                && !ReferenceEquals(Current, _lispCommand)
                // The implied window of the Command prompt is a selection, not a command: it leaves what REDO would bring back.
                && !ReferenceEquals(Current, _windowCommand)
                && !IsUndoCommand(Current.Name)
            )
            {
                Document.ForgetRedo();
            }

            // The command a routine ran ends: the next text of the routine starts after the Command prompt; where the command
            // was the one a PAUSE waited at, the routine goes on when the command is cleared away, below.
            bool resumes = _lispPause && _pauseCommand != null && ReferenceEquals(Current, _pauseCommand);

            if (_lispFeeding || (_lispStarted != null && ReferenceEquals(Current, _lispStarted)))
            {
                _lispStarted = null;
                _initDialogsRunning = false;
                _lispPrefix = CommandEchoOn ? CommandLead : null;
            }

            bool cleared =
                outcome == CadCommandOutcome.Completed
                && _context != null
                && _context.ClearsSelection
                && !_keepsSelection;
            _keepsSelection = false;
            CadCommand ended = Current;
            bool wasLispWait = ReferenceEquals(ended, _lispCommand);
            _body = null;
            _context = null;
            Current = null;
            Prompt = null;
            AngleOverride = null;
            SnapOverride = null;
            CustomSnapOverride = null;
            _modifiers.Clear();
            _trackPoints.Clear();
            DropSecondPoint();
            _clarifyFor = null;
            ClearGathering();
            ResetOptions();
            _windowCorner = null;
            _dragFrom = null;
            _dragTo = null;
            _pendingRecent = null;
            LastOutcome = outcome;

            if (cleared)
            {
                Document.Selection.Clear();
            }

            FlushDeferredLispNotices(wasLispWait ? CadTexts.Get("cmd.common.command") : null);
            Changed();
            RaiseCommandEnds(ended, outcome);
            RunQueuedScript(outcome);

            // MULTIPLE starts its command again each time it ends but by Esc, or by an error, or with nothing asked.
            string repeat = _repeat;

            if (repeat != null)
            {
                if (
                    outcome == CadCommandOutcome.Completed
                    && _repeatAsked
                    && Current == null
                    && ended?.NoMultiple != true
                )
                {
                    _repeatAsked = false;

                    if (!Start(repeat) || (Current == null && !IsLispWaiting))
                    {
                        _repeat = null;
                    }
                }
                else
                {
                    _repeat = null;
                }
            }

            if (resumes)
            {
                ResumePause(outcome);
            }

            MacroCommandEnded(ended, outcome);

            // The wait of a routine that this command carried ended with it: the routine is told now that nothing is left of it.
            RunLispCancel();
            EnterQuiescence();
        }

        /// <summary>
        /// The name of the empty undo step the command ending now makes where its group made none (<see cref="CadDocument.EndCommandGroup"/>);
        /// null where it makes none (see <see cref="Finish"/>).
        /// </summary>
        private string StepWhenEmpty(CadCommandOutcome outcome)
        {
            if (
                outcome == CadCommandOutcome.Failed
                || Current == null
                || _context == null
                || !_context.StepsWhenEmpty
                || _startRefused
                || !ReferenceEquals(Document.LastStep, _stepBeforeCommand)
                || !ReferenceEquals(Document.BlockEditor, _context.BlockEditorAtStart)
                || !ReferenceEquals(Document.RefEdit, _context.RefEditAtStart)
            )
            {
                return null;
            }

            return IsUndoCommand(Current.Name) ? null : Current.Name;
        }

        /// <summary>Whether a command name is one of U, UNDO, REDO and MREDO, which move along the undo list and leave it as it is: they make no step, and what a typed form does after them is as after the step that is last again.</summary>
        private static bool IsUndoCommand(string name) =>
            string.Equals(name, "U", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "UNDO", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "REDO", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "MREDO", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Makes the command running, MULTIPLE, start the command named again each time that one ends, until it is ended by Esc
        /// or by an error; called by MULTIPLE once it has the name, so that it ends and the repeating begins.
        /// </summary>
        /// <param name="name">The name of the command to repeat.</param>
        internal void Repeat(string name)
        {
            _repeat = name;
            _repeatAsked = true;
        }

        /// <summary>Gets whether the session is currently feeding lines of a script (<see cref="QueueScript"/>).</summary>
        internal bool IsScriptRunning => _scriptFeeding;

        /// <summary>Whether lines of a script wait to be read: SCRIPT has ended and the routine that ran it goes on (CMDACTIVE 4, AutoCAD 2021, c56).</summary>
        internal bool IsScriptPending => _script != null;

        /// <summary>
        /// Gets whether PAN and ZOOM may ask the window for real-time pan and zoom (<see cref="CadPrompt.Realtime"/>): a window
        /// shows the drawing, and the command was typed, or chosen from a menu or a ribbon, and not run by a script, by AutoLISP's
        /// <c>command</c> or by a program feeding the session, which get the two-point form, as AutoCAD 2021 gives them.
        /// </summary>
        internal bool CanRunRealtime =>
            View != null && !RunsForLisp && !_lispFeeding && !_scriptFeeding && !_programFeeding;

        /// <summary>Keeps the lines of a script for the end of the SCRIPT that read them, which feeds them then.</summary>
        internal void QueueScript(List<string> lines, string filePath = null)
        {
            _script = lines;
            _scriptIsResume = false;
            _pausedScript = null;
            _lastScriptLines = new List<string>(lines);
            // Kept rooted: a relative name would be read from the drawing's folder by RSCRIPT, and that folder changes when
            // the drawing is saved elsewhere.
            _lastScriptPath = string.IsNullOrEmpty(filePath) ? filePath : Path.GetFullPath(filePath);
        }

        /// <summary>
        /// Queues the current or most recently run script to restart from line 1 for <c>RSCRIPT</c>; returns false when no
        /// script has run yet in this session.
        /// </summary>
        internal bool QueueRepeatScript()
        {
            if (_lastScriptLines == null)
            {
                return false;
            }

            // The file is read again, as SCRIPT reads it, so an edit made to it between the two runs is seen.
            string[] read = string.IsNullOrEmpty(_lastScriptPath)
                ? null
                : CadCommands.ReadScriptLines(_lastScriptPath, out _);
            List<string> lines = read == null ? null : new List<string>(read);

            if (lines != null)
            {
                _lastScriptLines = new List<string>(lines);
            }

            _script = lines ?? new List<string>(_lastScriptLines);
            _scriptIsResume = false;
            _pausedScript = null;
            return true;
        }

        /// <summary>Queues the remaining lines of a paused script for <c>RESUME</c> / <c>'RESUME</c>; returns false when none is paused.</summary>
        internal bool QueueResumeScript()
        {
            if (_pausedScript == null || _pausedScript.Count == 0)
            {
                return false;
            }

            _script = _pausedScript;
            _pausedScript = null;
            _scriptIsResume = true;
            return true;
        }

        /// <summary>
        /// Feeds the lines SCRIPT, RSCRIPT or RESUME kept once that command ends completed; any other end drops them. Where
        /// SCRIPT or 'RESUME ran inside another command the lines go to the prompt that command is back at. A SCRIPT or RSCRIPT
        /// that ends while a script is being read replaces it, as AutoCAD's does: the lines of the one running that are left are
        /// not read, and the new one is read by the loop below, not from inside the line that called it, so that a script that
        /// calls itself nests no deeper each time. A chain of more than <see cref="ScriptChainLimit"/> scripts is stopped, with a message.
        /// </summary>
        private void RunQueuedScript(CadCommandOutcome outcome)
        {
            List<string> script = _script;
            bool isResume = _scriptIsResume;
            // The lines of a SCRIPT a routine's command ran are read once the routine is done (AutoCAD 2021, c52).
            if (script != null && outcome == CadCommandOutcome.Completed && _lispFeeding)
            {
                return;
            }

            _script = null;
            _scriptIsResume = false;

            if (script == null || outcome != CadCommandOutcome.Completed)
            {
                return;
            }

            if (_scriptFeeding)
            {
                if (!isResume)
                {
                    _scriptNext = script;
                }

                return;
            }

            // The session the lines are read in: this one, until OPEN, NEW or CLOSE of the script shows another drawing.
            CadCommandSession at = this;
            at._scriptFeeding = true;

            try
            {
                for (int ran = 1; script != null; ran++)
                {
                    at._scriptNext = null;
                    at._scriptMovedTo = null;
                    at.RunScript(script);
                    CadCommandSession to = at._scriptMovedTo;

                    if (to != null)
                    {
                        // The same script goes on in the drawing now shown, so it is not one more of a chain.
                        script = at._scriptRest;
                        to._lastScriptLines = at._lastScriptLines;
                        to._lastScriptPath = at._lastScriptPath;
                        at._scriptMovedTo = null;
                        at._scriptRest = null;
                        at._scriptFeeding = false;
                        at = to;
                        at._scriptFeeding = true;
                        ran--;
                        continue;
                    }

                    script = at._scriptNext;

                    if (script != null && ran >= ScriptChainLimit)
                    {
                        at.Write(
                            CadTexts.Format(
                                "cmd.command-session.script-stopped-more-than-scripts-one",
                                ScriptChainLimit.ToString(CultureInfo.InvariantCulture)
                            )
                        );
                        break;
                    }
                }
            }
            finally
            {
                at._scriptFeeding = false;
                at._scriptNext = null;
            }
        }

        /// <summary>
        /// Gets or sets what a window does when a command read from a script ends: it does what the command left to be done
        /// after it (OPEN opens the drawing) and returns the session of the drawing then shown, where the lines left are read,
        /// or null where no drawing is left, which ends the script.
        /// </summary>
        internal Func<CadCommandSession> ScriptStepped { get; set; }

        // The session of the drawing a script's command showed, and the lines left for it.
        private CadCommandSession _scriptMovedTo;
        private List<string> _scriptRest;

        // The most scripts that may follow one another, each calling the next with SCRIPT; AutoCAD 2021 has no fixed chain
        // limit (measured at 300 chained scripts in accoreconsole), and 100 is kept as a safety guard on this synchronous loop
        // so a script calling itself cannot hang the UI thread.
        private const int ScriptChainLimit = 100;

        // The script a SCRIPT read inside a script asked for, which takes the place of the one running.
        private List<string> _scriptNext;

        /// <summary>
        /// Feeds each line of a script as AutoCAD reads it: a space (or tab) and the end of a line are each Enter, so the words
        /// of a line are typed one after another and an empty one, from a trailing space, two spaces or a blank line, is Enter;
        /// where the prompt takes text, or a form of AutoLISP is open, the rest of the line is one word with its spaces. A line
        /// whose first character is a semicolon is passed over as a comment. On the first word refused, it pauses silently (as
        /// AutoCAD 2021 does) and saves the remaining tokens and lines for <c>RESUME</c> / <c>'RESUME</c>.
        /// </summary>
        private void RunScript(List<string> lines)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith(";", StringComparison.Ordinal))
                {
                    continue;
                }

                int stops = Progress.Cancels;
                bool fed = FeedScriptLine(lines[i], false, out string remainder);

                if (_scriptMovedTo != null)
                {
                    _scriptRest = new List<string>();

                    if (remainder != null)
                    {
                        _scriptRest.Add(remainder);
                    }

                    _scriptRest.AddRange(lines.GetRange(i + 1, lines.Count - i - 1));
                    return;
                }

                // Esc that stopped a work of the line ends the script there, as AutoCAD's Esc does; RESUME reads on.
                if (!fed || Progress.Cancels != stops)
                {
                    var paused = new List<string>();

                    if (!string.IsNullOrEmpty(remainder))
                    {
                        paused.Add(remainder);
                    }

                    for (int j = i + 1; j < lines.Count; j++)
                    {
                        paused.Add(lines[j]);
                    }

                    _pausedScript = paused.Count > 0 ? paused : null;
                    _script = null;
                    return;
                }

                // A SCRIPT a routine of the line ran waits still, the routine asking or done: it takes the place of this one
                // at once, and its lines answer (AutoCAD 2021, c56).
                if (_script != null)
                {
                    _scriptNext = _script;
                    _script = null;
                }

                // A SCRIPT or RSCRIPT inside this script took its place: what is left of it is not read.
                if (_scriptNext != null)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// Types a line on the command line (used by the app's command line, Remote and MCP), one word after another: at a
        /// prompt that takes spaces (<see cref="CadPrompt.TakesSpaces"/>: TEXT, -TEXT, -MTEXT, an attribute value, a
        /// <c>getstring</c> with spaces), at <c>grread</c>, or at a name prompt that keeps spaces when typed
        /// (<see cref="CadPrompt.KeepsSpacesWhenTyped"/>: non-raw String prompts such as <c>-LAYER</c>, <c>-RENAME</c>,
        /// <c>SETVAR</c>, <c>-VIEW</c>, <c>LAYOUT</c>, and the block-name prompts of <c>-INSERT</c>, <c>-BLOCK</c>,
        /// <c>-BEDIT</c>, <c>MINSERT</c> and <c>LEADER</c>'s Block option) the rest of the line is taken whole with its blanks,
        /// as AutoCAD 2021 does when typed; raw prompts that end at a space (<c>getstring</c> without its first argument,
        /// <c>getint</c>/<c>getreal</c>) split at spaces. A blank or whitespace-only line runs <see cref="Enter"/>; blanks
        /// between the words of other prompts, before the first word and after the last are passed over, not Enter, and a word
        /// the session refuses does not stop the words after it.
        /// </summary>
        /// <param name="line">One line, without its end of line.</param>
        /// <returns>Whether every word was taken.</returns>
        internal bool FeedLine(string line)
        {
            if (string.IsNullOrEmpty(line) || (string.IsNullOrWhiteSpace(line) && !KeepsWhitespaceLine))
            {
                Enter();
                return true;
            }

            return FeedScriptLine(line, true);
        }

        private bool KeepsWhitespaceLine =>
            Prompt != null
            && (
                Prompt.KeepsWhitespaceOnly
                || (
                    ReferenceEquals(Prompt, _lispAskPrompt)
                    && _lispAsk != null
                    && ((_lispAsk.Kind == LispAskKind.String && _lispAsk.Spaces) || _lispAsk.Kind == LispAskKind.Line)
                )
            );

        private bool TrySnapTypedPoint(ref GeoPoint2 point, string echo, string refusal, out bool handledResult) =>
            TrySnapTypedPoint(ref point, echo, refusal, out _, out handledResult);

        private bool TrySnapTypedPoint(
            ref GeoPoint2 point,
            string echo,
            string refusal,
            out CadSnapResult snapResult,
            out bool handledResult
        )
        {
            TypedSnapResult snapped = SnapTyped(ref point, echo, out string none, out snapResult);

            if (snapped == TypedSnapResult.Asking)
            {
                handledResult = true;
                return false;
            }

            if (snapped == TypedSnapResult.Missing)
            {
                Echo(echo);
                Write(none);
                handledResult = Invalid(refusal);
                return false;
            }

            handledResult = false;
            return true;
        }

        /// <summary>
        /// Feeds one literal answer supplied by the app or a script step (such as a block, layer, layout or view name)
        /// without splitting at spaces and without running leading <c>(</c> or <c>!</c> as AutoLISP at a name prompt
        /// that keeps spaces when typed (<see cref="CadPrompt.KeepsSpacesWhenTyped"/>), matching a typed line.
        /// </summary>
        internal bool FeedLiteralAnswer(string text)
        {
            bool wasTyped = _feedingTypedLine;
            _feedingTypedLine = true;

            try
            {
                return Feed(text);
            }
            finally
            {
                _feedingTypedLine = wasTyped;
            }
        }

        private bool FeedScriptLine(string line, bool asTyped) => FeedScriptLine(line, asTyped, out _);

        private bool FeedScriptLine(string line, bool asTyped, out string remainder) =>
            FeedScriptLine(line, asTyped, false, out remainder);

        // With readOn, a space is an Enter as in a script, and a word refused leaves the rest to be fed as when typed.
        private bool FeedScriptLine(string line, bool asTyped, bool readOn, out string remainder)
        {
            remainder = null;
            bool wasTyped = _feedingTypedLine;
            _feedingTypedLine = asTyped;

            try
            {
                int at = 0;
                bool taken = true;
                int stops = Progress.Cancels;

                while (true)
                {
                    string rest = line.Substring(at);
                    int length = ScriptWordLength(rest, asTyped);
                    _scriptStepRefused = false;

                    // As typed, a blank between words is not an Enter, and a word refused leaves the rest to be fed.
                    bool accepted;

                    using (line.Substring(at + length).Trim().Length > 0 ? FeedingMore() : null)
                    {
                        accepted = (asTyped && length == 0) || FeedTyped(rest.Substring(0, length));
                    }

                    if (!accepted || (!asTyped && _scriptStepRefused))
                    {
                        if (!asTyped && !readOn)
                        {
                            int next = at + length;

                            if (next < line.Length && (line[next] == ' ' || line[next] == '\t'))
                            {
                                next++;
                            }

                            remainder = next < line.Length ? line.Substring(next) : null;
                            return false;
                        }

                        taken = false;
                    }

                    if (Document.IsDryRun && Document.LastDryRunRefusal != null)
                    {
                        return false;
                    }

                    // Esc stopped a work of a line typed: the rest of the line is dropped with it (a script pauses in RunScript).
                    if (asTyped && Progress.Cancels != stops)
                    {
                        return false;
                    }

                    at += length;

                    if (_scriptFeeding && !asTyped && !readOn && !IsRunning && !IsLispWaiting && ScriptStepped != null)
                    {
                        CadCommandSession shown = ScriptStepped();

                        // No drawing is left: the script ends, an empty one taking its place.
                        if (shown == null)
                        {
                            _scriptNext = new List<string>();
                            return true;
                        }

                        if (shown != this)
                        {
                            _scriptMovedTo = shown;

                            // The space or tab that ended the word was its Enter.
                            remainder = at + 1 < line.Length ? line.Substring(at + 1) : null;
                            return true;
                        }
                    }

                    if (at >= line.Length || _scriptNext != null)
                    {
                        // What a SCRIPT that takes the place of the one running left of the line.
                        if (at + 1 < line.Length)
                        {
                            remainder = line.Substring(at + 1);
                        }

                        return taken;
                    }

                    // The space or tab that ended the word is its Enter; a form of AutoLISP may be followed by a word with none.
                    if (line[at] == ' ' || line[at] == '\t')
                    {
                        at++;
                    }
                }
            }
            finally
            {
                _feedingTypedLine = wasTyped;
            }
        }

        /// <summary>True when <paramref name="text"/> is one double-quoted token (<c>"..."</c> with no inner quote).</summary>
        internal static bool IsQuotedToken(string text) =>
            text.Length >= 2
            && text[0] == '"'
            && text[text.Length - 1] == '"'
            && text.IndexOf('"', 1) == text.Length - 1;

        /// <summary>Strips one layer of surrounding double quotes from a single quoted token at a non-<see cref="CadPrompt.TakesSpaces"/> prompt.</summary>
        private string UnquoteToken(string candidate, string original) =>
            !Prompt.TakesSpaces && IsQuotedToken(candidate) ? candidate.Substring(1, candidate.Length - 2) : original;

        /// <summary>The length of the word at the start of the rest of a script or typed line: all of it for a prompt that takes spaces, for <c>grread</c>, or (when typed) for a prompt with <see cref="CadPrompt.KeepsSpacesWhenTyped"/>; a parenthesized form to its closing parenthesis (or the whole rest where it stays open); a double-quoted token with its spaces; else up to the next space or tab.</summary>
        private int ScriptWordLength(string rest, bool asTyped)
        {
            if (
                _lispText == null
                && Prompt != null
                && (Prompt.TakesSpaces || IsGrRead || (asTyped && Prompt.KeepsSpacesWhenTyped))
            )
            {
                return rest.Length;
            }

            if (
                _lispText != null
                || (rest.StartsWith("(", StringComparison.Ordinal) && (IsLispInput(rest) || _lispAsk != null))
                || (rest.StartsWith("!(", StringComparison.Ordinal) && IsLispInput(rest))
            )
            {
                string open = _lispText == null ? string.Empty : _lispText + "\n";

                for (int i = 0; i < rest.Length; i++)
                {
                    if (
                        rest[i] == ')'
                        && LispInterpreter.OpenParens(open + rest.Substring(0, i + 1), out bool inString) == 0
                        && !inString
                    )
                    {
                        return i + 1;
                    }
                }

                return rest.Length;
            }

            if (rest.StartsWith("\"", StringComparison.Ordinal))
            {
                int close = rest.IndexOf('"', 1);

                if (close > 0)
                {
                    int after = rest.IndexOfAny(new[] { ' ', '\t' }, close + 1);
                    return after < 0 ? rest.Length : after;
                }
            }

            int end = rest.IndexOfAny(new[] { ' ', '\t' });
            return end < 0 ? rest.Length : end;
        }

        private void Changed()
        {
            PromptCount++;
            PromptChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>How many times the session has told its prompt as changed, by which a preview kept knows the answers since.</summary>
        internal long PromptCount { get; private set; }

        private bool TryPoint(string typed, out GeoPoint2 point) => TryPoint(typed, out point, out _);

        private bool TryPoint(string typed, out GeoPoint2 point, out double? worldZ)
        {
            point = default;
            worldZ = null;
            string text = typed.Trim();
            bool relative = text.StartsWith("@", StringComparison.Ordinal);

            if (relative)
            {
                text = text.Substring(1).Trim();

                if (text.Length == 0)
                {
                    point = CurveFrom;
                    worldZ = LastPointZ;
                    return true;
                }
            }

            // A * before the numbers gives them in world coordinates, as AutoCAD's *10,20 and @*5,0; else they are the current UCS's.
            bool world = text.StartsWith("*", StringComparison.Ordinal);
            text = world ? text.Substring(1).Trim() : text;
            CadUcs ucs = world ? CadUcs.World : Ucs;
            bool planar = Prompt?.IsPlanar == true;
            int polar = text.IndexOf('<');
            GeoVector2 offset;
            double? parsedZ = null;

            if (polar > 0)
            {
                if (!TryLength(text.Substring(0, polar), out double length))
                {
                    return false;
                }

                string rest = text.Substring(polar + 1);
                int secondAngle = FindSphericalSeparator(rest);

                if (secondAngle >= 0)
                {
                    if (
                        planar
                        || !TryAngle(rest.Substring(0, secondAngle), null, true, out double azimuth)
                        || !TryAngle(rest.Substring(secondAngle + 1), null, true, out double elevation)
                    )
                    {
                        return false;
                    }

                    double horizontal = length * Math.Cos(elevation);
                    offset = new GeoVector2(horizontal * Math.Cos(azimuth), horizontal * Math.Sin(azimuth));
                    parsedZ = length * Math.Sin(elevation);
                }
                else
                {
                    int comma = rest.IndexOf(',');

                    if (comma >= 0)
                    {
                        if (
                            planar
                            || !TryAngle(rest.Substring(0, comma), null, true, out double azimuth)
                            || !TryLength(rest.Substring(comma + 1), out double z)
                            || !Guard.IsFinite(z)
                        )
                        {
                            return false;
                        }

                        offset = new GeoVector2(length * Math.Cos(azimuth), length * Math.Sin(azimuth));
                        parsedZ = z;
                    }
                    else
                    {
                        if (!TryAngle(rest, null, true, out double angle))
                        {
                            return false;
                        }

                        offset = new GeoVector2(length * Math.Cos(angle), length * Math.Sin(angle));
                    }
                }
            }
            else
            {
                string[] parts = text.Split(',');
                double z = 0.0;

                if (
                    parts.Length < 2
                    || parts.Length > (planar ? 2 : 3)
                    || !TryLength(parts[0], out double x)
                    || !TryLength(parts[1], out double y)
                    || (parts.Length == 3 && !TryLength(parts[2], out z))
                )
                {
                    return false;
                }

                offset = new GeoVector2(x, y);

                if (parts.Length == 3)
                {
                    if (!Guard.IsFinite(z))
                    {
                        return false;
                    }

                    parsedZ = z;
                }
            }

            if (!Guard.IsFinite(offset.X) || !Guard.IsFinite(offset.Y))
            {
                return false;
            }

            GeoPoint2 candidate = relative ? CurveFrom + ucs.ToWorld(offset) : ucs.ToWorld(GeoPoint2.Origin + offset);

            if (!candidate.IsValid)
            {
                return false;
            }

            if (parsedZ.HasValue)
            {
                worldZ = relative ? LastPointZ + parsedZ.Value : ucs.Origin.Z + parsedZ.Value;
            }
            else if (relative)
            {
                worldZ = LastPointZ;
            }
            else if (world)
            {
                worldZ = 0.0;
            }

            if (worldZ.HasValue && !Guard.IsFinite(worldZ.Value))
            {
                return false;
            }

            point = candidate;
            return true;
        }

        /// <summary>
        /// Direct distance entry: the point a distance along the rubber band lies at, from <paramref name="from"/> towards the
        /// cursor; with an angle override along it, on the side of the point the cursor is; level, to the right, where there is
        /// no cursor.
        /// </summary>
        private GeoPoint2 AlongTheBand(GeoPoint2 from, double along)
        {
            GeoPoint3 reached = AlongTheBand(from, 0.0, along, planar: true);
            return new GeoPoint2(reached.X, reached.Y);
        }

        /// <summary>
        /// Direct distance entry in 3D, matching AutoCAD 2021: steps <paramref name="along"/> from
        /// (<paramref name="from"/>, <paramref name="fromZ"/>) along the 3D ray toward the cursor on the current elevation
        /// plane, or horizontally at <paramref name="fromZ"/> when <paramref name="planar"/> (angle override, tracking,
        /// ORTHOMODE with a base point, or no cursor).
        /// </summary>
        private GeoPoint3 AlongTheBand(GeoPoint2 from, double fromZ, double along, bool planar)
        {
            GeoVector2 xy =
                AngleOverride.HasValue ? Overridden(from)
                : Cursor.HasValue ? (IsTrackingOn() ? Square(from, Cursor.Value) : Cursor.Value) - from
                : new GeoVector2(1.0, 0.0);
            double dz = planar ? 0.0 : CadCommands.DrawingElevation(this) - fromZ;
            double sum = xy.X * xy.X + xy.Y * xy.Y + dz * dz;
            double ux;
            double uy;
            double uz;

            if (sum >= 1E-292 && sum <= double.MaxValue)
            {
                double length = Math.Sqrt(sum);
                ux = xy.X / length;
                uy = xy.Y / length;
                uz = dz / length;
            }
            else
            {
                double scale = Math.Max(Math.Max(Math.Abs(xy.X), Math.Abs(xy.Y)), Math.Abs(dz));

                if (scale > 0.0 && Guard.IsFinite(scale))
                {
                    double sx = xy.X / scale;
                    double sy = xy.Y / scale;
                    double sz = dz / scale;
                    double norm = Math.Sqrt(sx * sx + sy * sy + sz * sz);
                    ux = sx / norm;
                    uy = sy / norm;
                    uz = sz / norm;
                }
                else
                {
                    ux = 1.0;
                    uy = 0.0;
                    uz = 0.0;
                }
            }

            return new GeoPoint3(from.X + ux * along, from.Y + uy * along, fromZ + uz * along);
        }

        /// <summary>
        /// A number typed alone where a point is asked, taken as a distance from <paramref name="from"/> (the last point where
        /// null) along the rubber band, as AutoCAD 2021 takes "W 1" at the corner of a window: the corner is 1 from the last
        /// point.
        /// </summary>
        /// <param name="typed">The text typed.</param>
        /// <param name="from">The point the distance is measured from; null for the last point.</param>
        /// <param name="point">The point reached.</param>
        /// <returns>Whether the text is a distance.</returns>
        private bool TryDistancePoint(string typed, GeoPoint2? from, out GeoPoint2 point)
        {
            point = default;

            if (!TryLength(typed, out double along))
            {
                return false;
            }

            point = AlongTheBand(from ?? LastPoint, along);
            return true;
        }

        private static bool TryNumber(string text, out double value) =>
            double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        /// <summary>A length typed, read in the drawing's LUNITS: feet and inches in engineering and architectural units, as AutoCAD reads them.</summary>
        private bool TryLength(string text, out double value) =>
            CadUnits.TryLength(text, Document.Database.Lunits, out value);

        /// <summary>
        /// Whether <paramref name="input"/> was answered by typing an angle (including unit marks and &lt; overrides) rather
        /// than picking or typing a point.
        /// </summary>
        internal bool IsTypedAngle(CadInput input) => input.Text != null && TryAngle(input.Text, null, false, out _);

        /// <summary>
        /// An angle typed, read in the drawing's AUNITS: grads or radians where they are its units, and any angle with its own
        /// mark. It is counted as the drawing counts angles, from ANGBASE and clockwise with ANGDIR 1, as AutoCAD counts
        /// @100&lt;30: at a prompt for an amount turned (<see cref="CadPrompt.AsksTurn"/>) ANGDIR alone turns it, and at one
        /// taken as typed neither does. A &lt; before it, as in @100&lt;&lt;30, is AutoCAD's override: decimal degrees from east,
        /// counter-clockwise; two, as in @100&lt;&lt;&lt;30, the drawing's units from east, counter-clockwise.
        /// </summary>
        /// <param name="text">The text after the &lt; of a polar point, or the answer to a prompt for an angle.</param>
        /// <param name="prompt">The prompt for an angle answered; null for the angle of a polar point.</param>
        /// <param name="radians">The angle, in radians, counter-clockwise in the UCS.</param>
        private bool TryAngle(string text, CadPrompt prompt, out double radians) =>
            TryAngle(text, prompt, prompt == null, out radians);

        internal bool TryAngle(string text, CadPrompt prompt, bool polar, out double radians)
        {
            string typed = (text ?? string.Empty).Trim();
            DxfDatabase database = Document.Database;

            // A polar point has one < before its angle already; a prompt for an angle takes << and <<< whole.
            int marks = polar ? 1 : 0;

            while (marks < 3 && typed.StartsWith("<", StringComparison.Ordinal))
            {
                typed = typed.Substring(1).TrimStart();
                marks++;
            }

            if (marks > 1)
            {
                return CadUnits.TryAngle(typed, marks == 2 ? 0 : database.Aunits, out radians);
            }

            if (!CadUnits.TryAngle(typed, database.Aunits, out radians))
            {
                return false;
            }

            if (prompt == null || !prompt.AsksPlainAngle)
            {
                radians = CadUnits.ToDirection(
                    radians,
                    prompt != null && prompt.AsksTurn ? 0.0 : database.Angbase,
                    database.Angdir
                );
            }

            return true;
        }

        /// <summary>
        /// &lt;30 typed at a prompt for a point with a base point: AutoCAD's angle override (<see cref="AngleOverride"/>), the
        /// angle read as that of a polar point, written back as the drawing counts it, "Specify next point or [Undo]: &lt;30
        /// Angle Override: 30", and the prompt asked again. False for any other text, and at a prompt with no base point.
        /// </summary>
        private bool TryAngleOverride(string typed, string echo)
        {
            if (
                Prompt.BasePoint == null
                || _modifiers.Count > 0
                || !typed.StartsWith("<", StringComparison.Ordinal)
                || !TryAngle(typed.Substring(1), null, out double angle)
            )
            {
                return false;
            }

            AngleOverride = Ucs.AngleToWorld(angle);

            if (echo != null)
            {
                DxfDatabase database = Document.Database;
                Write(
                    CadTexts.Format(
                        "cmd.command-session.angle-override",
                        echo,
                        CadUnits.Angle(CountAngle(angle), database.Aunits, database.Auprec)
                    )
                );
            }

            Changed();
            return true;
        }

        /// <summary>
        /// The way a distance typed runs from a base point under the angle override: along it, or back along it where the
        /// cursor is behind the base point, as the cursor is held on the whole line.
        /// </summary>
        private GeoVector2 Overridden(GeoPoint2 from)
        {
            var along = new GeoVector2(Math.Cos(AngleOverride.Value), Math.Sin(AngleOverride.Value));
            return Cursor.HasValue && (Cursor.Value - from).DotProduct(along) < 0.0 ? -along : along;
        }

        /// <summary>
        /// The angle a point picked answers a prompt for an angle with: its direction from the base point, counter-clockwise
        /// from the X axis of the UCS, and for an amount turned (<see cref="CadPrompt.AsksTurn"/>) from ANGBASE, as AutoCAD's
        /// ROTATE turns nothing where the point is picked along the base direction.
        /// </summary>
        /// <param name="prompt">The prompt answered.</param>
        /// <param name="way">The way from the base point to the point picked, in world coordinates.</param>
        /// <returns>The angle, in radians.</returns>
        internal double PickedAngle(CadPrompt prompt, GeoVector2 way)
        {
            double direction = Ucs.AngleToUcs(Math.Atan2(way.Y, way.X));
            return prompt != null && prompt.AsksTurn ? direction - Document.Database.Angbase : direction;
        }

        /// <summary>
        /// Counts a direction as the drawing counts angles, for a readout or a default in angle brackets: from ANGBASE, clockwise
        /// with ANGDIR 1, from nought up to a whole turn, as AutoCAD's DIST writes 90 for a line drawn east in a drawing whose
        /// angles are counted from north, clockwise.
        /// </summary>
        /// <param name="direction">The direction, in radians counter-clockwise from the X axis of the UCS.</param>
        /// <returns>The angle counted, in radians.</returns>
        public double CountAngle(double direction) =>
            CadUnits.FromDirection(direction, Document.Database.Angbase, Document.Database.Angdir);

        /// <summary>
        /// Finds the <c>&lt;</c> separating azimuth and elevation in the part after the first <c>&lt;</c> of a spherical
        /// coordinate (<c>r&lt;ang1&lt;ang2</c>, <c>r&lt;&lt;ang1&lt;ang2</c>), skipping up to two leading angle-override marks.
        /// </summary>
        private static int FindSphericalSeparator(string rest)
        {
            int index = 0;
            int overrides = 0;

            while (index < rest.Length && char.IsWhiteSpace(rest[index]))
            {
                index++;
            }

            while (overrides < 2 && index < rest.Length && rest[index] == '<')
            {
                overrides++;
                index++;

                while (index < rest.Length && char.IsWhiteSpace(rest[index]))
                {
                    index++;
                }
            }

            return rest.IndexOf('<', index);
        }

        /// <summary>
        /// Distance between two points for a distance prompt: 3D Euclidean when <see cref="CadPrompt.Measures3D"/> is set,
        /// 2D plan distance otherwise.
        /// </summary>
        private static double MeasuredDistance(CadPrompt prompt, GeoPoint2 from, double fromZ, GeoPoint2 to, double toZ)
        {
            GeoVector2 planar = to - from;

            if (prompt == null || !prompt.Measures3D)
            {
                return planar.Length;
            }

            double dz = toZ - fromZ;
            return Math.Sqrt(planar.X * planar.X + planar.Y * planar.Y + dz * dz);
        }

        /// <summary>
        /// Normalizes a direction in radians as an angle prompt reports it: counter-clockwise from east in <c>[0, 2π)</c>
        /// for plain angles, <c>getorient</c>, and <c>&lt;&lt;</c>/<c>&lt;&lt;&lt;</c> angle overrides, or counter-clockwise
        /// from <c>ANGBASE</c> in <c>[0, 2π)</c> for <c>getangle</c>.
        /// </summary>
        internal double MeasuredAngle(CadPrompt prompt, double direction, string typed = null) =>
            (prompt != null && (prompt.AsksPlainAngle || prompt.MeasuresFromEast))
            || (typed != null && typed.TrimStart().StartsWith("<<", StringComparison.Ordinal))
                ? CadUnits.FromDirection(direction, 0.0, false)
                : CadUnits.FromDirection(direction, Document.Database.Angbase, false);
    }
}
