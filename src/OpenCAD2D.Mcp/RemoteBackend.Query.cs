using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    internal sealed partial class RemoteBackend : IQueryBackend
    {
        internal static object KeyOf(CadRemoteDocument document) => (document.Application, document.Id);

        public object DrawingKey => KeyOf(Document);

        public EntityRef Find(string handle) => FindAll(new[] { handle }).FirstOrDefault();

        public IReadOnlyList<EntityRef> FindAll(IReadOnlyList<string> handles)
        {
            // An app that reads objects by handle with their blocks left out gives a viewport too, with no copy of the database.
            if (Shallow)
            {
                Dictionary<string, DxfEntity> read = ReadShallow(handles);
                var shown = new List<EntityRef>();

                foreach (string handle in handles)
                {
                    if (read.TryGetValue(Document.HandleOfTicket(handle), out DxfEntity entity))
                    {
                        shown.Add(new EntityRef(Document.HandleOf(entity) ?? entity.Handle ?? handle, entity));
                    }
                }

                return shown;
            }

            List<DxfEntity> entities = OldApp(() => handles.Select(h => Document.GetObject(h)).ToList());
            CadDocument copy = null;

            for (int i = 0; i < entities.Count; i++)
            {
                // The app does not hand out a viewport: one is read from a copy of the whole database, made once for all the handles.
                // A multileader or a table comes with the name of its style, and needs no copy.
                if (entities[i] == null)
                {
                    copy = copy ?? OldApp(() => CadDocument.From(Document.GetDatabase(), Name));
                    entities[i] =
                        copy.FindEntity(handles[i]) is DxfViewport viewport && !viewport.IsErased ? viewport : null;
                }
            }

            return handles
                .Select(
                    (h, i) =>
                        entities[i] == null
                            ? null
                            : new EntityRef(Document.HandleOf(entities[i]) ?? entities[i].Handle ?? h, entities[i])
                )
                .Where(e => e != null)
                .ToList();
        }

        public CadRemoteFindResult Find(CadRemoteFindRequest request)
        {
            // An app that finds in the app answers the page alone; an older one is read whole and queried here, by the same rules.
            return Document.AppAnnounces("find") ? Document.Find(request) : OldApp(() => FindHere(request));
        }

        /// <summary>Runs a request on the entities of a layout read from an app that does not find in the app: the earlier paths, the rules of <see cref="CadEntityQuery"/>.</summary>
        private CadRemoteFindResult FindHere(CadRemoteFindRequest request)
        {
            CadEntityQuery.Check(request);
            DxfEntity like = null;
            string layout = request.Layout;

            if (request.Like != null)
            {
                like = FindAll(new[] { request.Like }).FirstOrDefault()?.Entity
                    ?? throw new ArgumentException("The drawing " + Name + " has no object " + request.Like + ".");
                layout = string.IsNullOrEmpty(layout) ? SpaceHolding(request.Like) : layout;
            }

            IReadOnlyList<EntityRef> entities = EntitiesOf(layout);
            return CadEntityQuery.Run(
                request,
                Layout(layout),
                entities.Select(e => new CadQueryItem(e.Handle, e.Entity)).ToList(),
                () => LayerColors(),
                () => Table(Bounds(layout)),
                handles => Table(BoundsOf(handles)),
                like
            );
        }

        /// <summary>The colour index of each layer by name; where two layers have one name the last wins, as the file's reading has it.</summary>
        private Dictionary<string, int> LayerColors()
        {
            var colors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (LayerRow layer in Layers())
            {
                colors[layer.Name] = layer.Color;
            }

            return colors;
        }

        private static CadBoundsTable Table(BoxRows rows) => new CadBoundsTable(rows.Handles, rows.Boxes);

        /// <summary>The layout whose entities hold a handle: model space unless a layout does.</summary>
        private string SpaceHolding(string handle)
        {
            foreach (
                string space in Layouts
                    .Where(l => !string.Equals(l, "Model", StringComparison.OrdinalIgnoreCase))
                    .Prepend("Model")
            )
            {
                if (EntitiesOf(space).Any(e => string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase)))
                {
                    return space;
                }
            }

            return "Model";
        }

        public PaletteView Properties(IReadOnlyList<string> handles)
        {
            CadRemoteProperties info = Document.GetProperties(handles);
            return new PaletteView
            {
                Label = info.Label,
                Groups = info
                    .Groups.Select(g => new PaletteGroup
                    {
                        Title = g.Title,
                        Rows = g
                            .Rows.Select(r => new PaletteRow
                            {
                                Label = r.Label,
                                Value = r.Value,
                                ReadOnly = r.IsReadOnly,
                            })
                            .ToList(),
                    })
                    .ToList(),
            };
        }

        public IReadOnlyList<string> HandlesIn(
            string layout,
            CadAreaSelection how,
            IReadOnlyList<GeoPoint2> points,
            double tolerance
        )
        {
            string word;

            switch (how)
            {
                case CadAreaSelection.Window:
                    word = "window";
                    break;
                case CadAreaSelection.Crossing:
                    word = "crossing";
                    break;
                case CadAreaSelection.Fence:
                    word = "fence";
                    break;
                case CadAreaSelection.WindowPolygon:
                    word = "wpolygon";
                    break;
                case CadAreaSelection.CrossingPolygon:
                    word = "cpolygon";
                    break;
                default:
                    word = "point";
                    break;
            }

            return Document.GetHandlesIn(Layout(layout), word, points, tolerance);
        }

        public IReadOnlyList<string> SelectedHandles() =>
            Document
                .GetSelectedObjects()
                .Select(Document.HandleOf)
                .Where(h => h != null)
                .OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
                .ThenBy(h => h, StringComparer.Ordinal)
                .ToList();

        public IReadOnlyList<string> ListLines(IReadOnlyList<string> handles) => Document.ListObjects(handles);

        public IReadOnlyList<LayoutInfo> LayoutInfos() => TableReads.Layouts(Document.GetLayouts());

        public IReadOnlyList<LinetypeInfo> LinetypeInfos() => TableReads.Linetypes(Document.GetLinetypes());

        public IReadOnlyList<BlockInfo> BlockInfos() => TableReads.Blocks(Document.GetBlocks());

        public IReadOnlyList<MLeaderStyleInfo> MLeaderStyles() =>
            AnnotationStyleReads.MLeaderStyles(Document.GetMultileaderStyles());

        public IReadOnlyList<TableStyleInfo> TableStyles() =>
            AnnotationStyleReads.TableStyles(Document.GetTableStyles());

        public object TakeSnapshot() => Document.TakeSnapshot();

        public void ResetTo(object snapshot) => Document.Reset((CadRemoteSnapshot)snapshot);
    }
}
