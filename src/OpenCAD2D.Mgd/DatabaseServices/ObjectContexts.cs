using System;
using System.Collections;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A context an object may be drawn in, as AutoCAD's <c>ObjectContext</c>: an annotation scale.</summary>
    public abstract class ObjectContext : RXObject, ICloneable
    {
        private protected ObjectContext()
            : base(true) { }

        internal abstract DxfObjectContext Context { get; }

        /// <summary>Gets the name of the collection the context is of.</summary>
        public virtual string CollectionName => Context.CollectionName;

        /// <summary>Gets or sets the name.</summary>
        public virtual string Name
        {
            get => Context.Name ?? string.Empty;
            set => Refusals.Run(() => Context.Name = value);
        }
    }

    /// <summary>An annotation scale, as AutoCAD's <c>AnnotationScale</c>: 1:50 is 1 paper unit for 50 drawing units.</summary>
    public class AnnotationScale : ObjectContext
    {
        private readonly DxfAnnotationScale _scale;
        private string _name;
        private double _paper = 1.0;
        private double _drawing = 1.0;

        /// <summary>Makes a scale of 1:1 with no name, in no drawing.</summary>
        public AnnotationScale() { }

        internal AnnotationScale(DxfAnnotationScale scale) => _scale = scale;

        internal override DxfObjectContext Context => _scale ?? Made();

        /// <summary>Gets or sets the name.</summary>
        public override string Name
        {
            get => _scale != null ? _scale.Name : _name ?? string.Empty;
            set
            {
                if (_scale != null)
                {
                    base.Name = value;
                }
                else
                {
                    _name = value;
                }
            }
        }

        /// <summary>Gets the name of the list of scales, ACDB_ANNOTATIONSCALES.</summary>
        public override string CollectionName => ObjectContextManager.ScalesName;

        /// <summary>Gets or sets the paper units.</summary>
        public double PaperUnits
        {
            get => _scale?.PaperUnits ?? _paper;
            set
            {
                if (_scale != null)
                {
                    Refusals.Run(() => _scale.PaperUnits = value);
                }
                else
                {
                    _paper = value;
                }
            }
        }

        /// <summary>Gets or sets the drawing units.</summary>
        public double DrawingUnits
        {
            get => _scale?.DrawingUnits ?? _drawing;
            set
            {
                if (_scale != null)
                {
                    Refusals.Run(() => _scale.DrawingUnits = value);
                }
                else
                {
                    _drawing = value;
                }
            }
        }

        /// <summary>Gets the scale: paper units over drawing units.</summary>
        public double Scale => PaperUnits / DrawingUnits;

        /// <summary>Gets whether the scale is one brought by an external reference: false, the list holds none.</summary>
        public bool IsTemporaryScale => false;

        // The library's scale of one made by a tool, where the list takes it.
        private DxfAnnotationScale Made()
        {
            var made = new DxfAnnotationScale();
            Refusals.Run(() =>
            {
                made.Name = Name;
                made.PaperUnits = _paper;
                made.DrawingUnits = _drawing;
            });
            return made;
        }
    }

    /// <summary>The contexts of one kind a drawing has, as AutoCAD's <c>ObjectContextCollection</c>.</summary>
    public abstract class ObjectContextCollection : RXObject, IEnumerable
    {
        private protected ObjectContextCollection()
            : base(true) { }

        /// <summary>Gets the name, ACDB_ANNOTATIONSCALES.</summary>
        public virtual string Name => ObjectContextManager.ScalesName;

        /// <summary>Gets or sets the current context: that of CANNOSCALE.</summary>
        public virtual ObjectContext CurrentContext { get; set; }

        /// <summary>Gets a context by its name.</summary>
        /// <param name="contextName">The name.</param>
        /// <returns>The context; null where there is none.</returns>
        public virtual ObjectContext GetContext(string contextName) => null;

        /// <summary>Gets whether there is a context of a name.</summary>
        /// <param name="contextName">The name.</param>
        /// <returns>True where there is.</returns>
        public virtual bool HasContext(string contextName) => GetContext(contextName) != null;

        /// <summary>Adds a context.</summary>
        /// <param name="ctxt">The context.</param>
        public virtual void AddContext(ObjectContext ctxt) => throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Takes a context out; the current one and 1:1 are eObjectIsReferenced.</summary>
        /// <param name="contextName">Its name.</param>
        public virtual void RemoveContext(string contextName) => throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Walks the contexts.</summary>
        /// <returns>The walker.</returns>
        public ObjectContextCollectionEnumerator GetEnumerator() => Walk();

        private protected abstract ObjectContextCollectionEnumerator Walk();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Walks contexts, as AutoCAD's <c>ObjectContextCollectionEnumerator</c>.</summary>
    public abstract class ObjectContextCollectionEnumerator : RXObject, IEnumerator
    {
        private protected ObjectContextCollectionEnumerator()
            : base(true) { }

        /// <summary>Gets the context the walker is at.</summary>
        public ObjectContext Current => At;

        private protected abstract ObjectContext At { get; }

        object IEnumerator.Current => Current;

        /// <summary>Goes to the next context.</summary>
        /// <returns>False past the last.</returns>
        public virtual bool MoveNext() => false;

        /// <summary>Goes back before the first.</summary>
        public virtual void Reset() { }
    }

    /// <summary>The collections of contexts of a drawing, as AutoCAD's <c>ObjectContextManager</c>.</summary>
    public class ObjectContextManager : RXObject
    {
        private readonly Database _database;

        internal const string ScalesName = "ACDB_ANNOTATIONSCALES";

        internal ObjectContextManager(Database database)
            : base(true) => _database = database;

        /// <summary>Gets a collection by its name.</summary>
        /// <param name="collectionName">ACDB_ANNOTATIONSCALES, the one there is.</param>
        /// <returns>The collection; null for another name.</returns>
        public ObjectContextCollection GetContextCollection(string collectionName) =>
            collectionName == ObjectContextManager.ScalesName ? new AnnotationScales(_database) : null;

        private sealed class AnnotationScales : ObjectContextCollection
        {
            private readonly Database _database;

            public AnnotationScales(Database database) => _database = database;

            private DxfObjectContextCollection List =>
                _database.Drawing.ObjectContextManager.GetContextCollection(ObjectContextManager.ScalesName);

            public override ObjectContext CurrentContext
            {
                get => Wrap(List.CurrentContext);
                set => _database.Cannoscale = value as AnnotationScale;
            }

            public override ObjectContext GetContext(string contextName) => Wrap(List.GetContext(contextName));

            public override void AddContext(ObjectContext ctxt)
            {
                ArgumentNullException.ThrowIfNull(ctxt);

                if (List.HasContext(ctxt.Name) || string.IsNullOrEmpty(ctxt.Name))
                {
                    throw new Exception(ErrorStatus.DuplicateRecordName);
                }

                _database.Bulk(() => List.AddContext(ctxt.Context));
            }

            public override void RemoveContext(string contextName)
            {
                DxfObjectContextCollection list = List;

                if (!list.HasContext(contextName))
                {
                    throw new Exception(ErrorStatus.KeyNotFound);
                }

                if (!list.CanRemoveContext(contextName))
                {
                    throw new Exception(ErrorStatus.ObjectIsReferenced);
                }

                _database.Bulk(() => List.RemoveContext(contextName));
            }

            private protected override ObjectContextCollectionEnumerator Walk() =>
                new Walker(List.Select(Wrap).ToArray());

            private static ObjectContext Wrap(DxfObjectContext context) =>
                context is DxfAnnotationScale scale ? new AnnotationScale(scale) : null;
        }

        private sealed class Walker : ObjectContextCollectionEnumerator
        {
            private readonly ObjectContext[] _contexts;
            private int _at = -1;

            public Walker(ObjectContext[] contexts) => _contexts = contexts;

            private protected override ObjectContext At => _contexts[_at];

            public override bool MoveNext() => ++_at < _contexts.Length;

            public override void Reset() => _at = -1;
        }
    }
}
