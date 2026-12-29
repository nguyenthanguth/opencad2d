using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Plugins;

namespace OpenCAD2D
{
    /// <summary>
    /// A command, as AutoCAD's: a name and the few lines that ask its prompts in turn and make its edit. The body is an
    /// iterator that yields each prompt and reads the answer from <see cref="CadCommandContext.Input"/> when it is resumed,
    /// so that a command reads top to bottom as its prompts do, and a <see cref="CadCommandSession"/> drives it from the
    /// command line, the canvas or a test alike.
    /// </summary>
    public sealed class CadCommand
    {
        /// <summary>Makes a command.</summary>
        /// <param name="name">The name typed to run it, in capitals as AutoCAD writes them: MOVE.</param>
        /// <param name="body">The body: yields each prompt, reads each answer, makes the edit.</param>
        /// <param name="usesSelection">Whether it works on objects selected first (MOVE, ERASE), so that a selection made
        /// before it is taken instead of asking "Select objects:".</param>
        /// <exception cref="ArgumentNullException">Thrown when the name or the body is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space in it.</exception>
        public CadCommand(string name, Func<CadCommandContext, IEnumerable<CadPrompt>> body, bool usesSelection = false)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (name.Trim().Length == 0 || name.IndexOf(' ') >= 0)
            {
                throw new ArgumentException("A command's name is one word: " + name + ".", nameof(name));
            }

            Name = name.ToUpperInvariant();
            Body = body ?? throw new ArgumentNullException(nameof(body));
            UsesSelection = usesSelection;
        }

        /// <summary>Gets the name, in capitals.</summary>
        public string Name { get; }

        /// <summary>Gets the body.</summary>
        public Func<CadCommandContext, IEnumerable<CadPrompt>> Body { get; }

        /// <summary>Gets whether the command takes the objects selected before it was started.</summary>
        public bool UsesSelection { get; }

        /// <summary>Gets or sets whether the command is a program's own run (<see cref="CadRemoteServer.CreateRunCommand"/>), not one the user typed.</summary>
        internal bool IsProgramRun { get; set; }

        /// <summary>Gets or sets whether the command may run transparently though it is none of AutoCAD's own, as a tool's says with <c>CommandFlags.Transparent</c>.</summary>
        internal bool IsTransparent { get; set; }

        // What a tool's command says of itself (CommandFlags of OpenCAD2D.Mgd); no command of the app sets any of it.

        /// <summary>Gets or sets whether a library's reader made it: a later tool's command of the name replaces it.</summary>
        internal bool IsTool { get; set; }

        // Whether what the command asks is asked by code that is not the app's: a plugin's or a tool's command, a routine of
        // AutoLISP that waits, a program's pick. Dynamic input shows the length and the angle at its points from a base point.
        internal bool AsksForCode { get; set; }

        /// <summary>
        /// Gets or sets, for a command that only stands for one not loaded yet, what loads it when it is started; the command
        /// of the name is then looked up again.
        /// </summary>
        internal System.Action<CadCommandSession> Demand { get; set; }

        /// <summary>Gets or sets the group, under which <c>GROUP.NAME</c> reaches it; null for none.</summary>
        internal string Group { get; set; }

        /// <summary>Gets or sets whether it is undefined until REDEFINE: only <c>.NAME</c> runs it.</summary>
        internal bool StartsUndefined { get; set; }

        /// <summary>Gets or sets whether Enter repeats the command before it.</summary>
        internal bool NoHistory { get; set; }

        /// <summary>Gets or sets whether MULTIPLE runs it once.</summary>
        internal bool NoMultiple { get; set; }

        /// <summary>Gets or sets whether one U takes it back with the step before it.</summary>
        internal bool NoUndoMarker { get; set; }

        /// <summary>Gets or sets whether what the command changed stays where it fails, as AutoCAD keeps what a tool committed.</summary>
        internal bool KeepsWorkWhenItFails { get; set; }

