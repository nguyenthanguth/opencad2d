using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// CENTERMARK and CENTERLINE of AutoCAD 2021, and the variables that size them (CENTEREXE, CENTERMARKEXE, CENTERLTYPE,
    /// CENTERLTSCALE, CENTERCROSSSIZE, CENTERCROSSGAP, CENTERLAYER).
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddCenterMarksTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("CENTERMARK", CenterMark));
            registry.Add(new CadCommand("CENTERLINE", CenterLine));
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CENTEREXE",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.KeptReals.CenterExe.Read(s.Document.Database.CenterExe),
                    (c, v) =>
                    {
                        c.Database.CenterExe = v;
                        c.Document.KeptReals.CenterExe.Keep(v, c.Database.CenterExe);
                    }
                )
            );
            registry.AddVariable(
                CadSystemVariable.Switch(
                    "CENTERMARKEXE",
                    true,
                    s => s.Document.Database.CenterMarkExe,
                    (c, v) => c.Database.CenterMarkExe = v,
                    "CENTERMARKEXE"
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Optional(
                        "CENTERLTYPE",
                        CadTexts.Get("cmd.center-marks.use-current"),
                        s =>
                            s.Document.Database.CenterLtype == "."
                                ? CadTexts.Get("cmd.center-marks.use-current")
                                : s.Document.Database.CenterLtype,
                        (c, typed) =>
                        {
                            string value = typed.Length == 0 ? "." : typed.Trim();
                            return value == "." || CenterLinetypeKnown(c.Database, value)
                                ? SetCenter(c, "CENTERLTYPE", c.Database.CenterLtype, value, (d, v) =>
                                    d.CenterLtype = v
                                )
                                : CadTexts.Get("cmd.center-marks.invalid-input-for-centerltype");
                        },
                        true,
                        lispNone: ".",
                        reprompt: true
                    )
                    .AllowingSpaces()
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CENTERLTSCALE",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.KeptReals.CenterLtScale.Read(s.Document.Database.CenterLtScale),
                    (c, v) =>
                    {
                        c.Database.CenterLtScale = v;
                        c.Document.KeptReals.CenterLtScale.Keep(v, c.Database.CenterLtScale);
                    },
                    check: v => v > 0.0 ? null : CadTexts.Get("cmd.center-marks.invalid-input-for-centerltscale"),
                    reprompt: true
                )
            );
            registry.AddVariable(
                CadSystemVariable.Text(
                    "CENTERCROSSSIZE",
                    true,
                    s => s.Document.Database.CenterCrossSize,
                    (c, typed) =>
                        IsPositiveCenterExpression(typed)
                            ? SetCenter(c, "CENTERCROSSSIZE", c.Database.CenterCrossSize, typed.Trim(), (d, v) =>
                                d.CenterCrossSize = v
                            )
                            : CadTexts.Get("cmd.center-marks.invalid-format"),
                    reprompt: true
                )
            );
            registry.AddVariable(
                CadSystemVariable.Text(
                    "CENTERCROSSGAP",
                    true,
                    s => s.Document.Database.CenterCrossGap,
                    (c, typed) =>
                        DxfDatabase.IsCenterExpression(typed)
                            ? SetCenter(c, "CENTERCROSSGAP", c.Database.CenterCrossGap, typed.Trim(), (d, v) =>
                                d.CenterCrossGap = v
                            )
                            : CadTexts.Get("cmd.center-marks.invalid-format"),
                    reprompt: true
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Optional(
                        "CENTERLAYER",
                        CadTexts.Get("cmd.center-marks.use-current"),
                        s =>
                            s.Document.Database.CenterLayer == "."
                                ? CadTexts.Get("cmd.center-marks.use-current")
                                : s.Document.Database.CenterLayer,
                        (c, typed) =>
                        {
                            string value = typed.Length == 0 ? "." : typed.Trim();
                            return value == "." || CadLayerEditor.IsLayerName(value)
                                ? SetCenter(c, "CENTERLAYER", c.Database.CenterLayer, value, (d, v) =>
                                    d.CenterLayer = v
                                )
                                : CadTexts.Get("cmd.center-marks.cannot-set-centerlayer-to-that-value");
                        },
                        true,
                        lispNone: ".",
                        reprompt: true
                    )
                    .AllowingSpaces()
            );
        }

        /// <summary>Validates CENTERCROSSSIZE: same syntax as <see cref="DxfDatabase.IsCenterExpression"/>, but strictly greater than 0 (rejecting 0 and 0x).</summary>
        private static bool IsPositiveCenterExpression(string text)
        {
            if (!DxfDatabase.IsCenterExpression(text))
            {
                return false;
            }

            string trimmed = text.Trim();

            if (trimmed.EndsWith("x", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }

            return double.TryParse(
                    trimmed,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double size
                )
                && size > 0.0;
        }

        /// <summary>Whether a linetype can be the one of the center marks: one the drawing has, or one of the presenter's own set it loads when a mark is drawn.</summary>
        private static bool CenterLinetypeKnown(DxfDatabase database, string name) =>
            name.Trim().Length > 0
            && (
                CadLinetypes.CanBeGiven(database, name.Trim())
                || CadLinetypeFile.BuiltIn.Any(l =>
                    string.Equals(l.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)
                )
            );

        /// <summary>Sets one of the center variables as one undo step; null, as a variable taken.</summary>
        private static string SetCenter(
            CadCommandContext c,
            string name,
            string old,
            string value,
            Action<DxfDatabase, string> set
        )
        {
            value = value.Trim();

            if (!string.Equals(old, value, StringComparison.Ordinal))
            {
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, name, old, value) }, s =>
                    set(s.Database, value)
                );
            }

            return null;
        }

        /// <summary>
        /// CENTERMARK: asks for a circle or an arc until Enter, and draws its center mark (an INSERT of an anonymous block, the
        /// cross and the lines of CENTEREXE, associated with the circle), one undo step each; an object of another kind is
        /// refused with AutoCAD 2021's "Object selected is not a circle or arc." and asked again.
        /// </summary>
        private static IEnumerable<CadPrompt> CenterMark(CadCommandContext c)
        {
            if (string.Equals(c.Database.Version, "AC1009", StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.center-marks.a-drawing-of-r12-cannot-hold"));
                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.center-marks.select-circle-or-arc-to-add"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity entity = c.Document.FindEntity(c.Input.Handles[0]);

                if (!(entity is DxfCircle) && !(entity is DxfArc))
                {
                    c.Write(CadTexts.Get("cmd.center-marks.object-selected-is-not-a-circle"));
                    continue;
                }

                CadSpace space = c.Space;
                c.Apply(null, s => CadCenterMarks.MakeMark(c, s, space, entity));
            }
        }

        /// <summary>
        /// CENTERLINE: asks for a first line and a second, a line or a straight segment of a polyline each, and draws the center
        /// line between them (an INSERT of an anonymous block with the one line, associated with both). What is no line is
        /// refused with "Object selected is not a line." and asked again, the first line picked again with "Invalid. Select
        /// another line.".
        /// </summary>
        private static IEnumerable<CadPrompt> CenterLine(CadCommandContext c)
        {
            if (string.Equals(c.Database.Version, "AC1009", StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.center-marks.a-drawing-of-r12-cannot-hold-2"));
                yield break;
            }

            CadCenterMarks.Segment one;

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-first-line"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (CadCenterMarks.TryGetSegment(c.Document.FindEntity(c.Input.Handles[0]), c.Input.Point, out one))
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.center-marks.object-selected-is-not-a-line"));
            }

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-second-line"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (
                    !CadCenterMarks.TryGetSegment(
                        c.Document.FindEntity(c.Input.Handles[0]),
                        c.Input.Point,
                        out CadCenterMarks.Segment two
                    )
                )
                {
                    c.Write(CadTexts.Get("cmd.center-marks.object-selected-is-not-a-line"));
                    continue;
                }

                if (CadCenterMarks.Same(one, two))
                {
                    c.Write(CadTexts.Get("cmd.center-marks.invalid-select-another-line"));
                    continue;
                }

                if (!CadCenterMarks.HasWayBetween(one, two))
                {
                    c.Write(CadTexts.Get("cmd.center-marks.invalid-select-another-line"));
                    continue;
                }

                CadSpace space = c.Space;
                CadCenterMarks.Segment first = one;
                c.Apply(null, s => CadCenterMarks.MakeLine(c, s, space, first, two));
                yield break;
            }
        }
    }
}
