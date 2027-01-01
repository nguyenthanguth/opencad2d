using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The items of a dimension grip's hover menu: Continue Dimension and Baseline Dimension on a linear dimension's extension
    /// line origins and arrowheads, Flip Arrow on its arrowheads, and on the grip of the words Move Text Only, Move with
    /// Leader, Move with Dim Line, Above Dim Line, Center Vertically and Reset Text Position, with the header and prompt of
    /// AutoCAD 2021's grip table (read from the string table of <c>acdb24res.dll</c>).
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>Runs one of the dimension items of a grip's menu; all the edits it makes are one undo step.</summary>
        private static IEnumerable<CadPrompt> GripDimension(
            CadCommandContext c,
            string handle,
            int gripIndex,
            CadGripAction action,
            bool cycled = false
        )
        {
            var dimension = (DxfDimension)c.Document.FindEntity(handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(dimension);

            switch (action)
            {
                case CadGripAction.ContinueDimension:
                case CadGripAction.BaselineDimension:
                {
                    bool linear = dimension is DxfRotatedDimension || dimension is DxfAlignedDimension;
                    GeoPoint2 origin = linear
                        ? grips[gripIndex == 1 || gripIndex == 3 ? 1 : 0].Point
                        : grips[gripIndex].Point;

                    foreach (
                        CadPrompt prompt in DimChain(
                            c,
                            action == CadGripAction.BaselineDimension,
                            false,
                            dimension,
                            origin
                        )
                    )
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                case CadGripAction.FlipArrow:
                {
                    if (cycled)
                    {
                        c.Write(CadTexts.Get("cmd.grip-dimension.flip-arrow"));
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.grip-dimension.pick-to-flip-arrowhead"));

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }
                    }

                    // AutoCAD 2021: linear grip 2 flips first (74) and grip 3 second (75); radial, diametric (both near
                    // and far chord: accoreconsole AIDIMFLIPARROW at far chord gives 74=0 75=1) and jogged flip 75;
                    // angular and arc flip 74.
                    bool first =
                        dimension is DxfRotatedDimension || dimension is DxfAlignedDimension ? gripIndex == 2
                        : dimension is DxfDiametricDimension
                        || dimension is DxfRadialDimension
                        || dimension is DxfRadialDimensionLarge
                            ? false
                        : true;
                    ChangeDimensions(
                        c,
                        Changeable(c, new[] { handle }, "Flip arrow", d => true), // not translated: the name of an edit, read by programs
                        "Flip arrow", // not translated: the name of an edit, read by programs
                        first ? "First" : "Second",
                        d =>
                        {
                            if (first)
                            {
                                d.FlipFirstArrow = !d.FlipFirstArrow;
                            }
                            else
                            {
                                d.FlipSecondArrow = !d.FlipSecondArrow;
                            }
                        }
                    );
                    yield break;
                }

                case CadGripAction.MoveTextOnly:
                case CadGripAction.MoveWithLeader:
                case CadGripAction.MoveWithDimLine:
                {
                    int moves =
                        action == CadGripAction.MoveTextOnly ? 2
                        : action == CadGripAction.MoveWithLeader ? 1
                        : 0;
                    c.Write(
                        action == CadGripAction.MoveTextOnly ? CadTexts.Get("cmd.grip-dimension.move-text-only")
                        : action == CadGripAction.MoveWithLeader ? CadTexts.Get("cmd.grip-dimension.move-with-leader")
                        : CadTexts.Get("cmd.grip-dimension.move-with-dim-line")
                    );
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.grip-dimension.specify-destination-point"),
                        grips[gripIndex].Point
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 at = c.Input.Point;

                    // The words go to the point as DIMTEDIT puts them there for the DIMTMOVE the item stands for, kept on the
                    // dimension as an override where the style's is another, so that it is drawn so again.
                    ChangeDimensions(
                        c,
                        Changeable(c, new[] { handle }, "Text position", d => true), // not translated: the name of an edit, read by programs
                        "Text position", // not translated: the name of an edit, read by programs
                        Values(at.X, at.Y),
                        d =>
                        {
                            if (d.Dimtmove != moves)
                            {
                                Overridden(d, DxfDimVariable.Named("Dimtmove"), moves);
                            }

                            MoveWords(d, at);
                        }
                    );
                    yield break;
                }

                case CadGripAction.AboveDimLine:
                case CadGripAction.CenterVertically:
                {
                    bool above = action == CadGripAction.AboveDimLine;

                    if (cycled)
                    {
                        c.Write(
                            above
                                ? CadTexts.Get("cmd.grip-dimension.above-dimension-line")
                                : CadTexts.Get("cmd.grip-dimension.center-vertically")
                        );
                        yield return CadPrompt.ForPoint(
                            above
                                ? CadTexts.Get("cmd.grip-dimension.pick-to-place-text-above-dimension")
                                : CadTexts.Get("cmd.grip-dimension.pick-to-center-text-vertically-with")
                        );

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }
                    }

                    // DIMTAD 1 puts the words above the line, 0 on it; words put by hand along a linear dimension's line are
                    // brought back onto it, where DIMTAD stands them.
                    ChangeDimensions(
                        c,
                        Changeable(c, new[] { handle }, "Text position", d => true), // not translated: the name of an edit, read by programs
                        "Text position", // not translated: the name of an edit, read by programs
                        above ? "Above" : "Center",
                        d =>
                        {
                            int wanted = above ? 1 : 0;

                            if (d.Dimtad != wanted)
                            {
                                Overridden(d, DxfDimVariable.Named("Dimtad"), wanted);
                            }

                            if (!d.UsingDefaultTextPosition && d is DxfRotatedDimension rotated)
                            {
                                rotated.TextPosition = P3(
                                    OnTheLine(P2(rotated.DimLinePoint), rotated.Rotation, P2(rotated.TextPosition))
                                );
                            }
                            else if (!d.UsingDefaultTextPosition && d is DxfAlignedDimension aligned)
                            {
                                aligned.TextPosition = P3(
                                    OnTheLine(P2(aligned.DimLinePoint), LineAngleOf(aligned), P2(aligned.TextPosition))
                                );
                            }
                        }
                    );
                    yield break;
                }

                default:
                {
                    if (cycled)
                    {
                        c.Write(CadTexts.Get("cmd.grip-dimension.reset-text-position"));
                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.grip-dimension.pick-to-reset-text-to-default")
                        );

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }
                    }

                    ChangeDimensions(
                        c,
                        Changeable(c, new[] { handle }, "Text position", d => true), // not translated: the name of an edit, read by programs
                        "Text position", // not translated: the name of an edit, read by programs
                        "Home",
                        d =>
                        {
                            d.UsingDefaultTextPosition = true;

                            // A radius or a diameter is back at its default place with a leader of nought, as DIMTEDIT Home leaves it.
                            if (d is DxfRadialDimension radial)
                            {
                                radial.LeaderLength = 0.0;
                            }
                            else if (d is DxfDiametricDimension diametric)
                            {
                                diametric.LeaderLength = 0.0;
                            }
                        }
                    );
                    yield break;
                }
            }
        }

        /// <summary>Where a point falls on the line through a point at an angle, square to it.</summary>
        private static GeoPoint2 OnTheLine(GeoPoint2 onLine, double angle, GeoPoint2 point)
        {
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            return onLine + along * ((point - onLine).X * along.X + (point - onLine).Y * along.Y);
        }
    }
}
