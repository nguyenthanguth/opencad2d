using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>What a block says of itself and of the references to it.</content>
    public partial class BlockTableRecord
    {
        private protected override string Named
        {
            get => base.Named;
            set
            {
                // The blocks of the layouts keep their names, and no other takes one of theirs.
                if (
                    (Home != null && value.Length == 0)
                    || IsLayout
                    || string.Equals(value, ModelSpace, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, PaperSpace, StringComparison.OrdinalIgnoreCase)
                )
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                base.Named = value;
            }
        }

        /// <summary>Gets whether the block holds an attribute definition.</summary>
        public bool HasAttributeDefinitions =>
            Home != null && Block.Any(entity => entity is DxfAttributeDefinition && !entity.IsErased);

        /// <summary>Gets whether the block is a dynamic one.</summary>
        public bool IsDynamicBlock => Home != null && Block.IsDynamicBlock;

        /// <summary>Gets or sets the unit the block was drawn in, which an insert scales it from.</summary>
        public UnitsValue Units
        {
            get => (UnitsValue)Block.Units;
            set => Change<DxfBlockTableRecord>(block => block.Units = (DxfUnits)value);
        }

        /// <summary>Gets or sets whether EXPLODE takes a reference to the block.</summary>
        public bool Explodable
        {
            get => Block.Explodable;
            set => Change<DxfBlockTableRecord>(block => block.Explodable = value);
        }

        /// <summary>Gets or sets whether the references to the block may be scaled unevenly.</summary>
        public BlockScaling BlockScaling
        {
            get => (BlockScaling)Block.BlockScaling;
            set => Change<DxfBlockTableRecord>(block => block.BlockScaling = (DxfBlockScaling)value);
        }

        /// <summary>Gets or sets the words that describe the block.</summary>
        public string Comments
        {
            get => Block.Comments ?? string.Empty;
            set => Change<DxfBlockTableRecord>(block => block.Comments = value ?? string.Empty);
        }

        /// <summary>Gets or sets the path of the file the block is of.</summary>
        public string PathName
        {
            get => Block.PathName ?? string.Empty;
            set => Change<DxfBlockTableRecord>(block => block.PathName = value ?? string.Empty);
        }

        /// <summary>Gets whether the block has a preview picture.</summary>
        public bool HasPreviewIcon => Block.HasPreviewIcon;

        /// <summary>Gets whether the block is of an external reference.</summary>
        public bool IsFromExternalReference => Block.IsFromExternalReference;

        /// <summary>Gets whether the external reference is an overlay.</summary>
        public bool IsFromOverlayReference => Block.IsFromOverlayReference;

        /// <summary>Gets or sets whether the external reference is unloaded; set, it unloads or reloads it.</summary>
        public bool IsUnloaded
        {
            get => XrefStatus == XrefStatus.Unloaded;
            set
            {
                RequireWrite();

                if (!Block.IsFromExternalReference)
                {
                    throw new Exception(ErrorStatus.WrongObjectType);
                }

                Home.SetUnloaded(Block, value);
            }
        }

        /// <summary>Gets whether the block is of an external reference and how that stands.</summary>
        public XrefStatus XrefStatus => Home?.StatusOf(Block) ?? XrefStatus.NotAnXref;

        /// <summary>Gets the drawing of the external reference, to be read.</summary>
        /// <param name="incrementUnresolved">Ignored.</param>
        /// <returns>The drawing; null for a block of none, or one not loaded.</returns>
        public Database GetXrefDatabase(bool incrementUnresolved) => Home?.ReferenceOf(Block);

        /// <summary>Gets the id of the table of the block's drawing order, made where the block has none.</summary>
        /// <exception cref="Runtime.Exception">eNoDatabase for a block in no drawing.</exception>
        public ObjectId DrawOrderTableId
        {
            get
            {
                Database drawing = Home ?? throw new Exception(ErrorStatus.NoDatabase);
                DxfDrawOrderTable table = Block.DrawOrderTable;

                if (table == null)
                {
                    drawing.OnOwner(() =>
                    {
                        drawing.Changing(Block);
                        Refusals.Run(() => table = Block.CreateDrawOrderTable());
                    });
                }

                return drawing.IdOf(table);
            }
        }

        /// <summary>
        /// Gets the references that place the block, in the order they were made.
        /// </summary>
        /// <param name="directOnly">True for those that place this block; false also for those that place a block holding one.</param>
        /// <param name="forceValidity">Ignored: every reference of the drawing is read.</param>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetBlockReferenceIds(bool directOnly, bool forceValidity) =>
            Home == null
                ? new ObjectIdCollection()
                : Ids(Block.GetBlockReferences(directOnly).Where(reference => !reference.IsErased));

        /// <summary>Gets the erased references that placed the block.</summary>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetErasedBlockReferenceIds() =>
            Home == null ? new ObjectIdCollection() : Home.ErasedReferences(Block);

        /// <summary>Gets the anonymous copies of a dynamic block.</summary>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetAnonymousBlockIds() =>
            Home == null ? new ObjectIdCollection() : Ids(Block.GetAnonymousBlocks());

        /// <summary>Moves entities of the drawing into this block.</summary>
        /// <param name="entitiesToMove">The entities.</param>
        /// <exception cref="Runtime.Exception">
        /// eNotAnEntity, eIllegalEntityType for an attribute or a vertex, eWasErased, eInvalidInput for a reference that would
        /// make the block insert itself; nothing is moved then.
        /// </exception>
        public void AssumeOwnershipOf(ObjectIdCollection entitiesToMove)
        {
            ArgumentNullException.ThrowIfNull(entitiesToMove);
            Database drawing = Home ?? throw new Exception(ErrorStatus.NotInDatabase);
            RequireWrite();
            var moved = new List<DxfEntity>();
            var met = new HashSet<DxfEntity>();

            // Everything the library would refuse is refused here, before the open edit is told of any entity.
            foreach (ObjectId id in entitiesToMove)
            {
                if (!ReferenceEquals(id.Database, drawing))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                DxfEntity entity = drawing.Find(id.Number) as DxfEntity ?? throw new Exception(ErrorStatus.NotAnEntity);

                if (entity is DxfVertex || entity is DxfAttributeReference { Owner: DxfBlockReference })
                {
                    throw new Exception(ErrorStatus.IllegalEntityType);
                }

                if (entity.IsErased)
                {
                    throw new Exception(ErrorStatus.WasErased);
                }

                if (
                    !Block.IsLayout
                    && entity is DxfBlockReference reference
                    && Inserts(reference.BlockTableRecord, Block, new HashSet<DxfBlockTableRecord>())
                )
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                if (!ReferenceEquals(entity.Owner, Block) && met.Add(entity))
                {
                    moved.Add(entity);
                }
            }

            if (moved.Count > 0)
            {
                drawing.Move(Block, moved);
            }
        }

        // Whether a block is another, or holds a reference that leads to it.
        private static bool Inserts(
            DxfBlockTableRecord block,
            DxfBlockTableRecord target,
            HashSet<DxfBlockTableRecord> seen
        ) =>
            block != null
            && (
                ReferenceEquals(block, target)
                || (
                    seen.Add(block)
                    && block
                        .OfType<DxfBlockReference>()
                        .Any(r => !r.IsErased && Inserts(r.BlockTableRecord, target, seen))
                )
            );

        private ObjectIdCollection Ids(IEnumerable<DxfDBObject> found)
        {
            var ids = new ObjectIdCollection();

            foreach (DxfDBObject one in found)
            {
                ids.Add(Home.IdOf(one));
            }

            return ids;
        }
    }
}
