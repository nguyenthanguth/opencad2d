using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// FLATTEN, the Express Tools command: the objects selected are put flat on the XY plane of the world, as they are seen
    /// from above. A line from (0, 0, 3) to (10, 0, 8) becomes one from (0, 0, 0) to (10, 0, 0); a circle of radius 10 tilted
    /// by 37 degrees becomes an ellipse with the minor radius 8; a block holding anything off the plane is drawn by a copy of
    /// it that is flat, <c>DOOR-flat-1</c>, and a tilted one is taken apart. An object that is flat already is left as it is.
    /// What cannot be put flat is left as it was and counted: a tilted table, dimension, multileader, hatch or external
    /// reference, a tilted MINSERT, a mesh, and an unnamed block drawn off the plane.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Flatten(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.flatten.select-objects-to-convert-to-2d"));

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.flatten.remove-hidden-lines"),
                new[] { "Yes", "No" },
                "No"
            );

            if (c.Input.Is("Yes"))
            {
                c.Write(CadTexts.Get("cmd.flatten.hidden-lines-are-not-removed-a"));
            }

            var flattening = new Flattening(c.Document, c.Session.Tolerance.EqualPoint);
            List<string> handles = c.Selected.Where(h => flattening.Wants(c.Document.FindEntity(h))).ToList();
            var planned = handles.Select(h => new CadEditRecord(CadEditRecordKind.Reshaped, h, "Flatten")).ToList();

            if (handles.Count > 0)
            {
                c.Apply(planned, s =>
                {
                    foreach (string handle in handles)
                    {
                        CadSpace space = s.Document.FindSpace(handle);
                        flattening.Flatten(s.Database, s.Document.FindEntity(handle), space.Block, added =>
                            s.Added(space, added)
                        );
                    }
                });
            }

            foreach (string note in flattening.Notes)
            {
                c.Write(note);
            }

            if (flattening.Left > 0)
            {
                c.Write(CadTexts.Plural("cmd.flatten.object-s-could-not-be-flattened", flattening.Left));
            }
        }

        /// <summary>
        /// An object put through a transformation: a circle, arc or ellipse that is stretched unlike along its axes comes out as
        /// the ellipse it is drawn as, so that a circle of radius 5 stretched twice along x has the radii 10 and 5.
        /// </summary>
        internal static DxfEntity Placed(DxfEntity entity, GeoTransform3 into)
        {
            try
            {
                return entity.GetTransformedCopy(into);
            }
            catch (Exception exception)
                when ((
                        exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    ) && (entity is DxfCircle || entity is DxfArc || entity is DxfEllipse)
                )
            {
                GeoPoint3 center;
                GeoVector3 u;
                GeoVector3 v;
                double start = 0.0;
                double end = 2.0 * Math.PI;

                if (entity is DxfEllipse ellipse)
                {
                    center = ellipse.Center;
                    u = ellipse.MajorAxis;
                    v = ellipse.Normal.CrossProduct(u).Normalize() * (u.Length * ellipse.RadiusRatio);
                    start = ellipse.StartParam;
                    end = ellipse.EndParam <= start ? ellipse.EndParam + 2.0 * Math.PI : ellipse.EndParam;
                }
                else if (entity is DxfArc arc)
                {
                    center = arc.Center;
                    Radii(arc.Normal, arc.Radius, out u, out v);
                    start = arc.StartAngle;
                    end = arc.EndAngle <= start ? arc.EndAngle + 2.0 * Math.PI : arc.EndAngle;
                }
                else
                {
                    var circle = (DxfCircle)entity;
                    center = circle.Center;
                    Radii(circle.Normal, circle.Radius, out u, out v);
                }

                GeoPoint3 at = into.Transform(center);
                DxfEntity conic = Conic(
                    at,
                    into.Transform(center + u) - at,
                    into.Transform(center + v) - at,
                    start,
                    end,
                    1E-9
                );
                conic.SetPropertiesFrom(entity);
                return conic;
            }
        }

        // The ellipse (or, seen edge on, the line) that centre + u cos t + v sin t draws, t from start to end.
        private static DxfEntity Conic(GeoPoint3 at, GeoVector3 a, GeoVector3 b, double start, double end, double near)
        {
            double turn = 0.5 * Math.Atan2(2.0 * a.DotProduct(b), a.DotProduct(a) - b.DotProduct(b));
            GeoVector3 major = a * Math.Cos(turn) + b * Math.Sin(turn);
            GeoVector3 minor = b * Math.Cos(turn) - a * Math.Sin(turn);
            bool whole = end - start >= 2.0 * Math.PI - 1E-9;

            if (minor.Length <= near)
            {
                var reach = new List<double> { Math.Cos(start - turn), Math.Cos(end - turn) };

                foreach (double extreme in new[] { 0.0, Math.PI })
                {
                    double past = Turns(extreme + turn - start);

                    if (whole || past <= end - start)
                    {
                        reach.Add(Math.Cos(extreme));
                    }
                }

                return new DxfLine(at + major * reach.Min(), at + major * reach.Max());
            }

            double ratio = Math.Min(1.0, minor.Length / major.Length);
            double from = start - turn;
            double to = end - turn;
            GeoVector3 normal = major.CrossProduct(minor).Normalize();

            // The minor axis runs a quarter turn anticlockwise from the major one; else the sweep runs the other way.
            if (normal.Z < 0.0)
            {
                normal = normal * -1.0;
                from = turn - end;
                to = turn - start;
            }

            double startAngle = whole ? 0.0 : Turns(Math.Atan2(ratio * Math.Sin(from), Math.Cos(from)));
            double endAngle = whole ? 2.0 * Math.PI : Turns(Math.Atan2(ratio * Math.Sin(to), Math.Cos(to)));
            return new DxfEllipse(at, normal, major, ratio, startAngle, endAngle);
        }

        private static double Turns(double angle)
        {
            double turned = angle % (2.0 * Math.PI);
            return turned < 0.0 ? turned + 2.0 * Math.PI : turned;
        }

        // The two radii of a circle from its centre, at nought and a quarter turn of its own angles.
        private static void Radii(GeoVector3 normal, double radius, out GeoVector3 u, out GeoVector3 v)
        {
            GeoVector3 n = normal.Normalize();

            // The arbitrary axis algorithm of the DXF reference, which says where a circle's nought angle lies.
            GeoVector3 x =
                Math.Abs(n.X) < 1.0 / 64.0 && Math.Abs(n.Y) < 1.0 / 64.0
                    ? new GeoVector3(0, 1, 0).CrossProduct(n)
                    : new GeoVector3(0, 0, 1).CrossProduct(n);
            x = x.Normalize();
            u = x * radius;
            v = n.CrossProduct(x) * radius;
        }

        /// <summary>One run of FLATTEN: what is flat, and how what is not is made so.</summary>
        private sealed class Flattening
        {
            private readonly CadDocument _document;
            private readonly DxfDatabase _database;
            private readonly double _near;

            // Whether a block's content is flat, and the flat copy made of one that is not, by the block's name.
            private readonly Dictionary<string, bool> _flatBlocks = new Dictionary<string, bool>(
                StringComparer.OrdinalIgnoreCase
            );

            // Whether a flat copy of a block would be flatter than the block in anything, by the block's name.
            private readonly Dictionary<string, bool> _gains = new Dictionary<string, bool>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, DxfBlockTableRecord> _copies = new Dictionary<
                string,
                DxfBlockTableRecord
            >(StringComparer.OrdinalIgnoreCase);

            internal Flattening(CadDocument document, double near)
            {
                _document = document;
                _database = document.Database;
                _near = near;
            }

            /// <summary>Gets how many objects could not be put flat.</summary>
            internal int Left { get; private set; }

            /// <summary>Gets what is to be said of the references left whole for what an explode would lose.</summary>
            internal List<string> Notes { get; } = new List<string>();

            /// <summary>Gets whether an object is to be put flat; one that cannot be measured is counted as left.</summary>
            internal bool Wants(DxfEntity entity)
            {
                try
                {
                    return !IsFlat(entity);
                }
                catch (Exception exception) when (IsRefused(exception))
                {
                    Left++;
                    return false;
                }
            }

            private static bool IsRefused(Exception exception) =>
                exception is ArgumentException
                || exception is InvalidOperationException
                || exception is NotSupportedException;

            private bool IsFlat(DxfEntity entity)
            {
                if (entity == null)
                {
                    return true;
                }

                GeoVector3? normal = NormalOf(entity);

                if (normal.HasValue && !IsUp(normal.Value))
                {
                    return false;
                }

                if (Math.Abs(ThicknessOf(entity)) > _near || Heights(entity).Any(z => Math.Abs(z) > _near))
                {
                    return false;
                }

                if (entity is DxfBlockReference insert)
                {
                    return insert.AttributeCollection.Cast<DxfAttributeReference>().All(IsFlat)
                        && IsFlatBlock(insert.BlockTableRecord);
                }

                return true;
            }

            private bool IsFlatBlock(DxfBlockTableRecord block)
            {
                // What an external reference holds is not FLATTEN's to measure or change.
                if (block == null || block.IsFromExternalReference)
                {
                    return true;
                }

                if (!_flatBlocks.TryGetValue(block.Name, out bool flat))
                {
                    _flatBlocks[block.Name] = true;

                    try
                    {
                        flat = Math.Abs(block.Origin.Z) <= _near && block.ToList().All(IsFlat);
                    }
                    catch (Exception exception) when (IsRefused(exception))
                    {
                        flat = false;
                    }

                    _flatBlocks[block.Name] = flat;
                }

                return flat;
            }

            // Whether there is anything in a block that FLATTEN can put flat; a copy of one without gains nothing, and a
            // second run would copy it again.
            private bool Gains(DxfBlockTableRecord block)
            {
                if (block.Name.StartsWith("*", StringComparison.Ordinal) || block.IsFromExternalReference)
                {
                    return false;
                }

                if (!_gains.TryGetValue(block.Name, out bool gains))
                {
                    _gains[block.Name] = false;
                    gains = Math.Abs(block.Origin.Z) > _near || block.ToList().Any(CanFlatten);
                    _gains[block.Name] = gains;
                }

                return gains;
            }

            private bool CanFlatten(DxfEntity entity)
            {
                try
                {
                    if (IsFlat(entity))
                    {
                        return false;
                    }

                    if (entity is DxfBlockReference insert)
                    {
                        bool deep = !IsFlatBlock(insert.BlockTableRecord);
                        return !Refused(insert, deep)
                            && (
                                !IsUp(insert.Normal)
                                || Math.Abs(insert.Position.Z) > _near
                                || !insert.AttributeCollection.Cast<DxfAttributeReference>().All(IsFlat)
                                || deep && Gains(insert.BlockTableRecord)
                            );
                    }

                    DxfEntity trial = FlattenEntity(entity.Clone());
                    return trial != null && IsFlat(trial);
                }
                catch (Exception exception) when (IsRefused(exception))
                {
                    return false;
                }
            }

            // A reference FLATTEN leaves altogether: an external one tilted, an unnamed block with depth, a tilted MINSERT, whose
            // rows and columns would fall closer together than their spacing says.
            private bool Refused(DxfBlockReference insert, bool deep)
            {
                DxfBlockTableRecord block = insert.BlockTableRecord;
                bool tilted = IsTilted(insert);
                return block == null
                    || tilted && block.IsFromExternalReference
                    || deep && block.Name.StartsWith("*", StringComparison.Ordinal)
                    || tilted && insert is DxfMInsertBlock;
            }

            private bool IsTilted(DxfBlockReference insert) =>
                Math.Abs(insert.Normal.X) > _near || Math.Abs(insert.Normal.Y) > _near;

            // Where the reference's x and y axes fall, seen from above.
            private static void Axes(DxfBlockReference insert, out GeoVector3 x, out GeoVector3 y)
            {
                GeoTransform3 placing = insert.BlockTransform;
                GeoPoint3 origin = placing.Transform(GeoPoint3.Origin);
                x = Down(placing.Transform(new GeoPoint3(1, 0, 0)) - origin);
                y = Down(placing.Transform(new GeoPoint3(0, 1, 0)) - origin);
            }

            // A tilted reference to a block with depth, or one seen edge on or sheared from above, is what no INSERT can say.
            private bool MustExplode(DxfBlockReference insert, bool deep)
            {
                if (!IsTilted(insert))
                {
                    return false;
                }

                Axes(insert, out GeoVector3 x, out GeoVector3 y);
                return deep
                    || x.Length <= _near
                    || y.Length <= _near
                    || Math.Abs(x.DotProduct(y)) > _near * x.Length * y.Length;
            }

            /// <summary>
            /// Puts one object of <paramref name="owner"/> flat; what it adds there is given to <paramref name="added"/>. One that
            /// cannot be put flat stays as it was.
            /// </summary>
            internal void Flatten(
                DxfDatabase database,
                DxfEntity entity,
                DxfBlockTableRecord owner,
                Action<DxfEntity> added
            )
            {
                if (!Wants(entity))
                {
                    return;
                }

                try
                {
                    if (entity is DxfBlockReference insert)
                    {
                        FlattenInsert(database, insert, owner, added);
                        return;
                    }

                    // Tried on a copy first, so that nothing is left half changed.
                    DxfEntity trial = FlattenEntity(entity.Clone());

                    if (trial == null || !IsFlat(trial))
                    {
                        Left++;
                        return;
                    }

                    DxfEntity flat = FlattenEntity(entity);

                    if (!ReferenceEquals(flat, entity))
                    {
                        flat.SetPropertiesFrom(entity);
                        entity.HandOverTo(flat, true, true);
                    }
                }
                catch (Exception exception) when (IsRefused(exception))
                {
                    Left++;
                }
            }

            // Everything is worked out before the reference is written to.
            private void FlattenInsert(
                DxfDatabase database,
                DxfBlockReference insert,
                DxfBlockTableRecord owner,
                Action<DxfEntity> added
            )
            {
                DxfBlockTableRecord block = insert.BlockTableRecord;
                GeoVector3 normal = insert.Normal;
                bool tilted = IsTilted(insert);
                bool deep = !IsFlatBlock(block);

                if (Refused(insert, deep))
                {
                    Left++;
                    return;
                }

                // Taken apart, its attributes kept as their texts, and the pieces are put flat.
                if (MustExplode(insert, deep))
                {
                    // Left whole where EXPLODE would leave it: a solid or an object not read would be lost.
                    string lost = LostByExploding(insert);

                    if (lost != null)
                    {
                        Notes.Add(CadTexts.Format("cmd.flatten.the-block-reference-is-left-as", lost));
                        Left++;
                        return;
                    }

                    Explode(database, insert, owner, added);
                    return;
                }

                DxfBlockTableRecord copy = deep && Gains(block) ? FlatCopy(database, block) : null;

                if (deep && copy == null)
                {
                    // What the block holds cannot be put flat; a reference that is flat itself stays as it was.
                    Left++;

                    if (
                        IsUp(normal)
                        && Math.Abs(insert.Position.Z) <= _near
                        && insert.AttributeCollection.Cast<DxfAttributeReference>().All(IsFlat)
                    )
                    {
                        return;
                    }
                }

                Axes(insert, out GeoVector3 x, out GeoVector3 y);

                if (tilted)
                {
                    double turn = Math.Atan2(x.Y, x.X);
                    double across = x.X * y.Y - x.Y * y.X < 0.0 ? -y.Length : y.Length;
                    GeoPoint3 position = insert.Position;
                    double along = insert.ScaleFactors.Z;
                    insert.Normal = new GeoVector3(0, 0, 1);
                    insert.ScaleFactors = new GeoVector3(x.Length, across, along);
                    insert.Rotation = turn;
                    insert.Position = position;
                }
                else if (normal.Z < 0.0)
                {
                    insert.TransformBy(GeoTransform3.Scaling(1, 1, -1));
                }

                insert.Position = new GeoPoint3(insert.Position.X, insert.Position.Y, 0.0);

                foreach (DxfAttributeReference attribute in insert.AttributeCollection.Cast<DxfAttributeReference>())
                {
                    Flatten(database, attribute, owner, added);
                }

                if (copy != null)
                {
                    insert.BlockTableRecord = copy;
                }
            }

            private void Explode(
                DxfDatabase database,
                DxfBlockReference insert,
                DxfBlockTableRecord owner,
                Action<DxfEntity> added
            )
            {
                var pieces = insert.Explode().ToList();
                pieces.RemoveAll(p => p is DxfAttributeDefinition);
                CadLeaderNotes.PointToNone(pieces);
                pieces.AddRange(insert.AttributeCollection.Cast<DxfAttributeReference>().Select(TextOfAttribute));

                foreach (DxfEntity piece in pieces)
                {
                    if (piece.Layer == "0")
                    {
                        piece.Layer = insert.Layer;
                    }

                    using (CadDefinitionWords.Measuring(_document, database, new[] { piece }))
                    {
                        owner.AppendEntity(piece);
                    }

                    added(piece);
                    Flatten(database, piece, owner, added);
                }

                insert.Erase();
            }

            private DxfBlockTableRecord FlatCopy(DxfDatabase database, DxfBlockTableRecord block)
            {
                if (_copies.TryGetValue(block.Name, out DxfBlockTableRecord made))
                {
                    return made;
                }

                string name = null;

                for (int i = 1; name == null; i++)
                {
                    string candidate = block.Name + "-flat-" + i.ToString(CultureInfo.InvariantCulture);
                    name = database.BlockTable.Has(candidate) ? null : candidate;
                }

                made = new DxfBlockTableRecord
                {
                    Name = name,
                    Origin = new GeoPoint3(block.Origin.X, block.Origin.Y, 0.0),
                };
                database.BlockTable.Add(made);
                CopyBlockProperties(block, made);
                _copies[block.Name] = made;
                _flatBlocks[name] = true;
                database.WblockCloneObjects(block.ToList(), made);

                foreach (DxfEntity entity in made.ToList())
                {
                    Flatten(database, entity, made, _ => { });
                }

                return made;
            }

            // Puts an object flat in place, or gives what is to stand for it; null for a kind that cannot be.
            private DxfEntity FlattenEntity(DxfEntity entity)
            {
                SetThickness(entity);
                GeoVector3? normal = NormalOf(entity);

                switch (entity)
                {
                    case DxfLine line:
                        line.Normal = new GeoVector3(0, 0, 1);
                        line.StartPoint = Down(line.StartPoint);
                        line.EndPoint = Down(line.EndPoint);
                        return line;
                    case DxfPolyline3d chain:
                        foreach (DxfPolylineVertex3d vertex in chain)
                        {
                            vertex.Position = Down(vertex.Position);
                        }

                        return chain;
                    case DxfSpline spline:
                        for (int i = 0; i < spline.NumControlPoints; i++)
                        {
                            spline.SetControlPointAt(i, Down(spline.GetControlPointAt(i)));
                        }

                        for (int i = 0; i < spline.NumFitPoints; i++)
                        {
                            spline.SetFitPointAt(i, Down(spline.GetFitPointAt(i)));
                        }

                        return spline;
                    case DxfDBPoint point:
                        point.Normal = new GeoVector3(0, 0, 1);
                        point.Position = Down(point.Position);
                        return point;
                    case DxfXline xline:
                        return FlattenEndless(xline, xline.BasePoint, xline.UnitDir, (at, way) =>
                        {
                            xline.UnitDir = way;
                            xline.BasePoint = at;
                        });
                    case DxfRay ray:
                        return FlattenEndless(ray, ray.BasePoint, ray.UnitDir, (at, way) =>
                        {
                            ray.UnitDir = way;
                            ray.BasePoint = at;
                        });
                    case DxfFace face:
                        for (short i = 0; i < 4; i++)
                        {
                            face.SetVertexAt(i, Down(face.GetVertexAt(i)));
                        }

                        return face;
                    case DxfSolid solid:
                        solid.SetNormalKeepingPlace(new GeoVector3(0, 0, 1));

                        for (short i = 0; i < 4; i++)
                        {
                            solid.SetPointAt(i, Down(solid.GetPointAt(i)));
                        }

                        return solid;
                    case DxfLeader leader:
                        leader.SetPlane(new GeoPlane3(GeoPoint3.Origin, new GeoVector3(0, 0, 1)));
                        return leader;
                    case DxfRasterImage image:
                        // A WIPEOUT too: its corner and sides as they fall, the clip boundary going with them.
                        image.GetOrientation(out GeoPoint3 origin, out GeoVector3 across, out GeoVector3 upward);
                        image.SetOrientation(Down(origin), Down(across), Down(upward));
                        return image;
                }

                if (!normal.HasValue || Math.Abs(normal.Value.X) <= _near && Math.Abs(normal.Value.Y) <= _near)
                {
                    // The plane is level: seen from below it is the same picture with its normal turned over.
                    // A TEXT or attribute is left as it is: the library turns a measured one that is mirrored over to
                    // keep it readable, which would change the picture.
                    if (normal.HasValue && normal.Value.Z < 0.0 && !(entity is DxfDBText))
                    {
                        entity.TransformBy(GeoTransform3.Scaling(1, 1, -1));
                    }

                    double height = Heights(entity).FirstOrDefault();

                    if (Math.Abs(height) > 0.0)
                    {
                        entity.TransformBy(GeoTransform3.Translation(new GeoVector3(0, 0, -height)));
                    }

                    return entity;
                }

                switch (entity)
                {
                    case DxfArc arc:
                        Radii(arc.Normal, arc.Radius, out GeoVector3 u, out GeoVector3 v);
                        double end = arc.EndAngle <= arc.StartAngle ? arc.EndAngle + 2.0 * Math.PI : arc.EndAngle;
                        return Seen(arc.Center, u, v, arc.StartAngle, end);
                    case DxfCircle circle:
                        Radii(circle.Normal, circle.Radius, out u, out v);
                        return Seen(circle.Center, u, v, 0.0, 2.0 * Math.PI);
                    case DxfEllipse ellipse:
                        u = ellipse.MajorAxis;
                        v = ellipse.Normal.CrossProduct(u).Normalize() * (u.Length * ellipse.RadiusRatio);
                        end =
                            ellipse.EndParam <= ellipse.StartParam
                                ? ellipse.EndParam + 2.0 * Math.PI
                                : ellipse.EndParam;
                        return Seen(ellipse.Center, u, v, ellipse.StartParam, end);
                    case DxfPolyline polyline:
                        return Projected(polyline);
                    case DxfPolyline2d heavy when LightweightOf(heavy) != null:
                        return Projected(LightweightOf(heavy));
                    case DxfDBText text:
                        FlattenText(text);
                        return text;
                    case DxfMText words:
                        FlattenMText(words);
                        return words;
                    default:
                        return null;
                }
            }

            // A line without end that runs straight up is seen as its point alone.
            private DxfEntity FlattenEndless(
                DxfEntity endless,
                GeoPoint3 at,
                GeoVector3 way,
                Action<GeoPoint3, GeoVector3> set
            )
            {
                var flat = new GeoVector3(way.X, way.Y, 0.0);

                if (flat.Length <= _near)
                {
                    return new DxfDBPoint { Position = Down(at) };
                }

                set(Down(at), flat.Normalize());
                return endless;
            }

            // A circle, an arc or an ellipse as it is seen from above.
            private DxfEntity Seen(GeoPoint3 center, GeoVector3 u, GeoVector3 v, double start, double end) =>
                Conic(Down(center), Down(u), Down(v), start, end, _near);

            // A tilted polyline from above: its straight sides as they fall, each arc as arcs fitted through eight points of it.
            private static DxfPolyline Projected(DxfPolyline tilted)
            {
                const int parts = 8;
                var flat = new DxfPolyline { Closed = tilted.Closed };
                int count = tilted.NumberOfVertices;
                int index = 0;

                for (int i = 0; i < count; i++)
                {
                    GeoPoint3 first = tilted.GetPoint3dAt(i);
                    bool curved = tilted.GetBulgeAt(i) != 0.0 && (tilted.Closed || i < count - 1);

                    if (!curved)
                    {
                        flat.AddVertexAt(
                            index++,
                            new GeoPoint2(first.X, first.Y),
                            0.0,
                            tilted.GetStartWidthAt(i),
                            tilted.GetEndWidthAt(i)
                        );
                        continue;
                    }

                    for (int part = 0; part < parts; part++)
                    {
                        GeoPoint3 a = tilted.GetPointAtParameter(i + (double)part / parts);
                        GeoPoint3 m = tilted.GetPointAtParameter(i + (part + 0.5) / parts);
                        GeoPoint3 b = tilted.GetPointAtParameter(i + (part + 1.0) / parts);
                        double chordX = b.X - a.X;
                        double chordY = b.Y - a.Y;
                        double square = chordX * chordX + chordY * chordY;

                        // The bulge of an arc is twice its height over its chord, positive where it runs anticlockwise.
                        double bulge =
                            square > 0.0 ? 2.0 * ((m.X - a.X) * chordY - (m.Y - a.Y) * chordX) / square : 0.0;
                        flat.AddVertexAt(index++, new GeoPoint2(a.X, a.Y), bulge, 0.0, 0.0);
                    }
                }

                return flat;
            }

            // The text's baseline and the direction its letters stand in, projected: the angle, height, width factor and slant
            // that draw what is seen from above.
            private void FlattenText(DxfDBText text)
            {
                Radii(text.Normal, 1.0, out GeoVector3 x, out GeoVector3 y);
                GeoVector3 along = x * Math.Cos(text.Rotation) + y * Math.Sin(text.Rotation);
                GeoVector3 up = y * Math.Cos(text.Rotation) - x * Math.Sin(text.Rotation);
                GeoVector3 u = Down(text.IsMirroredInX ? along * -1.0 : along);
                GeoVector3 s = Down(up + along * Math.Tan(text.Oblique));

                if (u.Length <= _near || Math.Abs(u.X * s.Y - u.Y * s.X) <= _near)
                {
                    // Seen edge on there is nothing to read; the words stay, level, where they stood.
                    u = new GeoVector3(1, 0, 0);
                    s = new GeoVector3(0, 1, 0);
                }

                GeoVector3 unit = u.Normalize();
                double tall = (unit.X * s.Y - unit.Y * s.X);
                bool mirrored = tall < 0.0;

                if (mirrored)
                {
                    unit = unit * -1.0;
                    tall = -tall;
                }

                GeoPoint3 position = Down(text.Position);
                GeoPoint3 aligned = Down(text.AlignmentPoint);
                double height = text.Height;
                double width = text.WidthFactor * u.Length / tall;
                bool anchored = !text.IsDefaultAlignment;
                text.Normal = new GeoVector3(0, 0, 1);
                text.Rotation = Turns(Math.Atan2(unit.Y, unit.X));
                text.Height = height * tall;
                text.WidthFactor = width;
                text.Oblique = Math.Atan2(s.DotProduct(unit), tall);
                text.IsMirroredInX = mirrored;
                text.Position = position;

                if (anchored)
                {
                    text.AlignmentPoint = aligned;
                }
            }

            private void FlattenMText(DxfMText words)
            {
                GeoVector3 along = Down(words.ReadingDirection);

                if (along.Length <= _near)
                {
                    along = new GeoVector3(1, 0, 0);
                }

                GeoVector3 up = Down(words.Normal.CrossProduct(words.ReadingDirection).Normalize());
                GeoVector3 unit = along.Normalize();
                double tall = Math.Abs(unit.X * up.Y - unit.Y * up.X);
                double scale = tall <= _near ? 1.0 : tall;
                GeoPoint3 location = Down(words.Location);
                double height = words.TextHeight;
                double width = words.Width;
                words.Normal = new GeoVector3(0, 0, 1);
                words.Rotation = Math.Atan2(unit.Y, unit.X);
                words.TextHeight = height * scale;
                words.Width = width * along.Length;
                words.Location = location;
            }

            private bool IsUp(GeoVector3 normal) =>
                Math.Abs(normal.X) <= _near && Math.Abs(normal.Y) <= _near && normal.Z > 0.0;

            private static GeoPoint3 Down(GeoPoint3 point) => new GeoPoint3(point.X, point.Y, 0.0);

            private static GeoVector3 Down(GeoVector3 vector) => new GeoVector3(vector.X, vector.Y, 0.0);

            private static GeoVector3? NormalOf(DxfEntity entity)
            {
                switch (entity)
                {
                    case DxfLine line:
                        return line.Normal;
                    case DxfArc arc:
                        return arc.Normal;
                    case DxfCircle circle:
                        return circle.Normal;
                    case DxfEllipse ellipse:
                        return ellipse.Normal;
                    case DxfPolyline polyline:
                        return polyline.Normal;
                    case DxfPolyline2d heavy:
                        return heavy.Normal;
                    case DxfDBPoint point:
                        return point.Normal;
                    case DxfDBText text:
                        return text.Normal;
                    case DxfMText words:
                        return words.Normal;
                    case DxfBlockReference insert:
                        return insert.Normal;
                    case DxfHatch hatch:
                        return hatch.Normal;
                    case DxfSolid solid:
                        return solid.Normal;
                    case DxfDimension dimension:
                        return dimension.Normal;
                    case DxfLeader leader:
                        return leader.Normal;
                    case DxfMLeader mleader:
                        return mleader.Normal;
                    case DxfTable table:
                        return table.Normal;
                    default:
                        return null;
                }
            }

            private static double ThicknessOf(DxfEntity entity)
            {
                switch (entity)
                {
                    case DxfLine line:
                        return line.Thickness;
                    case DxfArc arc:
                        return arc.Thickness;
                    case DxfCircle circle:
                        return circle.Thickness;
                    case DxfPolyline polyline:
                        return polyline.Thickness;
                    case DxfPolyline2d heavy:
                        return heavy.Thickness;
                    case DxfDBPoint point:
                        return point.Thickness;
                    case DxfDBText text:
                        return text.Thickness;
                    case DxfSolid solid:
                        return solid.Thickness;
                    default:
                        return 0.0;
                }
            }

            private static void SetThickness(DxfEntity entity)
            {
                switch (entity)
                {
                    case DxfLine line:
                        line.Thickness = 0.0;
                        break;
                    case DxfArc arc:
                        arc.Thickness = 0.0;
                        break;
                    case DxfCircle circle:
                        circle.Thickness = 0.0;
                        break;
                    case DxfPolyline polyline:
                        polyline.Thickness = 0.0;
                        break;
                    case DxfPolyline2d heavy:
                        heavy.Thickness = 0.0;
                        break;
                    case DxfDBPoint point:
                        point.Thickness = 0.0;
                        break;
                    case DxfDBText text:
                        text.Thickness = 0.0;
                        break;
                    case DxfSolid solid:
                        solid.Thickness = 0.0;
                        break;
                }
            }

            // The heights off the XY plane that say where an object stands.
            private static IEnumerable<double> Heights(DxfEntity entity)
            {
                switch (entity)
                {
                    case DxfLine line:
                        return new[] { line.StartPoint.Z, line.EndPoint.Z };
                    case DxfPolyline3d chain:
                        return chain.Cast<DxfPolylineVertex3d>().Select(v => v.Position.Z).ToList();
                    case DxfSpline spline:
                        return Enumerable
                            .Range(0, spline.NumControlPoints)
                            .Select(i => spline.GetControlPointAt(i).Z)
                            .Concat(Enumerable.Range(0, spline.NumFitPoints).Select(i => spline.GetFitPointAt(i).Z))
                            .ToList();
                    case DxfCircle circle:
                        return new[] { circle.Center.Z };
                    case DxfArc arc:
                        return new[] { arc.Center.Z };
                    case DxfEllipse ellipse:
                        return new[] { ellipse.Center.Z, ellipse.MajorAxis.Z };
                    case DxfDBPoint point:
                        return new[] { point.Position.Z };
                    case DxfDBText text:
                        return new[] { text.Position.Z };
                    case DxfMText words:
                        return new[] { words.Location.Z };
                    case DxfBlockReference insert:
                        return new[] { insert.Position.Z };
                    case DxfHatch hatch:
                        return new[] { hatch.Elevation };
                    // A table's extents need the fonts; where it stands says enough.
                    case DxfTable table:
                        return new[] { table.Position.Z };
                    case DxfPolyline polyline:
                        return new[] { polyline.Elevation };
                    case DxfPolyline2d heavy:
                        return new[] { heavy.Elevation };
                    case DxfXline xline:
                        return new[] { xline.BasePoint.Z, xline.UnitDir.Z };
                    case DxfRay ray:
                        return new[] { ray.BasePoint.Z, ray.UnitDir.Z };
                    default:
                        GeoAabb3 box = entity.GeometricExtents;
                        return box.IsEmpty ? Array.Empty<double>() : new[] { box.Min.Z, box.Max.Z };
                }
            }
        }
    }
}
