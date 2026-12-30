using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A block placed in a drawing, as AutoCAD's <c>BlockReference</c>. As in AutoCAD, its attributes are entities of their
    /// own: setting the position, rotation or scale leaves them where they are, and <see cref="Entity.TransformBy"/> moves
    /// them with the block.
    /// </summary>
    public class BlockReference : Entity
    {
        /// <summary>Makes a reference to a block, in no drawing.</summary>
        /// <param name="position">Where the block's origin goes.</param>
        /// <param name="blockTableRecord">The block.</param>
        /// <exception cref="Runtime.Exception">eNullObjectId for no id, eNotThatKindOfClass for an id of no block.</exception>
        public BlockReference(Point3d position, ObjectId blockTableRecord)
            : base(Make(position, blockTableRecord)) => _blocks = blockTableRecord.Database;

        private protected BlockReference(DxfEntity own, Database blocks)
            : base(own) => _blocks = blocks;

        internal BlockReference(Database database, ulong handle)
            : base(database, handle) { }

        // The drawing of the block, for the ids of a reference in no drawing.
        private readonly Database _blocks;

        private DxfBlockReference Insert => (DxfBlockReference)Dxf;

        // What a reference answers of its block and its place, which a table, a block reference too as AutoCAD's, answers
        // from its own data.
        private protected virtual DxfBlockTableRecord PlacedBlock => Insert.BlockTableRecord;

        private protected virtual void SetPlacedBlock(DxfBlockTableRecord record) =>
            Change<DxfBlockReference>(insert => insert.BlockTableRecord = record);

        private protected virtual Point3d PlacedAt
        {
            get => Wrapping.From(Insert.Position);
            set => Place(insert => insert.Position = Wrapping.To(value));
        }

        private protected virtual double PlacedRotation
        {
            get => Insert.Rotation;
            set => Place(insert => insert.Rotation = value);
        }

        private protected virtual Scale3d PlacedScale
        {
            get
            {
                GeoVector3 scale = Insert.ScaleFactors;
                return new Scale3d(scale.X, scale.Y, scale.Z);
            }
            set
            {
                bool uneven = Math.Abs(value.X) != Math.Abs(value.Y) || Math.Abs(value.X) != Math.Abs(value.Z);

                if (uneven && Insert.BlockTableRecord?.BlockScaling == DxfBlockScaling.Uniform)
                {
                    RequireWrite();
                    return;
                }

                Place(insert => insert.ScaleFactors = new GeoVector3(value.X, value.Y, value.Z));
            }
        }

        private protected virtual Vector3d PlacedNormal
        {
            get => Wrapping.From(Insert.Normal);
            set
            {
                Wrapping.Direction(value);
                Place(insert => insert.Normal = Wrapping.To(value));
            }
        }

        private protected virtual Matrix3d PlacedTransform
        {
            get => Wrapping.From(Insert.BlockTransform);
            set
            {
                GeoTransform3 transform = Wrapping.To(value);
                Place(insert => insert.BlockTransform = transform);
            }
        }

        /// <summary>Gets or sets the block placed.</summary>
        /// <exception cref="Runtime.Exception">
        /// eNullObjectId for no id, eNotThatKindOfClass for an id of no block, eKeyNotFound for a layout's block, eInvalidInput
        /// where the block would come to hold itself.
        /// </exception>
        public ObjectId BlockTableRecord
        {
            get => RecordId(PlacedBlock);
            set
            {
                DxfBlockTableRecord record = Record(value);

                if (record.IsLayout)
                {
                    throw new Exception(ErrorStatus.KeyNotFound);
                }

                if (Home != null && !ReferenceEquals(value.Database, Home))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                SetPlacedBlock(record);
            }
        }

        /// <summary>Gets the name of the block placed: that of an anonymous copy for a dynamic block set otherwise.</summary>
        public string Name => Dxf is DxfBlockReference insert ? insert.Name : PlacedBlock?.Name ?? string.Empty;

        /// <summary>Gets or sets where the block's origin goes, in world coordinates.</summary>
        public Point3d Position
        {
            get => PlacedAt;
            set => PlacedAt = value;
        }

        /// <summary>Gets or sets the turn, in radians counter-clockwise in the plane of <see cref="Normal"/>.</summary>
        public double Rotation
        {
            get => PlacedRotation;
            set => PlacedRotation = value;
        }

        /// <summary>
        /// Gets or sets the factors along the block's x, y and z. A factor of 0 is refused. Factors that differ in size are
        /// not taken by a block that scales alike only (<c>BlockScaling.Uniform</c>), and nothing is said, as in AutoCAD.
        /// </summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a factor of 0.</exception>
        public Scale3d ScaleFactors
        {
            get => PlacedScale;
            set => PlacedScale = value;
        }

        /// <summary>Gets or sets the normal of the plane the block is placed in.</summary>
        public Vector3d Normal
        {
            get => PlacedNormal;
            set => PlacedNormal = value;
        }

        /// <summary>Gets or sets the transformation that takes the block's coordinates to the world's.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a transformation that shears.</exception>
        public Matrix3d BlockTransform
        {
            get => PlacedTransform;
            set => PlacedTransform = value;
        }

        /// <summary>Gets the units of the block placed.</summary>
        public UnitsValue BlockUnit => (UnitsValue)(Dxf is DxfBlockReference insert ? insert.BlockUnit : 0);

        /// <summary>Gets the factor from the block's units to the drawing's: 25.4 for a block in inches in a drawing in millimetres.</summary>
        public double UnitFactor => Dxf is DxfBlockReference insert ? insert.UnitFactor : 1.0;

        /// <summary>Gets whether the reference explodes as a block reference does: false, as AutoCAD 2021 answers.</summary>
        public virtual bool TreatAsBlockRefForExplode => false;

        /// <summary>Gets the attributes of the reference.</summary>
        public AttributeCollection AttributeCollection => new AttributeCollection(this);

        /// <summary>Gets whether the block placed is a dynamic one.</summary>
        public bool IsDynamicBlock => Dxf is DxfBlockReference { IsDynamicBlock: true };

        /// <summary>Gets the dynamic block placed; for a static block, the block itself.</summary>
        public ObjectId DynamicBlockTableRecord =>
            RecordId((Dxf as DxfBlockReference)?.DynamicBlockTableRecord ?? PlacedBlock);

        /// <summary>Gets the anonymous copy of a dynamic block that is placed; no id where the block itself is.</summary>
        public ObjectId AnonymousBlockTableRecord => RecordId((Dxf as DxfBlockReference)?.AnonymousBlockTableRecord);

        /// <summary>Gets the properties of a dynamic block reference; none for a static one.</summary>
        public DynamicBlockReferencePropertyCollection DynamicBlockReferencePropertyCollection =>
            new DynamicBlockReferencePropertyCollection(this);

        /// <summary>Gives a dynamic block reference the block's own state again.</summary>
        public virtual void ResetBlock() => Rewrite(insert => insert.ResetBlock());

        /// <summary>Makes the reference one of a new anonymous static block that draws what it draws now.</summary>
        public virtual void ConvertToStaticBlock() => Rewrite(insert => insert.ConvertToStaticBlock());

        /// <summary>Makes the reference one of a new static block of a name that draws what it draws now.</summary>
        /// <param name="newBlockName">The name, not yet taken.</param>
        public virtual void ConvertToStaticBlock(string newBlockName)
        {
            ArgumentNullException.ThrowIfNull(newBlockName);
            Rewrite(insert => insert.ConvertToStaticBlock(newBlockName));
        }

        /// <summary>
        /// Appends to the block that holds the reference what it breaks into, as <see cref="Entity.Explode"/> gives it; the
        /// reference stays.
        /// </summary>
        public virtual void ExplodeToOwnerSpace()
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NotInDatabase);
            }

            RequireWrite();
            var entity = (DxfEntity)Dxf;
            var owner = (DxfBlockTableRecord)entity.Owner;

            // An array of blocks is not exploded, but gives its first cell here, as in AutoCAD 2021.
            if (entity is DxfMInsertBlock array)
            {
                Home.ExplodeFirstCell(owner, array);
                return;
            }

            IReadOnlyList<DxfEntity> pieces = null;
            Refusals.Run(() => pieces = entity.Explode());
            Home.OnOwner(() =>
            {
                foreach (DxfEntity piece in pieces)
                {
                    var made = (Entity)Detached(piece);
                    Home.Append(owner, made);
                    made.Close();
                }

                // As AutoCAD 2021, which keeps the clips of the references the block holds here and not in Explode.
                if (entity is DxfBlockReference exploded)
                {
                    CadEntityCopy.KeepNestedClips(exploded, pieces);
                }
            });
        }

        /// <summary>
        /// Gets the box of the reference: the box of the block's entities taken through <see cref="BlockTransform"/>, with the
        /// boxes of the visible attributes, as AutoCAD 2021 gives it; looser than <see cref="GeometryExtentsBestFit()"/> for a
        /// turned reference.
        /// </summary>
        public override Extents3d GeometricExtents =>
            Asked(() => Dxf is DxfBlockReference ? Measured(Box) : base.GeometricExtents);

        private T Measured<T>(Func<T> read)
        {
            Database drawing = Home ?? _blocks ?? HostApplicationServices.WorkingDatabase;
            return drawing == null ? read() : drawing.Measured(read);
        }

        private Extents3d Box()
        {
            DxfBlockReference insert = Insert;
            var inside = new List<GeoPoint3>();

            foreach (DxfEntity entity in insert.BlockTableRecord ?? Enumerable.Empty<DxfEntity>())
            {
                if (!entity.IsErased && entity.Visible && !(entity is DxfAttributeDefinition { Constant: false }))
                {
                    AddBox(entity, inside);
                }
            }

            var found = new List<GeoPoint3>();

            if (inside.Count > 0)
            {
                GeoTransform3 transform = insert.BlockTransform;
                double[] xs = { inside.Min(p => p.X), inside.Max(p => p.X) };
                double[] ys = { inside.Min(p => p.Y), inside.Max(p => p.Y) };
                double[] zs = { inside.Min(p => p.Z), inside.Max(p => p.Z) };

                for (int corner = 0; corner < 8; corner++)
                {
                    found.Add(
                        transform.Transform(new GeoPoint3(xs[corner & 1], ys[(corner >> 1) & 1], zs[corner >> 2]))
                    );
                }
            }

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                if (!attribute.IsErased && attribute.Visible && !attribute.Invisible)
                {
                    AddBox(attribute, found);
                }
            }

            return found.Count == 0
                ? throw new Exception(ErrorStatus.NullExtents)
                : new Extents3d(
                    new Point3d(found.Min(p => p.X), found.Min(p => p.Y), found.Min(p => p.Z)),
                    new Point3d(found.Max(p => p.X), found.Max(p => p.Y), found.Max(p => p.Z))
                );
        }

        // What has no box, as a ray, gives none.
        private static void AddBox(DxfEntity entity, List<GeoPoint3> points)
        {
            try
            {
                GeoAabb3 box = entity.GeometricExtents;
                points.Add(box.Min);
                points.Add(box.Max);
            }
            catch (InvalidOperationException)
            {
                return;
            }
        }

        /// <summary>Gets the box of what the reference draws, its attributes included, in world coordinates.</summary>
        /// <returns>The box.</returns>
        public Extents3d GeometryExtentsBestFit() => GeometryExtentsBestFit(Matrix3d.Identity);

        /// <summary>Gets the box of what the reference draws, seen through a further transformation.</summary>
        /// <param name="parentTransform">The transformation of what holds the reference.</param>
        /// <returns>The box.</returns>
        /// <exception cref="Runtime.Exception">eInvalidExtents for an array of blocks, eNullExtents where nothing is drawn.</exception>
        public Extents3d GeometryExtentsBestFit(Matrix3d parentTransform)
        {
            if (!(Dxf is DxfBlockReference))
            {
                Extents3d own = GeometricExtents;
                var corners = new Extents3d();

                for (int corner = 0; corner < 8; corner++)
                {
                    corners.AddPoint(
                        new Point3d(
                            (corner & 1) == 0 ? own.MinPoint.X : own.MaxPoint.X,
                            (corner & 2) == 0 ? own.MinPoint.Y : own.MaxPoint.Y,
                            (corner & 4) == 0 ? own.MinPoint.Z : own.MaxPoint.Z
                        ).TransformBy(parentTransform)
                    );
                }

                return corners;
            }

            // AutoCAD 2021 answers eInvalidExtents too where the block draws nothing but its attributes.
            if (
                Insert is DxfMInsertBlock
                || Insert.BlockTableRecord?.All(e => e is DxfAttributeDefinition { Constant: false }) == true
            )
            {
                throw new Exception(ErrorStatus.InvalidExtents);
            }

            try
            {
                // The library answers GeometricExtents for no transformation: asked one unit along x, and taken back.
                bool still = parentTransform == Matrix3d.Identity;
                var step = new Vector3d(still ? 1.0 : 0.0, 0.0, 0.0);
                GeoTransform3 parent = Wrapping.To(still ? Matrix3d.Displacement(step) : parentTransform);
                GeoAabb3 box = Measured(() => Insert.GeometryExtentsBestFit(parent));
                return new Extents3d(Wrapping.From(box.Min) - step, Wrapping.From(box.Max) - step);
            }
            catch (InvalidOperationException refused)
            {
                throw new Exception(ErrorStatus.NullExtents, refused.Message);
            }
        }

        // A change of the reference that may make or take blocks: told to the open edit as one of the reference.
        internal void Rewrite(Action<DxfBlockReference> write)
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (!(Dxf is DxfBlockReference))
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            Change<DxfBlockReference>(write);
        }

        // A change of where the reference stands. The library takes the attributes along, as ATTSYNC would; AutoCAD's
        // properties leave them where they are, so each is put back.
        private void Place(Action<DxfBlockReference> write) =>
            Change<DxfBlockReference>(insert =>
            {
                var held = insert
                    .AttributeCollection.Select(a =>
                        (
                            Attribute: a,
                            a.Height,
                            a.WidthFactor,
                            a.Normal,
                            a.Rotation,
                            a.Oblique,
                            a.IsMirroredInX,
                            a.IsMirroredInY,
                            a.Position,
                            Second: a.IsDefaultAlignment ? (GeoPoint3?)null : a.AlignmentPoint,
                            Lines: a.IsMTextAttribute ? a.MTextAttribute : null
                        )
                    )
                    .ToList();
                write(insert);

                foreach (var was in held)
                {
                    if (was.Lines != null)
                    {
                        was.Attribute.MTextAttribute = was.Lines;
                    }

                    was.Attribute.Height = was.Height;
                    was.Attribute.WidthFactor = was.WidthFactor;
                    was.Attribute.SetPlacement(
                        was.Normal,
                        was.Rotation,
                        was.Oblique,
                        was.IsMirroredInX,
                        was.IsMirroredInY,
                        was.Position,
                        was.Second
                    );
                }
            });

        // The id of a block the reference names: of its own drawing, or, in no drawing, of the drawing the block is of.
        private ObjectId RecordId(DxfBlockTableRecord record)
        {
            if (record == null)
            {
                return ObjectId.Null;
            }

            Database drawing = Home ?? _blocks;

            // A copy in no drawing, as a piece of an explode, is of the working drawing only where that holds its block.
            if (drawing == null && HostApplicationServices.WorkingDatabase is Database working && working.Holds(record))
            {
                drawing = working;
            }

            return drawing?.IdOf(record) ?? ObjectId.Null;
        }

        internal void Append(AttributeReference attribute)
        {
            if (attribute.Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            RequireWrite();
            attribute.TakeDefaults(Home);
            var made = (DxfAttributeReference)attribute.Dxf;
            DxfBlockReference insert = Insert;
            Home.OnOwner(() =>
            {
                Home.Changing(insert);
                Refusals.Run(() => insert.AttributeCollection.AppendAttribute(made));
                Home.Adopt(attribute, made);
                Home.Place(made);
                attribute.TakeField();
            });
        }

        internal IReadOnlyList<DxfDynamicBlockReferenceProperty> DynamicProperties() =>
            (Dxf as DxfBlockReference)?.DynamicBlockReferencePropertyCollection
            ?? (IReadOnlyList<DxfDynamicBlockReferenceProperty>)System.Array.Empty<DxfDynamicBlockReferenceProperty>();

        internal ObjectId[] AttributeIds(bool erasedToo)
        {
            if (Home == null || !(Dxf is DxfBlockReference))
            {
                return System.Array.Empty<ObjectId>();
            }

            DxfBlockReference insert = Insert;
            // Asked once for the walk, not for each attribute.
            DxfDatabase drawing = Home.Drawing;
            var ids = new List<ObjectId>();

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                if (erasedToo || !attribute.IsErased)
                {
                    ids.Add(Home.IdOfFound(attribute, drawing));
                }
            }

            return ids.ToArray();
        }

        internal static DxfBlockTableRecord Record(ObjectId id)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            return id.Database.Find(id.Number) as DxfBlockTableRecord
                ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        private static DxfBlockReference Make(Point3d position, ObjectId block)
        {
            DxfBlockTableRecord record = Record(block);
            return Wrapping.Made(() => new DxfBlockReference(Wrapping.To(position), record));
        }
    }

    /// <summary>A block placed in rows and columns, as AutoCAD's <c>MInsertBlock</c>.</summary>
    public class MInsertBlock : BlockReference
    {
        /// <summary>Makes an array of no rows or columns, in no drawing.</summary>
        public MInsertBlock()
            : base(new DxfMInsertBlock(), null) { }

        /// <summary>Makes an array of a block, in no drawing.</summary>
        /// <param name="position">Where the first block's origin goes.</param>
        /// <param name="blockTableRecord">The block.</param>
        /// <param name="columns">How many along x.</param>
        /// <param name="rows">How many along y.</param>
        /// <param name="colSpacing">The step from one column to the next.</param>
        /// <param name="rowSpacing">The step from one row to the next.</param>
        public MInsertBlock(
            Point3d position,
            ObjectId blockTableRecord,
            short columns,
            short rows,
            double colSpacing,
            double rowSpacing
        )
            : base(Make(position, blockTableRecord, columns, rows, colSpacing, rowSpacing), blockTableRecord.Database)
        { }

        internal MInsertBlock(Database database, ulong handle)
            : base(database, handle) { }

        private DxfMInsertBlock Array => (DxfMInsertBlock)Dxf;

        /// <summary>Gets or sets how many blocks stand along x.</summary>
        public short Columns
        {
            get => Array.Columns;
            set => Change<DxfMInsertBlock>(array => array.Columns = value);
        }

        /// <summary>Gets or sets how many blocks stand along y.</summary>
        public short Rows
        {
            get => Array.Rows;
            set => Change<DxfMInsertBlock>(array => array.Rows = value);
        }

        /// <summary>Gets or sets the step from one column to the next.</summary>
        public double ColumnSpacing
        {
            get => Array.ColumnSpacing;
            set => Change<DxfMInsertBlock>(array => array.ColumnSpacing = value);
        }

        /// <summary>Gets or sets the step from one row to the next.</summary>
        public double RowSpacing
        {
            get => Array.RowSpacing;
            set => Change<DxfMInsertBlock>(array => array.RowSpacing = value);
        }

        private static DxfMInsertBlock Make(
            Point3d position,
            ObjectId block,
            short columns,
            short rows,
            double columnSpacing,
            double rowSpacing
        )
        {
            DxfBlockTableRecord record = Record(block);
            return Wrapping.Made(() =>
                new DxfMInsertBlock(Wrapping.To(position), record, columns, rows, columnSpacing, rowSpacing)
            );
        }
    }

    /// <summary>The attributes of a block reference, walked as their ids, as AutoCAD's <c>AttributeCollection</c>.</summary>
    public sealed class AttributeCollection : ICollection
    {
        private readonly BlockReference _reference;

        internal AttributeCollection(BlockReference reference) => _reference = reference;

        /// <summary>Gets how many attributes the reference has, erased ones not counted.</summary>
        public int Count => Ids(false).Length;

        /// <summary>Gets the id of an attribute.</summary>
        /// <param name="index">Which, from 0.</param>
        /// <returns>The id.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The reference has no attribute of that number.</exception>
        public ObjectId this[int index] => Ids(false)[Checked(index)];

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Appends an attribute to the reference, which is in a drawing and open for write.</summary>
        /// <param name="attributeToAddToBlockReference">The attribute, in no drawing yet, its tag given.</param>
        /// <returns>The id it was given.</returns>
        /// <exception cref="Runtime.Exception">eNoDatabase for a reference in no drawing, eAlreadyInDb.</exception>
        public ObjectId AppendAttribute(AttributeReference attributeToAddToBlockReference)
        {
            ArgumentNullException.ThrowIfNull(attributeToAddToBlockReference);
            _reference.Append(attributeToAddToBlockReference);
            return attributeToAddToBlockReference.ObjectId;
        }

        /// <summary>Copies the ids into an array.</summary>
        /// <param name="array">Where.</param>
        /// <param name="index">From which place of it.</param>
        public void CopyTo(ObjectId[] array, int index) => Ids(false).CopyTo(array, index);

        void ICollection.CopyTo(Array array, int index) => Ids(false).CopyTo(array, index);

        /// <summary>Walks the ids of the attributes, erased ones among them, as AutoCAD's walk does.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => Ids(true).GetEnumerator();

        private int Checked(int index) =>
            index >= 0 && index < Count ? index : throw new ArgumentOutOfRangeException(nameof(index));

        private ObjectId[] Ids(bool erasedToo) => _reference.AttributeIds(erasedToo);
    }
}
