using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>XCLIP: the clip boundary of block references and external references, as AutoCAD 2021's.</summary>
    internal static partial class CadCommands
    {
        private static readonly string[] XClipOptions =
        {
            "ON",
            "OFF",
            "Clipdepth",
            "Delete",
            "generate Polyline", // not translated: a keyword
            "New boundary", // not translated: a keyword
        };

        /// <summary>
        /// XCLIP: "Select objects:", the block references and external references among them kept (the others "1 was ineligible
        /// for clipping.", "None found." where there are none), then "Enter clipping option [ON/OFF/Clipdepth/Delete/generate
        /// Polyline/New boundary] &lt;New&gt;:". ON and OFF switch the clip of each reference that has one, Delete takes it off,
        /// generate Polyline draws a closed polyline on the current layer along it; these say "No clip boundary found." and ask
        /// again where none of the references has one. Clipdepth asks the front and the back plane, by a distance from the boundary
        /// or Remove. New boundary asks "Delete old boundary(s)?" where one has a boundary, then the boundary: Rectangular by two
        /// corners, Polygonal by points as far as Enter, Select polyline, or Invert clip, which hides what the boundary holds
        /// instead of what it leaves out. The boundary is in the user coordinate system that is current. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> XClip(CadCommandContext c)
        {
            var references = new List<string>();

            while (true)
            {
                bool fromPreSelection = c.HasPreSelection;
                references.Clear();

                if (fromPreSelection)
                {
                    foreach (CadPrompt prompt in c.SelectObjects())
                    {
                        yield return prompt;
                    }

                    int ineligible = 0;

                    foreach (string handle in c.Selected)
                    {
                        if (c.Document.FindEntity(handle) is DxfBlockReference)
                        {
                            references.Add(handle);
                        }
                        else
                        {
                            ineligible++;
                        }
                    }

                    if (ineligible > 0)
                    {
                        c.Write(CadTexts.Plural("cmd.xclip.were-ineligible-for-clipping", ineligible));
                    }
                }
                else
                {
                    yield return CadPrompt
                        .ForSelection()
                        .FilteringFound(found =>
                        {
                            Func<string, bool> held = c.Document.RefEditLockTest();
                            var kept = new List<string>(found.Count);

                            foreach (string handle in found)
                            {
                                DxfEntity entity = c.Document.FindEntity(handle);

                                if (
                                    entity is DxfBlockReference
                                    && (held == null || !held(handle))
                                    && !CadCommandContext.IsOnLockedLayer(c.Document, entity, handle, held)
                                )
                                {
                                    kept.Add(handle);
                                }
                            }

                            return kept;
                        })
                        .WhenFound(found =>
                        {
                            Func<string, bool> held = c.Document.RefEditLockTest();
                            int locked = 0;
                            int ineligible = 0;

                            foreach (string handle in found)
                            {
                                DxfEntity entity = c.Document.FindEntity(handle);

                                if (entity == null || (held != null && held(handle)))
                                {
                                    continue;
                                }

                                if (CadCommandContext.IsOnLockedLayer(c.Document, entity, handle, held))
                                {
                                    locked++;
                                }
                                else if (!(entity is DxfBlockReference))
                                {
                                    ineligible++;
                                }
                            }

                            if (locked > 0)
                            {
                                c.Write(CadCommandContext.LockedLine(locked));
                            }

                            if (ineligible > 0)
                            {
                                c.Write(CadTexts.Plural("cmd.xclip.were-ineligible-for-clipping", ineligible));
                            }
                        });

                    Func<string, bool> finalHeld = c.Document.RefEditLockTest();

                    foreach (string handle in c.Input.Handles ?? Array.Empty<string>())
                    {
                        DxfEntity entity = c.Document.FindEntity(handle);

                        if (
                            entity is DxfBlockReference
                            && (finalHeld == null || !finalHeld(handle))
                            && !CadCommandContext.IsOnLockedLayer(c.Document, entity, handle, finalHeld)
                        )
                        {
                            references.Add(handle);
                        }
                    }

                    c.ClearsSelection = true;
                }

                if (references.Count > 0)
                {
                    break;
                }

                if (!fromPreSelection)
                {
                    c.Write(CadTexts.Get("cmd.xclip.none-found"));
                    yield break;
                }
            }

            while (true)
            {
                yield return CadPrompt
                    .ForKeyword(CadTexts.Get("cmd.xclip.enter-clipping-option"), XClipOptions, "New")
                    .BreakingBeforeKeywords();

                if (c.Input.Is("New boundary") || c.Input.IsNone)
                {
                    foreach (CadPrompt prompt in XClipNew(c, references))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                bool on = c.Input.Is("ON");
                bool off = c.Input.Is("OFF");
                bool delete = c.Input.Is("Delete");
                bool polyline = c.Input.Is("generate Polyline");
                bool depth = c.Input.Is("Clipdepth");
                List<string> clipped = references.FindAll(h =>
                    ((DxfBlockReference)c.Document.FindEntity(h)).SpatialFilter != null
                );

                if (clipped.Count == 0)
                {
                    c.Write(
                        depth
                            ? CadTexts.Get("cmd.xclip.xref-must-contain-a-clip-boundary")
                            : CadTexts.Get("cmd.xclip.no-clip-boundary-found")
                    );
                    continue;
                }

                if (on || off)
                {
                    c.Apply(Reshaped(clipped), s =>
                    {
                        foreach (string handle in clipped)
                        {
                            ((DxfBlockReference)s.Document.FindEntity(handle)).SpatialFilter.IsEnabled = on;
                        }
                    });
                }
                else if (delete)
                {
                    c.Apply(Reshaped(clipped), s =>
                    {
                        foreach (string handle in clipped)
                        {
                            ((DxfBlockReference)s.Document.FindEntity(handle)).RemoveClip();
                        }
                    });
                }
                else if (polyline)
                {
                    c.Apply(null, s =>
                    {
                        foreach (string handle in clipped)
                        {
                            var reference = (DxfBlockReference)s.Document.FindEntity(handle);
                            DxfPolyline made = BoundaryPolyline(reference);

                            if (made == null)
                            {
                                continue;
                            }

                            s.Append(c.Space, Current(c, made));
                        }
                    });
                }
                else if (depth)
                {
                    foreach (CadPrompt prompt in XClipDepth(c, clipped))
                    {
                        yield return prompt;
                    }
                }

                yield break;
            }
        }

        /// <summary>
        /// The closed polyline generate Polyline draws along the boundary of a clip, as AutoCAD 2021 draws it (probes of a boundary
        /// made in systems lifted and tilted): in the plane the boundary stands in, where the reference puts it in the world,
        /// its normal the boundary's Z axis and its elevation the plane's distance along it, and its vertices the boundary's
        /// points in the system of that normal, a rectangle's four corners in the order they were picked.
        /// </summary>
        /// <returns>The polyline; null where the clip has fewer than three points.</returns>
        private static DxfPolyline BoundaryPolyline(DxfBlockReference reference)
        {
            DxfSpatialFilter filter = reference.SpatialFilter;
            IReadOnlyList<GeoPoint2> points = filter?.Points;

            if (points == null || points.Count < 2)
            {
                return null;
            }

            if (CadXClips.TryUninvert(points, out IReadOnlyList<GeoPoint2> uninverted))
            {
                points = uninverted;
            }

            if (points.Count == 2)
            {
                points = new[]
                {
                    points[0],
                    new GeoPoint2(points[1].X, points[0].Y),
                    points[1],
                    new GeoPoint2(points[0].X, points[1].Y),
                };
            }

            if (points.Count < 3)
            {
                return null;
            }

            // The boundary's axes in the world, from where the reference puts the origin and the ends of its two unit lengths.
            GeoPoint3 origin = reference.ClipPointInWorld(filter, new GeoPoint2(0.0, 0.0));
            GeoPoint3 alongX = reference.ClipPointInWorld(filter, new GeoPoint2(1.0, 0.0));
            GeoPoint3 alongY = reference.ClipPointInWorld(filter, new GeoPoint2(0.0, 1.0));
            GeoVector3 normal = new GeoVector3(
                alongX.X - origin.X,
                alongX.Y - origin.Y,
                alongX.Z - origin.Z
            ).CrossProduct(new GeoVector3(alongY.X - origin.X, alongY.Y - origin.Y, alongY.Z - origin.Z));
            double tolerance = Tolerance.Default.EqualVector;
            normal =
                normal.Length <= tolerance ? GeoVector3.ZAxis
                : Math.Abs(normal.X) <= tolerance * normal.Length && Math.Abs(normal.Y) <= tolerance * normal.Length
                    ? new GeoVector3(0.0, 0.0, normal.Z < 0.0 ? -1.0 : 1.0)
                : normal.Normalize();

            var made = new DxfPolyline { Normal = normal };

            for (int i = 0; i < points.Count; i++)
            {
                GeoPoint3 world = reference.ClipPointInWorld(filter, points[i]);
                GeoPoint3 own = DxfEntity.WorldToOcs(normal, world);

                if (i == 0)
                {
                    made.Elevation = own.Z;
                }

                made.AddVertexAt(i, new GeoPoint2(own.X, own.Y), 0.0, 0.0, 0.0);
            }

            made.Closed = true;
            return made;
        }

        private static CadEditRecord[] Reshaped(IReadOnlyList<string> handles)
        {
            var records = new CadEditRecord[handles.Count];

            for (int i = 0; i < records.Length; i++)
            {
                records[i] = new CadEditRecord(CadEditRecordKind.Reshaped, handles[i]);
            }

            return records;
        }

        /// <summary>
        /// Clipdepth: "Specify front clip point or [Distance/Remove]:" then "Specify back clip point or [Distance/Remove]:", each a
        /// distance from the boundary, or Remove; Enter keeps the plane. A point is its distance from the boundary's plane along
        /// the boundary's normal, the point taken on the plane of the current user coordinate system, which is 0 where that is the
        /// plane the clip was made in. The front plane has to lie above the back one by more than a millionth: "Front clipping
        /// plane behind back clipping plane.  Clipdepth not applied."
        /// </summary>
        private static IEnumerable<CadPrompt> XClipDepth(CadCommandContext c, IReadOnlyList<string> clipped)
        {
            var distances = new double?[2];
            var picked = new GeoPoint3?[2];
            var set = new bool[2];

            for (int plane = 0; plane < 2; plane++)
            {
                yield return CadPrompt.ForPoint(
                    plane == 0
                        ? CadTexts.Get("cmd.xclip.specify-front-clip-point")
                        : CadTexts.Get("cmd.xclip.specify-back-clip-point"),
                    null,
                    new[] { "Distance", "Remove" }
                );
                set[plane] = true;

                if (c.Input.IsPoint)
                {
                    picked[plane] = InputPoint3(c);
                }
                else if (c.Input.Is("Distance"))
                {
                    yield return CadPrompt.ForDistance(CadTexts.Get("cmd.xclip.specify-distance-from-boundary"));

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        yield break;
                    }

                    distances[plane] = c.Input.Number;
                }
                else if (!c.Input.Is("Remove"))
                {
                    set[plane] = false;
                }
            }

            if (!set[0] && !set[1])
            {
                yield break;
            }

            // A plane as a reference's filter would hold it: the answer, or the one it has where Enter kept it.
            // A picked world point is mapped back through the reference's current BlockTransform into the block's coordinates
            // and then to the world coordinates the filter was recorded in, so moving/rotating the reference keeps Clipdepth accurate.
            double? Plane(DxfBlockReference reference, DxfSpatialFilter filter, int plane)
            {
                if (!set[plane])
                {
                    return plane == 0 ? filter.FrontClip : filter.BackClip;
                }

                if (!picked[plane].HasValue)
                {
                    return distances[plane];
                }

                GeoPoint3 world = picked[plane].Value;
                GeoPoint3 inFilterWorld = world;
                IReadOnlyList<double> inv = filter.InverseBlockTransform;

                if (inv != null && inv.Count == 12)
                {
                    try
                    {
                        GeoTransform3 worldToBlock = reference.BlockTransform.Inverse(c.Session.Tolerance);
                        GeoTransform3 blockToFilterWorld = new GeoTransform3(
                            new[,]
                            {
                                { inv[0], inv[1], inv[2], inv[3] },
                                { inv[4], inv[5], inv[6], inv[7] },
                                { inv[8], inv[9], inv[10], inv[11] },
                                { 0.0, 0.0, 0.0, 1.0 },
                            }
                        ).Inverse(c.Session.Tolerance);
                        inFilterWorld = blockToFilterWorld.Transform(worldToBlock.Transform(world));
                    }
                    catch (InvalidOperationException)
                    {
                        inFilterWorld = world;
                    }
                }

                GeoPoint3 origin = filter.Origin;
                GeoVector3 normal = filter.Normal;
                return (inFilterWorld.X - origin.X) * normal.X
                    + (inFilterWorld.Y - origin.Y) * normal.Y
                    + (inFilterWorld.Z - origin.Z) * normal.Z;
            }

            // Each reference's planes as they would stand: the front has to be above the back by more than AutoCAD's millionth.
            foreach (string handle in clipped)
            {
                var reference = (DxfBlockReference)c.Document.FindEntity(handle);
                DxfSpatialFilter filter = reference.SpatialFilter;
                double? f = Plane(reference, filter, 0);
                double? b = Plane(reference, filter, 1);

                if (f.HasValue && b.HasValue && f.Value - b.Value <= 1E-6 + 1E-10)
                {
                    c.Write(CadTexts.Get("cmd.xclip.error-front-clipping-plane-behind-back"));
                    yield break;
                }
            }

            c.Apply(Reshaped(clipped), s =>
            {
                foreach (string handle in clipped)
                {
                    var reference = (DxfBlockReference)s.Document.FindEntity(handle);
                    DxfSpatialFilter filter = reference.SpatialFilter;
                    double? f = Plane(reference, filter, 0);
                    double? b = Plane(reference, filter, 1);

                    if (set[0])
                    {
                        filter.FrontClip = f;
                    }

                    if (set[1])
                    {
                        filter.BackClip = b;
                    }
                }
            });
        }

        /// <summary>
        /// The boundary-option prompt shared by XCLIP, PDFCLIP and IMAGECLIP, matching AutoCAD 2021's colon and line break
        /// before the brackets: <c>Specify clipping boundary or select invert option:\n[Select polyline/Polygonal/Rectangular/Invert clip] &lt;Rectangular&gt;:</c>.
        /// </summary>
        private static CadPrompt ClipBoundaryPrompt() =>
            CadPrompt
                .ForKeyword(
                    CadTexts.Get("cmd.xclip.specify-clipping-boundary-or-select-invert"),
                    new[] { "Select polyline", "Polygonal", "Rectangular", "Invert clip" },
                    "Rectangular"
                )
                .BreakingBeforeKeywords();

        /// <summary>
        /// New boundary: "Delete old boundary(s)? [Yes/No] &lt;Yes&gt;:" where a reference has one, then "Specify clipping boundary or
        /// select invert option:\n[Select polyline/Polygonal/Rectangular/Invert clip] &lt;Rectangular&gt;:", Invert clip turning "Outside
        /// mode - Objects outside boundary will be hidden." to "Inside mode - Objects inside boundary will be hidden." and back.
        /// </summary>
        private static IEnumerable<CadPrompt> XClipNew(CadCommandContext c, IReadOnlyList<string> references)
        {
            bool old = false;

            foreach (string handle in references)
            {
                old |= ((DxfBlockReference)c.Document.FindEntity(handle)).SpatialFilter != null;
            }

            if (old)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.xclip.delete-old-boundary-s"),
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Is("No"))
                {
                    yield break;
                }
            }

            bool inverted = false;
            c.Write(CadTexts.Get("cmd.xclip.outside-mode-objects-outside-boundary-will"));
            CadUcs ucs = c.Session.Ucs;
            var boundary = new List<GeoPoint2>();

            while (boundary.Count == 0)
            {
                yield return ClipBoundaryPrompt();

                if (c.Input.Is("Invert clip"))
                {
                    inverted = !inverted;
                    c.Write(
                        inverted
                            ? CadTexts.Get("cmd.xclip.inside-mode-objects-inside-boundary-will")
                            : CadTexts.Get("cmd.xclip.outside-mode-objects-outside-boundary-will")
                    );
                    continue;
                }

                if (c.Input.Is("Select polyline"))
                {
                    var picked = new List<GeoPoint2>();

                    foreach (CadPrompt prompt in XClipPicked(c, ucs, picked))
                    {
                        yield return prompt;
                    }

                    if (picked.Count == 0)
                    {
                        yield break;
                    }

                    boundary.AddRange(
                        inverted
                            ? picked
                            : CadXClips.AsRectangle(
                                picked,
                                Math.Min(c.Session.Tolerance.EqualPoint, ClipIntersectionTolerance(ClipScale(picked)))
                            )
                    );
                }
                else if (c.Input.Is("Polygonal"))
                {
                    var points = new List<GeoPoint2>();

                    foreach (CadPrompt prompt in XClipPolygon(c, points))
                    {
                        yield return prompt;
                    }

                    if (points.Count == 0)
                    {
                        yield break;
                    }

                    var ucsPoints = new List<GeoPoint2>(points.Count);

                    foreach (GeoPoint2 point in points)
                    {
                        ucsPoints.Add(ucs.ToUcs(point));
                    }

                    if (HasZeroArea(ucsPoints))
                    {
                        c.Write(CadTexts.Get("cmd.xclip.boundaries-with-zero-area-are-not"));
                        yield break;
                    }

                    if (IsSelfIntersecting(ucsPoints, ClipIntersectionTolerance(ClipScale(ucsPoints))))
                    {
                        c.Write(CadTexts.Get("cmd.xclip.self-intersecting-clip-boundaries-are-not"));
                        yield break;
                    }

                    boundary.AddRange(ucsPoints);
                }
                else if (c.Input.IsNone || c.Input.Is("Rectangular"))
                {
                    var corners = new List<GeoPoint2>();

                    foreach (CadPrompt prompt in XClipRectangle(c, ucs, corners))
                    {
                        yield return prompt;
                    }

                    if (corners.Count == 0)
                    {
                        yield break;
                    }

                    double minSide = ClipExtentTolerance(ClipScale(corners));

                    if (
                        !(Math.Abs(corners[1].X - corners[0].X) > minSide)
                        || !(Math.Abs(corners[1].Y - corners[0].Y) > minSide)
                    )
                    {
                        c.Write(CadTexts.Get("cmd.xclip.boundaries-with-zero-area-are-not"));
                        yield break;
                    }

                    boundary.AddRange(corners);
                }
                else
                {
                    yield break;
                }
            }

            GeoTransform3 worldToClip = CadXClips.WorldToClip(ucs);
            c.Apply(Reshaped(references), s =>
            {
                foreach (string handle in references)
                {
                    var reference = (DxfBlockReference)s.Document.FindEntity(handle);
                    reference.ClipToBy(
                        inverted ? InvertedAbout(s.Document, reference, boundary, worldToClip) : boundary,
                        worldToClip,
                        s.Document.XrefBaseOf(reference)
                    );

                    if (inverted)
                    {
                        CadSpatialClips.MarkInverted(reference.SpatialFilter, boundary);
                    }
                }
            });
        }

        /// <summary>The boundary of an inverted clip of a reference: the polygon with a slit to the box that holds the reference, in the clip system.</summary>
        private static IReadOnlyList<GeoPoint2> InvertedAbout(
            CadDocument document,
            DxfBlockReference reference,
            IReadOnlyList<GeoPoint2> boundary,
            GeoTransform3 worldToClip
        )
        {
            // The block of an external reference holds nothing here: the slit goes round the drawing referenced.
            DxfBlockTableRecord block = reference.BlockTableRecord;
            CadXrefContent content =
                block?.IsFromExternalReference == true
                    ? document.Xrefs.ContentOf(block, document.DrawingFolder, out _)
                    : null;
            GeoTransform3 into = worldToClip.Multiply(CadDocument.PlacingOf(reference, content));

            if (CadSpatialClips.ReferencedExtent(document, reference, into) is CadSpatialClips.Extent held)
            {
                return CadSpatialClips.RingRound(boundary, held);
            }

            GeoAabb3 box;

            try
            {
                box = reference.GeometricExtents;
            }
            catch (InvalidOperationException)
            {
                box = GeoAabb3.Empty;
            }

            double minX = double.MaxValue,
                minY = double.MaxValue,
                maxX = double.MinValue,
                maxY = double.MinValue;

            if (box.IsEmpty)
            {
                foreach (GeoPoint2 point in boundary)
                {
                    minX = Math.Min(minX, point.X);
                    maxX = Math.Max(maxX, point.X);
                    minY = Math.Min(minY, point.Y);
                    maxY = Math.Max(maxY, point.Y);
                }
            }
            else
            {
                GeoPoint3[] corners =
                {
                    new GeoPoint3(box.Min.X, box.Min.Y, box.Min.Z),
                    new GeoPoint3(box.Max.X, box.Min.Y, box.Min.Z),
                    new GeoPoint3(box.Max.X, box.Max.Y, box.Min.Z),
                    new GeoPoint3(box.Min.X, box.Max.Y, box.Min.Z),
                    new GeoPoint3(box.Min.X, box.Min.Y, box.Max.Z),
                    new GeoPoint3(box.Max.X, box.Min.Y, box.Max.Z),
                    new GeoPoint3(box.Max.X, box.Max.Y, box.Max.Z),
                    new GeoPoint3(box.Min.X, box.Max.Y, box.Max.Z),
                };

                foreach (GeoPoint3 corner in corners)
                {
                    GeoPoint3 inClip = worldToClip.Transform(corner);
                    minX = Math.Min(minX, inClip.X);
                    maxX = Math.Max(maxX, inClip.X);
                    minY = Math.Min(minY, inClip.Y);
                    maxY = Math.Max(maxY, inClip.Y);
                }
            }

            return CadXClips.Inverted(boundary, new GeoPoint2(minX, minY), new GeoPoint2(maxX, maxY));
        }

        /// <summary>The area of a polygon, positive where it runs counter-clockwise.</summary>
        private static double Area(IReadOnlyList<GeoPoint2> points)
        {
            if (points.Count < 3)
            {
                return 0.0;
            }

            GeoPoint2 origin = points[0];
            double sum = 0.0;

            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
            {
                sum +=
                    (points[j].X - origin.X) * (points[i].Y - origin.Y)
                    - (points[i].X - origin.X) * (points[j].Y - origin.Y);
            }

            return sum / 2.0;
        }

        // AutoCAD 2021 XCLIP point-entry zero-length cutoff: 1e-8 refused, 1e-7 accepted at origin (probe_xclip2).
        private const double ClipSegmentEpsilon = 3E-8;

        // AutoCAD 2021 XCLIP absolute UCS-axis extent cutoff: 9.7e-7 and 9.9e-7 squares and 100 x 6e-7 / 100 x 9e-7
        // boundaries refused; 1e-6 right triangle, 1e-6 square and 100 x 1e-6 rectangle accepted (probe_r2, rvfu5r2-acad p).
        private const double ClipExtentEpsilon = 9.95E-7;

        // AutoCAD 2021 XCLIP Select-polyline collinear walk cutoff from p0:
        // sine <= 8e-7 stays collinear (1e6 x 0.8 triangle refused) and >= 1e-6 leaves the line (1e6 x 1 triangle, 1e6 x 0.5 diamond accepted; rvfu5r2-acad p/r, rvfu5fu7-acad b/c).
        private const double SelectPolylineCollinearSine = 9E-7;

        private static double ClipSegmentTolerance(GeoPoint2 a, GeoPoint2 b)
        {
            double scale = Math.Max(
                1.0,
                Math.Max(Math.Max(Math.Abs(a.X), Math.Abs(a.Y)), Math.Max(Math.Abs(b.X), Math.Abs(b.Y)))
            );
            return Math.Max(ClipSegmentEpsilon, 1E-13 * scale);
        }

        private static double ClipScale(IReadOnlyList<GeoPoint2> points)
        {
            double scale = 1.0;

            for (int i = 0; i < points.Count; i++)
            {
                double magnitude = Math.Max(Math.Abs(points[i].X), Math.Abs(points[i].Y));

                if (magnitude > scale)
                {
                    scale = magnitude;
                }
            }

            return scale;
        }

        private static double ClipScale(IReadOnlyList<GeoPoint2> points, GeoPoint2 extra) =>
            Math.Max(ClipScale(points), Math.Max(Math.Abs(extra.X), Math.Abs(extra.Y)));

        private static double ClipExtentTolerance(double scale) => Math.Max(ClipExtentEpsilon, 1E-15 * scale);

        // AutoCAD 2021 XCLIP near-touching self-intersection cutoff: 1e-11 and 1e-12 gaps refused, 1e-10 gap accepted (probe_r2, rvfu5r2-acad p).
        private static double ClipIntersectionTolerance(double scale) => Math.Max(1E-11, 1E-15 * scale);

        /// <summary>
        /// Whether a clip boundary polygon in UCS coordinates has fewer than three corners, an extent along either UCS axis
        /// within <see cref="ClipExtentEpsilon"/> (matching AutoCAD 2021), or degenerate area when turned off the UCS axes.
        /// </summary>
        private static bool HasZeroArea(IReadOnlyList<GeoPoint2> points)
        {
            if (points.Count < 3)
            {
                return true;
            }

            double minX = points[0].X;
            double maxX = minX;
            double minY = points[0].Y;
            double maxY = minY;
            double longestSide = 0.0;

            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
            {
                GeoPoint2 p = points[i];

                if (p.X < minX)
                {
                    minX = p.X;
                }

                if (p.X > maxX)
                {
                    maxX = p.X;
                }

                if (p.Y < minY)
                {
                    minY = p.Y;
                }

                if (p.Y > maxY)
                {
                    maxY = p.Y;
                }

                double side = (p - points[j]).Length;

                if (side > longestSide)
                {
                    longestSide = side;
                }
            }

            double scale = ClipScale(points);
            double minExtent = ClipExtentTolerance(scale);

            if (!(maxX - minX > minExtent) || !(maxY - minY > minExtent))
            {
                return true;
            }

            // Fallback for zero-area or thin slivers turned off the UCS axes (e.g. 45-degree 100 x 5e-7 refused in AutoCAD).
            double areaTol = longestSide > 2.0 * minExtent ? minExtent : ClipIntersectionTolerance(scale);
            return !(2.0 * Math.Abs(Area(points)) > areaTol * longestSide);
        }

        /// <summary>
        /// Whether walking forward from the first vertex of a picked polyline never leaves a collinear line within
        /// <c>|cross(p1 - p0, p2 - p1)| &lt;= k * |p1 - p0| * |p2 - p1|</c> (<c>k = 9e-7</c>): keeping <c>p0</c>, while
        /// <c>(p0, p1, p2)</c> are collinear within sine <c>9e-7</c>, advance <c>p1</c> to <c>p2</c> and <c>p2</c> to
        /// the next vertex; refuse when the vertices run out. Matches AutoCAD 2021 Select polyline (accepting
        /// rectangles with an extra vertex on the first edge while refusing a <c>1e6 x 0.8</c> triangle and a
        /// <c>1e6 x 0.5</c> triangle with a mid-edge vertex on its long side).
        /// </summary>
        private static bool HasCollinearOpeningWalk(IReadOnlyList<GeoPoint2> points)
        {
            if (points.Count < 3)
            {
                return true;
            }

            GeoPoint2 p0 = points[0];
            GeoPoint2 p1 = points[1];

            for (int j = 2; j < points.Count; j++)
            {
                GeoPoint2 p2 = points[j];
                GeoVector2 u = p1 - p0;
                GeoVector2 v = p2 - p1;
                double product = u.Length * v.Length;

                if (product > 0.0 && Math.Abs(u.X * v.Y - u.Y * v.X) > SelectPolylineCollinearSine * product)
                {
                    return false;
                }

                p1 = p2;
            }

            return true;
        }

        /// <summary>Rectangular: "Specify first corner:", "Specify opposite corner:", the sides along the axes of the user coordinate system; the two corners in it, none where the command was given up.</summary>
        private static IEnumerable<CadPrompt> XClipRectangle(CadCommandContext c, CadUcs ucs, List<GeoPoint2> corners)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 first = c.Input.Point;
            GeoPoint2 a = ucs.ToUcs(first);

            DxfPolyline Make(GeoPoint2 other)
            {
                GeoPoint2 b = ucs.ToUcs(other);
                var rectangle = new DxfPolyline();
                rectangle.AddVertexAt(0, ucs.ToWorld(a), 0.0, 0.0, 0.0);
                rectangle.AddVertexAt(1, ucs.ToWorld(new GeoPoint2(b.X, a.Y)), 0.0, 0.0, 0.0);
                rectangle.AddVertexAt(2, ucs.ToWorld(b), 0.0, 0.0, 0.0);
                rectangle.AddVertexAt(3, ucs.ToWorld(new GeoPoint2(a.X, b.Y)), 0.0, 0.0, 0.0);
                rectangle.Closed = true;
                return Current(c, rectangle);
            }

            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first)
                .Previewing(CadPreview.MakingOne(c, input => Make(input.Point)));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            corners.Add(a);
            corners.Add(ucs.ToUcs(c.Input.Point));
        }

        /// <summary>
        /// Polygonal: "Specify first point:", then "Specify next point or [Undo]:" until Enter, the points in the world. A point that
        /// would make a side of no length or cross another is refused: "Invalid point, polygon segment is zero length." and
        /// "Invalid point, polygon segments cannot intersect."
        /// </summary>
        private static IEnumerable<CadPrompt> XClipPolygon(CadCommandContext c, List<GeoPoint2> points)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-point"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            points.Add(c.Input.Point);

            double elevation = c.Session.LastPointZ;

            while (true)
            {
                GeoPoint2 last = points[points.Count - 1];

                DxfPolyline Band(GeoPoint2 to)
                {
                    var band = new DxfPolyline();

                    for (int i = 0; i < points.Count; i++)
                    {
                        band.AddVertexAt(i, points[i], 0.0, 0.0, 0.0);
                    }

                    band.AddVertexAt(points.Count, to, 0.0, 0.0, 0.0);
                    band.Closed = points.Count >= 2;
                    return Current(c, band);
                }

                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-next-point"), last, new[] { "Undo" })
                    .Previewing(CadPreview.MakingOne(c, input => Band(input.Point)));

                if (c.Input.Is("Undo"))
                {
                    if (points.Count > 1)
                    {
                        points.RemoveAt(points.Count - 1);
                        c.Session.SetLastPoint(P3(points[points.Count - 1], elevation));
                    }

                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 next = c.Input.Point;

                if ((next - last).Length <= ClipSegmentTolerance(last, next))
                {
                    c.Write(CadTexts.Get("cmd.xclip.invalid-point-polygon-segment-is-zero"));
                    continue;
                }

                // Repeating the first point after at least three corners closes the polygon, as AutoCAD 2021 accepts.
                if (points.Count >= 3 && (next - points[0]).Length <= ClipSegmentTolerance(points[0], next))
                {
                    yield break;
                }

                if (Crosses(points, next, ClipIntersectionTolerance(ClipScale(points, next))))
                {
                    c.Write(CadTexts.Get("cmd.xclip.invalid-point-polygon-segments-cannot-intersect"));
                    continue;
                }

                points.Add(next);
            }
        }

        /// <summary>
        /// AutoCAD 2021's refusal message when <paramref name="next"/> would create a zero-length segment or a strictly
        /// self-intersecting edge (new edge or closing edge) on a polygon being picked; null when the point is valid.
        /// </summary>
        internal static string PolygonNextPointRefusal(IReadOnlyList<GeoPoint2> points, GeoPoint2 next)
        {
            int n = points.Count;

            if (n > 0 && (next - points[n - 1]).Length <= ClipSegmentTolerance(points[n - 1], next))
            {
                return CadTexts.Get("error.xclip.invalid-point-polygon-segment-is-zero");
            }

            if (n >= 2 && Crosses(points, next, ClipIntersectionTolerance(ClipScale(points, next))))
            {
                return CadTexts.Get("error.xclip.invalid-point-polygon-segments-cannot-intersect");
            }

            return null;
        }

        /// <summary>
        /// Whether a point added to a chain of points would make its last side or the closing side strictly cross a side that
        /// does not share that corner (matching AutoCAD 2021: proper crossings are refused at pick time, while touching
        /// T-junctions and collinear fold-backs are caught on Enter by <see cref="IsSelfIntersecting"/>).
        /// </summary>
        private static bool Crosses(IReadOnlyList<GeoPoint2> points, GeoPoint2 next, double tolerance)
        {
            int n = points.Count;

            // The side from the last point to the new one against the sides before the last.
            for (int j = 0; j + 2 < n; j++)
            {
                if (SidesStrictlyCross(points[n - 1], next, points[j], points[j + 1], tolerance))
                {
                    return true;
                }
            }

            // The closing side from the new point to the first, against the sides between, once there are three corners.
            if (n >= 2)
            {
                for (int j = 1; j + 1 < n; j++)
                {
                    if (SidesStrictlyCross(next, points[0], points[j], points[j + 1], tolerance))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Whether a closed polygon crosses itself, touches a non-adjacent side, or folds back along an adjacent side.</summary>
        private static bool IsSelfIntersecting(IReadOnlyList<GeoPoint2> points, double tolerance)
        {
            int n = points.Count;

            for (int i = 0; i < n; i++)
            {
                GeoPoint2 a = points[i];
                GeoPoint2 b = points[(i + 1) % n];
                GeoPoint2 next = points[(i + 2) % n];

                if (SidesOverlapAdjacent(a, b, next, tolerance))
                {
                    return true;
                }

                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1)
                    {
                        continue;
                    }

                    if (SidesCross(a, b, points[j], points[(j + 1) % n], tolerance))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Whether two consecutive sides AB and BC fold back onto one another at B.</summary>
        private static bool SidesOverlapAdjacent(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c, double tolerance) =>
            OnSegment(a, b, c, tolerance) || OnSegment(b, c, a, tolerance);

        /// <summary>Whether two sides strictly cross one another.</summary>
        internal static bool SidesStrictlyCross(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c, GeoPoint2 d, double tolerance)
        {
            double d1 = Side(a, b, c);
            double d2 = Side(a, b, d);
            double d3 = Side(c, d, a);
            double d4 = Side(c, d, b);
            return ((d1 > tolerance && d2 < -tolerance) || (d1 < -tolerance && d2 > tolerance))
                && ((d3 > tolerance && d4 < -tolerance) || (d3 < -tolerance && d4 > tolerance));
        }

        /// <summary>Whether two sides cross one another, or one ends on or overlaps the other.</summary>
        private static bool SidesCross(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c, GeoPoint2 d, double tolerance)
        {
            if (
                Math.Max(a.X, b.X) < Math.Min(c.X, d.X) - tolerance
                || Math.Max(c.X, d.X) < Math.Min(a.X, b.X) - tolerance
                || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) - tolerance
                || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y) - tolerance
            )
            {
                return false;
            }

            if (SidesStrictlyCross(a, b, c, d, tolerance))
            {
                return true;
            }

            return OnSegment(a, b, c, tolerance)
                || OnSegment(a, b, d, tolerance)
                || OnSegment(c, d, a, tolerance)
                || OnSegment(c, d, b, tolerance);
        }

        /// <summary>Whether point <paramref name="p"/> lies on segment <paramref name="a"/>-<paramref name="b"/> within <paramref name="tolerance"/>.</summary>
        private static bool OnSegment(GeoPoint2 a, GeoPoint2 b, GeoPoint2 p, double tolerance)
        {
            GeoVector2 span = b - a;
            double length = span.Length;

            if (length <= tolerance)
            {
                return (p - a).Length <= tolerance;
            }

            if (Math.Abs(Side(a, b, p)) > tolerance)
            {
                return false;
            }

            double along = ((p.X - a.X) * span.X + (p.Y - a.Y) * span.Y) / length;
            return along >= -tolerance && along <= length + tolerance;
        }

        private static double Side(GeoPoint2 a, GeoPoint2 b, GeoPoint2 p) =>
            ((b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X)) / Math.Max((b - a).Length, 1E-12);

        /// <summary>
        /// Select polyline: "Select polyline:", a polyline or a 2D polyline of vertices, which is the boundary by its vertices in
        /// the user coordinate system (its arcs left out, as AutoCAD takes it); anything else "Selected object is not a polyline."
        /// and asks again. A polyline of fewer than three distinct corners or thinner than the zero-area tolerance reports
        /// "Boundaries with zero area are not acceptable."
        /// </summary>
        private static IEnumerable<CadPrompt> XClipPicked(CadCommandContext c, CadUcs ucs, List<GeoPoint2> picked)
        {
            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.xclip.select-polyline"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity entity = c.Document.FindEntity(c.Input.Handles[0]);

                if (!TryPolylineVertices(entity, out List<GeoPoint3> vertices))
                {
                    c.Write(CadTexts.Get("cmd.xclip.selected-object-is-not-a-polyline"));
                    continue;
                }

                var points = new List<GeoPoint2>();

                for (int i = 0; i < vertices.Count; i++)
                {
                    GeoPoint3 world = vertices[i];
                    GeoPoint2 point = ucs.ToUcs(new GeoPoint2(world.X, world.Y));

                    if (
                        points.Count == 0
                        || (point - points[points.Count - 1]).Length
                            > ClipSegmentTolerance(points[points.Count - 1], point)
                    )
                    {
                        points.Add(point);
                    }
                }

                if (
                    points.Count > 1
                    && (points[points.Count - 1] - points[0]).Length
                        <= ClipSegmentTolerance(points[points.Count - 1], points[0])
                )
                {
                    points.RemoveAt(points.Count - 1);
                }

                if (HasZeroArea(points) || HasCollinearOpeningWalk(points))
                {
                    c.Write(CadTexts.Get("cmd.xclip.boundaries-with-zero-area-are-not"));
                    yield break;
                }

                if (IsSelfIntersecting(points, ClipIntersectionTolerance(ClipScale(points))))
                {
                    c.Write(CadTexts.Get("cmd.xclip.self-intersecting-clip-boundaries-are-not"));
                    yield break;
                }

                picked.AddRange(points);
                yield break;
            }
        }
    }
}
