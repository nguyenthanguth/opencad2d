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
        // The document a drawing opened in the background borrows to measure words with the fonts and to work fields out.
        private CadDocument _scratch;

        internal CadDocument Scratch =>
            _document
            ?? (
                ReferenceEquals(_scratch?.Database, Drawing)
                    ? _scratch
                    // With the file's path where it was read from one: relative references are found from its folder.
                    : _scratch = CadDocument.From(Drawing, _filename, _filename.Length > 0)
            );

        // The library adds the first cell itself, so the open edit is told of what the block holds more than before.
        internal void ExplodeFirstCell(DxfBlockTableRecord owner, DxfMInsertBlock array) =>
            OnOwner(() =>
            {
                var before = new HashSet<DxfEntity>(owner);
                CadDocument.CadOpenEdit edit = Edit;
                edit?.Start();
                Refusals.Run(array.ExplodeToOwnerSpace);

                foreach (DxfEntity made in owner.Where(e => !before.Contains(e)).ToList())
                {
                    edit?.Added(owner, made);
                }
            });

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
                KeyValuePair<ulong, Met> entry in _entries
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
            // Made anew for a drawing in the background: what was in it when the last one was made may have changed.
            CadDocument document = _document ?? CadDocument.From(Drawing);
            Dictionary<string, DxfEntity> others = null;
            FieldEvaluationResult texts = UpdateFields(
                document,
                CadFields
                    .TextsWithFields(document)
                    .Select(handle => CadFields.TextOf(document, handle, ref others))
                    .Where(entity => entity != null)
                    .ToList(),
                (int)context
            );
            return UpdateTableFields(document, texts, (int)context);
        }

        // The formulas and fields in the cells of tables, after those of texts, which a formula may read the drawing of.
        private FieldEvaluationResult UpdateTableFields(CadDocument document, FieldEvaluationResult texts, int reason)
        {
            int found = texts.Found;
            int updated = texts.Evaluated;
            OnOwner(() =>
            {
                foreach (string handle in CadFields.TablesWithFields(document))
                {
                    if (document.FindEntity(handle) is DxfTable table)
                    {
                        int cells = CadFields.FieldCellCount(table);
                        Changing(table);

                        if (
                            CadTableEditor.UpdateFields(document, table, reason, document.FieldVariable, tool: true) > 0
                        )
                        {
                            CadTableEditor.Redraw(table, document);
                        }

                        found += cells;
                        updated += cells;
                    }
                }
            });
            return new FieldEvaluationResult(found, updated);
        }

        // What fields are worked out against: a system variable as the command line's session holds it.
        internal static CadFieldContext FieldContext(CadDocument document, int reason) =>
            new CadFieldContext(document, reason) { Variable = document.FieldVariable };

        internal FieldEvaluationResult UpdateFields(CadDocument document, IReadOnlyList<DxfEntity> holders, int reason)
        {
            int found = 0;
            int updated = 0;
            OnOwner(() =>
            {
                foreach (DxfEntity holder in holders)
                {
                    Changing(holder);
                    CadFieldContext context = FieldContext(document, reason);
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
