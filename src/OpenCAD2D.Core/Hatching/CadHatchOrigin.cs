using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The origin a hatch's pattern is laid from, as HATCHSETORIGIN sets it. A hatch keeps its origin in the base points of its
    /// pattern lines (each one the base point its pattern gives, scaled and turned, moved by the origin) and in its <c>ACAD</c>
    /// extended data (<c>1010/1020/1030</c>). The origin is worked back from the pattern lines where the pattern is user-defined,
    /// one of the presenter's own, or in a file of its own name on the support path (ZIGLINE in ZIGLINE.pat), and taken as the
    /// origin of the plane where it is not.
    /// </summary>
    internal static class CadHatchOrigin
    {
        /// <summary>Whether a hatch has pattern lines of its own to lay from an origin.</summary>
        internal static bool HasLines(DxfHatch hatch) =>
            !hatch.IsSolidFill && !hatch.IsGradient && hatch.NumberOfPatternDefinitions > 0;

        /// <summary>
        /// Gets the origin a hatch's pattern is laid from: the base point of its first line less the one the presenter's pattern
        /// of that name gives it at the hatch's angle and scale (its offsets over the pattern's, for an annotative hatch whose
        /// lines are scaled again); (0, 0) for a pattern neither the presenter nor a file of the support path has, and for a hatch
        /// with no lines of its own.
        /// ANSI32 at angle 30 and scale 2 with its lines moved by (10, 5) has its first line based at (10, 5): the origin is
        /// (10, 5).
        /// </summary>
        /// <param name="hatch">The hatch.</param>
        /// <param name="document">The document whose support folders the pattern file is looked for in; null to look in the presenter's own set alone.</param>
        /// <returns>The origin, in the plane of the hatch.</returns>
        internal static GeoPoint2 Of(DxfHatch hatch, CadDocument document = null) =>
            Of(hatch, HasLines(hatch) ? PatternOf(hatch, document) : null);

        /// <summary>
        /// Gets the origin a hatch's pattern is laid from, as <see cref="Of(DxfHatch, CadDocument)"/> does, from the pattern already
        /// found (<see cref="PatternOf"/>), for a caller that asks again and again of one hatch and reads its file once.
        /// </summary>
        /// <param name="hatch">The hatch.</param>
        /// <param name="pattern">The pattern the hatch was laid from; null where there is none, the origin then (0, 0).</param>
        /// <returns>The origin, in the plane of the hatch.</returns>
        internal static GeoPoint2 Of(DxfHatch hatch, CadHatchPattern pattern)
        {
            TryOf(hatch, pattern, out GeoPoint2 origin);
            return origin;
        }

        private static bool TryOf(DxfHatch hatch, CadHatchPattern pattern, out GeoPoint2 origin)
        {
            origin = new GeoPoint2(0.0, 0.0);

            if (!HasLines(hatch))
            {
                TryReadOriginXData(hatch, out origin);
                return false;
            }

            if (hatch.PatternType == DxfHatchPatternType.UserDefined)
            {
                DxfPatternDefinition userLine = hatch.GetPatternDefinitionAt(0);
                origin = new GeoPoint2(userLine.BaseX, userLine.BaseY);
                return true;
            }

            if (pattern == null)
            {
                TryReadOriginXData(hatch, out origin);
                return false;
            }

            IReadOnlyList<DxfPatternDefinition> laid = pattern.Place(
                hatch.PatternAngle * 180.0 / Math.PI,
                hatch.PatternScale,
                0.0,
                0.0
            );

            if (laid.Count != hatch.NumberOfPatternDefinitions)
            {
                return false;
            }

            // An annotative hatch has its lines scaled again by the annotation scale: the first line's step shows by how much.
            DxfPatternDefinition first = hatch.GetPatternDefinitionAt(0);
            double had = Math.Sqrt(first.OffsetX * first.OffsetX + first.OffsetY * first.OffsetY);
            double gives = Math.Sqrt(laid[0].OffsetX * laid[0].OffsetX + laid[0].OffsetY * laid[0].OffsetY);
            double factor = gives > 0.0 && had > 0.0 ? had / gives : 1.0;
            origin = new GeoPoint2(first.BaseX - laid[0].BaseX * factor, first.BaseY - laid[0].BaseY * factor);
            return true;
        }

        /// <summary>
        /// The pattern a hatch was laid from: the presenter's own of its name, else a pattern of that name in a file of its own
        /// name on the document's support path (ZIGLINE in ZIGLINE.pat), as AutoCAD finds a custom pattern; null where there is
        /// none, or no document to look through.
        /// </summary>
        internal static CadHatchPattern PatternOf(DxfHatch hatch, CadDocument document)
        {
            string name = (hatch.PatternName ?? string.Empty).Trim();

            if (name.Length == 0)
            {
                return null;
            }

            DxfDatabase database = document?.Database ?? (hatch.IsResident ? hatch.Item.File.Database : null);

            if (hatch.PatternType == DxfHatchPatternType.CustomDefined)
            {
                CadHatchPattern custom = FindOnSupportPath(name, document);
                return custom ?? CadPatternFile.InUnitsOf(CadPatternFile.FindBuiltIn(name), database);
            }

            return CadPatternFile.InUnitsOf(CadPatternFile.FindBuiltIn(name), database)
                ?? FindOnSupportPath(name, document);
        }

        internal static CadHatchPattern FindOnSupportPath(string name, CadDocument document)
        {
            if (document == null)
            {
                return null;
            }

            string path = CadSupportFiles.Find(document, name + ".pat");

            if (path == null)
            {
                return null;
            }

            try
            {
                return CadPatternFile
                    .Read(path)
                    .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is ArgumentException
                    || e is NotSupportedException
                )
            {
                GeometryHelperLog.Debug("CadHatchOrigin: " + path + " was not read (" + e.Message + ").");
                return null;
            }
        }

        /// <summary>Lays a hatch's pattern from another origin, each line's base point moved by what the origin moves.</summary>
        /// <param name="hatch">The hatch.</param>
        /// <param name="origin">The new origin, in the plane of the hatch.</param>
        /// <param name="document">The document the pattern file is looked for through, as <see cref="Of(DxfHatch, CadDocument)"/> takes it.</param>
        /// <returns>False, nothing moved, for a hatch with no lines of its own (<see cref="HasLines"/>).</returns>
        internal static bool MoveTo(DxfHatch hatch, GeoPoint2 origin, CadDocument document = null) =>
            MoveTo(hatch, origin, HasLines(hatch) ? PatternOf(hatch, document) : null);

        /// <summary>Lays a hatch's pattern from another origin, as <see cref="MoveTo(DxfHatch, GeoPoint2, CadDocument)"/> does, from the pattern already found.</summary>
        /// <param name="hatch">The hatch.</param>
        /// <param name="origin">The new origin, in the plane of the hatch.</param>
        /// <param name="pattern">The pattern the hatch was laid from (<see cref="PatternOf"/>); null where there is none, in which case the lines are left unchanged as in AutoCAD.</param>
        /// <returns>False, nothing moved, for a hatch with no lines of its own (<see cref="HasLines"/>) or whose pattern definition was not found.</returns>
        internal static bool MoveTo(DxfHatch hatch, GeoPoint2 origin, CadHatchPattern pattern)
        {
            if (hatch.IsSolidFill || hatch.IsGradient)
            {
                if (hatch.IsResident)
                {
                    WriteOriginXData(hatch, origin);
                }

                return true;
            }

            if (!TryOf(hatch, pattern, out GeoPoint2 was))
            {
                if (hatch.IsResident)
                {
                    WriteOriginXData(hatch, origin);
                }

                return false;
            }

            ShiftLines(hatch, origin.X - was.X, origin.Y - was.Y);

            if (hatch.IsResident)
            {
                WriteOriginXData(hatch, origin);
            }

            return true;
        }

        /// <summary>
        /// Reads the hatch origin stored in <c>ACAD</c> extended data (<c>1010/1020</c>), returning false when absent.
        /// </summary>
        internal static bool TryReadOriginXData(DxfHatch hatch, out GeoPoint2 origin)
        {
            origin = new GeoPoint2(0.0, 0.0);

            if (hatch == null || hatch.IsErased || !hatch.IsResident)
            {
                return false;
            }

            IReadOnlyList<DxfTypedValue> existing = hatch.GetXDataForApplication("ACAD");

            if (existing == null || existing.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < existing.Count; i++)
            {
                if (existing[i].TypeCode != 1010)
                {
                    continue;
                }

                if (
                    !double.TryParse(
                        existing[i].Value?.Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double x
                    )
                )
                {
                    return false;
                }

                double y = 0.0;

                if (
                    i + 1 < existing.Count
                    && existing[i + 1].TypeCode == 1020
                    && double.TryParse(
                        existing[i + 1].Value?.Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double parsedY
                    )
                )
                {
                    y = parsedY;
                }

                origin = new GeoPoint2(x, y);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Finds the index of the first DXF group inside the <c>AcDbHatch</c> subclass marker of <paramref name="hatch"/>,
        /// returning <c>groups.Count</c> when no <c>AcDbHatch</c> marker is present.
        /// </summary>
        internal static int AcDbHatchStart(DxfHatch hatch, out DxfFile file, out IReadOnlyList<DxfTypedValue> groups)
        {
            file = hatch.Item.File;
            groups = file.GroupsOf(hatch.Item);

            for (int i = 0; i < groups.Count; i++)
            {
                if (
                    groups[i].TypeCode == 100
                    && string.Equals(groups[i].Value?.Trim(), "AcDbHatch", StringComparison.Ordinal)
                )
                {
                    return i + 1;
                }
            }

            return groups.Count;
        }

        /// <summary>
        /// Writes the hatch origin into the <c>ACAD</c> extended data (<c>1010/1020/1030</c>), matching AutoCAD 2021, while
        /// preserving any other <c>ACAD</c> extended data groups already on the hatch.
        /// </summary>
        internal static void WriteOriginXData(DxfHatch hatch, GeoPoint2 origin)
        {
            if (hatch == null || hatch.IsErased)
            {
                return;
            }

            var x = new DxfTypedValue(1010, origin.X.ToString("R", CultureInfo.InvariantCulture));
            var y = new DxfTypedValue(1020, origin.Y.ToString("R", CultureInfo.InvariantCulture));
            var z = new DxfTypedValue(1030, "0");
            IReadOnlyList<DxfTypedValue> existing = hatch.GetXDataForApplication("ACAD");

            if (existing == null || existing.Count == 0)
            {
                hatch.XData = new[] { new DxfTypedValue(1001, "ACAD"), x, y, z };
                return;
            }

            var updated = new List<DxfTypedValue>(existing.Count + 3);
            bool replaced = false;

            for (int i = 0; i < existing.Count; i++)
            {
                if (!replaced && existing[i].TypeCode == 1010)
                {
                    updated.Add(x);

                    if (i + 1 < existing.Count && existing[i + 1].TypeCode == 1020)
                    {
                        i++;
                    }

                    updated.Add(y);

                    if (i + 1 < existing.Count && existing[i + 1].TypeCode == 1030)
                    {
                        i++;
                    }

                    updated.Add(z);
                    replaced = true;
                }
                else
                {
                    updated.Add(existing[i]);
                }
            }

            if (!replaced)
            {
                updated.Add(x);
                updated.Add(y);
                updated.Add(z);
            }

            hatch.XData = updated;
        }

        /// <summary>Shifts every pattern line's base point by <paramref name="dx"/> and <paramref name="dy"/>.</summary>
        internal static void ShiftLines(DxfHatch hatch, double dx, double dy)
        {
            if ((dx == 0.0 && dy == 0.0) || hatch.NumberOfPatternDefinitions == 0)
            {
                return;
            }

            if (hatch.PatternType == DxfHatchPatternType.UserDefined)
            {
                ShiftUserDefinedLines(hatch, dx, dy);
                return;
            }

            var lines = new List<DxfPatternDefinition>(hatch.NumberOfPatternDefinitions);

            for (int i = 0; i < hatch.NumberOfPatternDefinitions; i++)
            {
                DxfPatternDefinition line = hatch.GetPatternDefinitionAt(i);
                lines.Add(
                    new DxfPatternDefinition(
                        line.Angle,
                        line.BaseX + dx,
                        line.BaseY + dy,
                        line.OffsetX,
                        line.OffsetY,
                        line.GetDashes()
                    )
                );
            }

            hatch.SetPatternDefinitions(lines);
        }

        /// <summary>
        /// Sets the base point (groups 43 and 44) of every line of a user-defined hatch to (<paramref name="originX"/>,
        /// <paramref name="originY"/>), skipping the edit when every line already sits there.
        /// </summary>
        internal static void SetUserDefinedOrigin(DxfHatch hatch, double originX, double originY)
        {
            if (hatch.PatternType != DxfHatchPatternType.UserDefined || hatch.NumberOfPatternDefinitions == 0)
            {
                return;
            }

            bool allMatch = true;

            for (int i = 0; i < hatch.NumberOfPatternDefinitions; i++)
            {
                DxfPatternDefinition line = hatch.GetPatternDefinitionAt(i);

                if (line.BaseX != originX || line.BaseY != originY)
                {
                    allMatch = false;
                    break;
                }
            }

            if (allMatch)
            {
                return;
            }

            EditUserDefinedBasePoints(hatch, originX, originY, relative: false);
        }

        /// <summary>
        /// Shifts or sets groups 43 and 44 of every pattern line in a user-defined hatch directly in the DXF record, since
        /// <see cref="DxfHatch.SetPatternDefinitions"/> refuses <see cref="DxfHatchPatternType.UserDefined"/>.
        /// </summary>
        private static void ShiftUserDefinedLines(DxfHatch hatch, double dx, double dy) =>
            EditUserDefinedBasePoints(hatch, dx, dy, relative: true);

        private static void EditUserDefinedBasePoints(DxfHatch hatch, double x, double y, bool relative)
        {
            int start = AcDbHatchStart(hatch, out DxfFile file, out IReadOnlyList<DxfTypedValue> groups);
            bool inPattern = false;

            for (int i = start; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (!inPattern)
                {
                    if (code == 78)
                    {
                        inPattern = true;
                    }

                    continue;
                }

                if (code == 43 || code == 44)
                {
                    double value = code == 43 ? x : y;

                    if (relative)
                    {
                        if (value == 0.0)
                        {
                            continue;
                        }

                        double current = double.TryParse(
                            groups[i].Value?.Trim(),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double parsed
                        )
                            ? parsed
                            : 0.0;
                        value = current + value;
                    }

                    file.SetValueAt(hatch.Item, i, value.ToString("R", CultureInfo.InvariantCulture));
                }
                else if (code != 53 && code != 45 && code != 46 && code != 79 && code != 49)
                {
                    break;
                }
            }
        }
    }
}
