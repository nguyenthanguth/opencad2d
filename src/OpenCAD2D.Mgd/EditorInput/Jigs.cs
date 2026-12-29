using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;

// AutoCAD 2021 declares GetDefaultValueString as a protected member of sealed classes too.
#pragma warning disable CS0628

namespace OpenCAD2D.EditorInput
{
    /// <summary>
    /// What is dragged while a question is asked, as AutoCAD's <c>Jig</c>: <see cref="Editor.Drag(Jig)"/> calls
    /// <see cref="Sampler"/>, which asks with a <c>Acquire</c> call of <see cref="JigPrompts"/> and keeps what it is given.
    /// In a window it is called at each move of the cursor, the <c>Acquire</c> giving the point under it; and once with the
    /// answer. With no window (a script, a test) it is called once, with the answer.
    /// </summary>
    public abstract class Jig
    {
        private protected Jig() { }

        /// <summary>Asks for the next position and keeps it.</summary>
        /// <param name="prompts">What asks.</param>
        /// <returns>OK where what was kept changed, NoChange where nothing did, Cancel to take nothing.</returns>
        protected abstract SamplerStatus Sampler(JigPrompts prompts);

        internal SamplerStatus Sample(JigPrompts prompts) => Sampler(prompts);

        // What a sample that changed something does with it.
        internal virtual void Apply() { }

        // What is shown under the cursor after it.
        internal abstract void Show(ShapePicture picture, ShapeContext context);
    }

    /// <summary>A jig of one entity, as AutoCAD's <c>EntityJig</c>: <see cref="Update"/> moves it to what was sampled.</summary>
    public abstract class EntityJig : Jig
    {
        /// <summary>Makes a jig of an entity.</summary>
        /// <param name="entity">The entity dragged, in a drawing or not.</param>
        protected EntityJig(Entity entity) => Entity = entity ?? throw new ArgumentNullException(nameof(entity));

        /// <summary>Gets the entity dragged.</summary>
        protected Entity Entity { get; }

        /// <summary>Puts the entity where the last sample said.</summary>
        /// <returns>True; AutoCAD 2021 reads nothing from it.</returns>
        protected abstract bool Update();

        internal override void Apply() => Update();

        internal override void Show(ShapePicture picture, ShapeContext context) => picture.Add(Entity);
    }

    /// <summary>A jig that draws what is dragged itself, as AutoCAD's <c>DrawJig</c>.</summary>
    public abstract class DrawJig : Jig
    {
        /// <summary>Makes a jig.</summary>
        protected DrawJig() { }

        /// <summary>Draws what the last sample made.</summary>
        /// <param name="draw">What draws.</param>
        /// <returns>True; AutoCAD reads nothing from it that the app uses.</returns>
        protected abstract bool WorldDraw(WorldDraw draw);

        /// <summary>Draws what depends on the view, after <see cref="WorldDraw"/> returned false.</summary>
        /// <param name="draw">What it draws with.</param>
        protected virtual void ViewportDraw(ViewportDraw draw) { }

        internal override void Show(ShapePicture picture, ShapeContext context)
        {
            var traits = new ShapeTraits();

            if (!WorldDraw(new ShapeWorldDraw(picture, traits, context)))
            {
                ViewportDraw(new ShapeViewportDraw(picture, traits, context));
            }
        }
    }

    /// <summary>A question of a jig, as AutoCAD's <c>JigPromptOptions</c>.</summary>
    public abstract class JigPromptOptions : PromptOptions
    {
        private UserInputControls _controls;
        private CursorType _cursor = CursorType.Crosshair;

        /// <summary>Makes a question with no message.</summary>
        protected JigPromptOptions()
            : base(string.Empty) { }

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        protected JigPromptOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        protected JigPromptOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets what is taken and how.</summary>
        public UserInputControls UserInputControls
        {
            get => _controls;
            set => Change(ref _controls, value);
        }

        /// <summary>Gets or sets the cursor asked for; only <c>RubberBand</c> changes what is drawn.</summary>
        public CursorType Cursor
        {
            get => _cursor;
            set => Change(ref _cursor, value);
        }
    }

    /// <summary>A question of a jig for a place, a length or an angle.</summary>
    public abstract class JigPromptGeometryOptions : JigPromptOptions
    {
        private Point3d _base;
        private bool _useBase;

        /// <summary>Makes a question with no message.</summary>
        public JigPromptGeometryOptions() { }

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        public JigPromptGeometryOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        public JigPromptGeometryOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the point measured from, in world coordinates.</summary>
        public Point3d BasePoint
        {
            get => _base;
            set => Change(ref _base, value);
        }

        /// <summary>Gets or sets whether <see cref="BasePoint"/> is used.</summary>
        public bool UseBasePoint
        {
            get => _useBase;
            set => Change(ref _useBase, value);
        }
    }

    /// <summary>A question of a jig for a point.</summary>
    public sealed class JigPromptPointOptions : JigPromptGeometryOptions
    {
        private Point3d? _fallback;

