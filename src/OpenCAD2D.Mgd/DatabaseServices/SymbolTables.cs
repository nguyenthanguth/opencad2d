using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A table of named records, as AutoCAD's <c>SymbolTable</c>; its records are walked as their ids.</summary>
    public abstract class SymbolTable : DBObject, IEnumerable
    {
        private protected SymbolTable(Database database, ulong handle)
            : base(database, handle) { }

        private DxfSymbolTable Records => (DxfSymbolTable)Dxf;

        /// <summary>Gets the id of the record of a name, letters of either case the same; eKeyNotFound where there is none.</summary>
        /// <param name="key">The name.</param>
        /// <returns>The id.</returns>
        public ObjectId this[string key] => Has(key) ? IdNamed(key) : throw new Exception(ErrorStatus.KeyNotFound);

        /// <summary>Gets whether the table has a record of a name.</summary>
        /// <param name="key">The name.</param>
        /// <returns>True where it has.</returns>
        public bool Has(string key) => !string.IsNullOrEmpty(key) && Holds(key);

        /// <summary>Gets whether an id is a record of the table.</summary>
        /// <param name="id">The id.</param>
        /// <returns>True where it is.</returns>
        public bool Has(ObjectId id) => ReferenceEquals(id.Database, Home) && HoldsRecord(id.Number);

        /// <summary>Adds a new record to the table, which is open for write.</summary>
        /// <param name="value">The record, its name given.</param>
        /// <returns>The id of the record.</returns>
        public ObjectId Add(SymbolTableRecord value)
        {
            ArgumentNullException.ThrowIfNull(value);
            RequireWrite();

            if (value.Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            Home.OnOwner(() => Put(value));
            return value.ObjectId;
        }

        private protected virtual bool Holds(string name) => Records.Has(name);

        private protected virtual ObjectId IdNamed(string name) => Home.IdOf(Records[name]);

        private protected virtual bool HoldsRecord(ulong handle) =>
            Home.Find(handle) is DxfSymbolTableRecord record
            && !record.IsErased
            && Records.Has(record.Name)
            && ReferenceEquals(Records[record.Name], record);

        private protected virtual void Put(SymbolTableRecord record) => Home.Add(Records, record);

        private protected virtual ObjectId[] Ids() =>
            Records.Cast<DxfSymbolTableRecord>().Where(r => !r.IsErased).Select(Home.IdOf).ToArray();

        /// <summary>Walks the ids of the records.</summary>
        /// <returns>The walker.</returns>
        public virtual SymbolTableEnumerator GetEnumerator() => new SymbolTableEnumerator(Ids());

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Walks the records of a table, as AutoCAD's <c>SymbolTableEnumerator</c>.</summary>
    public class SymbolTableEnumerator : IEnumerator, IDisposable
    {
        private readonly ObjectId[] _ids;
        private int _at = -1;

        internal SymbolTableEnumerator(ObjectId[] ids) => _ids = ids;

        /// <summary>Gets the id walked to.</summary>
        public ObjectId Current => _ids[_at];

        object IEnumerator.Current => Current;

        /// <summary>Walks to the next.</summary>
        /// <returns>False past the last.</returns>
        public virtual bool MoveNext() => ++_at < _ids.Length;

        /// <summary>Goes back before the first.</summary>
        public virtual void Reset() => _at = -1;

        /// <summary>Lets go of nothing: there for <c>using</c>, as AutoCAD's.</summary>
        public void Dispose() => GC.SuppressFinalize(this);
    }

    /// <summary>A named record of a table, as AutoCAD's <c>SymbolTableRecord</c>.</summary>
    public abstract class SymbolTableRecord : DBObject
    {
        private protected SymbolTableRecord(DxfSymbolTableRecord own)
            : base(own) { }

        private protected SymbolTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets or sets the name.</summary>
        public string Name
        {
            get => Named;
            set
            {
                ArgumentNullException.ThrowIfNull(value);

                // The characters AutoCAD takes in no name.
                if (value.IndexOfAny(Refused) >= 0)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Named = value;
            }
        }

        private protected virtual string Named
        {
            get => ((DxfSymbolTableRecord)Dxf).Name ?? string.Empty;
            set
            {
                if (Home != null)
                {
                    Home.CheckRename((DxfSymbolTableRecord)Dxf, value);
                }

                Change<DxfSymbolTableRecord>(record => record.Name = value);
            }
        }

        private static readonly char[] Refused = { '<', '>', '/', '\\', '"', ':', ';', '?', '|', ',', '=', '`' };
    }

    /// <summary>The table of blocks, model space and paper space among them.</summary>
    public sealed class BlockTable : SymbolTable
    {
        internal BlockTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>A block: the entities of model space, of a layout or of a block definition, walked as their ids.</summary>
    public partial class BlockTableRecord : SymbolTableRecord, IEnumerable
    {
        /// <summary>The name of the block of model space.</summary>
        public static readonly string ModelSpace = "*MODEL_SPACE";

        /// <summary>The name of the block of paper space.</summary>
        public static readonly string PaperSpace = "*PAPER_SPACE";

        /// <summary>Makes a block definition, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public BlockTableRecord()
            : base(new DxfBlockTableRecord()) { }

        internal BlockTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfBlockTableRecord Block => (DxfBlockTableRecord)Dxf;

        /// <summary>Gets or sets the base point, which an insert places at its position.</summary>
        public Point3d Origin
        {
            get
            {
                GeoPoint3 origin = Block.Origin;
                return new Point3d(origin.X, origin.Y, origin.Z);
            }
            set => Change<DxfBlockTableRecord>(block => block.Origin = new GeoPoint3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets whether the block is that of a layout, model space among them.</summary>
        public bool IsLayout => Home != null && Block.IsLayout;

        /// <summary>Gets whether the block is one the program names, as <c>*U1</c>.</summary>
        public bool IsAnonymous => Home != null && Block.IsAnonymous;

        /// <summary>Adds a new entity to the block, which is in a drawing and open for write.</summary>
        /// <param name="entity">The entity, in no drawing yet.</param>
        /// <returns>The id it was given.</returns>
        public ObjectId AppendEntity(Entity entity)
        {
            ArgumentNullException.ThrowIfNull(entity);

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NotInDatabase, "Add the block to the block table first.");
            }

            RequireWrite();

            if (IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            if (entity.Home != null)
            {
                throw new Exception(
                    ReferenceEquals(entity.Home, Home) ? ErrorStatus.AlreadyInDB : ErrorStatus.NotFromThisDocument
                );
            }

            Home.OnOwner(() => Home.Append(Block, entity));
            return entity.ObjectId;
        }

        /// <summary>Walks the ids of the entities, in the order they are drawn.</summary>
        /// <returns>The walker.</returns>
        public BlockTableRecordEnumerator GetEnumerator()
        {
            var ids = new List<ObjectId>();

            if (Home != null)
            {
                // The entities of an external reference are those of the drawing it references.
                Database reference = Block.IsFromExternalReference ? Home.ReferenceOf(Block) : null;
                Database drawing = reference ?? Home;

                foreach (DxfEntity entity in reference == null ? Block : reference.Drawing.ModelSpace)
                {
                    if (!entity.IsErased)
                    {
                        ids.Add(drawing.IdOf(entity));
                    }
                }
            }

            return new BlockTableRecordEnumerator(ids.ToArray());
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Walks the entities of a block, as AutoCAD's <c>BlockTableRecordEnumerator</c>.</summary>
    public sealed class BlockTableRecordEnumerator : IEnumerator, IDisposable
    {
        private readonly SymbolTableEnumerator _walk;

        internal BlockTableRecordEnumerator(ObjectId[] ids) => _walk = new SymbolTableEnumerator(ids);

        /// <summary>Gets the id walked to.</summary>
        public ObjectId Current => _walk.Current;

        object IEnumerator.Current => Current;

        /// <summary>Walks to the next.</summary>
        /// <returns>False past the last.</returns>
        public bool MoveNext() => _walk.MoveNext();

        /// <summary>Goes back before the first.</summary>
        public void Reset() => _walk.Reset();

        /// <summary>Lets go of nothing: there for <c>using</c>, as AutoCAD's.</summary>
        public void Dispose() => _walk.Dispose();
    }

    /// <summary>The table of layers.</summary>
    public sealed class LayerTable : SymbolTable
    {
        internal LayerTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>A layer.</summary>
    public class LayerTableRecord : SymbolTableRecord
    {
        /// <summary>Makes a layer, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public LayerTableRecord()
            : base(new DxfLayerTableRecord()) { }

        internal LayerTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfLayerTableRecord Layer => (DxfLayerTableRecord)Dxf;

        // The application whose data keeps a layer's transparency.
        private const string Clear = "AcCmTransparency";

        /// <summary>
        /// Gets or sets the colour of the layer, of an index or red, green and blue of its own; 7 as it is made. By layer and
        /// by block are taken and change nothing, as in AutoCAD 2021.
        /// </summary>
        public Color Color
        {
            get => Color.Of(Layer.Color);
            set
            {
                EntityColor given = (value ?? throw new NullReferenceException()).EntityColor;

                if (given.IsByLayer || given.IsByBlock)
                {
                    return;
                }

                // A layer takes a colour of the index or a true colour in a drawing.
                DxfColor color =
                    given.IsByColor || (given.IsByAci && given.ColorIndex > 0)
                        ? value.ToDxf()
                        : throw new Exception(ErrorStatus.InvalidInput, "A layer of OpenCAD2D holds no such colour.");
                Change<DxfLayerTableRecord>(layer => layer.Color = color);
            }
        }

        /// <summary>Gets <see cref="Color"/> as one number.</summary>
        public EntityColor EntityColor => Color.EntityColor;

        /// <summary>
        /// Gets or sets how much the layer's entities by layer let show through them: by layer where the layer says nothing,
        /// by block or an alpha from 0, clear, to 255, solid.
        /// </summary>
        public Transparency Transparency
        {
            get
            {
                foreach (DxfTypedValue data in Layer.GetXDataForApplication(Clear) ?? Array.Empty<DxfTypedValue>())
                {
                    if (
                        data.TypeCode == 1071
                        && int.TryParse(data.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                    )
                    {
                        return Transparency.OfNumber(number);
                    }
                }

                return new Transparency(TransparencyMethod.ByLayer);
            }
            set
            {
                // Refused before anything is written.
                value.ToDxf();
                var data = new List<DxfTypedValue> { new DxfTypedValue(1001, Clear) };

                if (!value.IsByLayer)
                {
                    data.Add(new DxfTypedValue(1071, value.Number.ToString(CultureInfo.InvariantCulture)));
                }

                Change<DxfLayerTableRecord>(layer => layer.XData = data);
            }
        }

        /// <summary>Gets or sets whether the layer is switched off.</summary>
        public bool IsOff
        {
            get => Layer.IsOff;
            set => Change<DxfLayerTableRecord>(layer => layer.IsOff = value);
        }

        /// <summary>Gets or sets whether the layer is frozen; the current layer is not (eInvalidLayer).</summary>
        public bool IsFrozen
        {
            get => Layer.IsFrozen;
            set
            {
                if (value && Home != null && ObjectId == Home.Clayer)
                {
                    throw new Exception(ErrorStatus.InvalidLayer);
                }

                Change<DxfLayerTableRecord>(layer => layer.IsFrozen = value);
            }
        }

        /// <summary>Gets or sets whether the layer is locked.</summary>
        public bool IsLocked
        {
            get => Layer.IsLocked;
            set => Change<DxfLayerTableRecord>(layer => layer.IsLocked = value);
        }

        /// <summary>Gets or sets whether the layer is plotted.</summary>
        public bool IsPlottable
        {
            get => Layer.IsPlottable;
            set => Change<DxfLayerTableRecord>(layer => layer.IsPlottable = value);
        }

        /// <summary>Gets or sets the words that describe the layer.</summary>
        public string Description
        {
            get => Layer.Description ?? string.Empty;
            set => Change<DxfLayerTableRecord>(layer => layer.Description = value ?? string.Empty);
        }
    }
}
