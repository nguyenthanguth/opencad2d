using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;

// AutoCAD 2021 declares DoIt and GetDefaultValueString as protected members of sealed classes too.
#pragma warning disable CS0628

namespace OpenCAD2D.EditorInput
{
    // Picking one object, or one inside block references.
    public sealed partial class Editor
    {
        /// <summary>Raised before a question for one object, each time it is asked.</summary>
        public event PromptEntityOptionsEventHandler PromptingForEntity;

        /// <summary>Raised when an object is picked or a pick lies on nothing, before the answer is given.</summary>
        public event PromptForEntityEndingEventHandler PromptForEntityEnding;

        /// <summary>Raised with the answer of a question for one object, and at a pick on nothing.</summary>
        public event PromptEntityResultEventHandler PromptedForEntity;

        /// <summary>Raised before a question for an object inside a block, each time it is asked.</summary>
        public event PromptNestedEntityOptionsEventHandler PromptingForNestedEntity;

        /// <summary>Raised with the answer of a question for an object inside a block, and at a pick on nothing.</summary>
        public event PromptNestedEntityResultEventHandler PromptedForNestedEntity;

        /// <summary>Asks for one object.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptEntityResult GetEntity(string message) => GetEntity(new PromptEntityOptions(message));

        /// <summary>
        /// Asks for one object. A pick on nothing says "Nothing Selected." and asks again, as does an object the question
        /// refuses; Enter gives None where <see cref="PromptEntityOptions.AllowNone"/> is set, else Cancel.
        /// </summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptEntityResult GetEntity(PromptEntityOptions options)
        {
            var asked = new Asked(this, options);
            var ask = new LispAsk { Kind = LispAskKind.Entity };

            // AutoCAD 2021 names the first keyword at a wrong word, and every keyword where the message is not given them.
            IEnumerable<string> named = options.Keywords.Shown.Select(k => k.GlobalName);
            string expected = string.Join(
                "/",
                named.Take(options.AppendKeywordsToMessage ? 1 : int.MaxValue).Prepend("Last")
            );

            while (true)
            {
                PromptingForEntity?.Invoke(this, new PromptEntityOptionsEventArgs(options));
                ask.Missed = false;
                CadInput input = Ask(
                    asked
                        .Finish(CadPrompt.ForEntity(asked.Text, asked.Words, asked.DefaultWord).Expecting(expected))
                        .ChoosingBy(ask)
                );

                if (input.IsEscape)
                {
                    return Answered(PromptStatus.Cancel, null);
                }

                if (input.Kind == CadInputKind.Keyword && input.Typed != null)
                {
                    return Answered(PromptStatus.Keyword, asked.Global(input.Text));
                }

                if (input.Handles.Count > 0)
                {
                    string handle = input.Handles[0];
                    string refused = Document.OnOwner(() => Refused(options, handle));

                    if (refused != null)
                    {
                        Document.OnOwner(() => Session.Write(refused));
                        continue;
                    }

                    var picked = new PromptEntityResult(
                        PromptStatus.OK,
                        null,
                        Document.Database.IdOfHandle(handle),
                        Picked(input)
                    );
                    var ending = new PromptForEntityEndingEventArgs(picked);
                    PromptForEntityEnding?.Invoke(this, ending);
                    PromptedForEntity?.Invoke(this, new PromptEntityResultEventArgs(ending.Result));
                    return ending.Result;
                }

                var none = new PromptEntityResult(PromptStatus.Error, null, ObjectId.Null, default);

                if (ask.Missed)
                {
                    Document.OnOwner(() => Session.Write("Nothing Selected."));
                    PromptForEntityEnding?.Invoke(this, new PromptForEntityEndingEventArgs(none));
                    PromptedForEntity?.Invoke(this, new PromptEntityResultEventArgs(none));
                    continue;
                }

                PromptedForEntity?.Invoke(this, new PromptEntityResultEventArgs(none));
                return new PromptEntityResult(
                    options.AllowNone ? PromptStatus.None : PromptStatus.Cancel,
                    null,
                    ObjectId.Null,
                    default
                );
            }

            PromptEntityResult Answered(PromptStatus status, string word)
            {
                var result = new PromptEntityResult(status, word, ObjectId.Null, default);
                PromptedForEntity?.Invoke(this, new PromptEntityResultEventArgs(result));
                return result;
            }
        }