        /// <summary>Makes a question with no message.</summary>
        public JigPromptPointOptions() { }

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        public JigPromptPointOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        public JigPromptPointOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the point Enter gives where <c>NullResponseAccepted</c>.</summary>
        public Point3d DefaultValue
        {
            get => _fallback ?? throw Unset();
            set
            {
                Point3d? fallback = value;
                Change(ref _fallback, fallback);
            }
        }

        internal override bool HasDefaultValue => _fallback.HasValue;

        internal override string DefaultText() => DefaultValue.ToString();

        internal static NullReferenceException Unset() => new NullReferenceException("DefaultValue is not set.");
    }

    /// <summary>A question of a jig for a distance.</summary>
    public sealed class JigPromptDistanceOptions : JigPromptGeometryOptions
    {
        private double? _fallback;

        /// <summary>Makes a question with no message.</summary>
        public JigPromptDistanceOptions() { }

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        public JigPromptDistanceOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        public JigPromptDistanceOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the distance Enter gives where <c>NullResponseAccepted</c>.</summary>
        public double DefaultValue
        {
            get => _fallback ?? throw JigPromptPointOptions.Unset();
            set
            {
                double? fallback = value;
                Change(ref _fallback, fallback);
            }
        }

        /// <summary>Gets the default distance as the command line writes it.</summary>
        /// <returns>The text.</returns>
        protected new string GetDefaultValueString() => DefaultText();

        internal override bool HasDefaultValue => _fallback.HasValue;

        internal override string DefaultText() => Length(DefaultValue, false);
    }

    /// <summary>A question of a jig for an angle.</summary>
    public sealed class JigPromptAngleOptions : JigPromptGeometryOptions
    {
        private double? _fallback;

        /// <summary>Makes a question with no message.</summary>
        public JigPromptAngleOptions() { }

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        public JigPromptAngleOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        public JigPromptAngleOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the angle Enter gives where <c>NullResponseAccepted</c>, in radians.</summary>
        public double DefaultValue
        {
            get => _fallback ?? throw JigPromptPointOptions.Unset();
            set
            {
                double? fallback = value;
                Change(ref _fallback, fallback);
            }
        }

        /// <summary>Gets the default angle as the command line writes it.</summary>
        /// <returns>The text.</returns>
        protected new string GetDefaultValueString() => DefaultText();

        internal override bool HasDefaultValue => _fallback.HasValue;

        internal override string DefaultText() => AngleText(DefaultValue);
    }

    /// <summary>A question of a jig for a text.</summary>
    public sealed class JigPromptStringOptions : JigPromptOptions
    {
        private string _fallback;

        /// <summary>Makes a question with no message.</summary>
        public JigPromptStringOptions() { }

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        public JigPromptStringOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        public JigPromptStringOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the text written in angle brackets; Enter gives an empty text, as AutoCAD 2021.</summary>
        public string DefaultValue
        {
            get => _fallback ?? throw JigPromptPointOptions.Unset();
            set => Change(ref _fallback, value);
        }

        internal override bool HasDefaultValue => _fallback != null;

        internal override string DefaultText() => _fallback;
    }

    /// <summary>
    /// What a <see cref="Jig.Sampler"/> asks with, as AutoCAD's <c>JigPrompts</c>. Points are world coordinates, angles
    /// radians.
    /// </summary>
    public sealed class JigPrompts
    {
        private readonly Editor.JigDrag _drag;

        internal JigPrompts(Editor.JigDrag drag) => _drag = drag;

        /// <summary>Asks for a point.</summary>
        /// <returns>The answer.</returns>
        public PromptPointResult AcquirePoint() => AcquirePoint(new JigPromptPointOptions());

        /// <summary>Asks for a point.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult AcquirePoint(string message) => AcquirePoint(new JigPromptPointOptions(message));

        /// <summary>Asks for a point, with keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult AcquirePoint(string messageAndKeywords, string globalKeywords) =>
            AcquirePoint(new JigPromptPointOptions(messageAndKeywords, globalKeywords));

        /// <summary>Asks for a point.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult AcquirePoint(JigPromptPointOptions options) =>
            (PromptPointResult)_drag.Acquire(options ?? throw new ArgumentNullException(nameof(options)));

        /// <summary>Asks for a distance.</summary>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireDistance() => AcquireDistance(new JigPromptDistanceOptions());

        /// <summary>Asks for a distance.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireDistance(string message) =>
            AcquireDistance(new JigPromptDistanceOptions(message));

        /// <summary>Asks for a distance, with keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireDistance(string messageAndKeywords, string globalKeywords) =>
            AcquireDistance(new JigPromptDistanceOptions(messageAndKeywords, globalKeywords));

        /// <summary>Asks for a distance: a number, or a point measured from the base point or the last point.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireDistance(JigPromptDistanceOptions options) =>
            (PromptDoubleResult)_drag.Acquire(options ?? throw new ArgumentNullException(nameof(options)));

        /// <summary>Asks for an angle.</summary>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireAngle() => AcquireAngle(new JigPromptAngleOptions());

        /// <summary>Asks for an angle.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireAngle(string message) => AcquireAngle(new JigPromptAngleOptions(message));

