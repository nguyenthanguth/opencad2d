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
    /// The edits of <see cref="CadMake"/> that run LENGTHEN, FILLET and CHAMFER in one atomic undo step with pick-target
    /// validation, clean session trim mode and full rollback on failure (including inside an outer undo group).
    /// </summary>
    public static partial class CadMake
    {
        private static DxfEntity RequireInWorkingSpace(CadDocument document, string handle)
        {
            DxfEntity entity = Existing(document, handle);
            CadSpace owner = document.FindSpace(entity.Handle);

            if (!ReferenceEquals(owner, document.WorkingSpace))
            {
                throw new ArgumentException(
                    "The layout "
                        + document.WorkingSpace.Name
                        + " has no object "
                        + handle
                        + ": a command works in the current layout (set_current_layout changes it)."
                );
            }

            return entity;
        }

        private static bool PicksHandle(CadDocument document, double x, double y, double aperture, string handle)
        {
            IReadOnlyList<string> picked = document.GetPickIndex(document.WorkingSpace).Pick(x, y, aperture);
            return picked.Count > 0 && string.Equals(picked[0], handle, StringComparison.OrdinalIgnoreCase);
        }

        private static string OutputTail(CadCommandSession session, int mark)
        {
            string[] lines = session
                .History.Skip(mark)
                .Select(l => (l ?? string.Empty).Trim())
                .Where(l => l.Length > 0)
                .ToArray();
            return string.Join(" | ", lines.Skip(Math.Max(0, lines.Length - 6)));
        }

        private static string EntityFingerprint(CadDocument document, CadSpace space, string handle)
        {
            DxfEntity entity = document.FindEntity(handle);

            if (entity == null || entity.IsErased)
            {
                return "<erased>";
            }

            switch (entity)
            {
                case DxfLine line:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "L:{0:R},{1:R},{2:R},{3:R}",
                        line.StartPoint.X,
                        line.StartPoint.Y,
                        line.EndPoint.X,
                        line.EndPoint.Y
                    );
                case DxfArc arc:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "A:{0:R},{1:R},{2:R},{3:R},{4:R}",
                        arc.Center.X,
                        arc.Center.Y,
                        arc.Radius,
                        arc.StartAngle,
                        arc.EndAngle
                    );
                case DxfCircle circle:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "C:{0:R},{1:R},{2:R}",
                        circle.Center.X,
                        circle.Center.Y,
                        circle.Radius
                    );
                case DxfPolyline poly:
                {
                    var parts = new List<string>(poly.NumberOfVertices + 1) { poly.Closed ? "P1" : "P0" };

                    for (int i = 0; i < poly.NumberOfVertices; i++)
                    {
                        GeoPoint2 v = poly.GetPoint2dAt(i);
                        parts.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "{0:R},{1:R},{2:R}",
                                v.X,
                                v.Y,
                                poly.GetBulgeAt(i)
                            )
                        );
                    }

                    return string.Join(";", parts);
                }
                default:
                {
                    DisplayItem2 shown = document
                        .GetDisplay(space)
                        .Items.FirstOrDefault(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase));
                    DisplayBox b = shown != null ? shown.Bounds : DisplayBox.Empty;
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "O:{0:R},{1:R},{2:R},{3:R}",
                        b.MinX,
                        b.MinY,
                        b.MaxX,
                        b.MaxY
                    );
                }
            }
        }

        private static Dictionary<string, string> Fingerprints(
            CadDocument document,
            CadSpace space,
            IReadOnlyList<string> handles
        )
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string h in handles)
            {
                map[h] = EntityFingerprint(document, space, h);
            }

            return map;
        }

        private static bool AnyChanged(
            CadDocument document,
            CadSpace space,
            IReadOnlyList<string> given,
            HashSet<string> beforeHandles,
            Dictionary<string, string> beforeFingerprints
        )
        {
            var afterHandles = new HashSet<string>(Handles(document, space.Name), StringComparer.OrdinalIgnoreCase);

            if (afterHandles.Count != beforeHandles.Count || !afterHandles.SetEquals(beforeHandles))
            {
                return true;
            }

            foreach (string h in given)
            {
                if (
                    beforeFingerprints.TryGetValue(h, out string before)
                    && EntityFingerprint(document, space, h) != before
                )
                {
                    return true;
                }
            }

            return false;
        }

        private static IReadOnlyList<string> Lengthen(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");
            string mode = Required(args, "mode");
            double value = args.Number("value") ?? throw new ArgumentException("The edit needs value.");

            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentException("The value is a finite number.");
            }

            if (mode != "DE" && mode != "T" && mode != "P")
            {
                throw new ArgumentException("The mode is DE, T or P.");
            }

            GeoPoint3 p = Point2D(args, "end_point");
            RequireInWorkingSpace(document, handle);
            CadSpace space = document.WorkingSpace;

            return InOneStep(document, Step, () =>
            {
                var session = new CadCommandSession(document, null, attachFieldVariable: false);

                if (!PicksHandle(document, p.X, p.Y, session.PickAperture, handle))
                {
                    throw new InvalidOperationException(
                        "The command changed nothing. The pick point did not hit " + handle + "." // not translated: what the MCP server and Remote read
                    );
                }

                var given = new[] { handle };
                var beforeHandles = new HashSet<string>(
                    Handles(document, space.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                Dictionary<string, string> before = Fingerprints(document, space, given);
                int mark = session.History.Count;

                session.Feed("LENGTHEN");
                session.Feed(mode);
                session.Feed(value.ToString("R", CultureInfo.InvariantCulture));
                session.Feed(new GeoPoint2(p.X, p.Y));
                session.Feed(string.Empty);

                if (session.IsRunning)
                {
                    string waiting = session.PromptText;
                    session.Escape();
                    throw new InvalidOperationException(
                        "The command was still asking \"" // not translated: what the MCP server and Remote read
                            + waiting
                            + "\" and was cancelled. "
                            + OutputTail(session, mark)
                    );
                }

                string tail = OutputTail(session, mark);

                if (!AnyChanged(document, space, given, beforeHandles, before))
                {
                    throw new InvalidOperationException("The command changed nothing. The command line said: " + tail); // not translated: what the MCP server and Remote read
                }

                return new[] { tail };
            });
        }

        private static void FeedCorner(CadDocument document, CadCommandSession session, string handle, GeoPoint3? point)
        {
            if (point.HasValue)
            {
                if (!PicksHandle(document, point.Value.X, point.Value.Y, session.PickAperture, handle))
                {
                    throw new InvalidOperationException(
                        "The command changed nothing. The pick point did not hit " + handle + "." // not translated: what the MCP server and Remote read
                    );
                }

                session.Feed(new GeoPoint2(point.Value.X, point.Value.Y));
                return;
            }

            DxfEntity entity = document.FindEntity(handle);

            if (entity is DxfCurve curve && !(curve is DxfXline) && !(curve is DxfRay))
            {
                GeoPoint3 middle = curve.GetPointAtParameter((curve.StartParam + curve.EndParam) / 2.0);

                if (PicksHandle(document, middle.X, middle.Y, session.PickAperture, handle))
                {
                    session.Feed(new GeoPoint2(middle.X, middle.Y));
                    return;
                }
            }

            session.FeedSelection(new[] { handle });
        }

        private static GeoPoint3? OptionalPoint2D(CadMakeArgs args, string name) =>
            args.Numbers(name).Count == 0 ? (GeoPoint3?)null : Point2D(args, name);

        private static IReadOnlyList<string> Fillet(CadDocument document, CadMakeArgs args)
        {
            string first = Required(args, "first");
            string second = args.Text("second");
            second = string.IsNullOrWhiteSpace(second) ? null : second.Trim();
            double radius = args.Number("radius") ?? throw new ArgumentException("The edit needs radius.");

            if (!(radius >= 0.0) || double.IsInfinity(radius))
            {
                throw new ArgumentException("The radius is 0 or more.");
            }

            GeoPoint3? firstPoint = OptionalPoint2D(args, "first_point");
            GeoPoint3? secondPoint = OptionalPoint2D(args, "second_point");
            RequireInWorkingSpace(document, first);

            if (second != null)
            {
                RequireInWorkingSpace(document, second);
            }

            CadSpace space = document.WorkingSpace;
            List<string> given =
                second == null || string.Equals(first, second, StringComparison.OrdinalIgnoreCase)
                    ? new List<string> { first }
                    : new List<string> { first, second };

            return InOneStep(document, Step, () =>
            {
                double wasRadius = document.Database.Filletrad;
                var session = new CadCommandSession(document, null, attachFieldVariable: false);
                var beforeHandles = new HashSet<string>(
                    Handles(document, space.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                Dictionary<string, string> before = Fingerprints(document, space, given);
                int mark = session.History.Count;

                if (second != null)
                {
                    if (
                        firstPoint.HasValue
                        && !PicksHandle(document, firstPoint.Value.X, firstPoint.Value.Y, session.PickAperture, first)
                    )
                    {
                        throw new InvalidOperationException(
                            "The command changed nothing. The pick point did not hit " + first + "." // not translated: what the MCP server and Remote read
                        );
                    }

                    if (
                        secondPoint.HasValue
                        && !PicksHandle(
                            document,
                            secondPoint.Value.X,
                            secondPoint.Value.Y,
                            session.PickAperture,
                            second
                        )
                    )
                    {
                        throw new InvalidOperationException(
                            "The command changed nothing. The pick point did not hit " + second + "." // not translated: what the MCP server and Remote read
                        );
                    }
                }

                try
                {
                    session.Feed("FILLET");
                    session.Feed("R");
                    session.Feed(radius.ToString("R", CultureInfo.InvariantCulture));

                    if (second == null)
                    {
                        session.Feed("P");
                        session.FeedSelection(new[] { first });
                    }
                    else
                    {
                        FeedCorner(document, session, first, firstPoint);
                        FeedCorner(document, session, second, secondPoint);
                    }

                    if (session.IsRunning)
                    {
                        string waiting = session.PromptText;
                        session.Escape();
                        throw new InvalidOperationException(
                            "The command was still asking \"" // not translated: what the MCP server and Remote read
                                + waiting
                                + "\" and was cancelled. "
                                + OutputTail(session, mark)
                        );
                    }
                }
                finally
                {
                    if (Math.Abs(document.Database.Filletrad - wasRadius) > Tolerance.Default.EqualPoint)
                    {
                        Check(
                            document.ApplyEdit(
                                Step,
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.SettingChanged,
                                        null,
                                        "$FILLETRAD",
                                        document.Database.Filletrad.ToString("R", CultureInfo.InvariantCulture),
                                        wasRadius.ToString("R", CultureInfo.InvariantCulture)
                                    ),
                                },
                                s => s.Database.Filletrad = wasRadius
                            )
                        );
                    }
                }

                string tail = OutputTail(session, mark);

                if (!AnyChanged(document, space, given, beforeHandles, before))
                {
                    throw new InvalidOperationException("The command changed nothing. The command line said: " + tail); // not translated: what the MCP server and Remote read
                }

                return new[] { tail };
            });
        }

        private static IReadOnlyList<string> Chamfer(CadDocument document, CadMakeArgs args)
        {
            string first = Required(args, "first");
            string second = Required(args, "second");
            double d1 = args.Number("distance1") ?? throw new ArgumentException("The edit needs distance1.");
            double d2 = args.Number("distance2") ?? d1;

            if (!(d1 >= 0.0) || !(d2 >= 0.0) || double.IsInfinity(d1) || double.IsInfinity(d2))
            {
                throw new ArgumentException("The distances are 0 or more.");
            }

            GeoPoint3? firstPoint = OptionalPoint2D(args, "first_point");
            GeoPoint3? secondPoint = OptionalPoint2D(args, "second_point");
            RequireInWorkingSpace(document, first);
            RequireInWorkingSpace(document, second);

            CadSpace space = document.WorkingSpace;
            List<string> given = string.Equals(first, second, StringComparison.OrdinalIgnoreCase)
                ? new List<string> { first }
                : new List<string> { first, second };

            return InOneStep(document, Step, () =>
            {
                double wasA = document.Database.Chamfera;
                double wasB = document.Database.Chamferb;
                IReadOnlyList<DxfTypedValue> wasModeHeader = document.Database.GetHeader("$CHAMMODE");
                int? wasMode =
                    wasModeHeader != null && wasModeHeader.Count > 0 && wasModeHeader[0].Value != null
                        ? Convert.ToInt32(wasModeHeader[0].Value, CultureInfo.InvariantCulture)
                        : (int?)null;

                var session = new CadCommandSession(document, null, attachFieldVariable: false);
                var beforeHandles = new HashSet<string>(
                    Handles(document, space.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                Dictionary<string, string> before = Fingerprints(document, space, given);
                int mark = session.History.Count;

                if (
                    firstPoint.HasValue
                    && !PicksHandle(document, firstPoint.Value.X, firstPoint.Value.Y, session.PickAperture, first)
                )
                {
                    throw new InvalidOperationException(
                        "The command changed nothing. The pick point did not hit " + first + "." // not translated: what the MCP server and Remote read
                    );
                }

                if (
                    secondPoint.HasValue
                    && !PicksHandle(document, secondPoint.Value.X, secondPoint.Value.Y, session.PickAperture, second)
                )
                {
                    throw new InvalidOperationException(
                        "The command changed nothing. The pick point did not hit " + second + "." // not translated: what the MCP server and Remote read
                    );
                }

                try
                {
                    session.Feed("CHAMFER");
                    session.Feed("D");
                    session.Feed(d1.ToString("R", CultureInfo.InvariantCulture));
                    session.Feed(d2.ToString("R", CultureInfo.InvariantCulture));
                    FeedCorner(document, session, first, firstPoint);
                    FeedCorner(document, session, second, secondPoint);

                    if (session.IsRunning)
                    {
                        string waiting = session.PromptText;
                        session.Escape();
                        throw new InvalidOperationException(
                            "The command was still asking \"" // not translated: what the MCP server and Remote read
                                + waiting
                                + "\" and was cancelled. "
                                + OutputTail(session, mark)
                        );
                    }
                }
                finally
                {
                    RestoreChamferVariables(document, wasA, wasB, wasMode);
                }

                string tail = OutputTail(session, mark);

                if (!AnyChanged(document, space, given, beforeHandles, before))
                {
                    throw new InvalidOperationException("The command changed nothing. The command line said: " + tail); // not translated: what the MCP server and Remote read
                }

                return new[] { tail };
            });
        }

        private static void RestoreChamferVariables(CadDocument document, double wasA, double wasB, int? wasMode)
        {
            IReadOnlyList<DxfTypedValue> nowModeHeader = document.Database.GetHeader("$CHAMMODE");
            int? nowMode =
                nowModeHeader != null && nowModeHeader.Count > 0 && nowModeHeader[0].Value != null
                    ? Convert.ToInt32(nowModeHeader[0].Value, CultureInfo.InvariantCulture)
                    : (int?)null;

            bool restoreA = Math.Abs(document.Database.Chamfera - wasA) > Tolerance.Default.EqualPoint;
            bool restoreB = Math.Abs(document.Database.Chamferb - wasB) > Tolerance.Default.EqualPoint;
            bool restoreMode = wasMode.HasValue && nowMode != wasMode;

            if (!restoreA && !restoreB && !restoreMode)
            {
                return;
            }

            var records = new List<CadEditRecord>();

            if (restoreA)
            {
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "$CHAMFERA",
                        document.Database.Chamfera.ToString("R", CultureInfo.InvariantCulture),
                        wasA.ToString("R", CultureInfo.InvariantCulture)
                    )
                );
            }

            if (restoreB)
            {
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "$CHAMFERB",
                        document.Database.Chamferb.ToString("R", CultureInfo.InvariantCulture),
                        wasB.ToString("R", CultureInfo.InvariantCulture)
                    )
                );
            }

            if (restoreMode)
            {
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "$CHAMMODE",
                        (nowMode ?? 0).ToString(CultureInfo.InvariantCulture),
                        wasMode.Value.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            Check(document.ApplyEdit(Step, records, s =>
                {
                    if (restoreA)
                    {
                        s.Database.Chamfera = wasA;
                    }

                    if (restoreB)
                    {
                        s.Database.Chamferb = wasB;
                    }

                    if (restoreMode)
                    {
                        s.Database.SetHeader(
                            "$CHAMMODE",
                            new DxfTypedValue(70, wasMode.Value.ToString(CultureInfo.InvariantCulture))
                        );
                    }
                }));
        }
    }
}
