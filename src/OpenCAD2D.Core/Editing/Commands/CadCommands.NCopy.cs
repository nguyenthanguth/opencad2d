using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
            c.Write("Current setting: " + (bind ? "Bind" : "Insert"));

            var picked = new List<CadDocument.NestedObject>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            while (true)
            {
                yield return CadPrompt.ForEntity("Select nested objects to copy", new[] { "Settings" });

                if (c.Input.Is("Settings"))
                {
                    yield return CadPrompt.ForKeyword(
                        "Enter setting for copying nested objects",
                        new[] { "Insert", "Bind" },
                        bind ? "Bind" : "Insert"
                    );

                    if (c.Input.Is("Insert") || c.Input.Is("Bind"))
                    {
                        bind = c.Input.Is("Bind");
                        c.Remember(NCopyBindKey, bind ? 1.0 : 0.0);
                    }

                    c.Write("Current setting: " + (bind ? "Bind" : "Insert"));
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
                            ? "1 found"
                            : "1 found, " + picked.Count.ToString(CultureInfo.InvariantCulture) + " total"
                    );
                }
            }

            var sources = picked
                .Where(p => !(p.Entity is DxfAttributeReference))
                .Select(p => NestedSource.Of(p, bind))
                .Where(s => s != null)
                .ToList();
            int invalid = picked.Count - sources.Count;

            if (invalid > 0)
            {
                c.Write(invalid.ToString(CultureInfo.InvariantCulture) + " objects were invalid for COPY");
            }

            if (sources.Count == 0)
            {
                c.Write("No valid objects selected for NCOPY.");
                yield break;
            }

            c.Write(sources.Count.ToString(CultureInfo.InvariantCulture) + " object(s) copied.");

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
                foreach (GeoTransform3 move in moves)
                {
                    foreach (NestedSource source in sources)
                    {
                        foreach (DxfEntity copy in source.CopyInto(c.Space.Block))
                        {
                            copy.TransformBy(move);
                            s.Added(c.Space, copy);
                            made.Add(copy.Handle);
                        }
                    }
                }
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

            /// <summary>The object picked, placed; null where it cannot be put where it stands.</summary>
            internal static NestedSource Of(CadDocument.NestedObject found, bool bind)
            {
                try
                {
                    return found.Xref.Length == 0 ? Own(found) : FromXref(found, bind);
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

            internal IEnumerable<DxfEntity> CopyInto(DxfBlockTableRecord owner)
            {
                if (_carried != null)
                {
                    return _carried
                        .WblockCloneObjects(_carried.ModelSpace.Where(e => !e.IsErased).ToList(), owner)
                        .ToList();
                }

                var copies = new List<DxfEntity>();

                foreach (DxfEntity entity in _detached)
                {
                    var copy = (DxfEntity)entity.Clone();
                    owner.AppendEntity(copy);
                    copies.Add(copy);
                }

                CadLeaderNotes.PointToNone(copies);
                return copies;
            }

            // Down the references as EXPLODE takes them apart, one level at a time, keeping only the next one: a circle of a
            // block scaled unlike along its axes comes out as the ellipse it is drawn as. A MINSERT is not taken apart: under one
            // the object is put where the first cell has it.
            private static NestedSource Own(CadDocument.NestedObject found)
            {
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

                return new NestedSource { _detached = placed };
            }

            private static NestedSource FromXref(CadDocument.NestedObject found, bool bind)
            {
                var carried = new DxfDatabase(found.Owner.Version);

                foreach (DxfEntity copy in found.Owner.WblockCloneObjects(new[] { found.Entity }, carried.ModelSpace))
                {
                    if (copy is DxfCircle || copy is DxfArc || copy is DxfEllipse)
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

                return new NestedSource { _carried = carried };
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
