using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Mcp
{
    /// <summary>One step of a <see cref="CommandScript"/>.</summary>
    internal sealed class ScriptStep
    {
        public ScriptStep(string kind, string text, IReadOnlyList<string> handles, string what, CadMakeArgs args)
        {
            Kind = kind;
            Text = text;
            Handles = handles;
            What = what;
            Args = args;
        }

        /// <summary>Gets the kind: <c>word</c>, <c>text</c>, <c>pick</c>, <c>enter</c> or <c>make</c>.</summary>
        public string Kind { get; }

        public string Text { get; }

        public IReadOnlyList<string> Handles { get; }

        public string What { get; }

        public CadMakeArgs Args { get; }
    }

    /// <summary>
    /// What a tool types on the command line of a drawing, built from numbers, handles and names the tool has checked: a command,
    /// its answers one at a time, the objects it asks for by handle, and (between commands) an edit of the core. No text of the
    /// caller's reaches a command line except as one answer to a prompt for words.
    /// </summary>
    internal sealed class CommandScript
    {
        private readonly List<ScriptStep> _steps = new List<ScriptStep>();

        public IReadOnlyList<ScriptStep> Steps => _steps;

        /// <summary>Starts a command, or answers a prompt with a word (a keyword, a name with no space, a number).</summary>
        public CommandScript Word(string word)
        {
            if (
                string.IsNullOrWhiteSpace(word)
                || word.IndexOfAny(new[] { ' ', '\t', '\r', '\n', '"', ';', '\u001b' }) >= 0
                || word[0] == '(' // AutoLISP
                || word[0] == '!' // the value of a LISP symbol
                || word[0] == '\'' // a transparent command
            )
            {
                throw new ArgumentException(
                    "A word of a command is not empty, holds no space or quote and does not start with ( ! or ': \""
                        + word
                        + "\"."
                );
            }

            _steps.Add(new ScriptStep("word", word, null, null, null));
            return this;
        }

        /// <summary>Answers a prompt for words with a whole line, spaces and all.</summary>
        public CommandScript Text(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Any(char.IsControl))
            {
                throw new ArgumentException("The words are one line, not empty and hold no control character.");
            }

            _steps.Add(new ScriptStep("text", text, null, null, null));
            return this;
        }

        /// <summary>Answers with a number, written so that it reads back as it is.</summary>
        public CommandScript Number(double value)
        {
            if (!double.IsFinite(value))
            {
                throw new ArgumentException("A number of a command must be finite.");
            }

            return Word(value.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Answers a prompt for an angle with degrees counted counter-clockwise from east, typed with <c>&lt;&lt;</c> so that
        /// AUNITS, ANGBASE and ANGDIR of the drawing do not change what it means.
        /// </summary>
        public CommandScript PlainAngle(double degrees)
        {
            if (!double.IsFinite(degrees))
            {
                throw new ArgumentException("An angle of a command must be finite.");
            }

            return Word("<<" + degrees.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>Answers with a point, typed as <c>x,y</c>: where a prompt asks for objects it picks at that place.</summary>
        public CommandScript Point(double x, double y)
        {
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                throw new ArgumentException("The coordinates of a point must be finite.");
            }

            return Word(
                x.ToString("R", CultureInfo.InvariantCulture) + "," + y.ToString("R", CultureInfo.InvariantCulture)
            );
        }

        /// <summary>Answers an object prompt with objects of the drawing, by handle.</summary>
        public CommandScript Pick(IReadOnlyList<string> handles)
        {
            if (handles == null || handles.Count == 0)
            {
                throw new ArgumentException("Give at least one handle.");
            }

            _steps.Add(new ScriptStep("pick", null, handles, null, null));
            return this;
        }

        /// <summary>Presses Enter.</summary>
        public CommandScript Enter()
        {
            _steps.Add(new ScriptStep("enter", null, null, null, null));
            return this;
        }

        /// <summary>Makes an edit of the core (<see cref="CadMake"/>) between commands.</summary>
        public CommandScript Make(string what, CadMakeArgs args)
        {
            _steps.Add(new ScriptStep("make", null, null, what, args));
            return this;
        }
    }

    /// <summary>
    /// What a backend adds to <see cref="IDrawingBackend"/> for the tools of the second phase: a command script, an edit of the core,
    /// records and objects in one step, layer looks and redo. The two backends implement it beside the first interface.
    /// </summary>
    internal interface IDrawingEditing
    {
        /// <summary>
        /// Types the script on the command line of the drawing and gives what the command line wrote. A command still asking for
        /// more at the end is cancelled and refused with what it asked; a pick the prompt did not take is refused.
        /// </summary>
        string Run(CommandScript script);

        /// <summary>
        /// Runs work as one undo step, whatever commands and edits it makes. Where the work fails, a drawing file takes all of it
        /// back; so does a drawing of an app that announces <c>undoGroupCancel</c>, whose step list is left as it was, while one of an
        /// older version keeps what was made before the failure (undo takes it back).
        /// </summary>
        void Group(Action work);

        /// <summary>The objects of the handles the drawing has, whatever the layout, as the tools read them (a copy for the app).</summary>
        IReadOnlyList<EntityRef> Objects(IReadOnlyList<string> handles);

        /// <summary>Makes an edit of the core and gives what it returns.</summary>
        IReadOnlyList<string> Make(string what, CadMakeArgs args);

        /// <summary>What was said of the last <see cref="Make"/> beyond its results; empty where nothing.</summary>
        IReadOnlyList<string> MadeNotices { get; }

        /// <summary>
        /// Whether an edit of the core is made by the app itself, from what it holds, so that nothing the edit reads crosses to this
        /// server: true for an app that announces the edit, false for a drawing file and for an app of an older version.
        /// </summary>
        bool MakesInApp(string what);

        /// <summary>
        /// As one undo step: brings in the text styles, linetypes, dimension styles and blocks of a small drawing that the drawing
        /// has not, adds objects to a layout, and erases objects. Gives the handles of the objects added, in order.
        /// </summary>
        IReadOnlyList<string> Apply(
            DxfDatabase records,
            IReadOnlyList<DxfEntity> add,
            string layout,
            IReadOnlyList<string> erase
        );

        /// <summary>Changes the look of a layer the drawing has, as one undo step.</summary>
        void ModifyLayer(LayerRow look);

        /// <summary>Sets a system variable of the drawing, such as <c>MLEADERSCALE</c>.</summary>
        void SetVariable(string name, object value);

        /// <summary>Makes a layer the current one.</summary>
        void SetCurrentLayer(string name);

        /// <summary>Shows a layout (or Model), making it the one new work goes to.</summary>
        void SetCurrentLayout(string name);

        /// <summary>Takes the last undone step forward again; false when there was none.</summary>
        bool Redo();

        /// <summary>
        /// Offsets a curve by the drawing's own edit, with no command typed, as OFFSET does with its Through and Erase options: to the
        /// side of the point by the distance, or through the point where there is none; the curve erased where asked. False, with
        /// nothing done, where the drawing cannot (a drawing file, an app of an older version): the tool then types OFFSET.
        /// </summary>
        /// <param name="handle">The handle of the curve.</param>
        /// <param name="point">The point on the side to offset to, or to go through.</param>
        /// <param name="distance">The distance above nought; null for through the point.</param>
        /// <param name="eraseSource">Whether the curve is erased.</param>
        /// <param name="made">The handles of the curves added, where the offset was made.</param>
        /// <returns>True where the offset was made.</returns>
        bool TryOffset(
            string handle,
            GeoPoint2 point,
            double? distance,
            bool eraseSource,
            out IReadOnlyList<string> made
        );

        /// <summary>Adds a layout on a sheet of the plotter's list (ISO A3 where null), as the core does (<see cref="CadLayouts.Add"/>), with no command typed.</summary>
        void AddLayout(string name, string paper, bool landscape);

        /// <summary>Adds a viewport to a layout showing model space at a scale (<c>1:10</c>), as the core does (<see cref="CadLayouts.AddViewport"/>), and gives its handle.</summary>
        string AddViewport(
            string layout,
            IReadOnlyList<double> frame,
            string scale,
            IReadOnlyList<double> center,
            IReadOnlyList<string> frozenLayers
        );
    }
}
