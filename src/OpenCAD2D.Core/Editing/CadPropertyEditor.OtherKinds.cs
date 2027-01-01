using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of <see cref="CadProperties"/> that write an MTEXT's box, a multiline, a spline, a TOLERANCE, a table, a
    /// wipeout, a 2D solid's elevation and a hatch's association, as AutoCAD 2021 writes them (probed in its console,
    /// package rw1).
    /// </summary>
    public static partial class CadPropertyEditor
    {
        /// <summary>Works out how a row of the kinds of this file is written: false where this file has no such row.</summary>
        private static bool OtherKinds(
            CadDocument document,
            string label,
            string text,
            DxfEntity entity,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            switch (entity)
            {
                case DxfMText mtext:
                    return MTextBox(document, label, text, mtext, number, v, out write, out error);
                case DxfUnknownEntity mline when mline.DxfName == "MLINE":
                    return Mline(label, text, mline, number, v, out write, out error);
                case DxfHelix helix:
                    return Helix(label, text, helix, number, v, out write, out error);
                case DxfSpline spline:
                    return Spline(label, text, spline, number, v, out write, out error);
                case DxfTolerance _ when label == "Text override":
                    write = e => ((DxfTolerance)e).Text = text;
                    return true;
                case DxfTolerance _ when label.StartsWith("Position ", StringComparison.Ordinal):
                    write = e => MoveTolerance(document, (DxfTolerance)e, label, v);
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case DxfTable _ when label.StartsWith("Insertion point ", StringComparison.Ordinal):
                    // A table is moved as MOVE moves it, its picture with it.
                    write = e =>
                    {
                        GeoPoint3 at = ((DxfTable)e).Position;
                        e.TransformBy(GeoTransform3.Translation(at.GetVectorTo(Moved(at, label, v))));
                    };
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case DxfUnknownEntity body
                    when body.DxfName == "3DSOLID" && CadSolids.PrimitiveOf(body) is DxfSolidPrimitive made:
                {
                    Action<DxfSolidPrimitive> change = CadSolids.RowChange(made, label, text, number, v, out error);
                    write = change == null ? null : e => CadSolids.ChangePrimitive((DxfUnknownEntity)e, change);
                    return change != null;
                }

                case DxfWipeout _:
                    return Wipeout(label, number, v, out write, out error);
                case DxfSolid _ when label == "Elevation":
                    write = e => RaiseSolid((DxfSolid)e, v);
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case DxfHatch hatch when label == "Associative":
                {
                    bool no = string.Equals(text, CadPropertyRow.NoText, StringComparison.OrdinalIgnoreCase);
                    bool yes = string.Equals(text, CadPropertyRow.YesText, StringComparison.OrdinalIgnoreCase);
                    error =
                        hatch.Annotative == DxfAnnotativeStates.True || (yes && !hatch.Associative)
                            ? CadTexts.Get("error.property-editor.associative-is-read-only-here-a")
                        : yes || no ? null
                        : CadTexts.Get("error.property-editor.associative-is-yes-or-no");

                    // HATCHEDIT Disassociate's own change.
                    write = e =>
                    {
                        if (no)
                        {
                            ((DxfHatch)e).Associative = false;
                        }
                    };
                    return true;
                }
            }

            return false;
        }

        private static bool MTextBox(
            CadDocument document,
            string label,
            string text,
            DxfMText mtext,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            switch (label)
            {
                case "Background mask":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfMText)e).BackgroundFill = on,
                        out write,
                        out error
                    );
                case "Text frame":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfMText)e).ShowBorders = on,
                        out write,
                        out error
                    );
                case "Defined height" when mtext.Annotative != DxfAnnotativeStates.True:
                    write = e => CadMTextFrame.Of((DxfMText)e).WithHeight(v).ApplyTo((DxfMText)e);
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
                case "Paper defined height"
                    when mtext.Annotative == DxfAnnotativeStates.True && mtext.ColumnType == DxfColumnType.NoColumns:
                    write = e => PaperDefinedHeight(document, (DxfMText)e, v);
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Sets the defined height of an annotative MTEXT as the current scale shows it, the record too where that is the
        /// default: 10 at 1:2 writes 20 into the context of 1:2 and leaves the record and the context of 1:1.
        /// </summary>
        private static void PaperDefinedHeight(CadDocument document, DxfMText mtext, double paper)
        {
            DxfItem context = CadProperties.ShownContextOf(
                document.Database,
                mtext,
                out DxfAnnotationScale scale,
                out bool isDefault
            );

            if (context == null)
            {
                mtext.Height = paper;
                return;
            }

            double model = paper / scale.Scale;

            if (isDefault)
            {
                mtext.Height = model;
            }

            CadCommands.WriteContextValues(
                context,
                CadProperties.ContextMarker,
                new Dictionary<int, string> { [41] = model.ToString("R", CultureInfo.InvariantCulture) }
            );
        }

        private static bool Mline(
            string label,
            string text,
            DxfUnknownEntity mline,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;
            Action<DxfMlineBuilder> edit;

            switch (label)
            {
                case "Mline scale":
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    edit = b => b.Scale = v;
                    break;
                case "Mline justification":
                {
                    int index = Array.FindIndex(CadProperties.MlineJustificationChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    error = index < 0 ? CadTexts.Get("error.property-editor.mline-justification-is-top-zero-or") : null;
                    edit = b => b.Justification = (DxfMlineJustification)index;
                    break;
                }

                default:
                    return false;
            }

            DxfMlineBuilder builder = CadProperties.MlineOf(mline);

            if (error == null && builder != null)
            {
                // The builder writes the record anew, as MLEDIT does; one that cannot is refused before anything is written.
                try
                {
                    edit(builder);
                    builder.Build();
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                {
                    builder = null;
                }
            }

            error = error
                ?? (builder == null ? CadTexts.Get("error.property-editor.the-multiline-cannot-be-drawn-anew") : null);
            write = e =>
            {
                var target = (DxfUnknownEntity)e;
                var own = new DxfMlineBuilder(target);
                edit(own);
                own.Rebuild(target);
            };
            return true;
        }

        // The rows of a helix. A value is tried on a copy first, so that one the helix refuses is said before anything is
        // changed.
        private static bool Helix(
            string label,
            string text,
            DxfHelix helix,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;
            Func<DxfHelix, bool> edit;

            switch (label)
            {
                case "Position X":
                case "Position Y":
                case "Position Z":
                    edit = h => CadHelix.TrySet(h, x => x.AxisBasePoint = Moved(x.AxisBasePoint, label, v));
                    break;
                case "Height":
                    edit = h => CadHelix.TrySetHeight(h, v);
                    break;
                case "Turns":
                    edit = h => CadHelix.TrySetTurns(h, v);
                    break;
                case "Turn Height":
                    edit = h => CadHelix.TrySet(h, x => x.TurnHeight = v);
                    break;
                case "Base Radius":
                    edit = h => CadHelix.TrySet(h, x => x.BaseRadius = v);
                    break;
                case "Top Radius":
                    edit = h => CadHelix.TrySet(h, x => x.TopRadius = v);
                    break;
                case "Counterclockwise":
                {
                    bool yes = string.Equals(text, CadPropertyRow.YesText, StringComparison.OrdinalIgnoreCase);
                    bool no = string.Equals(text, CadPropertyRow.NoText, StringComparison.OrdinalIgnoreCase);
                    error = yes || no ? null : CadTexts.Get("error.property-editor.counterclockwise-is-yes-or-no");
                    write = e => ((DxfHelix)e).CounterClockwise = yes;
                    return true;
                }
                case "Constrain":
                {
                    int kind = Array.FindIndex(CadProperties.HelixConstraintChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    error = kind >= 0 ? null : CadTexts.Get("error.property-editor.constrain-is-turn-height-turns-or");
                    write = e => ((DxfHelix)e).Constrain = (DxfHelixConstraint)kind;
                    return true;
                }
                default:
                    return false;
            }

            var trial = (DxfHelix)helix.Clone();
            error =
                !number ? CadTexts.Format("error.property-editor.is-a-number", label)
                : edit(trial) ? null
                : CadTexts.Format("error.property-editor.the-helix-takes-no-of", label.ToLowerInvariant(), text);

            if (number && error != null && (trial.Turns <= 0.0 || (label == "Turns" && v == 0.0)))
            {
                error += CadTexts.Get("cmd.property-editor.autocad-cannot-open-the-dwg-it");
            }

            write = e => edit((DxfHelix)e);
            return true;
        }

        private static bool Spline(
            string label,
            string text,
            DxfSpline spline,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;
            Action<DxfSpline> edit;

            if (label == "Closed")
            {
                bool close = string.Equals(text, CadPropertyRow.YesText, StringComparison.OrdinalIgnoreCase);
                error =
                    close || string.Equals(text, CadPropertyRow.NoText, StringComparison.OrdinalIgnoreCase)
                        ? null
                        : CadTexts.Get("error.property-editor.closed-is-yes-or-no");

                // SPLINEDIT's Close and Open.
                edit = s =>
                {
                    if (s.Closed != close)
                    {
                        CadCommands.CloseOrOpenSpline(s, close, Tolerance.Default);
                    }
                };
            }
            else if (label == "Method")
            {
                int index = Array.FindIndex(CadProperties.SplineMethodChoices, c =>
                    string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                );
                error =
                    index < 0 ? CadTexts.Get("error.property-editor.method-is-fit-or-control-vertices")
                    : index == 0 && !spline.HasFitData
                        ? CadTexts.Get("error.property-editor.a-spline-of-control-points-is")
                    : null;
                edit = s =>
                {
                    if (index == 1 && s.HasFitData)
                    {
                        s.PurgeFitData();
                    }
                };
            }
            else
            {
                Func<DxfFitData, DxfFitData> fit = FitEdit(label, text, number, v, out error);

                if (fit == null)
                {
                    return false;
                }

                error = error
                    ?? (
                        !spline.HasFitData
                            ? CadTexts.Format(
                                "error.property-editor.a-spline-of-control-points-has",
                                label.ToLowerInvariant()
                            )
                        : CadProperties.PassesItsPoints(spline.FitData) ? null
                        : CadTexts.Format("error.property-editor.is-read-only-for-a-spline", label)
                    );
                edit = s =>
                {
                    DxfFitData data = s.FitData;
                    data.KnotParam = CadCommands.WritableKnotParam(data.KnotParam);

                    // The fit data of a closed spline may say periodic where the spline is not, and a periodic fit has no
                    // tangents of its own: the typed one would be dropped.
                    data.Periodic = s.IsPeriodic;
                    s.FitData = fit(data);
                };
            }

            if (error == null)
            {
                // A change the fit cannot be made with (two points of one place, too few to close) is refused.
                try
                {
                    edit((DxfSpline)spline.Clone());
                }
                catch (Exception e)
                    when (e is ArgumentException || e is InvalidOperationException || e is NotSupportedException)
                {
                    error = CadTexts.Format("error.property-editor.cannot-be-set-the-spline-cannot", label);
                }
            }

            write = e => edit((DxfSpline)e);
            return true;
        }

        /// <summary>What a row of the fit data of a spline changes in them; null for a label that is no such row.</summary>
        private static Func<DxfFitData, DxfFitData> FitEdit(
            string label,
            string text,
            bool number,
            double v,
            out string error
        )
        {
            error = null;

            if (label == "Knot parameterization")
            {
                int index = Array.FindIndex(CadCommands.SplineKnotNames, c =>
                    string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                );
                error =
                    index < 0 ? CadTexts.Get("error.property-editor.knot-parameterization-is-chord-square-root") : null;
                return d =>
                {
                    // Knots by the square root or one step each are kept with no tangents, and those read back are the curve's
                    // own: not given to the next fit, so that Chord again is the spline as it was, as AutoCAD 2021 leaves it.
                    if (d.KnotParam != DxfKnotParameterizationEnum.Chord)
                    {
                        d.TangentsExist = false;
                    }

                    d.KnotParam =
                        index == 1 ? DxfKnotParameterizationEnum.SqrtChord
                        : index == 2 ? DxfKnotParameterizationEnum.Uniform
                        : DxfKnotParameterizationEnum.Chord;
                    return d;
                };
            }

            bool start = label.StartsWith("Start ", StringComparison.Ordinal);

            if (
                !(start || label.StartsWith("End ", StringComparison.Ordinal))
                || !label.EndsWith(" tangent vector", StringComparison.Ordinal)
            )
            {
                return null;
            }

            char axis = label[start ? 6 : 4];
            error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
            return d =>
            {
                GeoVector3 now = start ? d.StartTangent : d.EndTangent;
                var next = new GeoVector3(axis == 'X' ? v : now.X, axis == 'Y' ? v : now.Y, axis == 'Z' ? v : now.Z);

                if (start)
                {
                    d.StartTangent = next;
                }
                else
                {
                    d.EndTangent = next;
                }

                d.TangentsExist = d.StartTangent.Length > 0.0 || d.EndTangent.Length > 0.0;
                return d;
            };
        }

        /// <summary>
        /// Moves a TOLERANCE by a Position row, from where the current scale shows it: its record and, for an annotative one, the
        /// context of the current scale, the others left.
        /// </summary>
        private static void MoveTolerance(CadDocument document, DxfTolerance frame, string label, double value)
        {
            GeoPoint3 moved = Moved(CadProperties.ToleranceAt(document.Database, frame), label, value);
            DxfItem context = CadProperties.ShownContextOf(document.Database, frame, out _, out _);
            frame.Location = moved;

            if (context != null)
            {
                CadCommands.WriteContextValues(
                    context,
                    CadProperties.ContextMarker,
                    new Dictionary<int, string>
                    {
                        [10] = moved.X.ToString("R", CultureInfo.InvariantCulture),
                        [20] = moved.Y.ToString("R", CultureInfo.InvariantCulture),
                        [30] = moved.Z.ToString("R", CultureInfo.InvariantCulture),
                    }
                );
            }
        }

        /// <summary>The rows of a wipeout: its place, and its width and height, each scaling its own side alone, as AutoCAD 2021 does.</summary>
        private static bool Wipeout(string label, bool number, double v, out Action<DxfEntity> write, out string error)
        {
            write = null;
            error = null;

            switch (label)
            {
                case "Position X":
                case "Position Y":
                case "Position Z":
                    write = e =>
                    {
                        var wipeout = (DxfWipeout)e;
                        GeoPoint3 origin = CadProperties.ImageOrigin(wipeout);
                        GeoPoint3 moved = Moved(origin, label, v);
                        Shift(wipeout, moved.X - origin.X, moved.Y - origin.Y, moved.Z - origin.Z);
                    };
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case "Width":
                case "Height":
                {
                    bool height = label == "Height";
                    write = e =>
                    {
                        var wipeout = (DxfWipeout)e;
                        wipeout.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 side);
                        double factor = v / (height ? wipeout.Height : wipeout.Width);
                        wipeout.SetOrientation(
                            origin,
                            height ? u : u.Multiply(factor),
                            height ? side.Multiply(factor) : side
                        );
                    };
                    error =
                        number && v > 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-above-nought", label);
                    return true;
                }
            }

            return false;
        }

        private static void RaiseSolid(DxfSolid solid, double elevation)
        {
            GeoVector3 normal = solid.Normal;
            var points = new GeoPoint3[4];

            for (short i = 0; i < 4; i++)
            {
                GeoPoint3 p = solid.GetPointAt(i);
                double up = elevation - (p.X * normal.X + p.Y * normal.Y + p.Z * normal.Z);
                points[i] = new GeoPoint3(p.X + normal.X * up, p.Y + normal.Y * up, p.Z + normal.Z * up);
            }

            for (short i = 0; i < 4; i++)
            {
                solid.SetPointAt(i, points[i]);
            }
        }
    }
}
