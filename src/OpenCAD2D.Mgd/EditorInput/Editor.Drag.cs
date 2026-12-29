using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using Exception = System.Exception;

namespace OpenCAD2D.EditorInput
{
    // Dragging. A jig's Sampler asks with the command line's own prompts; in a window the prompt carries a preview that
    // calls the Sampler again for each place of the cursor, the Acquire then giving that place. The preview is drawn by the
    // canvas and nothing of it is put into the drawing.
    public sealed partial class Editor
    {
        private int _dragging;
        private string _lastMessage = string.Empty;

        /// <summary>Raised before something is dragged.</summary>
        public event DraggingEventHandler Dragging;

        /// <summary>Raised when the drag is answered, before the entity of a jig is moved to the answer.</summary>
        public event DraggingEndedEventHandler DraggingEnded;

        /// <summary>
        /// Drags a jig: calls its <see cref="Jig.Sampler"/>, which asks and keeps the answer, and moves the entity of an
        /// <see cref="EntityJig"/> to it where a point, a number or a text was given.
        /// </summary>
        /// <param name="jig">The jig.</param>
        /// <returns>
        /// The answer of the last question the sampler asked, a <see cref="PromptPointResult"/> for a point; the status Error
        /// where it asked none.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="jig"/> is null.</exception>
        public PromptResult Drag(Jig jig)
        {
            ArgumentNullException.ThrowIfNull(jig);
            var drag = new JigDrag(this, jig, CadCodeRun.Current);
            Point3d start = LastWorld();
            _dragging++;

            try
            {
                Dragging?.Invoke(this, new DraggingEventArgs(_lastMessage));
                SamplerStatus status = jig.Sample(new JigPrompts(drag));
                drag.Over();
                PromptResult result = drag.Last ?? new PromptResult(PromptStatus.Error, null);
                Ended(result.Status, drag.Picked ?? start, start);

                if (drag.Given && status != SamplerStatus.Cancel)
                {
                    jig.Apply();
                }

                return result;
            }
            finally
            {
                drag.Over();
                _dragging--;
            }
        }

        /// <summary>Drags the objects of a selection while a point is asked.</summary>
        /// <param name="selection">The objects.</param>
        /// <param name="message">The words asked.</param>
        /// <param name="callback">Where they go for a point.</param>
        /// <returns>The answer: the point, in the current UCS. The objects are not moved.</returns>
        public PromptPointResult Drag(SelectionSet selection, string message, DragCallback callback) =>
            Drag(new PromptDragOptions(selection, message, callback));

        /// <summary>Drags the objects of a selection while a point is asked.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer: the point, in the current UCS. The objects are not moved.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the question, its selection or its callback is null.</exception>
        public PromptPointResult Drag(PromptDragOptions options)
        {
            var asked = new Asked(this, options);
            ArgumentNullException.ThrowIfNull(options.Selection);
            DragCallback callback = options.Callback ?? throw new ArgumentNullException(nameof(options));
            var handles = new List<string>();

            foreach (ObjectId id in options.Selection.GetObjectIds())
            {
                handles.Add(id.Handle.ToString());
            }

            CadPrompt prompt = CadPrompt
                .ForPoint(asked.Text, null, asked.Words, asked.DefaultWord, options.AllowArbitraryInput)
                .MeasuringFromLastPoint();

            if (!options.AllowNone && !options.AllowArbitraryInput && asked.Fallback == null)
            {
                prompt = prompt.RefusingEmpty();
            }

            prompt = asked.Finish(prompt);
            Affine2? shown = null;
            CadCodeRun run = CadCodeRun.Current;
            prompt.Previewing(
                CadPreview.Jigging(
                    Session,
                    null,
                    handles,
                    input =>
                    {
                        CadCodeRun.RunAs(run, () =>
                        {
                            Matrix3d xform = Matrix3d.Identity;
                            SamplerStatus sampled = callback(PointAnswered(input), ref xform);

                            if (sampled == SamplerStatus.OK)
                            {
                                shown = CadPreview.Flat(Wrapping.To(xform));
                            }
                            else if (sampled == SamplerStatus.Cancel)
                            {
                                shown = null;
                            }
                        });
                        return shown.HasValue ? new[] { shown.Value } : Array.Empty<Affine2>();
                    },
                    false
                )
            );

            Point3d start = LastWorld();
            _dragging++;

            try
            {
                Dragging?.Invoke(this, new DraggingEventArgs(options.Message));
                CadInput input = Ask(prompt);
                PromptPointResult result;
                Point3d picked = start;

                if (input.IsEscape)
                {
                    result = new PromptPointResult(PromptStatus.Cancel, null, default);
                }
                else if (input.IsPoint)
                {
                    Point3d point = PointAnswered(input);
                    Matrix3d xform = Matrix3d.Identity;
                    bool cancelled = callback(point, ref xform) == SamplerStatus.Cancel;
                    picked = new Point3d(input.Point.X, input.Point.Y, CadCommands.PointElevation(Session, input));
                    result = cancelled
                        ? new PromptPointResult(PromptStatus.Cancel, null, default)
                        : new PromptPointResult(PromptStatus.OK, null, point);
                }
                else if (input.Kind == CadInputKind.Keyword)
                {
                    result = new PromptPointResult(PromptStatus.Keyword, asked.Global(input.Text), default);
                }
                else if (input.Kind == CadInputKind.Text)
                {
                    result = new PromptPointResult(PromptStatus.Error, null, default);
                }
                else if (asked.Fallback != null)
                {
                    result = new PromptPointResult(PromptStatus.Keyword, asked.Fallback, default);
                }
                else
                {
                    result = new PromptPointResult(PromptStatus.None, null, default);
                }

                Ended(result.Status, picked, start);
                return result;
            }
            finally
            {
                _dragging--;
            }
        }