        /// <summary>Asks for one object, or one inside a block reference.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptNestedEntityResult GetNestedEntity(string message) =>
            GetNestedEntity(new PromptNestedEntityOptions(message));

        /// <summary>
        /// Asks for one object, or one inside a block reference: the answer then gives the object of the block, the references
        /// it is in and the matrix that places it. A pick on an attribute gives the attribute.
        /// </summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptNestedEntityResult GetNestedEntity(PromptNestedEntityOptions options)
        {
            if (options.UseNonInteractivePickPoint)
            {
                Point3d at = options.NonInteractivePickPoint;
                return Document.OnOwner(() =>
                {
                    GeoPoint2 world = Session.Ucs.ToWorld(new GeoPoint2(at.X, at.Y));
                    IReadOnlyList<string> hits = Session
                        .Document.GetPickIndex(Session.Document.WorkingSpace)
                        .Pick(world.X, world.Y, Session.PickAperture);
                    return hits.Count > 0
                        ? NestedResult(hits[0], world, at)
                        : new PromptNestedEntityResult(PromptStatus.Error, null);
                });
            }

            var asked = new Asked(this, options);
            var ask = new LispAsk { Kind = LispAskKind.NestedEntity };
            Keyword first = options.Keywords.Shown.FirstOrDefault();

            while (true)
            {
                PromptingForNestedEntity?.Invoke(this, new PromptNestedEntityOptionsEventArgs(options));
                ask.Missed = false;
                CadPrompt prompt = asked.Finish(CadPrompt.ForEntity(asked.Text, asked.Words, asked.DefaultWord));
                CadInput input = Ask((first == null ? prompt : prompt.Expecting(first.GlobalName)).ChoosingBy(ask));

                if (input.IsEscape)
                {
                    return Answered(new PromptNestedEntityResult(PromptStatus.Cancel, null));
                }

                if (input.Kind == CadInputKind.Keyword && input.Typed != null)
                {
                    return Answered(new PromptNestedEntityResult(PromptStatus.Keyword, asked.Global(input.Text)));
                }

                if (input.Handles.Count > 0)
                {
                    Point3d at = Picked(input);
                    return Answered(
                        Document.OnOwner(() =>
                            NestedResult(
                                input.Handles[0],
                                input.IsPickedAt ? input.Point : Session.Ucs.ToWorld(new GeoPoint2(at.X, at.Y)),
                                at
                            )
                        )
                    );
                }

                if (ask.Missed)
                {
                    Document.OnOwner(() => Session.Write("Nothing Selected."));

                    // AutoCAD 2021 tells its handlers OK with no object here, and asks again.
                    PromptedForNestedEntity?.Invoke(
                        this,
                        new PromptNestedEntityResultEventArgs(new PromptNestedEntityResult(PromptStatus.OK, null))
                    );
                    continue;
                }

                PromptedForNestedEntity?.Invoke(
                    this,
                    new PromptNestedEntityResultEventArgs(new PromptNestedEntityResult(PromptStatus.Error, null))
                );
                return new PromptNestedEntityResult(options.AllowNone ? PromptStatus.None : PromptStatus.Cancel, null);
            }

            PromptNestedEntityResult Answered(PromptNestedEntityResult result)
            {
                PromptedForNestedEntity?.Invoke(this, new PromptNestedEntityResultEventArgs(result));
                return result;
            }
        }

        // The point an object was picked at, in the current UCS; 0,0,0 for one named, as L names the last.
        private Point3d Picked(CadInput input)
        {
            if (!input.IsPickedAt)
            {
                return default;
            }

            return Document.OnOwner(() =>
            {
                GeoPoint3 at = Session.Ucs.ToUcs(
                    new GeoPoint3(input.Point.X, input.Point.Y, CadCommands.PointElevation(Session, input))
                );
                return new Point3d(at.X, at.Y, at.Z);
            });
        }

        // Why the question does not take an object, as the lines say it; null where it takes it.
        private string Refused(PromptEntityOptions options, string handle)
        {
            CadDocument document = Session.Document;
            DxfEntity entity = document.FindEntity(handle);

            if (!ReferenceEquals(document.FindSpace(handle), document.WorkingSpace))
            {
                return "The object is not in current space.\nNothing Selected.";
            }

            if (!options.AllowObjectOnLockedLayer && CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return "The object is on a locked layer.";
            }

            Database database = Document.Database;
            Type type = database.Wrap(database.IdOfHandle(handle).Number, entity).GetType();
            return options.Takes(type) ? null : options.RejectMessage.TrimStart('\n');
        }

