using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>trans</c>, <c>osnap</c>, <c>alert</c>, <c>grtext</c> and <c>redraw</c>: what a routine asks of the session. A point is
    /// carried between the coordinate systems AutoLISP names (0 world, 1 the current UCS, 2 the display, 3 the paper's display,
    /// the extrusion of an entity or an extrusion vector), the nearest object snap of a point is found as a snap typed at a prompt
    /// is, and a message is handed to the window.
    /// </summary>
    internal static partial class LispDrawing
    {
        static partial void RegisterSession(LispInterpreter lisp, CadCommandSession session)
        {
            // A session with no window has no APERTURE: routines that read or change it around (osnap) need one, 10 px by
            // default (AutoCAD's default, 2 to 50). A window adds its own, which replaces this.
            if (session.Registry.FindVariable("APERTURE") == null)
            {
                int aperture = 10;
                session.Registry.AddVariable(
                    CadSystemVariable
                        .Integer("APERTURE", 1, 50, () => aperture, v => aperture = v)
                        .KeptIn(CadVariableStorage.App)
                );
            }

            lisp.Define("TRANS", 3, 4, a => Trans(lisp, session, a));
            lisp.Define("OSNAP", 2, 2, a => Osnap(lisp, session, a));
            lisp.Define("ALERT", 1, 1, a => Alert(lisp, session, LispInterpreter.Str(a[0])));
            lisp.Define("GRTEXT", 0, 3, a => GrText(a));
            lisp.Define("REDRAW", 0, 2, a => Redraw(lisp, session, a));
            lisp.Define("TEXTSCR", 0, 0, a => Screen(lisp, session, "TEXTSCR"));
            lisp.Define("TEXTPAGE", 0, 0, a => Screen(lisp, session, "TEXTSCR"));
            lisp.Define("GRAPHSCR", 0, 0, a => Screen(lisp, session, "GRAPHSCR"));
        }

        #region trans

        /// <summary>A coordinate system as the three axes it has in the world and where its origin is.</summary>
        private sealed class Frame
        {
            internal Frame(double[] origin, double[] x, double[] y, double[] z)
            {
                Origin = origin;
                X = x;
                Y = y;
                Z = z;
            }

            private double[] Origin { get; }

            private double[] X { get; }

            private double[] Y { get; }

            private double[] Z { get; }

            /// <summary>A point of the system in the world; for a displacement the origin is left out.</summary>
            internal double[] ToWorld(double[] point, bool displacement)
            {
                var world = new double[3];

                for (int i = 0; i < 3; i++)
                {
                    world[i] = X[i] * point[0] + Y[i] * point[1] + Z[i] * point[2] + (displacement ? 0.0 : Origin[i]);
                }

                return world;
            }

            /// <summary>A point of the world in the system.</summary>
            internal double[] FromWorld(double[] point, bool displacement)
            {
                double[] moved = displacement
                    ? point
                    : new[] { point[0] - Origin[0], point[1] - Origin[1], point[2] - Origin[2] };
                return new[] { Dot(moved, X), Dot(moved, Y), Dot(moved, Z) };
            }

            private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }

        private static readonly Frame World = new Frame(
            new[] { 0.0, 0.0, 0.0 },
            new[] { 1.0, 0.0, 0.0 },
            new[] { 0.0, 1.0, 0.0 },
            new[] { 0.0, 0.0, 1.0 }
        );

        private static object Trans(LispInterpreter lisp, CadCommandSession session, object[] a)
        {
            GeoPoint3 point = PointOf(a[0]) ?? throw LispInterpreter.TypeError("2D/3D point", a[0], colon: true);

            if (
                LispInterpreter.IsInvalidPointCoordinate(point.X)
                || LispInterpreter.IsInvalidPointCoordinate(point.Y)
                || LispInterpreter.IsInvalidPointCoordinate(point.Z)
            )
            {
                throw new LispException("invalid point: " + LispInterpreter.Print(a[0], true));
            }

            bool displacement = a.Length > 3 && a[3] != null;
            object from = a[1];
            object to = a[2];

            // AutoCAD 2021 gives the point back as it is when both systems are extrusion vectors within 1e-10 of each
            // other, however tiny they are (rvlisp3-acad p6/p7: t-same, t-tt, t-near, b-z2x).
            if (
                PointOf(from) is GeoPoint3 fromVector
                && PointOf(to) is GeoPoint3 toVector
                && Math.Abs(fromVector.X - toVector.X) <= 1e-10
                && Math.Abs(fromVector.Y - toVector.Y) <= 1e-10
                && Math.Abs(fromVector.Z - toVector.Z) <= 1e-10
                && Math.Sqrt(
                    (fromVector.X - toVector.X) * (fromVector.X - toVector.X)
                        + (fromVector.Y - toVector.Y) * (fromVector.Y - toVector.Y)
                        + (fromVector.Z - toVector.Z) * (fromVector.Z - toVector.Z)
                ) <= 1e-10
            )
            {
                return LispInterpreter.ListOf(new object[] { point.X, point.Y, point.Z });
            }

            DrawingState state = StateOf(lisp);

            return lisp.OnOwner(() =>
            {
                Frame source = FrameOf(session, from, state, isTarget: false);
                Frame target = FrameOf(session, to, state, isTarget: true);

                if (source == null || target == null)
                {
                    return null;
                }

                double[] world = source.ToWorld(new[] { point.X, point.Y, point.Z }, displacement);
                double[] result = target.FromWorld(world, displacement);
                return LispInterpreter.ListOf(new object[] { result[0], result[1], result[2] });
            });
        }

        /// <summary>The system a <c>trans</c> argument names: 0 world, 1 UCS, 2 and 3 the display (the world, as every view of the presenter is a plan), an entity (its extrusion) or an extrusion vector.</summary>
        private static Frame FrameOf(
            CadCommandSession session,
            object system,
            DrawingState state = null,
            bool isTarget = false
        )
        {
            switch (system)
            {
                case int code when code == 0 || code == 2 || code == 3:
                    return World;
                case int code when code == 1:
                    CadUcs ucs = session.Ucs;
                    return new Frame(
                        new[] { ucs.Origin.X, ucs.Origin.Y, ucs.Origin.Z },
                        new[] { ucs.XAxis.X, ucs.XAxis.Y, ucs.XAxis.Z },
                        new[] { ucs.YAxis.X, ucs.YAxis.Y, ucs.YAxis.Z },
                        new[] { ucs.ZAxis.X, ucs.ZAxis.Y, ucs.ZAxis.Z }
                    );
                case int _:
                    return isTarget ? World : null;
                case LispEntityName name:
                    string handle = state == null ? name.Handle : state.Resolve(name.Handle, session.Document);
                    DxfItem item = FindItem(session.Document, handle);

                    if (item == null)
                    {
                        return null;
                    }

                    double[] normal = { 0.0, 0.0, 1.0 };

                    foreach (KeyValuePair<int, object> pair in LispEntityData.Read(item.Groups, item.Type))
                    {
                        if (pair.Key == 210 && pair.Value is double[] extrusion && extrusion.Length == 3)
                        {
                            normal = extrusion;
                            break;
                        }
                    }

                    return Extrusion(normal);
                default:
                    GeoPoint3? vector = PointOf(system);

                    if (!vector.HasValue)
                    {
                        throw LispInterpreter.TypeError("coordinate system specification", system, colon: true);
                    }

                    return Extrusion(new[] { vector.Value.X, vector.Value.Y, vector.Value.Z });
            }
        }

        /// <summary>The system of an extrusion direction, by AutoCAD's arbitrary axis algorithm: the x axis is the world y crossed with it, or the world z where it is within 1/64 of the world z.</summary>
        private static Frame Extrusion(double[] normal)
        {
            // AutoCAD 2021 (rva34lispr2-acad p4/p5): +Z (x = y = 0, z > 0) is the world system at any length.
            if (normal[0] == 0.0 && normal[1] == 0.0 && normal[2] > 0.0)
            {
                return World;
            }

            double[] n = Unit(normal);
            double nx = n[0];
            double ny = n[1];
            double nz = n[2];
            double[] x =
                Math.Abs(nx) < 1.0 / 64.0 && Math.Abs(ny) < 1.0 / 64.0
                    ? new[] { nz, 0.0, -nx } // the world y crossed with the normal
                    : new[] { -ny, nx, 0.0 }; // the world z crossed with the normal
            x = Unit(x);
            double[] y = Unit(new[] { ny * x[2] - nz * x[1], nz * x[0] - nx * x[2], nx * x[1] - ny * x[0] });
            return new Frame(new[] { 0.0, 0.0, 0.0 }, x, y, n);
        }

        private static double[] Unit(double[] v)
        {
            double length = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);

            if (double.IsInfinity(length))
            {
                return new[] { 0.0, 0.0, 0.0 };
            }

            // AutoCAD 2021 (rva34lispr2-acad p4/p5): vectors with length <= 1e-10 stay unnormalised; >= 1e-9 are normalised.
            return length <= 1E-10 ? v : new[] { v[0] / length, v[1] / length, v[2] / length };
        }

        #endregion

        #region osnap

        private static object Osnap(LispInterpreter lisp, CadCommandSession session, object[] a)
        {
            GeoPoint3 point = PointOf(a[0]) ?? throw LispInterpreter.TypeError("2D/3D point", a[0], colon: true);
            string modes = LispInterpreter.Str(a[1]);

            return lisp.OnOwner(() => NearestSnap(session, point, modes));
        }

        /// <summary>
        /// The nearest snap of the modes to a point within a square box of <c>APERTURE</c> pixels at the current view's scale
        /// (<see cref="CadCalcSnap.Aperture"/>), as a list of three reals in the UCS; nil where no object enters the box or no
        /// mode is known. The modes are the three letters AutoCAD takes (<c>end</c>, <c>mid</c>, <c>cen</c>, <c>nod</c>,
        /// <c>qua</c>, <c>int</c>, <c>ins</c>, <c>per</c>, <c>tan</c>, <c>nea</c>, <c>app</c>), each with or without a leading
        /// <c>_</c>, separated by commas; <c>non</c> gives the point as it is.
        /// </summary>
        private static object NearestSnap(CadCommandSession session, GeoPoint3 point, string modes)
        {
            CadSnapModes mask = CadSnapModes.None;

            foreach (string mode in modes.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = mode.Trim().TrimStart('_').ToLowerInvariant();

                if (MatchesOsnapPrefix(name, "none"))
                {
                    return LispInterpreter.ListOf(new object[] { point.X, point.Y, point.Z });
                }

                CadSnapKind? kind = KindOfName(name);

                if (kind.HasValue)
                {
                    mask |= CadCalcSnap.ModeOf(kind.Value);
                }
            }

            if (mask == CadSnapModes.None)
            {
                return null;
            }

            GeoPoint2 at = session.Ucs.ToWorld(new GeoPoint2(point.X, point.Y));
            GeoPoint3? best = CadCalcSnap.SnapAt3(session, mask, at, session.LastPoint);

            if (!best.HasValue)
            {
                return null;
            }

            GeoPoint2 ucs = session.Ucs.ToUcs(new GeoPoint2(best.Value.X, best.Value.Y));
            return LispInterpreter.ListOf(new object[] { ucs.X, ucs.Y, best.Value.Z });
        }

        /// <summary>Whether <paramref name="typed"/> is at least 3 characters and is a prefix of <paramref name="full"/> (AutoCAD <c>osnap</c> mode matching).</summary>
        private static bool MatchesOsnapPrefix(string typed, string full) =>
            typed.Length >= 3 && typed.Length <= full.Length && full.StartsWith(typed, StringComparison.Ordinal);

        private static CadSnapKind? KindOfName(string name)
        {
            if (MatchesOsnapPrefix(name, "endpoint"))
            {
                return CadSnapKind.Endpoint;
            }

            if (MatchesOsnapPrefix(name, "midpoint"))
            {
                return CadSnapKind.Midpoint;
            }

            if (MatchesOsnapPrefix(name, "center"))
            {
                return CadSnapKind.Center;
            }

            if (MatchesOsnapPrefix(name, "gcenter"))
            {
                return CadSnapKind.GeometricCenter;
            }

            if (MatchesOsnapPrefix(name, "node"))
            {
                return CadSnapKind.Node;
            }

            if (MatchesOsnapPrefix(name, "quadrant"))
            {
                return CadSnapKind.Quadrant;
            }

            if (MatchesOsnapPrefix(name, "intersection"))
            {
                return CadSnapKind.Intersection;
            }

            if (MatchesOsnapPrefix(name, "insertion"))
            {
                return CadSnapKind.Insertion;
            }

            if (MatchesOsnapPrefix(name, "perpendicular"))
            {
                return CadSnapKind.Perpendicular;
            }

            if (MatchesOsnapPrefix(name, "tangent"))
            {
                return CadSnapKind.Tangent;
            }

            if (MatchesOsnapPrefix(name, "nearest"))
            {
                return CadSnapKind.Nearest;
            }

            if (MatchesOsnapPrefix(name, "apparent") || MatchesOsnapPrefix(name, "appint"))
            {
                return CadSnapKind.ApparentIntersection;
            }

            return null;
        }

        #endregion

        #region alert, grtext, redraw

        /// <summary>
        /// Shows a message: the session asks the window for an <c>ALERT</c>, the text as its payload; where nobody answers (a
        /// session with no window) the lines of the text are written as the command line. Gives nil.
        /// </summary>
        private static object Alert(LispInterpreter lisp, CadCommandSession session, string text)
        {
            lisp.OnOwner(() =>
            {
                session.ShowAlert(LispPrinter.Display(text));
                return null;
            });
            return null;
        }

        /// <summary>
        /// <c>(textscr)</c>, <c>(textpage)</c> and <c>(graphscr)</c>: ask the window to show the text window with the command
        /// history (as F2 does) or to put it away; where nobody shows one, nothing happens. They give nil, as in AutoCAD 2021's
        /// console (probe g7). The presenter's text window keeps its history, so <c>textpage</c>, which AutoCAD clears the text
        /// screen with, shows it as <c>textscr</c> does.
        /// </summary>
        private static object Screen(LispInterpreter lisp, CadCommandSession session, string request)
        {
            lisp.OnOwner(() =>
            {
                session.Request(request, session.Document);
                return null;
            });
            return null;
        }

        /// <summary><c>(grtext [box text [highlight]])</c>: the status line is not drawn in L2; gives the text, nil for no arguments.</summary>
        private static object GrText(object[] a)
        {
            if (a.Length == 0)
            {
                return null;
            }

            LispInterpreter.Int(a[0]);
            string text = a.Length > 1 ? LispInterpreter.Str(a[1]) : null;

            if (a.Length > 2)
            {
                LispInterpreter.Int(a[2]);
            }

            return text;
        }

        /// <summary>
        /// <c>(redraw [ename [mode]])</c>: the drawing is shown as it is, and with no argument the vectors <c>grdraw</c> and <c>grvecs</c>
        /// put on the screen are taken off; an entity name that is no entity is an error, as in AutoCAD 2021 (q6). Gives nil.
        /// </summary>
        private static object Redraw(LispInterpreter lisp, CadCommandSession session, object[] a)
        {
            if (a.Length > 0)
            {
                NameOf(a[0]);
            }

            if (a.Length > 1)
            {
                LispInterpreter.Int(a[1]);
            }

            if (a.Length == 0)
            {
                lisp.OnOwner(() =>
                {
                    session.ClearTemporaryGraphics();
                    return null;
                });
            }

            return null;
        }

        #endregion
    }
}
