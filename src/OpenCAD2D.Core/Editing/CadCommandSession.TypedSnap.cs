using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A point typed after an object snap override (END, MID, CEN typed, or chosen from the Shift+right-click menu), which AutoCAD
    /// 2021 takes as a click: the objects within the aperture of the point are looked at, and the snap point of any of them
    /// nearest the point is the answer, or "No Endpoint found for specified point." and the prompt is asked again.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        /// <summary>What a point typed after an override came to.</summary>
        private enum TypedSnapResult
        {
            /// <summary>The point is the answer, snapped or as typed.</summary>
            Point,

            /// <summary>The snap found nothing: the words are said and the prompt is asked again.</summary>
            Missing,

            /// <summary>INT or APP found one object and asks " and" for the second.</summary>
            Asking,
        }

        /// <summary>
        /// Gets or sets the object snap taken for the next point alone (the window sets it with its own override): a point typed
        /// at a prompt for a point, at "Select objects:", at a prompt for one object, at a corner of a window and at a point of
        /// a fence or a polygon is snapped to the snap point of the object under it, within <see cref="SnapAperture"/>, as
        /// AutoCAD 2021 snaps it, the point of an object found however far from the typed point it lies: with END, an aperture
        /// of 1.3 and a line from (0, 0) to (100, 0), 30,1 gives (0, 0) and 70,1 gives (100, 0), but 50,3 gives "No Endpoint
        /// found for specified point." and then the words of the prompt it was typed at ("Invalid point.", "*Invalid
        /// selection*" at "Select objects:", "Invalid window specification." at a corner, "Invalid response." at a fence), and
        /// the prompt is asked again. The override is for one point: it is cleared once a point is typed. ENDpoint, MIDpoint,
        /// CENter, QUAdrant, NODe, INSert, NEArest, PERpendicular, TANgent and GCEnter are taken; INTersection and APPint take
        /// the crossing of two objects under the point, or where one lies there ask " and" for the second, answered by a point
        /// on it, and with the objects not crossing say "No Intersection found for specified point."; EXTension and PARallel,
        /// which need the cursor to rest on an object, find nothing at a point typed. Where a snap has no name in AutoCAD's
        /// words (NEArest, TANgent, GCEnter, APPint, EXTension, PARallel) it says "No found for specified point." NONe leaves
        /// the point as typed. Null for none.
        /// </summary>
        public CadSnapModes? SnapOverride
        {
            get => _snapOverride;
            set
            {
                _snapOverride = value;
                CustomSnapOverride = null;
            }
        }

        private CadSnapModes? _snapOverride;

        /// <summary>
        /// Gets or sets the object snap of a plugin taken for the next point typed alone, as the window sets it with its own
        /// override when the snap's keyword is typed or chosen: the objects within <see cref="SnapAperture"/> of the point, and
        /// those inside the block references among them, are given to the snap, and the point it gives nearest the point typed
        /// is the answer, however far; none gives "No Circle top found for specified point." and then the words of the prompt,
        /// as the built-in snaps do. Setting <see cref="SnapOverride"/>, to anything, ends it, and so does the point typed.
        /// Null for none.
        /// </summary>
        internal Plugins.CadCustomSnap CustomSnapOverride { get; set; }

        /// <summary>
        /// Takes a word typed through <see cref="FeedTyped"/> before the prompt does, and says whether it did: the window sets it
        /// to take an object snap word, END or _END, as the override of the next point. Null for none (a session with no window).
        /// </summary>
        internal Func<string, bool> TypedWordTaker { get; set; }

        /// <summary>
        /// Feeds a word as the command line takes it: an object snap word, END or _END, is the override of the next point
        /// (<see cref="TypedWordTaker"/>), any other is <see cref="Feed(string)"/>'s. The command line, a plugin's macro, a
        /// routine's <c>command</c>, a script and Remote type their words through it.
        /// </summary>
        /// <param name="text">The word.</param>
        /// <returns>Whether it was taken.</returns>
        internal bool FeedTyped(string text) => (TypedWordTaker != null && TypedWordTaker(text)) || Feed(text);

        /// <summary>
        /// Gets or sets the aperture of the object snap in drawing units, 10 pixels over the zoom as the canvas sets it with the
        /// cursor: how near an object must lie to a point typed after an override (<see cref="SnapOverride"/>) to be snapped.
        /// </summary>
        public double SnapAperture { get; set; } = 6.0;

        /// <summary>
        /// Snaps a point typed after an object snap override. Where none is set, or it is NONe, the point stays.
        /// </summary>
        /// <param name="point">The point typed; the point snapped.</param>
        /// <param name="echo">The prompt and the point typed, written first where " and" is asked; null where it was written.</param>
        /// <param name="missing">The words said where the snap finds nothing ("No Endpoint found for specified point."); null otherwise.</param>
        /// <returns>Whether the point goes on, nothing was found, or the second object is asked for.</returns>
        private TypedSnapResult SnapTyped(ref GeoPoint2 point, string echo, out string missing) =>
            SnapTyped(ref point, echo, out missing, out _);

        private TypedSnapResult SnapTyped(
            ref GeoPoint2 point,
            string echo,
            out string missing,
            out CadSnapResult snapped
        )
        {
            missing = null;
            snapped = null;

            if (CustomSnapOverride != null)
            {
                Plugins.CadCustomSnap custom = CustomSnapOverride;
                CustomSnapOverride = null;
                return SnapTypedCustom(custom, ref point, out missing);
            }

            CadSnapModes? modes = SnapOverride;

            if (!modes.HasValue)
            {
                return TypedSnapResult.Point;
            }

            SnapOverride = null;

            if (!TryTypedKind(modes.Value, out CadSnapKind kind, out string name))
            {
                return TypedSnapResult.Point;
            }

            missing = NotFound(name);

            // Extension and Parallel run from a point the cursor rested on: a point typed has none.
            if (kind == CadSnapKind.Extension || kind == CadSnapKind.Parallel)
            {
                return TypedSnapResult.Missing;
            }

            GeoPoint2? from = null;

            if (kind == CadSnapKind.Perpendicular || kind == CadSnapKind.Tangent)
            {
                from = Prompt.BasePoint ?? Prompt.SnapFrom;

                if (!from.HasValue)
                {
                    missing = null;
                    return TypedSnapResult.Point;
                }
            }

            IReadOnlyList<string> near = Document
                .GetPickIndex(Document.WorkingSpace)
                .Pick(point.X, point.Y, Math.Max(SnapAperture, 1E-9));
            GeoPoint2? best = null;
            string bestHandle = null;
            double nearest = double.MaxValue;

            if (kind == CadSnapKind.Intersection || kind == CadSnapKind.ApparentIntersection)
            {
                string[] objects = near.Take(8).ToArray();

                for (int i = 0; i < objects.Length; i++)
                {
                    for (int j = i + 1; j < objects.Length; j++)
                    {
                        if (
                            Consider(
                                CadCalcSnap.Between(this, kind, objects[i], objects[j], point),
                                point,
                                ref best,
                                ref nearest
                            )
                        )
                        {
                            bestHandle = objects[i];
                        }
                    }
                }
            }
            else
            {
                foreach (string handle in near)
                {
                    if (Consider(CadCalcSnap.Snap(this, kind, handle, point, from), point, ref best, ref nearest))
                    {
                        bestHandle = handle;
                    }
                }
            }

            // On a layout, the model space its viewports show is snapped to as well, the point taken to the sheet.
            foreach (GeoPoint2 shown in CadViewportSnap.TypedPoints(this, kind, point, from))
            {
                if (Consider(shown, point, ref best, ref nearest))
                {
                    bestHandle = null;
                }
            }

            if (best.HasValue)
            {
                point = best.Value;
                snapped = bestHandle != null ? new CadSnapResult(kind, best.Value, bestHandle) : null;
                missing = null;
                return TypedSnapResult.Point;
            }

            // One object under the point (and no viewport crossing found) asks for the second.
            if ((kind == CadSnapKind.Intersection || kind == CadSnapKind.ApparentIntersection) && near.Count == 1)
            {
                AskSecondObject(kind, near[0], echo);
                missing = null;
                return TypedSnapResult.Asking;
            }

            return TypedSnapResult.Missing;
        }

        /// <summary>
        /// Snaps a point typed after the keyword of a plugin's snap: the objects within the aperture of the point, and those
        /// inside the blocks among them, are given to the snap as for the cursor, the typed point as the cursor, and the point
        /// nearest the typed point is taken, however far. A finder that throws gives the words of nothing found, and a Warn;
        /// it is not switched off, which is the window's, for the cursor's snaps.
        /// </summary>
        private TypedSnapResult SnapTypedCustom(Plugins.CadCustomSnap snap, ref GeoPoint2 point, out string missing)
        {
            missing = NotFound(snap.Name);
            double aperture = Math.Max(SnapAperture, 1E-9);
            var handles = new List<string>(
                Document.GetPickIndex(Document.WorkingSpace).Pick(point.X, point.Y, aperture)
            );
            handles.Sort(StringComparer.Ordinal);
            GeoPoint2? best = null;
            double nearest = double.MaxValue;
            GeoPoint2 typed = point;

            try
            {
                ObjectSnap.AskFinder(
                    snap,
                    Document,
                    ObjectSnap.OffersFor(
                        Document.Database,
                        Document.FindEntity,
                        handles,
                        typed,
                        aperture,
                        new[] { snap }
                    ),
                    typed,
                    aperture,
                    Prompt?.BasePoint ?? Prompt?.SnapFrom,
                    (offer, found) =>
                    {
                        double away = (found - typed).Length;

                        // The first of two as near stays, as the built-in snaps keep it.
                        if (away < nearest)
                        {
                            best = found;
                            nearest = away;
                        }
                    },
                    isTyped: true
                );
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "CadCommandSession: the snap " + snap.Keyword + " threw on a point typed and found none.",
                    exception
                );
                best = null;
            }

            if (!best.HasValue)
            {
                return TypedSnapResult.Missing;
            }

            point = best.Value;
            missing = null;
            return TypedSnapResult.Point;
        }

        /// <summary>Gets whether " and" is asked: INT or APP found one object and waits for a point on the second.</summary>
        internal bool IsAskingSecondObject =>
            _modifiers.Count > 0 && _modifiers[_modifiers.Count - 1].Kind == ModifierKind.Intersect;

        /// <summary>
        /// A point clicked while INTersection or APParent is the override, as AutoCAD 2021 takes a click: over one object alone
        /// it asks " and" for the second, as it does for a point typed (<see cref="SnapOverride"/>), written after the prompt
        /// the click answered; over two or none it asks nothing, the canvas's snap giving the crossing or the point.
        /// </summary>
        /// <param name="point">The point clicked, in the drawing.</param>
        /// <param name="aperture">The aperture of the object snap in drawing units, 10 pixels over the zoom.</param>
        /// <returns>Whether " and" is asked.</returns>
        internal bool ClickFirstObject(GeoPoint2 point, double aperture)
        {
            CadSnapModes? modes = SnapOverride;

            if (
                Prompt == null
                || !(modes == CadSnapModes.Intersection || modes == CadSnapModes.ApparentIntersection)
                || IsAskingSecondObject
            )
            {
                return false;
            }

            SnapAperture = aperture;
            IReadOnlyList<string> near = Document
                .GetPickIndex(Document.WorkingSpace)
                .Pick(point.X, point.Y, Math.Max(aperture, 1E-9));

            if (near.Count != 1)
            {
                return false;
            }

            SnapOverride = null;
            AskSecondObject(
                modes == CadSnapModes.Intersection ? CadSnapKind.Intersection : CadSnapKind.ApparentIntersection,
                near[0],
                Prompt.Text
            );
            return true;
        }

        /// <summary>Keeps a snap point where it lies nearer the point typed than the one kept; the first of two as near stays.</summary>
        private static bool Consider(GeoPoint2? found, GeoPoint2 point, ref GeoPoint2? best, ref double nearest)
        {
            if (found.HasValue && (found.Value - point).Length < nearest)
            {
                best = found;
                nearest = (found.Value - point).Length;
                return true;
            }

            return false;
        }

        /// <summary>The words AutoCAD says where a snap finds nothing under a point typed: "No Endpoint found for specified point."; "No found for specified point." for a snap it gives no name.</summary>
        private static string NotFound(string name) =>
            "No " + (name.Length > 0 ? name + " " : string.Empty) + "found for specified point.";

        /// <summary>
        /// INT or APP typed over one object: " and" asks for a second, whose point (typed or clicked) gives the crossing of the
        /// two; the prompt waiting is answered by that.
        /// </summary>
        private void AskSecondObject(CadSnapKind kind, string first, string echo)
        {
            Echo(echo);
            // The last point is kept in First: a point given at " and" that finds no crossing leaves it as it was, as AutoCAD does.
            _modifiers.Add(
                new PointModifier(ModifierKind.Intersect, null, Prompt)
                {
                    Snap = kind,
                    Object = first,
                    First = LastPoint,
                }
            );
            Prompt = CadPrompt.ForPoint(" and").WithoutColon();
            Changed();
        }

        /// <summary>
        /// The point typed or clicked at " and": the crossing of the object under it with the first, the one nearest the point
        /// where several lie there; none, and "No Intersection found for specified point." (or the words with no name for
        /// APP) is said and the prompt INT was typed at is refused as it refuses a point that is none.
        /// </summary>
        private bool TakeSecondObject(PointModifier asking, GeoPoint2 point)
        {
            PointModifier outermost = _modifiers[0];
            _modifiers.RemoveAt(_modifiers.Count - 1);
            Prompt = asking.Outer;
            GeoPoint2? best = null;
            double nearest = double.MaxValue;

            foreach (
                string handle in Document
                    .GetPickIndex(Document.WorkingSpace)
                    .Pick(point.X, point.Y, Math.Max(SnapAperture, 1E-9))
            )
            {
                if (!string.Equals(handle, asking.Object, StringComparison.Ordinal))
                {
                    Consider(
                        CadCalcSnap.Between(this, asking.Snap, asking.Object, handle, point),
                        point,
                        ref best,
                        ref nearest
                    );
                }
            }

            if (!best.HasValue)
            {
                LastPoint = asking.First.Value;
                Write(NotFound(asking.Snap == CadSnapKind.Intersection ? "Intersection" : string.Empty));

                if (_option != null)
                {
                    return _option == "Window" || _option == "Crossing" || _option == "BOX"
                        ? InvalidWindow(null)
                        : Invalid("Invalid response.");
                }

                if (ReferenceEquals(outermost.Outer, _windowFirst))
                {
                    return Invalid("Invalid window specification.");
                }

                return RefuseAs(outermost.Outer, null);
            }

            CadSnapResult result = new CadSnapResult(asking.Snap, best.Value, asking.Object);

            if (_modifiers.Count > 0)
            {
                LastPoint = best.Value;
                return TakeModifierInput(
                    new CadInput(CadInputKind.Point, best.Value, 0.0, null, null) { Snap = result }
                );
            }

            _snapFed = result;

            try
            {
                return GivePoint(best.Value);
            }
            finally
            {
                _snapFed = null;
            }
        }

        /// <summary>The kind of snap a typed point takes, and the name AutoCAD says it by in "No Endpoint found for specified point.": none for NEArest, TANgent, GCEnter, APPint, EXTension and PARallel.</summary>
        private static bool TryTypedKind(CadSnapModes mode, out CadSnapKind kind, out string name)
        {
            kind = CadSnapKind.None;
            name = string.Empty;

            switch (mode)
            {
                case CadSnapModes.Endpoint:
                    kind = CadSnapKind.Endpoint;
                    name = "Endpoint";
                    break;
                case CadSnapModes.Midpoint:
                    kind = CadSnapKind.Midpoint;
                    name = "Midpoint";
                    break;
                case CadSnapModes.Center:
                    kind = CadSnapKind.Center;
                    name = "Center";
                    break;
                case CadSnapModes.Quadrant:
                    kind = CadSnapKind.Quadrant;
                    name = "Quadrant";
                    break;
                case CadSnapModes.Node:
                    kind = CadSnapKind.Node;
                    name = "Node";
                    break;
                case CadSnapModes.Insertion:
                    kind = CadSnapKind.Insertion;
                    name = "Insert";
                    break;
                case CadSnapModes.Intersection:
                    kind = CadSnapKind.Intersection;
                    name = "Intersection";
                    break;
                case CadSnapModes.Perpendicular:
                    kind = CadSnapKind.Perpendicular;
                    name = "Perpendicular";
                    break;
                case CadSnapModes.Nearest:
                    kind = CadSnapKind.Nearest;
                    break;
                case CadSnapModes.Tangent:
                    kind = CadSnapKind.Tangent;
                    break;
                case CadSnapModes.GeometricCenter:
                    kind = CadSnapKind.GeometricCenter;
                    break;
                case CadSnapModes.ApparentIntersection:
                    kind = CadSnapKind.ApparentIntersection;
                    break;
                case CadSnapModes.Extension:
                    kind = CadSnapKind.Extension;
                    break;
                case CadSnapModes.Parallel:
                    kind = CadSnapKind.Parallel;
                    break;
                default:
                    return false;
            }

            return true;
        }
    }
}
