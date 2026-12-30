using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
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

        /// <summary>
        /// Gets the id of the record of a name, letters of either case the same; eKeyNotFound where there is none, and
        /// eInvalidKey for no name at all.
        /// </summary>
        /// <param name="key">The name.</param>
        /// <returns>The id.</returns>
        public ObjectId this[string key]
        {
            get
            {
                if (key == null)
                {
                    throw new Exception(ErrorStatus.InvalidKey);
                }

                ObjectId found = IdNamed(key);

                if (!found.IsNull)
                {
                    return found;
                }

                // A table that includes the erased gives the erased record of the name where no other has it.
                ObjectId erased = _withErased
                    ? Home.ErasedRecords(Records).FirstOrDefault(r => Same(r.Record.Name, key)).Id
                    : ObjectId.Null;
                return !erased.IsNull ? erased : throw new Exception(ErrorStatus.KeyNotFound);
            }
        }

        /// <summary>Gets whether the table has a record of a name; an erased record is not counted.</summary>
        /// <param name="key">The name.</param>
        /// <returns>True where it has.</returns>
        public bool Has(string key) => key != null && Holds(key);

        /// <summary>Gets whether an id is a record of the table, one erased since the drawing was read included.</summary>
        /// <param name="id">The id.</param>
        /// <returns>True where it is.</returns>
        public bool Has(ObjectId id) => ReferenceEquals(id.Database, Home) && HoldsRecord(id.Number);

        /// <summary>
        /// Gets the table as one whose walk and names take in the records erased since the drawing was read; those come
        /// after the others.
        /// </summary>
        public SymbolTable IncludingErased
        {
            get
            {
                SymbolTable other = Another();
                other._withErased = true;
                return other;
            }
        }

        // This table again, open as this one is.
        private SymbolTable Another()
        {
            var other = (SymbolTable)ObjectClasses.Wrap(Home, Number, Dxf);
            other.IsReadEnabled = IsReadEnabled;
            other.IsWriteEnabled = IsWriteEnabled;
            return other;
        }

        private protected static bool Same(string a, string b) =>
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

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

            TellOpening();
            ReceivedChild = true;
            Home.OnOwner(() => Put(value));
            return value.ObjectId;
        }

        private protected virtual bool Holds(string name) => Records.Has(name);

        private protected virtual ObjectId IdNamed(string name)
        {
            DxfSymbolTableRecord record = CadViewRecordGroups.Record(Records, name);
            return record != null ? Home.IdOfFound(record, Home.Current) : ObjectId.Null;
        }

        private protected virtual bool HoldsRecord(ulong handle) =>
            Home.ErasedRecords(Records).Any(r => r.Id.Number == handle)
            || (
                Home.Find(handle) is DxfSymbolTableRecord record
                && Records.Has(record.Name)
                && ReferenceEquals(Records[record.Name], record)
            );

        private protected virtual void Put(SymbolTableRecord record) => Home.Add(Records, record);

        private protected virtual ObjectId[] Ids()
        {
            IEnumerable<ObjectId> ids = Records
                .Cast<DxfSymbolTableRecord>()
                .Where(r => !r.IsErased && Walks(r))
                .Select(Home.IdOf);

            if (_withErased)
            {
                ids = ids.Concat(Home.ErasedRecords(Records).Where(r => Walks(r.Record)).Select(r => r.Id));
            }

            return ids.ToArray();
        }

        // Whether the walk gives a record of the table.
        private protected virtual bool Walks(DxfSymbolTableRecord record) => true;

        private bool _withErased;

        /// <summary>Walks the ids of the records.</summary>
        /// <returns>The walker.</returns>
        public virtual SymbolTableEnumerator GetEnumerator() => new SymbolTableEnumerator(Ids);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Walks the records of a table, as AutoCAD's <c>SymbolTableEnumerator</c>.</summary>
    public class SymbolTableEnumerator : IEnumerator, IDisposable
    {
        private readonly Func<ObjectId[]> _read;
        private readonly List<ObjectId> _ids = new List<ObjectId>();
        private HashSet<ObjectId> _met;
        private int _at = -1;

        internal SymbolTableEnumerator(Func<ObjectId[]> read)
        {
            _read = read;
            _ids.AddRange(read());
        }

        /// <summary>Gets the id walked to; InvalidOperationException before the first and past the last.</summary>
        public ObjectId Current =>
            _at >= 0 && _at < _ids.Count
                ? _ids[_at]
                : throw new InvalidOperationException("The walker stands on no record.");

        object IEnumerator.Current => Current;

        /// <summary>Walks to the next; a record added while walking is walked to, as AutoCAD's walk goes on to it.</summary>
        /// <returns>False past the last.</returns>
        public virtual bool MoveNext()
        {
            if (_at + 1 >= _ids.Count && _at < _ids.Count)
            {
                // Looked for again only at the end: a walk of 5000 layers reads its table twice.
                _met ??= new HashSet<ObjectId>(_ids);

                foreach (ObjectId id in _read())
                {
                    if (_met.Add(id))
                    {
                        _ids.Add(id);
                    }
                }
            }

            if (_at < _ids.Count)
            {
                _at++;
            }

            return _at < _ids.Count;
        }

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

        /// <summary>
        /// Gets or sets the name: none of &lt; &gt; / \ " : ; ? * | = , ` in it, a | between other letters excepted, no
        /// space at either end; eInvalidInput for another, none at all included, and eDuplicateRecordName for one the table
        /// has. A record in a drawing takes no | either: AutoCAD 2021 takes it, and its AUDIT then faults the name.
        /// </summary>
        public string Name
        {
            get => Named;
            set
            {
                CheckName(value);

                if (Home != null && value?.Contains('|') == true && !IsDependent)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Named = value ?? string.Empty;
            }
        }

        /// <summary>Gets whether the record comes from another drawing attached to this one.</summary>
        public bool IsDependent => Dxf is DxfSymbolTableRecord record && record.IsDependent;

        /// <summary>Gets whether a record from another drawing was found there.</summary>
        public bool IsResolved => Dxf is DxfSymbolTableRecord record && record.IsResolved;

        private protected virtual void CheckName(string name)
        {
            if (!SymbolUtilityServices.IsName(name, true))
            {
                throw new Exception(ErrorStatus.InvalidInput);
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
    }

    /// <summary>The table of blocks, model space and paper space among them.</summary>
    [System.Reflection.DefaultMember("Item")]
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

        private protected override void CheckName(string name)
        {
            // A block in no drawing takes no name at all, as AutoCAD 2021's.
            if (Home == null && string.IsNullOrEmpty(name))
            {
                return;
            }

            if (name == null || name.IndexOfAny("<>/\\\":;?|,=`".ToCharArray()) >= 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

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

        /// <summary>Gets the layout whose space the block is; null for a block that is no space.</summary>
        public ObjectId LayoutId =>
            Home?.Drawing.Layouts.FirstOrDefault(l => !l.IsErased && ReferenceEquals(l.BlockTableRecord, Block))
                is DxfLayout layout
                ? Home.IdOf(layout)
                : ObjectId.Null;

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

            TellOpening();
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
                DxfBlockTableRecord block = Block;
                // The entities of an external reference are those of the drawing it references.
                Database reference = block.IsFromExternalReference ? Home.ReferenceOf(block) : null;
                Database home = reference ?? Home;
                // Asked once for the walk, not for each entity.
                DxfDatabase drawing = home.Drawing;

                foreach (DxfEntity entity in reference == null ? block : drawing.ModelSpace)
                {
                    if (!entity.IsErased)
                    {
                        ids.Add(home.IdOfFound(entity, drawing));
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
        // The entities the block had when the walk began; nothing added since is walked to, so nothing is read again.
        private readonly ObjectId[] _ids;
        private int _at = -1;

        internal BlockTableRecordEnumerator(ObjectId[] ids) => _ids = ids;

        /// <summary>Gets the id walked to.</summary>
        public ObjectId Current =>
            _at >= 0 && _at < _ids.Length
                ? _ids[_at]
                : throw new InvalidOperationException("The walker stands on no record.");

        object IEnumerator.Current => Current;

        /// <summary>Walks to the next.</summary>
        /// <returns>False past the last.</returns>
        public bool MoveNext()
        {
            if (_at < _ids.Length)
            {
                _at++;
            }

            return _at < _ids.Length;
        }

        /// <summary>Goes back before the first.</summary>
        public void Reset() => _at = -1;

        /// <summary>Lets go of nothing: there for <c>using</c>, as AutoCAD's.</summary>
        public void Dispose() => GC.SuppressFinalize(this);
    }
}
