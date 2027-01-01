using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips of dimensions, as AutoCAD 2021 gives them, and what dragging each writes into the dimension.</summary>
    public static partial class CadGrips
    {
        /// <summary>Adds the grips of a dimension in the order <see cref="Of"/> gives them; none for one of another kind, out of the plan or with no picture.</summary>
        private static void DimensionGrips(DxfDimension dimension, Action<CadGripKind, GeoPoint2> add)
        {
            if (dimension.DimBlock == null || !IsPlan(dimension.Normal))
            {
                return;
            }

            // An annotative dimension's grips are where the annotation scale of its space shows it.
            CadDocument document = CadDocument.Showing(dimension.Item.File.Database);
            CadCommands.ScaleState shown = document == null ? null : CadCommands.ShownState(document, dimension);
            GeoPoint2 Shown(int code, GeoPoint3 record) => P2(shown == null ? record : shown.Point(code, record));
            GeoPoint2 Words() => shown == null ? WordsAt(dimension) : P2(shown.Words);

            switch (dimension)
            {
                case DxfRotatedDimension _:
                case DxfAlignedDimension _:
                {
                    LinearFrame(
                        dimension,
                        out GeoPoint2 p1,
                        out GeoPoint2 p2,
                        out GeoPoint2 onLine,
                        out GeoVector2 along,
                        out double oblique
                    );
                    onLine = Shown(10, new GeoPoint3(onLine.X, onLine.Y, 0.0));
                    add(CadGripKind.DefinitionPoint, p1);
                    add(CadGripKind.DefinitionPoint, p2);
                    add(CadGripKind.DimensionLine, CadCommands.Foot(p1, onLine, along, oblique));
                    add(CadGripKind.DimensionLine, CadCommands.Foot(p2, onLine, along, oblique));
                    add(CadGripKind.Text, Words());
                    break;
                }

                case DxfRadialDimension radial:
                    add(CadGripKind.DefinitionPoint, Shown(15, radial.ChordPoint));
                    add(CadGripKind.DefinitionPoint, P2(radial.Center));
                    add(CadGripKind.Text, Words());
                    break;
                case DxfDiametricDimension diametric:
                    add(CadGripKind.DefinitionPoint, Shown(15, diametric.ChordPoint));
                    add(CadGripKind.DefinitionPoint, Shown(10, diametric.FarChordPoint));
                    add(CadGripKind.Text, Words());
                    break;
                case DxfRadialDimensionLarge jogged:
                    add(CadGripKind.DefinitionPoint, Shown(15, jogged.ChordPoint));
                    add(CadGripKind.DefinitionPoint, Shown(13, jogged.OverrideCenter));
                    add(CadGripKind.Jog, Shown(14, jogged.JogPoint));
                    add(CadGripKind.Text, Words());
                    break;
                case DxfPoint3AngularDimension three:
                    add(CadGripKind.DefinitionPoint, P2(three.CenterPoint));
                    add(CadGripKind.DefinitionPoint, P2(three.XLine1Point));
                    add(CadGripKind.DefinitionPoint, P2(three.XLine2Point));
                    add(CadGripKind.DimensionLine, Shown(10, three.ArcPoint));
                    add(CadGripKind.Text, Words());
                    break;
                case DxfLineAngularDimension2 two:
                    add(CadGripKind.DefinitionPoint, P2(two.XLine1Start));
                    add(CadGripKind.DefinitionPoint, P2(two.XLine1End));
                    add(CadGripKind.DefinitionPoint, P2(two.XLine2Start));
                    add(CadGripKind.DefinitionPoint, P2(two.XLine2End));
                    add(CadGripKind.DimensionLine, Shown(16, two.ArcPoint));
                    add(CadGripKind.Text, Words());
                    break;
                // AutoCAD 2021 has no grip at the centre of the arc measured.
                case DxfArcDimension arc:
                    add(CadGripKind.DefinitionPoint, P2(arc.XLine1Point));
                    add(CadGripKind.DefinitionPoint, P2(arc.XLine2Point));
                    add(CadGripKind.DimensionLine, Shown(10, arc.ArcPoint));
                    add(CadGripKind.Text, Words());
                    break;
                case DxfOrdinateDimension ordinate:
                    add(CadGripKind.DefinitionPoint, P2(ordinate.DefiningPoint));
                    add(CadGripKind.DefinitionPoint, Shown(14, ordinate.LeaderEndPoint));
                    add(CadGripKind.DefinitionPoint, P2(ordinate.Origin));
                    add(CadGripKind.Text, Words());
                    break;
            }
        }

        /// <summary>
        /// Where a dimension's words stand: where the user put them, else the middle of the words of its picture (its MTEXT,
        /// put where the picture is inserted), else its text point.
        /// </summary>
        internal static GeoPoint2 WordsAt(DxfDimension dimension)
        {
            if (!dimension.UsingDefaultTextPosition)
            {
                return P2(dimension.TextPosition);
            }

            DxfMText words = dimension.DimBlock.OfType<DxfMText>().FirstOrDefault(m => !m.IsErased);

            if (words == null)
            {
                return P2(dimension.TextPosition);
            }

            GeoPoint3 placed = dimension.PicturePlacing(dimension.DimBlock).Transform(words.Location);
            return new GeoPoint2(placed.X, placed.Y);
        }

        /// <summary>A linear or aligned dimension's points: its extension line origins, the point of its line, the line's direction and the slant of its extension lines.</summary>
        private static void LinearFrame(
            DxfDimension dimension,
            out GeoPoint2 p1,
            out GeoPoint2 p2,
            out GeoPoint2 onLine,
            out GeoVector2 along,
            out double oblique
        )
        {
            oblique = CadCommands.ObliqueOf(dimension);

            if (dimension is DxfRotatedDimension rotated)
            {
                p1 = P2(rotated.XLine1Point);
                p2 = P2(rotated.XLine2Point);
                onLine = P2(rotated.DimLinePoint);
                double angle = CadCommands.LineAngleOf(rotated);
                along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                return;
            }

            var aligned = (DxfAlignedDimension)dimension;
            p1 = P2(aligned.XLine1Point);
            p2 = P2(aligned.XLine2Point);
            onLine = P2(aligned.DimLinePoint);
            along = Unit(p2 - p1, new GeoVector2(1.0, 0.0));
        }

        /// <summary>Drags a grip of a dimension: its points rewritten and its picture drawn anew, one undo step.</summary>
        private static CadEditResult DragDimension(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 from,
            GeoPoint2 to
        )
        {
            var dimension = (DxfDimension)document.FindEntity(handle);
            double least = Tolerance.Default.EqualPoint;

            if (!Measures(dimension, gripIndex, to, least))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-dimension-would-measure-nothing-with"));
            }

            // A grip clicked and let go changes nothing, so that words put by hand stay where they are: AutoCAD 2021's
            // MoveGripPointsAt brings them in a tenth even for a move of nought.
            if ((to - from).Length <= least)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            var record = new CadEditRecord(
                CadEditRecordKind.Reshaped,
                handle,
                "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                CadCommands.Values(from.X, from.Y),
                CadCommands.Values(to.X, to.Y)
            );
            return document.ApplyEdit("GRIP", new[] { record }, s =>
            {
                if (s.IsHandled(handle))
                {
                    return;
                }

                var changed = (DxfDimension)s.Document.FindEntity(handle);
                CadCommands.OwnPicture(s.Database, changed);
                CadCommands.AtShownScale(s.Document, changed, () =>
                {
                    MoveDimensionPoint(changed, gripIndex, to, grip: true);
                    CadCommands.LeadOrdinate(changed, gripIndex);
                });

                if (!CadCommands.Redraw(changed))
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.grips.the-dimension-cannot-be-drawn-with"));
                }

                // The words of a radius or a diameter are drawn from the point they were dragged to, their landing ending
                // there, and only then recorded where they stand.
                if (gripIndex > 1 && !changed.UsingDefaultTextPosition)
                {
                    CadCommands.AtShownScale(s.Document, changed, () =>
                        CadCommands.SettleRadial(changed, new GeoPoint2(changed.TextPosition.X, changed.TextPosition.Y))
                    );
                }

                CadCommands.SettleDragged(changed, gripIndex);
            });
        }

        /// <summary>Whether a dimension still measures something once a grip is dragged to a point: a length, a radius above nought.</summary>
        private static bool Measures(DxfDimension dimension, int gripIndex, GeoPoint2 to, double least)
        {
            switch (dimension)
            {
                case DxfRotatedDimension _:
                case DxfAlignedDimension _:
                {
                    if (gripIndex > 1)
                    {
                        return true;
                    }

                    LinearFrame(dimension, out GeoPoint2 p1, out GeoPoint2 p2, out _, out GeoVector2 along, out _);
                    GeoVector2 span = (gripIndex == 1 ? to : p2) - (gripIndex == 0 ? to : p1);
                    return dimension is DxfAlignedDimension
                        ? span.Length > least
                        : Math.Abs(span.X * along.X + span.Y * along.Y) > least;
                }

                case DxfRadialDimension radial when gripIndex == 0:
                    return (to - P2(radial.Center)).Length > least;
                case DxfDiametricDimension diametric when gripIndex <= 1:
                    return (to - Middle(P2(diametric.ChordPoint), P2(diametric.FarChordPoint))).Length > least;
                case DxfRadialDimensionLarge jogged when gripIndex == 0 || gripIndex == 3:
                    return (to - P2(jogged.Center)).Length > least;
                case DxfArcDimension arc:
                    return gripIndex > 2 || (to - P2(arc.CenterPoint)).Length > least;
                case DxfOrdinateDimension ordinate when gripIndex <= 1:
                    return ((gripIndex == 0 ? P2(ordinate.LeaderEndPoint) : P2(ordinate.DefiningPoint)) - to).Length
                        > least;
                default:
                    return true;
            }
        }

        /// <summary>
        /// Writes into a dimension what dragging one of its grips to a point does. <paramref name="grip"/> is false where
        /// STRETCH moves the point, which takes words put free of an ordinate's leader along where a grip leaves them; a
        /// radius's or a diameter's chord point STRETCH moves passes true, and brings words in as its grip does.
        /// </summary>
        internal static void MoveDimensionPoint(DxfDimension dimension, int gripIndex, GeoPoint2 to, bool grip = false)
        {
            // Words put by hand on an angle or an arc length go back to their place once a point of it moves, as AutoCAD 2021
            // puts them; its own grip of the words, the last one, keeps them.
            int points =
                dimension is DxfPoint3AngularDimension ? 4
                : dimension is DxfLineAngularDimension2 ? 5
                : dimension is DxfArcDimension ? 3
                : 0;

            if (gripIndex < points)
            {
                dimension.UsingDefaultTextPosition = true;
            }

            switch (dimension)
            {
                case DxfRotatedDimension _:
                case DxfAlignedDimension _:
                    MoveLinear(dimension, gripIndex, to);
                    break;
                case DxfRadialDimension radial:
                    if (gripIndex == 0)
                    {
                        GeoPoint2 center = P2(radial.Center);
                        GeoPoint2 chord = P2(radial.ChordPoint);
                        GeoPoint2 moved = center + Unit(to - center, chord - center) * (chord - center).Length;
                        TurnWords(dimension, center, chord, moved, grip ? GripReach : 1.0);

                        if (grip)
                        {
                            CadCommands.ReturnWordsToDefault(dimension, center, (chord - center).Length);
                        }

                        radial.ChordPoint = At(moved, radial.ChordPoint);
                    }
                    else if (gripIndex == 1)
                    {
                        // AutoCAD 2021 (probed): moving the centre keeps the radius and aims the chord point from the new
                        // centre toward the text's place along the radial line (removing any DIMTAD lift when default).
                        GeoPoint2 oldCenter = P2(radial.Center);
                        GeoPoint2 oldChord = P2(radial.ChordPoint);
                        GeoVector2 oldSpan = oldChord - oldCenter;
                        double radius = oldSpan.Length;
                        GeoPoint2 aim;

                        if (!radial.UsingDefaultTextPosition)
                        {
                            aim = P2(radial.TextPosition);
                        }
                        else
                        {
                            GeoVector2 outward = Unit(oldSpan, new GeoVector2(1.0, 0.0));
                            GeoVector2 toWords = WordsAt(dimension) - oldCenter;
                            double reach = toWords.X * outward.X + toWords.Y * outward.Y;
                            aim = oldCenter + outward * reach;
                        }

                        GeoVector2 dir = Unit(aim - to, oldSpan);
                        radial.Center = At(to, radial.Center);
                        radial.ChordPoint = At(to + dir * radius, radial.ChordPoint);
                    }
                    else
                    {
                        CadCommands.DragWords(dimension, to);
                        CadCommands.SettleRadial(dimension, to, keepPoint: true);
                    }

                    break;
                case DxfDiametricDimension diametric:
                    if (gripIndex <= 1)
                    {
                        GeoPoint2 near = P2(diametric.ChordPoint);
                        GeoPoint2 far = P2(diametric.FarChordPoint);
                        GeoPoint2 middle = Middle(near, far);
                        GeoPoint2 dragged = gripIndex == 0 ? near : far;
                        GeoPoint2 moved = middle + Unit(to - middle, dragged - middle) * (dragged - middle).Length;
                        GeoPoint2 across = middle - (moved - middle);
                        TurnWords(dimension, middle, dragged, moved, grip ? GripReach : 1.0);

                        if (grip)
                        {
                            CadCommands.ReturnWordsToDefault(dimension, middle, (dragged - middle).Length);
                        }

                        diametric.ChordPoint = At(gripIndex == 0 ? moved : across, diametric.ChordPoint);
                        diametric.FarChordPoint = At(gripIndex == 0 ? across : moved, diametric.FarChordPoint);
                    }
                    else
                    {
                        CadCommands.DragWords(dimension, to);
                        CadCommands.SettleRadial(dimension, to, keepPoint: true);
                    }

                    break;
                case DxfRadialDimensionLarge jogged:
                    CadCommands.MoveJogged(jogged, gripIndex, to, grip);
                    break;
                case DxfPoint3AngularDimension three:
                    switch (gripIndex)
                    {
                        case 0:
                            three.CenterPoint = At(to, three.CenterPoint);
                            break;
                        case 1:
                            three.XLine1Point = At(to, three.XLine1Point);
                            break;
                        case 2:
                            three.XLine2Point = At(to, three.XLine2Point);
                            break;
                        case 3:
                            three.ArcPoint = At(to, three.ArcPoint);
                            break;
                        default:
                            CadCommands.GripAngleWords(dimension, to);
                            break;
                    }

                    break;
                case DxfLineAngularDimension2 two:
                    switch (gripIndex)
                    {
                        case 0:
                            two.XLine1Start = At(to, two.XLine1Start);
                            break;
                        case 1:
                            two.XLine1End = At(to, two.XLine1End);
                            break;
                        case 2:
                            two.XLine2Start = At(to, two.XLine2Start);
                            break;
                        case 3:
                            two.XLine2End = At(to, two.XLine2End);
                            break;
                        case 4:
                            two.ArcPoint = At(to, two.ArcPoint);
                            break;
                        default:
                            CadCommands.GripAngleWords(dimension, to);
                            break;
                    }

                    break;
                case DxfArcDimension arc:
                    switch (gripIndex)
                    {
                        case 0:
                            arc.XLine1Point = At(to, arc.XLine1Point);
                            break;
                        case 1:
                            arc.XLine2Point = At(to, arc.XLine2Point);
                            break;
                        case 2:
                            arc.ArcPoint = At(to, arc.ArcPoint);
                            break;
                        default:
                            CadCommands.GripAngleWords(dimension, to);
                            break;
                    }

                    break;
                case DxfOrdinateDimension ordinate:
                    switch (gripIndex)
                    {
                        case 0:
                            ordinate.DefiningPoint = At(to, ordinate.DefiningPoint);
                            break;
                        case 1:
                        {
                            // Words the user placed go with the leader's end; a grip of it leaves those DIMTMOVE 2 left free of it.
                            GeoVector2 shift = to - P2(ordinate.LeaderEndPoint);
                            ordinate.LeaderEndPoint = At(to, ordinate.LeaderEndPoint);

                            if (!grip || ordinate.GetDimstyleData().Dimtmove != 2)
                            {
                                Shift(dimension, shift);
                            }

                            break;
                        }
                        case 2:
                            ordinate.Origin = At(to, ordinate.Origin);
                            break;
                        default:
                        {
                            GeoVector2 shift = to - WordsAt(dimension);

                            if (dimension.Dimtmove != 2)
                            {
                                ordinate.LeaderEndPoint = At(
                                    P2(ordinate.LeaderEndPoint) + shift,
                                    ordinate.LeaderEndPoint
                                );
                            }

                            ordinate.TextPosition = At(to, ordinate.TextPosition);
                            break;
                        }
                    }

                    break;
            }
        }

        /// <summary>
        /// A linear or aligned dimension's grip dragged: an extension line origin moved, the dimension line kept where it is (an
        /// aligned one's at the distance it stood from its second origin); an end of the line moving the line through the
        /// point, placed words with it; the words moved as DIMTEDIT moves them.
        /// </summary>
        private static void MoveLinear(DxfDimension dimension, int gripIndex, GeoPoint2 to)
        {
            if (gripIndex == 4)
            {
                CadCommands.DragWords(dimension, CadCommands.OffExtensionLines(dimension, to, gripped: true));
                return;
            }

            LinearFrame(
                dimension,
                out GeoPoint2 p1,
                out GeoPoint2 p2,
                out GeoPoint2 onLine,
                out GeoVector2 along,
                out double oblique
            );
            GeoPoint2 line;

            if (gripIndex >= 2)
            {
                // Words put by hand go the whole way of the grip under DIMTMOVE 0 and stay under 1 and 2, as STRETCH moves
                // them: a line end of 60 by 20 dragged 5 and 10 takes words at (15, 20) to (20, 30).
                if (dimension.Dimtmove == 0)
                {
                    Shift(dimension, to - CadCommands.Foot(gripIndex == 2 ? p1 : p2, onLine, along, oblique));
                }

                line = CadCommands.Foot(p2, to, along, oblique);
            }
            else
            {
                GeoPoint2 n1 = gripIndex == 0 ? to : p1;
                GeoPoint2 n2 = gripIndex == 1 ? to : p2;

                // The line runs through the point it had, along what is now measured, and under DIMTMOVE 0 through words put
                // by hand: the line 20 over (0, 0) to (60, 0), its second origin dragged to (70, 25), passes 1.35 from it.
                GeoPoint2 through =
                    !dimension.UsingDefaultTextPosition && dimension.Dimtmove == 0
                        ? P2(dimension.TextPosition)
                        : onLine;
                GeoVector2 turned = dimension is DxfAlignedDimension ? Unit(n2 - n1, along) : along;
                line = CadCommands.Foot(n2, through, turned, oblique);

                SetOrigin(dimension, gripIndex, to);
            }

            if (dimension is DxfRotatedDimension rotated)
            {
                rotated.DimLinePoint = At(line, rotated.DimLinePoint);
            }
            else
            {
                var aligned = (DxfAlignedDimension)dimension;
                aligned.DimLinePoint = At(line, aligned.DimLinePoint);
            }
        }

        private static void SetOrigin(DxfDimension dimension, int gripIndex, GeoPoint2 to)
        {
            if (dimension is DxfRotatedDimension rotated)
            {
                if (gripIndex == 0)
                {
                    rotated.XLine1Point = At(to, rotated.XLine1Point);
                }
                else
                {
                    rotated.XLine2Point = At(to, rotated.XLine2Point);
                }

                return;
            }

            var aligned = (DxfAlignedDimension)dimension;

            if (gripIndex == 0)
            {
                aligned.XLine1Point = At(to, aligned.XLine1Point);
            }
            else
            {
                aligned.XLine2Point = At(to, aligned.XLine2Point);
            }
        }

        /// <summary>Moves words the user placed by a shift; words where the style puts them stay so.</summary>
        private static void Shift(DxfDimension dimension, GeoVector2 shift)
        {
            if (!dimension.UsingDefaultTextPosition)
            {
                dimension.TextPosition = At(P2(dimension.TextPosition) + shift, dimension.TextPosition);
            }
        }

        /// <summary>
        /// How much of the way from the centre words placed by hand keep once a chord point's grip is dragged, as AutoCAD 2021
        /// leaves them, whatever the drag's length: words 40 from the centre of a radius of 18.808 go to 36, then to 32.4.
        /// </summary>
        internal const double GripReach = 0.9;

        /// <summary>
        /// Turns words the user placed about a centre by the turn from one point to another, as a chord point goes round, their
        /// distance from the centre times <paramref name="reach"/>. Level words outside the circle that are recorded where they
        /// stand (DIMTMOVE 0) keep their distance: AutoCAD 2021 runs its landing on from the point a tenth in, which leaves
        /// level words 45.39 out at 45.77.
        /// </summary>
        internal static void TurnWords(
            DxfDimension dimension,
            GeoPoint2 center,
            GeoPoint2 from,
            GeoPoint2 to,
            double reach
        )
        {
            if (dimension.UsingDefaultTextPosition)
            {
                return;
            }

            if (
                reach != 1.0
                && (P2(dimension.TextPosition) - center).Length > (from - center).Length
                && dimension.GetDimstyleData().Dimtoh
                && dimension.Dimtmove == 0
            )
            {
                reach = 1.0;
            }

            double turn =
                Math.Atan2(to.Y - center.Y, to.X - center.X) - Math.Atan2(from.Y - center.Y, from.X - center.X);
            GeoVector2 off = (P2(dimension.TextPosition) - center) * reach;
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            dimension.TextPosition = At(
                center + new GeoVector2(off.X * cos - off.Y * sin, off.X * sin + off.Y * cos),
                dimension.TextPosition
            );
        }

        private static GeoPoint2 Middle(GeoPoint2 a, GeoPoint2 b) =>
            new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);

        private static GeoPoint2 P2(GeoPoint3 point) => new GeoPoint2(point.X, point.Y);

        /// <summary>A point of the plan at the height of the point it takes the place of.</summary>
        private static GeoPoint3 At(GeoPoint2 point, GeoPoint3 was) => new GeoPoint3(point.X, point.Y, was.Z);
    }
}