        private PromptNestedEntityResult NestedResult(string handle, GeoPoint2 world, Point3d picked)
        {
            Inner inner = Session.Document.FindEntity(handle) is DxfBlockReference top
                ? Nested(top, world)
                : new Inner(Document.Database.IdOfHandle(handle), Array.Empty<ObjectId>(), Matrix3d.Identity);
            return new PromptNestedEntityResult(inner, picked);
        }

        // What a pick on a block reference reaches inside it: an attribute before the objects of the block, as nentsel.
        private Inner Nested(DxfBlockReference top, GeoPoint2 world)
        {
            Database database = Document.Database;
            var whole = new Inner(database.IdOfHandle(top.Handle), Array.Empty<ObjectId>(), Matrix3d.Identity);

            if (LispDrawing.AttributePicked(Session, top, world) is DxfAttributeReference attribute)
            {
                return new Inner(database.IdOfHandle(attribute.Handle), Array.Empty<ObjectId>(), Matrix3d.Identity);
            }

            CadDocument.NestedObject found = Session.Document.FindNestedObject(top, world, Session.PickAperture);

            // An object of an external reference is of another drawing, which has no id here.
            if (found?.Entity == null || !ReferenceEquals(found.Owner, Session.Document.Database))
            {
                return whole;
            }

            GeoPoint3 o = found.Placing.Transform(GeoPoint3.Origin);
            GeoPoint3 x = found.Placing.Transform(new GeoPoint3(1, 0, 0));
            GeoPoint3 y = found.Placing.Transform(new GeoPoint3(0, 1, 0));
            GeoPoint3 z = found.Placing.Transform(new GeoPoint3(0, 0, 1));
            var matrix = new Matrix3d(
                new[]
                {
                    x.X - o.X,
                    y.X - o.X,
                    z.X - o.X,
                    o.X,
                    x.Y - o.Y,
                    y.Y - o.Y,
                    z.Y - o.Y,
                    o.Y,
                    x.Z - o.Z,
                    y.Z - o.Z,
                    z.Z - o.Z,
                    o.Z,
                    0.0,
                    0.0,
                    0.0,
                    1.0,
                }
            );
            ObjectId[] containers = Enumerable
                .Reverse(found.Chain)
                .Select(r => database.IdOfHandle(r.Handle))
                .ToArray();
            return new Inner(database.IdOfHandle(found.Entity.Handle), containers, matrix);
        }

        // What a nested pick reaches: the object, the references it is in (the innermost first) and their matrix.
        internal readonly struct Inner
        {
            internal Inner(ObjectId id, ObjectId[] containers, Matrix3d transform)
            {
                Id = id;
                Containers = containers;
                Transform = transform;
            }

            internal ObjectId Id { get; }

            internal ObjectId[] Containers { get; }

            internal Matrix3d Transform { get; }
        }
    }

    /// <summary>A question for one object, <see cref="Editor.GetEntity(PromptEntityOptions)"/>.</summary>
    public sealed class PromptEntityOptions : PromptEditorOptions
    {
        private readonly List<KeyValuePair<Type, bool>> _allowed = new List<KeyValuePair<Type, bool>>();

        /// <summary>Makes a question for an object.</summary>
        /// <param name="message">The words asked.</param>
        public PromptEntityOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for an object, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptEntityOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether Enter with nothing answers it, with the status None.</summary>
        public bool AllowNone { get; set; }

        /// <summary>Gets or sets whether an object of a locked layer is taken.</summary>
        public bool AllowObjectOnLockedLayer { get; set; }

        internal string RejectMessage { get; private set; }

        /// <summary>Sets what is said of an object that is not of an allowed class.</summary>
        /// <param name="message">The words.</param>
        public void SetRejectMessage(string message) =>
            RejectMessage = message ?? throw new ArgumentNullException(nameof(message));

