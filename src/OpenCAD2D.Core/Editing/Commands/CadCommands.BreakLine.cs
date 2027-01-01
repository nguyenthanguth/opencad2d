using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>BREAKLINE, the Express Tools command: a line with a break symbol in it.</summary>
    internal static partial class CadCommands
    {
        private const string BreakLineSizeKey = "breakline.size";
        private const string BreakLineExtensionKey = "breakline.extension";

        // The name AutoCAD shows for its own symbol; ours is a zigzag drawn here.
        private const string BreakLineOwnBlock = "BRKLINE.DWG";

        // The symbol in units of its width, along the line from -0.5 to 0.5: a zigzag of our own drawing.
        private static readonly GeoPoint2[] BreakSymbol =
        {
            new GeoPoint2(-0.5, 0.0),
            new GeoPoint2(-0.2, 0.75),
            new GeoPoint2(0.2, -0.75),
            new GeoPoint2(0.5, 0.0),
        };

        /// <summary>
        /// BREAKLINE: one polyline from a first to a second point, run past both by the extension, with a zigzag as wide as
        /// the size in it, size and extension times DIMSCALE, on the current layer and continuous. From (0, 0) to (100, 0)
        /// at a size of 10 and an extension of 2 it runs from (-2, 0) to (102, 0) with the zigzag from (45, 0) to (55, 0).
        /// Block takes a block of the drawing or a drawing file as the symbol instead: two points on the layer Defpoints
        /// say where it meets the line and the size is how far apart they come, times that number. What of it joins the two
        /// lines makes one polyline with them; the rest, a circle say, is grouped with it.
        /// </summary>
        private static IEnumerable<CadPrompt> BreakLine(CadCommandContext c)
        {
            string places = "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec));
            double size = c.Remembered(BreakLineSizeKey, 0.5);
            double extension = c.Remembered(BreakLineExtensionKey, c.Database.Dimexe);
            string block = c.Session.BreakLineBlock ?? BreakLineOwnBlock;
            c.Write(
                CadTexts.Format(
                    "cmd.break-line.block-size-extension",
                    block,
                    size.ToString(places, CultureInfo.InvariantCulture),
                    extension.ToString(places, CultureInfo.InvariantCulture)
                )
            );
            GeoPoint3 first;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.break-line.specify-first-point-for-breakline"),
                    null,
                    new[] { "Block", "Size", "Extension" }
                );

                if (c.Input.IsPoint)
                {
                    first = InputPoint3(c);
                    break;
                }

                if (c.Input.Is("Block"))
                {
                    foreach (CadPrompt prompt in AskBreakLineBlock(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                bool sizes = c.Input.Is("Size");

                if (!sizes && !c.Input.Is("Extension"))
                {
                    yield break;
                }

                double now = sizes ? size : extension;
                yield return CadPrompt.ForDistance(
                    sizes
                        ? CadTexts.Get("cmd.break-line.breakline-symbol-size")
                        : CadTexts.Get("cmd.break-line.breakline-extension-distance"),
                    defaultValue: now.ToString(places, CultureInfo.InvariantCulture)
                );

                if (c.Input.Kind == CadInputKind.Number && (c.Input.Number > 0.0 || !sizes && c.Input.Number == 0.0))
                {
                    now = c.Input.Number;
                    c.Remember(sizes ? BreakLineSizeKey : BreakLineExtensionKey, now);
                    size = sizes ? now : size;
                    extension = sizes ? extension : now;
                }
                else if (c.Input.Kind == CadInputKind.Number)
                {
                    c.Write(
                        sizes
                            ? CadTexts.Get("cmd.common.value-positive-nonzero")
                            : CadTexts.Get("cmd.break-line.value-must-be-positive-or-zero")
                    );
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }
            }

            double scale = c.Database.Dimscale > 0.0 ? c.Database.Dimscale : 1.0;
            double width = size * scale;
            var symbol = new BreakLineSymbol();

            // A block of the user's is read before the second point: the two points in it say how much room it takes.
            while (c.Session.BreakLineBlock != null && !TryBreakLineSymbol(c, c.Session.BreakLineBlock, symbol))
            {
                c.Write(CadTexts.Get("cmd.break-line.that-block-cannot-be-a-break"));

                foreach (CadPrompt prompt in AskBreakLineBlock(c))
                {
                    yield return prompt;
                }

                if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
                {
                    yield break;
                }
            }

            var start = new GeoPoint2(first.X, first.Y);
            GeoPoint2 end;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.break-line.specify-second-point-for-breakline"),
                    start
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                end = c.Input.Point;

                if (start.DistanceTo(end) > width + c.Session.Tolerance.EqualPoint)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.break-line.invalid-points-are-too-close-together"));
            }

            double length = start.DistanceTo(end);
            var along = new GeoVector2((end.X - start.X) / length, (end.Y - start.Y) / length);
            double at;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Prompt("cmd.break-line.specify-location-for-break-symbol", null, "<Midpoint>")
                );

                if (c.Input.IsNone)
                {
                    at = length / 2.0;
                    break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoVector2 off = c.Input.Point - start;
                at = off.X * along.X + off.Y * along.Y;

                if (at >= -c.Session.Tolerance.EqualPoint && at <= length + c.Session.Tolerance.EqualPoint)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.break-line.invalid-point-is-not-on-the"));
            }

            var line = new DxfPolyline { Elevation = first.Z };
            double past = extension * scale;

            if (c.Session.BreakLineBlock != null)
            {
                PlaceBreakLineSymbol(c, symbol, new BreakLinePlace(start, along, length, at, past, width, first.Z));
                yield break;
            }

            Vertex(-past, 0.0);

            foreach (GeoPoint2 corner in BreakSymbol)
            {
                Vertex(at + corner.X * width, corner.Y * width);
            }

            Vertex(length + past, 0.0);
            c.Apply(null, s =>
            {
                Current(c, line);
                line.Linetype = "Continuous";
                s.Append(c.Space, line);
            });

            // A point so far along the line and so far to its left.
            void Vertex(double x, double y) =>
                line.AddVertexAt(
                    line.NumberOfVertices,
                    new GeoPoint2(start.X + along.X * x - along.Y * y, start.Y + along.Y * x + along.X * y),
                    0.0,
                    0.0,
                    0.0
                );
        }

        // Where the symbol stands on the line: the first point, the direction, the length, how far along the symbol's
        // middle is, how far the line runs past its ends, the room between the block's two points and the height.
        private readonly struct BreakLinePlace
        {
            public BreakLinePlace(
                GeoPoint2 start,
                GeoVector2 along,
                double length,
                double at,
                double past,
                double width,
                double z
            )
            {
                Start = start;
                Along = along;
                Length = length;
                At = at;
                Past = past;
                Width = width;
                Z = z;
            }

            public GeoPoint2 Start { get; }
            public GeoVector2 Along { get; }
            public double Length { get; }
            public double At { get; }
            public double Past { get; }
            public double Width { get; }
            public double Z { get; }

            public GeoPoint3 Point(double x) => new GeoPoint3(Start.X + Along.X * x, Start.Y + Along.Y * x, Z);
        }

        // What a block of the user's holds: the pieces, polylines broken into lines and arcs, and its two points.
        private sealed class BreakLineSymbol
        {
            public readonly List<DxfEntity> Pieces = new List<DxfEntity>();
            public GeoPoint3 First;
            public GeoPoint3 Second;
        }

        private static IEnumerable<CadPrompt> AskBreakLineBlock(CadCommandContext c)
        {
            while (true)
            {
                string now = c.Session.BreakLineBlock ?? BreakLineOwnBlock;
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.break-line.block-or-drawing-file-for-the"), now)
                    .AllowingSpaces();

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim().Trim('"');

                if (typed.Length == 0)
                {
                    yield break;
                }

                int equals = typed.IndexOf('=');
                string name = equals > 0 ? typed.Substring(0, equals).Trim() : null;
                string file = equals > 0 ? typed.Substring(equals + 1).Trim().Trim('"') : typed;
                file = DrawingFileWithDefault(file.Length == 0 ? name : file);

                if (name == null && !TryFileStem(file, out name))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                    continue;
                }

                bool held = equals <= 0 && c.Database.BlockTable.Has(name);

                // Ours, unless the drawing or the search path has a symbol of that name.
                if (
                    !held
                    && equals <= 0
                    && string.Equals(file, BreakLineOwnBlock, StringComparison.OrdinalIgnoreCase)
                    && FindDrawingFile(c, file) == null
                )
                {
                    c.Session.BreakLineBlock = null;
                    yield break;
                }

                if (held)
                {
                    DxfBlockTableRecord record = c.Database.BlockTable[name];

                    if (record.IsLayout || record.IsAnonymous || record.IsFromExternalReference || record.IsDependent)
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                        c.Write(CadTexts.Get("cmd.break-line.an-external-reference-cannot-be-the"));
                        continue;
                    }

                    c.Session.BreakLineBlock = record.Name;
                    yield break;
                }

                string found = FindDrawingFile(c, file);
                string brought = null;

                if (found != null)
                {
                    foreach (CadPrompt prompt in BringInFile(c, found, name, false, n => brought = n, true))
                    {
                        yield return prompt;
                    }
                }

                if (brought != null && c.Database.BlockTable.Has(brought))
                {
                    c.Session.BreakLineBlock = c.Database.BlockTable[brought].Name;
                    yield break;
                }

                c.Write(CadTexts.Format("cmd.break-line.cannot-find-block", typed));
            }
        }

        // The pieces and the two Defpoints points of a block, its base point at (0, 0); false where it has not two apart.
        private static bool TryBreakLineSymbol(CadCommandContext c, string name, BreakLineSymbol symbol)
        {
            symbol.Pieces.Clear();

            if (!c.Database.BlockTable.Has(name))
            {
                return false;
            }

            var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var reference = new DxfBlockReference(new GeoPoint3(0.0, 0.0, 0.0), c.Database.BlockTable[name]);
            var points = new List<GeoPoint3>();

            foreach (DxfEntity piece in TryExplodePieces(c, reference, styles) ?? Array.Empty<DxfEntity>())
            {
                if (
                    piece is DxfDBPoint point
                    && string.Equals(point.Layer, "Defpoints", StringComparison.OrdinalIgnoreCase)
                )
                {
                    points.Add(point.Position);
                }
                else if (
                    (piece is DxfPolyline || piece is DxfPolyline2d)
                    && TryExplodePieces(c, piece, styles) is IReadOnlyList<DxfEntity> parts
                )
                {
                    symbol.Pieces.AddRange(parts);
                }
                else
                {
                    symbol.Pieces.Add(piece);
                }
            }

            if (points.Count != 2 || points[0].DistanceTo(points[1]) <= c.Session.Tolerance.EqualPoint)
            {
                return false;
            }

            symbol.First = points[0];
            symbol.Second = points[1];
            return true;
        }

        // The block's pieces moved, turned and scaled so that its two points lie on the line, the two lines up to them, and
        // what meets end to end joined into one polyline from the first end, as PEDIT Join does; the rest grouped with it.
        private static void PlaceBreakLineSymbol(CadCommandContext c, BreakLineSymbol symbol, BreakLinePlace place)
        {
            GeoPoint3 a = symbol.First;
            GeoPoint3 b = symbol.Second;
            double apart = a.DistanceTo(b);
            var middle = new GeoVector3((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0, (a.Z + b.Z) / 2.0);
            double turn = Math.Atan2(place.Along.Y, place.Along.X) - Math.Atan2(b.Y - a.Y, b.X - a.X);
            GeoPoint3 at = place.Point(place.At);
            GeoTransform3 placing =
                GeoTransform3.Translation(new GeoVector3(at.X, at.Y, at.Z))
                * GeoTransform3.RotationZ(turn)
                * GeoTransform3.Scaling(place.Width / apart)
                * GeoTransform3.Translation(new GeoVector3(-middle.X, -middle.Y, -middle.Z));

            foreach (DxfEntity piece in symbol.Pieces)
            {
                piece.TransformBy(placing);
            }

            var seed = new DxfPolyline { Elevation = place.Z };
            AddEnd(seed, place.Point(-place.Past), place.Point(place.At - place.Width / 2.0));
            var last = new DxfLine(place.Point(place.At + place.Width / 2.0), place.Point(place.Length + place.Past));
            var made = new List<DxfEntity> { seed };
            var written = new List<DxfEntity> { seed, last };
            written.AddRange(symbol.Pieces);
            c.Apply(null, s =>
            {
                Current(c, seed);
                Current(c, last);
                seed.Linetype = "Continuous";
                last.Linetype = "Continuous";

                var others = new List<DxfEntity> { last };
                others.AddRange(symbol.Pieces);
                var taken = new HashSet<int>(seed.JoinEntities(others));

                foreach (DxfEntity entity in written)
                {
                    int i = others.IndexOf(entity);

                    if (i >= 0 && taken.Contains(i))
                    {
                        continue;
                    }

                    s.Append(c.Space, entity);

                    if (i >= 0)
                    {
                        made.Add(entity);
                    }
                }
            });

            if (made.Count > 1)
            {
                MakeGroup(c, null, "BREAKLINE", made.Select(e => e.Handle).ToList(), announce: false);
            }

            static void AddEnd(DxfPolyline line, GeoPoint3 from, GeoPoint3 to)
            {
                line.AddVertexAt(0, new GeoPoint2(from.X, from.Y), 0.0, 0.0, 0.0);
                line.AddVertexAt(1, new GeoPoint2(to.X, to.Y), 0.0, 0.0, 0.0);
            }
        }
    }
}