        private Point3d LastWorld()
        {
            GeoPoint3 at = Session.LastPoint3;
            return new Point3d(at.X, at.Y, at.Z);
        }

        private void Ended(PromptStatus status, Point3d picked, Point3d start) =>
            DraggingEnded?.Invoke(this, new DraggingEndedEventArgs(status, picked, picked - start));

        // One Drag of a jig: what its sampler was answered, and what it is told while the cursor moves.
        internal sealed class JigDrag
        {
            private readonly Editor _editor;
            private readonly Jig _jig;
            private readonly CadCodeRun _run;

            // The answers of this call of the sampler, in the order asked: a sample for the cursor is told them again.
            private readonly List<PromptResult> _answers = new();
            private int _index;
            private bool _over;
            private bool _sampling;
            private CadInput _cursor;

            // What the question under the cursor measures from, in world coordinates, and the question itself.
            private GeoPoint3? _from;
            private CadPrompt _prompt;
            private IReadOnlyList<DisplayItem2> _items;
            private DisplayBuilder _builder;
            private DxfDatabase _database;
            private bool _failed;

            internal JigDrag(Editor editor, Jig jig, CadCodeRun run)
            {
                _editor = editor;
                _jig = jig;
                _run = run;
            }

            /// <summary>Gets the answer of the last question asked.</summary>
            internal PromptResult Last { get; private set; }

            /// <summary>Gets whether the last answer was a point, a number or a text typed or picked.</summary>
            internal bool Given { get; private set; }

            /// <summary>Gets the point of the last answer, in world coordinates; null where it was none.</summary>
            internal Point3d? Picked { get; private set; }

            internal void Over() => _over = true;

            private CadCommandSession Session => _editor.Session;

            internal PromptResult Acquire(JigPromptOptions options)
            {
                int index = _index++;

                if (_sampling)
                {
                    return index < _answers.Count ? _answers[index] : UnderCursor(options);
                }

                PromptResult answer = Ask(options);
                _answers.Add(answer);
                Last = answer;
                return answer;
            }

