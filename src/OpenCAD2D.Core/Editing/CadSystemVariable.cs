using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What a system variable holds.</summary>
    public enum CadVariableKind
    {
        /// <summary>A whole number, as OSMODE's 4133.</summary>
        Integer,

        /// <summary>A real number, as LTSCALE's 1.0000.</summary>
        Real,

        /// <summary>A text, as CLAYER's "0".</summary>
        Text,

        /// <summary>A point, as INSBASE's 0.0000,0.0000,0.0000.</summary>
        Point,
    }

    /// <summary>
    /// A system variable, as AutoCAD's: a name SETVAR asks, or typed alone, and the value it reads and sets where the presenter
    /// keeps it. One kept in the drawing (LTSCALE, $LTSCALE of the header) is changed as one step of undo that marks the
    /// drawing modified, as AutoCAD records a change of the header; one of the session or app (OSMODE, PICKBOX, PICKSTYLE)
    /// records a lightweight in-memory replay undo step that leaves <see cref="CadDocument.IsModified"/> unchanged, matching
    /// AutoCAD 2021 (unless marked <see cref="WithoutUndo"/>). "Enter new value for OSMODE &lt;4133&gt;:" asks a whole number,
    /// 32 768 refused with "Requires an integer between 0 and 32767." and asked again; Enter keeps the value. A variable read
    /// only says its value, "EXTMIN = 0.0000,0.0000,0.0000 (read only)".
    /// </summary>
    public sealed class CadSystemVariable
    {
        private readonly Func<CadCommandSession, string> _show;
        private Func<CadCommandSession, string> _edit;
        private Func<CadCommandContext, IEnumerable<CadPrompt>> _ask;
        private bool _spaces;
        private CadEditRecordKind _recordKind = CadEditRecordKind.SettingChanged;
        private Func<CadCommandSession, double[]> _numbers;

        // What SETVAR writes for a length or a point, in the drawing's LUNITS and LUPREC; null where the value shown is it.
        private Func<CadCommandContext, string> _written;
        private Func<CadCommandSession, string> _lispText;
        private Func<CadCommandContext, object, bool> _setFromLisp;
        private bool _planar;
        private bool _switch;

        // Made when it is asked for: a registry makes hundreds of variables, and few of their rules are ever shown.
        private Func<string> _rule;
        private CadVariableStorage? _storage;
        private Func<CadCommandSession, int, CadEditRecord> _alsoRecord;
        private bool _alsoAlone;
        private bool _noUndo;
        private bool _selfRecorded;
        private bool _setsSameValue;
        private bool _anglesAsGiven;
        private bool _keepsItsWords;
        private Func<CadCommandSession, bool> _absent;

        private bool IsAbsent(CadCommandSession session) => _absent != null && _absent(session);

        private bool _dictionaryBacked;
        private bool _customUndo;
        private bool _regenerates;
        private Func<CadDocument, string, IReadOnlyList<CadEditRecord>> _framesOf;
        private bool _acceptsLispNil;
        private string _rangeRefusal;

        private CadSystemVariable(
            string name,
            CadVariableKind kind,
            bool inDrawing,
            Func<CadCommandSession, string> show
        )
        {
            if (string.IsNullOrWhiteSpace(name) || name.Trim().IndexOf(' ') >= 0)
            {
                throw new ArgumentException("A variable's name is one word: " + name + ".", nameof(name));
            }

            Name = name.Trim().ToUpperInvariant();
            Kind = kind;
            IsInDrawing = inDrawing;
            _show = show;
        }

        /// <summary>Gets the name, in capitals: OSMODE.</summary>
        public string Name { get; }

        /// <summary>Gets what it holds.</summary>
        public CadVariableKind Kind { get; }

        /// <summary>Gets whether it is kept in the drawing, so that a change of it is a step of undo and is saved with the drawing.</summary>
        public bool IsInDrawing { get; }

        /// <summary>Gets whether it can only be read, as EXTMIN and DWGNAME.</summary>
        public bool IsReadOnly => _ask == null;

        /// <summary>Gets whether <see cref="CadSystemVariable"/> itself records a change of the variable as an undo step.</summary>
        internal bool RecordsUndo => !IsReadOnly && !_noUndo;

        /// <summary>Gets whether an AutoLISP <c>setvar</c> change of the variable opens a LISP undo step.</summary>
        internal bool RecordsLispUndo => RecordsUndo || (_setFromLisp != null && !_noUndo);

        /// <summary>Gets whether a change of the variable is an undo step (either recorded here or by its own setter), matching AutoCAD 2021.</summary>
        internal bool IsUndone => !IsReadOnly && (!_noUndo || _selfRecorded);

        /// <summary>Gets whether AutoLISP <c>setvar</c> accepts <c>nil</c> for this variable without error (as AutoCAD 2021 does for <c>HYPERLINKBASE</c>).</summary>
        internal bool AcceptsLispNil => _acceptsLispNil;

        /// <summary>Allows AutoLISP <c>setvar</c> to accept <c>nil</c> without error (clearing an optional text variable to empty).</summary>
        internal CadSystemVariable AcceptingLispNil()
        {
            _acceptsLispNil = true;
            return this;
        }

        /// <summary>Marks a variable whose change is not recorded as an undo step by <see cref="CadSystemVariable"/> (either because AutoCAD does not undo it or because its setter records its own step).</summary>
        /// <param name="selfRecorded">True when the variable's own setter records its undo step (as TILEMODE, CTAB and the drafting toggles do).</param>
        internal CadSystemVariable WithoutUndo(bool selfRecorded = false)
        {
            _noUndo = true;
            _selfRecorded = selfRecorded;
            return this;
        }

        /// <summary>
        /// Marks an angle that <c>setvar</c> keeps as it is given, a whole turn or more and below nought too, as AutoCAD 2021
        /// reads ANGBASE set to 100 back as 100; one typed at SETVAR is still kept from nought up to a whole turn. Its check is
        /// given the angle as it is.
        /// </summary>
        internal CadSystemVariable TakingAnglesAsGiven()
        {
            _anglesAsGiven = true;
            return this;
        }

        /// <summary>Marks a text of any words, in which the word "none" is a word and not the prompt's name for an empty text, as USERS1.</summary>
        internal CadSystemVariable KeepingItsWords()
        {
            _keepsItsWords = true;
            return this;
        }

        /// <summary>
        /// Marks a whole number whose setter is called for the value it has already too, as ORTHOMODE 1 clears the polar bit of
        /// AUTOSNAP when ORTHO is on. The setter must write nothing to the drawing for that value.
        /// </summary>
        internal CadSystemVariable SettingTheSameValue()
        {
            _setsSameValue = true;
            return this;
        }

        /// <summary>
        /// Marks a whole number or a switch a drawing may say nothing of while the value shown is a default: set to that value
        /// all the same while <paramref name="absent"/> holds, so that the drawing says it, since AutoCAD's default for a
        /// drawing that does not may be another.
        /// </summary>
        internal CadSystemVariable WrittenWhileAbsent(Func<CadCommandSession, bool> absent)
        {
            _absent = absent;
            return this;
        }

        /// <summary>
        /// Marks a drawing variable backed by <c>AcDbVariableDictionary</c> where the drawing can hold one, falling back to
        /// lightweight in-memory replay undo (without marking the drawing modified) on drawings without a variable dictionary
        /// (such as minimal DXF files without OBJECTS/CLASSES or R12 files).
        /// </summary>
        internal CadSystemVariable StoredInDictionary()
        {
            _dictionaryBacked = true;
            return this;
        }

        private bool IsInDrawingNow(DxfDatabase database) =>
            IsInDrawing && (!_dictionaryBacked || CadCommands.CanWriteDictionaryVariable(database));

        /// <summary>The words the System Variables window gives a variable that can only be read.</summary>
        internal const string ReadOnlyRule = "Read only: OpenCAD2D works this value out; it cannot be set."; // not translated: Rule says it by its key

        /// <summary>
        /// Gets where the value is kept: in the drawing for a variable of <see cref="IsInDrawing"/> and for the read-only ones
        /// that are values of the drawing's header (EXTMIN, LIMMIN, TDCREATE), in the app's settings file for those of Global
        /// settings (PICKBOX), and for this run only for the rest (CTAB, HPNAME, CMDECHO).
        /// </summary>
        internal CadVariableStorage Storage =>
            _storage ?? (IsInDrawing ? CadVariableStorage.Drawing : CadVariableStorage.NotSaved);

        /// <summary>
        /// Gets what the variable holds as the System Variables window names it: "Whole number", "Real number", "Text", "Point",
        /// or "On/off" for a switch shown as ON or OFF.
        /// </summary>
        internal string KindName
        {
            get
            {
                if (_switch)
                {
                    return "On/off";
                }

                switch (Kind)
                {
                    case CadVariableKind.Integer:
                        return CadTexts.Get("cmd.system-variable.whole-number");
                    case CadVariableKind.Real:
                        return CadTexts.Get("cmd.system-variable.real-number");
                    case CadVariableKind.Point:
                        return "Point";
                    default:
                        return "Text";
                }
            }
        }

        /// <summary>
        /// Gets what the variable takes, drawn from the limits it was made with: "A whole number from 0 to 32767.", "A real
        /// number above 0.", "0 or 1."; for one read only, <see cref="ReadOnlyRule"/>.
        /// </summary>
        internal string Rule =>
            IsReadOnly
                ? CadTexts.Get("cmd.system-variable.read-only-opencad2d-works-this-value")
                : _rule?.Invoke() ?? string.Empty;

        /// <summary>Gets one short line on what the variable is for, in the words of <see cref="CadVariableDescriptions"/>; empty for a variable it has none for.</summary>
        internal string Description => CadVariableDescriptions.Of(Name);

        /// <summary>Sets the refusal text written when a whole-number variable is given an invalid or out-of-range value.</summary>
        internal CadSystemVariable RefusingRange(string message)
        {
            _rangeRefusal = message;
            return this;
        }

        /// <summary>Sets the words the System Variables window gives the variable's rule where the limits it was made with are wider than what it takes (HPMAXLINES takes 100 to 10000000, a check refusing the rest).</summary>
        /// <param name="rule">The rule.</param>
        /// <returns>The variable.</returns>
        internal CadSystemVariable WithRule(string rule)
        {
            _rule = () => rule;
            return this;
        }

        /// <summary>Sets where the value is kept where that is not what <see cref="IsInDrawing"/> says.</summary>
        /// <param name="storage">Where it is kept.</param>
        /// <returns>The variable.</returns>
        internal CadSystemVariable KeptIn(CadVariableStorage storage)
        {
            _storage = storage;
            return this;
        }

        /// <summary>
        /// The prompts the variable asks when its name is typed alone, where they are not SETVAR's own: CECOLOR asks
        /// "Enter new object color [Truecolor/COlorbook] &lt;BYLAYER&gt;:"; null for SETVAR's.
        /// </summary>
        internal Func<CadCommandContext, IEnumerable<CadPrompt>> Own { get; private set; }

        /// <summary>
        /// Gets the value as SETVAR shows it in its angle brackets: a whole number as 4133, a real to four places as 1.0000 (an
        /// angle as 90), a text in quotes as "0", a point as 0.0000,0.0000,0.0000.
        /// </summary>
        /// <param name="session">The command line of the document whose value it is.</param>
        /// <returns>The text.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the session is null.</exception>
        public string GetValue(CadCommandSession session) =>
            _show(session ?? throw new ArgumentNullException(nameof(session)));

        /// <summary>
        /// Gets the value as the System Variables window's box holds it for editing: what <see cref="GetValue"/> gives, a text
        /// without its quotes, except that real numbers, angles and points are given with as many digits as they need to be read
        /// back as the very same value, an angle to within a unit in its last place (DIMALTF 0.03937007874015748 is shown 0.0394 and edited as 0.03937007874015748), so that
        /// Set on a value left alone changes nothing and editing one coordinate or angle part leaves the rest exact.
        /// </summary>
        /// <param name="session">The command line of the document whose value it is.</param>
        /// <param name="shown">What <see cref="GetValue"/> gave a moment ago, which is not read again.</param>
        /// <returns>The text.</returns>
        internal string GetEditText(CadCommandSession session, string shown) =>
            _edit != null ? _edit(session) : Unquoted(shown);

        /// <summary>
        /// Makes a whole number the app keeps, as OSMODE: asked "Enter new value for OSMODE &lt;4133&gt;:", a number outside
        /// <paramref name="least"/> to <paramref name="most"/> refused with AutoCAD's "Requires an integer between 0 and 32767."
        /// and asked again; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="least">The least value taken.</param>
        /// <param name="most">The greatest value taken.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Sets a value taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space, or the least value is above the greatest.</exception>
        public static CadSystemVariable Integer(string name, int least, int most, Func<int> get, Action<int> set)
        {
            Func<int> read = get ?? throw new ArgumentNullException(nameof(get));
            Action<int> write = set ?? throw new ArgumentNullException(nameof(set));
            return Whole(name, false, least, most, s => read(), (c, v) => write(v));
        }

        /// <summary>
        /// Makes a real number above nought the app keeps, as POLARANG: asked "Enter new value for POLARANG &lt;90&gt;:", shown
        /// to as few places as it needs; nought or less refused with "Value must be positive and nonzero.", one above
        /// <paramref name="most"/> with "Value must be at most 360.", and asked again; recorded as a lightweight in-memory undo
        /// step (leaving the drawing unmodified) unless marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="most">The greatest value taken, 360 for an angle in degrees.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Sets a value taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Real(string name, double most, Func<double> get, Action<double> set)
        {
            Func<double> read = get ?? throw new ArgumentNullException(nameof(get));
            Action<double> write = set ?? throw new ArgumentNullException(nameof(set));
            return Number(name, false, RealBound.Positive, true, s => read(), (c, v) => write(v), most: most);
        }

        /// <summary>
        /// Makes a text the app keeps that may be empty, as POLARADDANG: asked "Enter new value for POLARADDANG, or . for none
        /// &lt;""&gt;:", a period for an empty text; one refused written off with AutoCAD's "Cannot set POLARADDANG to that
        /// value." and not asked again; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless
        /// marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="take">Sets a text typed, empty for the period, and gives whether it was taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Text(string name, Func<string> get, Func<string, bool> take)
        {
            Func<string> read = get ?? throw new ArgumentNullException(nameof(get));
            Func<string, bool> write = take ?? throw new ArgumentNullException(nameof(take));
            var variable = new CadSystemVariable(name, CadVariableKind.Text, false, s => "\"" + read() + "\"");
            variable._ask = c => AskOptionalText(c, variable, read, write);
            variable._setFromLisp = (c, v) =>
                v is string text && variable.TakeBoolWithUndo(c, text == "." ? string.Empty : text, read, write);
            variable._rule = () => CadTexts.Get("cmd.system-variable.a-text-a-period-for-none");
            return variable;
        }

        /// <summary>
        /// Makes an angle the app keeps, as SNAPANG: asked "Enter new value for SNAPANG &lt;30&gt;:" in the drawing's angle
        /// units (AUNITS, AUPREC), typed in them or given by two points, and kept from nought up to a whole turn, as AutoCAD
        /// keeps 400 as 40 and -30 as 330; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless
        /// marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="get">Reads the value, in radians.</param>
        /// <param name="set">Sets a value taken, in radians from nought up to a whole turn.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Angle(string name, Func<double> get, Action<double> set)
        {
            Func<double> read = get ?? throw new ArgumentNullException(nameof(get));
            Action<double> write = set ?? throw new ArgumentNullException(nameof(set));
            return Angle(name, false, s => read(), (c, v) => write(v));
        }

        /// <summary>
        /// Makes a point the app keeps, as SNAPBASE: asked "Enter new value for SNAPBASE &lt;0.0000,0.0000&gt;:", typed or
        /// picked, a number alone the point that far from the last point towards the cursor, as AutoCAD 2021 takes SNAPBASE
        /// 5; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Sets a point taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Point(string name, Func<GeoPoint2> get, Action<GeoPoint2> set)
        {
            Func<GeoPoint2> read = get ?? throw new ArgumentNullException(nameof(get));
            Action<GeoPoint2> write = set ?? throw new ArgumentNullException(nameof(set));
            return Point(name, false, false, s => new GeoPoint3(read().X, read().Y, 0.0), (c, p) => write(p), null);
        }

        /// <summary>
        /// Makes a point the app keeps that refuses some values, as SNAPUNIT: asked "Enter new value for SNAPUNIT
        /// &lt;10.0000,10.0000&gt;:", typed or picked, a number alone the point that far from the last point towards the cursor
        /// (GRIDUNIT 5 with the last point at (10, 20) and the cursor at (13, 24) is 13,24, as AutoCAD 2021 takes it), text
        /// that is no point refused with "Invalid 2D point." and asked again; a
        /// point the take refuses, as 0,5 for a snap spacing, written off with AutoCAD's "Cannot set SNAPUNIT to that value."
        /// and not asked again; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless marked
        /// <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="take">Sets a point typed or picked, and gives whether it was taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Point(string name, Func<GeoPoint2> get, Func<GeoPoint2, bool> take)
        {
            Func<GeoPoint2> read = get ?? throw new ArgumentNullException(nameof(get));
            Func<GeoPoint2, bool> write = take ?? throw new ArgumentNullException(nameof(take));
            var variable = new CadSystemVariable(name, CadVariableKind.Point, false, s => Show(P3(read()), false));
            variable._edit = s => EditPoint(P3(read()), false);
            variable._ask = c => AskPointTaken(c, variable, read, write);
            variable._numbers = s => new[] { read().X, read().Y, 0.0 };
            variable._planar = true;
            variable._rule = () => CadTexts.Get("cmd.system-variable.a-point-x-y");
            variable._setFromLisp = (c, v) =>
                v is double[] p
                && (p.Length == 2 || p.Length == 3)
                && Guard.IsFinite(p[0])
                && Guard.IsFinite(p[1])
                && (p.Length == 2 || Guard.IsFinite(p[2]))
                && variable.TakePointWithUndo(c, new GeoPoint2(p[0], p[1]), read, write);
            return variable;
        }

        /// <summary>
        /// Makes a distance the app keeps, of either sign, as POLARDIST: asked "Enter new value for POLARDIST &lt;0.0000&gt;:",
        /// shown to four places, typed or given by two points, 0,0 then 3,4 at "Specify second point:" setting 5 as AutoCAD
        /// 2021 does; text that is no number refused with AutoCAD's "Requires numeric distance or two points." and asked
        /// again; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Sets a value taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Distance(string name, Func<double> get, Action<double> set)
        {
            Func<double> read = get ?? throw new ArgumentNullException(nameof(get));
            Action<double> write = set ?? throw new ArgumentNullException(nameof(set));
            return Number(name, false, RealBound.Finite, false, s => read(), (c, v) => write(v));
        }

        /// <summary>
        /// Makes a switch the app keeps, as LWDISPLAY: shown as OFF or ON, asked "Enter new value for LWDISPLAY &lt;OFF&gt;:",
        /// 0, 1, ON or OFF taken in either case, anything else refused with AutoCAD's "Requires 0 or 1 only, or option
        /// keyword." and asked again; recorded as a lightweight in-memory undo step (leaving the drawing unmodified) unless
        /// marked <see cref="WithoutUndo"/>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Sets a value taken.</param>
        /// <returns>The variable.</returns>
        /// <exception cref="ArgumentNullException">Thrown when either delegate is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty or has a space.</exception>
        public static CadSystemVariable Switch(string name, Func<bool> get, Action<bool> set)
        {
            Func<bool> read = get ?? throw new ArgumentNullException(nameof(get));
            Action<bool> write = set ?? throw new ArgumentNullException(nameof(set));
            return Switch(name, false, s => read(), (c, v) => write(v), null);
        }

        /// <inheritdoc/>
        public override string ToString() => Name;

        /// <summary>A transparency variable (CETRANSPARENCY): integer (-1 ByLayer, -2 ByBlock, 0..90) in AutoLISP, shown unquoted as ByLayer/ByBlock/0..90 and accepting keywords or integers.</summary>
        internal static CadSystemVariable Transparency(
            string name,
            bool inDrawing,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, int> set,
            string record = null
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Integer, inDrawing, s =>
                CadProperties.TransparencyTextFromCode(get(s))
            );
            variable._ask = c => AskTransparency(c, variable, get, set, record);
            variable._numbers = s => new double[] { get(s) };
            variable._setFromLisp = (c, v) =>
                SetWhole(c, variable, -2, 90, get, (ctx, _, n) => set(ctx, n), record, null, v);
            variable._rule = () => CadTexts.Get("cmd.system-variable.bylayer-1-byblock-2-or-a");
            return variable;
        }

        /// <summary>A switch shown as OFF or ON; one kept in the drawing set as a step of undo named by the record.</summary>
        internal static CadSystemVariable Switch(
            string name,
            bool inDrawing,
            Func<CadCommandSession, bool> get,
            Action<CadCommandContext, bool> set,
            string record,
            Func<CadCommandSession, bool, bool> shouldStore = null,
            Action<CadCommandContext, bool> onApplied = null
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Integer, inDrawing, s => get(s) ? "ON" : "OFF");
            variable._ask = c => AskSwitch(c, variable, get, set, record, shouldStore, onApplied);
            variable._numbers = s => new[] { get(s) ? 1.0 : 0.0 };
            variable._setFromLisp = (c, v) => SetSwitch(c, variable, get, set, record, shouldStore, onApplied, v);
            variable._switch = true;
            variable._rule = () => CadTexts.Get("cmd.system-variable.0-or-1-or-on-off");
            return variable;
        }

        private static GeoPoint3 P3(GeoPoint2 point) => new GeoPoint3(point.X, point.Y, 0.0);

        /// <summary>What a real number set has to be.</summary>
        internal enum RealBound
        {
            Finite,
            NonNegative,
            Positive,
        }

        /// <summary>A whole number; one kept in the drawing set as a step of undo named by the record.</summary>
        internal static CadSystemVariable Whole(
            string name,
            bool inDrawing,
            int least,
            int most,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, int> set,
            string record = null,
            Func<CadCommandContext, int, string> check = null,
            bool normalizeShortFromLisp = false
        ) => Whole(name, inDrawing, least, most, get, (c, _, v) => set(c, v), record, check, normalizeShortFromLisp);

        /// <summary>A whole number whose writer receives the open edit scope so any entity it adds joins the same undo step and tells the display.</summary>
        internal static CadSystemVariable Whole(
            string name,
            bool inDrawing,
            int least,
            int most,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, CadEditScope, int> set,
            string record = null,
            Func<CadCommandContext, int, string> check = null,
            bool normalizeShortFromLisp = false
        )
        {
            if (least > most)
            {
                throw new ArgumentException("The least value of " + name + " is above its greatest.", nameof(least));
            }

            var variable = new CadSystemVariable(name, CadVariableKind.Integer, inDrawing, s =>
                get(s).ToString(CultureInfo.InvariantCulture)
            );
            variable._ask = c => AskWhole(c, variable, least, most, get, set, record, check);
            variable._numbers = s => new double[] { get(s) };
            variable._setFromLisp = (c, v) =>
                SetWhole(
                    c,
                    variable,
                    normalizeShortFromLisp ? short.MinValue : least,
                    normalizeShortFromLisp ? short.MaxValue : most,
                    get,
                    set,
                    record,
                    check,
                    v,
                    normalizeShortFromLisp
                );
            variable._rule = () =>
                most == least + 1
                    ? CadTexts.Format(
                        "cmd.system-variable.or",
                        least.ToString(CultureInfo.InvariantCulture),
                        most.ToString(CultureInfo.InvariantCulture)
                    )
                    : CadTexts.Format(
                        "cmd.system-variable.a-whole-number-from-to",
                        least.ToString(CultureInfo.InvariantCulture),
                        most.ToString(CultureInfo.InvariantCulture)
                    );
            return variable;
        }

        /// <summary>
        /// A real number, shown to four places or, for an angle, to as few as it needs; a value the check refuses is written
        /// off with the reason it gives and not asked again, as AutoCAD's "Cannot set MLEADERSCALE to that value.". The session check is the same where the reason depends on the drawing.
        /// </summary>
        internal static CadSystemVariable Number(
            string name,
            bool inDrawing,
            RealBound bound,
            bool plain,
            Func<CadCommandSession, double> get,
            Action<CadCommandContext, double> set,
            string record = null,
            double most = double.PositiveInfinity,
            Func<double, string> check = null,
            bool reprompt = false,
            Func<CadCommandSession, double, string> sessionCheck = null
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Real, inDrawing, s => Show(get(s), plain));
            variable._edit = s => RoundTrip(get(s));
            variable._written = c => variable.Offered(c, get(c.Session), plain);
            variable._ask = c =>
                AskReal(c, variable, bound, plain, most, get, set, record, Checking(check, sessionCheck, c), reprompt);
            variable._numbers = s => new[] { get(s) };
            variable._setFromLisp = (c, v) =>
                SetReal(c, variable, bound, most, get, set, record, Checking(check, sessionCheck, c), v);
            variable._rule = () => RealRule(bound, most);
            return variable;
        }

        /// <summary>The check of a number joined with the one that needs the drawing (the session of <paramref name="c"/>): the first reason given wins.</summary>
        private static Func<double, string> Checking(
            Func<double, string> check,
            Func<CadCommandSession, double, string> sessionCheck,
            CadCommandContext c
        ) => sessionCheck == null ? check : v => check?.Invoke(v) ?? sessionCheck(c.Session, v);

        /// <summary>A text: the take sets a text typed and gives null, or gives why it refused it.</summary>
        internal static CadSystemVariable Text(
            string name,
            bool inDrawing,
            Func<CadCommandSession, string> get,
            Func<CadCommandContext, string, string> take,
            bool reprompt = false,
            bool customUndo = false
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Text, inDrawing, s => "\"" + get(s) + "\"");
            variable._customUndo = customUndo;
            variable._ask = c => AskText(c, variable, take, reprompt);
            variable._setFromLisp = (c, v) =>
                v is string text && string.IsNullOrEmpty(variable.TakeWithUndo(c, text, null, take));
            variable._rule = () => CadTexts.Get("cmd.system-variable.a-text");
            return variable;
        }

        /// <summary>
        /// An angle, as ANGBASE: shown in the drawing's angle units, kept from nought up to a whole turn, in radians; one kept in
        /// the drawing set as a step of undo named by the record; one that is plain is taken as typed, whatever ANGBASE and ANGDIR are.
        /// A check gives why an angle is refused, or null: the reason is written and nothing is changed, as DIMJOGANG 2 writes
        /// "Cannot set DIMJOGANG to that value." and leaves the command it was typed in the middle of as it was.
        /// </summary>
        internal static CadSystemVariable Angle(
            string name,
            bool inDrawing,
            Func<CadCommandSession, double> get,
            Action<CadCommandContext, double> set,
            string record = null,
            bool plain = false,
            Func<double, string> check = null
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Real, inDrawing, s => ShowAngle(s, get(s)));
            variable._edit = s => EditAngle(s, get(s));
            variable._ask = c => AskAngle(c, variable, get, set, record, plain, check);
            variable._numbers = s => new[] { get(s) };
            variable._setFromLisp = (c, v) => SetAngle(c, variable, get, set, record, check, v);
            variable._rule = () => CadTexts.Get("cmd.system-variable.an-angle-in-the-drawings-angle");
            return variable;
        }

        /// <summary>
        /// A text that may be none, as DIMLAYER: asked "Enter new value for DIMLAYER, or . for use current &lt;"use current"&gt;:",
        /// a period handed to the take as an empty text; the take gives null, or why it refused. With <paramref name="blocks"/>
        /// the text names a block, as DIMBLK does: AutoLISP's <c>setvar</c> refuses an empty name (a period is the default) and
        /// writes <c>Block "nosuch" not defined</c> for a name the take did not find.
        /// </summary>
        internal static CadSystemVariable Optional(
            string name,
            string none,
            Func<CadCommandSession, string> get,
            Func<CadCommandContext, string, string> take,
            bool inDrawing = false,
            bool blocks = false,
            string lispNone = null,
            bool reprompt = false
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Text, inDrawing, s => "\"" + get(s) + "\"");
            variable._ask = c => AskOptional(c, variable, none, take, reprompt);
            variable._rule = () => CadTexts.Format("cmd.system-variable.a-text-a-period-for", none);

            if (lispNone != null)
            {
                variable._lispText = s =>
                {
                    string shown = get(s);
                    return string.Equals(shown, none, StringComparison.Ordinal) ? lispNone : shown;
                };
            }

            variable._setFromLisp = (c, v) =>
            {
                if (v == null && variable._acceptsLispNil)
                {
                    return string.IsNullOrEmpty(variable.TakeWithUndo(c, string.Empty, none, take));
                }

                if (!(v is string text) || (blocks && text.Length == 0))
                {
                    return false;
                }

                string why = variable.TakeWithUndo(c, text == "." ? string.Empty : text, none, take);

                if (blocks && why != null && why.StartsWith("Block \"", StringComparison.Ordinal))
                {
                    c.Write(CadTexts.Format("cmd.system-variable.block-not-defined", text));
                }

                return string.IsNullOrEmpty(why);
            };
            return variable;
        }

        /// <summary>
        /// Whether a point typed or picked at the variable's prompt is kept as a point of the current UCS, as AutoCAD 2021 keeps
        /// HPORIGIN: with the UCS turned 45 degrees, 5,5 typed is kept 5,5.
        /// </summary>
        internal bool KeptInUcs { get; set; }

        /// <summary>A point kept in the drawing, shown with its Z where it has one.</summary>
        internal static CadSystemVariable Point(
            string name,
            bool withZ,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint2> set,
            string record,
            Func<CadCommandContext, string> readOnly = null
        ) => Point(name, true, withZ, get, set, record, readOnly);

        /// <summary>A point, kept in the drawing or the app's, shown with its Z where it has one.</summary>
        internal static CadSystemVariable Point(
            string name,
            bool inDrawing,
            bool withZ,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint2> set,
            string record,
            Func<CadCommandContext, string> readOnly = null
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Point, inDrawing, s => Show(get(s), withZ));
            variable._edit = s => EditPoint(get(s), withZ);
            variable._written = c => Offered(c, get(c.Session), withZ);
            variable._ask = c => AskPoint(c, variable, withZ, get, set, record, readOnly);
            variable._numbers = s =>
            {
                GeoPoint3 point = get(s);
                return new[] { point.X, point.Y, withZ ? point.Z : 0.0 };
            };
            variable._planar = !withZ;
            variable._rule = () =>
                withZ
                    ? CadTexts.Get("cmd.system-variable.a-point-x-y-z")
                    : CadTexts.Get("cmd.system-variable.a-point-x-y");
            variable._setFromLisp = (c, v) => SetPoint(c, variable, get, set, record, readOnly, v);
            return variable;
        }

        /// <summary>A 3D point variable that preserves Z in both SETVAR and AutoLISP <c>setvar</c>; set <paramref name="inUcs"/> when <paramref name="get"/> and <paramref name="set"/> speak in the current UCS (as LASTPOINT does).</summary>
        internal static CadSystemVariable Point3(
            string name,
            bool inDrawing,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint3> set,
            string record = null,
            Func<CadCommandContext, string> readOnly = null,
            bool inUcs = false
        )
        {
            var variable = new CadSystemVariable(name, CadVariableKind.Point, inDrawing, s => Show(get(s), true));
            variable._edit = s => EditPoint(get(s), true);
            variable._written = c => Offered(c, get(c.Session), true);
            variable._ask = c => AskPoint3(c, variable, get, set, record, readOnly, inUcs);
            variable._numbers = s =>
            {
                GeoPoint3 point = get(s);
                return new[] { point.X, point.Y, point.Z };
            };
            variable._planar = false;
            variable._rule = () => CadTexts.Get("cmd.system-variable.a-point-x-y-z");
            variable._setFromLisp = (c, v) => SetPoint3(c, variable, get, set, record, readOnly, v);
            return variable;
        }

        /// <summary>A variable that can only be read; its numbers are those CAL's getvar gives, where it has any.</summary>
        internal static CadSystemVariable ReadOnly(
            string name,
            CadVariableKind kind,
            Func<CadCommandSession, string> show,
            Func<CadCommandSession, double[]> numbers = null
        ) => new CadSystemVariable(name, kind, false, show) { _numbers = numbers };

        /// <summary>
        /// For a read-only length or point: SETVAR and SETVAR ? write its numbers in the drawing's LUNITS and LUPREC, as
        /// AutoCAD 2021 writes VIEWSIZE as 57.43 at LUPREC 2 and 4'-9 1/2" in architectural units.
        /// </summary>
        internal CadSystemVariable InUnits()
        {
            _written = c => string.Join(",", _numbers(c.Session).Select(c.FormatLength));
            return this;
        }

        /// <summary>The value as SETVAR writes it; <see cref="GetValue"/> where LUPREC has no say in it.</summary>
        internal string Written(CadCommandContext c) => _written?.Invoke(c) ?? GetValue(c.Session);

        /// <summary>Reuses <see cref="SetWhole"/> for a custom AutoLISP setter that wraps the normal whole-number write.</summary>
        internal Func<CadCommandContext, object, bool> SetWholeFromLisp(
            int least,
            int most,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, int> set
        ) => (c, v) => SetWhole(c, this, least, most, get, (ctx, _, n) => set(ctx, n), null, null, v);

        /// <summary>
        /// Allows AutoLISP <c>setvar</c> to write a variable that remains read-only in SETVAR and the System Variables
        /// window, as AutoCAD 2021 allows <c>(setvar "TEXTJUSTIFY" "MC")</c> while reporting <c>TEXTJUSTIFY</c> read-only.
        /// </summary>
        internal CadSystemVariable AllowingLispSet(Func<CadCommandContext, object, bool> setter)
        {
            _setFromLisp = setter;
            return this;
        }

        /// <summary>
        /// For a 0/1 switch whose AutoLISP <c>(setvar)</c> maps any whole number outside 0..1 to 0 while command-line
        /// prompts still refuse it with "Requires 0 or 1 only." (AutoCAD 2021's PSLTSCALE and MSLTSCALE).
        /// </summary>
        internal CadSystemVariable CoercingLispToBit()
        {
            Func<CadCommandContext, object, bool> inner = _setFromLisp;

            if (inner != null)
            {
                _setFromLisp = (c, v) => TryWhole(v, out int whole) && inner(c, whole == 1 ? 1 : 0);
            }

            return this;
        }

        /// <summary>
        /// The number or the point the variable holds, as CAL's <c>getvar</c> takes it: one value for a whole or real number
        /// (an angle in radians, a switch 0 or 1), three for a point (Z nought where the variable has two coordinates); null
        /// for a text, which <c>getvar</c> refuses.
        /// </summary>
        internal double[] GetNumbers(CadCommandSession session) => _numbers?.Invoke(session);

        /// <summary>
        /// The value as AutoLISP's <c>getvar</c> gives it, in neutral types: an <c>int</c> for a whole number or a switch (0 or
        /// 1), a <c>double</c> for a real (an angle in radians), a <c>string</c> for a text, and a <c>double[]</c> for a point:
        /// three coordinates, or two for a variable AutoCAD keeps as a 2D point (SNAPBASE, LIMMIN).
        /// </summary>
        /// <param name="session">The command line of the document whose value it is.</param>
        /// <returns>The value.</returns>
        internal object ValueForLisp(CadCommandSession session)
        {
            double[] numbers = _numbers?.Invoke(session);

            switch (Kind)
            {
                case CadVariableKind.Integer:
                    if (numbers != null && numbers.Length > 0)
                    {
                        return (int)numbers[0];
                    }

                    return int.TryParse(
                        _show(session),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int whole
                    )
                        ? whole
                        : (object)Unquoted(_show(session));
                case CadVariableKind.Real:
                    if (numbers != null && numbers.Length > 0)
                    {
                        return numbers[0];
                    }

                    return double.TryParse(
                        _show(session),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double real
                    )
                        ? real
                        : (object)Unquoted(_show(session));
                case CadVariableKind.Point:
                    if (numbers == null)
                    {
                        return Unquoted(_show(session));
                    }

                    return _planar && numbers.Length > 2 ? new[] { numbers[0], numbers[1] } : (double[])numbers.Clone();
                default:
                    return _lispText != null ? _lispText(session) : Unquoted(_show(session));
            }
        }

        /// <summary>
        /// Sets the value AutoLISP's <c>setvar</c> gave, through the variable's own rules, as SETVAR would take it typed: a whole
        /// number may be given as a real that is whole (2.0 for 2), a real as a whole number, an angle in radians; a value out
        /// of the variable's range, of another kind, or for a variable that is read only is refused, except a read-only variable
        /// AutoLISP may write (<see cref="AllowingLispSet"/>, as TEXTJUSTIFY). The change is made as SETVAR makes it, an undo
        /// step for every variable with <see cref="RecordsLispUndo"/> (a lightweight in-memory step for
        /// session and app variables, leaving <see cref="CadDocument.IsModified"/> false), so the caller opens the step the
        /// change joins first.
        /// </summary>
        /// <param name="session">The command line of the document whose variable it is.</param>
        /// <param name="value">An <c>int</c>, a <c>double</c>, a <c>string</c> or a <c>double[]</c> of two or three coordinates.</param>
        /// <returns>False where the value is refused (D55's "AutoCAD variable setting rejected").</returns>
        internal bool SetFromLisp(CadCommandSession session, object value)
        {
            CadCommand setvar = session.Registry.Find("SETVAR");

            if (_setFromLisp == null || (value == null && !_acceptsLispNil) || setvar == null)
            {
                return false;
            }

            // What AutoCAD 2021's setvar makes of a whole number that SETVAR refuses typed (CadLispValues).
            if (CadLispValues.Rules.TryGetValue(Name, out CadLispValues.Rule rule) && TryWhole(value, out int whole))
            {
                if (!rule(whole, out int? kept))
                {
                    return false;
                }

                // Taken and left as it is: DRAGMODE 5 keeps the value it has.
                if (kept == null)
                {
                    return true;
                }

                value = kept.Value;
            }

            // The setter says where it is about to write (RaiseChanging), so that a handler of SystemVariableChanging reads
            // the value the variable has; a value it refuses raises nothing.
            return session.SetVariableRaising(this, () =>
                _setFromLisp(new CadCommandContext(session, setvar, Array.Empty<string>()), value)
            );
        }

        /// <summary>
        /// Called by the setter of a variable set through <see cref="SetFromLisp"/> once it has checked the value and before it
        /// writes it, the value that is the same as the one kept included: raises <see cref="CadCommandSession.SystemVariableChanging"/>
        /// and <c>vlr-sysVarWillChange</c>, which read the old value. A variable whose take checks and writes in one step
        /// (a text, an optional text, a point with a take of its own) does not call it, and the change is told as it is written.
        /// </summary>
        /// <param name="c">The context the setter was given.</param>
        private void RaiseChanging(CadCommandContext c) => c.Session.RaiseChangingFromSetter(this);

        /// <summary>Seeds an app-stored variable silently from settings when a session opens, without opening an undo step or raising reactors.</summary>
        internal bool SeedValue(CadCommandSession session, object value)
        {
            CadCommand setvar = session.Registry.Find("SETVAR");

            if (_setFromLisp == null || value == null || setvar == null || IsInDrawing)
            {
                return false;
            }

            bool wasNoUndo = _noUndo;
            _noUndo = true;

            try
            {
                return _setFromLisp(new CadCommandContext(session, setvar, Array.Empty<string>()), value);
            }
            finally
            {
                _noUndo = wasNoUndo;
            }
        }

        /// <summary>What a real number takes, from its bound and its greatest value: "A real number above 0, up to 360.".</summary>
        private static string RealRule(RealBound bound, double most)
        {
            string rule =
                bound == RealBound.Positive ? CadTexts.Get("cmd.system-variable.a-real-number-above-0")
                : bound == RealBound.NonNegative ? CadTexts.Get("cmd.system-variable.a-real-number-0-or-more")
                : CadTexts.Get("cmd.system-variable.a-real-number");
            return double.IsInfinity(most)
                ? CadTexts.Format("cmd.system-variable.any-size", rule)
                : CadTexts.Format("cmd.system-variable.up-to", rule, Show(most, true));
        }

        /// <summary>
        /// Sets the value from text typed, through the variable's own prompt of SETVAR and the command line's own reading of what
        /// is typed there, so that a value SETVAR takes it takes and one SETVAR refuses it refuses in SETVAR's words, and the
        /// change is made as SETVAR makes it: the sysVarWillChange and sysVarChanged of the reactors, and one undo step named
        /// SETVAR for every undoable variable (leaving <see cref="CadDocument.IsModified"/> false for session and app variables).
        /// Nothing is written to the command line's history and no input is kept for Recent Input. Used by the System Variables
        /// window, which sets while no command runs.
        /// </summary>
        /// <param name="session">The command line of the document whose variable it is.</param>
        /// <param name="text">The text as typed after "Enter new value for OSMODE &lt;4133&gt;:".</param>
        /// <returns>Null where the value was taken; else the sentence SETVAR writes, "Requires an integer between 0 and 32767.", or for a variable that can only be read "EXTMIN = 0.0000,0.0000,0.0000 (read only)".</returns>
        internal string SetFromText(CadCommandSession session, string text) => session.SetVariableFromText(this, text);

        private static string Unquoted(string shown) =>
            shown.Length >= 2 && shown[0] == '"' && shown[shown.Length - 1] == '"'
                ? shown.Substring(1, shown.Length - 2)
                : shown;

        private static bool TryReal(object value, out double number)
        {
            number =
                value is int i ? i
                : value is double d ? d
                : double.NaN;
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }

        internal static bool TryWhole(object value, out int number)
        {
            number = 0;

            if (value is int i)
            {
                number = i;
                return true;
            }

            // A real that is a whole number is the number: SETVAR "LUPREC" 2.0 is 2, as AutoCAD's.
            if (value is double d && !double.IsNaN(d) && Math.Abs(d) <= int.MaxValue && d == Math.Floor(d))
            {
                number = (int)d;
                return true;
            }

            return false;
        }

        private static bool SetWhole(
            CadCommandContext c,
            CadSystemVariable variable,
            int least,
            int most,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, CadEditScope, int> set,
            string record,
            Func<CadCommandContext, int, string> check,
            object given,
            bool normalizeNonZero = false
        )
        {
            // A variable with a rule of its own for setvar has had its value checked by it.
            if (
                !TryWhole(given, out int value)
                || (!CadLispValues.Rules.ContainsKey(variable.Name) && (value < least || value > most))
            )
            {
                return false;
            }

            if (normalizeNonZero)
            {
                value = value == 0 ? 0 : 1;
            }

            if (check?.Invoke(c, value) != null)
            {
                return false;
            }

            variable.RaiseChanging(c);
            int old = get(c.Session);

            if (value != old || variable._setsSameValue || variable.IsAbsent(c.Session))
            {
                bool stored = variable.Store(
                    c,
                    record,
                    old.ToString(CultureInfo.InvariantCulture),
                    value.ToString(CultureInfo.InvariantCulture),
                    s => set(c, s, value),
                    () => set(c, null, old)
                );

                if (stored && variable._regenerates && !c.Session.IsCapturingVariable)
                {
                    c.Write(CadTexts.Get("cmd.common.regenerating"));
                }

                return stored;
            }

            return true;
        }

        private static bool SetReal(
            CadCommandContext c,
            CadSystemVariable variable,
            RealBound bound,
            double most,
            Func<CadCommandSession, double> get,
            Action<CadCommandContext, double> set,
            string record,
            Func<double, string> check,
            object given
        )
        {
            if (
                !TryReal(given, out double value)
                || check?.Invoke(value) != null
                || (bound == RealBound.Positive && !(value > 0.0))
                || (bound == RealBound.NonNegative && value < 0.0)
                || value > most
            )
            {
                return false;
            }

            variable.RaiseChanging(c);
            double old = get(c.Session);

            if (value != old)
            {
                return variable.Store(
                    c,
                    record,
                    CadCommands.Values(old),
                    CadCommands.Values(value),
                    () => set(c, value),
                    () => set(c, old)
                );
            }

            return true;
        }

        private static bool SetAngle(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, double> get,
            Action<CadCommandContext, double> set,
            string record,
            Func<double, string> check,
            object given
        )
        {
            if (!TryReal(given, out double radians))
            {
                return false;
            }

            double value = variable._anglesAsGiven ? radians : CadUnits.NormalizeAngle(radians);

            if (check?.Invoke(value) != null)
            {
                return false;
            }

            variable.RaiseChanging(c);
            double old = get(c.Session);

            if (value != old)
            {
                return variable.Store(
                    c,
                    record,
                    CadCommands.Values(old),
                    CadCommands.Values(value),
                    () => set(c, value),
                    () => set(c, old)
                );
            }

            return true;
        }

        private static bool SetSwitch(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, bool> get,
            Action<CadCommandContext, bool> set,
            string record,
            Func<CadCommandSession, bool, bool> shouldStore,
            Action<CadCommandContext, bool> onApplied,
            object given
        )
        {
            if (!TryWhole(given, out int number) || number < 0 || number > 1)
            {
                return false;
            }

            bool value = number == 1;
            variable.RaiseChanging(c);
            bool old = get(c.Session);
            bool store =
                shouldStore != null ? shouldStore(c.Session, value) : value != old || variable.IsAbsent(c.Session);

            if (
                store
                && !variable.Store(
                    c,
                    record,
                    old ? "1" : "0",
                    value ? "1" : "0",
                    () => set(c, value),
                    () => set(c, old)
                )
            )
            {
                return false;
            }

            onApplied?.Invoke(c, value);
            return true;
        }

        private static bool SetPoint3(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint3> set,
            string record,
            Func<CadCommandContext, string> readOnly,
            object given
        )
        {
            if (
                readOnly?.Invoke(c) != null
                || !(given is double[] p)
                || p.Length < 2
                || p.Length > 3
                || !Guard.IsFinite(p[0])
                || !Guard.IsFinite(p[1])
                || (p.Length == 3 && !Guard.IsFinite(p[2]))
            )
            {
                return false;
            }

            var value = new GeoPoint3(p[0], p[1], p.Length == 3 ? p[2] : 0.0);
            variable.RaiseChanging(c);
            GeoPoint3 old = get(c.Session);

            if ((value - old).Length > c.Session.Tolerance.EqualPoint)
            {
                return variable.Store(
                    c,
                    record,
                    CadCommands.Values(old.X, old.Y, old.Z),
                    CadCommands.Values(value.X, value.Y, value.Z),
                    () => set(c, value),
                    () => set(c, old)
                );
            }

            return true;
        }

        private static bool SetPoint(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint2> set,
            string record,
            Func<CadCommandContext, string> readOnly,
            object given
        )
        {
            if (
                readOnly?.Invoke(c) != null
                || !(given is double[] p)
                || p.Length < 2
                || p.Length > 3
                || !Guard.IsFinite(p[0])
                || !Guard.IsFinite(p[1])
                || (p.Length == 3 && !Guard.IsFinite(p[2]))
            )
            {
                return false;
            }

            var value = new GeoPoint2(p[0], p[1]);
            variable.RaiseChanging(c);
            GeoPoint3 old = get(c.Session);

            // A point within the tolerance of the one kept is the same point, and changes nothing.
            c.Session.IsVariableGiven = (value - new GeoPoint2(old.X, old.Y)).Length <= c.Session.Tolerance.EqualPoint;

            if (!c.Session.IsVariableGiven)
            {
                return variable.Store(
                    c,
                    record,
                    CadCommands.Values(old.X, old.Y),
                    CadCommands.Values(value.X, value.Y),
                    () => set(c, value),
                    () => set(c, new GeoPoint2(old.X, old.Y))
                );
            }

            return true;
        }

        /// <summary>
        /// Gives a variable of the drawing the kind its change is recorded as: a setting changed until set; a table changed for
        /// IMAGEFRAME, kept in the drawing's objects, so that every space is drawn again as it was before it was a variable.
        /// </summary>
        internal CadSystemVariable Recorded(CadEditRecordKind kind)
        {
            _recordKind = kind;
            return this;
        }

        /// <summary>
        /// Gives a variable that only frames read (IMAGEFRAME, XCLIPFRAME) the entities whose frames its change draws again, as
        /// the records <see cref="CadEditRecord.Redrawn"/> keeps, so that no other entity is drawn again (see
        /// <see cref="CadEditRecord.RedrawsFrames"/>).
        /// </summary>
        /// <param name="framesOf">Given the document and the label of the change, the records of the entities whose frames the variable decides.</param>
        internal CadSystemVariable RedrawingFrames(Func<CadDocument, string, IReadOnlyList<CadEditRecord>> framesOf)
        {
            _framesOf = framesOf;
            return this;
        }

        /// <summary>Marks a variable whose change regenerates the model and writes AutoCAD 2021's <c>Regenerating model.</c> line.</summary>
        internal CadSystemVariable Regenerating()
        {
            _regenerates = true;
            return this;
        }

        /// <summary>
        /// Gives a whole-number variable of the drawing a record of its own for a value the drawing's text does not hold (PDFFRAME,
        /// which lasts as long as the document is open), put back and forward by the record's replay. With
        /// <paramref name="alone"/> it is the only record of the step, which then keeps no copy of the drawing, as a setting's
        /// step does (see <see cref="CadDocument.ApplySetting"/>); otherwise it joins the variable's own record, the drawing
        /// being read back as it was and the value put back by the replay (see <c>CadDocument.MoveUcs</c>).
        /// </summary>
        /// <param name="make">Makes the record from the session and the value being set; read before the value is written, so that its old value is the one now held.</param>
        /// <param name="alone">Whether the record is the step's only one.</param>
        /// <returns>The variable.</returns>
        internal CadSystemVariable AlsoRecording(Func<CadCommandSession, int, CadEditRecord> make, bool alone = false)
        {
            _alsoRecord = make;
            _alsoAlone = alone;
            return this;
        }

        /// <summary>
        /// Makes the variable read only while a condition holds, as AutoCAD's CPLOTSTYLE is in a drawing plotted by colour: asked,
        /// it says its value and "(read only)", then why, and asks nothing; AutoLISP's <c>setvar</c> is answered with the value given
        /// and changes nothing. (AutoCAD 2021 answers the same, but a <c>setvar</c> of CPLOTSTYLE in a colour drawing does take effect on
        /// the next object it draws, which carries group 390; here a drawing plotted by colour keeps no plot style on its objects.)
        /// </summary>
        /// <param name="when">Whether the variable is read only now.</param>
        /// <param name="why">The line said after "(read only)".</param>
        /// <returns>The variable.</returns>
        internal CadSystemVariable ReadOnlyWhen(Func<CadCommandSession, bool> when, string why)
        {
            Func<CadCommandContext, IEnumerable<CadPrompt>> ask = _ask;
            Func<CadCommandContext, object, bool> setFromLisp = _setFromLisp;
            _ask = c =>
            {
                if (!when(c.Session))
                {
                    return ask(c);
                }

                c.Write(CadTexts.Format("cmd.system-variable.read-only", Name, Written(c)));
                c.Write(why);
                return Array.Empty<CadPrompt>();
            };
            _setFromLisp = (c, v) => when(c.Session) || setFromLisp(c, v);
            return this;
        }

        /// <summary>Gives the variable its own prompts for when its name is typed alone.</summary>
        internal CadSystemVariable Asking(Func<CadCommandContext, IEnumerable<CadPrompt>> own)
        {
            Own = own;
            return this;
        }

        /// <summary>Asks the new value as SETVAR does, "Enter new value for OSMODE &lt;4133&gt;:", and sets it; one read only says its value.</summary>
        internal IEnumerable<CadPrompt> Ask(CadCommandContext c)
        {
            if (_ask == null)
            {
                c.Write(CadTexts.Format("cmd.system-variable.read-only", Name, Written(c)));
                return Array.Empty<CadPrompt>();
            }

            return c.Session.HasSysVarObservers ? Observe(c, _ask(c)) : _ask(c);
        }

        /// <summary>
        /// The prompts of the variable, with the Changing and Changed events (and the reactors' sysVarWillChange and sysVarChanged)
        /// raised once the value an answer gave is set: told by the value read before and after the answer is taken, so the two come
        /// one after the other, both after it was written. An answer that gives the value the variable has raises both too, as
        /// AutoCAD 2021 does (<see cref="CadCommandSession.IsVariableGiven"/>); Enter raises neither.
        /// </summary>
        internal IEnumerable<CadPrompt> Observe(CadCommandContext c, IEnumerable<CadPrompt> prompts)
        {
            using (IEnumerator<CadPrompt> asking = prompts.GetEnumerator())
            {
                while (true)
                {
                    string was = GetEditText(c.Session, GetValue(c.Session));
                    object had = CadCodeHost.VariableTold == null ? null : ValueForLisp(c.Session);
                    c.Session.IsVariableGiven = false;
                    bool more = asking.MoveNext();
                    bool given = c.Session.IsVariableGiven;
                    c.Session.IsVariableGiven = false;

                    if (
                        given
                        || !string.Equals(GetEditText(c.Session, GetValue(c.Session)), was, StringComparison.Ordinal)
                    )
                    {
                        c.Session.RaiseSysVarChanging(Name, had);
                        c.Session.RaiseSysVarChanged(Name);
                    }

                    if (!more)
                    {
                        yield break;
                    }

                    yield return asking.Current;
                }
            }
        }

        /// <summary>
        /// A real number with the fewest digits, 15 to 17, that read back as the same number: 0.03937007874015748, 0.1, 25.4. The
        /// "R" format of .NET Framework gives 17 where 16 will do, so the digits are counted here.
        /// </summary>
        private static string RoundTrip(double value)
        {
            value += 0.0;
            string text = null;

            for (int digits = 15; digits <= 17; digits++)
            {
                text = value.ToString(
                    "G" + digits.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture
                );

                if (double.Parse(text, CultureInfo.InvariantCulture) == value)
                {
                    break;
                }
            }

            return text;
        }

        private static string EditPoint(GeoPoint3 point, bool withZ) =>
            RoundTrip(point.X) + "," + RoundTrip(point.Y) + (withZ ? "," + RoundTrip(point.Z) : string.Empty);

        /// <summary>
        /// An angle in the drawing's angle units with full round-trip precision so editing one part (such as degrees in
        /// degrees/minutes/seconds) preserves the exact remaining parts.
        /// </summary>
        private static string EditAngle(CadCommandSession session, double radians)
        {
            int aunits = session.Document.Database.Aunits;
            double degrees = radians * 180.0 / Math.PI;

            switch (aunits)
            {
                case 1:
                    return (degrees < 0.0 ? "-" : string.Empty)
                        + EditSexagesimal(Math.Abs(degrees), d => (degrees < 0.0 ? -d : d) * Math.PI / 180.0, radians);
                case 2:
                    return RoundTripAngle(radians * 200.0 / Math.PI, g => g * Math.PI / 200.0, radians) + "g";
                case 3:
                    return RoundTrip(radians) + "r";
                case 4:
                    double turned = degrees % 360.0;
                    turned = turned < 0.0 ? turned + 360.0 : turned;

                    if (turned >= 360.0)
                    {
                        turned = 0.0;
                    }

                    if (turned == 0.0 || turned == 90.0 || turned == 180.0 || turned == 270.0)
                    {
                        return turned == 0.0 ? "E"
                            : turned == 90.0 ? "N"
                            : turned == 180.0 ? "W"
                            : "S";
                    }

                    CadUnits.SurveyorBearing(turned, out string ns, out string ew, out double bearing);
                    double target = CadUnits.NormalizeAngle(radians);
                    return ns
                        + " "
                        + EditSexagesimal(
                            bearing,
                            off =>
                            {
                                double d =
                                    ns == "N"
                                        ? (ew == "E" ? 90.0 - off : 90.0 + off)
                                        : (ew == "E" ? 270.0 + off : 270.0 - off);
                                return d * Math.PI / 180.0;
                            },
                            target
                        )
                        + " "
                        + ew;
                default:
                    return RoundTripAngle(degrees, d => d * Math.PI / 180.0, radians);
            }
        }

        private static string RoundTripAngle(double displayed, Func<double, double> toRadians, double targetRadians)
        {
            displayed += 0.0;
            string text = null;

            for (int digits = 15; digits <= 17; digits++)
            {
                text = displayed.ToString(
                    "G" + digits.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture
                );
                double parsed = double.Parse(text, CultureInfo.InvariantCulture);

                if (parsed == displayed || toRadians(parsed) == targetRadians)
                {
                    break;
                }
            }

            return text;
        }

        private static string EditSexagesimal(double absDegrees, Func<double, double> toRadians, double targetRadians)
        {
            double whole = Math.Floor(absDegrees);
            double remainingMinutes = (absDegrees - whole) * 60.0;
            double minutes = Math.Floor(remainingMinutes);
            double seconds = (remainingMinutes - minutes) * 60.0;

            if (seconds >= 60.0)
            {
                seconds = 0.0;
                minutes += 1.0;
            }

            if (minutes >= 60.0)
            {
                minutes = 0.0;
                whole += 1.0;
            }

            string prefix =
                whole.ToString("0", CultureInfo.InvariantCulture)
                + "d"
                + minutes.ToString("0", CultureInfo.InvariantCulture)
                + "'";

            // Prefer the fewest decimal places of seconds (0 to 13) that read back to the exact same radians so values like
            // 12d34'56.789" stay clean while round-tripping without loss.
            for (int decimals = 0; decimals <= 13; decimals++)
            {
                string candidate = TrimDecimal(
                    seconds.ToString(
                        "F" + decimals.ToString(CultureInfo.InvariantCulture),
                        CultureInfo.InvariantCulture
                    )
                );
                double parsedSeconds = double.Parse(candidate, CultureInfo.InvariantCulture);

                if (parsedSeconds >= 60.0)
                {
                    double carriedMinutes = minutes + 1.0;
                    double carriedWhole = whole;

                    if (carriedMinutes >= 60.0)
                    {
                        carriedMinutes = 0.0;
                        carriedWhole += 1.0;
                    }

                    if (toRadians(carriedWhole + carriedMinutes / 60.0) == targetRadians)
                    {
                        return carriedWhole.ToString("0", CultureInfo.InvariantCulture)
                            + "d"
                            + carriedMinutes.ToString("0", CultureInfo.InvariantCulture)
                            + "'0\"";
                    }

                    continue;
                }

                if (toRadians(whole + minutes / 60.0 + parsedSeconds / 3600.0) == targetRadians)
                {
                    return prefix + candidate + "\"";
                }
            }

            // Expand any scientific notation into plain decimal digits because CadUnits.TryAngle's DMS reader takes plain decimals.
            return prefix + RoundTripPlain(seconds) + "\"";
        }

        internal static string RoundTripPlain(double value)
        {
            string text = RoundTrip(value);
            int exp = text.IndexOfAny(new[] { 'E', 'e' });

            if (exp < 0)
            {
                return text;
            }

            string mantissa = text.Substring(0, exp);
            int power = int.Parse(text.Substring(exp + 1), CultureInfo.InvariantCulture);
            bool negative = mantissa.StartsWith("-", StringComparison.Ordinal);

            if (negative)
            {
                mantissa = mantissa.Substring(1);
            }

            int dot = mantissa.IndexOf('.');
            string digits = dot >= 0 ? mantissa.Remove(dot, 1) : mantissa;
            int point = (dot >= 0 ? dot : digits.Length) + power;
            string plain;

            if (point <= 0)
            {
                plain = "0." + new string('0', -point) + digits;
            }
            else if (point >= digits.Length)
            {
                plain = digits + new string('0', point - digits.Length);
            }
            else
            {
                plain = digits.Substring(0, point) + "." + digits.Substring(point);
            }

            return negative ? "-" + plain : plain;
        }

        private static string TrimDecimal(string text)
        {
            if (text.IndexOf('.') < 0)
            {
                return text;
            }

            string trimmed = text.TrimEnd('0').TrimEnd('.');
            return trimmed.Length == 0 || trimmed == "-" ? "0" : trimmed;
        }

        internal static string Show(double value, bool plain) =>
            plain ? value.ToString("0.####", CultureInfo.InvariantCulture) : CadCommandContext.Length(value);

        internal static string Show(GeoPoint3 point, bool withZ) =>
            CadCommandContext.Length(point.X)
            + ","
            + CadCommandContext.Length(point.Y)
            + (withZ ? "," + CadCommandContext.Length(point.Z) : string.Empty);

        // The reals AutoCAD 2021 offers to four places whatever LUNITS and LUPREC are (GFCLRLUM to nine); every other real and
        // every point it offers as a length.
        private static readonly string[] Factors =
        {
            "CELTSCALE",
            "CMLSCALE",
            "DIMALTF",
            "DIMLFAC",
            "DIMTFAC",
            "DIMTVP",
            "GFCLRLUM",
            "HPGAPTOL",
            "HPSCALE",
            "LTSCALE",
            "TSPACEFAC",
        };

        /// <summary>The value SETVAR offers: ELEVATION -5.125 at LUPREC 2 as -5.13, LTSCALE 1 as 1.0000.</summary>
        private string Offered(CadCommandContext c, double value, bool plain) =>
            plain || Array.IndexOf(Factors, Name) >= 0 ? Show(value, plain) : c.FormatLength(value);

        private static string Offered(CadCommandContext c, GeoPoint3 point, bool withZ) =>
            Coordinate(c, point.X)
            + ","
            + Coordinate(c, point.Y)
            + (withZ ? "," + Coordinate(c, point.Z) : string.Empty);

        // A coordinate of a point offered. In decimal units AutoCAD 2021 writes one longer than 16 characters with an
        // exponent: -1234567.89100000 as -1.23456789E+06 at LUPREC 8, and 1234567.89100000 in full.
        private static string Coordinate(CadCommandContext c, double value)
        {
            string text = c.FormatLength(value);

            if (text.Length <= 16 || c.Database.Lunits != 2)
            {
                return text;
            }

            int places = Math.Max(0, Math.Min(c.Database.Luprec, 8));
            string digits = places == 0 ? "0" : "0." + new string('0', places);
            return value.ToString(digits + "E+00", CultureInfo.InvariantCulture);
        }

        /// <summary>Writes a refusal line, splitting on newlines when AutoCAD prints multiple lines (such as <c>*Invalid*</c>).</summary>
        private static void WriteRefusal(CadCommandContext c, string refused)
        {
            int nl = refused.IndexOf('\n');

            if (nl < 0)
            {
                c.Write(refused);
                return;
            }

            int start = 0;

            while (start <= refused.Length)
            {
                int next = refused.IndexOf('\n', start);

                if (next < 0)
                {
                    c.Write(refused.Substring(start));
                    return;
                }

                c.Write(refused.Substring(start, next - start));
                start = next + 1;
            }
        }

        private string Message => CadTexts.Format("cmd.system-variable.enter-new-value-for", Name);

        private static IEnumerable<CadPrompt> AskWhole(
            CadCommandContext c,
            CadSystemVariable variable,
            int least,
            int most,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, CadEditScope, int> set,
            string record,
            Func<CadCommandContext, int, string> check
        )
        {
            // A switch of 0 and 1 is refused as AutoCAD refuses ORTHOMODE 2; text, or a number not whole, as AutoCAD refuses
            // GRIDSTYLE abc and GRIDDISPLAY 2.5, in the same words.
            string range = variable._rangeRefusal
                ?? (
                    most == least + 1
                        ? CadTexts.Format(
                            "cmd.system-variable.requires-or-only",
                            least.ToString(CultureInfo.InvariantCulture),
                            most.ToString(CultureInfo.InvariantCulture)
                        )
                        : CadTexts.Format(
                            "cmd.common.requires-integer-between",
                            least.ToString(CultureInfo.InvariantCulture),
                            most.ToString(CultureInfo.InvariantCulture)
                        )
                );

            while (true)
            {
                int old = get(c.Session);
                yield return CadPrompt
                    .ForInteger(variable.Message, null, old.ToString(CultureInfo.InvariantCulture))
                    .Refusing(range);

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number < least || c.Input.Number > most)
                {
                    c.Write(range);
                    continue;
                }

                int value = (int)c.Input.Number;
                string refused = check?.Invoke(c, value);

                if (refused != null)
                {
                    c.Write(refused);
                    yield break;
                }

                c.Session.IsVariableGiven = value == old;

                if (value != old || variable._setsSameValue || variable.IsAbsent(c.Session))
                {
                    if (
                        variable.Store(
                            c,
                            record,
                            old.ToString(CultureInfo.InvariantCulture),
                            value.ToString(CultureInfo.InvariantCulture),
                            s => set(c, s, value),
                            () => set(c, null, old)
                        )
                        && variable._regenerates
                        && !c.Session.IsCapturingVariable
                    )
                    {
                        c.Write(CadTexts.Get("cmd.common.regenerating"));
                    }
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskReal(
            CadCommandContext c,
            CadSystemVariable variable,
            RealBound bound,
            bool plain,
            double most,
            Func<CadCommandSession, double> get,
            Action<CadCommandContext, double> set,
            string record,
            Func<double, string> check,
            bool reprompt
        )
        {
            while (true)
            {
                double old = get(c.Session);
                yield return CadPrompt.ForDistance(variable.Message, null, null, variable.Offered(c, old, plain));

                if (
                    c.Input.Kind != CadInputKind.Number
                    || double.IsNaN(c.Input.Number)
                    || double.IsInfinity(c.Input.Number)
                )
                {
                    yield break;
                }

                double value = c.Input.Number;
                string refused = check?.Invoke(value);

                if (refused != null)
                {
                    WriteRefusal(c, refused);

                    if (reprompt)
                    {
                        continue;
                    }

                    yield break;
                }

                if (bound == RealBound.Positive && !(value > 0.0))
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                if (bound == RealBound.NonNegative && value < 0.0)
                {
                    // AutoCAD 2021 refuses FILLETRAD -5 so, and asks no more.
                    c.Write(CadTexts.Line("cmd.common.cannot-set", variable.Name));
                    c.Write("*Invalid*");
                    yield break;
                }

                if (value > most)
                {
                    c.Write(CadTexts.Line("cmd.system-variable.value-must-be-at-most", Show(most, true)));
                    continue;
                }

                c.Session.IsVariableGiven = value == old;

                if (value != old)
                {
                    variable.Store(
                        c,
                        record,
                        CadCommands.Values(old),
                        CadCommands.Values(value),
                        () => set(c, value),
                        () => set(c, old)
                    );
                }

                yield break;
            }
        }

        /// <summary>An angle in the angle units of the session's drawing, as AutoCAD shows SNAPANG: 30, or 0.52r at AUNITS 3.</summary>
        private static string ShowAngle(CadCommandSession session, double radians)
        {
            DxfDatabase database = session.Document.Database;
            return CadUnits.Angle(radians, database.Aunits, database.Auprec);
        }

        private static IEnumerable<CadPrompt> AskAngle(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, double> get,
            Action<CadCommandContext, double> set,
            string record,
            bool plain,
            Func<double, string> check
        )
        {
            double old = get(c.Session);
            CadPrompt prompt = CadPrompt.ForAngle(variable.Message, null, null, ShowAngle(c.Session, old));
            yield return plain ? prompt.Plain() : prompt;

            if (
                c.Input.Kind != CadInputKind.Number
                || double.IsNaN(c.Input.Number)
                || double.IsInfinity(c.Input.Number)
            )
            {
                yield break;
            }

            double value = CadUnits.NormalizeAngle(c.Input.Number);
            string refused = check?.Invoke(value);

            if (refused != null)
            {
                WriteRefusal(c, refused);
                yield break;
            }

            c.Session.IsVariableGiven = value == old;

            if (value != old)
            {
                variable.Store(
                    c,
                    record,
                    CadCommands.Values(old),
                    CadCommands.Values(value),
                    () => set(c, value),
                    () => set(c, old)
                );
            }
        }

        /// <summary>
        /// Makes the prompt of a text variable a prompt for a line of text, where a space is part of the answer, as SETVAR does for
        /// DIMPOST, POLARADDANG or CANNOSCALE; one that is not asks for a name, which a space ends, as CLAYER or TEXTSTYLE do.
        /// </summary>
        /// <returns>The variable.</returns>
        internal CadSystemVariable AllowingSpaces()
        {
            _spaces = true;
            return this;
        }

        private static CadPrompt Asking(CadSystemVariable variable, string message, string offered)
        {
            CadPrompt prompt = CadPrompt.ForString(message, offered);
            return variable._spaces ? prompt.AllowingSpaces() : prompt;
        }

        private static IEnumerable<CadPrompt> AskText(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandContext, string, string> take,
            bool reprompt
        )
        {
            while (true)
            {
                yield return Asking(variable, variable.Message, variable.GetValue(c.Session));

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = variable._spaces ? c.Input.Text : c.Input.Text.Trim().Trim('"');
                string refused = variable.TakeWithUndo(c, typed, null, take);

                c.Session.IsVariableGiven = string.IsNullOrEmpty(refused);

                // An edit refused has said why already; the reason given is written where there is one.
                if (!string.IsNullOrEmpty(refused))
                {
                    foreach (string line in refused.Split('\n'))
                    {
                        c.Write(line);
                    }

                    if (reprompt)
                    {
                        continue;
                    }
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskOptional(
            CadCommandContext c,
            CadSystemVariable variable,
            string none,
            Func<CadCommandContext, string, string> take,
            bool reprompt
        )
        {
            while (true)
            {
                yield return Asking(
                    variable,
                    CadTexts.Format("cmd.system-variable.or-for", variable.Message, none),
                    variable.GetValue(c.Session)
                );

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string raw = c.Input.Text;
                string trimmed = raw.Trim();
                string value = trimmed == "." ? string.Empty : (variable._spaces ? raw : trimmed.Trim('"'));
                string refused = variable.TakeWithUndo(c, value, none, take);
                c.Session.IsVariableGiven = string.IsNullOrEmpty(refused);

                if (!string.IsNullOrEmpty(refused))
                {
                    c.Write(refused);

                    if (reprompt)
                    {
                        continue;
                    }
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskOptionalText(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<string> get,
            Func<string, bool> take
        )
        {
            yield return Asking(
                variable,
                CadTexts.Format("cmd.system-variable.or-for-none", variable.Message),
                variable.GetValue(c.Session)
            );

            if (c.Input.Kind != CadInputKind.Text)
            {
                yield break;
            }

            string typed = c.Input.Text.Trim();

            if (variable.TakeBoolWithUndo(c, typed == "." ? string.Empty : typed, get, take))
            {
                c.Session.IsVariableGiven = true;
            }
            else
            {
                c.Write(CadTexts.Format("cmd.common.cannot-set", variable.Name));
            }
        }

        private static IEnumerable<CadPrompt> AskTransparency(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, int> get,
            Action<CadCommandContext, int> set,
            string record
        )
        {
            string refused = CadTexts.Get("cmd.system-variable.requires-an-integer-between-0-and");

            while (true)
            {
                int old = get(c.Session);
                yield return CadPrompt
                    .ForInteger(variable.Message, null, CadProperties.TransparencyTextFromCode(old))
                    .Hiding("ByLayer", "ByBlock")
                    .Refusing(refused);

                int value;

                if (c.Input.Is("ByLayer"))
                {
                    value = -1;
                }
                else if (c.Input.Is("ByBlock"))
                {
                    value = -2;
                }
                else if (c.Input.Kind == CadInputKind.Number && c.Input.Number >= -2.0 && c.Input.Number <= 90.0)
                {
                    value = (int)c.Input.Number;
                }
                else if (c.Input.Kind == CadInputKind.Number)
                {
                    c.Write(refused);
                    continue;
                }
                else
                {
                    yield break;
                }

                c.Session.IsVariableGiven = value == old;

                if (value != old)
                {
                    variable.Store(
                        c,
                        record,
                        CadProperties.TransparencyTextFromCode(old),
                        CadProperties.TransparencyTextFromCode(value),
                        () => set(c, value),
                        () => set(c, old)
                    );
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskSwitch(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, bool> get,
            Action<CadCommandContext, bool> set,
            string record,
            Func<CadCommandSession, bool, bool> shouldStore,
            Action<CadCommandContext, bool> onApplied
        )
        {
            string refused = CadTexts.Get("cmd.system-variable.requires-0-or-1-only-or");

            while (true)
            {
                bool old = get(c.Session);
                yield return CadPrompt
                    .ForInteger(variable.Message, null, old ? "ON" : "OFF")
                    .Hiding("ON", "OFF")
                    .Refusing(refused);

                bool value;

                if (c.Input.Is("ON") || c.Input.Is("OFF"))
                {
                    value = c.Input.Is("ON");
                }
                else if (c.Input.Kind == CadInputKind.Number && (c.Input.Number == 0.0 || c.Input.Number == 1.0))
                {
                    value = c.Input.Number == 1.0;
                }
                else if (c.Input.Kind == CadInputKind.Number)
                {
                    c.Write(refused);
                    continue;
                }
                else
                {
                    yield break;
                }

                c.Session.IsVariableGiven = value == old;

                bool store =
                    shouldStore != null ? shouldStore(c.Session, value) : value != old || variable.IsAbsent(c.Session);

                if (
                    !store
                    || variable.Store(
                        c,
                        record,
                        old ? "1" : "0",
                        value ? "1" : "0",
                        () => set(c, value),
                        () => set(c, old)
                    )
                )
                {
                    onApplied?.Invoke(c, value);
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskPointTaken(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<GeoPoint2> get,
            Func<GeoPoint2, bool> take
        )
        {
            GeoPoint3 last = c.Session.LastPoint3;
            yield return CadPrompt
                .ForPoint(variable.Message, null, null, Offered(c, P3(get()), false))
                .MeasuringFromLastPoint()
                .Planar()
                .Refusing(CadTexts.Get("cmd.common.invalid-2d-point"));

            // The point typed is the variable's value, not a point given: AutoCAD 2021 leaves LASTPOINT where it was.
            c.Session.SetLastPoint(last);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            if (variable.TakePointWithUndo(c, c.Input.Point, get, take))
            {
                c.Session.IsVariableGiven = true;
            }
            else
            {
                c.Write(CadTexts.Format("cmd.common.cannot-set", variable.Name));
            }
        }

        private static IEnumerable<CadPrompt> AskPoint3(
            CadCommandContext c,
            CadSystemVariable variable,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint3> set,
            string record,
            Func<CadCommandContext, string> readOnly,
            bool inUcs
        )
        {
            string refused = readOnly?.Invoke(c);

            if (refused != null)
            {
                c.Write(CadTexts.Format("cmd.system-variable.read-only", variable.Name, variable.Written(c)));
                c.Write(refused);
                yield break;
            }

            GeoPoint3 old = get(c.Session);
            GeoPoint3 last = c.Session.LastPoint3;
            CadPrompt prompt = CadPrompt
                .ForPoint(variable.Message, null, null, Offered(c, old, true))
                .MeasuringFromLastPoint();
            yield return prompt;

            // The point typed is the variable's value, not a point given: AutoCAD 2021 leaves LASTPOINT where it was.
            c.Session.SetLastPoint(last);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint3 world = CadCommands.InputPoint3(c);
            GeoPoint3 value = inUcs ? c.Session.Ucs.ToUcs(world) : world;

            c.Session.IsVariableGiven = (value - old).Length <= c.Session.Tolerance.EqualPoint;

            if ((value - old).Length > c.Session.Tolerance.EqualPoint)
            {
                variable.Store(
                    c,
                    record,
                    CadCommands.Values(old.X, old.Y, old.Z),
                    CadCommands.Values(value.X, value.Y, value.Z),
                    () => set(c, value),
                    () => set(c, old)
                );
            }
        }

        private static IEnumerable<CadPrompt> AskPoint(
            CadCommandContext c,
            CadSystemVariable variable,
            bool withZ,
            Func<CadCommandSession, GeoPoint3> get,
            Action<CadCommandContext, GeoPoint2> set,
            string record,
            Func<CadCommandContext, string> readOnly
        )
        {
            string refused = readOnly?.Invoke(c);

            if (refused != null)
            {
                c.Write(CadTexts.Format("cmd.system-variable.read-only", variable.Name, variable.Written(c)));
                c.Write(refused);
                yield break;
            }

            GeoPoint3 old = get(c.Session);
            GeoPoint3 last = c.Session.LastPoint3;
            CadPrompt prompt = CadPrompt
                .ForPoint(variable.Message, null, null, Offered(c, old, withZ))
                .MeasuringFromLastPoint();

            // A point of two coordinates is refused as AutoCAD refuses SNAPBASE abc or SNAPBASE 1,2,3.
            yield return withZ ? prompt : prompt.Planar().Refusing(CadTexts.Get("cmd.common.invalid-2d-point"));

            // The point typed is the variable's value, not a point given: AutoCAD 2021 leaves LASTPOINT where it was.
            c.Session.SetLastPoint(last);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 value = variable.KeptInUcs ? c.Session.Ucs.ToUcs(c.Input.Point) : c.Input.Point;

            // A point within the tolerance of the one kept is the same point, and changes nothing.
            if ((value - new GeoPoint2(old.X, old.Y)).Length > c.Session.Tolerance.EqualPoint)
            {
                variable.Store(
                    c,
                    record,
                    CadCommands.Values(old.X, old.Y),
                    CadCommands.Values(value.X, value.Y),
                    () => set(c, value),
                    () => set(c, new GeoPoint2(old.X, old.Y))
                );
            }
        }

        /// <summary>Sets a value: in the drawing as one step of undo, recorded as a setting changed; of the session or app as a lightweight replay step unless <see cref="WithoutUndo"/>.</summary>
        private bool Store(CadCommandContext c, string record, string old, string value, Action set, Action revert) =>
            Store(c, record, old, value, _ => set(), revert);

        private bool Store(
            CadCommandContext c,
            string record,
            string old,
            string value,
            Action<CadEditScope> set,
            Action revert
        )
        {
            if (!IsInDrawingNow(c.Database))
            {
                if (_noUndo)
                {
                    set(null);
                    return true;
                }

                return StoreMemory(
                    c,
                    record ?? Name,
                    old,
                    value,
                    () => set(null),
                    revert,
                    !IsInDrawing && Storage == CadVariableStorage.Drawing
                );
            }

            var main = new CadEditRecord(_recordKind, null, record ?? "$" + Name, old, value);

            if (_framesOf != null)
            {
                main.Redrawn = _framesOf(c.Document, main.Property);
                main.RedrawsFrames = true;
            }

            CadEditRecord also = _alsoRecord?.Invoke(
                c.Session,
                int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture)
            );
            return c.Apply(
                also == null ? new[] { main }
                    : _alsoAlone ? new[] { also }
                    : new[] { main, also },
                set
            ).Succeeded;
        }

        /// <summary>Records an in-memory system variable change as a lightweight replay step (no drawing snapshot), marking the drawing modified when requested.</summary>
        internal static bool StoreMemory(
            CadCommandContext c,
            string record,
            string old,
            string value,
            Action applyNew,
            Action applyOld,
            bool marksModified
        )
        {
            if (c.Session.IsRunning)
            {
                c.OpenUndoStep();
            }

            bool applied = false;
            return c
                .Document.RecordSetting(
                    c.Command.Name,
                    record,
                    () => applied ? value : old,
                    () =>
                    {
                        applied = true;
                        applyNew();
                    },
                    (_, forward) => (forward ? applyNew : applyOld)(),
                    false,
                    true,
                    true,
                    marksModified
                )
                .Succeeded;
        }

        private string TakeWithUndo(
            CadCommandContext c,
            string typed,
            string none,
            Func<CadCommandContext, string, string> take
        )
        {
            if (IsInDrawingNow(c.Database) || _noUndo || _customUndo)
            {
                return take(c, typed);
            }

            string oldText = Unquoted(GetValue(c.Session));
            string oldTyped =
                none != null && !_keepsItsWords && string.Equals(oldText, none, StringComparison.Ordinal)
                    ? string.Empty
                    : oldText;
            string refused = null;

            if (c.Session.IsRunning)
            {
                c.OpenUndoStep();
            }

            CadEditResult recorded = c.Document.RecordSetting(
                c.Command.Name,
                Name,
                () => GetValue(c.Session),
                () => refused = take(c, typed),
                (_, forward) => take(c, forward ? typed : oldTyped),
                false,
                false,
                true,
                !IsInDrawing && Storage == CadVariableStorage.Drawing
            );
            return refused ?? (recorded.Succeeded ? null : recorded.Message);
        }

        private bool TakeBoolWithUndo(CadCommandContext c, string typed, Func<string> get, Func<string, bool> take)
        {
            if (_noUndo)
            {
                return take(typed);
            }

            string oldValue = get();
            bool accepted = false;

            if (c.Session.IsRunning)
            {
                c.OpenUndoStep();
            }

            CadEditResult recorded = c.Document.RecordSetting(
                c.Command.Name,
                Name,
                () => GetValue(c.Session),
                () => accepted = take(typed),
                (_, forward) => take(forward ? typed : oldValue),
                false,
                false,
                true,
                Storage == CadVariableStorage.Drawing
            );
            return recorded.Succeeded && accepted;
        }

        private bool TakePointWithUndo(
            CadCommandContext c,
            GeoPoint2 value,
            Func<GeoPoint2> get,
            Func<GeoPoint2, bool> take
        )
        {
            if (_noUndo)
            {
                return take(value);
            }

            GeoPoint2 old = get();
            bool accepted = false;

            if (c.Session.IsRunning)
            {
                c.OpenUndoStep();
            }

            CadEditResult recorded = c.Document.RecordSetting(
                c.Command.Name,
                Name,
                () => EditPoint(P3(get()), false),
                () => accepted = take(value),
                (_, forward) => take(forward ? value : old),
                false,
                false,
                true,
                Storage == CadVariableStorage.Drawing
            );
            return recorded.Succeeded && accepted;
        }
    }
}
