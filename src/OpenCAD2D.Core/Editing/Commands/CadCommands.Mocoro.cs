using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>MOCORO, the Express Tools command: one selection moved, copied, rotated and scaled, step after step.</summary>
    internal static partial class CadCommands
    {
        private static readonly string[] MocoroOptions = { "Move", "Copy", "Rotate", "Scale", "Base", "Undo" };

        private static bool IsExitWord(string typed)
        {
            string word = typed.Trim().TrimStart('_');
            return word.Equals("X", StringComparison.OrdinalIgnoreCase)
                || word.Equals("eXit", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// MOCORO: "Base point:", then "Enter an option [Move/Copy/Rotate/Scale/Base/Undo] &lt;eXit&gt;:" until Enter, each step taken from the
        /// base point and one undo step of its own. Move carries the base point with the objects. A line from (10, 0) to
        /// (20, 0) moved by (0, 5) from (10, 0), then rotated by 90, stands from (10, 5) to (10, 15).
        /// </summary>
        private static IEnumerable<CadPrompt> Mocoro(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.mocoro.base-point")).RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 from = c.Input.Point;
            // The base points before each step, for Undo to go back to.
            var steps = new List<GeoPoint2>();

            while (true)
            {
                // eXit is the default and so not in the list shown, and is typed as well: X or eXit.
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    MocoroOptions,
                    "eXit"
                );

                if (c.Input.Kind == CadInputKind.Text && !IsExitWord(c.Input.Text))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-option"));
                    continue;
                }

                if (c.Input.IsNone || c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                GeoPoint2 at = from;

                if (c.Input.Is("Base"))
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.mocoro.base-point"), from);
                    from = c.Input.IsPoint ? c.Input.Point : from;
                }
                else if (c.Input.Is("Undo"))
                {
                    if (steps.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.nothing-to-undo"));
                        continue;
                    }

                    c.Session.CancelGroup();

                    if (c.Document.Undo())
                    {
                        from = steps[steps.Count - 1];
                        steps.RemoveAt(steps.Count - 1);
                    }
                }
                else if (c.Input.Is("Move"))
                {
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.mocoro.second-point-of-displacement"), from)
                        .Previewing(
                            CadPreview.MovingOne(
                                c,
                                c.Selected,
                                input => CadPreview.Flat(Shift(at, input.Point)),
                                true,
                                true
                            )
                        );

                    if (c.Input.IsPoint)
                    {
                        Transform(c, c.Selected, Shift(at, c.Input.Point), false);
                        steps.Add(at);
                        from = c.Input.Point;
                        c.CloseUndoStep();
                    }
                }
                else if (c.Input.Is("Copy"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForPoint(
                                CadTexts.Get("cmd.mocoro.second-point-of-displacement"),
                                at,
                                new[] { "Undo", "eXit" },
                                "eXit"
                            )
                            .Previewing(
                                CadPreview.MovingOne(
                                    c,
                                    c.Selected,
                                    input => CadPreview.Flat(Shift(at, input.Point)),
                                    true,
                                    false
                                )
                            );

                        if (c.Input.IsPoint)
                        {
                            Transform(c, c.Selected, Shift(at, c.Input.Point), true);
                            steps.Add(at);
                            c.CloseUndoStep();
                            continue;
                        }

                        if (!c.Input.Is("Undo"))
                        {
                            break;
                        }

                        c.Session.CancelGroup();

                        if (steps.Count > 0 && c.Document.Undo())
                        {
                            from = steps[steps.Count - 1];
                            steps.RemoveAt(steps.Count - 1);
                        }
                    }
                }
                else if (c.Input.Is("Rotate"))
                {
                    yield return CadPrompt
                        .ForAngle(CadTexts.Get("cmd.mocoro.second-point-or-rotation-angle"), at)
                        .Turning()
                        .Previewing(
                            CadPreview.MovingOne(
                                c,
                                c.Selected,
                                input => CadPreview.Flat(CadEdits.Rotation(at, input.Number)),
                                true,
                                true
                            )
                        );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        Transform(c, c.Selected, CadEdits.Rotation(at, c.Input.Number), false, "Rotate");
                        steps.Add(at);
                        c.CloseUndoStep();
                    }
                }
                else
                {
                    Affine2? Scaled(double by) =>
                        by > 0.0 ? CadPreview.Flat(GeoTransform3.Scaling(P3(at), by)) : (Affine2?)null;
                    yield return CadPrompt
                        .ForDistance(CadTexts.Get("cmd.mocoro.second-point-or-scale-factor"), at)
                        .PositiveOnly()
                        .Previewing(CadPreview.MovingOne(c, c.Selected, input => Scaled(input.Number), true, true));

                    if (c.Input.Kind == CadInputKind.Number && c.Input.Number > 0.0)
                    {
                        Transform(c, c.Selected, GeoTransform3.Scaling(P3(at), c.Input.Number), false, "Scale");
                        steps.Add(at);
                        c.CloseUndoStep();
                    }
                }
            }
        }

        private static GeoTransform3 Shift(GeoPoint2 from, GeoPoint2 to) =>
            GeoTransform3.Translation(new GeoVector3(to.X - from.X, to.Y - from.Y, 0.0));
    }
}
