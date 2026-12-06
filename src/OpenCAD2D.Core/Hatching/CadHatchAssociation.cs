using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Keeps associative hatches (<c>HPASSOC = 1</c>) in sync with edits to their boundary objects and drops associativity
    /// with AutoCAD 2021's <c>Hatch boundary associativity removed.</c> notice when an outer boundary is erased, a multi-object
    /// boundary opens up, or the hatch itself is transformed without all of its boundaries.
    /// </summary>
    internal static class CadHatchAssociation
    {
        /// <summary>The command-line message AutoCAD 2021 writes whenever an edit removes a hatch's boundary associativity.</summary>
        internal const string DisassociatedNotice = "Hatch boundary associativity removed.";

        /// <summary>
        /// Ties copies of associative hatches made by COPY or MIRROR to the copies of their boundary objects when every
        /// boundary object of the hatch was copied in the same command, matching AutoCAD 2021.
        /// </summary>
        internal static void TieCopies(CadEditScope s, IReadOnlyDictionary<string, DxfEntity> copies)
        {
            var originals = new List<string>(copies.Keys);
            originals.Sort(StringComparer.Ordinal);

            foreach (string original in originals)
            {
                if (
                    !(s.Document.FindEntity(original) is DxfHatch source)
                    || !source.Associative
                    || !(copies[original] is DxfHatch copy)
                    || copy.IsErased
                    || copy.NumberOfLoops != source.NumberOfLoops
                )
                {
                    continue;
                }

                var mapped = new List<IReadOnlyList<DxfEntity>>(source.NumberOfLoops);
                bool allMapped = true;
                int totalObjects = 0;

                for (int i = 0; i < source.NumberOfLoops; i++)
                {
                    IReadOnlyList<DxfEntity> loopObjects = source.GetAssociatedObjectsAt(i);
                    var copiedLoop = new List<DxfEntity>(loopObjects.Count);

                    foreach (DxfEntity entity in loopObjects)
                    {
                        if (copies.TryGetValue(entity.Handle, out DxfEntity copiedEntity) && !copiedEntity.IsErased)
                        {
                            copiedLoop.Add(copiedEntity);
                            totalObjects++;
                        }
                        else
                        {
                            allMapped = false;
                            break;
                        }
                    }

                    if (!allMapped)
                    {
                        break;
                    }

                    mapped.Add(copiedLoop);
                }

                if (allMapped && totalObjects > 0)
                {
                    copy.SetAssociatedObjects(mapped);
                }
            }
        }

        /// <summary>
        /// Follows an edit: updates every associative hatch whose boundary objects changed, drops deleted island loops, and
        /// disassociates hatches whose outer boundary was erased/opened or that were transformed alone.
        /// </summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made,
            List<string> notices
        )
        {
            var followed = new List<CadEditRecord>();
            var transformed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var reshaped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var erased = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var propChanged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                foreach (CadEditRecord record in records)
                {
                    if (record.Handle == null)
                    {
                        continue;
                    }

                    switch (record.Kind)
                    {
                        case CadEditRecordKind.Transformed:
                            transformed.Add(record.Handle);
                            break;
                        case CadEditRecordKind.Reshaped:
                            reshaped.Add(record.Handle);
                            break;
                        case CadEditRecordKind.Erased:
                            erased.Add(record.Handle);
                            break;
                        case CadEditRecordKind.PropertyChanged:
                            propChanged.Add(record.Handle);
                            break;
                    }
                }
            }

            if (transformed.Count == 0 && reshaped.Count == 0 && erased.Count == 0 && propChanged.Count == 0)
            {
                return followed;
            }

            var boundaryChanged = new HashSet<string>(transformed, StringComparer.OrdinalIgnoreCase);
            boundaryChanged.UnionWith(reshaped);
            boundaryChanged.UnionWith(erased);
            boundaryChanged.UnionWith(propChanged);

            var candidates = new SortedSet<string>(StringComparer.Ordinal);

            foreach (string handle in transformed)
            {
                if (
                    document.FindEntity(handle) is DxfHatch transformedHatch
                    && !transformedHatch.IsErased
                    && transformedHatch.Associative
                )
                {
                    candidates.Add(transformedHatch.Handle.ToUpperInvariant());
                }
            }

            foreach (string handle in boundaryChanged)
            {
                DxfEntity entity = document.FindKept(handle);

                if (entity == null)
                {
                    continue;
                }

                foreach (string reactor in entity.GetPersistentReactorIds())
                {
                    if (
                        document.Database.TryGetObject(reactor, out DxfDBObject found)
                        && found is DxfHatch reactorHatch
                        && !reactorHatch.IsErased
                        && reactorHatch.Associative
                    )
                    {
                        candidates.Add(reactorHatch.Handle.ToUpperInvariant());
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return followed;
            }

            bool anyDisassociated = false;

            foreach (string handle in candidates)
            {
                if (!(document.FindEntity(handle) is DxfHatch hatch) || hatch.IsErased || !hatch.Associative)
                {
                    continue;
                }

                try
                {
                    FollowResult outcome = FollowOne(
                        document,
                        hatch,
                        transformed,
                        reshaped,
                        erased,
                        propChanged,
                        boundaryChanged
                    );

                    if (outcome == FollowResult.Disassociated)
                    {
                        anyDisassociated = true;
                        followed.Add(
                            new CadEditRecord(CadEditRecordKind.PropertyChanged, hatch.Handle, "Associative")
                            {
                                Space = document.FindSpace(hatch.Handle)?.Name,
                            }
                        );
                    }
                    else if (outcome == FollowResult.Updated)
                    {
                        followed.Add(
                            new CadEditRecord(CadEditRecordKind.Reshaped, hatch.Handle)
                            {
                                Space = document.FindSpace(hatch.Handle)?.Name,
                            }
                        );
                    }
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn(
                        "CadHatchAssociation: the associative hatch " + hatch.Handle + " could not be updated.",
                        exception
                    );
                }
            }

            if (anyDisassociated)
            {
                notices?.Add(DisassociatedNotice);
            }

            return followed;
        }

        private enum FollowResult
        {
            Unchanged,
            Updated,
            Disassociated,
        }

        private static FollowResult FollowOne(
            CadDocument document,
            DxfHatch hatch,
            HashSet<string> transformed,
            HashSet<string> reshaped,
            HashSet<string> erased,
            HashSet<string> propChanged,
            HashSet<string> boundaryChanged
        )
        {
            List<List<string>> rawLoopSources = ReadLoopSourceHandles(hatch);

            if (rawLoopSources.Count != hatch.NumberOfLoops || !rawLoopSources.Any(l => l.Count > 0))
            {
                return FollowResult.Unchanged;
            }

            // Case 1: the hatch itself was transformed in this edit.
            if (transformed.Contains(hatch.Handle))
            {
                bool allBoundariesTransformedTogether = true;

                foreach (List<string> loopSources in rawLoopSources)
                {
                    foreach (string sourceHandle in loopSources)
                    {
                        if (
                            !transformed.Contains(sourceHandle)
                            || erased.Contains(sourceHandle)
                            || reshaped.Contains(sourceHandle)
                        )
                        {
                            allBoundariesTransformedTogether = false;
                            break;
                        }
                    }

                    if (!allBoundariesTransformedTogether)
                    {
                        break;
                    }
                }

                if (allBoundariesTransformedTogether)
                {
                    return FollowResult.Unchanged;
                }

                hatch.Associative = false;
                return FollowResult.Disassociated;
            }

            // Case 2: boundary object(s) were edited or erased while the hatch itself was not transformed.
            bool anySourceTouched = false;
            bool anyGeometricChange = false;

            foreach (List<string> loopSources in rawLoopSources)
            {
                foreach (string sourceHandle in loopSources)
                {
                    if (boundaryChanged.Contains(sourceHandle))
                    {
                        anySourceTouched = true;

                        if (
                            transformed.Contains(sourceHandle)
                            || reshaped.Contains(sourceHandle)
                            || erased.Contains(sourceHandle)
                        )
                        {
                            anyGeometricChange = true;
                        }
                    }
                }
            }

            if (!anySourceTouched)
            {
                return FollowResult.Unchanged;
            }

            CadSpace space = document.FindSpace(hatch.Handle);
            int loopCount = hatch.NumberOfLoops;
            var rebuiltEntries = new List<RebuiltLoop>(loopCount);
            bool anyLoopChanged = false;

            for (int i = 0; i < loopCount; i++)
            {
                DxfHatchLoopTypes originalType = hatch.LoopTypeAt(i);
                bool isExternal = (originalType & DxfHatchLoopTypes.External) != 0 || loopCount == 1;
                List<string> sourceHandles = rawLoopSources[i];
                var liveEntities = new List<DxfEntity>(sourceHandles.Count);
                bool anyMissingOrErased = false;
                bool loopSourceTouched = false;

                foreach (string sourceHandle in sourceHandles)
                {
                    if (boundaryChanged.Contains(sourceHandle))
                    {
                        loopSourceTouched = true;
                    }

                    DxfEntity entity = document.FindEntity(sourceHandle);

                    if (entity == null || entity.IsErased || erased.Contains(sourceHandle))
                    {
                        anyMissingOrErased = true;
                    }
                    else
                    {
                        liveEntities.Add(entity);
                    }
                }

                if (anyMissingOrErased)
                {
                    if (isExternal)
                    {
                        hatch.Associative = false;
                        return FollowResult.Disassociated;
                    }

                    // Island boundary erased while outer boundary remains intact: drop the island loop and stay associative.
                    anyLoopChanged = true;
                    continue;
                }

                if (!loopSourceTouched || liveEntities.Count == 0)
                {
                    rebuiltEntries.Add(new RebuiltLoop(hatch.GetLoopAt(i), null, liveEntities));
                    continue;
                }

                bool wasPolyline = (originalType & DxfHatchLoopTypes.Polyline) != 0;
                DxfHatchLoopTypes flags = originalType & ~DxfHatchLoopTypes.Polyline;
                CadBoundaryLoop rebuilt = RebuildLoop(document, space, liveEntities, hatch, wasPolyline, flags);

                if (rebuilt == null)
                {
                    hatch.Associative = false;
                    return FollowResult.Disassociated;
                }

                if (!anyGeometricChange && LoopMatchesExisting(hatch.GetLoopAt(i), rebuilt))
                {
                    rebuiltEntries.Add(new RebuiltLoop(hatch.GetLoopAt(i), null, liveEntities));
                    continue;
                }

                anyLoopChanged = true;
                rebuiltEntries.Add(new RebuiltLoop(null, rebuilt, liveEntities));
            }

            if (rebuiltEntries.Count == 0)
            {
                hatch.Associative = false;
                return FollowResult.Disassociated;
            }

            if (!anyLoopChanged)
            {
                return FollowResult.Unchanged;
            }

            for (int k = hatch.NumberOfLoops - 1; k >= 0; k--)
            {
                hatch.RemoveLoopAt(k);
            }

            var associated = new List<IReadOnlyList<DxfEntity>>(rebuiltEntries.Count);

            foreach (RebuiltLoop entry in rebuiltEntries)
            {
                if (entry.Rebuilt != null)
                {
                    CadCommands.AppendLoops(hatch, new List<CadBoundaryLoop> { entry.Rebuilt });
                }
                else
                {
                    hatch.AppendLoop(entry.Kept);
                }

                associated.Add(entry.Sources);
            }

            hatch.SetAssociatedObjects(associated);
            return FollowResult.Updated;
        }

        private sealed class RebuiltLoop
        {
            internal RebuiltLoop(DxfHatchLoop kept, CadBoundaryLoop rebuilt, IReadOnlyList<DxfEntity> sources)
            {
                Kept = kept;
                Rebuilt = rebuilt;
                Sources = sources;
            }

            internal DxfHatchLoop Kept { get; }

            internal CadBoundaryLoop Rebuilt { get; }

            internal IReadOnlyList<DxfEntity> Sources { get; }
        }

        private static CadBoundaryLoop RebuildLoop(
            CadDocument document,
            CadSpace space,
            List<DxfEntity> liveEntities,
            DxfHatch hatch,
            bool wasPolyline,
            DxfHatchLoopTypes flags
        )
        {
            if (liveEntities.Count == 1)
            {
                IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.FromObjects(
                    document,
                    new[] { liveEntities[0].Handle },
                    Tolerance.Default,
                    out _
                );

                if (found.Count != 1)
                {
                    return null;
                }

                CadBoundaryLoop loop = found[0];
                loop.Flags = flags;
                loop.Selected = !wasPolyline;
                return loop;
            }

            if (space == null)
            {
                return null;
            }

            var candidateHandles = new HashSet<string>(
                liveEntities.Select(e => e.Handle),
                StringComparer.OrdinalIgnoreCase
            );

            foreach (GeoPoint2 probe in MultiEntityProbes(liveEntities, hatch))
            {
                IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                    document,
                    space,
                    probe,
                    Tolerance.Default,
                    null,
                    candidateHandles,
                    0.0,
                    0.0
                );

                if (found != null && found.Count > 0)
                {
                    CadBoundaryLoop outer = found[0];
                    outer.Flags = flags;
                    outer.Selected = !wasPolyline;
                    return outer;
                }
            }

            return null;
        }

        /// <summary>
        /// Produces interior candidate points for tracing a closed loop formed by multiple boundary entities (e.g. four LINEs):
        /// perpendicular offsets on both sides of the first curve's midpoint, plus the hatch's existing seed points as fallback.
        /// </summary>
        private static IEnumerable<GeoPoint2> MultiEntityProbes(List<DxfEntity> entities, DxfHatch hatch)
        {
            foreach (DxfEntity entity in entities)
            {
                if (TryEdgeSample(entity, out GeoPoint2 mid, out GeoVector2 normal, out double length))
                {
                    double[] fractions = { 1E-3, 1E-2, 1E-4 };

                    foreach (double fraction in fractions)
                    {
                        double eps = Math.Max(length * fraction, 1E-5);
                        yield return new GeoPoint2(mid.X + normal.X * eps, mid.Y + normal.Y * eps);
                        yield return new GeoPoint2(mid.X - normal.X * eps, mid.Y - normal.Y * eps);
                    }

                    break;
                }
            }

            for (int i = 0; i < hatch.NumSeedPoints; i++)
            {
                yield return hatch.GetSeedPointAt(i);
            }
        }

        private static bool TryEdgeSample(DxfEntity entity, out GeoPoint2 mid, out GeoVector2 normal, out double length)
        {
            mid = default;
            normal = default;
            length = 0.0;

            if (entity is DxfLine line)
            {
                double dx = line.EndPoint.X - line.StartPoint.X;
                double dy = line.EndPoint.Y - line.StartPoint.Y;
                length = Math.Sqrt(dx * dx + dy * dy);

                if (length <= 1E-9)
                {
                    return false;
                }

                mid = new GeoPoint2(
                    (line.StartPoint.X + line.EndPoint.X) * 0.5,
                    (line.StartPoint.Y + line.EndPoint.Y) * 0.5
                );
                normal = new GeoVector2(-dy / length, dx / length);
                return true;
            }

            if (entity is DxfCurve curve)
            {
                try
                {
                    double start = curve.StartParam;
                    double end = curve.EndParam;
                    double half = (start + end) * 0.5;
                    GeoPoint3 p = curve.GetPointAtParameter(half);
                    GeoVector3 tangent = curve.GetFirstDerivative(half);
                    double tLen = Math.Sqrt(tangent.X * tangent.X + tangent.Y * tangent.Y);

                    if (tLen <= 1E-9)
                    {
                        return false;
                    }

                    length = Math.Max(curve.GetDistanceAtParameter(end), 1.0);
                    mid = new GeoPoint2(p.X, p.Y);
                    normal = new GeoVector2(-tangent.Y / tLen, tangent.X / tLen);
                    return true;
                }
                catch (Exception e)
                    when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>Checks whether a rebuilt loop has the same 2D outline as an existing loop (to avoid rewriting on non-geometric property edits).</summary>
        private static bool LoopMatchesExisting(DxfHatchLoop existing, CadBoundaryLoop rebuilt)
        {
            CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(existing, 0);

            if (shape == null || shape.IsCircle || rebuilt.Curve != null)
            {
                return false;
            }

            if (shape.Points.Count != rebuilt.Vertices.Count)
            {
                return false;
            }

            double tol = Tolerance.Default.EqualPoint;

            for (int i = 0; i < shape.Points.Count; i++)
            {
                GeoPoint2 p = shape.Points[i];
                GeoPoint2 v = rebuilt.Vertices[i];

                if (
                    Math.Abs(p.X - v.X) > tol
                    || Math.Abs(p.Y - v.Y) > tol
                    || Math.Abs(shape.Bulges[i] - rebuilt.Bulges[i]) > 1E-9
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Reads the raw group 330 source handles of every boundary loop in the <c>AcDbHatch</c> record, including handles of
        /// entities that were just erased in the current edit.
        /// </summary>
        private static List<List<string>> ReadLoopSourceHandles(DxfHatch hatch)
        {
            var loops = new List<List<string>>();
            DxfFile file = hatch.Item.File;
            IReadOnlyList<DxfTypedValue> groups = file.GroupsOf(hatch.Item);
            bool inHatch = false;
            bool inPaths = false;
            List<string> current = null;

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (!inHatch)
                {
                    if (code == 100 && string.Equals(groups[i].Value?.Trim(), "AcDbHatch", StringComparison.Ordinal))
                    {
                        inHatch = true;
                    }

                    continue;
                }

                if (!inPaths)
                {
                    if (code == 91)
                    {
                        inPaths = true;
                    }

                    continue;
                }

                if (code == 92)
                {
                    current = new List<string>();
                    loops.Add(current);
                    continue;
                }

                if (code == 75 || code == 76 || code == 78 || code == 98 || code == 450)
                {
                    break;
                }

                if (current != null && code == 330)
                {
                    string handle = groups[i].Value?.Trim();

                    if (!string.IsNullOrEmpty(handle))
                    {
                        current.Add(handle);
                    }
                }
            }

            return loops;
        }
    }
}