            private PromptResult Ask(JigPromptOptions options)
            {
                var asked = new Asked(_editor, options);
                UserInputControls controls = options.UserInputControls;
                bool Has(UserInputControls bit) => (controls & bit) != 0;
                bool none = Has(UserInputControls.NullResponseAccepted);
                bool deep = Has(UserInputControls.Accept3dCoordinates);
                bool other = Has(UserInputControls.AcceptOtherInputString);
                var geometry = options as JigPromptGeometryOptions;
                GeoPoint3? from = null;

                if (geometry != null && geometry.UseBasePoint)
                {
                    Point3d at = geometry.BasePoint;
                    from = new GeoPoint3(at.X, at.Y, at.Z);
                }

                // With no base point a distance is measured from the last point (AutoCAD 2021).
                if (from == null && options is JigPromptDistanceOptions)
                {
                    from = Session.LastPoint3;
                }

                GeoPoint2? from2 = from.HasValue ? new GeoPoint2(from.Value.X, from.Value.Y) : (GeoPoint2?)null;
                int flags =
                    (Has(UserInputControls.NoZeroResponseAccepted) ? 2 : 0)
                    | (Has(UserInputControls.NoNegativeResponseAccepted) ? 4 : 0);
                string shown = Shown(options, asked);
                bool keywords = options.Keywords.Count > 0;
                CadPrompt prompt;

                switch (options)
                {
                    case JigPromptPointOptions:
                        prompt = CadPrompt
                            .ForPoint(asked.Text, from2, asked.Words, shown, other)
                            .MeasuringFromLastPoint();
                        prompt = prompt.Refusing(
                            (deep, keywords) switch
                            {
                                (false, false) => "Invalid 2D point.",
                                (false, true) => "2D point or option keyword required.",
                                (true, false) => "Invalid point.",
                                _ => "Point or option keyword required.",
                            }
                        );

                        if (!deep)
                        {
                            prompt = prompt.Planar();
                        }

                        if (from.HasValue)
                        {
                            prompt = prompt.FromZ(from.Value.Z);
                        }

                        if (!Has(UserInputControls.NoDwgLimitsChecking))
                        {
                            prompt = prompt.CheckingLimits();
                        }

                        break;
                    case JigPromptDistanceOptions:
                        prompt = CadPrompt.ForDistance(asked.Text, from2, asked.Words, shown).RefusingNumbers(flags);
                        prompt = deep ? prompt.In3D(from.Value.Z) : prompt.Planar();

                        if (keywords)
                        {
                            prompt = prompt.SayingKeywords();
                        }

                        break;
                    case JigPromptAngleOptions:
                        prompt = CadPrompt
                            .ForAngle(asked.Text, from2, asked.Words, shown)
                            .RefusingNumbers(flags)
                            .FromEast();

                        if (keywords)
                        {
                            prompt = prompt.SayingKeywords();
                        }

                        break;
                    default:
                        // A text takes no keyword of its own: its words are written, and typed they are the text (AutoCAD 2021).
                        string words =
                            keywords && !asked.Words.Count.Equals(0)
                                ? " [" + string.Join("/", asked.Words) + "]"
                                : string.Empty;
                        prompt = CadPrompt.ForString(asked.Text + words, shown);
                        prompt = Has(UserInputControls.AnyBlankTerminatesInput)
                            ? prompt.EndingAtSpace()
                            : prompt.AllowingSpaces();
                        break;
                }

                bool text = options is JigPromptStringOptions;

                if (!text && other)
                {
                    prompt = prompt.AcceptingText();
                }

                if (!text && !none)
                {
                    prompt = prompt.RefusingEnter();
                }

                prompt = asked.Finish(prompt);
                _from = from;
                _prompt = prompt;
                Preview(prompt, options);

                while (true)
                {
                    GeoPoint3 last = Session.LastPoint3;

                    if (from.HasValue)
                    {
                        GeoPoint3 at = from.Value;
                        _editor.Document.OnOwner(() => Session.SetLastPoint(at));
                    }

                    CadInput input = _editor.Ask(prompt);
                    _editor.Document.OnOwner(() => Session.SetLastPoint(last));
                    Given = false;
                    Picked = null;
                    string refusal;

                    if (input.IsEscape)
                    {
                        return Result(options, PromptStatus.Cancel, null);
                    }

                    if (input.Kind == CadInputKind.Keyword)
                    {
                        return Result(options, PromptStatus.Keyword, asked.Global(input.Text));
                    }

                    if (text && input.Kind == CadInputKind.Text)
                    {
                        Given = true;
                        return Result(options, PromptStatus.OK, input.Text);
                    }

                    if (input.IsPoint && options is JigPromptPointOptions)
                    {
                        var point = new Point3d(
                            input.Point.X,
                            input.Point.Y,
                            CadCommands.PointElevation(Session, input)
                        );
                        Given = true;
                        Picked = point;

                        if (!Has(UserInputControls.DoNotUpdateLastPoint))
                        {
                            var world = new GeoPoint3(point.X, point.Y, point.Z);
                            _editor.Document.OnOwner(() => Session.SetLastPoint(world));
                        }

                        return new PromptPointResult(PromptStatus.OK, null, point);
                    }

                    if (input.Kind == CadInputKind.Number)
                    {
                        double value =
                            options is JigPromptAngleOptions
                                ? Session.MeasuredAngle(prompt, input.Number, input.Text)
                                : input.Number + 0.0;
                        refusal = CadPrompt.NumberRefusal(flags, value);

                        if (refusal == null)
                        {
                            Given = true;
                            return new PromptDoubleResult(PromptStatus.OK, null, value);
                        }
                    }
                    else if (input.Kind == CadInputKind.Text && other)
                    {
                        // AutoCAD 2021 gives no word with the status.
                        return Result(options, PromptStatus.Other, null);
                    }
                    else if (input.IsNone && text)
                    {
                        Given = true;
                        return Result(options, PromptStatus.OK, null);
                    }
                    else if (input.IsNone)
                    {
                        return Entered(options, asked);
                    }
                    else
                    {
                        refusal = CadCommandSession.Refused(prompt);
                    }

                    _editor.Document.OnOwner(() => Session.Write(refusal));
                }
            }

