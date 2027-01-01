using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// TEXT and MTEXT with the options AutoCAD 2021 offers: TEXT's Justify and Style at its start point, and Enter there going on
    /// below the text written last; MTEXT's Height, Justify, Line spacing, Rotation, Style, Width and Columns at its corner.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>TEXT's justifications as its Justify option lists them, each with the point it asks for and its DXF justification.</summary>
        private static readonly string[] DTextJustifications =
        {
            "Left",
            "Center",
            "Right",
            "Align",
            "Middle",
            "Fit",
            "TL",
            "TC",
            "TR",
            "ML",
            "MC",
            "MR",
            "BL",
            "BC",
            "BR",
        };

        private static readonly DxfAttachmentPoint[] TextPoints =
        {
            DxfAttachmentPoint.BaseLeft,
            DxfAttachmentPoint.BaseCenter,
            DxfAttachmentPoint.BaseRight,
            DxfAttachmentPoint.BaseAlign,
            DxfAttachmentPoint.BaseMid,
            DxfAttachmentPoint.BaseFit,
            DxfAttachmentPoint.TopLeft,
            DxfAttachmentPoint.TopCenter,
            DxfAttachmentPoint.TopRight,
            DxfAttachmentPoint.MiddleLeft,
            DxfAttachmentPoint.MiddleCenter,
            DxfAttachmentPoint.MiddleRight,
            DxfAttachmentPoint.BottomLeft,
            DxfAttachmentPoint.BottomCenter,
            DxfAttachmentPoint.BottomRight,
        };

        private static readonly string[] TextPointPrompts =
        {
            CadTexts.Get("cmd.draw-text.specify-start-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-center-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-right-endpoint-of-text-baseline"),
            null,
            CadTexts.Get("cmd.draw-text.specify-middle-point-of-text"),
            null,
            CadTexts.Get("cmd.draw-text.specify-top-left-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-top-center-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-top-right-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-middle-left-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-middle-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-middle-right-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-bottom-left-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-bottom-center-point-of-text"),
            CadTexts.Get("cmd.draw-text.specify-bottom-right-point-of-text"),
        };

        private static readonly string[] MTextJustifications = { "TL", "TC", "TR", "ML", "MC", "MR", "BL", "BC", "BR" };

        /// <summary>
        /// Gives new text the look of the drawing, as <see cref="Current"/> does, and the layer TEXTLAYER names where the drawing
        /// has that layer: a text made with TEXTLAYER at COLUMNS is on COLUMNS whatever layer is current.
        /// </summary>
        private static T CurrentText<T>(CadCommandContext c, T text)
            where T : DxfEntity
        {
            Current(c, text);
            string layer = c.Session.TextLayer;

            if (!string.IsNullOrEmpty(layer) && c.Database.LayerTable.Has(layer))
            {
                text.Layer = c.Database.LayerTable[layer].Name;
            }

            return text;
        }

        /// <summary>
        /// Reads the drawing's <c>TEXTJUSTIFY</c> variable from <c>AcDbVariableDictionary</c> (<c>"."</c> when absent,
        /// matching AutoCAD 2021); falls back to session memory only when the drawing cannot hold a <c>DICTIONARYVAR</c>.
        /// </summary>
        private static string ReadTextJustify(CadCommandSession session)
        {
            string stored = session.Document.Database.Variable("TEXTJUSTIFY");

            if (stored != null)
            {
                return stored;
            }

            if (
                !CanWriteDictionaryVariable(session.Document.Database)
                && session.Remembered.TryGetValue("text.justify", out double fallback)
            )
            {
                int index = (int)fallback;

                if (index >= 0 && index < DTextJustifications.Length)
                {
                    return DTextJustifications[index];
                }
            }

            return ".";
        }

        private static int ReadTextJustifyIndex(CadCommandSession session)
        {
            int index = Array.IndexOf(DTextJustifications, ReadTextJustify(session));
            return index >= 0 ? index : 0;
        }

        /// <summary>
        /// Writes <c>TEXTJUSTIFY</c> into the drawing's <c>AcDbVariableDictionary</c> inside the active undo step when its
        /// value changes, matching AutoCAD 2021 (DBMOD bit 4 and U reverting it), falling back to session memory only when
        /// the drawing cannot hold a <c>DICTIONARYVAR</c>.
        /// </summary>
        private static void WriteTextJustify(CadCommandContext c, string value)
        {
            if (CanWriteDictionaryVariable(c.Database))
            {
                string previous = c.Database.Variable("TEXTJUSTIFY") ?? ".";

                if (string.Equals(previous, value, StringComparison.Ordinal))
                {
                    return;
                }

                c.Apply(
                    new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "TEXTJUSTIFY", previous, value) },
                    s => s.Database.SetVariable("TEXTJUSTIFY", value)
                );
                return;
            }

            int index = Array.IndexOf(DTextJustifications, value);
            c.Remember("text.justify", index >= 0 ? index : 0);
        }

        private static bool SetTextJustifyFromLisp(CadCommandContext c, object value)
        {
            if (!(value is string text))
            {
                return false;
            }

            WriteTextJustify(c, text);
            return true;
        }

        private static IEnumerable<CadPrompt> Text(CadCommandContext c) => TextBody(c, false);

        /// <summary>
        /// TEXT/DTEXT and -TEXT: the same banner, start-point options (Justify, Style, hidden justification keywords, Enter to
        /// continue below the previous text), height and rotation prompts; TEXT loops at "Enter text:" until a blank line, while
        /// -TEXT (and TEXT run from AutoLISP) takes one line and ends immediately, and an empty line in -TEXT clears the
        /// continue-below state, as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> TextBody(CadCommandContext c, bool singleLine)
        {
            int justify = c.Session.RunsForLisp ? 0 : ReadTextJustifyIndex(c.Session);

            string style;
            DxfTextStyleTableRecord record;
            double fixedHeight;
            double height;
            GeoPoint2 at;
            GeoPoint2 second = default;
            double angle;
            bool goOn = false;

            while (true)
            {
                style = TextStyle(c);
                record = StyleRecord(c, style);
                fixedHeight = record != null && record.TextSize > 0.0 ? record.TextSize : 0.0;
                height = fixedHeight > 0.0 ? fixedHeight : TextSize(c);
                c.Write(
                    CadTexts.Format(
                        "cmd.draw-text.current-text-style",
                        style ?? "Standard",
                        Length(c, DisplayedTextHeight(c, record, height)),
                        IsAnnotativeStyle(record) ? "Yes" : "No",
                        DTextJustifications[justify]
                    )
                );
                yield return CadPrompt
                    .ForPoint(
                        TextPointPrompts[justify]
                            ?? CadTexts.Get("cmd.draw-text.specify-first-endpoint-of-text-baseline"),
                        null,
                        new[] { "Justify", "Style" }
                    )
                    .Hiding(DTextJustifications);

                if (c.Input.Is("Style"))
                {
                    foreach (CadPrompt prompt in AskTextStyle(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.IsNone)
                {
                    // Enter goes on below the text written last, of its justification, height and turn, as AutoCAD's.
                    if (c.Remembered("text.next", 0.0) == 0.0)
                    {
                        c.Write(CadTexts.Get("cmd.common.point-or-option"));
                        continue;
                    }

                    goOn = true;
                    break;
                }

                if (c.Input.Is("Justify") || c.Input.Kind == CadInputKind.Keyword)
                {
                    if (c.Input.Is("Justify"))
                    {
                        yield return CadPrompt
                            .ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), DTextJustifications)
                            .RefusingEmpty();
                    }

                    justify =
                        c.Input.Kind == CadInputKind.Keyword ? Array.IndexOf(DTextJustifications, c.Input.Text) : -1;

                    if (justify < 0)
                    {
                        yield break;
                    }

                    if (!c.Session.RunsForLisp)
                    {
                        WriteTextJustify(c, DTextJustifications[justify]);
                    }

                    yield return CadPrompt
                        .ForPoint(
                            TextPointPrompts[justify]
                                ?? CadTexts.Get("cmd.draw-text.specify-first-endpoint-of-text-baseline")
                        )
                        .RefusingEmpty();
                }

                break;
            }

            double elevation;

            if (goOn)
            {
                justify = (int)c.Remembered("text.next.justify", 0.0);
                at = new GeoPoint2(c.Remembered("text.next.x", 0.0), c.Remembered("text.next.y", 0.0));
                second = new GeoPoint2(c.Remembered("text.next.x2", 0.0), c.Remembered("text.next.y2", 0.0));
                elevation = c.Remembered("text.next.z", DrawingElevation(c));
                height = c.Remembered("text.next.height", height);
                angle = c.Remembered("text.next.angle", 0.0);
            }
            else
            {
                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                at = c.Input.Point;
                elevation = PointElevation(c);
                bool twoPoints =
                    TextPoints[justify] == DxfAttachmentPoint.BaseAlign
                    || TextPoints[justify] == DxfAttachmentPoint.BaseFit;

                if (twoPoints)
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.draw-text.specify-second-endpoint-of-text-baseline"), at)
                            .Refusing(CadTexts.Get("cmd.common.invalid-2d-point"))
                            .RefusingEmpty();

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        if ((c.Input.Point - at).Length <= c.Session.Tolerance.EqualPoint)
                        {
                            c.Write(CadTexts.Get("cmd.draw-text.the-distance-between-the-two-points"));
                            continue;
                        }

                        second = c.Input.Point;
                        break;
                    }
                }

                // Re-read the current text style in case a transparent 'STYLE renamed or switched it while waiting for points.
                style = TextStyle(c);
                record = StyleRecord(c, style);
                fixedHeight = record != null && record.TextSize > 0.0 ? record.TextSize : 0.0;
                height = fixedHeight > 0.0 ? fixedHeight : TextSize(c);

                // A style of a fixed height (its height not 0) gives every text that height, and AutoCAD does not ask for one; an
                // aligned text takes the height its two points give it.
                if (fixedHeight <= 0.0 && TextPoints[justify] != DxfAttachmentPoint.BaseAlign)
                {
                    GeoPoint2 start = at;
                    double turned = twoPoints
                        ? Math.Atan2(second.Y - at.Y, second.X - at.X)
                        : c.Session.Ucs.AngleToWorld(c.Remembered("text.rotation", 0.0));
                    do
                    {
                        yield return CadPrompt
                            .ForDistance(TextHeightPrompt(record), at, null, Length(c, height))
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                            .Previewing(
                                CadPreview.MakingOne(
                                    c,
                                    input =>
                                        TextBox(
                                            c,
                                            start,
                                            input.Number,
                                            turned,
                                            TextPoints[justify],
                                            (second - start).Length
                                        ),
                                    true
                                )
                            );
                    } while (NotPositive(c));

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        height = c.Input.Number;
                    }
                }

                double rotation = c.Remembered("text.rotation", 0.0);

                if (twoPoints)
                {
                    angle = Math.Atan2(second.Y - at.Y, second.X - at.X);
                }
                else
                {
                    GeoPoint2 start = at;
                    double tall = height;
                    yield return CadPrompt
                        .ForAngle(
                            CadTexts.Get("cmd.draw-text.specify-rotation-angle-of-text"),
                            at,
                            null,
                            Counted(c, rotation)
                        )
                        .Previewing(
                            CadPreview.MakingOne(
                                c,
                                input =>
                                    TextBox(
                                        c,
                                        start,
                                        tall,
                                        c.Session.Ucs.AngleToWorld(input.Number),
                                        TextPoints[justify]
                                    ),
                                true
                            )
                        );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        rotation = c.Input.Number;
                    }

                    c.Remember("text.rotation", rotation);

                    // The angle typed is from the X axis of the UCS, as AutoCAD's: the text keeps it from the world's.
                    angle = c.Session.Ucs.AngleToWorld(rotation);
                }

                if (fixedHeight <= 0.0 && TextPoints[justify] != DxfAttachmentPoint.BaseAlign)
                {
                    SetTextSizeTyped(c, height);
                }
            }

            // Re-read the current text style in case a transparent 'STYLE renamed or switched it at height or rotation.
            style = TextStyle(c);
            record = StyleRecord(c, style);

            // The width, slant and mirroring of the style are the text's own, as AutoCAD's TEXT copies them; no host setting wins.
            double widthFactor = record?.XScale ?? 1.0;
            double oblique = record?.ObliquingAngle ?? 0.0;
            byte flags = record?.FlagBits ?? 0;
            DxfAttachmentPoint justification = TextPoints[justify];

            // A text of an annotative style is drawn at the size its scale gives it on the sheet, as AutoCAD 2021 draws it: the
            // height asked is the paper's, and the record's is that over the annotation scale (2.5 at 1:50 is 125).
            DxfAnnotationScale scale =
                record != null && record.Annotative == DxfAnnotativeStates.True
                    ? CurrentScale(c.Database, c.Space.IsModel)
                    : null;
            double drawn = scale == null ? height : height / scale.Scale;

            // Line after line until an empty one, each a TEXT of its own five thirds of the height below the one before, as DTEXT
            // goes on; the lines of one run are one undo step.
            var down = new GeoVector2(Math.Sin(angle), -Math.Cos(angle)) * (drawn * 5.0 / 3.0);

            // The rotation kept from nought up to a whole turn, as AutoCAD 2021 keeps 30 degrees clockwise as 330.
            angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;
            angle = angle >= 2.0 * Math.PI ? 0.0 : angle;

            DxfEntity Line(string words)
            {
                GeoPoint2 line = at;
                GeoPoint2 end = second;

                {
                    var text = new DxfDBText
                    {
                        Position = P3(line, elevation),
                        Height = drawn,
                        Rotation = angle,
                        TextString = words,
                        WidthFactor = widthFactor,
                    };

                    if (style != null)
                    {
                        text.TextStyleName = style;
                    }

                    if (oblique != 0.0)
                    {
                        text.Oblique = oblique;
                    }

                    if ((flags & 2) != 0)
                    {
                        text.IsMirroredInX = true;
                    }

                    if ((flags & 4) != 0)
                    {
                        text.IsMirroredInY = true;
                    }

                    // Justified other than left: held by its second point, the end of the baseline for one aligned or fitted.
                    if (justification != DxfAttachmentPoint.BaseLeft)
                    {
                        text.Justify = justification;
                        text.AlignmentPoint = P3(
                            justification == DxfAttachmentPoint.BaseAlign || justification == DxfAttachmentPoint.BaseFit
                                ? end
                                : line,
                            elevation
                        );
                    }

                    return CurrentText(c, text);
                }
            }

            while (true)
            {
                // The words typed so far are drawn where the line will stand, as AutoCAD writes them in place.
                CadPrompt asked = CadPrompt
                    .ForString(CadTexts.Get("cmd.draw-text.enter-text"))
                    .AllowingSpaces()
                    .Previewing(
                        CadPreview.MakingOne(c, input => string.IsNullOrEmpty(input.Text) ? null : Line(input.Text))
                    );

                // The lines of TEXT typed on the screen are literal whatever TEXTEVAL says, as AutoCAD 2021 takes them unless TEXT is
                // executed completely from a script or an AutoLISP expression; those of -TEXT and of TEXT run by a script,
                // by AutoLISP or fed by a program are not marked, and are taken as TEXTEVAL says by the rule of Feed (AutoLISP's own command
                // passes a value, which is never evaluated; a whole typed line keeps its text at a prompt that takes spaces).
                bool typedOnScreen =
                    !singleLine && !c.Session.RunsForLisp && !c.Session.IsScriptRunning && !c.Session.IsProgramFeeding;
                yield return typedOnScreen ? asked.TakingTextLiterally().TakingPointAtText() : asked;

                // A click on the drawing starts the next line there, as AutoCAD 2021's: the line before it was ended by the window,
                // which gives its words first, and one with no words is dropped. The justification, height and turn stay.
                if (c.Input.IsPoint)
                {
                    GeoVector2 moved = c.Input.Point - at;
                    at = c.Input.Point;
                    second += moved;
                    elevation = PointElevation(c);
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                {
                    if (singleLine)
                    {
                        c.Remember("text.next", 0.0);
                    }

                    yield break;
                }

                DxfEntity made = Line(c.Input.Text);
                double fittedDrawn = drawn;
                c.Apply(null, s =>
                {
                    s.Append(c.Space, made);

                    if (scale != null)
                    {
                        MakeAnnotative(s.Database, made);
                    }

                    if (made is DxfDBText dbText && !dbText.IsDefaultAlignment)
                    {
                        RealignDbText(s.Document, dbText);

                        if (justification == DxfAttachmentPoint.BaseAlign && dbText.Height > 0.0)
                        {
                            fittedDrawn = dbText.Height;
                        }
                    }
                });

                // AutoCAD 2021: continuing below an Align (72=3) text switches to Left (72=0) at the fitted height and step.
                if (justification == DxfAttachmentPoint.BaseAlign)
                {
                    drawn = fittedDrawn;
                    height = scale == null ? drawn : drawn * scale.Scale;
                    down = new GeoVector2(Math.Sin(angle), -Math.Cos(angle)) * (drawn * 5.0 / 3.0);
                    justify = 0;
                    justification = DxfAttachmentPoint.BaseLeft;
                }

                at += down;
                second += down;
                c.Remember("text.next", 1.0);
                c.Remember("text.next.justify", justify);
                c.Remember("text.next.x", at.X);
                c.Remember("text.next.y", at.Y);
                c.Remember("text.next.z", elevation);
                c.Remember("text.next.x2", second.X);
                c.Remember("text.next.y2", second.Y);
                c.Remember("text.next.height", height);
                c.Remember("text.next.angle", angle);

                // -TEXT, and TEXT run by a routine's command, take the one line and end: no in-place editor opens for a second.
                if (singleLine || c.Session.RunsForLisp)
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// The box TEXT previews while its height and its rotation are asked, as AutoCAD 2021 shows where the text will stand: a
        /// square of the height on the baseline from the point given, turned by the angle; a height of 2.5 at (10, 10) level
        /// gives the square from (10, 10) to (12.5, 12.5). Null for a height of nothing. The square is held at the point as the
        /// justification holds the text: Center has it half to each side, from (8.75, 10) to (11.25, 12.5), Right to the left
        /// of the point, Middle and MC about it, the Top ones below it. A text fitted between two points gives the box as long
        /// as they are apart.
        /// </summary>
        private static DxfPolyline TextBox(
            CadCommandContext c,
            GeoPoint2 at,
            double height,
            double angle,
            DxfAttachmentPoint justification = DxfAttachmentPoint.BaseLeft,
            double span = 0.0
        )
        {
            if (!(height > c.Session.Tolerance.EqualPoint))
            {
                return null;
            }

            double across = 0.0;
            double rise = 0.0;

            switch (justification)
            {
                case DxfAttachmentPoint.BaseCenter:
                case DxfAttachmentPoint.BottomCenter:
                    across = -0.5;
                    break;
                case DxfAttachmentPoint.BaseRight:
                case DxfAttachmentPoint.BottomRight:
                    across = -1.0;
                    break;
                case DxfAttachmentPoint.MiddleLeft:
                    rise = -0.5;
                    break;
                case DxfAttachmentPoint.BaseMid:
                case DxfAttachmentPoint.MiddleCenter:
                    across = -0.5;
                    rise = -0.5;
                    break;
                case DxfAttachmentPoint.MiddleRight:
                    across = -1.0;
                    rise = -0.5;
                    break;
                case DxfAttachmentPoint.TopLeft:
                    rise = -1.0;
                    break;
                case DxfAttachmentPoint.TopCenter:
                    across = -0.5;
                    rise = -1.0;
                    break;
                case DxfAttachmentPoint.TopRight:
                    across = -1.0;
                    rise = -1.0;
                    break;
            }

            var level = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            GeoVector2 along = level * (justification == DxfAttachmentPoint.BaseFit ? span : height);
            GeoVector2 up = new GeoVector2(-level.Y, level.X) * height;

            if (across != 0.0 || rise != 0.0)
            {
                at = at + along * across + up * rise;
            }

            var box = new DxfPolyline();
            GeoPoint2[] corners = { at, at + along, at + along + up, at + up };

            for (int i = 0; i < corners.Length; i++)
            {
                box.AddVertexAt(i, corners[i], 0.0, 0.0, 0.0);
            }

            box.Closed = true;
            return Current(c, box);
        }

        /// <summary>The list "?" gives at a style prompt: "Enter text style(s) to list &lt;*&gt;:" (or "Enter style name(s) to list &lt;*&gt;:" in MTEXT), then each style with its font, height, width factor and obliquing angle.</summary>
        private static IEnumerable<CadPrompt> ListTextStyles(CadCommandContext c, string current, bool mtext = false)
        {
            yield return CadPrompt.ForString(
                mtext
                    ? CadTexts.Get("cmd.draw-text.enter-style-name-s-to-list")
                    : CadTexts.Get("cmd.draw-text.enter-text-style-s-to-list"),
                "*"
            );
            string pattern =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
            ListStyles(c, pattern, current);
        }

        /// <summary>
        /// Gives a text a program made or changed, held by a point other than the start of its baseline, the first point (group 10)
        /// AutoCAD draws it from: AutoCAD does not work that point out again from the alignment point (group 11) when it opens a
        /// file, so a text left with its first point at the point it stands about opens shifted by its width and height. An entity
        /// that is not such a text, an aligned or fitted one, which two points hold, and an attribute of several lines are left as
        /// they are; an aligned or fitted attribute definition is fitted again, to its tag in a space and its default value
        /// in a block. Call it only when something that
        /// drives the start changed (<see cref="StartKey"/>).
        /// </summary>
        internal static void RealignMade(CadDocument document, DxfEntity entity)
        {
            if (
                entity is DxfDBText text
                && (
                    (text is DxfAttributeDefinition && !IsVerticalFit(document, text))
                    || (
                        text.HorizontalMode != DxfTextHorizontalMode.TextAlign
                        && text.HorizontalMode != DxfTextHorizontalMode.TextFit
                    )
                )
                && !IsMultiline(text)
            )
            {
                RealignDbText(document, text);
            }
        }

        /// <summary>
        /// <see cref="RealignIfDriven"/> for a command that changes the words or the look of one object: an aligned or fitted
        /// TEXT it changed is fitted to its two points again (<see cref="RefitSpanned"/>), as AutoCAD 2021 fits it. "Words
        /// here" 5 high aligned over 60 and typed over with a longer line is given a smaller height.
        /// </summary>
        internal static void RefitOrRealignIfDriven(CadDocument document, DxfEntity entity, string keyBefore)
        {
            if (
                entity is DxfDBText words
                && !(words is DxfAttributeDefinition)
                && IsSpanned(words)
                && !string.Equals(StartKey(words), keyBefore, StringComparison.Ordinal)
            )
            {
                RefitSpanned(document, words);
            }
            else
            {
                RealignIfDriven(document, entity, keyBefore);
            }
        }

        /// <summary>
        /// Fits an aligned (its height) or fitted (its width factor) text a program made or changed to the span of its two
        /// points, and turns it along them, as AutoCAD 2021 does at every <c>entmake</c> and <c>entmod</c> (accoreconsole: "iiii"
        /// 10 high in opencad2d.shx, fitted from (7, 3) to (200, 0), is given a width factor of 26.4416 whatever its list says,
        /// and a rotation of 6.2676; written backwards it is turned half round more; its second point takes the elevation of
        /// its first). An attribute definition is fitted by its tag in a space and its default value in a block. A text written backwards or upside down is fitted as one that
        /// is not, and so is one with a vertical mode, which it keeps with its first point (AutoCAD 2021: 72 of 5 and 73 of 2
        /// gives the 26.4416 of 73 of 0). An attribute of several lines, and a vertical SHX text, set to Fit or Aligned, are left as they
        /// are, as are two points that coincide.
        /// </summary>
        internal static void RefitSpanned(CadDocument document, DxfDBText text)
        {
            if (IsMultiline(text) || document.IsVerticalShxText(text))
            {
                return;
            }

            GeoVector3 normal = text.Normal;
            GeoPoint3 first = DxfEntity.WorldToOcs(normal, text.Position);
            GeoPoint3 second = DxfEntity.WorldToOcs(normal, text.AlignmentPoint);
            double dx = second.X - first.X;
            double dy = second.Y - first.Y;

            if (Math.Sqrt((dx * dx) + (dy * dy)) <= 1E-9)
            {
                return;
            }

            if (Math.Abs(second.Z - first.Z) > 1E-9)
            {
                text.AlignmentPoint = DxfEntity.OcsToWorld(normal, new GeoPoint3(second.X, second.Y, first.Z));
            }

            bool backwards = text.IsMirroredInX;
            bool upsideDown = text.IsMirroredInY;
            DxfTextVerticalMode vertical = text.VerticalMode;
            double angle = Math.Atan2(dy, dx) + (backwards ? Math.PI : 0.0);
            text.Rotation = angle < 0.0 ? angle + (2.0 * Math.PI) : angle % (2.0 * Math.PI);

            // The fonts measure no mirrored text, and only one on its baseline is fitted: it is measured as such a text, and
            // gets its flags and its mode back.
            GeoPoint3 start = text.Position;
            text.IsMirroredInX = false;
            text.IsMirroredInY = false;
            text.VerticalMode = DxfTextVerticalMode.TextBase;

            try
            {
                RealignDbText(document, text);
            }
            finally
            {
                text.VerticalMode = vertical;
                text.IsMirroredInX = backwards;
                text.IsMirroredInY = upsideDown;
                text.Position = start;
            }
        }

        /// <summary>
        /// What decides where a text held by another point starts: its words (the tag of an attribute definition, which AutoCAD
        /// aligns by), height, turn, style, width factor, slant, mirror flags and justification. Null for a text left on its baseline
        /// and for any other entity.
        /// </summary>
        internal static string StartKey(DxfEntity entity)
        {
            if (!(entity is DxfDBText text) || text.IsDefaultAlignment)
            {
                return null;
            }

            CultureInfo culture = CultureInfo.InvariantCulture;
            return string.Join(
                "|",
                text.TextString,
                (entity as DxfAttributeDefinition)?.Tag,
                text.Height.ToString("R", culture),
                text.Rotation.ToString("R", culture),
                text.TextStyleName,
                text.WidthFactor.ToString("R", culture),
                text.Oblique.ToString("R", culture),
                ((int)text.Justify).ToString(culture),
                text.IsMirroredInX,
                text.IsMirroredInY
            );
        }

        /// <summary>
        /// As <see cref="RealignIfDriven"/> for a text whose font is not found, which the library's setters leave where it was:
        /// it is placed by its picture, as the TEXT command places it. A measured one is left to them.
        /// </summary>
        internal static void RealignUnmeasured(CadDocument document, DxfDBText text, string keyBefore)
        {
            // A colour or a layer moves no words: nothing is measured for it.
            if (string.Equals(StartKey(text), keyBefore, StringComparison.Ordinal))
            {
                return;
            }

            using (new Lisp.LispActiveX.MeasuringScope(document))
            {
                if (text.IsMeasured)
                {
                    return;
                }
            }

            RealignMade(document, text);
        }

        /// <summary>Gives the text <see cref="RealignMade"/> works out its first point for, when what <see cref="StartKey"/> read before a change has changed.</summary>
        internal static void RealignIfDriven(CadDocument document, DxfEntity entity, string keyBefore)
        {
            if (!string.Equals(StartKey(entity), keyBefore, StringComparison.Ordinal))
            {
                RealignMade(document, entity);
            }
        }

        /// <summary>
        /// Gives a text sent by a program the first point AutoCAD draws it from, where the program left the first point at the point
        /// the text is held by: a program that sent a first point of its own, one read from an AutoCAD drawing, keeps it. A first point at
        /// (0, 0) is not taken for one not sent, since the library does not say whether group 10 was in what was sent and a text can stand there.
        /// </summary>
        internal static void RealignAdded(CadDocument document, DxfEntity entity)
        {
            if (!(entity is DxfDBText text) || text.IsDefaultAlignment)
            {
                return;
            }

            GeoPoint3 first = text.Position;
            GeoPoint3 held = text.AlignmentPoint;

            if (Math.Abs(first.X - held.X) < 1E-9 && Math.Abs(first.Y - held.Y) < 1E-9)
            {
                RealignMade(document, text);
            }
        }

        private static bool IsMultiline(DxfDBText text) =>
            (text is DxfAttributeReference reference && reference.IsMTextAttribute)
            || (text is DxfAttributeDefinition definition && definition.IsMTextAttributeDefinition);

        internal static void RealignDbText(CadDocument document, DxfDBText text)
        {
            if (document == null || text == null || text.IsDefaultAlignment)
            {
                return;
            }

            DxfTextHorizontalMode horizontal = text.HorizontalMode;
            bool twoPoints =
                horizontal == DxfTextHorizontalMode.TextAlign || horizontal == DxfTextHorizontalMode.TextFit;
            bool measured;

            using (new Lisp.LispActiveX.MeasuringScope(document))
            {
                measured = text.IsMeasured;
                Realign(document, text);
            }

            if (twoPoints)
            {
                // Where the fonts do not measure it, and where it is a vertical SHX set to Fit, which the library does not fit.
                if (!measured || IsVerticalFit(document, text))
                {
                    GeoPoint3 p1 = text.Position;
                    GeoPoint3 p2 = text.AlignmentPoint;
                    double span = Math.Sqrt(((p2.X - p1.X) * (p2.X - p1.X)) + ((p2.Y - p1.Y) * (p2.Y - p1.Y)));
                    double width = document.IsVerticalShxText(text)
                        ? (FrameOf(document, text)?.Width ?? 0.0)
                        : new DisplayBuilder(document.Database, document).WidthOf(text);

                    if (span > 1E-9 && width > 1E-9)
                    {
                        double factor = span / width;

                        if (horizontal == DxfTextHorizontalMode.TextAlign)
                        {
                            text.Height *= factor;
                        }
                        else
                        {
                            text.WidthFactor *= factor;
                        }
                    }
                }

                return;
            }

            if (!measured && TryMeasuredStart(document, text, out GeoPoint3 start))
            {
                // The drawing's fonts do not measure it (none are set, or it is written backwards or upside down): as the picture is.
                text.Position = start;
                PlaceAtEveryScale(document, text);
            }
        }

        /// <summary>
        /// A vertical SHX text set to Fit, which the library does not fit: the app works its width factor out once, when it is
        /// made or justified, for its column is no shorter for it and a second fit would multiply it again.
        /// </summary>
        private static bool IsVerticalFit(CadDocument document, DxfDBText text) =>
            text.HorizontalMode == DxfTextHorizontalMode.TextFit && document.IsVerticalShxText(text);

        /// <summary>
        /// Places or fits a text where the fonts lent to its drawing measure it. The library takes the words of an attribute
        /// definition by where it stands: its tag in a space, its default value in a block.
        /// </summary>
        internal static void Realign(CadDocument document, DxfDBText text)
        {
            double height = text.Height;
            double widthFactor = text.WidthFactor;
            text.Realign();

            if (!(text is DxfAttributeDefinition))
            {
                return;
            }

            // A fit of what is fitted already comes out a last digit off: the numbers a definition had are kept, put back
            // with no fonts, with which each would be worked out again.
            using (document.Database.BorrowFonts(string.Empty))
            {
                if (Math.Abs(text.Height - height) <= 1E-9 * height)
                {
                    text.Height = height;
                }

                if (Math.Abs(text.WidthFactor - widthFactor) <= 1E-9 * widthFactor)
                {
                    text.WidthFactor = widthFactor;
                }
            }
        }

        /// <summary>
        /// Where the baseline of a text starts, as the drawing draws its words where its fonts do not measure them (none are set, or
        /// the text is written backwards or upside down): the text and a copy of it left on its baseline are drawn, and the start is
        /// the point the copy would stand at for its words to fill the box the held words fill, the copy being the same picture moved.
        /// An attribute definition is drawn by its tag. Only the pictures are made: no display list, no event, nothing told to the
        /// drawing. False where nothing is drawn. A text in a tilted plane, or seen from below, is drawn lying flat in the axes of
        /// its plane, where its turn is measured, and the point found there taken back into the world.
        /// </summary>
        internal static bool TryMeasuredStart(CadDocument document, DxfDBText text, out GeoPoint3 start)
        {
            start = text.Position;

            if (!document.Database.TextStyleTable.Has(text.TextStyleName))
            {
                return false;
            }

            GeoVector3 normal = text.Normal;
            double slight = GeometryHelper.Tolerance.Default.EqualVector;

            if (!(normal.Z > 0.0 && Math.Abs(normal.X) <= slight && Math.Abs(normal.Y) <= slight))
            {
                // Its numbers in its own plane are kept by the normal given.
                DxfDBText flat = (DxfDBText)text.Clone();
                flat.Item.CopiedContexts = null;
                flat.Normal = new GeoVector3(0.0, 0.0, 1.0);

                if (!TryMeasuredStart(document, flat, out GeoPoint3 on))
                {
                    return false;
                }

                GeoVector3 world = new DxfOcsTransform.Axes(normal).ToWorld(new GeoVector3(on.X, on.Y, on.Z));
                start = new GeoPoint3(world.X, world.Y, world.Z);
                return true;
            }

            DxfDBText held = (DxfDBText)CadDefinitionWords.Shown(text).Clone();

            // The words as the text holds them: an annotative text would draw those of the context of the current scale.
            held.Item.CopiedContexts = null;

            // One line written upright, left to right or backwards: the first line's capitals reach up to the height, so the baseline is
            // that far below the top of the frame of its words, and it starts at the end of the frame its first letter stands at.
            if (!text.IsMirroredInY)
            {
                foreach (DisplayItem2 item in document.BuildLoose(held))
                {
                    if (item is DisplayText2 words && words.Parts == null && !words.IsVertical && words.LineCount == 1)
                    {
                        DisplayText2 measured = CadSpatialIndex.Measured(words);
                        CadTextFrame frame = CadTextFrame.Of(measured);

                        if (frame.IsUsable)
                        {
                            double along = text.IsMirroredInX ? frame.X1 : frame.X0;
                            double baseline = frame.Y1 - measured.Height;
                            start = new GeoPoint3(
                                frame.X + along * frame.Cos - baseline * frame.Sin,
                                frame.Y + along * frame.Sin + baseline * frame.Cos,
                                text.Position.Z
                            );
                            return true;
                        }
                    }
                }
            }

            // Upside down, stacked down a column or in several lines: the same words left on their baseline at the first point are drawn
            // too, and the first point is where that copy would stand for its words to fill the box the held words fill.
            DxfDBText left = (DxfDBText)held.Clone();
            left.Justify = DxfAttachmentPoint.BaseLeft;
            left.Position = text.Position;

            if (!TryBoxOf(document, held, out DisplayBox heldBox) || !TryBoxOf(document, left, out DisplayBox leftBox))
            {
                return false;
            }

            start = new GeoPoint3(
                text.Position.X + heldBox.MinX - leftBox.MinX,
                text.Position.Y + heldBox.MinY - leftBox.MinY,
                text.Position.Z
            );
            return true;
        }

        /// <summary>The box the picture of a text in no drawing fills, as <see cref="CadMeasure"/> measures its words; false where nothing is drawn.</summary>
        private static bool TryBoxOf(CadDocument document, DxfDBText text, out DisplayBox box)
        {
            box = DisplayBox.Empty;

            foreach (DisplayItem2 item in document.BuildLoose(text))
            {
                DisplayBox drawn = item is DisplayText2 words
                    ? (words.Parts != null ? words.VisibleBounds : CadSpatialIndex.Measured(words).VisibleBounds)
                    : item.VisibleBounds;

                if (!drawn.IsEmpty)
                {
                    box = box.IsEmpty ? drawn : box.Add(drawn.MinX, drawn.MinY).Add(drawn.MaxX, drawn.MaxY);
                }
            }

            return !box.IsEmpty;
        }

        /// <summary>
        /// Sets <c>$TEXTSTYLE</c> to <paramref name="set"/> (the table's own spelling) when it differs from the stored
        /// <c>$TEXTSTYLE</c> header variable (repairing a dangling header name absent from the style table) or from
        /// <see cref="CadTextStyleEditor.Current"/> when the file has no <c>$TEXTSTYLE</c> variable (skipping the setter
        /// on headerless drawings whose table spells Standard as <c>STANDARD</c>).
        /// </summary>
        private static void SetTextStyleTyped(CadCommandContext c, string set)
        {
            string old =
                c.Database.GetHeader("$TEXTSTYLE") != null
                    ? c.Database.Textstyle
                    : CadTextStyleEditor.Current(c.Database);

            if (!string.Equals(set, old, StringComparison.Ordinal))
            {
                c.Apply(
                    new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$TEXTSTYLE", old, set) },
                    s => s.Database.Textstyle = set
                );
            }
        }

        /// <summary>
        /// The Style option of TEXT and MTEXT: "Enter style name or [?]", a style of the drawing made current (TEXTSTYLE), ? listing
        /// them; an unknown name is reported and asked again, matching AutoCAD 2021 ("Invalid style name" for MTEXT, looping after
        /// ? too; "Cannot find text style \"...\"." for TEXT). When <paramref name="onChosen"/> is supplied, the chosen style is
        /// passed back so MTEXT can apply <c>TEXTSTYLE</c> after <c>TEXTSIZE</c> on commit, as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> AskTextStyle(
            CadCommandContext c,
            bool mtext = false,
            string currentOverride = null,
            Action<string> onChosen = null
        )
        {
            string current = currentOverride ?? TextStyle(c) ?? "Standard";

            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.draw-text.enter-style-name-or"), new[] { "?" }, current)
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in ListTextStyles(c, current, mtext))
                    {
                        yield return prompt;
                    }

                    if (mtext)
                    {
                        continue;
                    }

                    yield break;
                }

                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : current;

                // A name with a | is not typed (AutoCAD 2021), but the current one is taken as it stands.
                if (IsOfReference(typed) && !string.Equals(typed, current, StringComparison.OrdinalIgnoreCase))
                {
                    c.Write(CadTexts.Get("cmd.draw-text.invalid-text-style-name"));
                    continue;
                }

                if (!c.Database.TextStyleTable.Has(typed))
                {
                    c.Write(
                        mtext
                            ? CadTexts.Get("cmd.draw-text.invalid-style-name")
                            : CadTexts.Format("cmd.common.text-style-not-found", typed)
                    );
                    continue;
                }

                string set = c.Database.TextStyleTable[typed].Name;

                if (onChosen != null)
                {
                    onChosen(set);
                }
                else
                {
                    SetTextStyleTyped(c, set);
                }

                yield break;
            }
        }

        /// <summary>Whether a text style record is annotative.</summary>
        private static bool IsAnnotativeStyle(DxfTextStyleTableRecord record) =>
            record != null && record.Annotative == DxfAnnotativeStates.True;

        /// <summary>
        /// The height shown in the "Current text style:" header of TEXT, MTEXT/-MTEXT and -ATTDEF: for an annotative style,
        /// the model height (paper height over the space's current annotation scale); otherwise the raw height.
        /// </summary>
        private static double DisplayedTextHeight(
            CadCommandContext c,
            DxfTextStyleTableRecord record,
            double paperHeight
        )
        {
            if (!IsAnnotativeStyle(record))
            {
                return paperHeight;
            }

            DxfAnnotationScale scale = CurrentScale(c.Database, c.Space.IsModel);
            return scale != null && scale.Scale > 0.0 ? paperHeight / scale.Scale : paperHeight;
        }

        /// <summary>
        /// The height prompt text for TEXT, MTEXT/-MTEXT and -ATTDEF: "Specify paper height" when the chosen text style is
        /// annotative, else "Specify height" (matching AutoCAD 2021).
        /// </summary>
        private static string TextHeightPrompt(DxfTextStyleTableRecord record) =>
            IsAnnotativeStyle(record)
                ? CadTexts.Get("cmd.draw-text.specify-paper-height")
                : CadTexts.Get("cmd.draw-text.specify-height");

        private static IEnumerable<CadPrompt> MText(CadCommandContext c) => MTextBody(c, false);

        /// <summary>
        /// MTEXT and -MTEXT: the same corners and options; MTEXT has the words written in the editor over the box, -MTEXT asks
        /// them on the command line, "MText:" a line at a time until a blank one, the lines made paragraphs of one text.
        /// </summary>
        private static IEnumerable<CadPrompt> MTextBody(CadCommandContext c, bool onCommandLine)
        {
            string style = TextStyle(c);
            DxfTextStyleTableRecord record = StyleRecord(c, style);
            double height = record != null && record.TextSize > 0.0 ? record.TextSize : TextSize(c);
            c.Write(
                CadTexts.Format(
                    "cmd.draw-text.current-text-style-mtext",
                    style ?? "Standard",
                    Length(c, DisplayedTextHeight(c, record, height)),
                    IsAnnotativeStyle(record) ? "Yes" : "No"
                )
            );
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner")).RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 a = c.Input.Point;
            double elevation = PointElevation(c);
            CadUcs ucs = c.Session.Ucs;
            var box = new MTextBox(
                style,
                height,
                (int)c.Remembered(TSpaceTypeKey, 1.0) == 2 ? "Exactly" : "At least", // not translated: a keyword
                c.Remembered(TSpaceFacKey, 1.0)
            );

            foreach (CadPrompt prompt in AskMTextBox(c, a, allowColumns: true, box))
            {
                yield return prompt;
            }

            if (!box.Accepted)
            {
                yield break;
            }

            // Re-read the current text style in case a transparent 'STYLE renamed or switched it while waiting for corners,
            // unless Style was picked explicitly inside MTEXT (applied after TEXTSIZE on commit, as AutoCAD 2021 does).
            style = box.StyleChosen ? box.Style : TextStyle(c);
            record = StyleRecord(c, style);
            height = box.Height;
            double rotation = box.Rotation;
            double turn = box.Turn;
            double boxWidth = box.BoxWidth;
            GeoPoint2 corner = box.Corner;
            GeoPoint2 location = box.Location;
            int place = box.Place;
            DxfAttachmentPoint attachment = box.Attachment;
            string spacing = box.Spacing;
            double factor = box.Factor;
            DxfColumnType columns = box.Columns;
            double columnWidth = box.ColumnWidth;
            double gutter = box.Gutter;
            int count = box.Count;
            double columnHeight = box.ColumnHeight;

            // The window writes the words in the MTEXT editor over the box; the command line takes them typed.
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                null,
                string.Empty,
                corner,
                height,
                ucs.IsWorld && rotation == 0.0 ? 0.0 : turn,
                boxWidth,
                style,
                place + 1
            );

            // The editor opens with the columns the Columns option gave, and what it makes of them is written.
            if (columns != DxfColumnType.NoColumns && count <= 100)
            {
                edit.Frame = CadMTextFrame
                    .Of(boxWidth, columnHeight)
                    .WithColumns(
                        columns,
                        columnWidth,
                        gutter,
                        columns == DxfColumnType.StaticColumns ? count : 1,
                        true
                    );
            }

            string words;

            if (onCommandLine)
            {
                // A blank line ends the words; with none typed AutoCAD 2021 makes an MTEXT of no words, as it did here.
                var lines = new List<string>();

                while (true)
                {
                    yield return CadPrompt.ForString("MText").AllowingSpaces(); // not translated: the command's name, as -MTEXT asks

                    if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                    {
                        break;
                    }

                    lines.Add(c.Input.Text);
                }

                words = string.Join("\\P", lines);
            }
            else
            {
                yield return CadPrompt.ForInPlaceEdit(CadTexts.Get("cmd.draw-text.enter-text"), edit);

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                {
                    yield break;
                }

                words = c.Input.Text;
            }

            SetTextSizeTyped(c, height);

            if (box.StyleChosen)
            {
                SetTextStyleTyped(c, style);
            }
            string styleName = style;
            DxfLineSpacingStyle lineSpacing =
                spacing == "Exactly" ? DxfLineSpacingStyle.Exactly : DxfLineSpacingStyle.AtLeast;
            string refused = null;

            // The words of an annotative style are the height of the sheet's paper over the annotation scale, as AutoCAD 2021
            // draws them; the box is as it was picked.
            DxfAnnotationScale scale =
                edit.NewAnnotative ?? (record != null && record.Annotative == DxfAnnotativeStates.True)
                    ? CurrentScale(c.Database, c.Space.IsModel)
                    : null;
            LeaveOutARefusedMask(c, false, edit);
            c.Apply(null, s =>
            {
                var text = new DxfMText
                {
                    Location = P3(location, elevation),
                    TextHeight = scale == null ? height : height / scale.Scale,
                    Width = boxWidth,
                    Attachment = attachment,
                    FlowDirection = DxfFlowDirection.ByStyle,
                    Contents = words,
                };

                if (!ucs.IsWorld || rotation != 0.0)
                {
                    text.Rotation = turn;
                }

                if (styleName != null)
                {
                    text.TextStyleName = styleName;
                }

                if (lineSpacing != DxfLineSpacingStyle.AtLeast)
                {
                    text.LineSpacingStyle = lineSpacing;
                }

                if (factor != 1.0)
                {
                    text.LineSpacingFactor = factor;
                }

                ApplyBox(text, edit);
                s.Append(c.Space, CurrentText(c, text));

                // The words the editor gave hold fields where it inserted one: evaluated and written with their FIELD objects.
                if (words.Contains("%<\\"))
                {
                    CadFields.Set(text, words, FieldContext(c.Session, CadFieldContexts.Demand));
                }

                if (scale != null)
                {
                    MakeAnnotative(s.Database, text);
                }

                if (edit.NewFrame == null && edit.Frame == null && columns == DxfColumnType.StaticColumns)
                {
                    // More static columns than the editor takes, as the Columns option gave them.
                    try
                    {
                        text.SetStaticColumns(columnWidth, gutter, count);
                        text.Height = columnHeight;
                    }
                    catch (InvalidOperationException exception)
                    {
                        refused = exception.Message;
                    }
                }
                else
                {
                    // The height and columns given in the editor, or those it opened with, once the MTEXT is in the drawing.
                    refused = ApplyFrame(text, edit);
                }

                if (text.ColumnType == DxfColumnType.DynamicColumns && text.ColumnWidth > 0.0)
                {
                    CadMTextLayout laid = s.Document.LayoutOf(text);
                    int actualColumns = Math.Max(1, laid.ColumnCount);
                    text.Width = actualColumns * text.ColumnWidth + (actualColumns - 1) * text.ColumnGutterWidth;
                }
            });

            if (refused != null)
            {
                c.Write(refused);
            }
        }

        /// <summary>Keeps the line spacing of MTEXT for the next one: its type (TSPACETYPE) and its factor of the height (TSPACEFAC).</summary>
        private static void RememberSpacing(CadCommandContext c, bool exactly, double factor)
        {
            c.Remember(TSpaceTypeKey, exactly ? 2.0 : 1.0);
            c.Remember(TSpaceFacKey, factor);
        }

        /// <summary>The box and options collected by <see cref="AskMTextBox"/> for MTEXT and multiline -ATTDEF.</summary>
        private sealed class MTextBox
        {
            public MTextBox(string style, double height, string spacing, double factor)
            {
                Style = style;
                Height = height;
                Spacing = spacing;
                Factor = factor;
            }

            public string Style { get; set; }

            public bool StyleChosen { get; set; }

            public double Height { get; set; }

            public string Spacing { get; set; }

            public double Factor { get; set; }

            public double Rotation { get; set; }

            public double Turn { get; set; }

            public double BoxWidth { get; set; }

            public GeoPoint2 Corner { get; set; }

            public GeoPoint2 Location { get; set; }

            public int Place { get; set; }

            public DxfAttachmentPoint Attachment { get; set; } = DxfAttachmentPoint.TopLeft;

            public DxfColumnType Columns { get; set; } = DxfColumnType.NoColumns;

            public double ColumnWidth { get; set; }

            public double Gutter { get; set; }

            public int Count { get; set; }

            public double ColumnHeight { get; set; }

            public bool Accepted { get; set; }
        }

        /// <summary>
        /// What MTEXT draws while the opposite corner is asked: the frame from <paramref name="a"/> to the cursor turned by
        /// <paramref name="angle"/> in the UCS; the letters "abc" of the style and height the text will have, held where the
        /// justification holds the words; and an arrow the way the lines will follow one another, down from a top
        /// justification, up from a bottom one and both ways from a middle one. A box 40 by 20 dragged down and right from
        /// (0, 0) with TL and a height of 2.5 has "abc" in its top left corner and the arrow pointing down in its middle.
        /// </summary>
        private static IEnumerable<DxfEntity> MTextBoxPreview(
            CadCommandContext c,
            MTextBox box,
            GeoPoint2 a,
            GeoPoint2 cursor,
            double angle,
            string justified
        )
        {
            CadUcs ucs = c.Session.Ucs;
            GeoPoint2 from = ucs.ToUcs(a);
            GeoVector2 way = ucs.ToUcs(cursor) - from;
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            var up = new GeoVector2(-along.Y, along.X);
            double w = way.X * along.X + way.Y * along.Y;
            double h = way.X * up.X + way.Y * up.Y;

            // A point of the frame, from its corner along the text and up across it.
            GeoPoint2 At(double x, double y) => ucs.ToWorld(from + along * x + up * y);

            var frame = new DxfPolyline();
            frame.AddVertexAt(0, At(0.0, 0.0), 0.0, 0.0, 0.0);
            frame.AddVertexAt(1, At(w, 0.0), 0.0, 0.0, 0.0);
            frame.AddVertexAt(2, At(w, h), 0.0, 0.0, 0.0);
            frame.AddVertexAt(3, At(0.0, h), 0.0, 0.0, 0.0);
            frame.Closed = true;
            var made = new List<DxfEntity> { Current(c, frame) };
            double tolerance = c.Session.Tolerance.EqualPoint;

            if (Math.Abs(w) <= tolerance || Math.Abs(h) <= tolerance || !(box.Height > 0.0))
            {
                return made;
            }

            int place = Math.Max(0, Array.IndexOf(MTextJustifications, justified));
            int row = place / 3;
            double left = Math.Min(0.0, w);
            double bottom = Math.Min(0.0, h);
            double width = Math.Abs(w);
            double height = Math.Abs(h);
            DxfTextStyleTableRecord record = StyleRecord(c, box.Style);
            DxfAnnotationScale scale =
                record != null && record.Annotative == DxfAnnotativeStates.True
                    ? CurrentScale(c.Database, c.Space.IsModel)
                    : null;
            double letters = scale == null ? box.Height : box.Height / scale.Scale;
            var sample = new DxfMText
            {
                Location = P3(At(left + width * (place % 3) / 2.0, bottom + height * (2 - row) / 2.0), 0.0),
                TextHeight = letters,
                Attachment = (DxfAttachmentPoint)(place + 1),
                Rotation = Math.Atan2(At(1.0, 0.0).Y - At(0.0, 0.0).Y, At(1.0, 0.0).X - At(0.0, 0.0).X),
                Contents = "abc",
            };

            if (box.Style != null)
            {
                sample.TextStyleName = box.Style;
            }

            made.Add(Current(c, sample));

            // The arrow, in the middle of the frame's width: a shaft with a head at the end the lines go to.
            double middle = left + width / 2.0;
            double shaft = Math.Min(height / 2.0, 3.0 * letters);
            double head = Math.Min(shaft / 3.0, width / 4.0);
            // Its lower end: an eighth of the height off the far side, or about the middle.
            double low =
                row == 0 ? bottom + height / 8.0
                : row == 2 ? bottom + height * 7.0 / 8.0 - shaft
                : bottom + (height - shaft) / 2.0;

            void Stroke(double x0, double y0, double x1, double y1) =>
                made.Add(Current(c, new DxfLine(P3(At(x0, y0), 0.0), P3(At(x1, y1), 0.0))));

            void Head(double tip, double back)
            {
                Stroke(middle, tip, middle - head / 2.0, tip + back);
                Stroke(middle, tip, middle + head / 2.0, tip + back);
            }

            Stroke(middle, low, middle, low + shaft);

            if (row != 2)
            {
                Head(low, head);
            }

            if (row != 0)
            {
                Head(low + shaft, -head);
            }

            return made;
        }

        /// <summary>
        /// Asks the opposite corner and MTEXT options ("Height", "Justify", "Line spacing", "Rotation", "Style", "Width",
        /// and optionally "Columns") starting from <paramref name="a"/>, filling <paramref name="box"/> with the resulting
        /// box geometry and settings. Shared by MTEXT and multiline -ATTDEF.
        /// </summary>
        private static IEnumerable<CadPrompt> AskMTextBox(
            CadCommandContext c,
            GeoPoint2 a,
            bool allowColumns,
            MTextBox box
        )
        {
            CadUcs ucs = c.Session.Ucs;
            string attach = "TL";
            double? width = null;
            string[] options = allowColumns
                ? new[] { "Height", "Justify", "Line spacing", "Rotation", "Style", "Width", "Columns" } // not translated: a keyword
                : new[] { "Height", "Justify", "Line spacing", "Rotation", "Style", "Width" }; // not translated: a keyword

            while (true)
            {
                // The frame of the text the opposite corner at the cursor would give, square to the text's rotation in the UCS,
                // as AutoCAD 2021 draws it while the corner is asked, with sample letters in it and the way the text will flow.
                double framed = box.Rotation;
                string justified = attach;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), a, options)
                    .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"))
                    .Previewing(
                        CadPreview.Making(c, input => MTextBoxPreview(c, box, a, input.Point, framed, justified))
                    );

                if (c.Input.IsNone)
                {
                    c.Write(CadTexts.Get("cmd.common.2d-point-or-option"));
                    continue;
                }

                if (c.Input.Is("Height") || c.Input.Is("Style"))
                {
                    box.Spacing = "At least"; // not translated: a value written into the drawing
                    box.Factor = 1.0;

                    if (allowColumns)
                    {
                        RememberSpacing(c, false, box.Factor);
                    }
                }

                if (c.Input.Is("Height"))
                {
                    DxfTextStyleTableRecord boxRecord = StyleRecord(c, box.Style);
                    yield return CadPrompt
                        .ForDistance(TextHeightPrompt(boxRecord), a, null, Length(c, box.Height))
                        .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                        .PositiveOnly();

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        box.Height = c.Input.Number;
                    }
                }
                else if (c.Input.Is("Justify"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.draw-text.enter-justification"),
                        MTextJustifications,
                        attach
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        attach = c.Input.Text;
                    }
                }
                else if (c.Input.Is("Line spacing"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.draw-text.enter-line-spacing-type"),
                        new[] { "At least", "Exactly" },
                        box.Spacing
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        box.Spacing = c.Input.Text;
                    }

                    // A number with an x after it is a factor of the spacing of the height; one without is the distance between lines.
                    double unit = box.Height * 5.0 / 3.0;
                    string rangeMessage = CadTexts.Format(
                        "cmd.draw-text.please-specify-a-line-spacing-value",
                        Length(c, 0.25 * unit),
                        Length(c, 4.0 * unit)
                    );

                    while (true)
                    {
                        yield return CadPrompt.ForString(
                            CadTexts.Get("cmd.draw-text.enter-line-spacing-factor-or-distance"),
                            Number(box.Factor) + "x"
                        );

                        if (c.Input.IsNone || (c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length == 0))
                        {
                            break;
                        }

                        if (c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string typed = c.Input.Text.Trim();
                        bool times = typed.EndsWith("x", StringComparison.OrdinalIgnoreCase);

                        if (
                            double.TryParse(
                                times ? typed.Substring(0, typed.Length - 1) : typed,
                                NumberStyles.Float,
                                CultureInfo.InvariantCulture,
                                out double value
                            )
                            && !double.IsNaN(value)
                            && !double.IsInfinity(value)
                        )
                        {
                            if (value < 0.0)
                            {
                                c.Write(CadTexts.Get("cmd.common.value-positive"));
                                continue;
                            }

                            double asked = times ? value : value / unit;

                            if (asked < 0.25 - 1E-9 || asked > 4.0 + 1E-9)
                            {
                                c.Write(rangeMessage);
                                continue;
                            }

                            box.Factor = Math.Max(0.25, Math.Min(4.0, asked));
                            break;
                        }

                        c.Write(rangeMessage);
                    }

                    if (allowColumns)
                    {
                        RememberSpacing(c, box.Spacing == "Exactly", box.Factor);
                    }
                }
                else if (c.Input.Is("Rotation"))
                {
                    yield return CadPrompt.ForAngle(
                        CadTexts.Get("cmd.common.specify-rotation-angle"),
                        a,
                        null,
                        Counted(c, box.Rotation)
                    );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        box.Rotation = c.Input.Number;
                    }
                }
                else if (c.Input.Is("Style"))
                {
                    foreach (
                        CadPrompt prompt in AskTextStyle(c, mtext: true, currentOverride: box.Style, onChosen: chosen =>
                        {
                            box.Style = chosen;
                            box.StyleChosen = true;
                        })
                    )
                    {
                        yield return prompt;
                    }

                    // AutoCAD 2021: choosing Style resets height to the style's fixed height (or TEXTSIZE when 0).
                    box.Height = AttributeHeight(c, box.Style);
                }
                else if (c.Input.Is("Width"))
                {
                    yield return CadPrompt
                        .ForDistance(CadTexts.Get("cmd.draw-text.specify-width"), a)
                        .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                        .RefusingNumbers(4);

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        yield break;
                    }

                    width = c.Input.Number;
                    break;
                }
                else if (allowColumns && c.Input.Is("Columns"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.draw-text.enter-column-type"),
                        new[] { "Dynamic", "Static", "No columns" },
                        "Dynamic"
                    );

                    if (c.Input.Is("No columns"))
                    {
                        box.Columns = DxfColumnType.NoColumns;
                        continue;
                    }

                    bool fixedCount = c.Input.Is("Static");

                    if (!fixedCount && !c.Input.Is("Dynamic"))
                    {
                        yield break;
                    }

                    // AutoCAD offers sizes of the height: 80 times it across all, 30 a column, 5 a gutter and 10 high.
                    double total = 80.0 * box.Height;
                    box.Count = 2;
                    box.ColumnWidth = 30.0 * box.Height;
                    box.Gutter = 5.0 * box.Height;
                    box.ColumnHeight = 10.0 * box.Height;

                    if (fixedCount)
                    {
                        yield return CadPrompt
                            .ForDistance(CadTexts.Get("cmd.draw-text.specify-total-width"), a, null, Length(c, total))
                            .Refusing(CadTexts.Get("cmd.common.requires-numeric-value"))
                            .PositiveOnly();
                        total = c.Input.Kind == CadInputKind.Number ? c.Input.Number : total;

                        while (true)
                        {
                            yield return CadPrompt
                                .ForInteger(CadTexts.Get("cmd.draw-text.specify-number-of-columns"), null, "2")
                                .Refusing(string.Empty);

                            if (c.Input.Kind == CadInputKind.Number)
                            {
                                if (c.Input.Number < 1.0)
                                {
                                    continue;
                                }

                                box.Count = (int)c.Input.Number;
                                break;
                            }

                            if (c.Input.IsNone)
                            {
                                break;
                            }

                            yield break;
                        }
                    }
                    else
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.draw-text.specify-column-width"),
                                a,
                                null,
                                Length(c, box.ColumnWidth)
                            )
                            .Refusing(CadTexts.Get("cmd.common.requires-numeric-value"))
                            .PositiveOnly();
                        box.ColumnWidth = c.Input.Kind == CadInputKind.Number ? c.Input.Number : box.ColumnWidth;
                    }

                    yield return CadPrompt
                        .ForDistance(CadTexts.Get("cmd.draw-text.specify-gutter-width"), a, null, Length(c, box.Gutter))
                        .Refusing(CadTexts.Get("cmd.common.requires-numeric-value"))
                        .RefusingNumbers(4);
                    box.Gutter = c.Input.Kind == CadInputKind.Number ? c.Input.Number : box.Gutter;
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.draw-text.specify-column-height"),
                            a,
                            null,
                            Length(c, box.ColumnHeight)
                        )
                        .Refusing(CadTexts.Get("cmd.common.requires-numeric-value"))
                        .PositiveOnly();
                    box.ColumnHeight = c.Input.Kind == CadInputKind.Number ? c.Input.Number : box.ColumnHeight;

                    if (fixedCount)
                    {
                        // The columns share the total width with the gutters between them.
                        box.ColumnWidth = (total - box.Gutter * (box.Count - 1)) / box.Count;

                        if (box.ColumnWidth <= 0.0)
                        {
                            c.Write(CadTexts.Get("cmd.draw-text.invalid-the-gutters-take-the-whole"));
                            yield break;
                        }
                    }

                    box.Columns = fixedCount ? DxfColumnType.StaticColumns : DxfColumnType.DynamicColumns;
                    width = fixedCount ? box.Count * box.ColumnWidth + (box.Count - 1) * box.Gutter : box.ColumnWidth;
                    break;
                }
                else
                {
                    break;
                }
            }

            if (!width.HasValue && !c.Input.IsPoint)
            {
                yield break;
            }

            // The box lies along the text's rotation in the UCS, as the frame previewed and as AutoCAD 2021 measures it: corners
            // picked 30 across and 20 down with a rotation of 30 degrees give a box 15.98 wide. The MTEXT stands at the point of
            // the box its justification names.
            box.Turn = ucs.AngleToWorld(box.Rotation);
            GeoPoint2 ua = ucs.ToUcs(a);
            GeoVector2 diagonal = width.HasValue ? new GeoVector2(0.0, 0.0) : ucs.ToUcs(c.Input.Point) - ua;
            var way = new GeoVector2(Math.Cos(box.Rotation), Math.Sin(box.Rotation));
            var upward = new GeoVector2(-way.Y, way.X);
            double across = diagonal.X * way.X + diagonal.Y * way.Y;
            double rise = diagonal.X * upward.X + diagonal.Y * upward.Y;
            box.BoxWidth = width ?? Math.Abs(across);
            double left = Math.Min(0.0, across);
            double top = Math.Max(0.0, rise);
            double bottom = Math.Min(0.0, rise);
            box.Place = Array.IndexOf(MTextJustifications, attach);
            double x = width.HasValue ? 0.0 : left + box.BoxWidth * (box.Place % 3) / 2.0;
            double y = width.HasValue ? 0.0 : top - (top - bottom) * (box.Place / 3) / 2.0;
            box.Corner = ucs.ToWorld(ua + way * left + upward * top);
            box.Location = ucs.ToWorld(ua + way * x + upward * y);
            box.Attachment = (DxfAttachmentPoint)(box.Place + 1);
            box.Accepted = true;
        }
    }
}
