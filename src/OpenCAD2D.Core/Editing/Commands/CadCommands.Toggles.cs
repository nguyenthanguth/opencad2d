using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // ORTHO, SNAP and ELEV for a session with no window, over what the drawing keeps; a window registers its own ORTHO and
    // SNAP over these.
    internal static partial class CadCommands
    {
        private static void AddToggleCommands(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("ORTHO", Ortho));
            registry.Add(new CadCommand("SNAP", SnapTyped));
            registry.Add(new CadCommand("ELEV", Elev));
        }

        /// <summary>ORTHO: "Enter mode [ON/OFF] &lt;OFF&gt;:", ORTHOMODE; 1 and 0 are taken too, as AutoCAD takes them.</summary>
        private static IEnumerable<CadPrompt> Ortho(CadCommandContext c)
        {
            bool on = c.Database.Orthomode;
            string typed;

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.toggles.enter-mode"),
                    new[] { "ON", "OFF" },
                    on ? "ON" : "OFF"
                );
                typed =
                    c.Input.Is("ON") || c.Input.Text == "1" ? "ON"
                    : c.Input.Is("OFF") || c.Input.Text == "0" ? "OFF"
                    : null;

                if (typed != null || c.Input.IsNone)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.invalid-option"));
            }

            if (typed != null && (typed == "ON") != on)
            {
                var written = new CadEditRecord(
                    CadEditRecordKind.SettingChanged,
                    null,
                    "$ORTHOMODE",
                    on ? "1" : "0",
                    on ? "0" : "1"
                );
                c.Apply(new[] { written }, s => s.Database.Orthomode = !on);
            }
        }

        /// <summary>
        /// ELEV: "Specify new default elevation &lt;0.0000&gt;:" and "Specify new default thickness &lt;0.0000&gt;:", ELEVATION
        /// of the space worked in and THICKNESS, one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> Elev(CadCommandContext c)
        {
            bool model = c.Space.IsModel;
            double elevation = model ? c.Database.Elevation : c.Database.Pelevation;
            double thickness = c.Database.Thickness;
            yield return CadPrompt.ForDistance(
                CadTexts.Get("cmd.toggles.specify-new-default-elevation"),
                null,
                null,
                CadCommandContext.Length(elevation)
            );
            double newElevation = c.Input.Kind == CadInputKind.Number ? c.Input.Number : elevation;
            yield return CadPrompt.ForDistance(
                CadTexts.Get("cmd.toggles.specify-new-default-thickness"),
                null,
                null,
                CadCommandContext.Length(thickness)
            );
            double newThickness = c.Input.Kind == CadInputKind.Number ? c.Input.Number : thickness;

            if (newElevation == elevation && newThickness == thickness)
            {
                yield break;
            }

            var written = new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                model ? "$ELEVATION" : "$PELEVATION",
                CadCommandContext.Length(elevation),
                CadCommandContext.Length(newElevation)
            );
            c.Apply(new[] { written }, s =>
            {
                if (model)
                {
                    s.Database.Elevation = newElevation;
                }
                else
                {
                    s.Database.Pelevation = newElevation;
                }

                s.Database.Thickness = newThickness;
            });
        }

        /// <summary>
        /// SNAP: "Specify snap spacing or [ON/OFF/Aspect/Legacy/Style/Type] &lt;10.0000&gt;:", the snap of the viewport worked
        /// in, which the drawing keeps: a spacing, or two by Aspect, turns it on. Legacy, Style and Type are settings of the
        /// drawing window, and a session without one says so.
        /// </summary>
        private static IEnumerable<CadPrompt> SnapTyped(CadCommandContext c)
        {
            (bool on, GeoVector2 spacing) = SnapOf(c);
            string offered =
                Math.Abs(spacing.X - spacing.Y) <= c.Session.Tolerance.EqualPoint
                    ? CadCommandContext.Length(spacing.X)
                    : "A";

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.toggles.specify-snap-spacing"),
                    null,
                    new[] { "ON", "OFF", "Aspect", "Legacy", "Style", "Type" },
                    offered
                );

                if (c.Input.Is("ON") || c.Input.Is("OFF"))
                {
                    SetSnap(c, c.Input.Is("ON"), spacing);
                    yield break;
                }

                if (c.Input.Is("Legacy") || c.Input.Is("Style") || c.Input.Is("Type"))
                {
                    c.Write(CadTexts.Get("cmd.toggles.that-is-a-setting-of-the"));
                    yield break;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    if (!PositiveSpacing(c, c.Input.Number))
                    {
                        continue;
                    }

                    SetSnap(c, true, new GeoVector2(c.Input.Number, c.Input.Number));
                    yield break;
                }

                if (c.Input.Is("Aspect") || (c.Input.IsNone && offered == "A"))
                {
                    break;
                }

                if (c.Input.IsNone)
                {
                    SetSnap(c, true, spacing);
                }

                yield break;
            }

            double[] typed = { spacing.X, spacing.Y };

            for (int axis = 0; axis < 2; axis++)
            {
                while (true)
                {
                    yield return CadPrompt.ForDistance(
                        axis == 0
                            ? CadTexts.Get("cmd.toggles.specify-horizontal-spacing")
                            : CadTexts.Get("cmd.toggles.specify-vertical-spacing"),
                        null,
                        null,
                        CadCommandContext.Length(typed[axis])
                    );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        if (!PositiveSpacing(c, c.Input.Number))
                        {
                            continue;
                        }

                        typed[axis] = c.Input.Number;
                    }
                    else if (!c.Input.IsNone)
                    {
                        yield break;
                    }

                    break;
                }
            }

            SetSnap(c, true, new GeoVector2(typed[0], typed[1]));
        }

        private static bool PositiveSpacing(CadCommandContext c, double value)
        {
            if (value > 0.0 && !double.IsInfinity(value))
            {
                return true;
            }

            c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            return false;
        }

        // The snap of the viewport worked in, as SNAPANG reads its angle: off and 10 by 10 where the drawing keeps none.
        private static (bool On, GeoVector2 Spacing) SnapOf(CadCommandContext c)
        {
            DxfViewport viewport = c.Document.ActiveViewport ?? CadViewportLayerEditor.SheetViewport(c.Space);

            if (viewport != null)
            {
                return (viewport.SnapOn, viewport.SnapIncrement);
            }

            if (c.Space.IsModel)
            {
                foreach (DxfViewportTableRecord record in ActiveTiles(c.Database))
                {
                    return (record.SnapEnabled, record.SnapIncrements);
                }
            }

            return (false, new GeoVector2(10.0, 10.0));
        }

        private static void SetSnap(CadCommandContext c, bool on, GeoVector2 spacing)
        {
            (bool was, GeoVector2 old) = SnapOf(c);

            if (was == on && old.X == spacing.X && old.Y == spacing.Y)
            {
                return;
            }

            var written = new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                "$SNAPMODE",
                was ? "1" : "0",
                on ? "1" : "0"
            );
            c.Apply(new[] { written }, s =>
            {
                DxfViewport viewport = c.Document.ActiveViewport ?? CadViewportLayerEditor.SheetViewport(c.Space);

                if (viewport != null)
                {
                    viewport.SnapOn = on;
                    viewport.SnapIncrement = spacing;
                }
                else if (c.Space.IsModel)
                {
                    if (ActiveTiles(s.Database).FirstOrDefault() is DxfViewportTableRecord record)
                    {
                        record.SnapEnabled = on;
                        record.SnapIncrements = spacing;
                    }
                }
            });
        }
    }
}