        // The command that only asks the question of a tool's own window: it starts no step of what a transaction holds.
        internal bool AsksOnly { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// The shortcuts of the presenter as data, which Global settings › Shortcuts replaces: the aliases of the commands (M for
    /// MOVE) and what each key does (F3 toggles OSNAP, Ctrl+Z runs U). The defaults are AutoCAD 2021's (A12 in the plan): Ctrl+2 runs ADCENTER and Ctrl+3 TOOLPALETTES, and DRAWINGS and RIBBON have no key until the user gives them one. Ctrl+I, which AutoCAD gives COORDS, is left out: the presenter has no such command.
    /// </summary>
    public sealed class CadShortcuts
    {
        /// <summary>Makes a set of shortcuts.</summary>
        /// <param name="aliases">The aliases, each to the name of a command.</param>
        /// <param name="keys">The keys, each to a command's name or a toggle (OSNAP, GRID, ORTHO, SNAP, POLAR, DYN).</param>
        /// <exception cref="ArgumentNullException">Thrown when either is null.</exception>
        public CadShortcuts(
            IEnumerable<KeyValuePair<string, string>> aliases,
            IEnumerable<KeyValuePair<string, string>> keys
        )
        {
            Aliases = Copy(aliases ?? throw new ArgumentNullException(nameof(aliases)));
            Keys = Copy(keys ?? throw new ArgumentNullException(nameof(keys)));
        }

        /// <summary>Gets the aliases, each to the name of a command, letters of either case the same; listed in alphabetical order, capitals and small letters alike.</summary>
        public IReadOnlyDictionary<string, string> Aliases { get; }

        /// <summary>Gets what each key does, as "F3" to "OSNAP" and "Ctrl+Z" to "U"; listed in alphabetical order, capitals and small letters alike.</summary>
        public IReadOnlyDictionary<string, string> Keys { get; }

        /// <summary>Gets AutoCAD's own: the aliases and keys of the table A12 of the plan.</summary>
        public static CadShortcuts Default { get; } =
            new CadShortcuts(
                new Dictionary<string, string>
                {
                    ["Z"] = "ZOOM",
                    ["P"] = "PAN",
                    ["RE"] = "REGEN",
                    ["L"] = "LINE",
                    ["PL"] = "PLINE",
                    ["C"] = "CIRCLE",
                    ["A"] = "ARC",
                    ["REC"] = "RECTANG",
                    ["DT"] = "TEXT",
                    ["T"] = "MTEXT",
                    ["MT"] = "MTEXT",
                    ["M"] = "MOVE",
                    ["CO"] = "COPY",
                    ["CP"] = "COPY",
                    ["RO"] = "ROTATE",
                    ["SC"] = "SCALE",
                    ["MI"] = "MIRROR",
                    ["E"] = "ERASE",
                    ["X"] = "EXPLODE",
                    ["PR"] = "PROPERTIES",
                    ["CH"] = "PROPERTIES",
                    ["MA"] = "MATCHPROP",
                    ["LA"] = "LAYER",
                    ["OP"] = "OPTIONS",
                    ["DLI"] = "DIMLINEAR",
                    ["DAL"] = "DIMALIGNED",
                    ["DRA"] = "DIMRADIUS",
                    ["DDI"] = "DIMDIAMETER",
                    ["DAN"] = "DIMANGULAR",
                    ["DAR"] = "DIMARC",
                    ["DCO"] = "DIMCONTINUE",
                    ["DIMCONT"] = "DIMCONTINUE",
                    ["DBA"] = "DIMBASELINE",
                    ["DIMBASE"] = "DIMBASELINE",
                    ["DED"] = "DIMEDIT",
                    ["DIMED"] = "DIMEDIT",
                    ["DOR"] = "DIMORDINATE",
                    ["DIMORD"] = "DIMORDINATE",
                    ["DJL"] = "DIMJOGLINE",
                    ["DJO"] = "DIMJOGGED",
                    ["JOG"] = "DIMJOGGED",
                    ["MLD"] = "MLEADER",
                    ["MLS"] = "MLEADERSTYLE",
                    ["DOV"] = "DIMOVERRIDE",
                    ["DIMOVER"] = "DIMOVERRIDE",
                    ["MLE"] = "MLEADEREDIT",
                    ["TA"] = "TEXTALIGN",
                    ["MLA"] = "MLEADERALIGN",
                    ["MLC"] = "MLEADERCOLLECT",
                    ["ATI"] = "ATTIPEDIT",
                    ["SP"] = "SPELL",
                    ["LEAD"] = "LEADER",
                    ["LE"] = "QLEADER",
                    ["TOL"] = "TOLERANCE",
                    ["MV"] = "MVIEW",
                    ["MS"] = "MSPACE",
                    ["PS"] = "PSPACE",
                    ["EL"] = "ELLIPSE",
                    ["PO"] = "POINT",
                    ["LO"] = "-LAYOUT",
                    ["DI"] = "DIST",
                    ["AA"] = "AREA",
                    ["LI"] = "LIST",
                    ["LS"] = "LIST",
                    ["XL"] = "XLINE",
                    ["POL"] = "POLYGON",
                    ["DO"] = "DONUT",
                    ["MEA"] = "MEASUREGEOM",
                    ["-LA"] = "-LAYER",
                    ["LAS"] = "LAYERSTATE",
                    ["1"] = "LAYISO",
                    ["2"] = "LAYERP",
                    ["22"] = "LAYON",
                    ["3"] = "LAYOFF",
                    ["V"] = "VIEW",
                    ["-V"] = "-VIEW",
                    ["UN"] = "UNITS",
                    ["-UN"] = "-UNITS",
                    ["SCR"] = "SCRIPT",
                    ["UC"] = "UCSMAN",
                    ["LT"] = "LINETYPE",
                    ["LTYPE"] = "LINETYPE",
                    ["-LT"] = "-LINETYPE",
                    ["LTS"] = "LTSCALE",
                    ["H"] = "HATCH",
                    ["BH"] = "HATCH",
                    ["BHATCH"] = "HATCH",
                    ["HE"] = "HATCHEDIT",
                    ["BO"] = "BOUNDARY",
                    ["BPOLY"] = "BOUNDARY",
                    ["-BO"] = "-BOUNDARY",
                    ["-H"] = "-HATCH",
                    ["GD"] = "GRADIENT",
                    ["HB"] = "HATCHTOBACK",
                    ["REG"] = "REGION",
                    ["UNI"] = "UNION",
                    ["SU"] = "SUBTRACT",
                    ["IN"] = "INTERSECT",
                    ["SO"] = "SOLID",
                    ["SPL"] = "SPLINE",
                    ["SPE"] = "SPLINEDIT",
                    ["DDINSERT"] = "CLASSICINSERT",
                    ["ST"] = "STYLE",
                    ["D"] = "DIMSTYLE",
                    ["DST"] = "DIMSTYLE",
                    ["TB"] = "TABLE",
                    ["TS"] = "TABLESTYLE",
                    ["DDIM"] = "DIMSTYLE",
                    ["DDPTYPE"] = "PTYPE",
                    ["O"] = "OFFSET",
                    ["F"] = "FILLET",
                    ["CHA"] = "CHAMFER",
                    ["S"] = "STRETCH",
                    ["AR"] = "ARRAY",
                    ["-AR"] = "-ARRAY",
                    ["AL"] = "ALIGN",
                    ["TR"] = "TRIM",
                    ["EX"] = "EXTEND",
                    ["BR"] = "BREAK",
                    ["J"] = "JOIN",
                    ["LEN"] = "LENGTHEN",
                    ["PE"] = "PEDIT",
                    ["B"] = "BLOCK",
                    ["-B"] = "-BLOCK",
                    ["BMAKE"] = "BLOCK",
                    ["I"] = "INSERT",
                    ["-I"] = "-INSERT",
                    ["W"] = "WBLOCK",
                    ["-W"] = "-WBLOCK",
                    ["BE"] = "BEDIT",
                    ["BS"] = "BSAVE",
                    ["BC"] = "BCLOSE",
                    ["ATT"] = "ATTDEF",
                    ["DDATTDEF"] = "ATTDEF",
                    ["-ATT"] = "-ATTDEF",
                    ["ATE"] = "ATTEDIT",
                    ["DDATTE"] = "ATTEDIT",
                    ["-ATE"] = "-ATTEDIT",
                    ["ED"] = "TEXTEDIT",
                    ["DDEDIT"] = "TEXTEDIT",
                    ["FS"] = "FASTSEL",
                    ["DR"] = "DRAWORDER",
                    ["G"] = "GROUP",
                    ["-G"] = "-GROUP",
                    ["PU"] = "PURGE",
                    ["-PU"] = "-PURGE",
                    ["XA"] = "XATTACH",
                    ["XC"] = "XCLIP",
                    ["XR"] = "XREF",
                    ["-XR"] = "-XREF",
                    ["ER"] = "EXTERNALREFERENCES",
                    ["IAT"] = "IMAGEATTACH",
                    ["IM"] = "IMAGE",
                    ["-IM"] = "-IMAGE",
                    ["ICL"] = "IMAGECLIP",
                    ["IAD"] = "IMAGEADJUST",
                    ["DDATTEXT"] = "ATTEXT",
                    ["EATTEXT"] = "DATAEXTRACTION",
                    ["IO"] = "INSERTOBJ",
                    ["DRM"] = "DRAWINGRECOVERY",
                    ["QVD"] = "QVDRAWING",
                    ["QVDC"] = "QVDRAWINGCLOSE",
                    ["QVL"] = "QVLAYOUT",
                    ["QVLC"] = "QVLAYOUTCLOSE",
                    ["CT"] = "CTABLESTYLE",
                    ["OPENURL"] = "OPEN",
                    ["DXFIN"] = "OPEN",

                    // The rest of AutoCAD 2021's acad.pgp for the commands the presenter has, old names among them.
                    ["ATTE"] = "-ATTEDIT",
                    ["DELETE"] = "ERASE",
                    ["DDA"] = "DIMDISASSOCIATE",
                    ["DRE"] = "DIMREASSOCIATE",
                    ["EXP"] = "EXPORT",
                    ["-QPUB"] = "-EXPORT",
                    ["LMAN"] = "LAYERSTATE",
                    ["-LTYPE"] = "-LINETYPE",
                    ["-CH"] = "CHANGE",
                    ["REN"] = "RENAME",
                    ["-REN"] = "-RENAME",
                    ["MO"] = "PROPERTIES",
                    ["PROPS"] = "PROPERTIES",
                    ["DDCHPROP"] = "PROPERTIES",
                    ["DDMODIFY"] = "PROPERTIES",
                    ["PRCLOSE"] = "PROPERTIESCLOSE",
                    ["PA"] = "PASTESPEC",
                    ["PRE"] = "PREVIEW",
                    ["PRINT"] = "PLOT",
                    ["DWFOUT"] = "PLOT",
                    ["SE"] = "DSETTINGS",
                    ["DDRMODES"] = "DSETTINGS",
                    ["DDOSNAP"] = "OSNAP",
                    ["SET"] = "SETVAR",
                    ["SN"] = "SNAP",
                    ["TEDIT"] = "TEXTEDIT",
                    ["TI"] = "TILEMODE",
                    ["TM"] = "TILEMODE",
                    ["DIMALI"] = "DIMALIGNED",
                    ["DIMANG"] = "DIMANGULAR",
                    ["DIMDIA"] = "DIMDIAMETER",
                    ["DIMTED"] = "DIMTEDIT",
                    ["DIMLIN"] = "DIMLINEAR",
                    ["DIMRAD"] = "DIMRADIUS",
                    ["DIMSTY"] = "DIMSTYLE",
                    ["DIMHORIZONTAL"] = "DIMLINEAR",
                    ["DIMVERTICAL"] = "DIMLINEAR",
                    ["INSERTURL"] = "INSERT",
                    ["DDLMODES"] = "LAYER",
                    ["DDLTYPE"] = "LINETYPE",
                    ["DDUCS"] = "UCSMAN",
                    ["DDUCSP"] = "UCSMAN",
                    ["ACADBLOCKDIALOG"] = "BLOCK",
                    ["BMOD"] = "BLOCK",
                    ["ACADWBLOCKDIALOG"] = "WBLOCK",
                    ["DDSTYLE"] = "STYLE",
                    ["DDUNITS"] = "UNITS",
                    ["DDVIEW"] = "VIEW",
                    ["DOUGHNUT"] = "DONUT",
                    ["ML"] = "MLINE",
                    ["PAINTER"] = "MATCHPROP",
                    ["PREFERENCES"] = "OPTIONS",
                    ["RECTANGLE"] = "RECTANG",
                    ["SHOWMAT"] = "LIST",
                    ["AUTOCOMPLETE"] = "-INPUTSEARCHOPTIONS",
                    ["AUTOCOMPLETEMODE"] = "-INPUTSEARCHOPTIONS",
                    ["AUTOCOMPLETEDELAY"] = "INPUTSEARCHDELAY",
                    ["COL"] = "COLOR",
                    ["COLOUR"] = "COLOR",
                    ["DDCOLOR"] = "COLOR",
                    ["LW"] = "LWEIGHT",
                    ["LINEWEIGHT"] = "LWEIGHT",
                    ["DIV"] = "DIVIDE",
                    ["ME"] = "MEASURE",
                    ["DCE"] = "DIMCENTER",
                    ["ADC"] = "ADCENTER",
                    ["DC"] = "ADCENTER",
                    ["DCENTER"] = "ADCENTER",
                    ["TP"] = "TOOLPALETTES",
                    ["VIEWPORTS"] = "VPORTS",
                    ["FI"] = "FILTER",
                    ["QC"] = "QUICKCALC",
                    ["QP"] = "QUICKPROPERTIES",
                    ["R"] = "REDRAW",
                    ["RA"] = "REDRAWALL",
                    ["REA"] = "REGENALL",
                    ["ISOLATE"] = "ISOLATEOBJECTS",
                    ["UNISOLATE"] = "UNISOLATEOBJECTS",
                    ["UNHIDE"] = "UNISOLATEOBJECTS",
                    ["EPDF"] = "EXPORTPDF",
                    ["EDWF"] = "EXPORTDWF",
                    ["EDWFX"] = "EXPORTDWFX",
                    ["EPDFSHX"] = "PDFSHX",
                    ["IMP"] = "IMPORT",
                    ["DDPLOTSTAMP"] = "PLOTSTAMP",
                    ["-P"] = "-PAN",
                    ["-T"] = "-MTEXT",
                    ["-LO"] = "-LAYOUT",
                    ["XB"] = "XBIND",
                    ["-XB"] = "-XBIND",
                    ["-OS"] = "-OSNAP",
                    ["CLI"] = "COMMANDLINE",
                    ["POFF"] = "HIDEPALETTES",
                    ["PON"] = "SHOWPALETTES",
                    ["EXIT"] = "QUIT",
                    ["3DMIRROR"] = "MIRROR3D",
                    ["3P"] = "3DPOLY",
                    ["AC"] = "BACTION",
                    ["BVS"] = "BVSTATE",
                    ["CBAR"] = "CONSTRAINTBAR",
                    ["CL"] = "CENTERLINE",
                    ["CM"] = "CENTERMARK",
                    ["CONTENT"] = "ADCENTER",
                    ["CSETTINGS"] = "CONSTRAINTSETTINGS",
                    ["DCON"] = "DIMCONSTRAINT",
                    ["DELCON"] = "DELCONSTRAINT",
                    ["DL"] = "DATALINK",
                    ["DLU"] = "DATALINKUPDATE",
                    ["DX"] = "DATAEXTRACTION",
                    ["GCON"] = "GEOMCONSTRAINT",
                    ["PAR"] = "PARAMETERS",
                    ["-PAR"] = "-PARAMETERS",
                    ["PARAM"] = "BPARAMETER",
                    ["SAVEURL"] = "SAVE",
                    ["SSM"] = "SHEETSET",
                },
                new Dictionary<string, string>
                {
                    ["F1"] = "HELP",
                    ["F2"] = "TEXTSCR",
                    ["F3"] = "OSNAP",
                    ["F7"] = "GRID",
                    ["F8"] = "ORTHO",
                    ["F9"] = "SNAP",
                    ["F10"] = "POLAR",
                    ["F11"] = "OTRACK",
                    ["F12"] = "DYN",
                    ["Delete"] = "ERASE",
                    ["Ctrl+Z"] = "U",
                    ["Ctrl+Y"] = "MREDO 1",
                    ["Ctrl+S"] = "QSAVE",
                    ["Ctrl+1"] = "PROPERTIES",
                    ["Ctrl+2"] = "ADCENTER",
                    ["Ctrl+3"] = "TOOLPALETTES",
                    ["Ctrl+4"] = "SHEETSET",
                    ["Ctrl+8"] = "QUICKCALC",
                    ["Ctrl+B"] = "SNAP",
                    ["Ctrl+F"] = "OSNAP",
                    ["Ctrl+G"] = "GRID",
                    ["Ctrl+K"] = "HYPERLINK",
                    ["Ctrl+L"] = "ORTHO",
                    ["Ctrl+Q"] = "QUIT",
                    ["Ctrl+U"] = "POLAR",
                    ["Ctrl+A"] = "SELECTALL",
                    ["Ctrl+C"] = "COPYCLIP",
                    ["Ctrl+X"] = "CUTCLIP",
                    ["Ctrl+V"] = "PASTECLIP",
                    ["Ctrl+Shift+C"] = "COPYBASE",
                    ["Ctrl+Shift+V"] = "PASTEBLOCK",
                    ["Ctrl+P"] = "PLOT",
                    ["Ctrl+Shift+A"] = "PICKSTYLE",
                    ["Ctrl+W"] = "SELECTIONCYCLING",
                    ["Ctrl+Shift+P"] = "QPMODE",
                }
            );

        private static IReadOnlyDictionary<string, string> Copy(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var sorted = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in pairs)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
                {
                    throw new ArgumentException(
                        "A shortcut and what it does are both given: " + pair.Key + " = " + pair.Value + ".",
                        nameof(pairs)
                    );
                }

                sorted[pair.Key.Trim()] = pair.Value.Trim().ToUpperInvariant();
            }

            return sorted;
        }

