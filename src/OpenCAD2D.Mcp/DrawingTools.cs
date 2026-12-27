using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The tools an agent calls to open a drawing, read it, check what is drawn and save it. Every tool works on the one
    /// drawing of the session, takes millimetres and degrees, and gives a small structured answer: a long list is paged.
    /// </summary>
    internal sealed partial class DrawingTools
    {
        /// <summary>The rows of a page when the caller gives none.</summary>
        public const int DefaultPageSize = 100;

        /// <summary>The most rows of a page: a page is read by a model, so it stays small.</summary>
        public const int MostPageSize = 500;

        /// <summary>The tolerance of the box tests, in millimetres: the library's own.</summary>
        private static readonly Tolerance Tol = new Tolerance(0.001, 1e-5);

        private readonly McpSession _session;

        /// <summary>Makes the tools of a session.</summary>
        public DrawingTools(McpSession session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
        }

        [McpServerTool(
            Name = "open_drawing",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Opens a DXF or DWG file and makes it the drawing every other tool works on. In file mode, refused while the open drawing has unsaved changes unless discard is true; attached to an app, the file opens in the app (in a new tab, or the tab that already has it), and discard is not used. A damaged DWG is refused unless recover is true: what can be read of it is then opened as a drawing with no file, recovery says what was found, and save needs a path other than the damaged file's, which is never written over. The drawing is held as AutoCAD holds it until another is opened or new_drawing is called; a file another program has open, or a read-only one, is opened read-only: drawingReadOnly then says why, and save needs another path. notRead lists what of the file could not be read, which saving over it loses."
        )]
        public DrawingResult OpenDrawing(
            [Description("The path of a .dxf or .dwg file.")] string path,
            [Description(
                "True to throw away unsaved changes of the drawing open now (in file mode; attached to an app, the file opens in the app in a new tab or the tab that already has it, and discard is not used)."
            )]
                bool discard = false,
            [Description("True to open a damaged file as what can be read of it, as AutoCAD's RECOVER does.")]
                bool recover = false,
            IProgress<ProgressNotificationValue> progress = null,
            CancellationToken cancel = default
        ) => _session.RunReplacing("open_drawing", () =>
            {
                var told = new McpProgress(progress, "Recovering");
                RecoveryResult recovery = _session.Open(path, discard, recover, told, cancel);
                DrawingResult opened = Current();
                opened.Recovery = recovery;
                opened.NotRead = _session.Backend.ReadLosses.Count > 0 ? _session.Backend.ReadLosses : null;
                return opened;
            });

        [McpServerTool(
            Name = "new_drawing",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Makes a blank drawing, the app's new metric drawing (AutoCAD 2013 format, MEASUREMENT 1, layer 0, the styles of acadiso.dwt with Standard text in arial.ttf, no file yet) and makes it the drawing every other tool works on; give save a path to write it. In file mode, refused while the open drawing has unsaved changes unless discard is true; attached to an app, the blank drawing is made in a new tab of the app, and discard is not used."
        )]
        public DrawingResult NewDrawing(
            [Description(
                "True to throw away unsaved changes of the drawing open now (in file mode; attached opens a new tab)."
            )]
                bool discard = false
        ) => _session.RunReplacing("new_drawing", () =>
            {
                _session.New(discard);
                return Current();
            });

        private DrawingResult Current() => Describe(_session.Backend);

        private static DrawingResult Describe(IDrawingBackend drawing) =>
            new DrawingResult
            {
                Mode = drawing.Mode,
                Name = drawing.Name,
                Path = drawing.Path,
                Modified = drawing.IsModified,
                DrawingReadOnly = drawing.ReadOnlyReason,
            };

        [McpServerTool(Name = "save", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Saves the drawing to its own file, or to the full path given (a name ending in .dwg is a DWG, .dwt a DWG drawing template, .dxf or a name with no extension a DXF, any other extension is refused), which it is known by from then on and which clears the drawing's modified mark. A file that is there (a plot, another drawing) is refused unless overwrite is true. The file replaced is kept as the .bak beside it, as AutoCAD keeps it. It is the only tool that writes the drawing's own file; save_as, plot_pdf, export_svg, export_to_file and dump_drawing write other files and leave the drawing as it is."
        )]
        public DrawingResult Save(
            [Description("The full path to save it to; leave out to save to the drawing's own file.")]
                string path = null,
            [Description(OverwriteText)] bool overwrite = false
        ) => _session.Run("save", true, drawing =>
            {
                RequireEditorClosed(drawing);
                string target = path == null ? null : McpKit.SaveTarget(path, overwrite, drawing.Path);

                if (target == null)
                {
                    drawing.Save(null);
                }
                else
                {
                    McpOutput.WithOutputFolder(target, () => drawing.Save(target));
                }

                DrawingResult result = Describe(drawing);

                if (drawing is LocalBackend local && local.Document.LeftOutOfDxf.Count > 0)
                {
                    result.LeftOut = local.Document.LeftOutOfDxf;
                }

                return result;
            });

        [McpServerTool(Name = "info", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "What the drawing is: its name and file, units, layouts, the box everything of a layout is drawn in, and how many entities of each kind it has, and in drawingReadOnly why it is open read-only, where it is. Call it first."
        )]
        public InfoResult Info(
            [Description(
                "The layout the extents and counts are of; model space where left out (the open block while the Block Editor is open)."
            )]
                string layout = null
        ) => _session.Run("info", false, drawing =>
            {
                IReadOnlyList<string> layouts = drawing.Layouts;
                string space = Layout(drawing, layout);
                CadRemoteFindResult found = Q(drawing)
                    .Find(
                        new CadRemoteFindRequest
                        {
                            Layout = space,
                            GroupBy = "kind",
                            WithExtents = true,
                        }
                    );
                var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);

                foreach (CadRemoteFindGroup group in found.Groups)
                {
                    counts[group.Key] = group.Count;
                }

                return new InfoResult
                {
                    Mode = drawing.Mode,
                    Name = drawing.Name,
                    Path = drawing.Path,
                    Modified = drawing.IsModified,
                    DrawingReadOnly = drawing.ReadOnlyReason,
                    ReadOnly = _session.Options.ReadOnly,
                    ScriptsAllowed = _session.Options.AllowScripts,
                    Units = UnitsName(drawing.Variable("INSUNITS")),
                    CurrentLayout = drawing.CurrentLayout,
                    BlockEditor = ToolResultText.BlockEdited(drawing.CurrentLayout),
                    CurrentLayer = drawing.CurrentLayer,
                    CurrentDimensionStyle = drawing.CurrentDimensionStyle,
                    Layouts = layouts,
                    Layout = space,
                    Extents = Rounded(found.Extents),
                    Counts = counts,
                    EntityCount = found.Total,
                };
            });

        [McpServerTool(
            Name = "list_layers",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The layers of the drawing, by name: colour index, linetype, lineweight (lineWeight, in hundredths of a millimetre only: 50 is 0.5 mm, a negative number is a code: -1 BYLAYER, -2 BYBLOCK, -3 default; the tools that set one take millimetres or hundredths) and the on, frozen, locked and plot switches. Paged: a page is 500 layers unless page_size says less; total is the number of layers that match, whatever the page."
        )]
        public LayersResult ListLayers(
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = MostPageSize,
            [Description(
                "Keep the layers whose name matches this pattern, either case: * is any run of characters, ? one character, # a digit, a comma between patterns any of them, as AutoCAD's wild cards (WALL*,DOOR?). Every layer where left out."
            )]
                string filter = null,
            [Description("The order: \"name\" (without regard to case; the only one layers have).")] string sort = null
        ) => _session.Run("list_layers", false, drawing =>
            {
                CheckPage(page, page_size);
                SortOf(sort, false);
                Regex wanted = NameFilter(filter);
                var result = new LayersResult();
                result.Layers = Page(
                        drawing
                            .Layers()
                            .Where(l => Passes(wanted, l.Name))
                            .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                            .ThenBy(l => l.Name, StringComparer.Ordinal)
                            .ToList(),
                        page,
                        page_size,
                        result
                    )
                    .Select(Info)
                    .ToList();
                return result;
            });

        [McpServerTool(
            Name = "list_text_styles",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The text styles of the drawing, by name: the font, the fixed height (0 where each text sets its own) and the width factor. add_text and add_mtext take one of these names."
        )]
        public IReadOnlyList<TextStyleInfo> ListTextStyles() => _session.Run("list_text_styles", false, drawing =>
            {
                string current = Convert.ToString(drawing.Variable("TEXTSTYLE"));
                return (IReadOnlyList<TextStyleInfo>)
                    drawing
                        .TextStyles()
                        .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(s => s.Name, StringComparer.Ordinal)
                        .Select(s => new TextStyleInfo
                        {
                            Name = s.Name,
                            Font = string.IsNullOrEmpty(s.Font.TypeFace) ? s.FileName : s.Font.TypeFace,
                            Height = EntityDescriber.R(s.TextSize),
                            WidthFactor = EntityDescriber.R(s.XScale),
                            Current = string.Equals(s.Name, current, StringComparison.OrdinalIgnoreCase),
                        })
                        .ToList();
            });

        [McpServerTool(
            Name = "list_dimension_styles",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The dimension styles of the drawing, by name: overall scale, text height, arrow size, decimals. The add_*_dim tools take one of these names, or the current one."
        )]
        public IReadOnlyList<DimensionStyleInfo> ListDimensionStyles() =>
            _session.Run("list_dimension_styles", false, drawing =>
            {
                string current = drawing.CurrentDimensionStyle;
                return (IReadOnlyList<DimensionStyleInfo>)
                    drawing
                        .DimensionStyles()
                        .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(s => s.Name, StringComparer.Ordinal)
                        .Select(s => new DimensionStyleInfo
                        {
                            Name = s.Name,
                            Scale = EntityDescriber.R(s.Dimscale),
                            TextHeight = EntityDescriber.R(s.Dimtxt),
                            ArrowSize = EntityDescriber.R(s.Dimasz),
                            Decimals = s.Dimdec,
                            TextStyle = s.Dimtxsty?.Name,
                            Current = string.Equals(s.Name, current, StringComparison.OrdinalIgnoreCase),
                        })
                        .ToList();
            });

        [McpServerTool(
            Name = "list_blocks",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The blocks of the drawing that add_insert can place, by name, with the number of entities in each (anonymous blocks, layouts, dimension pictures, external references and xref|block records are left out). Paged: a page is 500 blocks unless page_size says less; total is the number of blocks that match, whatever the page."
        )]
        public BlocksResult ListBlocks(
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = MostPageSize,
            [Description(
                "Keep the blocks whose name matches this pattern, either case: * is any run of characters, ? one character, # a digit, a comma between patterns any of them, as AutoCAD's wild cards (1F*,WALL?). Every block where left out."
            )]
                string filter = null,
            [Description(
                "The order: \"name\" (without regard to case, the default) or \"entities\" (the most entities first, equal counts by name)."
            )]
                string sort = null
        ) => _session.Run("list_blocks", false, drawing =>
            {
                CheckPage(page, page_size);
                bool byEntities = SortOf(sort, true);
                Regex wanted = NameFilter(filter);
                IEnumerable<BlockInfo> rows = Q(drawing).BlockInfos().Where(b => Passes(wanted, b.Name));
                IOrderedEnumerable<BlockInfo> ordered = byEntities
                    ? rows.OrderByDescending(b => b.Entities).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
                    : rows.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase);
                var result = new BlocksResult();
                result.Blocks = Page(
                    ordered.ThenBy(b => b.Name, StringComparer.Ordinal).ToList(),
                    page,
                    page_size,
                    result
                );
                return result;
            });

        [McpServerTool(
            Name = "query_entities",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Lists the entities of a layout in the order the drawing draws them: the handle, the kind (LINE, CIRCLE, ARC, LWPOLYLINE, TEXT, MTEXT, DIMENSION, INSERT, HATCH ...), the layer, the key geometry and the box it takes as drawn. Every filter left out lets everything through. Paged: a page is 100 entities unless page_size says up to 500."
        )]
        public EntitiesResult QueryEntities(
            [Description("DXF kinds to keep, as [\"LINE\", \"TEXT\"], either case.")] string[] kinds = null,
            [Description("Layer names to keep, either case.")] string[] layers = null,
            [Description("Keep what is drawn inside or across this box, [minX, minY, maxX, maxY] in millimetres.")]
                double[] box = null,
            [Description("The layout; model space where left out (the open block while the Block Editor is open).")]
                string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("query_entities", false, drawing =>
            {
                CadRemoteFindRequest request = Request(
                    Layout(drawing, layout),
                    kinds,
                    layers,
                    null,
                    null,
                    box,
                    page,
                    page_size
                );
                request.WithBoxes = true;
                request.WithObjects = true;
                CadRemoteFindResult found = Q(drawing).Find(request);
                var result = new EntitiesResult();
                Paged(result, found.Total, page, page_size);
                result.Entities = found
                    .Rows.Where(r => r.Object != null)
                    .Select(r =>
                    {
                        EntityInfo info = EntityDescriber.Describe(new EntityRef(r.Handle, r.Object));
                        info.Box = Rounded(r.Box);
                        return info;
                    })
                    .ToList();
                return result;
            });

        [McpServerTool(Name = "bounds", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "The box each entity takes as the app draws it (the letters of a text and not its insertion point, a dimension's picture, a block however deep), as [minX, minY, maxX, maxY]. For the handles given, or for every entity of a layout. An entity that draws nothing has no row, except a hatch that draws no line, which keeps its loops' box. Paged."
        )]
        public BoundsResult Bounds(
            [Description("Handles to give the boxes of; leave out for every entity of the layout.")]
                string[] handles = null,
            [Description(
                "The layout when no handles are given; model space where left out (the open block while the Block Editor is open)."
            )]
                string layout = null,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("bounds", false, drawing =>
            {
                var result = new BoundsResult();

                if (handles != null && handles.Length > 0)
                {
                    BoxRows rows = drawing.BoundsOf(Handles(handles));
                    var all = Enumerable.Range(0, rows.Handles.Length).ToList();
                    result.Rows = Page(all, page, page_size, result)
                        .Select(i => new BoundsRow { Handle = rows.Handles[i], Box = Corners(rows.Boxes, i) })
                        .ToList();
                    return result;
                }

                // The layout's rows are asked a page at a time: the app sends the page, not every box.
                CheckPage(page, page_size);
                BoxRows paged = drawing.BoundsPage(
                    Layout(drawing, layout),
                    (int)Math.Min((long)(page - 1) * page_size, int.MaxValue),
                    page_size
                );
                Paged(result, paged.Total, page, page_size);
                result.Rows = Enumerable
                    .Range(0, paged.Handles.Length)
                    .Select(i => new BoundsRow { Handle = paged.Handles[i], Box = Corners(paged.Boxes, i) })
                    .ToList();
                return result;
            });

        [McpServerTool(Name = "overlaps", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Finds the words (TEXT, MTEXT, dimension text, multileader text, the attributes and text of block references) that overlap what is drawn near them: a line, arc, polyline or hatch edge running through the word's frame, a filled area it lies in, or another word. Each row is the entity of the word, the entity it overlaps and the box of the places they meet. Touching within the tolerance is no overlap. Use it to check a layout before saving. Paged."
        )]
        public OverlapsResult Overlaps(
            [Description(
                "The kinds whose words are looked at, as [\"TEXT\", \"MTEXT\"]; TEXT, MTEXT, DIMENSION, ARC_DIMENSION, LARGE_RADIAL_DIMENSION, MULTILEADER and INSERT (a block reference's attributes and the text of its block) where left out."
            )]
                string[] kinds = null,
            [Description("The kinds the words are looked at against; every kind where left out.")] string[] over = null,
            [Description("Only pairs in which one of these handles stands; every pair where left out.")]
                string[] of = null,
            [Description("The layout; model space where left out (the open block while the Block Editor is open).")]
                string layout = null,
            [Description("How near an edge still counts as touching it, in millimetres.")] double tolerance = 0.001,
            [Description("The page, numbered from 1.")] int page = 1,
            [Description("The rows of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("overlaps", false, drawing =>
            {
                if (!(tolerance > 0.0) || double.IsInfinity(tolerance))
                {
                    throw new ArgumentException("The tolerance is a length above nought.");
                }

                OverlapRows rows = drawing.Overlaps(
                    Layout(drawing, layout),
                    kinds == null ? DefaultWords : Upper(kinds),
                    over == null ? null : Upper(over),
                    of == null ? null : Handles(of),
                    tolerance
                );
                var all = Enumerable.Range(0, rows.Words.Length).ToList();
                var result = new OverlapsResult();
                result.Rows = Page(all, page, page_size, result)
                    .Select(i => new OverlapRow
                    {
                        Word = rows.Words[i],
                        Other = rows.Others[i],
                        Box = Corners(rows.Boxes, i),
                    })
                    .ToList();
                return result;
            });

        /// <summary>
        /// The kinds whose words <c>overlaps</c> looks at where none are given: the core's defaults (TEXT, MTEXT, DIMENSION,
        /// ARC_DIMENSION, LARGE_RADIAL_DIMENSION and MULTILEADER), and INSERT, whose words are the attributes of a block
        /// reference and the text of its block (the core leaves them out unless asked, as check_standard does not).
        /// </summary>
        private static readonly string[] DefaultWords = CadSpatial.DefaultWords.Concat(new[] { "INSERT" }).ToArray();

        /// <summary>The layout name the tools use: the one given, else the block the Block Editor is open on, else model space.</summary>
        private static string Layout(IDrawingBackend drawing, string layout)
        {
            if (layout == null)
            {
                return EditorSpace(drawing) ?? "Model";
            }

            string trimmed = layout.Trim();

            if (trimmed.Length == 0)
            {
                throw new ArgumentException("A layout needs a name.");
            }

            if (string.Equals(trimmed, "Model", StringComparison.OrdinalIgnoreCase))
            {
                return "Model";
            }

            string found = drawing.Layouts.FirstOrDefault(l =>
                string.Equals(l, trimmed, StringComparison.OrdinalIgnoreCase)
            );
            return found
                ?? throw new ArgumentException(
                    "The drawing has no layout named "
                        + trimmed
                        + ": its layouts are "
                        + string.Join(", ", drawing.Layouts)
                        + "."
                );
        }

        private static List<string> Upper(string[] kinds)
        {
            var list = new List<string>(kinds.Length);

            foreach (string kind in kinds)
            {
                string trimmed = kind?.Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    throw new ArgumentException("A kind name is not empty.");
                }

                list.Add(trimmed.ToUpperInvariant());
            }

            return list;
        }

        private static List<string> Handles(string[] handles)
        {
            if (handles == null || handles.Length == 0)
            {
                throw new ArgumentException("Give at least one handle.");
            }

            var list = new List<string>(handles.Length);
            var seen = new HashSet<string>(handles.Length, StringComparer.OrdinalIgnoreCase);

            foreach (string handle in handles)
            {
                string trimmed = handle?.Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    throw new ArgumentException("A handle is not empty.");
                }

                if (seen.Add(trimmed))
                {
                    list.Add(trimmed);
                }
            }

            return list;
        }

        private static DisplayBox? Box(string name, double[] box)
        {
            if (box == null)
            {
                return null;
            }

            if (box.Length != 4 || box.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
            {
                throw new ArgumentException(name + " is [minX, minY, maxX, maxY], four numbers.");
            }

            double minX = Math.Min(box[0], box[2]);
            double minY = Math.Min(box[1], box[3]);
            double maxX = Math.Max(box[0], box[2]);
            double maxY = Math.Max(box[1], box[3]);

            if (double.IsInfinity(maxX - minX) || double.IsInfinity(maxY - minY))
            {
                throw new ArgumentException(name + " has a finite width and height.");
            }

            return new DisplayBox(minX, minY, maxX, maxY);
        }

        /// <summary>A box of the caller's as <c>[minX, minY, maxX, maxY]</c> in that order, whichever corners it was given by; null for none.</summary>
        private static double[] Normalised(string name, double[] box)
        {
            DisplayBox? checkedBox = Box(name, box);
            return checkedBox.HasValue
                ? new[] { checkedBox.Value.MinX, checkedBox.Value.MinY, checkedBox.Value.MaxX, checkedBox.Value.MaxY }
                : null;
        }

        private static DisplayBox Row(double[] boxes, int row) =>
            new DisplayBox(boxes[4 * row], boxes[4 * row + 1], boxes[4 * row + 2], boxes[4 * row + 3]);

        private static double[] Corners(double[] boxes, int row) =>
            new[]
            {
                EntityDescriber.R(boxes[4 * row]),
                EntityDescriber.R(boxes[4 * row + 1]),
                EntityDescriber.R(boxes[4 * row + 2]),
                EntityDescriber.R(boxes[4 * row + 3]),
            };

        /// <summary>
        /// Reads the <c>sort</c> of a list tool: "name" (or nothing) is false, "entities" is true where the list has a count to
        /// sort by; any other word is refused with the words that are allowed.
        /// </summary>
        private static bool SortOf(string sort, bool hasEntities)
        {
            string word = string.IsNullOrWhiteSpace(sort) ? "name" : sort.Trim();

            if (string.Equals(word, "name", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (hasEntities && string.Equals(word, "entities", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            throw new ArgumentException(
                hasEntities ? "sort is \"name\" or \"entities\"." : "sort is \"name\": layers have no other order."
            );
        }

        /// <summary>The wild-card pattern of a <c>filter</c> argument as AutoCAD matches names, either case; null for none.</summary>
        private static Regex NameFilter(string filter)
        {
            if (string.IsNullOrEmpty(filter))
            {
                return null;
            }

            Regex pattern = CadWildcard.ToRegex(filter, true, true);
            return new Regex(pattern.ToString(), pattern.Options, TimeSpan.FromSeconds(1));
        }

        /// <summary>Whether a name passes the <c>filter</c> pattern; a pattern that takes over a second on one name is refused.</summary>
        private static bool Passes(Regex wanted, string name)
        {
            try
            {
                return wanted == null || wanted.IsMatch(name ?? string.Empty);
            }
            catch (RegexMatchTimeoutException)
            {
                throw new ArgumentException(
                    "The filter takes too long to match: use fewer * in each comma-separated pattern."
                );
            }
        }

        /// <summary>Takes a page of a list and fills the numbers of the page into the answer.</summary>
        private static List<T> Page<T>(IReadOnlyList<T> all, int page, int pageSize, PagedResult result)
        {
            CheckPage(page, pageSize);
            result.Total = all.Count;
            result.Page = page;
            result.PageSize = pageSize;
            result.Pages = (all.Count + pageSize - 1) / pageSize;
            return all.Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize).ToList();
        }

        /// <summary>Refuses a page that is not numbered from 1 or a page size that is not from 1 to the most.</summary>
        private static void CheckPage(int page, int pageSize)
        {
            if (page < 1)
            {
                throw new ArgumentException("The page is numbered from 1.");
            }

            if (pageSize < 1 || pageSize > MostPageSize)
            {
                throw new ArgumentException("page_size is from 1 to " + MostPageSize + ".");
            }
        }

        private static string UnitsName(object insunits)
        {
            int code = Convert.ToInt32(insunits, CultureInfo.InvariantCulture);

            switch (code)
            {
                case 0:
                    return "unitless";
                case 1:
                    return "inches";
                case 2:
                    return "feet";
                case 4:
                    return "millimetres";
                case 5:
                    return "centimetres";
                case 6:
                    return "metres";
                case 14:
                    return "decimetres";
                default:
                    return "INSUNITS " + code.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
