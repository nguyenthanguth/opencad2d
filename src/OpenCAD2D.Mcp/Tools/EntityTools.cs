using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    internal sealed partial class DrawingTools
    {
        /// <summary>The group keys <c>count_entities</c> and <c>aggregate</c> take.</summary>
        private static readonly string[] GroupKeys = CadEntityQuery.GroupKeys;

        private static IQueryBackend Q(IDrawingBackend drawing) => (IQueryBackend)drawing;

        /// <summary>The colour index of each layer by name, for the entities that are by layer.</summary>
        private static Dictionary<string, int> LayerColors(IDrawingBackend drawing)
        {
            var colors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (LayerRow layer in drawing.Layers())
            {
                colors[layer.Name] = layer.Color;
            }

            return colors;
        }

        private static string Handle(string handle)
        {
            string trimmed = handle?.Trim();
            return string.IsNullOrEmpty(trimmed) ? throw new ArgumentException("Give a handle.") : trimmed;
        }

        private static EntityRef Found(IDrawingBackend drawing, string handle)
        {
            string wanted = Handle(handle);
            return Q(drawing).Find(wanted)
                ?? throw new ArgumentException(
                    "The drawing " + drawing.Name + " has no object " + wanted + ": query_entities lists the handles."
                );
        }

        /// <summary>A request for the page of a layout the filters let through, from the page numbers a tool takes.</summary>
        private static CadRemoteFindRequest Request(
            string space,
            string[] kinds,
            string[] layers,
            int[] colors,
            string[] linetypes,
            double[] box,
            int page,
            int pageSize
        )
        {
            CheckPage(page, pageSize);
            var request = new CadRemoteFindRequest
            {
                Layout = space,
                Kinds = kinds,
                Layers = layers,
                Colors = colors,
                Linetypes = linetypes,
                Box = box,
                Skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue),
                Take = pageSize,
            };
            CadEntityQuery.Check(request);
            return request;
        }

        /// <summary>Fills the numbers of the page into an answer, for a page the app or the file cut itself.</summary>
        private static void Paged(PagedResult result, int total, int page, int pageSize)
        {
            result.Total = total;
            result.Page = page;
            result.PageSize = pageSize;
            result.Pages = (total + pageSize - 1) / pageSize;
        }

        /// <summary>How many entities a layout has.</summary>
        internal static int CountOf(IDrawingBackend drawing, string space) =>
            Q(drawing).Find(new CadRemoteFindRequest { Layout = space }).Total;

        /// <summary>The boxes of some handles by handle, each <c>[minX, minY, maxX, maxY]</c>.</summary>
        private static Dictionary<string, double[]> DrawnBoxes(IDrawingBackend drawing, IEnumerable<string> handles)
        {
            var byHandle = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            List<string> list = handles.ToList();

            if (list.Count > 0)
            {
                BoxRows boxes = drawing.BoundsOf(list);

                for (int i = 0; i < boxes.Handles.Length; i++)
                {
                    byHandle[boxes.Handles[i]] = Corners(boxes.Boxes, i);
                }
            }

            return byHandle;
        }

        private static string CheckGroup(string groupBy, bool allowNone)
        {
            string key = string.IsNullOrWhiteSpace(groupBy)
                ? (allowNone ? "none" : "kind")
                : groupBy.Trim().ToLowerInvariant();

            if (!GroupKeys.Contains(key) && !(allowNone && key == "none"))
            {
                throw new ArgumentException(
                    "group_by is " + string.Join(", ", GroupKeys) + (allowNone ? " or none" : string.Empty) + "."
                );
            }

            return key;
        }

        [McpServerTool(Name = "get_entity", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "One entity in full: its layer, colour, linetype, lineweight (lineWeight, in hundredths of a millimetre only: 50 is 0.5 mm; -1 BYLAYER, -2 BYBLOCK, -3 default), the box it takes as drawn, the values of its kind (the text and height of a TEXT, the vertices and bulges of a polyline, the measurement and text of a dimension, the block and attributes of an INSERT, the pattern of a hatch, the width and columns of an MTEXT) and what the Properties palette shows for it, row by row. Take a handle from query_entities, select or get_texts."
        )]
        public EntityDetail GetEntity([Description("The handle, such as 2F.")] string handle) =>
            _session.Run("get_entity", false, drawing =>
            {
                EntityRef item = Found(drawing, handle);
                DxfEntity entity = item.Entity;
                var detail = new EntityDetail
                {
                    Handle = item.Handle,
                    Kind = entity.DxfName,
                    Layer = entity.Layer,
                    Color = EntityDescriber.ColorAsSet(entity),
                    Linetype = entity.Linetype ?? "ByLayer",
                    LineWeight = (int)entity.LineWeight,
                    LinetypeScale = EntityDescriber.R(entity.LinetypeScale),
                    Details = EntityDetails.Of(entity),
                };
                BoxRows box = drawing.BoundsOf(new List<string> { item.Handle });
                detail.Box = box.Handles.Length > 0 ? Corners(box.Boxes, 0) : null;
                detail.Properties = Q(drawing).Properties(new List<string> { item.Handle });
                return detail;
            });

        [McpServerTool(
            Name = "count_entities",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Counts the entities of a layout, in groups: by kind (LINE, TEXT ...), by layer, by block (the block references, by block name) or by colour (the colour each is drawn in: an index, BYBLOCK, or red,green,blue). The filters keep only what they name; every one left out lets everything through. Groups come in order of key; paged."
        )]
        public CountResult CountEntities(
            [Description("What to group by: kind, layer, block or color. Kind where left out.")] string group_by = null,
            [Description("DXF kinds to keep, as [\"LINE\", \"TEXT\"], either case.")] string[] kinds = null,
            [Description("Layer names to keep, either case.")] string[] layers = null,
            [Description("Colour indexes to keep (the colour each entity is drawn in; 256 is not a drawn colour).")]
                int[] colors = null,
            [Description("Linetype names to keep, such as DASHED or ByLayer.")] string[] linetypes = null,
            [Description("Keep what is drawn inside or across this box, [minX, minY, maxX, maxY] in millimetres.")]
                double[] box = null,
            [Description("The layout; model space where left out.")] string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("count_entities", false, drawing =>
            {
                string by = CheckGroup(group_by, false);
                CadRemoteFindRequest request = Request(
                    Layout(drawing, layout),
                    kinds,
                    layers,
                    colors,
                    linetypes,
                    box,
                    page,
                    page_size
                );
                request.GroupBy = by;
                request.Skip = 0;
                request.Take = 0;
                IReadOnlyList<CadRemoteFindGroup> groups = Q(drawing).Find(request).Groups;
                var result = new CountResult { GroupBy = by, Entities = groups.Sum(g => g.Count) };
                result.Groups = Page(groups, page, page_size, result)
                    .Select(g => new CountRow { Key = g.Key, Count = g.Count })
                    .ToList();
                return result;
            });

        [McpServerTool(Name = "aggregate", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Adds up the length or the area of the entities of a layout: the sum, smallest, largest and average of each group, and how many entities had no such measure (a text has no length, an open polyline no area). Length is in millimetres (a line, an arc's length, a circle's circumference, a polyline with its bulges, an ellipse, a spline); area is in square millimetres (a circle, a closed polyline, a closed ellipse, a hatch). Group by kind, layer, block or colour, or leave group_by out for one total. The same filters as count_entities."
        )]
        public AggregateResult Aggregate(
            [Description("length or area.")] string measure,
            [Description("kind, layer, block, color or none (one total). None where left out.")] string group_by = null,
            [Description("DXF kinds to keep, as [\"LINE\", \"LWPOLYLINE\"], either case.")] string[] kinds = null,
            [Description("Layer names to keep, either case.")] string[] layers = null,
            [Description("Colour indexes to keep (the colour each entity is drawn in).")] int[] colors = null,
            [Description("Linetype names to keep.")] string[] linetypes = null,
            [Description("Keep what is drawn inside or across this box, [minX, minY, maxX, maxY] in millimetres.")]
                double[] box = null,
            [Description("The layout; model space where left out.")] string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("aggregate", false, drawing =>
            {
                string what = measure?.Trim().ToLowerInvariant();

                if (what != "length" && what != "area")
                {
                    throw new ArgumentException("measure is length or area.");
                }

                string by = CheckGroup(group_by, true);
                CadRemoteFindRequest request = Request(
                    Layout(drawing, layout),
                    kinds,
                    layers,
                    colors,
                    linetypes,
                    box,
                    page,
                    page_size
                );
                request.GroupBy = by == "none" ? null : by;
                request.Measure = what;
                request.Skip = 0;
                request.Take = 0;
                IReadOnlyList<CadRemoteFindGroup> groups = Q(drawing).Find(request).Groups;
                var result = new AggregateResult
                {
                    Measure = what,
                    GroupBy = by,
                    Entities = groups.Sum(g => g.Count + g.Skipped),
                };
                result.Groups = Page(groups, page, page_size, result)
                    .Select(g => new AggregateRow
                    {
                        Key = g.Key,
                        Count = g.Count,
                        Skipped = g.Skipped,
                        Sum = EntityDescriber.R(g.Sum),
                        Min = g.Count == 0 ? 0.0 : EntityDescriber.R(g.Min),
                        Max = g.Count == 0 ? 0.0 : EntityDescriber.R(g.Max),
                        Average = g.Count == 0 ? 0.0 : EntityDescriber.R(g.Sum / g.Count),
                    })
                    .ToList();
                return result;
            });

        [McpServerTool(Name = "get_texts", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "The words of a layout: each TEXT, MTEXT and multileader text with its contents, place, height, rotation and style, the box it takes as drawn, and the values of the attributes of block references (kind ATTRIB, with the handle of the block reference and the tag). In the order the drawing draws them; paged. contains keeps the words that hold a piece of text, either case."
        )]
        public TextsResult GetTexts(
            [Description("Keep the words that contain this text, either case.")] string contains = null,
            [Description("Text style names to keep, either case.")] string[] styles = null,
            [Description("Layer names to keep, either case.")] string[] layers = null,
            [Description("Keep what is drawn inside or across this box, [minX, minY, maxX, maxY] in millimetres.")]
                double[] box = null,
            [Description("The layout; model space where left out.")] string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("get_texts", false, drawing =>
            {
                CadRemoteFindRequest request = Request(
                    Layout(drawing, layout),
                    null,
                    layers,
                    null,
                    null,
                    box,
                    page,
                    page_size
                );
                request.Rows = "texts";
                request.Styles = styles;
                request.Contains = contains;
                request.WithBoxes = true;
                request.WithObjects = true;
                CadRemoteFindResult found = Q(drawing).Find(request);
                var result = new TextsResult();
                Paged(result, found.Total, page, page_size);
                result.Texts = found.Rows.Where(r => r.Object != null).Select(r => TextRowOf(r)).ToList();
                return result;
            });

        /// <summary>The row of get_texts a row of a find is: the word of its entity, the numbers to 0.0001, the box of what is not an attribute.</summary>
        private static TextRow TextRowOf(CadRemoteFindRow found)
        {
            CadTextPart part = CadEntityQuery.TextParts(found.Object).ElementAt(found.RowIndex);
            return new TextRow
            {
                Handle = found.Handle,
                Kind = part.Kind,
                Layer = part.Layer,
                Text = part.Text,
                At = new[] { EntityDescriber.R(part.X), EntityDescriber.R(part.Y) },
                Height = EntityDescriber.R(part.Height),
                Rotation = EntityDescriber.WrapDegrees(part.Rotation),
                Style = part.Style,
                Tag = part.Tag,
                Box = part.Kind == "ATTRIB" ? null : Rounded(found.Box),
            };
        }

        [McpServerTool(
            Name = "get_dimensions",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The dimensions of a layout: each with its type, style, the measured value (millimetres, or degrees for an angular one), the words it is drawn with, the text typed over the measurement (<> is the measurement), its defining points, the place of its text and the box it takes as drawn. In the order the drawing draws them; paged."
        )]
        public DimensionsResult GetDimensions(
            [Description(
                "Types to keep, as [\"Rotated\", \"Radial\"] (RotatedDimension, AlignedDimension, RadialDimension, RadialDimensionLarge, DiametricDimension, LineAngularDimension2, Point3AngularDimension, OrdinateDimension, ArcDimension), either case."
            )]
                string[] types = null,
            [Description("Dimension style names to keep, either case.")] string[] styles = null,
            [Description("Layer names to keep, either case.")] string[] layers = null,
            [Description("Keep what is drawn inside or across this box, [minX, minY, maxX, maxY] in millimetres.")]
                double[] box = null,
            [Description("The layout; model space where left out.")] string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("get_dimensions", false, drawing =>
            {
                CadRemoteFindRequest request = Request(
                    Layout(drawing, layout),
                    null,
                    layers,
                    null,
                    null,
                    box,
                    page,
                    page_size
                );
                request.Rows = "dimensions";
                request.Types = types;
                request.Styles = styles;
                request.WithBoxes = true;
                request.WithObjects = true;
                CadRemoteFindResult found = Q(drawing).Find(request);
                var result = new DimensionsResult();
                Paged(result, found.Total, page, page_size);
                result.Dimensions = found
                    .Rows.Where(r => r.Object != null)
                    .Select(r =>
                    {
                        var dimension = (DxfDimension)r.Object;
                        bool angular = EntityDetails.IsAngular(dimension);
                        return new DimensionRow
                        {
                            Handle = r.Handle,
                            Layer = dimension.Layer,
                            Type = EntityDetails.TypeOf(dimension),
                            Style = dimension.DimensionStyleName,
                            Measurement = SafeDimensionMeasurement(dimension, angular),
                            Unit = angular ? "degrees" : "mm",
                            Text = EntityDetails.DrawnText(dimension),
                            TextOverride = dimension.DimensionText ?? string.Empty,
                            Points = new Dictionary<string, double[]>(EntityDetails.DimensionPoints(dimension)),
                            TextPosition = new[]
                            {
                                EntityDescriber.R(dimension.TextPosition.X),
                                EntityDescriber.R(dimension.TextPosition.Y),
                            },
                            Box = Rounded(r.Box),
                        };
                    })
                    .ToList();
                return result;
            });

        private static double SafeDimensionMeasurement(DxfDimension dimension, bool angular)
        {
            try
            {
                double raw = angular ? dimension.Measurement * 180.0 / Math.PI : dimension.Measurement;
                return double.IsNaN(raw) || double.IsInfinity(raw) ? 0.0 : EntityDescriber.R(raw);
            }
            catch (Exception)
            {
                return 0.0;
            }
        }

        private static readonly string[] Modes =
        {
            "window",
            "crossing",
            "fence",
            "polygon",
            "crossing_polygon",
            "all",
            "previous",
        };

        [McpServerTool(Name = "select", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Finds entities by where they are drawn and gives their handles, in the order the drawing draws them. mode: window (wholly inside the box of two corners), crossing (the box of two corners lies across or contains them), fence (a line of two or more points crosses them), polygon (wholly inside a polygon of three or more points), crossing_polygon (a polygon of three or more points touches them), all (the whole layout), previous (what is selected in the drawing now: in a server attached to an app, what the user has selected). Not held to what the window shows. The filters keep only what they name. This never changes what the user has selected. Paged."
        )]
        public SelectResult Select(
            [Description("window, crossing, fence, polygon, crossing_polygon, all or previous.")] string mode,
            [Description(
                "The points in millimetres, [[x, y], ...]: two corners for window and crossing, two or more for a fence, three or more for a polygon; none for all and previous."
            )]
                double[][] points = null,
            [Description("DXF kinds to keep, as [\"LINE\", \"TEXT\"], either case.")] string[] kinds = null,
            [Description("Layer names to keep, either case.")] string[] layers = null,
            [Description("Colour indexes to keep (the colour each entity is drawn in).")] int[] colors = null,
            [Description("Linetype names to keep.")] string[] linetypes = null,
            [Description("The layout; model space where left out (for previous, any layout where left out).")]
                string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("select", false, drawing =>
            {
                string how = mode?.Trim().ToLowerInvariant();

                if (!Modes.Contains(how))
                {
                    throw new ArgumentException("mode is " + string.Join(", ", Modes) + ".");
                }

                if ((how == "all" || how == "previous") && points != null && points.Length > 0)
                {
                    throw new ArgumentException(how + " takes no points.");
                }

                string space = Layout(drawing, layout);
                CadRemoteFindRequest request = Request(space, kinds, layers, colors, linetypes, null, page, page_size);
                var result = new SelectResult { Mode = how };
                CadRemoteFindResult found;

                if (how == "all")
                {
                    request.Selectable = true;
                    found = Q(drawing).Find(request);
                }
                else
                {
                    IReadOnlyList<string> handles = HandlesOf(drawing, how, points, space);

                    if (handles.Count == 0)
                    {
                        found = new CadRemoteFindResult(
                            0,
                            space,
                            new CadRemoteFindGroup[0],
                            new CadRemoteFindRow[0],
                            null
                        );
                    }
                    else if (how == "previous" && layout == null)
                    {
                        bool hasFilters =
                            (kinds != null && kinds.Length > 0)
                            || (layers != null && layers.Length > 0)
                            || (colors != null && colors.Length > 0)
                            || (linetypes != null && linetypes.Length > 0);

                        if (!hasFilters)
                        {
                            CadEntityQuery.Check(request);
                            var rows = handles
                                .Skip((page - 1) * page_size)
                                .Take(page_size)
                                .Select(h => new CadRemoteFindRow(h, 0, null, null))
                                .ToList();
                            found = new CadRemoteFindResult(
                                handles.Count,
                                space,
                                new CadRemoteFindGroup[0],
                                rows,
                                null
                            );
                        }
                        else
                        {
                            // When no layout is given, previous keeps what is selected in any layout, in the order of its handles.
                            found = CadEntityQuery.Run(
                                request,
                                space,
                                Q(drawing).FindAll(handles).Select(e => new CadQueryItem(e.Handle, e.Entity)).ToList(),
                                () => LayerColors(drawing),
                                () => null,
                                ignored => null,
                                null
                            );
                        }
                    }
                    else
                    {
                        request.Handles = handles;
                        found = Q(drawing).Find(request);
                    }
                }

                Paged(result, found.Total, page, page_size);
                result.Handles = found.Rows.Select(r => r.Handle).ToList();
                return result;
            });

        /// <summary>The handles a selection mode takes, before the filters.</summary>
        private static IReadOnlyList<string> HandlesOf(
            IDrawingBackend drawing,
            string how,
            double[][] points,
            string space
        )
        {
            IQueryBackend query = Q(drawing);

            if (how == "previous")
            {
                return query.SelectedHandles();
            }

            List<GeoPoint2> corners = (points ?? Array.Empty<double[]>())
                .Select(p => Point("points", p))
                .Select(p => new GeoPoint2(p.X, p.Y))
                .ToList();

            switch (how)
            {
                case "window":
                case "crossing":
                    if (corners.Count != 2)
                    {
                        throw new ArgumentException(how + " takes two corners: points is [[x1, y1], [x2, y2]].");
                    }

                    return query.HandlesIn(
                        space,
                        how == "window" ? CadAreaSelection.Window : CadAreaSelection.Crossing,
                        corners,
                        0.0
                    );
                case "fence":
                    if (corners.Count < 2)
                    {
                        throw new ArgumentException("A fence takes two points or more.");
                    }

                    return query.HandlesIn(space, CadAreaSelection.Fence, corners, 0.0);
                default:
                    if (corners.Count < 3)
                    {
                        throw new ArgumentException("A polygon takes three points or more.");
                    }

                    return query.HandlesIn(
                        space,
                        how == "polygon" ? CadAreaSelection.WindowPolygon : CadAreaSelection.CrossingPolygon,
                        corners,
                        0.0
                    );
            }
        }

        [McpServerTool(
            Name = "select_similar",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Finds the entities like one entity: the same kind and layer by default, or the properties named in match (kind, layer, color, linetype, text_style, block). Looks in the layout the entity is in, or the layout given. Gives the handles in the order the drawing draws them, the entity itself included; paged."
        )]
        public SelectResult SelectSimilar(
            [Description("The handle of the entity to be like.")] string handle,
            [Description(
                "What must be the same: any of kind, layer, color, linetype, text_style, block. Kind and layer where left out."
            )]
                string[] match = null,
            [Description("The layout to look in; the one the entity is in where left out.")] string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("select_similar", false, drawing =>
            {
                EntityRef source = Found(drawing, handle);
                List<string> keys =
                    match == null || match.Length == 0
                        ? new List<string> { "kind", "layer" }
                        : match.Select(m => m?.Trim().ToLowerInvariant()).Distinct().ToList();

                foreach (string key in keys)
                {
                    if (!CadEntityQuery.SimilarKeys.Contains(key))
                    {
                        throw new ArgumentException(
                            "match is any of " + string.Join(", ", CadEntityQuery.SimilarKeys) + "."
                        );
                    }
                }

                // No layout given: the layout the entity is in, which the app or the file finds out itself.
                CadRemoteFindRequest request = Request(
                    layout == null ? null : Layout(drawing, layout),
                    null,
                    null,
                    null,
                    null,
                    null,
                    page,
                    page_size
                );
                request.Like = source.Handle;
                request.Match = keys;
                CadRemoteFindResult found = Q(drawing).Find(request);
                var result = new SelectResult { Mode = "similar" };
                Paged(result, found.Total, page, page_size);
                result.Handles = found.Rows.Select(r => r.Handle).ToList();
                return result;
            });
    }
}
