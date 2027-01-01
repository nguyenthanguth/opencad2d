using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>A vertex of a thing PDFIMPORT makes, in the drawing, with the bulge of the segment it starts.</summary>
    internal struct PdfVertex
    {
        public PdfVertex(double x, double y, double bulge = 0.0)
        {
            X = x;
            Y = y;
            Bulge = bulge;
        }

        public double X;
        public double Y;
        public double Bulge;
    }

    /// <summary>A thing PDFIMPORT makes, in the drawing, before it is an object.</summary>
    internal abstract class PdfImportThing
    {
        /// <summary>Gets or sets the PDF's layer it is on; null where it is on none.</summary>
        public string Layer { get; set; }

        public int Rgb { get; set; }
    }

    /// <summary>A polyline, open or closed; <see cref="Dash"/> above 0 is the longest dash of the linetype inferred for it.</summary>
    internal sealed class PdfImportPath : PdfImportThing
    {
        public List<PdfVertex> Vertices { get; set; }

        public bool Closed { get; set; }

        /// <summary>Gets or sets the width of the line in page points.</summary>
        public double Width { get; set; }

        public double Dash { get; set; }
    }

    /// <summary>A circle, or an arc from <see cref="Start"/> counter-clockwise to <see cref="End"/>.</summary>
    internal sealed class PdfImportRound : PdfImportThing
    {
        public double X { get; set; }

        public double Y { get; set; }

        public double Radius { get; set; }

        public bool IsCircle { get; set; }

        public double Start { get; set; }

        public double End { get; set; }

        public double Width { get; set; }
    }

    /// <summary>A cubic curve that is no arc: a spline of four control points.</summary>
    internal sealed class PdfImportCurve : PdfImportThing
    {
        public PdfVertex[] Points { get; set; }

        public double Width { get; set; }
    }

    /// <summary>A filled area: its outer ring and the holes in it.</summary>
    internal sealed class PdfImportArea : PdfImportThing
    {
        /// <summary>Gets or sets the line width of the page where it was filled, in page points.</summary>
        public double Width { get; set; }

        public List<List<PdfVertex>> Rings { get; } = new List<List<PdfVertex>>();
    }

    /// <summary>One run of letters of a text, along its baseline from the text's start, in the drawing's units.</summary>
    internal struct PdfImportRun
    {
        public string Text;
        public double At;
        public double Width;
    }

    /// <summary>The words of one line: written as one MTEXT.</summary>
    internal sealed class PdfImportWords : PdfImportThing
    {
        /// <summary>Gets or sets where the baseline of the first word starts.</summary>
        public double X { get; set; }

        public double Y { get; set; }

        public double Rotation { get; set; }

        /// <summary>Gets or sets the size of the em, in the drawing's units.</summary>
        public double Size { get; set; }

        /// <summary>Gets or sets the font's name as the PDF gives it.</summary>
        public string Font { get; set; }

        /// <summary>Gets or sets the family the reader takes the font for.</summary>
        public string Family { get; set; }

        public List<PdfImportRun> Runs { get; } = new List<PdfImportRun>();
    }

    /// <summary>A picture: the corner of its lower left pixel, and the sides of the whole of it.</summary>
    internal sealed class PdfImportPicture : PdfImportThing
    {
        public double X { get; set; }

        public double Y { get; set; }

        public double Ux { get; set; }

        public double Uy { get; set; }

        public double Vx { get; set; }

        public double Vy { get; set; }

        public byte[] Bytes { get; set; }

        /// <summary>Gets or sets the line width of the page where it was painted, in page points.</summary>
        public double Width { get; set; }
    }

    /// <summary>
    /// A page of a PDF turned into the things of a drawing, as AutoCAD 2021's PDFIMPORT makes them: every path a polyline, a
    /// curve that is an arc or a circle within 0.01 mm as one and any other as a spline, paths of one colour and width that
    /// meet joined, fills as areas, words of one line as one text. It reads and computes only, so it runs off the window's
    /// thread; the drawing is written from what it gives.
    /// </summary>
    internal sealed partial class PdfImport
    {
        // 0.01 mm in points: how far from a circle a curve may lie and still be an arc.
        private const double ArcPoints = 0.01 * 72.0 / 25.4;

        // A small circle drawn as four cubic curves lies off the circle by 0.027 % of its radius.
        private const double ArcShare = 3E-4;

        private const double TwoPi = 2.0 * Math.PI;

        // Beyond this a coordinate of a drawing is nonsense, and arithmetic on it overflows.
        private const double Farthest = 1E15;

        private readonly List<PdfImportThing> _things = new List<PdfImportThing>();
        private CancellationToken _stop;

        /// <summary>Gets or sets the matrix that takes page points to the drawing: x' = A x + C y + E, y' = B x + D y + F.</summary>
        public double A { get; set; } = 1.0;

        public double B { get; set; }

        public double C { get; set; }

        public double D { get; set; } = 1.0;

        public double E { get; set; }

        public double F { get; set; }

        public PdfImportSettings Settings { get; set; } = new PdfImportSettings();

        /// <summary>Gets or sets which layers of the PDF are on; null takes the state the PDF opens with.</summary>
        public Func<PdfLayer, bool> IsOn { get; set; }

        /// <summary>Gets or sets the clip of an underlay, a ring of x and y in turn in page points; null where it has none.</summary>
        public double[] Boundary { get; set; }

        public bool BoundaryInverted { get; set; }

        /// <summary>Gets or sets the area to import, a ring of x and y in turn in the drawing; null takes the page.</summary>
        public double[] Area { get; set; }

        /// <summary>Gets what the reader says of what it left out.</summary>
        public List<string> Notes { get; } = new List<string>();

        /// <summary>Reads a page and gives its things in the order they are painted.</summary>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="stop"/> is cancelled.</exception>
        /// <exception cref="PdfException">Thrown when the page has no size.</exception>
        public List<PdfImportThing> Read(
            PdfDocument document,
            int number,
            IProgress<double> progress,
            CancellationToken stop
        )
        {
            _stop = stop;
            PdfPage page = document.Pages[number - 1];

            if (!(page.Width > 0.0) || !(page.Height > 0.0))
            {
                throw new PdfException(CadTexts.Get("cmd.pdf-import.the-page-has-no-size"));
            }

            PdfScene scene;

            try
            {
                scene = document.Interpret(page, true, stop);
            }
            catch (Exception exception)
                when (!(exception is OutOfMemoryException) && !(exception is OperationCanceledException))
            {
                GeometryHelperLog.Warn("PdfImport: page " + number + " could not be read.", exception);
                throw new PdfException(CadTexts.Get("cmd.pdf-import.the-page-could-not-be-read"));
            }

            progress?.Report(0.3);
            var layers = new Dictionary<int, PdfLayer>();

            foreach (PdfLayer layer in document.Layers)
            {
                layers[layer.Id] = layer;
            }

            var shown = new Dictionary<PdfOc, bool>();
            var words = new List<PdfWords>();
            var wordLayers = new List<string>();
            int count = scene.Items.Count;

            for (int i = 0; i < count; i++)
            {
                if ((i & 1023) == 0)
                {
                    _stop.ThrowIfCancellationRequested();
                    progress?.Report(0.3 + 0.5 * i / count);
                }

                PdfItem item = scene.Items[i];
                string name = null;

                if (item is PdfFill || item is PdfPicture)
                {
                    if (!OnPage(item, scene))
                    {
                        continue;
                    }
                }

                if (item.Oc != null)
                {
                    if (!shown.TryGetValue(item.Oc, out bool on))
                    {
                        on = item.Oc.IsShown(id =>
                            !layers.TryGetValue(id, out PdfLayer layer) || (IsOn?.Invoke(layer) ?? layer.IsOn)
                        );
                        shown[item.Oc] = on;
                    }

                    if (!on)
                    {
                        continue;
                    }

                    for (PdfOc node = item.Oc; node != null && name == null; node = node.Parent)
                    {
                        if (node.Groups.Length > 0 && layers.TryGetValue(node.Groups[0], out PdfLayer layer))
                        {
                            name = layer.Name;
                        }
                    }
                }

                switch (item)
                {
                    case PdfStroke stroke when Settings.Vector:
                        Stroke(stroke, name, scene);
                        break;
                    case PdfFill fill when Settings.Vector && Settings.Fills:
                        Fill(fill, name);
                        break;
                    case PdfWords text
                        when Settings.Text && !string.IsNullOrWhiteSpace(text.Text) && OnPage(text, scene):
                        words.Add(text);
                        wordLayers.Add(name);
                        break;
                    case PdfPicture picture when Settings.Images && picture.Bytes != null:
                        Picture(picture, name);
                        break;
                }
            }

            if (Settings.Text && scene.Dropped.Contains(PdfInterpreter.NoUnicodeMap))
            {
                Notes.Add(CadTexts.Get("cmd.pdf-import.some-text-was-left-out-its"));
            }

            foreach (string reason in scene.Dropped)
            {
                if (reason != PdfInterpreter.NoUnicodeMap)
                {
                    Notes.Add(CadTexts.Lasting(CadTexts.Format("cmd.pdf-import.not-imported", reason)));
                }
            }

            if (Settings.Linetypes)
            {
                InferDashes();
            }

            if (Settings.Join)
            {
                Join();
            }

            progress?.Report(0.9);
            Words(words, wordLayers);
            KeepArea();

            if (_tooSmall > 0)
            {
                Notes.Add(
                    _tooSmall == 1
                        ? CadTexts.Get("cmd.pdf-import.1-area-too-small-to-fill")
                        : CadTexts.Lasting(CadTexts.Plural("cmd.pdf-import.areas-too-small-to-fill-were", _tooSmall))
                );
            }

            _stop.ThrowIfCancellationRequested();
            progress?.Report(1.0);
            return _things;
        }

        #region The page

        /// <summary>Whether points lie on the page or cross its box: what is wholly outside it is not imported.</summary>
        private static bool OnPage(double[] points, PdfScene scene)
        {
            Extent(points, out double x0, out double y0, out double x1, out double y1);
            return x1 >= -1E-6 && y1 >= -1E-6 && x0 <= scene.Width + 1E-6 && y0 <= scene.Height + 1E-6;
        }

        private static bool OnPage(PdfItem item, PdfScene scene)
        {
            switch (item)
            {
                case PdfFill fill:
                {
                    var all = new List<double>();

                    foreach (double[] ring in fill.Rings)
                    {
                        all.AddRange(ring);
                    }

                    return OnPage(all.ToArray(), scene);
                }

                case PdfPicture picture:
                {
                    double[] m = picture.Matrix;
                    return OnPage(
                        new[]
                        {
                            m[4],
                            m[5],
                            m[4] + m[0],
                            m[5] + m[1],
                            m[4] + m[2],
                            m[5] + m[3],
                            m[4] + m[0] + m[2],
                            m[5] + m[1] + m[3],
                        },
                        scene
                    );
                }

                case PdfWords words:
                {
                    double cos = Math.Cos(words.Rotation);
                    double sin = Math.Sin(words.Rotation);
                    double endX = words.X + words.Width * cos;
                    double endY = words.Y + words.Width * sin;
                    double upX = -words.Size * sin;
                    double upY = words.Size * cos;
                    return OnPage(
                        new[] { words.X, words.Y, endX, endY, words.X + upX, words.Y + upY, endX + upX, endY + upY },
                        scene
                    );
                }

                default:
                    return true;
            }
        }

        #endregion

        #region Points

        private double Determinant => A * D - B * C;

        /// <summary>Whether the page goes to the drawing without being sheared or stretched, so an arc stays an arc.</summary>
        private bool Similar
        {
            get
            {
                double first = Math.Sqrt(A * A + B * B);
                double second = Math.Sqrt(C * C + D * D);
                return Math.Abs(first - second) <= 1E-9 * (first + second)
                    && Math.Abs(A * C + B * D) <= 1E-9 * first * second;
            }
        }

        private double Scale => Math.Sqrt(Math.Abs(Determinant));

        private PdfVertex World(double x, double y, double bulge = 0.0) =>
            new PdfVertex(A * x + C * y + E, B * x + D * y + F, bulge);

        private static bool Sound(double value) => Math.Abs(value) < Farthest;

        private bool Sound(double[] points)
        {
            for (int i = 0; i + 1 < points.Length; i += 2)
            {
                PdfVertex at = World(points[i], points[i + 1]);

                if (!Sound(at.X) || !Sound(at.Y))
                {
                    return false;
                }
            }

            return true;
        }

        private static double Distance(double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        #endregion

        #region Segments

        /// <summary>A piece of a path in page points: a line, a cubic curve or an arc of a circle.</summary>
        private sealed class Segment
        {
            public double X0;
            public double Y0;
            public double X1;
            public double Y1;

            /// <summary>The two controls of a cubic curve; null for a line or an arc.</summary>
            public double[] Controls;

            /// <summary>The angle an arc sweeps, counter-clockwise where above 0; 0 for a line or a curve.</summary>
            public double Sweep;

            public double Cx;
            public double Cy;
            public double Radius;
        }

        private static List<Segment> SegmentsOf(double[] points, int[] curves, bool closed)
        {
            var segments = new List<Segment>(points.Length / 2);
            int next = 0;
            int v = 0;

            while (2 * v + 3 < points.Length)
            {
                var segment = new Segment { X0 = points[2 * v], Y0 = points[2 * v + 1] };

                if (curves != null && next < curves.Length && curves[next] == v)
                {
                    segment.Controls = new[]
                    {
                        points[2 * v + 2],
                        points[2 * v + 3],
                        points[2 * v + 4],
                        points[2 * v + 5],
                    };
                    next++;
                    v += 3;
                }
                else
                {
                    v++;
                }

                segment.X1 = points[2 * v];
                segment.Y1 = points[2 * v + 1];
                segments.Add(segment);
            }

            if (closed && points.Length >= 4)
            {
                double x = points[points.Length - 2];
                double y = points[points.Length - 1];

                if (Distance(x, y, points[0], points[1]) > 1E-4)
                {
                    segments.Add(
                        new Segment
                        {
                            X0 = x,
                            Y0 = y,
                            X1 = points[0],
                            Y1 = points[1],
                        }
                    );
                }
            }

            return segments;
        }

        private static void Bezier(Segment s, double t, out double x, out double y)
        {
            double u = 1.0 - t;
            double a = u * u * u;
            double b = 3.0 * u * u * t;
            double c = 3.0 * u * t * t;
            double d = t * t * t;
            x = a * s.X0 + b * s.Controls[0] + c * s.Controls[2] + d * s.X1;
            y = a * s.Y0 + b * s.Controls[1] + c * s.Controls[3] + d * s.Y1;
        }

        /// <summary>Makes a curve that is straight a line, and one that is an arc of a circle an arc.</summary>
        private static void Recognise(Segment s)
        {
            if (s.Controls == null)
            {
                return;
            }

            double[] k = s.Controls;
            double chord = Distance(s.X0, s.Y0, s.X1, s.Y1);

            if (chord > 1E-9)
            {
                double ux = (s.X1 - s.X0) / chord;
                double uy = (s.Y1 - s.Y0) / chord;
                bool straight = true;

                for (int i = 0; i < 4; i += 2)
                {
                    double along = (k[i] - s.X0) * ux + (k[i + 1] - s.Y0) * uy;
                    double off = (k[i + 1] - s.Y0) * ux - (k[i] - s.X0) * uy;
                    straight &= Math.Abs(off) <= ArcPoints && along >= -ArcPoints && along <= chord + ArcPoints;
                }

                if (straight)
                {
                    s.Controls = null;
                    return;
                }
            }

            Bezier(s, 0.5, out double mx, out double my);
            double ax = mx - s.X0;
            double ay = my - s.Y0;
            double bx = s.X1 - s.X0;
            double by = s.Y1 - s.Y0;
            double cross = 2.0 * (ax * by - ay * bx);

            // A full turn in one curve, or three points in a line, gives no circle.
            if (Math.Abs(cross) <= 1E-12 * (ax * ax + ay * ay + bx * bx + by * by))
            {
                return;
            }

            double a2 = ax * ax + ay * ay;
            double b2 = bx * bx + by * by;
            double cx = s.X0 + (by * a2 - ay * b2) / cross;
            double cy = s.Y0 + (ax * b2 - bx * a2) / cross;
            double radius = Distance(cx, cy, s.X0, s.Y0);
            double allowed = Math.Max(ArcPoints, ArcShare * radius);

            if (!(radius < 1E7))
            {
                return;
            }

            double sweep = 0.0;
            double last = Math.Atan2(s.Y0 - cy, s.X0 - cx);
            double turn = cross;

            for (int i = 1; i <= 8; i++)
            {
                Bezier(s, i / 8.0, out double x, out double y);

                if (Math.Abs(Distance(cx, cy, x, y) - radius) > allowed)
                {
                    return;
                }

                double angle = Math.Atan2(y - cy, x - cx);
                double step = Math.IEEERemainder(angle - last, TwoPi);

                // Every step turns the one way, the way the three points turn.
                if (step * turn < 0.0)
                {
                    return;
                }

                sweep += step;
                last = angle;
            }

            s.Controls = null;
            s.Cx = cx;
            s.Cy = cy;
            s.Radius = radius;
            s.Sweep = sweep;
        }

        /// <summary>Makes one arc of arcs of one circle that follow each other the same way.</summary>
        private static List<Segment> Merged(List<Segment> segments)
        {
            var merged = new List<Segment>(segments.Count);

            foreach (Segment s in segments)
            {
                Segment last = merged.Count > 0 ? merged[merged.Count - 1] : null;

                if (last != null && last.Sweep != 0.0 && s.Sweep != 0.0 && (last.Sweep > 0.0) == (s.Sweep > 0.0))
                {
                    double allowed = Math.Max(ArcPoints, ArcShare * last.Radius);

                    if (
                        Distance(last.Cx, last.Cy, s.Cx, s.Cy) <= allowed
                        && Math.Abs(last.Radius - s.Radius) <= allowed
                        && Distance(last.X1, last.Y1, s.X0, s.Y0) <= ArcPoints
                        && Math.Abs(last.Sweep + s.Sweep) <= TwoPi + 1E-2
                    )
                    {
                        last.Sweep += s.Sweep;
                        last.X1 = s.X1;
                        last.Y1 = s.Y1;
                        continue;
                    }
                }

                merged.Add(s);
            }

            return merged;
        }

        /// <summary>The points of a segment, cut into pieces where it is no line; the start is left to the caller.</summary>
        private static void Pieces(Segment s, List<double> into)
        {
            if (s.Controls != null)
            {
                for (int i = 1; i <= 16; i++)
                {
                    Bezier(s, i / 16.0, out double x, out double y);
                    into.Add(x);
                    into.Add(y);
                }

                return;
            }

            if (s.Sweep != 0.0)
            {
                int pieces = Math.Max(2, (int)Math.Ceiling(Math.Abs(s.Sweep) / (Math.PI / 32.0)));
                double start = Math.Atan2(s.Y0 - s.Cy, s.X0 - s.Cx);

                for (int i = 1; i < pieces; i++)
                {
                    double angle = start + s.Sweep * i / pieces;
                    into.Add(s.Cx + s.Radius * Math.Cos(angle));
                    into.Add(s.Cy + s.Radius * Math.Sin(angle));
                }
            }

            into.Add(s.X1);
            into.Add(s.Y1);
        }

        #endregion

        #region Clips

        /// <summary>The places along a segment where it crosses the edges of a ring, 0 at its start and 1 at its end.</summary>
        private static void Crossings(double[] ring, double x0, double y0, double x1, double y1, List<double> into)
        {
            for (int i = 0, j = ring.Length - 2; i + 1 < ring.Length; j = i, i += 2)
            {
                double ex = ring[i] - ring[j];
                double ey = ring[i + 1] - ring[j + 1];
                double dx = x1 - x0;
                double dy = y1 - y0;
                double cross = dx * ey - dy * ex;

                if (cross == 0.0)
                {
                    continue;
                }

                double t = ((ring[j] - x0) * ey - (ring[j + 1] - y0) * ex) / cross;
                double u = ((ring[j] - x0) * dy - (ring[j + 1] - y0) * dx) / cross;

                if (t > 0.0 && t < 1.0 && u >= -1E-9 && u <= 1.0 + 1E-9)
                {
                    into.Add(t);
                }
            }
        }

        private bool Kept(PdfClip clip, double x, double y)
        {
            for (PdfClip c = clip; c != null; c = c.Parent)
            {
                if (x < c.MinX - 1E-6 || x > c.MaxX + 1E-6 || y < c.MinY - 1E-6 || y > c.MaxY + 1E-6)
                {
                    return false;
                }

                if (!c.IsBox && !DisplayItem2.PointInRing(c.Ring, x, y))
                {
                    return false;
                }
            }

            return Boundary == null || DisplayItem2.PointInRing(Boundary, x, y) != BoundaryInverted;
        }

        /// <summary>Whether a segment lies clear inside every clip, so nothing of it is cut.</summary>
        private bool Whole(PdfClip clip, Segment s)
        {
            double minX = Math.Min(s.X0, s.X1);
            double minY = Math.Min(s.Y0, s.Y1);
            double maxX = Math.Max(s.X0, s.X1);
            double maxY = Math.Max(s.Y0, s.Y1);

            if (s.Controls != null)
            {
                for (int i = 0; i < 4; i += 2)
                {
                    minX = Math.Min(minX, s.Controls[i]);
                    maxX = Math.Max(maxX, s.Controls[i]);
                    minY = Math.Min(minY, s.Controls[i + 1]);
                    maxY = Math.Max(maxY, s.Controls[i + 1]);
                }
            }
            else if (s.Sweep != 0.0)
            {
                minX = s.Cx - s.Radius;
                maxX = s.Cx + s.Radius;
                minY = s.Cy - s.Radius;
                maxY = s.Cy + s.Radius;
            }

            for (PdfClip c = clip; c != null; c = c.Parent)
            {
                if (!c.IsBox || minX < c.MinX - 1E-6 || maxX > c.MaxX + 1E-6 || minY < c.MinY - 1E-6)
                {
                    return false;
                }

                if (maxY > c.MaxY + 1E-6)
                {
                    return false;
                }
            }

            return Boundary == null;
        }

        /// <summary>The point of a line or an arc at t, 0 at its start and 1 at its end.</summary>
        private static void PointAt(Segment s, double t, out double x, out double y)
        {
            if (s.Sweep == 0.0)
            {
                x = s.X0 + (s.X1 - s.X0) * t;
                y = s.Y0 + (s.Y1 - s.Y0) * t;
                return;
            }

            double angle = Math.Atan2(s.Y0 - s.Cy, s.X0 - s.Cx) + s.Sweep * t;
            x =
                t <= 0.0 ? s.X0
                : t >= 1.0 ? s.X1
                : s.Cx + s.Radius * Math.Cos(angle);
            y =
                t <= 0.0 ? s.Y0
                : t >= 1.0 ? s.Y1
                : s.Cy + s.Radius * Math.Sin(angle);
        }

        /// <summary>The places along an arc where it crosses the edges of a ring, 0 at its start and 1 at its end.</summary>
        private static void ArcCrossings(double[] ring, Segment s, List<double> into)
        {
            double start = Math.Atan2(s.Y0 - s.Cy, s.X0 - s.Cx);

            for (int i = 0, j = ring.Length - 2; i + 1 < ring.Length; j = i, i += 2)
            {
                double dx = ring[i] - ring[j];
                double dy = ring[i + 1] - ring[j + 1];
                double fx = ring[j] - s.Cx;
                double fy = ring[j + 1] - s.Cy;
                double a = dx * dx + dy * dy;
                double b = 2.0 * (dx * fx + dy * fy);
                double under = b * b - 4.0 * a * (fx * fx + fy * fy - s.Radius * s.Radius);

                if (!(a > 0.0) || !(under >= 0.0))
                {
                    continue;
                }

                for (int sign = -1; sign <= 1; sign += 2)
                {
                    double u = (-b + sign * Math.Sqrt(under)) / (2.0 * a);

                    if (u < -1E-9 || u > 1.0 + 1E-9)
                    {
                        continue;
                    }

                    double angle = Math.Atan2(fy + u * dy, fx + u * dx) - start;
                    double turned = ((s.Sweep > 0.0 ? angle : -angle) % TwoPi + TwoPi) % TwoPi;
                    double t = turned / Math.Abs(s.Sweep);

                    if (t > 1E-9 && t < 1.0 - 1E-9)
                    {
                        into.Add(t);
                    }
                }
            }
        }

        /// <summary>Cuts a path by the clips: the runs of it that stay. A line or an arc cut stays one.</summary>
        private List<List<Segment>> Cut(PdfClip clip, List<Segment> segments, out bool cut)
        {
            cut = false;
            var runs = new List<List<Segment>>();
            var run = new List<Segment>();

            if (clip == null && Boundary == null)
            {
                runs.Add(segments);
                return runs;
            }

            var at = new List<double>();
            var pieces = new List<double>();
            var parts = new List<Segment>();

            foreach (Segment s in segments)
            {
                _stop.ThrowIfCancellationRequested();

                if (Whole(clip, s))
                {
                    run.Add(s);
                    continue;
                }

                // A curve that is no arc is cut as the lines it is flattened to.
                parts.Clear();

                if (s.Controls == null)
                {
                    parts.Add(s);
                }
                else
                {
                    pieces.Clear();
                    pieces.Add(s.X0);
                    pieces.Add(s.Y0);
                    Pieces(s, pieces);

                    for (int i = 0; i + 3 < pieces.Count; i += 2)
                    {
                        parts.Add(
                            new Segment
                            {
                                X0 = pieces[i],
                                Y0 = pieces[i + 1],
                                X1 = pieces[i + 2],
                                Y1 = pieces[i + 3],
                            }
                        );
                    }
                }

                var kept = new List<Segment>();
                bool all = true;

                foreach (Segment part in parts)
                {
                    at.Clear();
                    at.Add(0.0);
                    at.Add(1.0);

                    for (PdfClip c = clip; c != null; c = c.Parent)
                    {
                        Cross(c.Ring, part, at);
                    }

                    if (Boundary != null)
                    {
                        Cross(Boundary, part, at);
                    }

                    at.Sort();

                    for (int j = 0; j + 1 < at.Count; j++)
                    {
                        if (at[j + 1] - at[j] <= 1E-9 && at.Count > 2)
                        {
                            continue;
                        }

                        PointAt(part, (at[j] + at[j + 1]) / 2.0, out double mx, out double my);

                        if (!Kept(clip, mx, my))
                        {
                            all = false;
                            continue;
                        }

                        PointAt(part, at[j], out double x0, out double y0);
                        PointAt(part, at[j + 1], out double x1, out double y1);
                        kept.Add(
                            new Segment
                            {
                                X0 = x0,
                                Y0 = y0,
                                X1 = x1,
                                Y1 = y1,
                                Sweep = part.Sweep * (at[j + 1] - at[j]),
                                Cx = part.Cx,
                                Cy = part.Cy,
                                Radius = part.Radius,
                            }
                        );
                    }
                }

                if (all)
                {
                    // Nothing was taken: the curve stays a curve.
                    run.Add(s);
                    continue;
                }

                cut = true;

                foreach (Segment piece in kept)
                {
                    Segment before = run.Count > 0 ? run[run.Count - 1] : null;

                    if (before != null && Distance(before.X1, before.Y1, piece.X0, piece.Y0) > 1E-6)
                    {
                        runs.Add(run);
                        run = new List<Segment>();
                    }

                    run.Add(piece);
                }

                if (run.Count > 0 && Distance(run[run.Count - 1].X1, run[run.Count - 1].Y1, s.X1, s.Y1) > 1E-6)
                {
                    runs.Add(run);
                    run = new List<Segment>();
                }
            }

            if (run.Count > 0)
            {
                runs.Add(run);
            }

            return runs;
        }

        private static void Cross(double[] ring, Segment part, List<double> into)
        {
            if (part.Sweep == 0.0)
            {
                Crossings(ring, part.X0, part.Y0, part.X1, part.Y1, into);
            }
            else
            {
                ArcCrossings(ring, part, into);
            }
        }

        #endregion

        #region Lines

        private void Stroke(PdfStroke stroke, string layer, PdfScene scene)
        {
            for (int i = 0; i < stroke.Lines.Count; i++)
            {
                if ((i & 1023) == 1023)
                {
                    _stop.ThrowIfCancellationRequested();
                }

                double[] points = stroke.Lines[i];
                int[] curves = stroke.Curves?[i];
                bool closed = stroke.Closed[i];

                if (points.Length < 4 || !Sound(points) || !OnPage(points, scene))
                {
                    continue;
                }

                List<Segment> segments = SegmentsOf(points, curves, closed);

                foreach (Segment s in segments)
                {
                    Recognise(s);
                }

                foreach (List<Segment> run in Cut(stroke.Clip, segments, out bool cut))
                {
                    Emit(Merged(run), closed && !cut, stroke, layer);
                }
            }
        }

        /// <summary>Gives the things of one run: polylines broken by the curves that are no arcs, or a circle or an arc alone.</summary>
        private void Emit(List<Segment> segments, bool closed, PdfStroke stroke, string layer)
        {
            bool similar = Similar;

            if (segments.Count == 1 && segments[0].Sweep != 0.0 && similar)
            {
                Segment s = segments[0];
                PdfVertex centre = World(s.Cx, s.Cy);
                var round = new PdfImportRound
                {
                    X = centre.X,
                    Y = centre.Y,
                    Radius = s.Radius * Scale,
                    // A circle only where its ends are one point: an arc of 359.5 degrees is an arc.
                    IsCircle =
                        Math.Abs(s.Sweep) >= TwoPi - 1E-6
                        || (Math.Abs(s.Sweep) > Math.PI && Distance(s.X0, s.Y0, s.X1, s.Y1) <= ArcPoints),
                    Width = stroke.Width,
                    Rgb = stroke.Rgb,
                    Layer = layer,
                };
                PdfVertex start = World(s.X0, s.Y0);
                PdfVertex end = World(s.X1, s.Y1);

                // An arc of the drawing runs counter-clockwise; a mirrored page turns the way round.
                if ((s.Sweep > 0.0) != (Determinant > 0.0))
                {
                    PdfVertex swap = start;
                    start = end;
                    end = swap;
                }

                round.Start = Math.Atan2(start.Y - centre.Y, start.X - centre.X);
                round.End = Math.Atan2(end.Y - centre.Y, end.X - centre.X);
                _things.Add(round);
                return;
            }

            var vertices = new List<PdfVertex>(segments.Count + 1);
            double lastX = 0.0;
            double lastY = 0.0;
            bool whole = true;

            void End(bool close)
            {
                if (vertices.Count == 0)
                {
                    return;
                }

                vertices.Add(World(lastX, lastY));
                PdfVertex first = vertices[0];
                PdfVertex last = vertices[vertices.Count - 1];
                bool meets =
                    (vertices.Count > 3 || (vertices.Count == 3 && (first.Bulge != 0.0 || vertices[1].Bulge != 0.0)))
                    && Distance(first.X, first.Y, last.X, last.Y) <= 1E-4 * Scale;

                if (close || meets)
                {
                    if (vertices.Count > 2 && Distance(first.X, first.Y, last.X, last.Y) <= 1E-4 * Scale)
                    {
                        vertices.RemoveAt(vertices.Count - 1);
                    }

                    close = true;
                }

                _things.Add(
                    new PdfImportPath
                    {
                        Vertices = vertices,
                        Closed = close,
                        Width = stroke.Width,
                        Rgb = stroke.Rgb,
                        Layer = layer,
                    }
                );
                vertices = new List<PdfVertex>();
            }

            foreach (Segment s in segments)
            {
                if (s.Controls == null && s.Sweep == 0.0)
                {
                    // A segment of no length within a path says nothing; a path that is one is a dot, and stays.
                    if (segments.Count > 1 && Distance(s.X0, s.Y0, s.X1, s.Y1) <= 1E-6)
                    {
                        continue;
                    }

                    vertices.Add(World(s.X0, s.Y0));
                }
                else if (s.Sweep != 0.0 && similar)
                {
                    double sweep = Determinant > 0.0 ? s.Sweep : -s.Sweep;

                    if (Math.Abs(s.Sweep) > 1.5 * Math.PI)
                    {
                        // A bulge cannot hold most of a turn: two arcs.
                        double angle = Math.Atan2(s.Y0 - s.Cy, s.X0 - s.Cx) + s.Sweep / 2.0;
                        double bulge = Math.Tan(sweep / 8.0);
                        vertices.Add(World(s.X0, s.Y0, bulge));
                        vertices.Add(
                            World(s.Cx + s.Radius * Math.Cos(angle), s.Cy + s.Radius * Math.Sin(angle), bulge)
                        );
                    }
                    else
                    {
                        vertices.Add(World(s.X0, s.Y0, Math.Tan(sweep / 4.0)));
                    }
                }
                else
                {
                    End(false);
                    whole = false;

                    foreach (Segment curve in s.Sweep != 0.0 ? Curved(s) : new List<Segment> { s })
                    {
                        _things.Add(
                            new PdfImportCurve
                            {
                                Points = new[]
                                {
                                    World(curve.X0, curve.Y0),
                                    World(curve.Controls[0], curve.Controls[1]),
                                    World(curve.Controls[2], curve.Controls[3]),
                                    World(curve.X1, curve.Y1),
                                },
                                Width = stroke.Width,
                                Rgb = stroke.Rgb,
                                Layer = layer,
                            }
                        );
                    }

                    continue;
                }

                lastX = s.X1;
                lastY = s.Y1;
            }

            End(closed && whole);
        }

        /// <summary>An arc as cubic curves of a quarter turn at most, for a page stretched unevenly.</summary>
        private static List<Segment> Curved(Segment arc)
        {
            int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(arc.Sweep) / (Math.PI / 2.0) - 1E-6));
            double step = arc.Sweep / count;
            double k = 4.0 / 3.0 * Math.Tan(step / 4.0) * arc.Radius;
            double angle = Math.Atan2(arc.Y0 - arc.Cy, arc.X0 - arc.Cx);
            var curves = new List<Segment>(count);

            for (int i = 0; i < count; i++, angle += step)
            {
                double cos0 = Math.Cos(angle);
                double sin0 = Math.Sin(angle);
                double cos1 = Math.Cos(angle + step);
                double sin1 = Math.Sin(angle + step);
                var curve = new Segment
                {
                    X0 = arc.Cx + arc.Radius * cos0,
                    Y0 = arc.Cy + arc.Radius * sin0,
                    X1 = arc.Cx + arc.Radius * cos1,
                    Y1 = arc.Cy + arc.Radius * sin1,
                };
                curve.Controls = new[]
                {
                    curve.X0 - k * sin0,
                    curve.Y0 + k * cos0,
                    curve.X1 + k * sin1,
                    curve.Y1 - k * cos1,
                };
                curves.Add(curve);
            }

            return curves;
        }

        #endregion
    }
}
