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
    /// DIMREASSOCIATE and DIMDISASSOCIATE: a dimension tied to new points of objects, or untied, as AutoCAD 2021's, each one
    /// step of undo; DIMREGEN, which brings the dimensions on a layout tied through a viewport to where the viewport shows
    /// their objects now; and DIMASSOC / legacy DIMASO.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddDimensionAssociationTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("DIMREASSOCIATE", DimReassociate, true));
            registry.Add(new CadCommand("DIMDISASSOCIATE", DimDisassociate, true));
            registry.Add(new CadCommand("DIMREGEN", DimRegen, true));
            registry.AddVariable(
                CadSystemVariable.Switch(
                    "DIMASO",
                    true,
                    s => s.Document.Database.Dimaso,
                    (c, v) =>
                    {
                        c.Database.Dimaso = v;
                        c.Database.DimAssoc = v ? 1 : 0;
                    },
                    "$DIMASO",
                    shouldStore: (s, v) =>
                        s.Document.Database.Dimaso != v || s.Document.Database.DimAssoc != (v ? 1 : 0),
                    onApplied: (c, v) =>
                        c.Write(
                            CadTexts.Format(
                                "cmd.dimension-associate.dimaso-support-will-be-discontinued-dimassoc",
                                (v ? "1." : "0.")
                            )
                        )
                )
            );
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
        /// DIMREASSOCIATE: writes "Select dimensions to reassociate ...", selects dimensions (or all disassociated
        /// dimensions in the current space via [Disassociated]), then asks each selected dimension for its points again
        /// as AutoCAD 2021 asks them across all dimension kinds: linear/aligned, 2-line angular, 3-point/arc/circle
        /// angular, radial/diameter/jogged, arc length, and ordinate.
        /// </summary>
        private static IEnumerable<CadPrompt> DimReassociate(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.dimension-associate.select-dimensions-to-reassociate"));

            foreach (
                CadPrompt prompt in c.SelectObjectsOf(
                    CadTexts.Get("cmd.common.select-objects"),
                    e => e is DxfDimension,
                    new[] { "Disassociated" }
                )
            )
            {
                yield return prompt;
            }

            var dimensions = new List<string>();

            if (c.Input.Is("Disassociated"))
            {
                Func<string, bool> refEditLocked = c.Document.RefEditLockTest();

                foreach (DxfEntity entity in c.Space.Block)
                {
                    if (
                        entity is DxfDimension dim
                        && !dim.IsErased
                        && !CadDimAssociation.IsFullyAssociative(dim)
                        && !CadCommandContext.IsOnLockedLayer(c.Document, dim, dim.Handle, refEditLocked)
                    )
                    {
                        dimensions.Add(dim.Handle);
                    }
                }
            }
            else
            {
                foreach (string handle in c.Selected)
                {
                    if (c.Document.FindEntity(handle) is DxfDimension)
                    {
                        dimensions.Add(handle);
                    }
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
                var inside = new List<CadDimAssociation.Leaf>();
                bool changed = false;

                foreach (DxfOsnapPointRef reference in dimension.DimAssoc?.PointReferences ?? new DxfOsnapPointRef[0])
                {
                    references[reference.PointIndex] = reference;
                }

                if (dimension is DxfRotatedDimension || dimension is DxfAlignedDimension)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.dimension-associate.specify-first-extension-line-origin"),
                            null,
                            new[] { "Select object" },
                            "next"
                        )
                        .Refusing(CadTexts.Get("error.dimension-associate.invalid-input"));

                    if (c.Input.Is("Select object"))
                    {
                        while (true)
                        {
                            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object"));

                            if (c.Input.Kind != CadInputKind.Selection)
                            {
                                break;
                            }

                            DxfEntity picked = Dimensioned(c, null, inside, out _);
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

                            c.Write(CadTexts.Get("cmd.dimension-associate.object-selected-is-not-a-line"));
                        }
                    }
                    else
                    {
                        GeoPoint2 firstOrigin = dimension is DxfRotatedDimension rotDim
                            ? P2(rotDim.XLine1Point)
                            : P2(((DxfAlignedDimension)dimension).XLine1Point);

                        if (Take(c, references, 0))
                        {
                            firstOrigin = c.Input.Point;
                            changed = true;
                        }

                        yield return CadPrompt
                            .ForPoint(
                                CadTexts.Get("cmd.dimension-associate.specify-second-extension-line-origin"),
                                null,
                                null,
                                "next"
                            )
                            .Refusing(CadTexts.Get("error.dimension-associate.invalid-point-input"))
                            .SnappingFrom(firstOrigin);
                        changed |= Take(c, references, 1, firstOrigin);
                    }
                }
                else if (dimension is DxfLineAngularDimension2)
                {
                    DxfLine firstLine = null;
                    DxfLine secondLine = null;

                    while (true)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-first-line"), null, "next");

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            break;
                        }

                        if (Dimensioned(c, null, inside, out _) is DxfLine line1)
                        {
                            firstLine = line1;
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimension-associate.object-selected-is-not-a-line-2"));
                    }

                    while (true)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-second-line"), null, "next");

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            break;
                        }

                        if (Dimensioned(c, null, inside, out _) is DxfLine line2)
                        {
                            secondLine = line2;
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimension-associate.object-selected-is-not-a-line-2"));
                    }

                    // AutoCAD 2021 writes the line selected second as XLine1 (indices 0, 1) and the first as XLine2 (2, 3).
                    if (secondLine != null)
                    {
                        DxfOsnapPointRef[] ends = CadDimAssociation.LineEnds(secondLine);
                        references[0] = ends[0];
                        references[1] = ends[1];
                        changed = true;
                    }

                    if (firstLine != null)
                    {
                        DxfOsnapPointRef[] ends = CadDimAssociation.LineEnds(firstLine);
                        references[2] = CadDimAssociation.Renumbered(ends[0], 2);
                        references[3] = CadDimAssociation.Renumbered(ends[1], 3);
                        changed = true;
                    }
                }
                else if (dimension is DxfPoint3AngularDimension angular)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.common.specify-angle-vertex"),
                            null,
                            new[] { "Select arc or circle" },
                            "next"
                        )
                        .Refusing(CadTexts.Get("error.dimension-associate.invalid-input"));

                    if (c.Input.Is("Select arc or circle"))
                    {
                        while (true)
                        {
                            yield return CadPrompt.ForEntity(
                                CadTexts.Get("cmd.common.select-arc-or-circle"),
                                null,
                                "next"
                            );

                            if (c.Input.Kind != CadInputKind.Selection)
                            {
                                break;
                            }

                            DxfEntity picked = Dimensioned(c, null, inside, out _);

                            if (picked is DxfArc arc)
                            {
                                foreach (DxfOsnapPointRef reference in CadDimAssociation.ArcEnds(arc))
                                {
                                    references[reference.PointIndex] = reference;
                                }

                                changed = true;
                                break;
                            }

                            if (picked is DxfCircle circle && circle.Radius > c.Session.Tolerance.EqualPoint)
                            {
                                GeoPoint2 oldVertex = P2(angular.CenterPoint);
                                GeoVector2 v1 = P2(angular.XLine1Point) - oldVertex;
                                GeoVector2 v2 = P2(angular.XLine2Point) - oldVertex;
                                double a1 = v1.Length > c.Session.Tolerance.EqualPoint ? Math.Atan2(v1.Y, v1.X) : 0.0;
                                double a2 =
                                    v2.Length > c.Session.Tolerance.EqualPoint ? Math.Atan2(v2.Y, v2.X) : Math.PI / 2.0;
                                GeoPoint2 center = P2(circle.Center);
                                GeoPoint2 on1 = center + new GeoVector2(Math.Cos(a1), Math.Sin(a1)) * circle.Radius;
                                GeoPoint2 on2 = center + new GeoVector2(Math.Cos(a2), Math.Sin(a2)) * circle.Radius;

                                foreach (
                                    DxfOsnapPointRef reference in CadDimAssociation.CircleAngle(
                                        c.Document,
                                        circle,
                                        on1,
                                        on2,
                                        null
                                    )
                                )
                                {
                                    references[reference.PointIndex] = reference;
                                }

                                changed = true;
                                break;
                            }

                            c.Write(CadTexts.Get("cmd.dimension-associate.object-selected-is-not-an-arc"));
                        }
                    }
                    else
                    {
                        GeoPoint2 vertex = P2(angular.CenterPoint);

                        if (Take(c, references, 2))
                        {
                            vertex = c.Input.Point;
                            changed = true;
                        }

                        yield return CadPrompt
                            .ForPoint(
                                CadTexts.Get("cmd.dimension-associate.specify-first-angle-endpoint"),
                                null,
                                null,
                                "next"
                            )
                            .Refusing(CadTexts.Get("error.dimension-associate.invalid-input"))
                            .SnappingFrom(vertex);
                        changed |= Take(c, references, 0, vertex);
                        yield return CadPrompt
                            .ForPoint(
                                CadTexts.Get("cmd.dimension-associate.specify-second-angle-endpoint"),
                                null,
                                null,
                                "next"
                            )
                            .Refusing(CadTexts.Get("error.dimension-associate.invalid-point-input"))
                            .SnappingFrom(vertex);
                        changed |= Take(c, references, 1, vertex);
                    }
                }
                else if (dimension is DxfOrdinateDimension)
                {
                    GeoPoint2 last = c.Session.LastPoint;
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.dimension-associate.specify-feature-location"), null, null, "next")
                        .Refusing(CadTexts.Get("error.dimension-associate.invalid-point-input"))
                        .SnappingFrom(last);
                    changed |= Take(c, references, 1, last);
                }
                else if (dimension is DxfArcDimension)
                {
                    while (true)
                    {
                        yield return CadPrompt.ForEntity(
                            CadTexts.Get("cmd.dimension-associate.select-arc-or-polyline-arc-segment")
                        );

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            break;
                        }

                        DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                        if (picked is DxfArc arc && arc.Radius > c.Session.Tolerance.EqualPoint)
                        {
                            double arcSweep = Turned(arc.EndAngle - arc.StartAngle);
                            arcSweep = arcSweep <= 1E-12 ? 2.0 * Math.PI : arcSweep;

                            foreach (
                                DxfOsnapPointRef reference in CadDimAssociation.ArcLengthEnds(
                                    arc,
                                    0,
                                    P2(arc.Center),
                                    arc.StartAngle,
                                    arcSweep
                                )
                            )
                            {
                                references[reference.PointIndex] = reference;
                            }

                            changed = true;
                            break;
                        }

                        if (
                            picked is DxfPolyline polyline
                            && CadDimAssociation.ArcSegmentAt(
                                polyline,
                                c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null,
                                out GeoPoint2 center,
                                out _,
                                out double start,
                                out double sweep,
                                out int marker
                            )
                        )
                        {
                            foreach (
                                DxfOsnapPointRef reference in CadDimAssociation.ArcLengthEnds(
                                    polyline,
                                    marker,
                                    center,
                                    start,
                                    sweep
                                )
                            )
                            {
                                references[reference.PointIndex] = reference;
                            }

                            changed = true;
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimension-associate.object-selected-is-not-an-arc-2"));
                    }
                }
                else if (
                    dimension is DxfRadialDimension
                    || dimension is DxfDiametricDimension
                    || dimension is DxfRadialDimensionLarge
                )
                {
                    while (true)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-arc-or-circle"), null, "next");

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            break;
                        }

                        DxfEntity picked = Dimensioned(c, null, inside, out bool scaled);

                        if (scaled && picked is DxfBlockReference)
                        {
                            c.Write(CadDimAssociation.NotPermitted);
                            continue;
                        }

                        if (picked is DxfCircle || picked is DxfArc)
                        {
                            references[1] = CadDimAssociation.CenterOf(picked)[0];
                            changed = true;
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimension-associate.object-selected-is-not-an-arc"));
                    }
                }

                if (!changed || references.Count == 0)
                {
                    continue;
                }

                // R12 has no dictionary to keep a tie in.
                if (!c.Database.File.Supports(1012))
                {
                    c.Write(CadTexts.Get("cmd.dimension-associate.a-drawing-of-r12-cannot-tie"));
                    yield break;
                }

                var list = new List<DxfOsnapPointRef>(CadDimAssociation.Nest(references.Values.ToArray(), inside));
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
        private static bool Take(
            CadCommandContext c,
            Dictionary<int, DxfOsnapPointRef> references,
            int index,
            GeoPoint2? from = null
        )
        {
            if (!c.Input.IsPoint)
            {
                return false;
            }

            DxfOsnapPointRef reference = CadDimAssociation.WithoutLastPoint(
                CadDimAssociation.FromSnap(c.Document, index, c.Input.Snap, from)
            );

            if (reference == null)
            {
                c.Write(CadTexts.Get("cmd.dimension-associate.dimension-point-not-reassociated"));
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
        /// DIMDISASSOCIATE: writes "Select dimensions to disassociate ...", unties selected associative dimensions from their
        /// objects (keeping their points), counts non-associative selected dimensions as well ("2 disassociated."), and exits
        /// quietly when no unlocked dimensions are selected.
        /// </summary>
        private static IEnumerable<CadPrompt> DimDisassociate(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.dimension-associate.select-dimensions-to-disassociate"));

            foreach (
                CadPrompt prompt in c.SelectObjectsOf(
                    CadTexts.Get("cmd.common.select-objects"),
                    e => e is DxfDimension,
                    gather: true
                )
            )
            {
                yield return prompt;
            }

            var tied = new List<string>();
            int alreadyUntied = 0;

            foreach (string handle in c.Selected)
            {
                if (c.Document.FindEntity(handle) is DxfDimension dimension)
                {
                    if (dimension.DimAssoc != null)
                    {
                        tied.Add(handle);
                    }
                    else
                    {
                        alreadyUntied++;
                    }
                }
            }

            if (tied.Count == 0 && alreadyUntied == 0)
            {
                yield break;
            }

            int disassociated = alreadyUntied;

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
                            CadDimAssociation.ReleaseAssoc((DxfDimension)s.Document.FindEntity(handle));
                        }
                    }
                });

                if (applied.Succeeded)
                {
                    disassociated += tied.Count;
                }
            }

            c.Write(
                CadTexts.Format(
                    "cmd.dimension-associate.disassociated",
                    disassociated.ToString(CultureInfo.InvariantCulture)
                )
            );
        }
    }
}
