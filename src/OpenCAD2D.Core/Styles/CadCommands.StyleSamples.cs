using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The sample dimensions of the style previews with their parts told apart: each sample dimension is made by the builders
    /// the DIM commands use, with their entities tagged as they are made (see <see cref="Tag{T}(T, CadStylePart)"/>), and the
    /// entities of its block copied out into model space, each with a handle of its own, so that the display list names the part
    /// each item belongs to.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// Draws one sample of a dimension style into a drawing of its own, in the style <paramref name="style"/> of that drawing,
        /// as <see cref="CadDimStyleEditor.Sample"/> says.
        /// </summary>
        internal static CadStyleSample StyleSample(
            DxfDatabase database,
            DxfDimStyleTableRecord style,
            CadDimSampleKind kind
        )
        {
            var builder = new SampleBuilder(database, style);
            bool was = _tagging;
            _tagging = true;

            try
            {
                builder.Draw(kind);
            }
            finally
            {
                _tagging = was;
            }

            return builder.Finish(kind);
        }

        /// <summary>Draws the parts and the dimensions of one sample, and keeps which entities of its drawing are which part.</summary>
        private sealed class SampleBuilder
        {
            private readonly DxfDatabase _database;
            private readonly DxfDimStyleTableRecord _style;
            private readonly double _k;
            private readonly List<SampleShape> _shapes = new List<SampleShape>();
            private readonly List<string> _untagged = new List<string>();
            private readonly List<PartEntry> _parts = new List<PartEntry>();
            private readonly Dictionary<int, PartEntry> _entries = new Dictionary<int, PartEntry>();

            internal SampleBuilder(DxfDatabase database, DxfDimStyleTableRecord style)
            {
                _database = database;
                _style = style;
                _k = PositiveScale(style.Dimscale);
            }

            internal CadStyleSample Finish(CadDimSampleKind kind) =>
                new CadStyleSample(
                    _database,
                    kind,
                    _parts.ConvertAll(p => new CadStyleSamplePart(p.Part, p.Dimension, p.Handles)),
                    _shapes,
                    _untagged
                );

            internal void Draw(CadDimSampleKind kind)
            {
                switch (kind)
                {
                    case CadDimSampleKind.Lines:
                        Lines();
                        break;
                    case CadDimSampleKind.SymbolsAndArrows:
                        Symbols();
                        break;
                    case CadDimSampleKind.Text:
                        TextTab();
                        break;
                    case CadDimSampleKind.Fit:
                        Fit();
                        break;
                    case CadDimSampleKind.PrimaryUnits:
                    case CadDimSampleKind.AlternateUnits:
                    case CadDimSampleKind.Tolerances:
                        Units();
                        break;
                    default:
                        Overview();
                        break;
                }
            }

            /// <summary>A point of the sample, its coordinates in millimetres at DIMSCALE 1 made as many times bigger as the scale says.</summary>
            private GeoPoint2 P(double x, double y) => new GeoPoint2(x * _k, y * _k);

            /// <summary>Today's sample, as <see cref="DrawSamples"/> draws it: the part with a linear 32 across its top, a circle of 12 with its radius, an angle of 60.</summary>
            private void Overview()
            {
                Part(0, 0, 32, 20);
                var hole = P(56, 10);
                var circle = new DxfCircle(P3(hole), new GeoVector3(0, 0, 1), 12.0 * _k);
                Outline(circle);
                Outline(new DxfLine(P3(P(0, -40)), P3(P(36, -40))));
                Outline(new DxfLine(P3(P(0, -40)), P3(P(18, -40 + 31.176914536239792))));
                Linear(0.0, P(0, 20), P(32, 20), P(16, 32));
                List<DxfEntity> round = Added(() => Radial(hole, 12.0, 8.0));
                round.Add(circle);
                MoveClear(0, 1, round);
                Angular(P(0, -40), P(36, -40), P(18, -40 + 31.176914536239792), P(24, -26));
            }

            /// <summary>The Lines tab: the part with a baseline pair across its top, 20 and 32 long, DIMDLI apart.</summary>
            private void Lines()
            {
                Part(0, 0, 32, 20);
                Linear(0.0, P(0, 20), P(20, 20), P(10, 32));
                List<DxfEntity> upper = Added(() => Upper());

                // Words too high to stand under the next dimension line, as two tolerances one over the other are, go to the other
                // side of their own line, where the part leaves them room; DIMDLI stays the space between the two lines.
                DxfMText words = _shapes[0].Words;

                if (words != null)
                {
                    WordsWidth(_style, words.Contents, words.TextHeight, out double tall);
                    double line = _shapes[0].Q1.Y;

                    if (
                        words.Location.Y > line
                        && words.Location.Y + tall / 2.0 > _shapes[1].Q1.Y + Tolerance.Default.EqualPoint
                    )
                    {
                        words.TransformBy(
                            GeoTransform3.Translation(new GeoVector3(0.0, 2.0 * (line - words.Location.Y), 0.0))
                        );
                    }
                }

                // Where the two still lie on one another, the upper words are placed by hand farther along their line, which keeps
                // DIMDLI. Words that stood along an extension line are level once placed, and wider: they are looked at again.
                for (int round = 0; round < 2; round++)
                {
                    double along = ClearOf(0, 1, new GeoVector2(1.0, 0.0));

                    if (along == 0.0)
                    {
                        break;
                    }

                    DxfMText high = _shapes[1].Words;
                    var placed = new GeoPoint2(high.Location.X + along, high.Location.Y);
                    TakeBack(upper);
                    upper = Added(() => Upper(placed));
                }

                void Upper(GeoPoint2? at = null) =>
                    Linear(0.0, P(0, 20), P(32, 20), new GeoPoint2(16 * _k, (32 + _style.Dimdli) * _k), at);
            }

            /// <summary>The Symbols and arrows tab: a linear 32, a circle of 10 with radius and centre mark, an arc length, a jogged radius, a leader.</summary>
            private void Symbols()
            {
                Part(0, 0, 32, 20);
                var hole = P(50, 10);
                var circle = new DxfCircle(P3(hole), new GeoVector3(0, 0, 1), 10.0 * _k);
                Outline(circle);
                Linear(0.0, P(0, 20), P(32, 20), P(16, 32));

                // The line through the circle (DIMTOFL) takes the centre mark away: the sample's radius is drawn without it, so that
                // the mark of DIMCEN shows.
                bool through = _style.Dimtofl;
                _style.Dimtofl = false;

                List<DxfEntity> round;

                try
                {
                    round = Added(() => Radial(hole, 10.0, 8.0));
                }
                finally
                {
                    _style.Dimtofl = through;
                }

                round.Add(circle);
                MoveClear(0, 1, round);
                hole = _shapes[1].Centre;

                List<DxfEntity> lower = Added(() => ArcLength(P(12, -22), 8.0, 11.0));
                // Side by side in one line, so half a word height apart at least: nearer, the two read as one number.
                List<DxfEntity> jogged = Added(() => Jogged(P(90, -14), 30.0, P(78, -18)));
                MoveClear(2, 3, jogged, 0.5);
                lower.AddRange(jogged);

                // Words as high or as far off their lines as some styles put them reach from one row into the other.
                double down = 0.0;

                foreach (int above in new[] { 0, 1 })
                {
                    foreach (int below in new[] { 2, 3 })
                    {
                        down = Math.Max(down, ClearOf(above, below, new GeoVector2(0.0, -1.0)));
                    }
                }

                Move(lower, new[] { 2, 3 }, new GeoVector2(0.0, -down));
                Leader(
                    hole + new GeoVector2(Math.Cos(5.0 * Math.PI / 4.0), Math.Sin(5.0 * Math.PI / 4.0)) * (10.0 * _k)
                );
            }

            /// <summary>The Text tab: the part with a linear 32 across its top and a vertical 20 on its left.</summary>
            private void TextTab()
            {
                Part(0, 0, 32, 20);
                Linear(0.0, P(0, 20), P(32, 20), P(16, 32));
                List<DxfEntity> side = Added(() => Side(-12.0 * _k));

                // The vertical dimension measures the same part, so that it cannot be moved with it: where its words reach those
                // of the upper one, it is drawn again with its line so much farther left.
                double left = ClearOf(0, 1, new GeoVector2(-1.0, 0.0));

                if (left != 0.0)
                {
                    TakeBack(side);
                    Side(-12.0 * _k - left);
                }

                void Side(double at) => Linear(Math.PI / 2.0, P(0, 0), P(0, 20), new GeoPoint2(at, 10.0 * _k));
            }

            /// <summary>Takes back the last dimension drawn, its entities and what was kept of them.</summary>
            private void TakeBack(List<DxfEntity> entities)
            {
                int index = _shapes.Count - 1;
                _shapes.RemoveAt(index);
                _parts.RemoveAll(p => p.Dimension == index);

                foreach (int key in _entries.Keys.Where(k => k / 64 == index).ToList())
                {
                    _entries.Remove(key);
                }

                foreach (DxfEntity entity in entities)
                {
                    _untagged.Remove(entity.Handle);
                    entity.Erase();
                }
            }

            /// <summary>The Fit tab: a wide dimension, a narrow one over a slot, and one whose words were moved by hand to the right of its line.</summary>
            private void Fit()
            {
                Part(0, 0, 32, 20);
                List<DxfEntity> slot = Added(() => Part(44, 0, 49, 20));
                Linear(0.0, P(0, 20), P(32, 20), P(16, 32));
                slot.AddRange(Added(() => Linear(0.0, P(44, 20), P(49, 20), P(46.5, 32))));
                MoveClear(0, 1, slot);
                List<DxfEntity> moved = Added(() => Low(0.0));
                double down = Math.Max(
                    ClearOf(0, 2, new GeoVector2(0.0, -1.0)),
                    ClearOf(1, 2, new GeoVector2(0.0, -1.0))
                );

                if (down != 0.0)
                {
                    TakeBack(moved);
                    Low(down);
                }

                void Low(double lower) =>
                    Linear(
                        0.0,
                        P(0, 0),
                        P(32, 0),
                        new GeoPoint2(16 * _k, -8 * _k - lower),
                        new GeoPoint2(40 * _k, -8 * _k - lower)
                    );
            }

            /// <summary>The units tabs: a linear 28.375 over a part that long, and an angle of 37.5 degrees.</summary>
            private void Units()
            {
                Part(0, 0, 28.375, 20);
                double radians = 37.5 * Math.PI / 180.0;
                GeoPoint2 vertex = P(40, 0);
                GeoPoint2 first = vertex + new GeoVector2(30.0 * _k, 0.0);
                GeoPoint2 second = vertex + new GeoVector2(Math.Cos(radians), Math.Sin(radians)) * (30.0 * _k);
                List<DxfEntity> angle = Added(() =>
                {
                    Outline(new DxfLine(P3(vertex), P3(first)));
                    Outline(new DxfLine(P3(vertex), P3(second)));
                });
                Linear(0.0, P(0, 20), P(28.375, 20), P(14.1875, 32));
                angle.AddRange(
                    Added(() =>
                        Angular(
                            vertex,
                            first,
                            second,
                            vertex + new GeoVector2(Math.Cos(radians / 2.0), Math.Sin(radians / 2.0)) * (22.0 * _k)
                        )
                    )
                );
                MoveClear(0, 1, angle);
            }

            /// <summary>The entities a drawing step puts into model space.</summary>
            private List<DxfEntity> Added(Action draw)
            {
                int before = _database.ModelSpace.Count();
                draw();
                return _database.ModelSpace.Skip(before).ToList();
            }

            /// <summary>
            /// Moves a dimension and what it measures to the right until its words stand a word height clear of those of an earlier one,
            /// as words with alternate units put outside their extension lines reach far; nothing moves where they are clear.
            /// </summary>
            private void MoveClear(int still, int moving, IEnumerable<DxfEntity> entities, double near = 0.0) =>
                Move(
                    entities,
                    new[] { moving },
                    new GeoVector2(ClearOf(still, moving, new GeoVector2(1.0, 0.0), near), 0.0)
                );

            /// <summary>Moves dimensions and what they measure: their entities and the points kept of their shapes.</summary>
            private void Move(IEnumerable<DxfEntity> entities, int[] shapes, GeoVector2 by)
            {
                if (by.X == 0.0 && by.Y == 0.0)
                {
                    return;
                }

                GeoTransform3 shift = GeoTransform3.Translation(new GeoVector3(by.X, by.Y, 0.0));

                foreach (DxfEntity entity in entities)
                {
                    entity.TransformBy(shift);
                }

                foreach (int index in shapes)
                {
                    SampleShape shape = _shapes[index];
                    shape.P1 += by;
                    shape.P2 += by;
                    shape.Q1 += by;
                    shape.Q2 += by;
                    shape.Centre += by;
                    shape.Rim += by;
                    shape.Front += by;
                    shape.Back += by;
                }
            }

            /// <summary>
            /// How far in the direction <paramref name="way"/>, of length one, the words of a dimension have to go to stand a word
            /// height clear of those of an earlier one; nought where they are clear, by <paramref name="near"/> word heights at least.
            /// </summary>
            private double ClearOf(int still, int moving, GeoVector2 way, double near = 0.0)
            {
                SampleShape shape = _shapes[moving];

                if (_shapes[still].Words == null || shape.Words == null)
                {
                    return 0.0;
                }

                GeoPoint2[] fixedBox = Box(_shapes[still]);
                GeoPoint2[] box = Box(shape);
                double gap = _style.Dimtxt * _k;

                // The least move that puts the two on either side of the way of one of their sides.
                double least = double.PositiveInfinity;

                foreach (GeoPoint2[] sides in new[] { fixedBox, box })
                {
                    for (int side = 0; side < 2; side++)
                    {
                        GeoVector2 across = UnitOf(sides[side + 1] - sides[side]);
                        double Along(GeoPoint2 p) => p.X * across.X + p.Y * across.Y;
                        double fromStill = fixedBox.Min(Along);
                        double toStill = fixedBox.Max(Along);
                        double fromMoving = box.Min(Along);
                        double toMoving = box.Max(Along);

                        if (toMoving + near * gap <= fromStill || toStill + near * gap <= fromMoving)
                        {
                            return 0.0;
                        }

                        double share = way.X * across.X + way.Y * across.Y;

                        if (Math.Abs(share) > 1E-6)
                        {
                            double move =
                                share > 0.0
                                    ? (toStill + gap - fromMoving) / share
                                    : (fromStill - gap - toMoving) / share;
                            least = Math.Min(least, Math.Abs(move));
                        }
                    }
                }

                return double.IsPositiveInfinity(least) ? 0.0 : least;
            }

            // The corners of a sample's words, turned with them, as their font measures them; the box takes in the arc length
            // symbol of an arc length dimension, which stands beside its words.
            private GeoPoint2[] Box(SampleShape shape)
            {
                DxfMText words = shape.Words;
                double width = WordsWidth(_style, words.Contents, words.TextHeight, out double tall);
                var middle = new GeoPoint2(words.Location.X, words.Location.Y);
                var read = new GeoVector2(Math.Cos(words.Rotation), Math.Sin(words.Rotation));
                var up = new GeoVector2(-read.Y, read.X);
                double left = -width / 2.0;
                double right = width / 2.0;
                double bottom = -tall / 2.0;
                double top = tall / 2.0;

                if (shape.Symbol is DxfArc symbol)
                {
                    double sweep = symbol.EndAngle - symbol.StartAngle;
                    sweep += sweep < 0.0 ? 2.0 * Math.PI : 0.0;

                    for (int i = 0; i <= 8; i++)
                    {
                        GeoVector2 to =
                            new GeoPoint2(symbol.Center.X, symbol.Center.Y)
                            + Heading(symbol.StartAngle + sweep * i / 8.0) * symbol.Radius
                            - middle;
                        double along = to.X * read.X + to.Y * read.Y;
                        double above = to.X * up.X + to.Y * up.Y;
                        left = Math.Min(left, along);
                        right = Math.Max(right, along);
                        bottom = Math.Min(bottom, above);
                        top = Math.Max(top, above);
                    }
                }

                return new[]
                {
                    middle + read * left + up * bottom,
                    middle + read * right + up * bottom,
                    middle + read * right + up * top,
                    middle + read * left + up * top,
                };
            }

            /// <summary>The four sides of a rectangle of the sample, in millimetres at DIMSCALE 1.</summary>
            private void Part(double x0, double y0, double x1, double y1)
            {
                GeoPoint2[] corners = { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };

                for (int i = 0; i < corners.Length; i++)
                {
                    Outline(new DxfLine(P3(corners[i]), P3(corners[(i + 1) % corners.Length])));
                }
            }

            private void Outline(DxfEntity entity) => _database.ModelSpace.AppendEntity(entity);

            /// <summary>A linear dimension of two origins with its line through a point, its words moved by hand to a point where one is given.</summary>
            private void Linear(double rotation, GeoPoint2 a, GeoPoint2 b, GeoPoint2 on, GeoPoint2? placed = null)
            {
                var along = new GeoVector2(Math.Cos(rotation), Math.Sin(rotation));
                var dimension = new DxfRotatedDimension(rotation, P3(a), P3(b), P3(on), string.Empty, null);

                if (placed.HasValue)
                {
                    dimension.TextPosition = P3(placed.Value);
                    dimension.UsingDefaultTextPosition = false;
                }

                Add(
                    dimension,
                    new SampleShape
                    {
                        Kind = SampleShapeKind.Linear,
                        P1 = a,
                        P2 = b,
                        Q1 = Foot(a, on, along, 0.0),
                        Q2 = Foot(b, on, along, 0.0),
                    }
                );
            }

            /// <summary>The radius of a circle at 45 degrees, its words put out by <paramref name="leader"/> past the rim (millimetres at DIMSCALE 1).</summary>
            private void Radial(GeoPoint2 centre, double radius, double leader)
            {
                GeoPoint2 chord = centre + new GeoVector2(1, 1) / Math.Sqrt(2.0) * (radius * _k);
                Add(
                    new DxfRadialDimension(P3(centre), P3(chord), leader * _k, string.Empty, null),
                    new SampleShape
                    {
                        Kind = SampleShapeKind.Radial,
                        Centre = centre,
                        Rim = chord,
                    }
                );
            }

            /// <summary>An angle of three points, its arc through a point.</summary>
            private void Angular(GeoPoint2 vertex, GeoPoint2 first, GeoPoint2 second, GeoPoint2 arcPoint) =>
                Add(
                    new DxfPoint3AngularDimension(P3(vertex), P3(first), P3(second), P3(arcPoint), string.Empty, null),
                    new SampleShape { Kind = SampleShapeKind.Angular, Centre = vertex }
                );

            /// <summary>An arc of 90 degrees (45 to 135) about a centre, and its arc length dimension measured on an arc of <paramref name="distance"/>.</summary>
            private void ArcLength(GeoPoint2 centre, double radius, double distance)
            {
                double start = Math.PI / 4.0;
                double sweep = Math.PI / 2.0;
                Outline(new DxfArc(P3(centre), radius * _k, start, start + sweep));
                GeoPoint2 first = centre + Heading(start) * (radius * _k);
                GeoPoint2 second = centre + Heading(start + sweep) * (radius * _k);
                ArcLengthPlace(centre, radius * _k, start, sweep, distance * _k, false, out GeoPoint2 arcPoint);
                Add(
                    new DxfArcDimension(P3(centre), P3(first), P3(second), P3(arcPoint), string.Empty, null)
                    {
                        ArcStartParam = start,
                        ArcEndParam = start + sweep,
                        Leader1Point = P3(first),
                        Leader2Point = P3(second),
                    },
                    new SampleShape { Kind = SampleShapeKind.ArcLength, Centre = centre }
                );
            }

            /// <summary>An arc of 40 degrees about a centre, left of it, and a jogged radius to it from a centre drawn in its place.</summary>
            private void Jogged(GeoPoint2 centre, double radius, GeoPoint2 over)
            {
                double r = radius * _k;
                Outline(new DxfArc(P3(centre), r, 160.0 * Math.PI / 180.0, 200.0 * Math.PI / 180.0));
                GeoPoint2 rim = centre + new GeoVector2(-1.0, 0.0) * r;
                GeoVector2 u = (rim - centre) / r;
                GeoPoint2 location = over + (rim - over) * 0.6;
                GeoPoint2 given = over + u * (4.0 * _k);
                var probe = new DxfRadialDimensionLarge(
                    P3(centre),
                    P3(centre),
                    P3(over),
                    P3(over),
                    0.0,
                    string.Empty,
                    null
                );
                string words = Words(_style, probe, r, null, "R");
                double width = WordsWidth(_style, words, _style.Dimtxt * _k, out double tall);
                JogPlaces(
                    centre,
                    r,
                    over,
                    location,
                    given,
                    _style.Dimjogang,
                    _style.Dimasz * _k,
                    Math.Abs(_style.Dimgap) * _k,
                    width,
                    _style.Dimtad,
                    _style.Dimtmove,
                    _style.Dimtih,
                    tall,
                    1E-9,
                    out GeoPoint2 chord,
                    out GeoPoint2 jog,
                    out GeoPoint2 at
                );
                GeoVector2 chordWay = UnitOf(chord - centre);
                JogFrame(
                    centre,
                    r,
                    chordWay,
                    over,
                    jog,
                    _style.Dimjogang,
                    out GeoPoint2 front,
                    out GeoPoint2 back,
                    out _
                );
                Add(
                    new DxfRadialDimensionLarge(P3(centre), P3(chord), P3(over), P3(jog), 0.0, string.Empty, null)
                    {
                        TextPosition = P3(at),
                    },
                    new SampleShape
                    {
                        Kind = SampleShapeKind.Jogged,
                        Centre = centre,
                        Rim = chord,
                        Front = front,
                        Back = back,
                    }
                );
            }

            /// <summary>
            /// A leader of three points from the circle's rim, as the style draws one: its arrowhead DIMASZ long (DIMLDRBLK's block
            /// where the style names one) and its line from the arrowhead's back, each its own entity.
            /// </summary>
            private void Leader(GeoPoint2 tip)
            {
                double size = _style.Dimasz * _k;
                bool hasArrow = size > 0.0 && !double.IsInfinity(size);
                GeoPoint2 knee = P(38, -4);
                GeoPoint2 end = P(34.5, -4);
                GeoVector2 away = UnitOf(tip - knee);
                GeoPoint2 back = hasArrow ? tip - away * size : tip;
                var parts = new List<DxfEntity>();
                DxfBlockTableRecord block = _style.Dimldrblk;

                if (hasArrow)
                {
                    DxfEntity head;

                    if (block == null)
                    {
                        GeoVector2 side = new GeoVector2(-away.Y, away.X) * (size / 6.0);
                        head = new DxfSolid(P3(back + side), P3(tip), P3(back - side));
                    }
                    else
                    {
                        head = new DxfBlockReference(P3(tip), block)
                        {
                            ScaleFactors = new GeoVector3(size, size, size),
                            Rotation = Math.Atan2(away.Y, away.X),
                        };
                    }

                    parts.Add(Tag(head, CadStylePart.LeaderArrow));
                }

                var shape = new DxfLeader();
                shape.AppendVertex(P3(hasArrow && (tip - knee).Length > size + 1E-9 ? back : tip));
                shape.AppendVertex(P3(knee));
                shape.AppendVertex(P3(end));
                shape.HasArrowHead = false;

                foreach (DxfEntity line in shape.Explode())
                {
                    parts.Add(Tag(line, CadStylePart.LeaderLine));
                }

                int index = _shapes.Count;
                _shapes.Add(new SampleShape { Kind = SampleShapeKind.Leader, Centre = tip });

                foreach (DxfEntity part in parts)
                {
                    _database.ModelSpace.AppendEntity(part);
                    Record(index, part, PartsOfEntity(part));
                }
            }

            /// <summary>
            /// Adds a dimension with a block of its own, draws its picture and copies the entities of the block into model space
            /// (each its own entity with its own handle), the dimension erased.
            /// </summary>
            private void Add(DxfDimension dimension, SampleShape shape)
            {
                Sample(_database, _style, dimension);
                int index = _shapes.Count;
                _shapes.Add(shape);

                foreach (DxfEntity entity in dimension.DimBlock.ToList())
                {
                    DxfEntity copy = (DxfEntity)entity.Clone();
                    _database.ModelSpace.AppendEntity(copy);
                    Record(index, copy, PartsOfEntity(entity));

                    if (shape.Words == null && copy is DxfMText words)
                    {
                        shape.Words = words;
                    }
                    else if (copy is DxfArc arc && PartsOfEntity(entity).Contains(CadStylePart.ArcSymbol))
                    {
                        shape.Symbol = arc;
                    }
                }

                dimension.Erase();
            }

            /// <summary>Keeps which parts an entity of the sample is, and gives it the linetype its style gives that part.</summary>
            private void Record(int dimension, DxfEntity entity, CadStylePart[] parts)
            {
                if (parts.Length == 0)
                {
                    _untagged.Add(entity.Handle);
                    return;
                }

                foreach (CadStylePart part in parts)
                {
                    int key = dimension * 64 + (int)part;

                    if (!_entries.TryGetValue(key, out PartEntry entry))
                    {
                        entry = new PartEntry(part, dimension);
                        _entries.Add(key, entry);
                        _parts.Add(entry);
                    }

                    entry.Handles.Add(entity.Handle);
                }

                DxfLinetypeTableRecord linetype =
                    Array.IndexOf(parts, CadStylePart.DimensionLine1) >= 0
                    || Array.IndexOf(parts, CadStylePart.DimensionLine2) >= 0
                        ? _style.Dimltype
                    : Array.IndexOf(parts, CadStylePart.ExtensionLine1) >= 0 ? _style.Dimltex1
                    : Array.IndexOf(parts, CadStylePart.ExtensionLine2) >= 0 ? _style.Dimltex2
                    : null;

                if (linetype != null && !string.IsNullOrEmpty(linetype.Name))
                {
                    entity.Linetype = linetype.Name;
                }
            }
        }

        /// <summary>The entities of one part of one dimension, as they are drawn into a sample.</summary>
        private sealed class PartEntry
        {
            internal PartEntry(CadStylePart part, int dimension)
            {
                Part = part;
                Dimension = dimension;
            }

            internal CadStylePart Part { get; }

            internal int Dimension { get; }

            internal List<string> Handles { get; } = new List<string>();
        }
    }
}
