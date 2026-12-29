using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>What blocks and text styles ask of a drawing.</content>
    public partial class Database
    {
        // What reads the size of words, with the fonts the drawing's window draws them with.
        internal T Measured<T>(Func<T> read)
        {
            if (_document == null)
            {
                return read();
            }

            using (new Lisp.LispActiveX.MeasuringScope(_document))
            {
                return read();
            }
        }

        // A justified text placed about its second point, as AutoCAD places it where the text is made.
        internal void Place(DxfDBText text)
        {
            if (_document != null)
            {
                CadCommands.RealignMade(_document, text);
            }
        }

        // What an edit of an entity is noted on: the block reference of an attribute, else the entity.
        private static DxfEntity Holder(DxfEntity entity) =>
            entity is DxfAttributeReference { Owner: DxfBlockReference reference } ? reference : entity;

        internal bool Holds(DxfBlockTableRecord block) =>
            Drawing.BlockTable.Has(block.Name) && ReferenceEquals(Drawing.BlockTable[block.Name], block);

        internal ObjectId TextStyleId(string name) =>
            Drawing.TextStyleTable.Has(name) ? IdOf(Drawing.TextStyleTable[name]) : ObjectId.Null;

        internal bool HasOtherStyle(string name, DxfTextStyleTableRecord style) =>
            Drawing.TextStyleTable.Has(name) && !ReferenceEquals(Drawing.TextStyleTable[name], style);

        // The erased references of a block: of those met in the drawing since it was read, which are all that can be erased
        // and still be there.
        internal ObjectIdCollection ErasedReferences(DxfBlockTableRecord block)
        {
            var ids = new ObjectIdCollection();

            foreach (
                KeyValuePair<ulong, Entry> entry in _entries
                    .Where(e =>
                        !e.Value.Gone
                        && e.Value.Object is DxfBlockReference { IsErased: true } reference
                        && ReferenceEquals(reference.BlockTableRecord, block)
                    )
                    .OrderBy(e => e.Key)
            )
            {
                ids.Add(new ObjectId(this, entry.Key));
            }

            return ids;
        }

        /// <summary>Works out the fields of the drawing, as UPDATEFIELD does.</summary>
        /// <returns>How many were found and worked out.</returns>
        public FieldEvaluationResult EvaluateFields() => EvaluateFields(FieldEvaluationContext.Demand);

        /// <summary>Works out the fields of the drawing for a reason.</summary>
        /// <param name="context">The reason.</param>
        /// <returns>How many were found and worked out.</returns>
        public FieldEvaluationResult EvaluateFields(FieldEvaluationContext context)
        {
            if (_document == null)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "The fields of a drawing opened in the background are not worked out yet."
                );
            }

            Dictionary<string, DxfEntity> others = null;
            return UpdateFields(
                CadFields
                    .TextsWithFields(_document)
                    .Select(handle => CadFields.TextOf(_document, handle, ref others))
                    .Where(entity => entity != null)
                    .ToList(),
                (int)context
            );
        }

        // What fields are worked out against: a system variable as the command line's session holds it.
        internal static CadFieldContext FieldContext(CadDocument document, int reason) =>
            new CadFieldContext(document, reason) { Variable = document.FieldVariable };

        internal FieldEvaluationResult UpdateFields(IReadOnlyList<DxfEntity> holders, int reason)
        {
            int found = 0;
            int updated = 0;
            OnOwner(() =>
            {
                foreach (DxfEntity holder in holders)
                {
                    Changing(holder);
                    CadFieldContext context = FieldContext(_document, reason);
                    context.Entity = holder;
                    CadFields.Update(holder, context, out int its, out int worked);
                    found += its;
                    updated += worked;
                }
            });
            return new FieldEvaluationResult(found, updated);
        }

        // Entities moved to another block, told to the open edit as taken from one place and added to the other.
        internal void Move(DxfBlockTableRecord to, IReadOnlyList<DxfEntity> entities) =>
            OnOwner(() =>
            {
                CadDocument.CadOpenEdit edit = Edit;

                foreach (DxfEntity entity in entities)
                {
                    edit?.Erasing(entity);
                }

                Refusals.Run(() => to.AssumeOwnershipOf(entities));

                foreach (DxfEntity entity in entities)
                {
                    edit?.Added(to, entity);
                }
            });
    }
}