        /// <summary>Takes the objects of a class; with one or more named, no other is taken.</summary>
        /// <param name="type">The class.</param>
        /// <param name="exactMatch">Whether the classes derived from it are left out.</param>
        /// <exception cref="InvalidOperationException">Thrown before <see cref="SetRejectMessage"/>.</exception>
        public void AddAllowedClass(Type type, bool exactMatch)
        {
            if (RejectMessage == null)
            {
                throw new InvalidOperationException("Use SetRejectMessage first.");
            }

            _allowed.Add(
                new KeyValuePair<Type, bool>(type ?? throw new ArgumentNullException(nameof(type)), exactMatch)
            );
        }

        /// <summary>Takes a class named before off the list.</summary>
        /// <param name="type">The class.</param>
        public void RemoveAllowedClass(Type type) => _allowed.RemoveAll(a => a.Key == type);

        internal bool Takes(Type type) =>
            _allowed.Count == 0 || _allowed.Any(a => a.Value ? a.Key == type : a.Key.IsAssignableFrom(type));

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetEntity(this);
    }

    /// <summary>A question for an object inside a block, <see cref="Editor.GetNestedEntity(PromptNestedEntityOptions)"/>.</summary>
    public sealed class PromptNestedEntityOptions : PromptEditorOptions
    {
        /// <summary>Makes a question for an object.</summary>
        /// <param name="message">The words asked.</param>
        public PromptNestedEntityOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for an object, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptNestedEntityOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether Enter with nothing answers it, with the status None.</summary>
        public bool AllowNone { get; set; }

        /// <summary>Gets or sets whether <see cref="NonInteractivePickPoint"/> is the pick, with nothing asked.</summary>
        public bool UseNonInteractivePickPoint { get; set; }

        /// <summary>Gets or sets the point picked without asking, in the current UCS.</summary>
        public Point3d NonInteractivePickPoint { get; set; }

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetNestedEntity(this);
    }

    /// <summary>The answer to <see cref="Editor.GetEntity(PromptEntityOptions)"/>.</summary>
    public class PromptEntityResult : PromptResult
    {
        internal PromptEntityResult(PromptStatus status, string text, ObjectId id, Point3d picked)
            : base(status, text)
        {
            ObjectId = id;
            PickedPoint = picked;
        }

        /// <summary>Gets the object; null where none was picked.</summary>
        public ObjectId ObjectId { get; }

        /// <summary>Gets where it was picked, in the current UCS; 0,0,0 for one not picked at a point.</summary>
        public Point3d PickedPoint { get; }

        private protected override string Parts(IFormatProvider provider) =>
            "(" + base.Parts(provider) + ")," + ObjectId + "," + Written(PickedPoint, provider);

        /// <summary>Writes the answer as AutoCAD does: "((OK,),(id),(x,y,z))".</summary>
        /// <returns>The text.</returns>
        public override string ToString() => Text(null);

        /// <summary>Writes the answer as AutoCAD does.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The text.</returns>
        public new string ToString(IFormatProvider provider) => Text(provider);
    }

    /// <summary>The answer to <see cref="Editor.GetNestedEntity(PromptNestedEntityOptions)"/>.</summary>
    public sealed class PromptNestedEntityResult : PromptEntityResult
    {
        private readonly ObjectId[] _containers;

        internal PromptNestedEntityResult(PromptStatus status, string text)
            : base(status, text, ObjectId.Null, default) => Transform = Matrix3d.Identity;

        internal PromptNestedEntityResult(Editor.Inner inner, Point3d picked)
            : base(PromptStatus.OK, null, inner.Id, picked)
        {
            _containers = inner.Containers;
            Transform = inner.Transform;
        }

        /// <summary>Gets the matrix that carries the object's coordinates into the world.</summary>
        public Matrix3d Transform { get; }

        /// <summary>Gets the block references the object is in, the innermost first; none for an object of a space.</summary>
        /// <returns>Their ids.</returns>
        /// <exception cref="ArgumentNullException">Thrown where no object was picked, as AutoCAD does.</exception>
        public ObjectId[] GetContainers() => _containers.ToArray();

        /// <summary>Writes the answer as AutoCAD does: the object's, the matrix and the containers.</summary>
        /// <returns>The text.</returns>
        public sealed override string ToString() => Text(null);

        /// <summary>Writes the answer as AutoCAD does.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The text.</returns>
        public new string ToString(IFormatProvider provider) => Text(provider);

        private protected override string Text(IFormatProvider provider) =>
            "(" + base.Text(provider) + "," + Transform.ToString(provider) + "," + _containers + ")";
    }
}
