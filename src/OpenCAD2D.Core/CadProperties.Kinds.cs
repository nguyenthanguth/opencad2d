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
    /// The rows of a point, a spline, an xline, a ray, a 2D solid, a wipeout, a leader and a table, and the rows an attribute
    /// definition has beside a text's, as AutoCAD 2021's palette heads them.
    /// </summary>
    public static partial class CadProperties
    {
        private static readonly string[] LeaderPathChoices = { "Straight", "Spline" };

        private static CadPropertyRow Shown(string label, Func<string> value, bool isReadOnly = false) =>
            new CadPropertyRow(label, Read(value, string.Empty), isReadOnly);

        private static CadPropertyRow Chosen(
            string label,
            Func<string> value,
            IReadOnlyList<string> choices,
            bool isReadOnly = false
        ) => new CadPropertyRow(label, Read(value, string.Empty), isReadOnly, choices);

        /// <summary>Three rows of a point's coordinates: "Position X", "Position Y" and "Position Z".</summary>
        private static IEnumerable<CadPropertyRow> Coordinates(string name, Func<GeoPoint3> point, bool isReadOnly)
        {
            yield return Shown(name + " X", () => Length(point().X), isReadOnly);
            yield return Shown(name + " Y", () => Length(point().Y), isReadOnly);
            yield return Shown(name + " Z", () => Length(point().Z), isReadOnly);
        }

        /// <summary>The groups of the kinds of this file; none for a kind it does not hold.</summary>
        private static IEnumerable<CadPropertyGroup> KindGroups(DxfEntity entity, Formats f)
        {
            switch (entity)
            {
                case DxfDBPoint point:
                    yield return new CadPropertyGroup(
                        "Geometry",
                        Coordinates("Position", () => point.Position, false).ToList()
                    );
                    break;
                case DxfSpline spline:
                    yield return new CadPropertyGroup(
                        "Geometry",
                        new List<CadPropertyRow>
                        {
                            Shown(
                                "Control points",
                                () => spline.NumControlPoints.ToString(CultureInfo.InvariantCulture),
                                true
                            ),
                            Shown("Fit points", () => spline.NumFitPoints.ToString(CultureInfo.InvariantCulture), true),
                            Shown("Degree", () => spline.Degree.ToString(CultureInfo.InvariantCulture), true),
                            Shown("Length", () => Length(spline.GetDistanceAtParameter(spline.EndParam)), true),
                        }
                    );
                    yield return new CadPropertyGroup(
                        "Misc",
                        new List<CadPropertyRow>
                        {
                            Shown("Method", () => spline.HasFitData ? "Fit" : "Control vertices", true),
                            Shown("Closed", () => YesNo(spline.Closed), true),
                        }
                    );
                    break;
                case DxfXline xline:
                    yield return LineGroup(() => xline.BasePoint, () => xline.UnitDir);
                    break;
                case DxfRay ray:
                    yield return LineGroup(() => ray.BasePoint, () => ray.UnitDir);
                    break;
                case DxfSolid solid:
                {
                    int at = Math.Max(0, Math.Min(f.Vertex, 4) - 1);
                    var rows = new List<CadPropertyRow>
                    {
                        Shown("Current vertex", () => (at + 1).ToString(CultureInfo.InvariantCulture)),
                    };
                    rows.AddRange(Coordinates("Vertex", () => solid.GetPointAt((short)at), false));
                    yield return new CadPropertyGroup("Geometry", rows);
                    break;
                }

                case DxfWipeout wipeout:
                    yield return new CadPropertyGroup(
                        "Geometry",
                        new List<CadPropertyRow>
                        {
                            Shown(
                                "Vertices",
                                () => BoundaryVertices(wipeout).ToString(CultureInfo.InvariantCulture),
                                true
                            ),
                        }
                    );
                    yield return new CadPropertyGroup(
                        "Misc",
                        new List<CadPropertyRow>
                        {
                            Shown("Frame", () => YesNo(FramesShown(f.Database)), true),
                            Shown("Show clipped", () => YesNo(wipeout.IsClipped), true),
                        }
                    );
                    break;
                case DxfLeader leader:
                    yield return new CadPropertyGroup(
                        "Misc",
                        new List<CadPropertyRow>
                        {
                            Chosen(
                                "Dim style",
                                () => leader.DimensionStyleName,
                                CadDimStyleEditor.Styles(f.Database).Select(s => s.Name).ToList()
                            ),
                            Chosen("Type", () => leader.IsSplined ? "Spline" : "Straight", LeaderPathChoices),
                        }
                    );
                    yield return new CadPropertyGroup(
                        "Lines & Arrows",
                        new List<CadPropertyRow>
                        {
                            Chosen("Arrow", () => CadArrowheads.NameOf(leader.Dimldrblk), CadArrowheads.Names),
                            Shown("Arrow size", () => Length(leader.Dimasz)),
                        }
                    );
                    break;
                case DxfTable table:
                    yield return new CadPropertyGroup(
                        "Table",
                        new List<CadPropertyRow>
                        {
                            Chosen(
                                "Table style",
                                () => table.TableStyleName ?? string.Empty,
                                CadTableStyleEditor.Styles(f.Database)
                            ),
                            Shown(
                                "Direction",
                                () => table.FlowDirection == DxfFlowDirection.BottomToTop ? "Up" : "Down",
                                true
                            ),
                            Shown("Rows", () => table.NumRows.ToString(CultureInfo.InvariantCulture), true),
                            Shown("Columns", () => table.NumColumns.ToString(CultureInfo.InvariantCulture), true),
                            Shown("Table width", () => Length(table.Width)),
                            Shown("Table height", () => Length(table.Height)),
                        }
                    );
                    break;
            }
        }

        /// <summary>The Geometry group of an xline or a ray: its base point, its second point, one unit along it, and its direction.</summary>
        private static CadPropertyGroup LineGroup(Func<GeoPoint3> basePoint, Func<GeoVector3> direction)
        {
            var rows = new List<CadPropertyRow>();
            rows.AddRange(Coordinates("Basepoint", basePoint, false));
            rows.AddRange(Coordinates("Second point", () => basePoint().Add(direction()), false));
            rows.AddRange(
                Coordinates("Direction vector", () => new GeoPoint3(direction().X, direction().Y, direction().Z), false)
            );
            return new CadPropertyGroup("Geometry", rows);
        }

        /// <summary>How many corners the boundary of a wipeout has, its closing point not counted again.</summary>
        private static int BoundaryVertices(DxfWipeout wipeout)
        {
            IReadOnlyList<GeoPoint2> corners = wipeout.GetClipBoundary();
            int count = corners.Count;

            return count > 1 && corners[0].DistanceTo(corners[count - 1]) <= Tolerance.Default.EqualPoint
                ? count - 1
                : count;
        }

        /// <summary>Whether the drawing shows the frames of its wipeouts (WIPEOUTFRAME not 0): they are shown where the drawing keeps none.</summary>
        internal static bool FramesShown(DxfDatabase database)
        {
            DxfDBDictionary root = database.NamedObjectsDictionary;
            return !(
                root?.Contains("ACAD_WIPEOUT_VARS") == true
                && root.GetAt("ACAD_WIPEOUT_VARS") is DxfWipeoutVariables variables
                && !variables.ShowFrames
            );
        }
    }
}