        /// <summary>
        /// The aliases of the lines of a .pgp file, in their order, as AutoCAD reads them: <c>ALIAS, *COMMAND</c>, written in
        /// capitals, a hyphen kept (<c>-LA, *-LAYER</c>); a semicolon starts a comment, and a blank line or an external command
        /// (<c>NOTEPAD, START NOTEPAD, 1,*File to edit: ,</c>) is passed over. The prefixes a command may carry are taken off:
        /// <c>A, *_ARC</c> is <c>A, *ARC</c>. A line that is none of these, as an alias with a
        /// space or a command with no star, is counted in <paramref name="unread"/>.
        /// </summary>
        internal static List<KeyValuePair<string, string>> ReadPgp(IEnumerable<string> lines, out int unread)
        {
            var aliases = new List<KeyValuePair<string, string>>();
            unread = 0;

            foreach (string line in lines)
            {
                int semicolon = line.IndexOf(';');
                string text = (semicolon < 0 ? line : line.Substring(0, semicolon)).Trim();

                if (text.Length == 0)
                {
                    continue;
                }

                string[] fields = text.Split(',');

                if (fields.Skip(2).Any(f => f.Trim().Length > 0))
                {
                    continue;
                }

                string alias = fields[0].Trim();
                string command = fields.Length > 1 ? fields[1].Trim() : string.Empty;

                if (
                    alias.Length == 0
                    || !command.StartsWith("*", StringComparison.Ordinal)
                    || alias.Any(char.IsWhiteSpace)
                    // The prefixes of a menu macro (_ARC, .ARC, 'ZOOM) are not part of the command's name.
                    || (command = command.Substring(1).Trim().TrimStart('_', '.', '\'')).Length == 0
                    || command.Any(char.IsWhiteSpace)
                )
                {
                    unread++;
                    continue;
                }

                aliases.Add(new KeyValuePair<string, string>(alias.ToUpperInvariant(), command.ToUpperInvariant()));
            }

            return aliases;
        }
    }

    /// <summary>
    /// The commands a session knows, by name, and the aliases that reach them. <see cref="CreateDefault"/> gives the commands
    /// of C2 under AutoCAD's names and aliases; a plugin adds its own with <see cref="Add"/>.
    /// </summary>
    public sealed class CadCommandRegistry
    {
        private readonly SortedDictionary<string, CadCommand> _commands = new SortedDictionary<string, CadCommand>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly SortedDictionary<string, CadSystemVariable> _variables = new SortedDictionary<
            string,
            CadSystemVariable
        >(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gets or sets the manager whose plugins' commands are added to this registry; null where none is.</summary>
        internal Plugins.CadPluginManager Manager { get; set; }

        /// <summary>Makes a registry with no command and AutoCAD's aliases.</summary>
        public CadCommandRegistry()
        {
            Shortcuts = CadShortcuts.Default;
        }

        /// <summary>Gets or sets the aliases and keys; AutoCAD's until replaced, and again when set to null.</summary>
        public CadShortcuts Shortcuts
        {
            get => _shortcuts;
            set => _shortcuts = value ?? CadShortcuts.Default;
        }

        private CadShortcuts _shortcuts;

        /// <summary>The aliases acad.pgp gave this registry and what each replaced, so that reading the file again takes back those the file no longer holds; a window that replaces <see cref="Shortcuts"/> clears it.</summary>
        internal Dictionary<string, CadPgpFile.Applied> PgpApplied { get; } =
            new Dictionary<string, CadPgpFile.Applied>(StringComparer.OrdinalIgnoreCase);

        // The functions of AutoLISP of the tools, in the order added: of two of one name the later is called.
        private readonly List<CadLispExport> _lispExports = new List<CadLispExport>();

        /// <summary>Gets the functions of AutoLISP the tools give.</summary>
        internal IReadOnlyList<CadLispExport> LispExports => _lispExports;

        /// <summary>Told of a function added (true) or taken out (false), so that an interpreter that is there hears of it.</summary>
        internal event Action<CadLispExport, bool> LispExportChanged;

        /// <summary>Adds a function of AutoLISP of a tool.</summary>
        internal void AddLispExport(CadLispExport export)
        {
            _lispExports.Add(export);
            LispExportChanged?.Invoke(export, true);
        }

        /// <summary>Takes a function of AutoLISP of a tool out; does nothing where it is not there.</summary>
        internal void RemoveLispExport(CadLispExport export)
        {
            if (_lispExports.Remove(export))
            {
                LispExportChanged?.Invoke(export, false);
            }
        }

        /// <summary>Gets the commands in ordinal order of their names.</summary>
        public IReadOnlyCollection<CadCommand> Commands => _commands.Values;

        /// <summary>Adds a command, or replaces the one of its name.</summary>
        /// <param name="command">The command.</param>
        /// <exception cref="ArgumentNullException">Thrown when the command is null.</exception>
        public void Add(CadCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            _commands[command.Name] = command;
        }

        // The commands of the tools, in the order added, those another of the name hides among them.
        private readonly List<CadCommand> _tools = new List<CadCommand>();

        /// <summary>Gets whether a tool has a command in a group.</summary>
        internal bool HasGroups => _tools.Exists(command => command.Group != null);

        /// <summary>
        /// Adds a tool's command. It takes its name from an earlier tool's, and leaves a command of the app its own: that
        /// name then reaches the tool's as <c>GROUP.NAME</c>, or once UNDEFINE has taken the app's.
        /// </summary>
        internal void AddTool(CadCommand command)
        {
            _tools.Add(command);
            CadCommand taken = FindByName(command.Name);

            if (taken == null || taken.IsTool)
            {
                Add(command);
            }
        }

        /// <summary>Takes a tool's command out, its name going back to the last tool's left.</summary>
        internal void RemoveTool(CadCommand command)
        {
            _tools.Remove(command);

            if (ReferenceEquals(FindByName(command.Name), command))
            {
                CadCommand left = FindTool(command.Name);

                if (left == null)
                {
                    Remove(command.Name);
                }
                else
                {
                    Add(left);
                }
            }
        }

        /// <summary>Gets the last tool's command of a name, hidden or not; null for none.</summary>
        internal CadCommand FindTool(string name) =>
            _tools.FindLast(command => string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Gets the command <c>GROUP.NAME</c> names; null for none.</summary>
        internal CadCommand FindGrouped(string typed)
        {
            int dot = typed?.IndexOf('.') ?? -1;

            if (dot <= 0)
            {
                return null;
            }

            string group = typed.Substring(0, dot);
            string name = typed.Substring(dot + 1);
            return _tools.FindLast(command =>
                string.Equals(command.Group, group, StringComparison.OrdinalIgnoreCase)
                && string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase)
            );
        }

        /// <summary>Takes a command out.</summary>
        /// <param name="name">Its name.</param>
        /// <returns>Whether there was one of the name.</returns>
        public bool Remove(string name) => name != null && _commands.Remove(name);

        /// <summary>Finds the command a typed name or alias names, letters of either case the same; a name wins over an alias.</summary>
        /// <param name="typed">The name or alias typed.</param>
        /// <returns>The command, or null.</returns>
        public CadCommand Find(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return null;
            }

            string key = typed.Trim();

            if (_commands.TryGetValue(key, out CadCommand command))
            {
                return command;
            }

            return Shortcuts.Aliases.TryGetValue(key, out string name) && _commands.TryGetValue(name, out command)
                ? command
                : null;
        }

        /// <summary>Finds the command a typed text names, letters of either case the same, and no alias: AutoLISP's <c>c:</c> commands come after the names and before the aliases.</summary>
        /// <param name="typed">The name typed.</param>
        /// <returns>The command, or null.</returns>
        internal CadCommand FindByName(string typed) =>
            string.IsNullOrWhiteSpace(typed) || !_commands.TryGetValue(typed.Trim(), out CadCommand command)
                ? null
                : command;

        /// <summary>
        /// Finds the command-line twin of a command, the one whose name is the command's with a hyphen in front: -LAYER for
        /// LAYER, -HATCH for HATCH. AutoLISP's <c>command</c> runs it, as AutoCAD runs the form that asks its prompts on the
        /// command line for a command run by a program.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>The twin, or null where the command has none.</returns>
        internal CadCommand FindTwin(CadCommand command) => command == null ? null : FindByName("-" + command.Name);

        /// <summary>
        /// Gets the system variables SETVAR knows, and a name typed alone reaches where no command has it, in ordinal order of
        /// their names: those of <see cref="CreateDefault"/>, kept in the drawing or by the session, and those a window adds.
        /// </summary>
        public IReadOnlyCollection<CadSystemVariable> Variables => _variables.Values;

        /// <summary>Adds a system variable, or replaces the one of its name, as the window replaces ORTHOMODE with its status bar's ORTHO.</summary>
        /// <param name="variable">The variable.</param>
        /// <exception cref="ArgumentNullException">Thrown when the variable is null.</exception>
        public void AddVariable(CadSystemVariable variable)
        {
            if (variable == null)
            {
                throw new ArgumentNullException(nameof(variable));
            }

            _variables[variable.Name] = variable;
        }

        /// <summary>Finds the system variable a typed name or alias names, letters of either case the same: LTS names LTSCALE.</summary>
        /// <param name="typed">The name or alias typed.</param>
        /// <returns>The variable, or null.</returns>
        public CadSystemVariable FindVariable(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return null;
            }

            string key = typed.Trim();

            if (_variables.TryGetValue(key, out CadSystemVariable variable))
            {
                return variable;
            }

            return Shortcuts.Aliases.TryGetValue(key, out string name) && _variables.TryGetValue(name, out variable)
                ? variable
                : null;
        }

        /// <summary>Finds the system variable a typed text names directly, without checking aliases (used by UNDEFINE and REDEFINE).</summary>
        /// <param name="typed">The variable name typed.</param>
        /// <returns>The variable, or null.</returns>
        internal CadSystemVariable FindVariableByName(string typed) =>
            string.IsNullOrWhiteSpace(typed) || !_variables.TryGetValue(typed.Trim(), out CadSystemVariable variable)
                ? null
                : variable;

        /// <summary>
        /// Makes a registry of the commands of C2, under AutoCAD's names: the view, edit and draw commands, SETVAR and the
        /// system variables the drawing and the session keep.
        /// </summary>
        /// <returns>The registry.</returns>
        public static CadCommandRegistry CreateDefault()
        {
            var registry = new CadCommandRegistry();
            CadCommands.AddTo(registry);
            return registry;
        }
    }
}
