using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// NCOPY, as AutoCAD 2021 asks it: objects held in block references and external references are picked one by one,
    /// each copied to where it stands in the drawing, then moved as COPY moves a copy. It makes one copy unless Multiple is
    /// typed. A line of a block scaled by 2 and inserted at (100, 100) comes out as a line twice as long there.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The key of NCOPY's setting in <see cref="CadCommandSession.Remembered"/>: 0 Insert, 1 Bind.</summary>
        private const string NCopyBindKey = "ncopy.bind";

        private static IEnumerable<CadPrompt> NCopy(CadCommandContext c)
        {
            bool bind = c.Remembered(NCopyBindKey, 0.0) != 0.0;
            c.Write(CadTexts.Format("cmd.ncopy.current-setting", bind ? "Bind" : "Insert"));

            var picked = new List<CadDocument.NestedObject>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            while (true)
            {
                yield return CadPrompt.ForEntity(
                    CadTexts.Get("cmd.ncopy.select-nested-objects-to-copy"),
                    new[] { "Settings" }
                );

                if (c.Input.Is("Settings"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.ncopy.enter-setting-for-copying-nested-objects"),
                        new[] { "Insert", "Bind" },
                        bind ? "Bind" : "Insert"
                    );

                    if (c.Input.Is("Insert") || c.Input.Is("Bind"))
                    {
                        bind = c.Input.Is("Bind");
                        c.Remember(NCopyBindKey, bind ? 1.0 : 0.0);
                    }

                    c.Write(CadTexts.Format("cmd.ncopy.current-setting", bind ? "Bind" : "Insert"));
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    break;
                }

                // An object of a space, not held in a reference, is not one NCOPY takes.
                if (
                    !c.Input.IsPickedAt
                    || !(c.Document.FindEntity(c.Input.Handles[0]) is DxfBlockReference top)
                    || !(c.Document.FindNestedObject(top, c.Input.Point, c.Session.PickAperture) is var found)
                    || found == null
                )
                {
                    continue;
                }

                string key = string.Join(">", found.Chain.Select(r => r.Handle)) + ">" + found.Entity.Handle;

                if (seen.Add(key))
                {
                    picked.Add(found);
                    c.Write(
                        picked.Count == 1
                            ? CadCommandContext.Found(1)
                            : CadTexts.Join(
                                CadCommandContext.Found(1),
                                ", ",
                                CadTexts.Format("cmd.common.total", picked.Count.ToString(CultureInfo.InvariantCulture))
                            )
                    );
                }
            }

            var sources = picked.Select(p => NestedSource.Of(p, bind)).Where(s => s != null).ToList();
            int invalid = picked.Count - sources.Count;

            if (invalid > 0)
            {
                c.Write(CadTexts.Plural("cmd.ncopy.objects-were-invalid-for-copy", invalid));
            }

            if (sources.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.ncopy.no-valid-objects-selected-for-ncopy"));
                yield break;
            }

            c.Write(CadTexts.Plural("cmd.ncopy.object-s-copied", sources.Count));

            foreach (
                CadPrompt prompt in CopyToPoints(
                    c,
                    move => PlaceNested(c, sources, new[] { move }),
                    moves => PlaceNested(c, sources, moves),
                    true,
                    true,
                    false
                )
            )
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// A TEXT as it is seen where a mirrored reference draws it, reading backwards from the same point; null for one not
        /// mirrored. Words right justified at (90, 0) out of a block inserted with X -1 run from there to the right, as drawn,
        /// where a copy turned readable runs to the left of it.
        /// </summary>
        internal static DxfDBText SeenInMirror(DxfEntity entity, GeoTransform3 placing)
        {
            if (!(entity is DxfDBText text) || !NestedSource.Mirrors(placing))
            {
                return null;
            }

            var copy = (DxfDBText)Placed(text, placing);
            NestedSource.TakeMirroredLook(text, placing, copy);
            return copy;
        }

        /// <summary>Adds the objects picked to the space worked in, once at each move; what was added.</summary>
        private static List<string> PlaceNested(
            CadCommandContext c,
            IReadOnlyList<NestedSource> sources,
            IReadOnlyList<GeoTransform3> moves
        )
        {
            var made = new List<string>();
            CadEditResult result = c.Apply(null, s =>
            {
                var dimensions = new List<DxfDimension>();

                foreach (GeoTransform3 move in moves)
                {
                    foreach (NestedSource source in sources)
                    {
                        foreach (DxfEntity copy in source.CopyInto(c.Space.Block, c.Document))
                        {
                            copy.TransformBy(move);
                            s.Added(c.Space, copy);
                            made.Add(copy.Handle);

                            // The library leaves the picture of a dimension sharing its picture with the definition's where
                            // the definition has it.
                            if (copy is DxfDimension dimension && source.Placing != null)
                            {
                                dimensions.Add(dimension);
                            }
                        }
                    }
                }

                RedrawDimensions(s.Database, dimensions);
            });
            return result.Succeeded ? made : new List<string>();
        }

        /// <summary>
        /// One object NCOPY copies, held where it stands in the drawing: detached copies for an object of the drawing's own
        /// blocks, or, for one of an external reference, a drawing of its own holding the object with its layer and styles.
        /// </summary>
        private sealed class NestedSource
        {
            private List<DxfEntity> _detached;
            private DxfDatabase _carried;

            // A table is placed once it is in the drawing with a picture of its own, which turns and scales with it.
            private GeoTransform3 _table;

            /// <summary>Where the drawing's own blocks place the object; null for one of an external reference.</summary>
            internal GeoTransform3 Placing { get; private set; }

            /// <summary>The object picked, placed; null where it cannot be put where it stands.</summary>
            internal static NestedSource Of(CadDocument.NestedObject found, bool bind)
            {
                // An attribute of a reference of the space itself stands in the space, in no block: NCOPY does not take it.
                if (found.Entity is DxfAttributeReference && found.Chain.Count < 2)
                {
                    return null;
                }

                if (found.Entity is DxfTable table && !CadTableEditor.CanDraw(table))
                {
                    return null;
                }

                // What the library cannot move cannot be put where the copy is to go.
                if (!CadBodies.Goes(found.Entity, GeoTransform3.Translation(GeoVector3.XAxis)))
                {
                    return null;
                }

                try
                {
                    if (found.Xref.Length != 0)
                    {
                        return FromXref(found, bind);
                    }

                    NestedSource own = Own(found);
                    own.Placing = found.Placing;
                    return own;
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    return null;
                }
            }

            internal IEnumerable<DxfEntity> CopyInto(DxfBlockTableRecord owner, CadDocument document)
            {
                var copies = new List<DxfEntity>();

                // An object of a block goes into the space.
                using IDisposable lent = CadDefinitionWords.Measuring(
                    document,
                    document.Database,
                    _carried != null ? _carried.ModelSpace : _detached
                );

                if (_carried != null)
                {
                    copies.AddRange(
                        _carried.WblockCloneObjects(_carried.ModelSpace.Where(e => !e.IsErased).ToList(), owner)
                    );
                }
                else
                {
                    foreach (DxfEntity entity in _detached)
                    {
                        var copy = (DxfEntity)entity.Clone();
                        owner.AppendEntity(copy);
                        copies.Add(copy);
                    }

                    CadLeaderNotes.LetGo(copies);
                }

                if (_table is GeoTransform3 placing)
                {
                    // The library places it as AutoCAD 2021's NCOPY does, and raises the rows its words no longer fit where it has
                    // fonts to measure in.
                    using var measuring = new Lisp.LispActiveX.MeasuringScope(document);

                    foreach (DxfTable table in copies.OfType<DxfTable>())
                    {
                        CadTableEditor.GiveOwnPicture(table, document);
                        table.PlaceAsNestedCopy(Square(table, placing));
                    }
                }

                return copies;
            }

            // A sheared placing made square for a table, as AutoCAD 2021's NCOPY places one out of a sheared insert: the image of
            // its direction as it is, and the way across it as long as its image but at a right angle. The library takes no
            // shear; one that keeps the right angle comes back as it was.
            private static GeoTransform3 Square(DxfTable table, GeoTransform3 placing)
            {
                GeoPoint3 position = table.Position;
                GeoVector3 along = table.Direction.Divide(table.Direction.Length);
                GeoVector3 across = table.Normal.CrossProduct(along);
                GeoPoint3 origin = placing.Transform(position);
                GeoVector3 x = placing.Transform(position + along) - origin;
                GeoVector3 y = placing.Transform(position + across) - origin;

                if (Math.Abs(x.DotProduct(y)) <= Tolerance.Default.EqualVector * x.Length * y.Length)
                {
                    return placing;
                }

                GeoVector3 up = x.CrossProduct(y);
                up = up.Divide(up.Length);
                up = up.DotProduct(placing.Transform(position + table.Normal) - origin) < 0.0 ? up.Multiply(-1.0) : up;
                GeoVector3[] from = { along, across, table.Normal };
                GeoVector3[] to = { x, up.CrossProduct(x).Multiply(y.Length / x.Length), up };
                var square = new double[4, 4];

                for (int i = 0; i < 3; i++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        square[i, j] = Enumerable.Range(0, 3).Sum(k => Part(to[k], i) * Part(from[k], j));
                    }

                    square[i, 3] =
                        Part(origin.ToVector(), i)
                        - Enumerable.Range(0, 3).Sum(j => square[i, j] * Part(position.ToVector(), j));
                }

                square[3, 3] = 1.0;
                return new GeoTransform3(square);

                double Part(GeoVector3 v, int i) =>
                    i == 0 ? v.X
                    : i == 1 ? v.Y
                    : v.Z;
            }

            // Down the references as EXPLODE takes them apart, one level at a time, keeping only the next one: a circle of a
            // block scaled unlike along its axes comes out as the ellipse it is drawn as. A MINSERT is not taken apart: under one
            // the object is put where the first cell has it.
            private static NestedSource Own(CadDocument.NestedObject found)
            {
                // An attribute stands beside its reference, not in a block: where the pick found it, it is placed.
                if (found.Entity is DxfAttributeReference attribute)
                {
                    return new NestedSource
                    {
                        _detached = new List<DxfEntity> { PlacedText(DefinitionOf(attribute), found.Placing) },
                    };
                }

                if (found.Entity is DxfTable table)
                {
                    return new NestedSource
                    {
                        _detached = new List<DxfEntity> { table },
                        _table = found.Placing,
                    };
                }

                DxfBlockReference reference = found.Chain[0];

                for (int i = 1; reference != null && i < found.Chain.Count; i++)
                {
                    DxfBlockReference next = found.Chain[i];
                    reference =
                        reference is DxfMInsertBlock
                            ? null
                            : reference
                                .ExplodeKeeping((e, t) => ReferenceEquals(e, next))
                                .OfType<DxfBlockReference>()
                                .FirstOrDefault();
                }

                DxfEntity wanted = found.Entity;
                List<DxfEntity> placed =
                    reference == null || reference is DxfMInsertBlock
                        ? new List<DxfEntity>()
                        : reference.ExplodeKeeping((e, t) => ReferenceEquals(e, wanted)).ToList();

                if (placed.Count == 0)
                {
                    // Layer 0 and ByBlock stay: AutoCAD 2021 keeps them under a MINSERT.
                    placed.Add(Placed(wanted, found.Placing));
                }

                // A text out of a mirrored reference keeps the look it has there, unlike EXPLODE, which makes it readable.
                if (wanted is DxfDBText text && placed[0] is DxfDBText kept && Mirrors(found.Placing))
                {
                    TakeMirroredLook(text, found.Placing, kept);
                }

                return new NestedSource { _detached = placed };
            }

            // Gives a placed copy the look a text has in a mirrored reference. The words are placed from a copy of their
            // lettering in no drawing.
            internal static void TakeMirroredLook(DxfDBText text, GeoTransform3 placing, DxfDBText copy)
            {
                var words = new DxfDBText();
                CopyLettering(text, words);
                CopyLettering((DxfDBText)PlacedText(words, placing), copy);

                // Justified words are held at the image of their point whatever fonts are at hand: placed as words turned
                // readable, "Right" held at (90, 0) would be held at its far end and drawn past it.
                if (!text.IsDefaultAlignment)
                {
                    copy.AlignmentPoint = placing.Transform(text.AlignmentPoint);
                }
            }

            // A TEXT or attribute definition put where it stands. Out of a mirrored reference AutoCAD 2021's console copied it
            // as it stands there, reading backwards, written upside down and turned: an attribute definition at (10, 60) of a
            // block inserted at (100, 0) with X -1 comes at (90, 60), rotation 180, group 71 4, normal +Z. The library's
            // transform turns the words over to keep them readable, so its copy gives their size alone: their points are the
            // images of the text's, their turn that of its baseline, and they are written upside down once more. A tilted
            // plane is no different: its normal is the image's, on the side the text's own normal goes to.
            private static DxfEntity PlacedText(DxfDBText text, GeoTransform3 placing)
            {
                var copy = (DxfDBText)Placed(text, placing);

                if (!Mirrors(placing))
                {
                    return copy;
                }

                GeoVector3 Carried(GeoVector3 local)
                {
                    GeoPoint3 way = DxfEntity.OcsToWorld(text.Normal, new GeoPoint3(local.X, local.Y, local.Z));
                    return placing.Transform(new GeoVector3(way.X, way.Y, way.Z));
                }

                double cos = Math.Cos(text.Rotation);
                double sin = Math.Sin(text.Rotation);
                GeoVector3 along = Carried(new GeoVector3(cos, sin, 0.0)).Normalize();
                GeoVector3 above = Carried(new GeoVector3(-sin, cos, 0.0));
                GeoVector3 normal = along.CrossProduct(above).Normalize();

                if (normal.DotProduct(placing.Transform(text.Normal)) < 0.0)
                {
                    normal = normal.Negate();
                }

                GeoPoint3 run = DxfEntity.WorldToOcs(normal, new GeoPoint3(along.X, along.Y, along.Z));
                double turn = Math.Atan2(run.Y, run.X);
                copy.Normal = normal;
                copy.Position = placing.Transform(text.Position);

                if (!text.IsDefaultAlignment)
                {
                    copy.AlignmentPoint = placing.Transform(text.AlignmentPoint);
                }

                copy.Rotation = turn < 0.0 ? turn + (2.0 * Math.PI) : turn % (2.0 * Math.PI);
                copy.Oblique = text.Oblique;
                copy.IsMirroredInX = text.IsMirroredInX;

                // Upside down where the normal does not stand on the side that keeps the up of the words above their baseline.
                bool below = normal.CrossProduct(along).DotProduct(above) < 0.0;
                copy.IsMirroredInY = text.IsMirroredInY != below;
                return copy;
            }

            internal static bool Mirrors(GeoTransform3 placing)
            {
                GeoPoint3 origin = placing.Transform(new GeoPoint3(0.0, 0.0, 0.0));
                GeoVector3 x = placing.Transform(new GeoPoint3(1.0, 0.0, 0.0)) - origin;
                GeoVector3 y = placing.Transform(new GeoPoint3(0.0, 1.0, 0.0)) - origin;
                GeoVector3 z = placing.Transform(new GeoPoint3(0.0, 0.0, 1.0)) - origin;
                return x.DotProduct(y.CrossProduct(z)) < 0.0;
            }

            private static NestedSource FromXref(CadDocument.NestedObject found, bool bind)
            {
                var carried = new DxfDatabase(found.Owner.Version);

                // An attribute is not cloned alone: the reference that holds it brings its layer and its text style.
                var attribute = found.Entity as DxfAttributeReference;
                DxfBlockReference holder = attribute == null ? null : found.Chain[found.Chain.Count - 1];
                DxfEntity brought = (DxfEntity)holder ?? found.Entity;

                foreach (DxfEntity copy in found.Owner.WblockCloneObjects(new[] { brought }, carried.ModelSpace))
                {
                    if (copy is DxfTable)
                    {
                        // Placed once it is in the drawing (CopyInto).
                        continue;
                    }

                    if (attribute != null)
                    {
                        if (copy is DxfBlockReference held)
                        {
                            int index = holder
                                .AttributeCollection.Cast<DxfAttributeReference>()
                                .TakeWhile(a => !ReferenceEquals(a, attribute))
                                .Count();
                            DxfAttributeDefinition definition = DefinitionOf(
                                held.AttributeCollection.Cast<DxfAttributeReference>().ElementAt(index)
                            );
                            carried.ModelSpace.AppendEntity(definition);
                            definition.TransformBy(found.Placing);
                            held.Erase();
                        }
                    }
                    else if (copy is DxfCircle || copy is DxfArc || copy is DxfEllipse)
                    {
                        carried.ModelSpace.AppendEntity(Placed(copy, found.Placing));
                        copy.Erase();
                    }
                    else
                    {
                        copy.TransformBy(found.Placing);
                    }
                }

                if (bind)
                {
                    BindNames(carried, found.Xref + "$0$");
                }

                return new NestedSource
                {
                    _carried = carried,
                    _table = found.Entity is DxfTable ? found.Placing : null,
                };
            }

            // AutoCAD 2021's console copied an attribute picked in a reference as an attribute definition of its tag, its
            // value the default and the prompt.
            private static DxfAttributeDefinition DefinitionOf(DxfAttributeReference attribute)
            {
                var definition = new DxfAttributeDefinition();
                definition.SetPropertiesFrom(attribute);
                CopyLettering(attribute, definition);
                definition.Tag = attribute.Tag;
                definition.Prompt = attribute.TextString;
                definition.Invisible = attribute.Invisible;
                definition.LockPositionInBlock = attribute.LockPositionInBlock;

                if (attribute.IsMTextAttribute && attribute.MTextAttribute is DxfMText lines)
                {
                    definition.MTextAttributeDefinition = (DxfMText)lines.Clone();
                }

                return definition;
            }

            // Bind names what came with the object after its reference, as AutoCAD 2021 does: the layer XL of ref as
            // ref$0$XL, and a dimension style alike; a block it brings, an arrowhead, comes as $0$NB. A multileader style keeps
            // its name. Layer 0, ByLayer, ByBlock and Continuous stay what they are.
            private static void BindNames(DxfDatabase carried, string prefix)
            {
                foreach (DxfLayerTableRecord layer in carried.LayerTable.ToList())
                {
                    if (
                        layer.Name != "0"
                        && !string.Equals(layer.Name, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        layer.Name = prefix + layer.Name;
                    }
                }

                foreach (DxfLinetypeTableRecord linetype in carried.LinetypeTable.ToList())
                {
                    if (
                        !string.Equals(linetype.Name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(linetype.Name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(linetype.Name, "Continuous", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        linetype.Name = prefix + linetype.Name;
                    }
                }

                foreach (DxfDimStyleTableRecord style in carried.DimStyleTable.ToList())
                {
                    style.Name = prefix + style.Name;
                }

                foreach (DxfBlockTableRecord block in carried.BlockTable.ToList())
                {
                    if (!block.IsLayout && !block.Name.StartsWith("*", StringComparison.Ordinal))
                    {
                        block.Name = "$0$" + block.Name;
                    }
                }

                foreach (DxfTextStyleTableRecord style in carried.TextStyleTable.ToList())
                {
                    if (!string.IsNullOrEmpty(style.Name) && !style.IsShapeFile)
                    {
                        style.Name = prefix + style.Name;
                    }
                }
            }
        }
    }
}
