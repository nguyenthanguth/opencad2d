using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// WIPEOUT as AutoCAD 2021 asks it: the points of a closed outline, Polyline (a closed polyline picked, which it can
    /// erase) and Frames (ON, OFF, Display but not plot), the variable WIPEOUTFRAME the same.
    /// </summary>
    /// <remarks>
    /// The wipeout is written as AutoCAD's command writes it: the frame the square on the box of the points at their lowest
    /// corner, the points in it from -0.5 to 0.5, the variables of wipeouts (WIPEOUTVARIABLES) made with the first one. The
    /// frames are kept in those variables as shown or not; "Display but not plot" is shown here and written as shown, as
    /// AutoCAD 2021 writes it, and the session remembers it for WIPEOUTFRAME.
    /// </remarks>
    internal static partial class CadCommands
    {
        private const string WipeoutFrameKey = "wipeoutframe";

        private static void AddWipeoutTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("WIPEOUT", Wipeout));
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "WIPEOUTFRAME",
                        true,
                        0,
                        2,
                        s => WipeoutFrameOf(s),
                        (c, v) => SetWipeoutFrame(c, v),
                        "WIPEOUTFRAME",
                        WipeoutFrameRefused
                    )
                    .Recorded(CadEditRecordKind.TableChanged)
                    .AlsoRecording(WipeoutFrameRecord)
                    .Regenerating()
            );
        }

        private static string WipeoutFrameRefused(CadCommandContext c, int _) =>
            c.Database.NamedObjectsDictionary == null
                ? CadTexts.Get("error.wipeout.wipeoutframe-is-kept-in-the-drawings")
                : null;

        /// <summary>The record that puts WIPEOUTFRAME's display-but-not-plot mode back (false) or forward (true) when its step is undone or redone.</summary>
        private static CadEditRecord WipeoutFrameRecord(CadCommandSession session, int value)
        {
            int was = WipeoutFrameOf(session);
            return new CadEditRecord(CadEditRecordKind.SettingChanged, null, "WIPEOUTFRAME", Values(was), Values(value))
            {
                InMemory = true,
                Replay = (document, forward) => session.Remembered[WipeoutFrameKey] = forward ? value : was,
            };
        }

        /// <summary>
        /// WIPEOUTFRAME as the drawing keeps it: reads <c>AcDbVariableDictionary["WIPEOUTFRAME"]</c> first (as AutoCAD
        /// 2021 writes it), falling back to <c>ACAD_WIPEOUT_VARS</c> group 70 when the dictionary variable is absent, or 1
        /// when neither is present.
        /// </summary>
        internal static int WipeoutFrameOf(DxfDatabase database)
        {
            if (database == null)
            {
                return 1;
            }

            return TryReadDictionaryWipeoutFrame(database, out int dictValue)
                ? dictValue
                : WipeoutVarsFrameOf(database);
        }

        /// <summary>WIPEOUTFRAME as the drawing keeps it, with the session fallback for drawings that cannot store DICTIONARYVAR.</summary>
        internal static int WipeoutFrameOf(CadCommandSession session)
        {
            DxfDatabase database = session.Document.Database;

            if (TryReadDictionaryWipeoutFrame(database, out int dictValue))
            {
                return dictValue;
            }

            int fallback = WipeoutVarsFrameOf(database);

            if (fallback == 0 || fallback == 2)
            {
                return fallback;
            }

            return session.Remembered.TryGetValue(WipeoutFrameKey, out double kept) && kept == 2.0 ? 2 : 1;
        }

        private static bool TryReadDictionaryWipeoutFrame(DxfDatabase database, out int value)
        {
            if (
                int.TryParse(
                    database.Variable("WIPEOUTFRAME"),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int parsed
                )
                && parsed >= 0
                && parsed <= 2
            )
            {
                value = parsed;
                return true;
            }

            value = 1;
            return false;
        }

        private static int WipeoutVarsFrameOf(DxfDatabase database)
        {
            DxfDBDictionary root = database.NamedObjectsDictionary;

            if (
                root?.Contains("ACAD_WIPEOUT_VARS") == true
                && root.GetAt("ACAD_WIPEOUT_VARS") is DxfWipeoutVariables variables
            )
            {
                foreach (DxfTypedValue group in variables.Item.File.ObjectGroupsOf(variables.Item))
                {
                    if (
                        group.TypeCode == 70
                        && int.TryParse(
                            group.Value?.Trim(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int mode
                        )
                        && mode >= 0
                        && mode <= 2
                    )
                    {
                        return mode;
                    }
                }

                return variables.ShowFrames ? 1 : 0;
            }

            return 1;
        }

        private static void SetWipeoutFrame(CadCommandContext c, int value)
        {
            DxfWipeoutVariables.GetWipeoutVariables(c.Database).ShowFrames = value != 0;

            if (CanWriteDictionaryVariable(c.Database))
            {
                c.Database.SetVariable("WIPEOUTFRAME", value.ToString(CultureInfo.InvariantCulture));
            }

            c.Remember(WipeoutFrameKey, value);
        }

        private static IEnumerable<CadPrompt> Wipeout(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.common.specify-first-point"),
                null,
                new[] { "Frames", "Polyline" },
                "Polyline"
            );

            if (c.Input.Is("Frames"))
            {
                foreach (CadPrompt prompt in WipeoutFrames(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.IsNone || c.Input.Is("Polyline"))
            {
                foreach (CadPrompt prompt in WipeoutOfPolyline(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            var points = new List<GeoPoint2> { c.Input.Point };
            double elevation = PointElevation(c);

            while (true)
            {
                string[] options =
                    points.Count == 1 ? null
                    : points.Count == 2 ? new[] { "Undo" }
                    : new[] { "Close", "Undo" };
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-next-point"),
                    points[points.Count - 1],
                    options
                );

                if (c.Input.IsPoint)
                {
                    points.Add(c.Input.Point);
                }
                else if (c.Input.Is("Undo"))
                {
                    points.RemoveAt(points.Count - 1);
                    c.Session.SetLastPoint(P3(points[points.Count - 1], elevation));
                }
                else
                {
                    // Close, or Enter on the third point and after, makes the wipeout; Enter before that makes none.
                    if (c.Input.Is("Close") || (c.Input.IsNone && points.Count >= 3))
                    {
                        MakeWipeout(c, points, elevation, null);
                    }

                    yield break;
                }
            }
        }

        /// <summary>Frames: "Enter mode [ON/OFF/Display but not plot] &lt;ON&gt;:", the answer set as WIPEOUTFRAME 1, 0 or 2.</summary>
        private static IEnumerable<CadPrompt> WipeoutFrames(CadCommandContext c)
        {
            int old = WipeoutFrameOf(c.Session);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.wipeout.enter-mode"),
                new[] { "ON", "OFF", "Display but not plot" },
                old == 0 ? "OFF"
                    : old == 2 ? "Display but not plot"
                    : "ON"
            );

            int value =
                c.Input.Is("OFF") ? 0
                : c.Input.Is("Display but not plot") ? 2
                : c.Input.Is("ON") ? 1
                : c.Input.IsNone ? old
                : -1;

            if (value < 0 || value == old)
            {
                yield break;
            }

            string refused = WipeoutFrameRefused(c, value);

            if (refused != null)
            {
                c.Write(refused);
                yield break;
            }

            CadEditResult applied = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "WIPEOUTFRAME", Values(old), Values(value)),
                    WipeoutFrameRecord(c.Session, value),
                },
                s => SetWipeoutFrame(c, value)
            );

            if (applied.Succeeded)
            {
                c.Write(CadTexts.Get("cmd.common.regenerating"));
            }
        }

        /// <summary>
        /// Polyline: "Select a closed polyline:" asked again where the pick is no polyline, a 3D polyline, a polyface mesh or a
        /// polygon mesh refused ("Invalid polyline type selected.") and a polyline not closed or of arcs refused ("The polyline
        /// must be closed and made up of only line segments."), each ending the command, then
        /// "Erase polyline? [Yes/No] &lt;No&gt;:". A lightweight or a heavy 2D polyline is taken, as AutoCAD takes both. The
        /// wipeout has the polyline's corners, in their order, in its plane: a polyline at an elevation of 10 gives a wipeout
        /// at Z 10.
        /// </summary>
        private static IEnumerable<CadPrompt> WipeoutOfPolyline(CadCommandContext c)
        {
            DxfEntity polyline;

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.wipeout.select-a-closed-polyline"));

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                polyline = c.Document.FindEntity(c.Input.Handles[0]);

                if (polyline is DxfPolyline3d || polyline is DxfPolyFaceMesh || polyline is DxfPolygonMesh)
                {
                    c.Write(CadTexts.Get("cmd.wipeout.invalid-polyline-type-selected"));
                    yield break;
                }

                if (polyline is DxfPolyline || polyline is DxfPolyline2d)
                {
                    break;
                }
            }

            var points = new List<GeoPoint2>();
            double elevation = 0.0;
            bool lines;

            if (polyline is DxfPolyline light)
            {
                lines = light.Closed && light.NumberOfVertices >= 3;

                for (int i = 0; lines && i < light.NumberOfVertices; i++)
                {
                    lines = light.GetBulgeAt(i) == 0.0;
                    GeoPoint3 corner = light.GetPoint3dAt(i);
                    points.Add(new GeoPoint2(corner.X, corner.Y));
                    elevation = corner.Z;
                }
            }
            else
            {
                // A heavy polyline of straight segments: a curve or spline fit is a polyline of arcs or curves.
                var heavy = (DxfPolyline2d)polyline;
                List<DxfVertex2d> vertices = heavy.ToList();
                lines = heavy.Closed && heavy.PolyType == DxfPoly2dType.SimplePoly && vertices.Count >= 3;

                for (int i = 0; lines && i < vertices.Count; i++)
                {
                    lines = vertices[i].Bulge == 0.0;
                    GeoPoint3 corner = heavy.VertexPosition(vertices[i]);
                    points.Add(new GeoPoint2(corner.X, corner.Y));
                    elevation = corner.Z;
                }
            }

            if (!lines)
            {
                c.Write(CadTexts.Get("cmd.wipeout.the-polyline-must-be-closed-and"));
                yield break;
            }

            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.wipeout.erase-polyline"), new[] { "Yes", "No" }, "No");
            bool erase = c.Input.Is("Yes");

            // AutoCAD makes the wipeout and leaves a polyline on a locked layer or outside REFEDIT where it is.
            Func<string, bool> held = c.Document.RefEditLockTest();

            if (
                erase
                && (CadLayerEditor.IsLocked(c.Database, polyline.Layer) || (held != null && held(polyline.Handle)))
            )
            {
                c.Write(CadTexts.Get("cmd.wipeout.unable-to-erase-polyline"));
                erase = false;
            }

            MakeWipeout(c, points, elevation, erase ? polyline.Handle : null);
        }

        /// <summary>A wipeout of corners in the world, closed on the first, at an elevation; null where they enclose no area.</summary>
        private static DxfWipeout WipeoutOf(IReadOnlyList<GeoPoint2> corners, double elevation)
        {
            double minX = double.MaxValue;
            double minY = double.MaxValue;

            foreach (GeoPoint2 point in corners)
            {
                minX = Math.Min(minX, point.X);
                minY = Math.Min(minY, point.Y);
            }

            var framed = new List<GeoPoint2>(corners.Count + 1);

            foreach (GeoPoint2 point in corners)
            {
                framed.Add(new GeoPoint2(point.X - minX, point.Y - minY));
            }

            framed.Add(framed[0]);
            var wipeout = new DxfWipeout();

            try
            {
                wipeout.SetFrom(framed, new GeoVector3(0.0, 0.0, 1.0));
            }
            catch (ArgumentException)
            {
                return null;
            }

            wipeout.TransformBy(GeoTransform3.Translation(new GeoVector3(minX, minY, elevation)));
            return wipeout;
        }

        /// <summary>
        /// Makes the wipeout of corners in the world, closed on the first, in the current layer; with the polyline of a handle
        /// erased in the same step. The frame is the square on the box of the corners at their lowest corner, as AutoCAD's
        /// WIPEOUT writes it, where <see cref="DxfWipeout.SetFrom"/> lays it on the box and the origin both: the corners are
        /// framed from the origin, and the wipeout moved to where they stand, up to the elevation of their plane.
        /// </summary>
        private static void MakeWipeout(
            CadCommandContext c,
            IReadOnlyList<GeoPoint2> corners,
            double elevation,
            string erased
        )
        {
            DxfWipeout wipeout = WipeoutOf(corners, elevation);

            if (wipeout == null)
            {
                // AutoCAD 2021 ends silently without creating a wipeout when points are collinear or enclose no area.
                return;
            }

            Current(c, wipeout);

            CadEditResult result = c.Apply(
                erased == null ? null : new[] { new CadEditRecord(CadEditRecordKind.Erased, erased) },
                s =>
                {
                    s.Append(c.Space, wipeout);

                    if (erased != null)
                    {
                        s.Document.FindEntity(erased).Erase();
                    }
                }
            );

            if (!result.Succeeded && erased != null)
            {
                if (string.IsNullOrEmpty(result.Message))
                {
                    c.Write(CadTexts.Get("cmd.wipeout.unable-to-erase-polyline"));
                }

                c.Apply(null, s => s.Append(c.Space, wipeout));
            }
        }
    }
}