        /// <summary>Asks for an angle, with keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult AcquireAngle(string messageAndKeywords, string globalKeywords) =>
            AcquireAngle(new JigPromptAngleOptions(messageAndKeywords, globalKeywords));

        /// <summary>Asks for an angle: a number, or the direction of a point.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer, in radians.</returns>
        public PromptDoubleResult AcquireAngle(JigPromptAngleOptions options) =>
            (PromptDoubleResult)_drag.Acquire(options ?? throw new ArgumentNullException(nameof(options)));

        /// <summary>Asks for a text.</summary>
        /// <returns>The answer.</returns>
        public PromptResult AcquireString() => AcquireString(new JigPromptStringOptions());

        /// <summary>Asks for a text.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptResult AcquireString(string message) => AcquireString(new JigPromptStringOptions(message));

        /// <summary>Asks for a text, with keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        /// <returns>The answer.</returns>
        public PromptResult AcquireString(string messageAndKeywords, string globalKeywords) =>
            AcquireString(new JigPromptStringOptions(messageAndKeywords, globalKeywords));

        /// <summary>Asks for a text.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptResult AcquireString(JigPromptStringOptions options) =>
            _drag.Acquire(options ?? throw new ArgumentNullException(nameof(options)));
    }

    /// <summary>Where the objects dragged go for a point of the cursor, as AutoCAD's <c>DragCallback</c>.</summary>
    /// <param name="current">The point, in the current UCS.</param>
    /// <param name="xform">The transformation the objects are shown under.</param>
    /// <returns>OK, NoChange or Cancel.</returns>
    public delegate SamplerStatus DragCallback(Point3d current, ref Matrix3d xform);

    /// <summary>A question that drags a selection, as AutoCAD's <c>PromptDragOptions</c>.</summary>
    public sealed class PromptDragOptions : PromptEditorOptions
    {
        private bool _allowNone;
        private bool _arbitrary;
        private DragCallback _callback;
        private DragCursor _cursor;

        /// <summary>Makes a question.</summary>
        /// <param name="selection">The objects dragged.</param>
        /// <param name="message">The words asked.</param>
        /// <param name="callback">What moves them.</param>
        public PromptDragOptions(SelectionSet selection, string message, DragCallback callback)
            : base(message)
        {
            Selection = selection;
            _callback = callback;
        }

        /// <summary>Makes a question with keywords.</summary>
        /// <param name="selection">The objects dragged.</param>
        /// <param name="messageAndKeywords">The message with the keywords in brackets.</param>
        /// <param name="globalKeywords">The global names.</param>
        /// <param name="callback">What moves them.</param>
        public PromptDragOptions(
            SelectionSet selection,
            string messageAndKeywords,
            string globalKeywords,
            DragCallback callback
        )
            : base(messageAndKeywords, globalKeywords)
        {
            Selection = selection;
            _callback = callback;
        }

        /// <summary>Gets the objects dragged.</summary>
        public SelectionSet Selection { get; }

        /// <summary>Gets or sets whether Enter answers with nothing.</summary>
        public bool AllowNone
        {
            get => _allowNone;
            set => Change(ref _allowNone, value);
        }

        /// <summary>Gets or sets whether any text ends the question, with the status Error (AutoCAD 2021).</summary>
        public bool AllowArbitraryInput
        {
            get => _arbitrary;
            set => Change(ref _arbitrary, value);
        }

        /// <summary>Gets or sets what moves the objects.</summary>
        public DragCallback Callback
        {
            get => _callback;
            set => Change(ref _callback, value);
        }

        /// <summary>Gets or sets the cursor asked for; the app shows its own.</summary>
        public DragCursor Cursor
        {
            get => _cursor;
            set => Change(ref _cursor, value);
        }

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.Drag(this);
    }

    /// <summary>What the event before a drag says.</summary>
    public sealed class DraggingEventArgs : EventArgs
    {
        /// <summary>Makes the event's words.</summary>
        /// <param name="prompt">The words asked.</param>
        public DraggingEventArgs(string prompt) => Prompt = prompt;

        /// <summary>Gets the words asked.</summary>
        public string Prompt { get; }
    }

    /// <summary>What the event after a drag says.</summary>
    public sealed class DraggingEndedEventArgs : EventArgs
    {
        internal DraggingEndedEventArgs(PromptStatus status, Point3d pickPoint, Vector3d offset)
        {
            Status = status;
            PickPoint = pickPoint;
            Offset = offset;
        }

        /// <summary>Gets how the drag was answered.</summary>
        public PromptStatus Status { get; }

        /// <summary>Gets the point of the answer, in world coordinates.</summary>
        public Point3d PickPoint { get; }

        /// <summary>Gets the way from the last point before the drag to <see cref="PickPoint"/>.</summary>
        public Vector3d Offset { get; }
    }

    /// <summary>Told before a drag.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">What is dragged.</param>
    public delegate void DraggingEventHandler(object sender, DraggingEventArgs e);

    /// <summary>Told after a drag.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">How it ended.</param>
    public delegate void DraggingEndedEventHandler(object sender, DraggingEndedEventArgs e);
}
