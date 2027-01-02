using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of an MTEXT's box, a multiline, the fit data of a spline, a TOLERANCE's place and a 2D solid's elevation, as
    /// AutoCAD 2021 names them (read in its console, package rw1).
    /// </summary>
    public static partial class CadProperties
    {
        internal static readonly string[] MlineJustificationChoices = { Word.Top, Word.Zero, Word.Bottom };

        internal static readonly string[] SplineMethodChoices = { Word.FitMethod, Word.ControlVertices };

        /// <summary>The builder of a multiline, which reads its style, scale and justification; null where its record or style cannot be read.</summary>
        internal static DxfMlineBuilder MlineOf(DxfEntity entity) =>
            entity is DxfUnknownEntity mline && mline.DxfName == "MLINE"
                ? Read(() => new DxfMlineBuilder(mline), null)
                : null;

        /// <summary>The Misc group of a multiline: its style, which AutoCAD 2021 sets on no multiline, justification and scale.</summary>
        private static CadPropertyGroup MlineGroup(DxfMlineBuilder mline) =>
            new CadPropertyGroup(
                Word.Misc2,
                new List<CadPropertyRow>
                {
                    Shown(Word.MlineStyle, () => mline.Style.Name, true),
                    Chosen(
                        Word.MlineJustification,
                        () => MlineJustificationChoices[(int)mline.Justification],
                        MlineJustificationChoices
                    ),
                    Shown(Word.MlineScale, () => Factor(mline.Scale)),
                }
            );

        /// <summary>
        /// The Misc group of a spline: how it is made, whether it is closed, and for one of fit points how its knots are spaced,
        /// how closely it passes its points and the tangents at its ends. A spline of control points is not made one of fit
        /// points here: AutoCAD 2021 keeps such a spline in a form the library does not write. Nor is the fit tolerance set,
        /// which the library writes but does not fit to, and a spline of one keeps its knots and tangents.
        /// </summary>
        private static CadPropertyGroup SplineGroup(DxfSpline spline)
        {
            bool fitted = Read(() => spline.HasFitData, false);
            var rows = new List<CadPropertyRow>
            {
                Chosen(Word.Method, () => SplineMethodChoices[fitted ? 0 : 1], SplineMethodChoices, !fitted),
                Chosen(Word.Closed, () => YesNo(spline.Closed), YesNoChoices),
            };

            if (fitted)
            {
                DxfFitData data = Read(() => spline.FitData, default(DxfFitData));
                bool near = !PassesItsPoints(data);
                rows.Add(
                    Chosen(Word.KnotParameterization, () => KnotText(data.KnotParam), CadCommands.SplineKnotNames, near)
                );
                rows.Add(Shown(Word.FitTolerance, () => Length(data.FitTolerance), true));
                rows.AddRange(Tangent(Word.Start, () => data.StartTangent, near));
                rows.AddRange(Tangent(Word.End, () => data.EndTangent, near));
            }

            return new CadPropertyGroup(Word.Misc2, rows);
        }

        /// <summary>
        /// Whether a fit spline passes through its points, as the library fits one: one of a fit tolerance above 1E-10, which
        /// AutoCAD fits near its points, is not fitted anew here.
        /// </summary>
        internal static bool PassesItsPoints(DxfFitData data) => data.FitTolerance <= 1E-10;

        private static IEnumerable<CadPropertyRow> Tangent(string end, Func<GeoVector3> vector, bool isReadOnly)
        {
            yield return Shown(
                CadTexts.Format("prop.properties.x-tangent-vector", end),
                () => Length(vector().X),
                isReadOnly
            );
            yield return Shown(
                CadTexts.Format("prop.properties.y-tangent-vector", end),
                () => Length(vector().Y),
                isReadOnly
            );
            yield return Shown(
                CadTexts.Format("prop.properties.z-tangent-vector", end),
                () => Length(vector().Z),
                isReadOnly
            );
        }

        private static string KnotText(DxfKnotParameterizationEnum knots)
        {
            switch (knots)
            {
                case DxfKnotParameterizationEnum.Chord:
                    return CadCommands.SplineKnotNames[0];
                case DxfKnotParameterizationEnum.SqrtChord:
                    return CadCommands.SplineKnotNames[1];
                case DxfKnotParameterizationEnum.Uniform:
                    return CadCommands.SplineKnotNames[2];
                default:
                    return Word.Custom;
            }
        }

        /// <summary>
        /// The place of a TOLERANCE as the current annotation scale shows it: that of the scale's context for an annotative one,
        /// else the record's.
        /// </summary>
        internal static GeoPoint3 ToleranceAt(DxfDatabase database, DxfTolerance frame)
        {
            DxfItem context = ShownContextOf(database, frame, out _, out _);

            if (context == null)
            {
                return frame.Location;
            }

            Dictionary<int, string> values = CadCommands.ReadContextValues(
                context,
                ContextMarker,
                new[] { 10, 20, 30 }
            );
            GeoPoint3 own = frame.Location;
            return new GeoPoint3(
                ContextValue(values, 10, own.X),
                ContextValue(values, 20, own.Y),
                ContextValue(values, 30, own.Z)
            );
        }

        /// <summary>The marker of the subclass of a context that holds an object's place at one scale.</summary>
        internal const string ContextMarker = "AcDbAnnotScaleObjectContextData";

        /// <summary>
        /// The context an annotative object is shown by at the current scale, with the scale and whether it is the default,
        /// which the record holds; null for an object that is not annotative or has no context.
        /// </summary>
        internal static DxfItem ShownContextOf(
            DxfDatabase database,
            DxfEntity entity,
            out DxfAnnotationScale scale,
            out bool isDefault
        )
        {
            scale = null;
            isDefault = false;

            if (Read(() => entity.Annotative, DxfAnnotativeStates.NotApplicable) != DxfAnnotativeStates.True)
            {
                return null;
            }

            DxfAnnotationScale shown = ActiveAnnotationScale(database, entity);
            List<CadCommands.AnnotationScaleContextInfo> contexts = Read(
                () => CadCommands.ReadAnnotationScaleContexts(entity),
                null
            );

            if (shown == null || contexts == null)
            {
                return null;
            }

            int at = contexts.FindIndex(c =>
                string.Equals(c.ScaleHandle, shown.Handle, StringComparison.OrdinalIgnoreCase)
            );

            if (at < 0)
            {
                return null;
            }

            scale = shown;
            isDefault = contexts[at].IsDefault;
            return contexts[at].Item;
        }

        private static double ContextValue(Dictionary<int, string> values, int code, double otherwise) =>
            values.TryGetValue(code, out string text)
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number
                : otherwise;

        /// <summary>The defined height of an annotative MTEXT at the current scale, on the model (group 41 of the scale's context).</summary>
        private static double ModelDefinedHeight(DxfDatabase database, DxfMText mtext, out double scale)
        {
            DxfItem context = ShownContextOf(database, mtext, out DxfAnnotationScale shown, out _);
            scale = shown != null && shown.Scale > 0.0 ? shown.Scale : 1.0;
            return context == null
                ? mtext.Height
                : ContextValue(CadCommands.ReadContextValues(context, ContextMarker, new[] { 41 }), 41, mtext.Height);
        }

        /// <summary>
        /// The Defined height row of an MTEXT, or for an annotative one, as AutoCAD 2021 names them, Paper defined height and
        /// Model defined height, which is read only: 10 on paper is 20 on the model at 1:2.
        /// </summary>
        private static IEnumerable<CadPropertyRow> DefinedHeightRows(DxfDatabase database, DxfMText mtext)
        {
            if (Read(() => mtext.Annotative, DxfAnnotativeStates.NotApplicable) != DxfAnnotativeStates.True)
            {
                yield return Shown(Word.DefinedHeight, () => Length(mtext.Height));
                yield break;
            }

            bool columns = Read(() => mtext.ColumnType != DxfColumnType.NoColumns, false);
            double scale = 1.0;
            double model = Read(() => ModelDefinedHeight(database, mtext, out scale), 0.0);
            yield return Shown(Word.PaperDefinedHeight, () => Length(model * scale), columns);
            yield return Shown(Word.ModelDefinedHeight, () => Length(model), true);
        }

        /// <summary>The elevation of a 2D solid: how far its plane stands along its normal.</summary>
        internal static double SolidElevation(DxfSolid solid)
        {
            GeoPoint3 first = solid.GetPointAt(0);
            GeoVector3 normal = solid.Normal;
            return first.X * normal.X + first.Y * normal.Y + first.Z * normal.Z;
        }
    }
}
