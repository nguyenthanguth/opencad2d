using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>Writing objects out to a drawing of their own, and bringing a drawing in.</content>
    public partial class Database
    {
        // A drawing made of another's objects, in the background.
        private Database(DxfDatabase made)
            : base(true)
        {
            TransactionManager = new ApplicationServices.TransactionManager(this);
            _own = made;
            _read = true;
            Constructed();
        }

        /// <summary>Gets a copy of the whole drawing in the background, its groups left out, as AutoCAD 2021's WBLOCK *.</summary>
        /// <returns>The new drawing.</returns>
        public Database Wblock()
        {
            DxfDatabase made = null;
            OnOwner(() =>
                Refusals.Run(() =>
                {
                    made = CadDrawingFile.StateOf(Drawing);

                    foreach (
                        DxfGroup group in made.GroupDictionary?.Select(e => e.Value).OfType<DxfGroup>().ToList()
                            ?? new List<DxfGroup>()
                    )
                    {
                        group.Erase();
                    }

                    // AutoCAD 2021 leaves out the dictionaries that are not its own.
                    DxfDBDictionary named = made.NamedObjectsDictionary;

                    foreach (
                        DxfDBDictionaryEntry entry in named
                            ?.Where(e => !e.Key.StartsWith("Ac", StringComparison.OrdinalIgnoreCase))
                            .ToList()
                            ?? new List<DxfDBDictionaryEntry>()
                    )
                    {
                        named.Remove(entry.Key);
                    }
                })
            );

            if (made == null)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            TellWblockNotice(this);
            return new Database(made);
        }

        /// <summary>
        /// Gets a new drawing with a block's entities in model space, where they stand, and the block's origin as its
        /// insertion base point. Model space gives the whole drawing.
        /// </summary>
        /// <param name="blockId">The block.</param>
        /// <returns>The new drawing.</returns>
        public Database Wblock(ObjectId blockId)
        {
            if (blockId.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (!ReferenceEquals(blockId.Database, this))
            {
                throw new Exception(ErrorStatus.OwnerNotSet);
            }

            if (!(Find(blockId.Number) is DxfBlockTableRecord block))
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            if (!block.IsLayout)
            {
                return Written(block.ToList(), block.Origin, false);
            }

            // As AutoCAD 2021, a layout's block other than model space gives its entities on paper, model space empty.
            return ReferenceEquals(block, Drawing.ModelSpace)
                ? Wblock()
                : Written(block.ToList(), Drawing.Insbase, true);
        }

        /// <summary>
        /// Gets a new drawing with copies of entities in model space, where they stand, and a point as its insertion base
        /// point.
        /// </summary>
        /// <param name="outObjIds">The entities.</param>
        /// <param name="basePoint">The insertion base point of the new drawing.</param>
        /// <returns>The new drawing.</returns>
        public Database Wblock(ObjectIdCollection outObjIds, Point3d basePoint)
        {
            ArgumentNullException.ThrowIfNull(outObjIds);
            var entities = new List<DxfEntity>(outObjIds.Count);

            foreach (ObjectId one in outObjIds)
            {
                entities.Add(Named<DxfEntity>(one));
            }

            return Written(entities, new GeoPoint3(basePoint.X, basePoint.Y, basePoint.Z), false);
        }

        /// <summary>
        /// Copies entities into the model space of another drawing, where they stand, with what they draw by, and sets that
        /// drawing's insertion base point.
        /// </summary>
        /// <param name="outputDataBase">The drawing copied into.</param>
        /// <param name="outObjIds">The entities.</param>
        /// <param name="basePoint">The insertion base point.</param>
        /// <param name="cloning">What is done with a name the other drawing has, as <see cref="WblockCloneObjects"/>.</param>
        public void Wblock(
            Database outputDataBase,
            ObjectIdCollection outObjIds,
            Point3d basePoint,
            DuplicateRecordCloning cloning
        )
        {
            ArgumentNullException.ThrowIfNull(outputDataBase);
            ObjectId space = outputDataBase.IdOf(outputDataBase.Drawing.ModelSpace);
            var insbase = new GeoPoint3(basePoint.X, basePoint.Y, basePoint.Z);

            // One undo step for the copies and the base point.
            outputDataBase.Bulk(() =>
            {
                WblockCloneObjects(outObjIds, space, new IdMapping(), cloning, false);
                outputDataBase.Setting(() => outputDataBase.Drawing.Insbase = insbase);
            });
        }

        private Database Written(List<DxfEntity> entities, GeoPoint3 basePoint, bool onPaper)
        {
            DxfDatabase made = null;
            OnOwner(() =>
                Refusals.Run(() =>
                {
                    // From the template WBLOCK starts from: it has the records a copy expects.
                    made = CadTemplate.CreateMetric();
                    made.Insunits = Drawing.Insunits;
                    CadCommands.CopyAsWblock(made, Drawing, entities, onPaper ? made.PaperSpace : made.ModelSpace);
                    made.Insbase = basePoint;
                })
            );
            TellWblockNotice(this);
            return new Database(made);
        }

        /// <summary>
        /// Makes a block of another drawing's model space, moved by its insertion base point; a block of the name is defined
        /// again. A name this drawing has keeps its own record. No unit is converted, as in AutoCAD 2021.
        /// </summary>
        /// <param name="blockName">The name of the block.</param>
        /// <param name="dataBase">The drawing, another than this one.</param>
        /// <param name="preserveSourceDatabase">Ignored: the other drawing is left as it was.</param>
        /// <returns>The block.</returns>
        public ObjectId Insert(string blockName, Database dataBase, bool preserveSourceDatabase)
        {
            DxfDatabase source = Inserted(dataBase);
            RequireBlockName(blockName);

            if (Places(source.ModelSpace, blockName, new HashSet<DxfBlockTableRecord>()))
            {
                throw new Exception(ErrorStatus.SelfReference);
            }

            DxfBlockTableRecord made = null;
            Inserting(dataBase, mapped => Bulk(() =>
                {
                    GeoPoint3 insbase = source.Insbase;
                    var move = GeoTransform3.Translation(GeoPoint3.Origin - insbase);

                    if (Drawing.BlockTable.Has(blockName))
                    {
                        made = Drawing.BlockTable[blockName];

                        if (made.IsLayout)
                        {
                            throw new Exception(ErrorStatus.SelfReference);
                        }

                        CadCommands.Redefine(made, source, null);
                    }
                    else
                    {
                        made = Drawing.Insert(blockName, source, true);
                    }

                    if (insbase.X != 0.0 || insbase.Y != 0.0 || insbase.Z != 0.0)
                    {
                        foreach (DxfEntity entity in made.ToList())
                        {
                            entity.TransformBy(move);
                        }
                    }

                    made.Origin = GeoPoint3.Origin;
                    made.Units = DxfUnits.Undefined;
                    mapped();
                }));
            return IdOf(made);
        }

        /// <summary>Makes a block of a block of another drawing; a destination the drawing has is eSelfReference, as in AutoCAD 2021.</summary>
        /// <param name="sourceBlockName">The block of the other drawing.</param>
        /// <param name="destinationBlockName">The name of the new block.</param>
        /// <param name="dataBase">The drawing, another than this one.</param>
        /// <param name="preserveSourceDatabase">Ignored: the other drawing is left as it was.</param>
        /// <returns>The block.</returns>
        public ObjectId Insert(
            string sourceBlockName,
            string destinationBlockName,
            Database dataBase,
            bool preserveSourceDatabase
        )
        {
            DxfDatabase source = Inserted(dataBase);
            RequireBlockName(destinationBlockName);

            if (string.IsNullOrEmpty(sourceBlockName) || !source.BlockTable.Has(sourceBlockName))
            {
                throw new Exception(ErrorStatus.KeyNotFound);
            }

            DxfBlockTableRecord from = source.BlockTable[sourceBlockName];
            DxfBlockTableRecord made = null;
            Inserting(dataBase, mapped => Bulk(() =>
                {
                    if (Drawing.BlockTable.Has(destinationBlockName))
                    {
                        throw new Exception(ErrorStatus.SelfReference);
                    }

                    made = new DxfBlockTableRecord { Name = destinationBlockName };
                    Drawing.BlockTable.Add(made);

                    if (from.Any())
                    {
                        source.WblockCloneObjects(from.ToList(), made);
                    }

                    mapped();
                }));
            return IdOf(made);
        }

        /// <summary>
        /// Appends another drawing's model space to this one's, moved by a transformation; its insertion base point is not
        /// taken off, as in AutoCAD 2021.
        /// </summary>
        /// <param name="transform">The transformation.</param>
        /// <param name="dataBase">The drawing, another than this one.</param>
        /// <param name="preserveSourceDatabase">Ignored: the other drawing is left as it was.</param>
        public void Insert(Matrix3d transform, Database dataBase, bool preserveSourceDatabase)
        {
            if (ReferenceEquals(dataBase, this))
            {
                throw new Exception(ErrorStatus.HadMultipleReaders);
            }

            DxfDatabase source = Inserted(dataBase);
            GeoTransform3 move = Wrapping.To(transform);
            Inserting(dataBase, mapped => Bulk(() =>
                {
                    DxfBlockTableRecord space = Drawing.ModelSpace;
                    var before = new HashSet<DxfEntity>(space);
                    Drawing.Insert(move, source, true);

                    foreach (DxfEntity entity in space.Where(e => !before.Contains(e)).ToList())
                    {
                        Noted(space, entity);
                    }

                    mapped();
                }));
        }

        private DxfDatabase Inserted(Database dataBase)
        {
            // AutoCAD 2021 throws the runtime's own for a drawing that is not given.
            if (dataBase == null)
            {
                throw new NullReferenceException();
            }

            RefuseIfOver();

            if (ReferenceEquals(dataBase, this))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return dataBase.Drawing;
        }

        private static void RequireBlockName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny("<>/\\\":;?,=`|".ToCharArray()) >= 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        // Whether a block places, at any depth, a block of the name.
        private static bool Places(DxfBlockTableRecord block, string name, HashSet<DxfBlockTableRecord> seen) =>
            block
                .OfType<DxfBlockReference>()
                .Any(r =>
                    r.BlockTableRecord is DxfBlockTableRecord placed
                    && (
                        string.Equals(placed.Name, name, StringComparison.OrdinalIgnoreCase)
                        || (seen.Add(placed) && Places(placed, name, seen))
                    )
                );
    }
}