            // Enter: the default value, the default keyword, or nothing.
            private PromptResult Entered(JigPromptOptions options, Asked asked)
            {
                if (options.HasDefaultValue)
                {
                    return options switch
                    {
                        JigPromptPointOptions point => new PromptPointResult(PromptStatus.OK, null, point.DefaultValue),
                        JigPromptDistanceOptions far => new PromptDoubleResult(PromptStatus.OK, null, far.DefaultValue),
                        JigPromptAngleOptions turn => new PromptDoubleResult(PromptStatus.OK, null, turn.DefaultValue),
                        _ => new PromptResult(PromptStatus.OK, null),
                    };
                }

                return asked.Fallback != null
                    ? Result(options, PromptStatus.Keyword, asked.Fallback)
                    : Result(options, PromptStatus.None, null);
            }

            private static PromptResult Result(JigPromptOptions options, PromptStatus status, string word) =>
                options switch
                {
                    JigPromptPointOptions => new PromptPointResult(status, word, default),
                    JigPromptStringOptions => new PromptResult(status, word),
                    _ => new PromptDoubleResult(status, word, 0.0),
                };

            // Gives the prompt what the canvas draws: the sampler and what follows it for each place of the cursor.
            private void Preview(CadPrompt prompt, JigPromptOptions options)
            {
                bool band =
                    options.Cursor == CursorType.RubberBand
                    || (options is JigPromptGeometryOptions geometry && geometry.UseBasePoint);

                if (options is JigPromptAngleOptions && _from == null)
                {
                    // The angle of two points: the preview follows the second.
                    prompt.PreviewingSecondPoint(first =>
                    {
                        _from = new GeoPoint3(first.X, first.Y, 0.0);
                        return CadPreview.Jigging(Session, ItemsAt, null, null, true);
                    });
                    return;
                }

                prompt.Previewing(CadPreview.Jigging(Session, ItemsAt, null, null, band));
            }

            // What the sampler is given for a place of the cursor.
            private PromptResult UnderCursor(JigPromptOptions options)
            {
                CadInput input = _cursor;

                switch (options)
                {
                    case JigPromptPointOptions:
                        return new PromptPointResult(
                            PromptStatus.OK,
                            null,
                            new Point3d(input.Point.X, input.Point.Y, CadCommands.PointElevation(Session, input))
                        );
                    case JigPromptDistanceOptions:
                        double far =
                            input.Kind == CadInputKind.Number
                                ? input.Number
                                : (input.Point - new GeoPoint2(_from?.X ?? 0.0, _from?.Y ?? 0.0)).Length;
                        return new PromptDoubleResult(PromptStatus.OK, null, far);
                    case JigPromptAngleOptions:
                        double direction =
                            input.Kind == CadInputKind.Number
                                ? input.Number
                                : Session.PickedAngle(
                                    _prompt,
                                    input.Point - new GeoPoint2(_from?.X ?? 0.0, _from?.Y ?? 0.0)
                                );
                        return new PromptDoubleResult(
                            PromptStatus.OK,
                            null,
                            Session.MeasuredAngle(_prompt, direction, null)
                        );
                    default:
                        return new PromptResult(PromptStatus.OK, input.Text);
                }
            }

            private IReadOnlyList<DisplayItem2> ItemsAt(CadInput input)
            {
                // Answered, or asked from inside itself: what was last shown stands.
                if (_over || _sampling)
                {
                    return _items;
                }

                _cursor = input;
                int index = _index;
                PromptResult last = Last;
                bool given = Given;

                try
                {
                    _sampling = true;
                    _index = 0;
                    CadCodeRun.RunAs(_run, Sample);
                }
                catch (Exception e) when (!_failed)
                {
                    // Said once: the canvas asks again at every move.
                    _failed = true;
                    GeometryHelper.GeometryHelperLog.Warn("Editor.Drag: the jig's sample failed.", e);
                    throw;
                }
                finally
                {
                    _sampling = false;
                    _index = index;
                    Last = last;
                    Given = given;
                }

                return _items;
            }

            private void Sample()
            {
                SamplerStatus status = _jig.Sample(new JigPrompts(this));

                // Cancel while the cursor moves leaves what is shown; the question waits for its answer.
                if (status == SamplerStatus.Cancel || (status == SamplerStatus.NoChange && _items != null))
                {
                    return;
                }

                if (status == SamplerStatus.OK)
                {
                    _jig.Apply();
                }

                CadDocument document = Session.Document;

                if (_builder == null || !ReferenceEquals(_database, document.Database))
                {
                    _database = document.Database;
                    _builder = new DisplayBuilder(_database, document).AsOnSheetOf(document);
                }

                var picture = new ShapePicture(_database);
                _jig.Show(
                    picture,
                    new ShapeContext(picture, DatabaseServices.Database.Of(document), false, false) { IsDragged = true }
                );
                _items = picture.Items(_builder);
            }
        }
    }
}
