using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Makes the objects of the things a <see cref="PdfImport"/> read: layers, text styles, pictures' files and, inside one edit,
    /// the objects themselves, as AutoCAD 2021 makes them.
    /// </summary>
    internal sealed class PdfImportWriter
    {
        private const string LinetypeName = "PDF_IMPORT";

        private readonly CadCommandContext _c;
        private readonly PdfImportSettings _settings;
        private readonly double _userUnit;
        private readonly string _pdfName;
        private readonly Dictionary<string, string> _layers = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _styles = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<string> _notes = new List<string>();
        private readonly Dictionary<PdfImportWords, Written> _words = new Dictionary<PdfImportWords, Written>();
        private readonly Dictionary<PdfImportPicture, string> _pictures = new Dictionary<PdfImportPicture, string>();
        private string _prefix;

        private sealed class Written
        {
            public string Contents;
            public string Style;
            public string File;
            public double Height;
            public double Left;
            public double Bottom;
        }

        public PdfImportWriter(CadCommandContext c, PdfImportSettings settings, double userUnit, string pdfPath)
        {
            _c = c;
            _settings = settings;
            _userUnit = userUnit;
            _pdfName = Path.GetFileNameWithoutExtension(pdfPath);
        }

        /// <summary>Gets what there is to say of what was made, each line once.</summary>
        public IReadOnlyList<string> Notes => _notes;

        private string _summaryText;

        /// <summary>Gets what was made, such as "412 polylines, 38 hatches, 86 texts on 5 layers".</summary>
        public string Summary
        {
            get => _summaryText;
            private set => _summaryText = CadTexts.Lasting(value); // shown long after it was made
        }

        /// <summary>Measures the words and writes the pictures' files: what is done before the drawing is changed.</summary>
        public void Prepare(List<PdfImportThing> things)
        {
            Measure(things.OfType<PdfImportWords>().ToList());
            SavePictures(things.OfType<PdfImportPicture>().ToList());
        }

        private void Note(string line)
        {
            if (!_notes.Contains(line))
            {
                _notes.Add(line);
            }
        }

        #region Words

        private static string FamilyOf(string asked)
        {
            string wanted = (asked ?? string.Empty).Replace(" ", string.Empty);
            return CadTrueTypeFonts
                .Families.Where(f =>
                    string.Equals(f.Replace(" ", string.Empty), wanted, StringComparison.OrdinalIgnoreCase)
                )
                .OrderBy(f => f, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        private static bool Says(string font, string word) =>
            font != null && font.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The text style of a font of the PDF, the font file it takes and the height of its capitals in ems.</summary>
        private Written StyleOf(PdfImportWords words)
        {
            string family = FamilyOf(words.Family);

            if (family == null)
            {
                if (!string.IsNullOrEmpty(words.Family))
                {
                    Note(CadTexts.Format("cmd.pdf-import-writer.font-was-not-found-arial-is", words.Family));
                }

                family = "Arial";
            }

            bool bold = Says(words.Font, "Bold");
            bool italic = Says(words.Font, "Italic") || Says(words.Font, "Oblique");
            string style = "PDF " + family + (bold ? " Bold" : string.Empty) + (italic ? " Italic" : string.Empty); // not translated: a name written into the drawing, or of an edit
            string file = CadTrueTypeFonts.PathOf(family, bold, italic) ?? CadTrueTypeFonts.FileOf(family);
            return new Written
            {
                Style = style,
                File = file == null ? "arial.ttf" : Path.GetFileName(file),
                Height = words.Size / CadTextInk.EmPerHeight(family, bold, italic),
            };
        }

        private static DxfTextStyleTableRecord AddStyle(DxfDatabase database, string name, string file)
        {
            if (database.TextStyleTable.Has(name))
            {
                return database.TextStyleTable[name];
            }

            var style = new DxfTextStyleTableRecord { Name = name, FileName = file };
            database.TextStyleTable.Add(style);
            return style;
        }

        // The height the letters are measured at.
        private const double Probe = 100.0;

        /// <summary>
        /// Makes the contents of each text and where its point goes, from what its words measure in the font they are written
        /// with: a word the font draws wider or narrower than the page has it takes a width factor, and the gap between two
        /// words takes a space widened to it, so every word starts where it stands on the page.
        /// </summary>
        private void Measure(List<PdfImportWords> all)
        {
            if (all.Count == 0)
            {
                return;
            }

            var database = new DxfDatabase("AC1032");
            var probes = new Dictionary<string, DxfMText>(StringComparer.Ordinal);
            var order = new List<DxfMText>();
            var names = new Dictionary<DxfMText, string>();

            string Key(string style, string contents) => style + "\n" + contents;

            void Ask(Written style, string contents)
            {
                string key = Key(style.Style, contents);

                if (!probes.ContainsKey(key))
                {
                    AddStyle(database, style.Style, style.File);
                    var text = new DxfMText
                    {
                        Contents = contents,
                        TextHeight = Probe,
                        Attachment = DxfAttachmentPoint.BottomLeft,
                    };
                    probes[key] = text;
                    names[text] = style.Style;
                    order.Add(text);
                }
            }

            foreach (PdfImportWords words in all)
            {
                Written style = StyleOf(words);
                _words[words] = style;
                Ask(style, "HH");
                Ask(style, "H H");

                foreach (PdfImportRun run in words.Runs)
                {
                    Ask(style, CadMTextContent.Escape(run.Text.Trim()));
                }
            }

            foreach (DxfMText text in order)
            {
                database.ModelSpace.AppendEntity(text);
                text.TextStyleName = names[text];
            }

            var boxes = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            var document = CadDocument.From(database, "pdfimport.dxf");

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                if (!(item is DisplayText2 shown) || shown.Handle == null)
                {
                    continue;
                }

                DisplayBox b = shown.Bounds;

                if (!boxes.TryGetValue(shown.Handle, out double[] box))
                {
                    boxes[shown.Handle] = new[] { b.MinX, b.MinY, b.MaxX, b.MaxY };
                    continue;
                }

                box[0] = Math.Min(box[0], b.MinX);
                box[1] = Math.Min(box[1], b.MinY);
                box[2] = Math.Max(box[2], b.MaxX);
                box[3] = Math.Max(box[3], b.MaxY);
            }

            double[] Box(Written style, string contents) =>
                boxes.TryGetValue(probes[Key(style.Style, contents)].Handle, out double[] box) ? box : new double[4];

            foreach (PdfImportWords words in all)
            {
                Written style = _words[words];
                double h = style.Height;
                double per = h / Probe;
                double space = (Box(style, "H H")[2] - Box(style, "HH")[2]) * per;
                var contents = new StringBuilder();
                double pen = 0.0;
                bool first = true;

                foreach (PdfImportRun run in words.Runs)
                {
                    string word = CadMTextContent.Escape(run.Text.Trim());

                    if (word.Length == 0)
                    {
                        continue;
                    }

                    // Blanks before the letters of a run move its start; blanks after them are not ink.
                    int leading = run.Text.Length - run.Text.TrimStart().Length;
                    int trailing = run.Text.Length - run.Text.TrimEnd().Length;
                    double at = run.At + leading * space;
                    double pdf = run.Width - (leading + trailing) * space;
                    double[] box = Box(style, word);
                    double natural = box[2] * per - box[0] * per;

                    if (first)
                    {
                        style.Left = box[0] * per;
                        style.Bottom = box[1] * per;
                        pen = at;
                        first = false;
                    }
                    else
                    {
                        double gap = at - pen;

                        if (space > 0.0 && Math.Abs(gap - space) <= 0.01 * h)
                        {
                            contents.Append(' ');
                            pen += space;
                        }
                        else if (space > 0.0 && gap > 0.05 * words.Size)
                        {
                            contents.Append("{\\W").Append(Number(gap / space)).Append("; }");
                            pen = at;
                        }
                    }

                    if (natural > 0.0 && pdf > 0.0 && Math.Abs(natural - pdf) > 0.01 * h)
                    {
                        contents.Append("{\\W").Append(Number(pdf / natural)).Append(';').Append(word).Append('}');
                        pen += pdf;
                    }
                    else
                    {
                        contents.Append(word);
                        pen += natural;
                    }
                }

                style.Contents = contents.ToString();
            }
        }

        private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        #endregion

        #region Pictures

        private void SavePictures(List<PdfImportPicture> pictures)
        {
            if (pictures.Count == 0)
            {
                return;
            }

            string folder = _c.Session.PdfImageFolder;

            try
            {
                if (!CadXrefManager.IsFullPath(folder))
                {
                    folder = Path.Combine(_c.Document.DrawingFolder ?? Path.GetTempPath(), folder);
                }

                if (_c.Document.IsDryRun)
                {
                    Note(
                        CadTexts.Plural(
                            "cmd.pdf-import-writer.pictures-would-be-written-to",
                            pictures.Count,
                            pictures.Count.ToString(CultureInfo.InvariantCulture),
                            Path.GetFullPath(folder)
                        )
                    );
                    return;
                }

                Directory.CreateDirectory(folder);

                // Where the drawing was never saved, the folder is one nobody would look in.
                if (_c.Document.DrawingFolder == null && !CadXrefManager.IsFullPath(_c.Session.PdfImageFolder))
                {
                    Note(
                        CadTexts.Format("cmd.pdf-import-writer.the-drawing-is-not-saved-its", Path.GetFullPath(folder))
                    );
                }

                foreach (PdfImportPicture picture in pictures)
                {
                    byte[] bytes = picture.Bytes;
                    uint hash = 2166136261;

                    foreach (byte b in bytes)
                    {
                        hash = unchecked((hash ^ b) * 16777619);
                    }

                    bool jpeg = bytes.Length > 1 && bytes[0] == 0xFF && bytes[1] == 0xD8;
                    string path = Path.GetFullPath(
                        Path.Combine(
                            folder,
                            _pdfName + hash.ToString("x8", CultureInfo.InvariantCulture) + (jpeg ? ".jpg" : ".png")
                        )
                    );

                    if (!File.Exists(path) || new FileInfo(path).Length != bytes.Length)
                    {
                        File.WriteAllBytes(path, bytes);
                    }

                    _pictures[picture] = path;
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Warn("PdfImportWriter: a picture was not written to " + folder + ".", exception);
                Note(CadTexts.Format("cmd.pdf-import-writer.pictures-could-not-be-written-to", folder));
            }
        }

        #endregion

        #region Layers and looks

        private string Prefix(DxfDatabase database)
        {
            if (_prefix != null)
            {
                return _prefix;
            }

            var names = database.LayerTable.Select(l => l.Name).ToList();

            for (int n = 1; ; n++)
            {
                string prefix = n == 1 ? "PDF_" : "PDF" + n.ToString(CultureInfo.InvariantCulture) + "_";

                if (!names.Any(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    return _prefix = prefix;
                }
            }
        }

        private static string Allowed(string name)
        {
            var made = new StringBuilder(name.Length);

            foreach (char c in name)
            {
                made.Append(CadLayerEditor.IsLayerName(c.ToString()) ? c : '$');
            }

            return made.Length > 240 ? made.ToString(0, 240) : made.ToString();
        }

        /// <summary>The layer a thing goes to, made where it is not yet; null for the current one.</summary>
        private string LayerOf(DxfDatabase database, PdfImportThing thing)
        {
            if (_settings.Layers == PdfImportLayers.Current)
            {
                return null;
            }

            string kind =
                thing is PdfImportWords ? "Text"
                : thing is PdfImportArea ? "Solid Fills" // not translated: a name written into the drawing, or of an edit
                : thing is PdfImportPicture ? "Images"
                : "Geometry";

            // AutoCAD puts text on PDF_Text whatever layer of the PDF it is on.
            if (_settings.Layers == PdfImportLayers.Pdf && thing.Layer != null && !(thing is PdfImportWords))
            {
                kind = thing.Layer;
            }

            if (!_layers.TryGetValue(kind, out string name))
            {
                name = Prefix(database) + Allowed(kind);

                if (!database.LayerTable.Has(name))
                {
                    database.LayerTable.Add(new DxfLayerTableRecord { Name = name, ColorIndex = 7 });
                }

                _layers[kind] = name;
            }

            return name;
        }

        private T Look<T>(DxfDatabase database, PdfImportThing thing, T entity, double width)
            where T : DxfEntity
        {
            string layer = LayerOf(database, thing);
            CadCommands.CurrentIn(database, entity);

            if (layer != null)
            {
                entity.Layer = layer;
                entity.Linetype = "Continuous";
            }

            entity.Color =
                thing.Rgb == 0 || thing is PdfImportPicture
                    ? DxfColor.ByLayer
                    : DxfColor.FromRgb((byte)(thing.Rgb >> 16), (byte)(thing.Rgb >> 8), (byte)thing.Rgb);

            // What is given no width, a hatch or a text, keeps the current lineweight.
            if (width >= 0.0)
            {
                entity.LineWeight = _settings.Lineweights
                    ? (DxfLineWeight)CadCommands.NearestLineweight(width * _userUnit * 2540.0 / 72.0)
                    : DxfLineWeight.ByLineWeightDefault;
            }

            return entity;
        }

        #endregion

        #region Objects

        /// <summary>Makes the objects, inside an edit: into the current space, or into a block inserted there.</summary>
        public void Write(CadEditScope s, CadSpace space, List<PdfImportThing> things, GeoPoint3 position)
        {
            DxfDatabase database = s.Database;
            var made = new List<DxfEntity>(things.Count);
            var counts = new int[8];
            string[] kinds = { "polyline", "circle", "arc", "spline", "solid", "hatch", "text", "image" };
            double dx = _settings.AsBlock ? -position.X : 0.0;
            double dy = _settings.AsBlock ? -position.Y : 0.0;
            DxfRasterImageDef Definition(string path, out DxfRasterImageDef definition)
            {
                definition = null;

                if (!CadImageFile.TryDescribe(path, out CadRaster raster))
                {
                    return null;
                }

                DxfRasterVariables.GetRasterVariables(database);
                DxfDBDictionary dictionary = CadXrefManager.Images(database)
                    ?? DxfRasterImageDef.CreateImageDictionary(database);
                string name = Path.GetFileNameWithoutExtension(path);

                definition = dictionary.Contains(name) ? (DxfRasterImageDef)dictionary.GetAt(name) : null;

                if (definition == null)
                {
                    definition = new DxfRasterImageDef(path, new GeoVector2(raster.Width, raster.Height));
                    dictionary.SetAt(name, definition);
                }

                return definition;
            }

            int failed = 0;

            foreach (PdfImportThing thing in things)
            {
                // One object that cannot be made does not lose the others.
                try
                {
                    Make(thing);
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    failed++;

                    if (failed == 1)
                    {
                        GeometryHelperLog.Warn("PdfImportWriter: an object of the page was not made.", exception);
                    }
                }
            }

            if (failed > 0)
            {
                string lost =
                    failed.ToString(CultureInfo.InvariantCulture) // not translated: a name written into the drawing, or of an edit
                    + (failed == 1 ? " object" : " objects")
                    + " of the page could not be made.";

                if (made.Count == 0)
                {
                    // The edit is taken back, its layers too, and the underlay stays as it is.
                    throw new InvalidOperationException(lost);
                }

                Note(lost);
            }

            void Make(PdfImportThing thing)
            {
                switch (thing)
                {
                    case PdfImportPath path:
                    {
                        var polyline = new DxfPolyline();

                        // In one writing: a vertex at a time writes the whole record each time.
                        polyline.SetVertices(
                            path.Vertices.ConvertAll(v => new GeoPoint2(v.X + dx, v.Y + dy)),
                            path.Vertices.ConvertAll(v => v.Bulge),
                            path.Closed
                        );
                        Look(database, thing, polyline, path.Width);

                        if (path.Dash > 0.0)
                        {
                            polyline.Linetype = Dashed(database);
                            polyline.LinetypeScale = path.Dash;
                        }

                        made.Add(polyline);
                        counts[0]++;
                        break;
                    }

                    case PdfImportRound round:
                    {
                        var centre = new GeoPoint3(round.X + dx, round.Y + dy, 0.0);
                        DxfEntity entity = round.IsCircle
                            ? (DxfEntity)new DxfCircle(centre, new GeoVector3(0.0, 0.0, 1.0), round.Radius)
                            : new DxfArc(centre, round.Radius, round.Start, round.End);
                        made.Add(Look(database, thing, entity, round.Width));
                        counts[round.IsCircle ? 1 : 2]++;
                        break;
                    }

                    case PdfImportCurve curve:
                    {
                        var spline = new DxfSpline(
                            3,
                            false,
                            false,
                            false,
                            curve.Points.Select(p => new GeoPoint3(p.X + dx, p.Y + dy, 0.0)).ToArray(),
                            new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                            null,
                            1E-10,
                            1E-10
                        );
                        made.Add(Look(database, thing, spline, curve.Width));
                        counts[3]++;
                        break;
                    }

                    case PdfImportArea area:
                    {
                        DxfEntity fill = SolidOf(area, dx, dy);

                        if (fill != null)
                        {
                            counts[4]++;
                        }
                        else
                        {
                            fill = HatchOf(area, dx, dy);
                            counts[5]++;
                        }

                        // As AutoCAD 2021: a SOLID takes the page's line width, a hatch the current lineweight.
                        Look(database, thing, fill, fill is DxfSolid ? area.Width : -1.0);
                        fill.Transparency = new DxfTransparency((byte)127);
                        made.Add(fill);
                        break;
                    }

                    case PdfImportWords words:
                    {
                        Written written = _words[words];

                        if (string.IsNullOrEmpty(written.Contents))
                        {
                            break;
                        }

                        AddStyle(database, written.Style, written.File);
                        double cos = Math.Cos(words.Rotation);
                        double sin = Math.Sin(words.Rotation);
                        var text = new DxfMText
                        {
                            Contents = written.Contents,
                            Location = new GeoPoint3(
                                words.X + dx - written.Left * cos + written.Bottom * sin,
                                words.Y + dy - written.Left * sin - written.Bottom * cos,
                                0.0
                            ),
                            TextHeight = written.Height,
                            Width = 0.0,
                            Attachment = DxfAttachmentPoint.BottomLeft,
                            Rotation = words.Rotation,
                        };
                        Look(database, thing, text, -1.0);
                        text.TextStyleName = written.Style;
                        made.Add(text);
                        counts[6]++;
                        break;
                    }

                    case PdfImportPicture picture:
                    {
                        // A dry run writes no file, so there is nothing to attach: the pictures are only counted.
                        if (_c.Document.IsDryRun)
                        {
                            counts[7]++;
                            break;
                        }

                        if (
                            !_pictures.TryGetValue(picture, out string path)
                            || Definition(path, out DxfRasterImageDef definition) == null
                        )
                        {
                            break;
                        }

                        var image = new DxfRasterImage(definition);
                        image.SetOrientation(
                            new GeoPoint3(picture.X + dx, picture.Y + dy, 0.0),
                            new GeoVector3(picture.Ux, picture.Uy, 0.0),
                            new GeoVector3(picture.Vx, picture.Vy, 0.0)
                        );
                        made.Add(Look(database, thing, image, picture.Width));
                        counts[7]++;
                        break;
                    }
                }
            }

            if (_settings.AsBlock && made.Count > 0)
            {
                var block = new DxfBlockTableRecord { Name = BlockName(database) };
                database.BlockTable.Add(block);

                foreach (DxfEntity entity in made)
                {
                    block.AppendEntity(entity);
                }

                DxfBlockReference insert = CadCommands.CurrentIn(database, new DxfBlockReference(position, block));
                insert.Layer = "0";
                s.Append(space, insert);
            }
            else
            {
                foreach (DxfEntity entity in made)
                {
                    s.Append(space, entity);
                }
            }

            var parts = new List<string>();

            for (int i = 0; i < kinds.Length; i++)
            {
                if (counts[i] > 0)
                {
                    string plural = kinds[i] == "hatch" ? "hatches" : kinds[i] + "s";
                    parts.Add(
                        counts[i].ToString(CultureInfo.InvariantCulture) + " " + (counts[i] == 1 ? kinds[i] : plural)
                    );
                }
            }

            int layers = made.Select(e => e.Layer).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Summary =
                parts.Count == 0
                    ? "nothing"
                    : CadTexts.Plural(
                        "cmd.pdf-import-writer.on-layers",
                        layers,
                        string.Join(", ", parts),
                        layers.ToString(CultureInfo.InvariantCulture)
                    );
        }

        private string BlockName(DxfDatabase database)
        {
            string stem = Allowed(_pdfName);

            if (stem.Length == 0)
            {
                stem = "PDF";
            }

            string name = stem;

            for (int n = 1; database.BlockTable.Has(name); n++)
            {
                name = stem + n.ToString(CultureInfo.InvariantCulture);
            }

            return name;
        }

        private static string Dashed(DxfDatabase database)
        {
            if (!database.LinetypeTable.Has(LinetypeName))
            {
                var linetype = new DxfLinetypeTableRecord { Name = LinetypeName, NumDashes = 2 };
                linetype.SetDashLengthAt(0, 0.8);
                linetype.SetDashLengthAt(1, -0.2);
                linetype.PatternLength = 1.0;
                database.LinetypeTable.Add(linetype);
            }

            return LinetypeName;
        }

        /// <summary>A SOLID for an area of one ring of three or four straight sides that bend the one way, as AutoCAD makes; else null.</summary>
        private DxfEntity SolidOf(PdfImportArea area, double dx, double dy)
        {
            if (_settings.Hatches || area.Rings.Count != 1)
            {
                return null;
            }

            List<PdfVertex> ring = area.Rings[0];
            int n = ring.Count;

            if ((n != 3 && n != 4) || ring.Exists(v => v.Bulge != 0.0))
            {
                return null;
            }

            int sign = 0;

            for (int i = 0; i < n; i++)
            {
                PdfVertex a = ring[i];
                PdfVertex b = ring[(i + 1) % n];
                PdfVertex c = ring[(i + 2) % n];
                int turn = Math.Sign((b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X));

                if (turn == 0 || (sign != 0 && turn != sign))
                {
                    return null;
                }

                sign = turn;
            }

            GeoPoint3 At(int i) => new GeoPoint3(ring[i].X + dx, ring[i].Y + dy, 0.0);

            // The corners of a SOLID go across it: the third and fourth are the other way round from the ring.
            return new DxfSolid(At(0), At(1), n == 4 ? At(3) : At(2), At(2));
        }

        private static DxfHatch HatchOf(PdfImportArea area, double dx, double dy)
        {
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");

            for (int i = 0; i < area.Rings.Count; i++)
            {
                List<PdfVertex> ring = area.Rings[i];
                hatch.AppendLoop(
                    new DxfHatchLoop(
                        i == 0 ? DxfHatchLoopTypes.External : DxfHatchLoopTypes.Default,
                        new GeoPolygonArc3(
                            ring.Select(v => new GeoPoint3(v.X + dx, v.Y + dy, 0.0)).ToArray(),
                            ring.Select(v => v.Bulge).ToArray(),
                            ring.Select(v => new GeoVector3(0.0, 0.0, 1.0)).ToArray(),
                            // As near as the rings are read: a bar 0.05 pt wide is 0.0007 units at scale 1.
                            new Tolerance(1E-6, 1E-6)
                        )
                    )
                );
            }

            return hatch;
        }

        #endregion
    }
}
