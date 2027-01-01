using System.Linq;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A distance or an angle asked with no base point and given by two points, as AutoCAD 2021 takes them: a point typed or
    /// picked at "Enter new value for POLARDIST &lt;0.0000&gt;:" asks " Specify second point:", a rubber band drawn from the first,
    /// and the distance between the two, or the direction from the first to the second, answers the prompt. 0,0 then 3,4
    /// sets POLARDIST to 5; 0,0 then 1,1 sets SNAPANG to 45.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The prompt for a distance or an angle a first point answered, while " Specify second point:" asks the other; null else.
        private CadPrompt _secondFor;

        // The first point (null after a PositiveOnly refusal restarts the pair), its world Z, and the last point (LASTPOINT) as it was before it.
        private GeoPoint2? _secondFrom;
        private double _secondFromZ;
        private GeoPoint3 _secondLast;

        /// <summary>
        /// A first point given at a prompt for a distance or an angle with no base point: " Specify second point:" asked, its
        /// rubber band from the point. A point typed there as @dx,dy is measured from the first, and the prompt's keywords are
        /// taken there too, as AutoCAD takes T for OFFSET's Through.
        /// </summary>
        private bool StartSecondPoint(GeoPoint2 first, string echo, double? firstZ = null)
        {
            if (echo != null)
            {
                Write(echo);
            }

            CadPrompt outer;

            if (_secondFor != null)
            {
                outer = _secondFor;
            }
            else
            {
                outer = Prompt;
                _secondFor = outer;
                _secondLast = LastPoint3;
            }

            _secondFrom = first;
            _secondFromZ = firstZ ?? CadCommands.DrawingElevation(this);
            SetLastPoint(new GeoPoint3(first.X, first.Y, _secondFromZ));
            Prompt = SecondPointPrompt(outer, first);
            Changed();
            return true;
        }

        /// <summary>
        /// Refuses a zero or negative distance or angle at " Specify second point:" as AutoCAD 2021's <c>acedGetDist</c> and
        /// <c>acedGetAngle</c> do: writes the reason and re-asks " Specify second point:" with the first point cleared, so a
        /// following point starts a new pair while a valid number, arbitrary text (with bit 128) or Enter answers the outer
        /// prompt directly.
        /// </summary>
        private bool RestartSecondPoint(string reason, string echo)
        {
            _secondFrom = null;
            SetLastPoint(_secondLast);
            AngleOverride = null;
            Prompt = SecondPointPrompt(_secondFor, null);
            return Invalid(reason, echo);
        }

        private CadPrompt SecondPointPrompt(CadPrompt outer, GeoPoint2? first)
        {
            bool hasLispAsk = ReferenceEquals(outer, _lispAskPrompt) && _lispAsk != null;
            string[] hidden = hasLispAsk ? _lispAsk.Keywords.ToArray() : outer.Keywords.ToArray();
            string refusal = Refused(outer);

            if (!first.HasValue)
            {
                CadPrompt restarted = (
                    outer.Kind == CadPromptKind.Angle
                        ? CadPrompt.ForAngle(CadTexts.Join(" ", CadTexts.Get("cmd.second-point.specify-second-point")))
                        : CadPrompt.ForDistance(
                            CadTexts.Join(" ", CadTexts.Get("cmd.second-point.specify-second-point"))
                        )
                )
                    .Hiding(hidden)
                    .Refusing(refusal)
                    .RefusingNumbers(outer.NumberFlags);

                if (hasLispAsk)
                {
                    restarted = restarted.Abbreviating(_lispAsk.Keywords, _lispAsk.Abbreviations).WithInitgetKeywords();
                }

                if (outer.DashedBand)
                {
                    restarted = restarted.WithDashedBand();
                }

                if (outer.Kind == CadPromptKind.Angle && outer.AsksPlainAngle)
                {
                    restarted = restarted.Plain();
                }

                if (outer.Kind == CadPromptKind.Angle && outer.MeasuresFromEast)
                {
                    restarted = restarted.FromEast();
                }

                if (outer.Kind == CadPromptKind.Angle && outer.AsksTurn)
                {
                    restarted = restarted.Turning();
                }

                if (outer.IsPlanar)
                {
                    restarted = restarted.Planar();
                }

                if (outer.Measures3D)
                {
                    restarted = restarted.In3D();
                }

                return outer.AcceptsText ? restarted.AcceptingText() : restarted;
            }

            CadPrompt second = CadPrompt
                .ForPoint(CadTexts.Join(" ", CadTexts.Get("cmd.second-point.specify-second-point")), first.Value)
                .Hiding(hidden)
                .Refusing(refusal)
                .RefusingNumbers(outer.NumberFlags);

            if (outer.IsPlanar)
            {
                second = second.Planar();
            }

            if (hasLispAsk)
            {
                second = second.Abbreviating(_lispAsk.Keywords, _lispAsk.Abbreviations).WithInitgetKeywords();
            }

            if (outer.DashedBand)
            {
                second = second.WithDashedBand();
            }

            if (outer.AcceptsText)
            {
                second = second.AcceptingText();
            }

            // A question of a tool's code that Enter does not answer keeps its first point, as AutoCAD 2021's GetDistance does.
            if (outer.IsAskedByCode && outer.RefusesEmpty)
            {
                second = second.RefusingEmpty();
            }

            if (outer.SecondPointPreview != null)
            {
                second = second.Previewing(outer.SecondPointPreview(first.Value));
            }

            return second;
        }

        /// <summary>
        /// The answer to " Specify second point:": a point gives the distance to it from the first, or its direction, and the
        /// prompt that asked takes that; a keyword is the prompt's own, and Enter its default, as though answered there. The
        /// last point is put back as it was.
        /// </summary>
        private bool TakeSecondPoint(CadInput input, string echo)
        {
            if (echo != null)
            {
                Write(echo);
            }

            CadPrompt outer = _secondFor;
            GeoPoint2? first = _secondFrom;
            double firstZ = _secondFromZ;
            SetLastPoint(_secondLast);
            _secondFor = null;
            _secondFrom = null;
            AngleOverride = null;
            Prompt = outer;
            CadInput answer = input;

            if (input.IsPoint && first.HasValue)
            {
                GeoVector2 way = input.Point - first.Value;
                double number =
                    outer.Kind == CadPromptKind.Angle
                        ? PickedAngle(outer, way)
                        : MeasuredDistance(
                            outer,
                            first.Value,
                            firstZ,
                            input.Point,
                            CadCommands.PointElevation(this, input)
                        );
                answer = new CadInput(CadInputKind.Number, input.Point, number, input.Text, null)
                {
                    Control = input.Control,
                };
            }
            else if (input.IsNone)
            {
                string keyword = outer.MatchKeyword(outer.Default);
                answer =
                    keyword != null
                        ? new CadInput(CadInputKind.Keyword, default, 0.0, keyword, null)
                        : CadInput.Nothing;
            }

            _trackPoints.Clear();
            _context.Input = answer;
            Advance();
            return true;
        }

        /// <summary>The second point let go as the command ends, the last point put back as it was.</summary>
        private void DropSecondPoint()
        {
            if (_secondFor != null)
            {
                SetLastPoint(_secondLast);
                _secondFor = null;
                _secondFrom = null;
            }
        }

        /// <summary>
        /// AutoCAD 2021's words for text a prompt for a distance or an angle cannot take: its own where it has them;
        /// with a base point "second point", else "two points", and ", or option keyword." only where it has options.
        /// </summary>
        internal static string Refused(CadPrompt prompt)
        {
            if (prompt.Refusal != null)
            {
                return prompt.Refusal;
            }

            bool angle = prompt.Kind == CadPromptKind.Angle;
            bool second = prompt.BasePoint != null;

            if (prompt.Keywords.Count > 0 || prompt.SaysKeywords)
            {
                return angle
                    ? second
                        ? CadTexts.Get("cmd.second-point.requires-angle-second-point-or-option")
                        : CadTexts.Get("cmd.second-point.requires-angle-two-points-or-option")
                    : second
                        ? CadTexts.Get("cmd.second-point.requires-distance-second-point-or-option")
                        : CadTexts.Get("cmd.common.requires-distance-points-or-option");
            }

            return angle
                ? second
                    ? CadTexts.Get("cmd.second-point.requires-angle-or-second-point")
                    : CadTexts.Get("cmd.second-point.requires-angle-or-two-points")
                : second
                    ? CadTexts.Get("cmd.common.requires-distance-or-second-point")
                    : CadTexts.Get("cmd.common.requires-distance-or-two-points");
        }
    }
}
