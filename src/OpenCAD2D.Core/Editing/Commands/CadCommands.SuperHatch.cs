using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>SUPERHATCH, the Express Tools command: a block, xref, image or wipeout laid over the areas picked.</summary>
    internal static partial class CadCommands
    {
        private const string SuperHatchTypeKey = "superhatch.type";
        private static readonly string[] SuperHatchTypes = { "Image", "Block", "Xref", "Wipeout", "Select" };

        // How far a slit into an island is opened, as AutoCAD opens those of an inverted clip.
        private const double SuperHatchSlit = 4E-5;

        /// <summary>
        /// SUPERHATCH: a block, xref or image placed once, a window round it that says how far apart its copies stand, and
        /// points inside closed areas; copies are laid in rows and columns over each area, those on its edge clipped by XCLIP
        /// or IMAGECLIP, the one placed erased and the rest grouped. Wipeout covers each area with a wipeout. A block 10 by 10
        /// with a window 10 by 10 fills a square 100 by 100 from its corner with 100 copies, none clipped.
        /// </summary>
        private static IEnumerable<CadPrompt> SuperHatch(CadCommandContext c)
        {
            int type = (int)c.Remembered(SuperHatchTypeKey, 0.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.super-hatch.enter-pattern-type"),
                SuperHatchTypes,
                SuperHatchTypes[type]
            );
            int chosen = Chosen(c, SuperHatchTypes, type);

            if (chosen < 0)
            {
                yield break;
            }

            c.Remember(SuperHatchTypeKey, chosen);
            string kind = SuperHatchTypes[chosen];
            var placed = new Ref<string>();

            if (kind != "Wipeout")
            {
                var wipeout = new Ref<bool>();

                foreach (CadPrompt prompt in SuperHatchPlace(c, kind, placed, wipeout))
                {
                    yield return prompt;
                }

                if (wipeout.Value)
                {
                    kind = "Wipeout";
                }
                else if (placed.Value == null)
                {
                    yield break;
                }
            }

            var window = new Ref<SuperHatchWindow>();

            if (placed.Value != null)
            {
                foreach (CadPrompt prompt in AskSuperHatchWindow(c, placed.Value, window))
                {
                    yield return prompt;
                }

                if (window.Value == null)
                {
                    yield break;
                }
            }

            var areas = new List<List<List<GeoPoint2>>>();
            var picked = new List<IReadOnlyList<CadBoundaryLoop>>();
            c.Write(CadTexts.Get("cmd.super-hatch.boundaries-are-looked-for-among-the"));

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.super-hatch.specify-internal-point"))
                    .ReturningOnEscape();

                if (c.Input.IsEscape)
                {
                    EraseSuperHatchPlaced(c, placed.Value);
                    yield break;
                }

                if (!c.Input.IsPoint)
                {
                    break;
                }

                // The one placed is out of sight while the areas are looked for, as AutoCAD hides it.
                IReadOnlyList<CadBoundaryLoop> found;

                using (c.LongWork(CadTexts.Get("cmd.super-hatch.hatching")))
                {
                    found = CadBoundaryFinder.Find(
                        c.Document,
                        c.Space,
                        c.Input.Point,
                        c.Session.Tolerance,
                        c.Session.WorkView?.VisibleBox,
                        placed.Value == null
                            ? null
                            : new HashSet<string>(
                                c.Space.Block.Select(e => e.Handle).Where(h => h != placed.Value),
                                StringComparer.Ordinal
                            ),
                        0.0,
                        0.0,
                        includeText: false,
                        climb: ClimbAllowed(c.Session)
                    );
                }

                if (found == null)
                {
                    c.Write(CadTexts.Get("cmd.super-hatch.valid-hatch-boundary-not-found"));
                }
                else if (Specified(picked, found[0], c.Session.Tolerance))
                {
                    c.Write(CadTexts.Get("cmd.super-hatch.this-area-has-already-been-specified"));
                }
                else
                {
                    picked.Add(found);
                    areas.AddRange(AreasOf(found));
                }
            }

            if (!c.Input.IsNone)
            {
                yield break;
            }

            if (areas.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.super-hatch.no-area-was-picked-nothing-is"));
                EraseSuperHatchPlaced(c, placed.Value);
                yield break;
            }

            var made = new List<string>();

            if (kind == "Wipeout")
            {
                SuperHatchWipeouts(c, areas, made);
            }
            else
            {
                // Counted before any is listed: a tile 10 by 10 on a square 100 000 wide is a hundred million copies.
                double cells = SuperHatchCells(window.Value, areas);

                if (cells > CadAssocArray.MostItems)
                {
                    c.Write(CadTexts.Get("cmd.super-hatch.request-rejected"));
                    c.Write(
                        CadTexts.Plural(
                            "cmd.super-hatch.this-would-create-approximately-copies",
                            (long)Math.Min(cells, 1e15),
                            cells.ToString("F0", CultureInfo.InvariantCulture)
                        )
                    );
                    c.Write(
                        CadTexts.Plural(
                            "cmd.super-hatch.exceeding-the-limit-of-objects-imposed",
                            CadAssocArray.MostItems
                        )
                    );
                    c.Write(CadTexts.Get("cmd.super-hatch.by-the-maxarray-setting"));
                    EraseSuperHatchPlaced(c, placed.Value);
                    yield break;
                }

                // AutoCAD asks before a tile small against its areas is laid over them all.
                if (window.Value.Dx + window.Value.Dy < 0.04 * 2.0 * Span(areas))
                {
                    c.Write(CadTexts.Get("cmd.super-hatch.the-copies-are-very-small-beside"));
                    yield return CadPrompt
                        .ForKeyword(CadTexts.Get("cmd.super-hatch.lay-them-all"), new[] { "Yes", "No" }, "Yes")
                        .ReturningOnEscape();

                    if (!c.Input.IsNone && !c.Input.Is("Yes"))
                    {
                        c.Write(CadTexts.Get("cmd.super-hatch.nothing-hatched"));
                        EraseSuperHatchPlaced(c, placed.Value);
                        yield break;
                    }
                }

                List<SuperHatchTile> tiles = SuperHatchTiles(c, window.Value, areas);
                SuperHatchCopies(c, placed.Value, window.Value, tiles, made);
                EraseSuperHatchPlaced(c, placed.Value);
            }

            if (made.Count > 0)
            {
                MakeGroup(c, null, "Superhatch", made, announce: false);
            }

            c.Write(CadTexts.Get("cmd.super-hatch.done"));
        }

        // The frame the copies are laid in: its origin where the object placed stands, turned as it is, the block's extents in
        // it, and the window that says how far apart the copies stand.
        private sealed class SuperHatchWindow
        {
            public GeoPoint2 Origin;
            public double Angle;
            public double MinX;
            public double MinY;
            public double MaxX;
            public double MaxY;
            public double Dx;
            public double Dy;

            public GeoPoint2 ToFrame(GeoPoint2 world)
            {
                double x = world.X - Origin.X;
                double y = world.Y - Origin.Y;
                return new GeoPoint2(
                    x * Math.Cos(Angle) + y * Math.Sin(Angle),
                    y * Math.Cos(Angle) - x * Math.Sin(Angle)
                );
            }

            public GeoPoint2 ToWorld(double x, double y) =>
                new GeoPoint2(
                    Origin.X + x * Math.Cos(Angle) - y * Math.Sin(Angle),
                    Origin.Y + x * Math.Sin(Angle) + y * Math.Cos(Angle)
                );
        }

        // One copy: how far it stands from the object placed, in the frame, and the area's polygon that clips it, null for none.
        private readonly struct SuperHatchTile
        {
            public SuperHatchTile(double x, double y, List<GeoPoint2> clip)
            {
                X = x;
                Y = y;
                Clip = clip;
            }

            public double X { get; }
            public double Y { get; }
            public List<GeoPoint2> Clip { get; }
        }

        // Places the block, xref or image, or takes a copy of one selected; its handle left in the result.
        private static IEnumerable<CadPrompt> SuperHatchPlace(
            CadCommandContext c,
            string kind,
            Ref<string> result,
            Ref<bool> wipeout
        )
        {
            while (result.Value == null)
            {
                var before = new HashSet<string>(c.Space.Block.Select(e => e.Handle), StringComparer.Ordinal);

                if (kind == "Select")
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.super-hatch.select-an-image-a-wipeout-or"));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                    // A wipeout selected says only that the areas are covered by wipeouts.
                    if (picked is DxfWipeout)
                    {
                        wipeout.Value = true;
                        yield break;
                    }

                    if (!(picked is DxfBlockReference || picked is DxfRasterImage))
                    {
                        continue;
                    }

                    CadEditPlan plan = CadEdits.Transform(new[] { picked.Handle }, GeoTransform3.Identity, true);
                    c.Apply(null, plan.Write);
                    string copy = plan.Made.FirstOrDefault();

                    if (copy != null)
                    {
                        c.Apply(Reshaped(new[] { copy }), s =>
                        {
                            DxfEntity made = s.Document.FindEntity(copy);

                            if (made is DxfBlockReference reference)
                            {
                                reference.RemoveClip();
                            }
                            else if (made is DxfRasterImage image)
                            {
                                image.SetClipBoundaryToWholeImage();
                            }
                        });
                        result.Value = copy;
                    }

                    yield break;
                }

                IEnumerable<CadPrompt> asking =
                    kind == "Block" ? InsertTyped(c)
                    : kind == "Xref" ? AttachTyped(c, false)
                    : ImageAttachTyped(c);

                foreach (CadPrompt prompt in asking)
                {
                    yield return prompt;
                }

                DxfEntity placed = c.Space.Block.LastOrDefault(e =>
                    !before.Contains(e.Handle) && (e is DxfBlockReference || e is DxfRasterImage)
                );

                if (placed == null)
                {
                    yield break;
                }

                string handle = placed.Handle;
                yield return CadPrompt
                    .ForKeyword(
                        kind == "Block" ? CadTexts.Get("cmd.super-hatch.keep-the-block-placed-here")
                            : kind == "Xref" ? CadTexts.Get("cmd.super-hatch.keep-the-xref-placed-here")
                            : CadTexts.Get("cmd.super-hatch.keep-the-image-placed-here"),
                        new[] { "Yes", "No" },
                        "Yes"
                    )
                    .ReturningOnEscape();

                if (c.Input.Is("No") || c.Input.IsEscape)
                {
                    EraseSuperHatchPlaced(c, handle);

                    if (c.Input.IsEscape)
                    {
                        yield break;
                    }
                }
                else if (c.Input.IsNone || c.Input.Is("Yes"))
                {
                    result.Value = handle;
                }
                else
                {
                    yield break;
                }
            }
        }

        // The window round the object placed: its extents, or two corners that hold them.
        private static IEnumerable<CadPrompt> AskSuperHatchWindow(
            CadCommandContext c,
            string handle,
            Ref<SuperHatchWindow> result
        )
        {
            SuperHatchWindow window = SuperHatchFrame(c, handle);

            if (window == null)
            {
                c.Write(CadTexts.Get("cmd.super-hatch.the-object-placed-has-no-extents"));
                yield break;
            }

            bool picture = c.Document.FindEntity(handle) is DxfRasterImage;
            c.Write(
                picture
                    ? CadTexts.Get("cmd.super-hatch.pick-a-window-round-the-image")
                    : CadTexts.Get("cmd.super-hatch.pick-a-window-round-the-block")
            );

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        picture
                            ? CadTexts.Prompt("cmd.super-hatch.specify-image-first-corner", null, "<extents>")
                            : CadTexts.Prompt("cmd.super-hatch.specify-block-first-corner", null, "<extents>"),
                        null,
                        new[] { "Extents" }
                    )
                    .ReturningOnEscape();

                if (c.Input.IsEscape)
                {
                    EraseSuperHatchPlaced(c, handle);
                    yield break;
                }

                if (c.Input.IsNone || c.Input.Is("Extents"))
                {
                    break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 first = c.Input.Point;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.super-hatch.other-corner"), first)
                    .ReturningOnEscape();

                if (c.Input.IsEscape)
                {
                    EraseSuperHatchPlaced(c, handle);
                    yield break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 a = window.ToFrame(first);
                GeoPoint2 b = window.ToFrame(c.Input.Point);
                double minX = Math.Min(a.X, b.X);
                double minY = Math.Min(a.Y, b.Y);
                double maxX = Math.Max(a.X, b.X);
                double maxY = Math.Max(a.Y, b.Y);
                double same = c.Session.Tolerance.EqualPoint;

                if (
                    minX > window.MinX + same
                    || minY > window.MinY + same
                    || maxX < window.MaxX - same
                    || maxY < window.MaxY - same
                )
                {
                    c.Write(
                        picture
                            ? CadTexts.Get("cmd.super-hatch.invalid-the-window-has-to-hold-image")
                            : CadTexts.Get("cmd.super-hatch.invalid-the-window-has-to-hold-block")
                    );
                    continue;
                }

                window.Dx = maxX - minX;
                window.Dy = maxY - minY;
                break;
            }

            if (window.Dx <= c.Session.Tolerance.EqualPoint || window.Dy <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.super-hatch.invalid-the-window-has-no-width"));
                yield break;
            }

            result.Value = window;
        }

        // The frame of the object placed and its extents there: a reference is measured turned back to nought, an image by its
        // own two sides.
        private static SuperHatchWindow SuperHatchFrame(CadCommandContext c, string handle)
        {
            DxfEntity placed = c.Document.FindEntity(handle);
            var window = new SuperHatchWindow();

            if (placed is DxfRasterImage image)
            {
                // Pixels are counted from the centre of the top left one, so the image's edges are half a pixel out.
                GeoTransform3 pixels = image.PixelToModelTransform;
                double right = image.ImageWidth - 0.5;
                double bottom = image.ImageHeight - 0.5;
                GeoPoint3 o = pixels.Transform(new GeoPoint3(-0.5, bottom, 0.0));
                GeoPoint3 x = pixels.Transform(new GeoPoint3(right, bottom, 0.0));
                GeoPoint3 y = pixels.Transform(new GeoPoint3(-0.5, -0.5, 0.0));
                GeoPoint3 p = image.Position;
                window.Origin = new GeoPoint2(p.X, p.Y);
                window.Angle = Math.Atan2(x.Y - o.Y, x.X - o.X);
                var corners = new[] { o, x, y, x + (y - o) }
                    .Select(q => window.ToFrame(new GeoPoint2(q.X, q.Y)))
                    .ToList();
                window.MinX = corners.Min(q => q.X);
                window.MinY = corners.Min(q => q.Y);
                window.MaxX = corners.Max(q => q.X);
                window.MaxY = corners.Max(q => q.Y);
            }
            else
            {
                var reference = (DxfBlockReference)placed;
                window.Origin = new GeoPoint2(reference.Position.X, reference.Position.Y);
                window.Angle = reference.Rotation;
                SuperHatchTurn(c, handle, window, -window.Angle);
                DisplayBox shown = CadZoom.ObjectsBox(c.Document, c.Document.WorkingSpace, new[] { handle });
                SuperHatchTurn(c, handle, window, window.Angle);

                if (shown.IsEmpty)
                {
                    return null;
                }

                window.MinX = shown.MinX - window.Origin.X;
                window.MinY = shown.MinY - window.Origin.Y;
                window.MaxX = shown.MaxX - window.Origin.X;
                window.MaxY = shown.MaxY - window.Origin.Y;
            }

            window.Dx = window.MaxX - window.MinX;
            window.Dy = window.MaxY - window.MinY;
            return window;
        }

        private static void SuperHatchTurn(CadCommandContext c, string handle, SuperHatchWindow window, double angle)
        {
            if (Math.Abs(angle) <= 1E-12)
            {
                return;
            }

            c.Apply(Reshaped(new[] { handle }), s =>
                s.Document.FindEntity(handle)
                    .TransformBy(
                        GeoTransform3.RotationAxis(
                            new GeoPoint3(window.Origin.X, window.Origin.Y, 0.0),
                            new GeoVector3(0.0, 0.0, 1.0),
                            angle
                        )
                    )
            );
        }

        // The loops of one pick as areas, each an outer ring and its holes: an island in an island is an area again.
        private static IEnumerable<List<List<GeoPoint2>>> AreasOf(IReadOnlyList<CadBoundaryLoop> loops)
        {
            foreach (CadBoundaryLoop outer in loops.Where(l => l.Depth % 2 == 0))
            {
                var area = new List<List<GeoPoint2>> { outer.Outline.ToList() };
                area.AddRange(
                    loops
                        .Where(l => l.Depth == outer.Depth + 1 && outer.Contains(l.Outline[0]))
                        .Select(l => l.Outline.ToList())
                );

                foreach (List<GeoPoint2> ring in area)
                {
                    if (ring.Count > 1 && ring[0].DistanceTo(ring[ring.Count - 1]) <= 1E-9)
                    {
                        ring.RemoveAt(ring.Count - 1);
                    }
                }

                yield return area;
            }
        }

        private static double Span(List<List<List<GeoPoint2>>> areas)
        {
            List<GeoPoint2> all = areas.SelectMany(a => a[0]).ToList();
            double x = all.Max(p => p.X) - all.Min(p => p.X);
            double y = all.Max(p => p.Y) - all.Min(p => p.Y);
            return Math.Sqrt(x * x + y * y);
        }

        // How many cells the boxes of the areas take; a double, for a tile may be any size beside them.
        private static double SuperHatchCells(SuperHatchWindow window, List<List<List<GeoPoint2>>> areas)
        {
            double cells = 0.0;

            foreach (List<List<GeoPoint2>> area in areas)
            {
                List<GeoPoint2> ring = area[0].Select(window.ToFrame).ToList();
                double columns = Math.Ceiling((ring.Max(p => p.X) - ring.Min(p => p.X)) / window.Dx - 1E-9);
                double rows = Math.Ceiling((ring.Max(p => p.Y) - ring.Min(p => p.Y)) / window.Dy - 1E-9);
                cells += columns * rows;
            }

            return cells;
        }

        // Every copy of each area: one whose extents an edge of the area passes through is clipped by it, one wholly inside is
        // not, and one outside is not laid.
        private static List<SuperHatchTile> SuperHatchTiles(
            CadCommandContext c,
            SuperHatchWindow window,
            List<List<List<GeoPoint2>>> areas
        )
        {
            var tiles = new List<SuperHatchTile>();
            double same = c.Session.Tolerance.EqualPoint;

            foreach (List<List<GeoPoint2>> area in areas)
            {
                List<List<GeoPoint2>> rings = area.Select(r => r.Select(window.ToFrame).ToList()).ToList();
                List<GeoPoint2> clip = Bridged(area);
                double minX = rings[0].Min(p => p.X);
                double minY = rings[0].Min(p => p.Y);
                double maxX = rings[0].Max(p => p.X);
                double maxY = rings[0].Max(p => p.Y);
                int firstColumn = (int)Math.Floor((minX - window.MaxX + same) / window.Dx) + 1;
                int lastColumn = (int)Math.Ceiling((maxX - window.MinX - same) / window.Dx) - 1;
                int firstRow = (int)Math.Floor((minY - window.MaxY + same) / window.Dy) + 1;
                int lastRow = (int)Math.Ceiling((maxY - window.MinY - same) / window.Dy) - 1;

                for (int row = firstRow; row <= lastRow; row++)
                {
                    for (int column = firstColumn; column <= lastColumn; column++)
                    {
                        double x = column * window.Dx;
                        double y = row * window.Dy;
                        double left = window.MinX + x + same;
                        double bottom = window.MinY + y + same;
                        double right = window.MaxX + x - same;
                        double top = window.MaxY + y - same;

                        if (rings.Any(r => EdgePasses(r, left, bottom, right, top)))
                        {
                            tiles.Add(new SuperHatchTile(x, y, clip));
                        }
                        else if (InArea(rings, new GeoPoint2((left + right) / 2.0, (bottom + top) / 2.0)))
                        {
                            tiles.Add(new SuperHatchTile(x, y, null));
                        }
                    }
                }
            }

            return tiles;
        }

        // Whether an edge of a ring goes through the inside of a box, by Liang and Barsky's cut of the edge to the box.
        private static bool EdgePasses(List<GeoPoint2> ring, double left, double bottom, double right, double top)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                GeoPoint2 a = ring[i];
                GeoPoint2 b = ring[(i + 1) % ring.Count];
                double enter = 0.0;
                double leave = 1.0;

                if (
                    Cut(a.X - b.X, a.X - left, ref enter, ref leave)
                    && Cut(b.X - a.X, right - a.X, ref enter, ref leave)
                    && Cut(a.Y - b.Y, a.Y - bottom, ref enter, ref leave)
                    && Cut(b.Y - a.Y, top - a.Y, ref enter, ref leave)
                    && leave > enter
                )
                {
                    return true;
                }
            }

            return false;

            static bool Cut(double direction, double room, ref double enter, ref double leave)
            {
                if (Math.Abs(direction) <= 1E-12)
                {
                    return room >= 0.0;
                }

                double at = room / direction;

                if (direction < 0.0)
                {
                    enter = Math.Max(enter, at);
                }
                else
                {
                    leave = Math.Min(leave, at);
                }

                return enter <= leave;
            }
        }

        // Even-odd over the outer ring and the holes.
        private static bool InArea(List<List<GeoPoint2>> rings, GeoPoint2 point) =>
            rings.Count(r => CadBoundaryFinder.Inside(r, point)) % 2 == 1;

        // One polygon of an area with holes: each hole walked the other way round and joined to the ring by a slit, at the
        // nearest pair of corners that no edge stands between.
        private static List<GeoPoint2> Bridged(List<List<GeoPoint2>> area)
        {
            var ring = new List<GeoPoint2>(area[0]);
            var holes = area.Skip(1).OrderByDescending(h => h.Max(p => p.X)).ThenByDescending(h => h.Max(p => p.Y));

            foreach (List<GeoPoint2> each in holes.ToList())
            {
                var hole = new List<GeoPoint2>(each);

                if (Math.Sign(TwiceArea(hole)) == Math.Sign(TwiceArea(ring)))
                {
                    hole.Reverse();
                }

                var pairs = ring.SelectMany((p, i) => hole.Select((q, j) => (I: i, J: j, D: p.DistanceTo(q))))
                    .OrderBy(x => x.D)
                    .ThenBy(x => x.I)
                    .ThenBy(x => x.J);
                (int I, int J, double D) best = pairs.FirstOrDefault(x =>
                    !Crosses(ring, ring[x.I], hole[x.J]) && !Crosses(hole, ring[x.I], hole[x.J])
                );
                GeoPoint2 from = ring[best.I];
                GeoPoint2 to = hole[best.J];
                double length = Math.Max(from.DistanceTo(to), 1E-12);
                // The way back runs beside the way out, on the side the ring goes on from, so the two do not cross.
                double open = Math.Sign(TwiceArea(ring)) * SuperHatchSlit / length;
                var side = new GeoVector2((to.Y - from.Y) * open, -(to.X - from.X) * open);
                var joined = new List<GeoPoint2>(ring.Count + hole.Count + 2);
                joined.AddRange(ring.Take(best.I + 1));
                joined.AddRange(hole.Skip(best.J));
                joined.AddRange(hole.Take(best.J));
                joined.Add(to + side);
                joined.Add(from + side);
                joined.AddRange(ring.Skip(best.I + 1));
                ring = joined;
            }

            return ring;
        }

        private static double TwiceArea(List<GeoPoint2> ring)
        {
            double sum = 0.0;

            for (int i = 0; i < ring.Count; i++)
            {
                GeoPoint2 a = ring[i];
                GeoPoint2 b = ring[(i + 1) % ring.Count];
                sum += a.X * b.Y - b.X * a.Y;
            }

            return sum;
        }

        // Whether an edge of the ring properly crosses the segment.
        private static bool Crosses(List<GeoPoint2> ring, GeoPoint2 a, GeoPoint2 b)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                GeoPoint2 c = ring[i];
                GeoPoint2 d = ring[(i + 1) % ring.Count];

                if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0)
                {
                    return true;
                }
            }

            return false;

            static int Side(GeoPoint2 p, GeoPoint2 q, GeoPoint2 r)
            {
                double turn = (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
                return turn > 1E-9 ? 1
                    : turn < -1E-9 ? -1
                    : 0;
            }
        }

        // The copies of the object placed, each moved, then clipped where its area cuts it.
        private static void SuperHatchCopies(
            CadCommandContext c,
            string handle,
            SuperHatchWindow window,
            List<SuperHatchTile> tiles,
            List<string> made
        )
        {
            if (tiles.Count == 0)
            {
                return;
            }

            var plans = new List<CadEditPlan>(tiles.Count);

            foreach (SuperHatchTile tile in tiles)
            {
                GeoPoint2 to = window.ToWorld(tile.X, tile.Y);
                plans.Add(
                    CadEdits.Transform(
                        new[] { handle },
                        GeoTransform3.Translation(new GeoVector3(to.X - window.Origin.X, to.Y - window.Origin.Y, 0.0)),
                        true
                    )
                );
            }

            c.Apply(null, s =>
            {
                foreach (CadEditPlan plan in plans)
                {
                    plan.Write(s);
                }
            });

            var clipped = new List<KeyValuePair<string, List<GeoPoint2>>>();

            for (int i = 0; i < plans.Count; i++)
            {
                string copy = plans[i].Made.FirstOrDefault();

                if (copy == null)
                {
                    continue;
                }

                made.Add(copy);

                if (tiles[i].Clip != null)
                {
                    clipped.Add(new KeyValuePair<string, List<GeoPoint2>>(copy, tiles[i].Clip));
                }
            }

            if (clipped.Count == 0)
            {
                return;
            }

            var gone = new List<string>();
            c.Apply(Reshaped(clipped.Select(p => p.Key).ToArray()), s =>
            {
                foreach (KeyValuePair<string, List<GeoPoint2>> pair in clipped)
                {
                    DxfEntity copy = s.Document.FindEntity(pair.Key);

                    if (copy is DxfBlockReference reference)
                    {
                        reference.ClipToBy(pair.Value, GeoTransform3.Identity, s.Document.XrefBaseOf(reference));
                    }
                    else if (copy is DxfRasterImage image && !ClipSuperHatchImage(c, image, pair.Value))
                    {
                        copy.Erase();
                        gone.Add(pair.Key);
                    }
                }
            });
            made.RemoveAll(gone.Contains);
        }

        // IMAGECLIP of an image by a polygon of the world; false where the image shows nothing inside it.
        private static bool ClipSuperHatchImage(CadCommandContext c, DxfRasterImage image, List<GeoPoint2> outline)
        {
            GeoTransform3 toPixels = image.PixelToModelTransform.Inverse(c.Session.Tolerance);
            List<GeoPoint2> pixels = ClipPolygonToImage(
                outline
                    .Select(p => toPixels.Transform(new GeoPoint3(p.X, p.Y, 0.0)))
                    .Select(p => new GeoPoint2(p.X, p.Y))
                    .ToList(),
                image.ImageWidth,
                image.ImageHeight
            );

            if (pixels.Count < 3)
            {
                return false;
            }

            pixels.Add(pixels[0]);
            image.SetClipBoundary(DxfClipBoundaryType.Poly, pixels);
            image.IsClipped = true;
            return true;
        }

        private static void SuperHatchWipeouts(
            CadCommandContext c,
            List<List<List<GeoPoint2>>> areas,
            List<string> made
        )
        {
            var wipeouts = new List<DxfWipeout>();

            foreach (List<List<GeoPoint2>> area in areas)
            {
                if (WipeoutOf(Bridged(area), c.Database.Elevation) is DxfWipeout wipeout)
                {
                    wipeouts.Add(wipeout);
                }
            }

            c.Apply(null, s =>
            {
                foreach (DxfWipeout wipeout in wipeouts)
                {
                    Current(c, wipeout);
                    s.Append(c.Space, wipeout);
                }
            });
            made.AddRange(wipeouts.Select(w => w.Handle));
        }

        private static void EraseSuperHatchPlaced(CadCommandContext c, string handle)
        {
            if (handle != null && c.Document.FindEntity(handle) is DxfEntity placed)
            {
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) }, s => placed.Erase());
            }
        }
    }
}
