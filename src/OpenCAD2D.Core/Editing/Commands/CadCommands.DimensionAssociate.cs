using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// DIMREASSOCIATE and DIMDISASSOCIATE (-DIMDISASSOCIATE at the command line): a dimension tied to new points of objects, or
    /// untied, as AutoCAD 2021's, each one step of undo; and DIMREGEN, which brings the dimensions on a layout tied through a
    /// viewport to where the viewport shows their objects now.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddDimensionAssociationTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("DIMREASSOCIATE", DimReassociate, true));
            registry.Add(new CadCommand("DIMDISASSOCIATE", DimDisassociate, true));
            registry.Add(new CadCommand("-DIMDISASSOCIATE", DimDisassociate, true));
            registry.Add(new CadCommand("DIMREGEN", DimRegen, true));
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "DIMASSOC",
                    true,
                    0,
                    2,
                    s => s.Document.Database.DimAssoc,
                    (c, v) => c.Database.DimAssoc = v,
                    "$DIMASSOC"
                )
            );
        }

        /// <summary>
        /// DIMREASSOCIATE: the dimensions selected, then for each its points asked again, as AutoCAD asks them: a linear or an
        /// aligned one "Specify first extension line origin or [Select object] &lt;next&gt;:" and "Specify second extension line
        /// origin &lt;next&gt;:", Select object tying both to a line, a polyline segment, an arc or a circle; a radius or a diameter "Select arc or circle
        /// &lt;next&gt;:"; an angle of an arc "Select arc &lt;next&gt;:". A point picked with an object snap ties that point
        /// there and the dimension moves to it; Enter keeps the point as it is tied, and a point given with no snap of an
        /// object keeps it too. Other dimensions are passed over.
        /// </summary>
        private static IEnumerable<CadPrompt> DimReassociate(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf("Select objects", e => e is DxfDimension))
            {
                yield return prompt;
            }

            var dimensions = new List<string>();

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (
                    entity is DxfRotatedDimension
                    || entity is DxfAlignedDimension
                    || entity is DxfRadialDimension
                    || entity is DxfDiametricDimension
                    || entity is DxfPoint3AngularDimension
                )
                {
                    dimensions.Add(handle);
                }
            }

            foreach (string handle in dimensions)
            {
                var dimension = (DxfDimension)c.Document.FindEntity(handle);

                if (dimension == null)
                {
                    continue;
                }

                var references = new Dictionary<int, DxfOsnapPointRef>();
                bool changed = false;

                foreach (DxfOsnapPointRef reference in dimension.DimAssoc?.PointReferences ?? new DxfOsnapPointRef[0])
                {
                    references[reference.PointIndex] = reference;
                }

                if (dimension is DxfRotatedDimension || dimension is DxfAlignedDimension)
                {
                    yield return CadPrompt.ForPoint(
                        "Specify first extension line origin",
                        null,
                        new[] { "Select object" },
                        "next"
                    );

                    if (c.Input.Is("Select object"))
                    {
                        while (true)
                        {
                            yield return CadPrompt.ForEntity("Select object");

                            if (c.Input.Kind != CadInputKind.Selection)
                            {
                                break;
                            }

                            DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);
                            GeoPoint2? pickedAt = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;

                            if (
                                TryDimObject(
                                    c,
                                    picked,
                                    pickedAt,
                                    false,
                                    out GeoPoint2 p1,
                                    out GeoPoint2 p2,
                                    out DxfOsnapPointRef[] tied,
                                    out DxfCircle circle
                                )
                            )
                            {
                                if (circle != null)
                                {
                                    if (dimension is DxfRotatedDimension rotated)
                                    {
                                        // AutoCAD 2021 (probe_review2.out): rotated DIMLINEARs tie a circle to the
                                        // horizontal quadrants (0, pi) only at rotation 0, and to the vertical quadrants
                                        // (pi/2, 3*pi/2) for every other rotation (measured at 15, 30, 45, 60, 120, 150,
                                        // 165, 180 and -15..-60 degrees).
                                        double rot = rotated.Rotation % (2.0 * Math.PI);

                                        if (rot < 0.0)
                                        {
                                            rot += 2.0 * Math.PI;
                                        }

                                        bool horizontal =
                                            rot <= c.Session.Tolerance.EqualAngleRad
                                            || (2.0 * Math.PI - rot) <= c.Session.Tolerance.EqualAngleRad;
                                        double angle = horizontal ? 0.0 : Math.PI / 2.0;
                                        CircleDiameter(
                                            circle,
                                            P2(circle.Center) + new GeoVector2(Math.Cos(angle), Math.Sin(angle)),
                                            out p1,
                                            out p2
                                        );
                                    }
                                    else if (dimension is DxfAlignedDimension alignedDim)
                                    {
                                        GeoVector2 span = P2(alignedDim.XLine2Point) - P2(alignedDim.XLine1Point);

                                        if (span.Length > c.Session.Tolerance.EqualPoint)
                                        {
                                            CircleDiameter(circle, P2(circle.Center) - span, out p1, out p2);
                                        }
                                    }

                                    tied = CircleTies(c, circle, p1, p2);
                                }

                                references[0] = tied[0];
                                references[1] = tied[1];
                                changed = true;
                                break;
                            }

                            c.Write("Object selected is not a line, arc or circle");
                        }
                    }
                    else
                    {
                        changed |= Take(c, references, 0);
                        yield return CadPrompt.ForPoint("Specify second extension line origin", null, null, "next");
                        changed |= Take(c, references, 1);
                    }
                }
                else if (dimension is DxfPoint3AngularDimension)
                {
                    yield return CadPrompt.ForEntity("Select arc", null, "next");

                    if (
                        c.Input.Kind == CadInputKind.Selection
                        && c.Document.FindEntity(c.Input.Handles[0]) is DxfArc arc
                    )
                    {
                        foreach (DxfOsnapPointRef reference in CadDimAssociation.ArcEnds(arc))
                        {
                            references[reference.PointIndex] = reference;
                        }

                        changed = true;
                    }
                }
                else
                {
                    yield return CadPrompt.ForEntity("Select arc or circle", null, "next");

                    if (c.Input.Kind == CadInputKind.Selection)
                    {
                        DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                        if (picked is DxfCircle || picked is DxfArc)
                        {
                            references[1] = CadDimAssociation.CenterOf(picked)[0];
                            changed = true;
                        }
                        else
                        {
                            c.Write("Object selected is not a circle or arc.");
                        }
                    }
                }

                if (!changed || references.Count == 0)
                {
                    continue;
                }

                var list = new List<DxfOsnapPointRef>(references.Values);
                list.Sort((a, b) => a.PointIndex.CompareTo(b.PointIndex));
                c.Apply(
                    new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Associative", null, "Yes") },
                    s =>
                    {
                        if (!s.IsHandled(handle))
                        {
                            CadDimAssociation.Reassociate(
                                s.Document,
                                (DxfDimension)s.Document.FindEntity(handle),
                                list
                            );
                        }
                    }
                );
            }
        }

        /// <summary>Takes the point just given for a point of the dimension: tied where it was snapped to an object followed.</summary>
        private static bool Take(CadCommandContext c, Dictionary<int, DxfOsnapPointRef> references, int index)
        {
            if (!c.Input.IsPoint)
            {
                return false;
            }

            DxfOsnapPointRef reference = CadDimAssociation.FromSnap(c.Document, index, c.Input.Snap);

            if (reference == null)
            {
                c.Write("The point is on no object to tie it to.");
                return false;
            }

            references[index] = reference;
            return true;
        }

        /// <summary>
        /// DIMREGEN: the dimensions on layouts tied through a viewport to objects of model space (trans-spatial association)
        /// moved to where their viewport shows the objects now, as AutoCAD 2021's, which has no prompt and says nothing: after a
        /// viewport was zoomed or panned its dimensions stay where they were until then. The line of a dimension keeps its
        /// distance on the sheet and its size is the model's at the scale the viewport has now. One step of undo, made where
        /// there is such a dimension.
        /// </summary>
        private static IEnumerable<CadPrompt> DimRegen(CadCommandContext c)
        {
            List<string> tied = CadDimAssociation.TiedThroughViewports(c.Document);

            if (tied.Count == 0)
            {
                yield break;
            }

            var allowed = new List<string>();
            var planned = new List<CadEditRecord>();

            foreach (string handle in tied)
            {
                var record = new CadEditRecord(
                    CadEditRecordKind.Reshaped,
                    handle,
                    CadDimAssociation.RegenerateProperty
                );

                if (
                    c.Document.FindEntity(handle) is DxfDimension entity
                    && c.Document.EditGate.Allows(c.Document, entity, record, out _)
                )
                {
                    allowed.Add(handle);
                    planned.Add(record);
                }
            }

            if (allowed.Count == 0)
            {
                yield break;
            }

            c.Apply(planned, s =>
            {
                foreach (string handle in allowed)
                {
                    if (!s.IsHandled(handle))
                    {
                        CadDimAssociation.Regenerate(s.Document, handle);
                    }
                }
            });
        }

        /// <summary>
        /// DIMDISASSOCIATE: the associative dimensions selected untied from their objects, keeping their points, as AutoCAD's,
        /// which then says how many: "2 disassociated."; the others passed over.
        /// </summary>
        private static IEnumerable<CadPrompt> DimDisassociate(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf("Select objects", e => e is DxfDimension))
            {
                yield return prompt;
            }

            var tied = new List<string>();

            foreach (string handle in c.Selected)
            {
                if (c.Document.FindEntity(handle) is DxfDimension dimension && dimension.DimAssoc != null)
                {
                    tied.Add(handle);
                }
            }

            int disassociated = 0;

            if (tied.Count > 0)
            {
                var planned = new List<CadEditRecord>();

                foreach (string handle in tied)
                {
                    planned.Add(
                        new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Associative", "Yes", "No")
                    );
                }

                CadEditResult applied = c.Apply(planned, s =>
                {
                    foreach (string handle in tied)
                    {
                        if (!s.IsHandled(handle))
                        {
                            ((DxfDimension)s.Document.FindEntity(handle)).ReleaseDimAssoc();
                        }
                    }
                });

                if (applied.Succeeded)
                {
                    disassociated = tied.Count;
                }
            }

            c.Write(disassociated.ToString(CultureInfo.InvariantCulture) + " disassociated.");
        }
    }
}
