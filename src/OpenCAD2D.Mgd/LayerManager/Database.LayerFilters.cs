using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.LayerManager;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    public sealed partial class Database
    {
        /// <summary>
        /// Gets or sets the layer filters, as AutoCAD's <c>LayerFilters</c>: a copy of the tree as the drawing has it, All at
        /// its root with the filters the drawing keeps and those AutoCAD makes nested in it. Setting a tree writes the filters
        /// nested in its root in place of the drawing's, one step U takes back; those AutoCAD makes are not written.
        /// </summary>
        public LayerFilterTree LayerFilters
        {
            get => ReadLayerFilters();
            set => WriteLayerFilters(value);
        }

        private LayerFilterTree ReadLayerFilters()
        {
            DxfDatabase drawing = Drawing;
            LayerFilter root = Made("All", string.Empty, null, 3);
            root.IsTop = true;
            LayerFilter current = null;

            foreach (CadLayerFilter kept in CadLayerFilters.ReadKept(drawing))
            {
                root.NestedFilters.Put(FilterOf(kept, ref current));
            }

            // Those AutoCAD makes, with the words and the images AutoCAD 2021 gives them.
            root.NestedFilters.Put(Made("All Used Layers", "USED == \"TRUE\"", null, 29));
            root.NestedFilters.Put(Made("Unreconciled New Layers", "UNRECONCILED == \"TRUE\"", null, 46));
            root.NestedFilters.Put(Made("Viewport Overrides", "VPOVERRIDES == \"TRUE\"", null, 44));

            string[] references = drawing
                .BlockTable.Where(b => b.IsFromExternalReference)
                .Select(b => b.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToArray();

            if (references.Length > 0)
            {
                LayerFilter all = Made("Xref", string.Empty, n => n.Contains('|'), 16);

                foreach (string reference in references)
                {
                    string prefix = reference + "|";
                    all.NestedFilters.Put(
                        Made(reference, string.Empty, n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), 16)
                    );
                }

                root.NestedFilters.Put(all);
                root.NestedFilters.Put(Made("All non-Xref Layers", string.Empty, n => !n.Contains('|'), 29));
                root.NestedFilters.Put(Made("Xref Overrides", "XREFOVERRIDES == \"TRUE\"", null, 49));
            }

            return new LayerFilterTree(root, current);
        }

        // A filter AutoCAD makes.
        private LayerFilter Made(string name, string expression, Func<string, bool> holds, int image)
        {
            var filter = new LayerFilter
            {
                Home = this,
                Holds = holds,
                Image = image,
            };
            filter.Named(name);
            filter.Keep(expression);
            filter.IsFixed = true;
            return filter;
        }

        private LayerFilter FilterOf(CadLayerFilter kept, ref LayerFilter current)
        {
            LayerFilter filter = kept.Kind == CadLayerFilterKind.Group ? new LayerGroup() : new LayerFilter();
            filter.Home = this;
            filter.Named(kept.Name);
            filter.Keep(kept.Expression);

            if (filter is LayerGroup group)
            {
                foreach (string handle in kept.Handles)
                {
                    ObjectId id = IdOfHandle(handle);

                    if (!id.IsNull)
                    {
                        group.LayerIds.Add(id);
                    }
                }
            }

            if (kept.IsCurrent)
            {
                current ??= filter;
            }

            foreach (CadLayerFilter nested in kept.Children)
            {
                filter.NestedFilters.Put(FilterOf(nested, ref current));
            }

            return filter;
        }

        private void WriteLayerFilters(LayerFilterTree tree)
        {
            LayerFilter root = tree.Root ?? throw new NullReferenceException();
            List<CadLayerFilter> records = RecordsOf(root, null, tree.Current);

            if (records.Count > 0 && string.CompareOrdinal(Drawing.Version, "AC1015") < 0)
            {
                throw new Exception(ErrorStatus.NotApplicable, "A drawing older than AutoCAD 2000 keeps no filters.");
            }

            Write(new CadEditRecord(CadEditRecordKind.TableChanged, null) { DrawsNothing = true }, () =>
            {
                IReadOnlyList<string> marked = _document?.MarkedLayerFilter();
                Refusals.Run(() => CadLayerFilters.WriteKept(Drawing, records));
                _document?.FollowMarkedLayerFilter(marked);
            });
        }

        // The filters nested in one as the drawing keeps them: those AutoCAD makes are left out.
        private List<CadLayerFilter> RecordsOf(LayerFilter owner, CadLayerFilter parent, LayerFilter current)
        {
            var records = new List<CadLayerFilter>();

            foreach (LayerFilter filter in owner.NestedFilters)
            {
                if (filter.IsFixed)
                {
                    continue;
                }

                var group = filter as LayerGroup;
                var record = new CadLayerFilter(
                    filter.Name,
                    group == null ? CadLayerFilterKind.Property : CadLayerFilterKind.Group,
                    parent
                )
                {
                    Expression = filter.FilterExpression,
                    IsCurrent = ReferenceEquals(filter, current),
                };

                // An id of no object of this drawing names nothing a drawing could keep.
                foreach (ObjectId id in group?.LayerIds.Cast<ObjectId>() ?? Enumerable.Empty<ObjectId>())
                {
                    if (!id.IsNull && ReferenceEquals(id.Database, this) && Find(id.Number) is DxfDBObject found)
                    {
                        record.Handles.Add(found.Handle);
                    }
                }

                record.ChildrenMutable.AddRange(RecordsOf(filter, record, current));
                records.Add(record);
            }

            return records;
        }
    }
}
