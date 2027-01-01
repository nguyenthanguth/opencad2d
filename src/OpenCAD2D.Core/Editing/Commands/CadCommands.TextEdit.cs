using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// TEXTEDIT (ED, DDEDIT, MLEADERCONTENTEDIT; a double click on a text) and MTEDIT, as AutoCAD 2021's: a TEXT or a dimension's
    /// text edited in a box over it on the canvas, an MTEXT and the words of a multileader in the MTEXT editor, each through a
    /// prompt the window answers from its editor
    /// (<see cref="CadPrompt.InPlace"/>), a TOLERANCE in the Geometric Tolerance dialog filled from its words. TEXTEDIT asks for the next object until Enter on nothing, unless its Mode is Single;
    /// each text changed is one undo step, which its Undo takes back; a text on a locked layer is refused, "The object is on
    /// a locked layer.", and the next asked for. An attribute definition's tag, prompt and default are edited in the Edit
    /// Attribute Definition dialog, or asked on the command line where no dialog may show (a routine, a script, a program,
    /// FILEDIA or CMDDIA 0, no window). The attributes of a block are edited in Properties.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> TextEdit(CadCommandContext c) => Editing(c, false);

        private static IEnumerable<CadPrompt> MTextEdit(CadCommandContext c) => Editing(c, true);

        private static IEnumerable<CadPrompt> Editing(CadCommandContext c, bool mtextOnly)
        {
            bool single = mtextOnly || c.Remembered(TextEditModeKey, 0.0) != 0.0;

            if (!mtextOnly)
            {
                c.Write(CadTexts.Format("cmd.text-edit.current-settings-edit-mode", single ? "Single" : "Multiple"));
            }

            int made = 0;

            while (true)
            {
                if (mtextOnly)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.text-edit.select-an-mtext-object"));
                }
                else
                {
                    foreach (
                        CadPrompt asked in c.SelectOneFirst(
                            CadPrompt
                                .ForEntity(
                                    CadTexts.Get("cmd.text-edit.select-an-annotation-object"),
                                    single ? new[] { "Mode" } : new[] { "Undo", "Mode" }
                                )
                                .Expecting(single ? "Last/Mode]:" : "Last/Undo")
                        )
                    )
                    {
                        yield return asked;
                    }
                }

                if (c.Input.Is("Undo"))
                {
                    c.Session.CancelGroup();

                    if (made > 0 && c.Document.Undo())
                    {
                        made--;
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.common.completely-undone"));
                    }

                    continue;
                }

                if (c.Input.Is("Mode"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.text-edit.enter-a-text-edit-mode-option"),
                        new[] { "Single", "Multiple" },
                        single ? "Single" : "Multiple"
                    );

                    if (c.Input.Is("Single") || c.Input.Is("Multiple"))
                    {
                        single = c.Input.Is("Single");
                        c.Remember(TextEditModeKey, single ? 1.0 : 0.0);
                        c.Write(
                            CadTexts.Format("cmd.text-edit.current-settings-edit-mode", single ? "Single" : "Multiple")
                        );
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                string handle = c.Input.Handles[0];
                DxfEntity entity = c.Document.FindEntity(handle);

                // A feature control frame is edited in the Geometric Tolerance dialog, as AutoCAD 2021 edits one.
                if (!mtextOnly && entity is DxfTolerance frame)
                {
                    if (EditFrame(c, frame))
                    {
                        made++;
                    }

                    if (single)
                    {
                        yield break;
                    }

                    continue;
                }

                if (!mtextOnly && entity is DxfAttributeDefinition definition)
                {
                    if (CadLayerEditor.IsLocked(c.Database, definition.Layer))
                    {
                        c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                        continue;
                    }

                    var typed = new CadAttributeDefinitionEditRequest(c.Document, definition);
                    bool shown =
                        c.Session.FileDialogs
                        && Kept(c.Session, "cmddia", 1.0) != 0.0
                        && c.Session.Request("TEXTEDIT", c.Document, typed);

                    if (!shown)
                    {
                        foreach (CadPrompt prompt in AskAttributeDefinition(c, typed))
                        {
                            yield return prompt;
                        }
                    }

                    if (typed.Action == CadDialogAction.Ok && WriteAttributeDefinition(c, definition, typed))
                    {
                        made++;
                    }

                    if (single)
                    {
                        yield break;
                    }

                    continue;
                }

                CadInPlaceEdit edit = InPlaceOf(c.Document, entity, mtextOnly);

                if (edit == null)
                {
                    if (!mtextOnly && entity is DxfBlockReference)
                    {
                        // The attributes of a block have their editor in Properties.
                        c.Document.Selection.Set(new[] { handle });

                        if (!c.Session.Request("PROPERTIES"))
                        {
                            c.Write(CadTexts.Get("cmd.text-edit.properties-edits-the-attributes-select-the"));
                        }

                        if (single)
                        {
                            yield break;
                        }
                    }
                    else if (mtextOnly)
                    {
                        c.Write(CadTexts.Get("cmd.text-edit.the-object-selected-is-not-an"));
                        yield break;
                    }

                    continue;
                }

                // A text on a locked layer is refused before its editor opens, and the next one asked for (AutoCAD 2021, measured:
                // "The object is on a locked layer." for a TEXT and an MTEXT).
                if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
                {
                    c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                    continue;
                }

                yield return CadPrompt.ForInPlaceEdit(
                    edit.Kind == CadInPlaceKind.MText
                        ? CadTexts.Get("cmd.text-edit.edit-multiline-text")
                        : CadTexts.Get("cmd.text-edit.edit-text"),
                    edit
                );

                if (c.Input.Kind == CadInputKind.Text && WriteEdit(c, entity, edit, c.Input.Text))
                {
                    made++;
                }

                if (single)
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// The command line in place of the Edit Attribute Definition dialog, as AutoCAD 2021's accoreconsole asks it: "Enter
        /// attribute tag &lt;GRID&gt;:", refusing a space, "Enter attribute prompt &lt;Grid letter&gt;:" and "Enter attribute
        /// default value &lt;A&gt;:", Enter keeping each; a default of several lines typed again goes on with "Enter next
        /// line:" until Enter. The request is left as OK would leave it.
        /// </summary>
        private static IEnumerable<CadPrompt> AskAttributeDefinition(
            CadCommandContext c,
            CadAttributeDefinitionEditRequest request
        )
        {
            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.text-edit.enter-attribute-tag"), request.Tag)
                    .AllowingSpaces();

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                {
                    break;
                }

                if (IsTag(c.Input.Text))
                {
                    request.Tag = c.Input.Text;
                    break;
                }

                c.Write(CadTexts.Get("cmd.text-edit.the-tag-cannot-contain-spaces"));
            }

            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.text-edit.enter-attribute-prompt"), request.Prompt)
                .AllowingSpaces()
                .ShowingEmptyDefault();

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Length > 0)
            {
                request.Prompt = c.Input.Text;
            }

            string offered = request.MultipleLines ? request.Default.Replace("\\P", " ") : request.Default;
            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.text-edit.enter-attribute-default-value"), offered)
                .AllowingSpaces()
                .ShowingEmptyDefault();

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Length > 0)
            {
                string value = c.Input.Text;

                while (request.MultipleLines)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.text-edit.enter-next-line")).AllowingSpaces();

                    if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                    {
                        break;
                    }

                    value += "\\P" + c.Input.Text;
                }

                request.Default = value;
            }

            request.Action = CadDialogAction.Ok;
        }

        /// <summary>
        /// Writes the tag, prompt and default an edit of an attribute definition ended with, as one undo step, where they
        /// differ from what was there; false where nothing was written. The tag is written in capitals. A default left as it
        /// was keeps its field; one typed again loses it, or makes one of the field codes typed. Its place, style and flags
        /// stay, and a justified one is laid out again for its new tag, an aligned or fitted one between its two points.
        /// </summary>
        private static bool WriteAttributeDefinition(
            CadCommandContext c,
            DxfAttributeDefinition definition,
            CadAttributeDefinitionEditRequest request
        )
        {
            string handle = definition.Handle;
            var planned = new List<CadEditRecord>();

            string Changed(string label, string was, string typed, Func<string, string> written)
            {
                if (string.Equals(typed ?? string.Empty, was, StringComparison.Ordinal))
                {
                    return null;
                }

                string value = written(typed ?? string.Empty);

                if (string.Equals(value, was, StringComparison.Ordinal))
                {
                    return null;
                }

                planned.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, label, was, value));
                return value;
            }

            string OneLine(string typed) => typed.Replace("\r", string.Empty).Replace("\n", " ");

            string tag = Changed("Tag", definition.Tag ?? string.Empty, request.Tag, t => t.Trim().ToUpperInvariant());

            if (tag != null && !IsTag(tag))
            {
                c.Write(InvalidTag);
                return false;
            }

            string prompt = Changed("Prompt", definition.Prompt ?? string.Empty, request.Prompt, OneLine);
            string words = Changed(
                "Contents",
                DefaultOf(definition) ?? string.Empty,
                request.Default,
                request.MultipleLines ? (Func<string, string>)ContentsOfLines : OneLine
            );

            if (planned.Count == 0)
            {
                return false;
            }

            CadFieldContext context = FieldContext(c.Session, CadFieldContexts.Demand);
            CadEditResult result = c.Apply(planned, s =>
            {
                if (s.IsHandled(handle))
                {
                    return;
                }

                var target = (DxfAttributeDefinition)s.Document.FindEntity(handle);
                string before = StartKey(target);
                target.Tag = tag ?? target.Tag;
                target.Prompt = prompt ?? target.Prompt;

                if (words != null && request.MultipleLines)
                {
                    DxfMText lines = target.MTextAttributeDefinition;
                    lines.Contents = words;
                    target.MTextAttributeDefinition = lines;

                    if (CadFields.Has(target))
                    {
                        target.RemoveField();
                    }
                }
                else if (words != null)
                {
                    CadFields.Set(target, words, context);
                }

                RefitOrRealignIfDriven(s.Document, target, before);
            });

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }

            c.CloseUndoStep();
            return result.Succeeded;
        }

        /// <summary>
        /// What of an object is edited in place: a TEXT's value, an MTEXT's words, a multileader's words as the current
        /// annotation scale shows them, a dimension's text override (<c>&lt;&gt;</c> the measurement); null for anything else.
        /// </summary>
        private static CadInPlaceEdit InPlaceOf(CadDocument document, DxfEntity entity, bool mtextOnly)
        {
            switch (entity)
            {
                case DxfMLeader mleader when !mtextOnly && mleader.ContentType == DxfContentType.MTextContent:
                    DxfMText own = mleader.MText;

                    if (own == null)
                    {
                        return null;
                    }

                    // The copy a scale is drawn from is in no drawing and names no text style, so the style is the multileader's.
                    DxfMText shown = ShownAtScale(document, mleader).MText;
                    return new CadInPlaceEdit(
                        CadInPlaceKind.MText,
                        mleader.Handle,
                        shown.Contents,
                        P2(shown.Location),
                        shown.TextHeight,
                        CadMTextEdit.EditorRotation(shown),
                        shown.Width,
                        own.TextStyleName,
                        (int)shown.Attachment
                    );
                case DxfMText mtext:
                    return new CadInPlaceEdit(
                        CadInPlaceKind.MText,
                        mtext.Handle,
                        CadFields.CodesOf(mtext),
                        P2(mtext.Location),
                        mtext.TextHeight,
                        CadMTextEdit.EditorRotation(mtext),
                        mtext.Width,
                        mtext.TextStyleName,
                        (int)mtext.Attachment
                    )
                    {
                        FieldShown = CadFields.ShownOf(mtext),
                    };
                case DxfAttributeDefinition _:
                    return null;
                case DxfDBText text when !mtextOnly:
                    return new CadInPlaceEdit(
                        CadInPlaceKind.Text,
                        text.Handle,
                        CadFields.CodesOf(text),
                        P2(text.Position),
                        text.Height,
                        text.Rotation,
                        0.0,
                        text.TextStyleName,
                        1
                    );
                case DxfDimension dimension when !mtextOnly:
                    string raw = CadFields.Has(dimension) ? CadFields.CodesOf(dimension) : dimension.DimensionText;
                    string value = string.IsNullOrEmpty(raw) ? "<>" : raw;
                    GeoPoint3 at = dimension.TextPosition;
                    return new CadInPlaceEdit(
                        CadInPlaceKind.Text,
                        dimension.Handle,
                        value,
                        P2(at),
                        DimensionTextHeight(dimension),
                        dimension.TextRotation,
                        0.0,
                        null,
                        5
                    );
                default:
                    return null;
            }
        }

        /// <summary>
        /// Edits a feature control frame in the Geometric Tolerance dialog, as AutoCAD 2021's TEXTEDIT and a double click edit
        /// one: the dialog filled from the frame's words (<see cref="CadToleranceRequest.Read"/>), OK writing those it ends
        /// with, one undo step; false where nothing was written: Cancel, the words unchanged or every box left empty, the
        /// frame on a locked layer, or no window to show the dialog.
        /// </summary>
        private static bool EditFrame(CadCommandContext c, DxfTolerance frame)
        {
            string handle = frame.Handle;
            string was = frame.Text;
            var request = new CadToleranceRequest(c.Document);
            request.Read(was);

            if (!c.Session.Request("TOLERANCE", c.Document, request))
            {
                c.Write(CadTexts.Get("cmd.text-edit.geometric-tolerance-is-shown-by-the"));
                return false;
            }

            string text = request.Text;

            if (
                request.Action != CadDialogAction.Ok
                || text.Length == 0
                || string.Equals(text, was, StringComparison.Ordinal)
            )
            {
                return false;
            }

            if (CadLayerEditor.IsLocked(c.Database, frame.Layer))
            {
                c.Write(CadTexts.Format("cmd.text-edit.the-is-on-a-locked-layer", CadDocument.KindName(frame), handle));
                return false;
            }

            var planned = new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Text", was, text) };
            CadEditResult result = c.Apply(planned, s =>
            {
                if (!s.IsHandled(handle))
                {
                    ((DxfTolerance)s.Document.FindEntity(handle)).Text = text;
                }
            });

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }

            c.CloseUndoStep();
            return result.Succeeded;
        }

        /// <summary>Writes the words an edit ended with, one undo step, where they differ from what was there; false where nothing was written.</summary>
        private static bool WriteEdit(CadCommandContext c, DxfEntity entity, CadInPlaceEdit edit, string words)
        {
            // Before the box is asked for changes: where a refused mask was all of them, there is no edit and no undo step.
            if (entity is DxfMText masked)
            {
                LeaveOutARefusedMask(c, masked.BackgroundFill, edit);
            }

            bool boxChanged = edit.Kind == CadInPlaceKind.MText && edit.ChangesBox;

            if ((string.Equals(words, edit.Value, StringComparison.Ordinal) && !boxChanged) || words.Length == 0)
            {
                return false;
            }

            if (entity is DxfMLeader)
            {
                return WriteMLeaderEdit(c, edit, words);
            }

            c.OpenUndoStep();
            bool done = true;

            if (!string.Equals(words, edit.Value, StringComparison.Ordinal))
            {
                string label = entity is DxfDimension ? "Text override" : "Contents"; // not translated: the names of properties
                string value = entity is DxfDimension && words == "<>" ? string.Empty : words;
                CadEditResult result =
                    CadFields.IsText(entity) && (CadFields.Has(entity) || value.Contains("%<\\"))
                        ? WriteFieldWords(c, entity, edit.Value, value)
                        : CadPropertyEditor.Set(c.Document, new[] { edit.Handle }, label, value);

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                    done = false;
                }
            }

            if (done && boxChanged)
            {
                var mtext = (DxfMText)entity;
                var planned = new List<CadEditRecord>();

                if (edit.NewWidth.HasValue && edit.NewWidth.Value >= 0.0 && edit.NewWidth.Value != edit.Width)
                {
                    planned.Add(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            edit.Handle,
                            "Width",
                            Values(edit.Width),
                            Values(edit.NewWidth.Value)
                        )
                    );
                }

                if (edit.NewAttachment.HasValue)
                {
                    planned.Add(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            edit.Handle,
                            "Attachment",
                            ((int)mtext.Attachment).ToString(System.Globalization.CultureInfo.InvariantCulture),
                            edit.NewAttachment.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        )
                    );
                }

                if (edit.NewLineSpacing.HasValue)
                {
                    planned.Add(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            edit.Handle,
                            "Line space factor", // not translated: the name of an edit, read by programs
                            Values(mtext.LineSpacingFactor),
                            Values(edit.NewLineSpacing.Value)
                        )
                    );
                }

                if (edit.NewMask != null)
                {
                    planned.Add(
                        // not translated: the name of an edit, read by programs
                        new CadEditRecord(CadEditRecordKind.PropertyChanged, edit.Handle, "Background mask", null, null)
                    );
                }

                if (edit.NewFrame != null)
                {
                    planned.Add(
                        new CadEditRecord(CadEditRecordKind.PropertyChanged, edit.Handle, "Columns", null, null)
                    );
                }

                string refused = null;
                CadEditResult result = c.Apply(planned, s =>
                {
                    if (!s.IsHandled(edit.Handle))
                    {
                        var target = (DxfMText)s.Document.FindEntity(edit.Handle);
                        ApplyBox(target, edit);
                        refused = ApplyFrame(target, edit);
                    }
                });

                if (refused != null)
                {
                    c.Write(refused);
                }

                done = result.Succeeded;
            }

            c.CloseUndoStep();
            return done;
        }

        /// <summary>
        /// Whether a point is on the words of a multileader as the current annotation scale shows them: within an aperture of the
        /// box of their ink, turned with them, and of the landing gap round it where they have a frame. Words 2.5 high from
        /// (30, 20) are reached a little above them and not at the arrowhead their leader runs from.
        /// </summary>
        internal static bool IsOnMLeaderWords(CadDocument document, DxfMLeader mleader, GeoPoint2 at, double aperture)
        {
            DxfMText words = mleader.MText;

            if (words == null)
            {
                return false;
            }

            DxfMLeader drawn = ShownAtScale(document, mleader);
            DxfMText shown = drawn.MText;
            words.Contents = shown.Contents;
            words.Normal = shown.Normal;
            words.Location = shown.Location;
            words.TextHeight = shown.TextHeight;
            words.Direction = shown.Direction;
            words.Width = shown.Width;
            words.Attachment = shown.Attachment;

            if (
                !Lisp.LispActiveX.TryMeasureTextLocalBox(
                    document,
                    words,
                    out GeoAabb3 box,
                    out GeoPoint2 pivot,
                    out double angle,
                    out _
                )
            )
            {
                return false;
            }

            // The frame stands the landing gap off the words, as it is drawn: the gap read is unscaled.
            double scale = Math.Abs(drawn.Scale) > 1E-9 ? drawn.Scale : 1.0;
            double reach = aperture + (drawn.EnableFrameText ? drawn.LandingGap * scale : 0.0);

            // The point in the words' own axes, where the box was measured.
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            double x = pivot.X + (at.X - pivot.X) * cos + (at.Y - pivot.Y) * sin;
            double y = pivot.Y - (at.X - pivot.X) * sin + (at.Y - pivot.Y) * cos;

            return x >= box.Min.X - reach && x <= box.Max.X + reach && y >= box.Min.Y - reach && y <= box.Max.Y + reach;
        }

        /// <summary>
        /// The multileader as the current annotation scale shows it: a copy with that scale's context data where it is
        /// annotative and holds another than its record's, else itself.
        /// </summary>
        internal static DxfMLeader ShownAtScale(CadDocument document, DxfMLeader mleader)
        {
            DxfAnnotationScale scale = DxfObjectContextCollection.Find(
                document.Database,
                CadAnnotationScale.CurrentScaleName(document)
            );

            if (
                scale == null
                || !mleader.TryContextDataAt(scale, true, out List<KeyValuePair<int, string>> data)
                || data == null
            )
            {
                return mleader;
            }

            var copy = (DxfMLeader)mleader.Clone();
            copy.SetContextData(data);
            return copy;
        }

        /// <summary>
        /// Writes the words and the box the MTEXT editor ended with into a multileader, one undo step: into the context of each
        /// scale of an annotative one, the landing following the words measured in the drawing's fonts. Each scale keeps its own
        /// place and height; a width set is in proportion to the height of the scale's words. A multileader holds words at their
        /// top on the left, middle or right, so only that of the justification is kept; it holds no columns or background here.
        /// </summary>
        private static bool WriteMLeaderEdit(CadCommandContext c, CadInPlaceEdit edit, string words)
        {
            string handle = edit.Handle;
            c.OpenUndoStep();
            var planned = new[]
            {
                new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Contents", edit.Value, words),
            };
            CadEditResult result = c.Apply(planned, s =>
            {
                if (s.IsHandled(handle))
                {
                    return;
                }

                var mleader = (DxfMLeader)s.Document.FindEntity(handle);

                using (Measuring(s.Document))
                {
                    mleader.EditMLeaderAtEachScale(() =>
                    {
                        DxfMText text = mleader.MText;
                        text.Contents = words;

                        // Words drawn BYBLOCK are read with no colour, which written back would make them BYLAYER.
                        text.Color = mleader.TextColor;

                        double? width = edit.NewFrame?.Width ?? edit.NewWidth;

                        if (width >= 0.0 && width != edit.Width)
                        {
                            text.Width = width.Value * (text.TextHeight / edit.Height);
                        }

                        if (edit.NewAttachment.HasValue)
                        {
                            text.Attachment = (DxfAttachmentPoint)(((edit.NewAttachment.Value - 1) % 3) + 1);
                        }

                        if (edit.NewLineSpacing >= 0.25 && edit.NewLineSpacing <= 4.0)
                        {
                            text.LineSpacingFactor = edit.NewLineSpacing.Value;
                        }

                        mleader.MText = text;
                    });
                }
            });

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }

            c.CloseUndoStep();
            return result.Succeeded;
        }

        /// <summary>
        /// Writes the words an edit ended with into a text that holds fields or now does: the fields in them made, evaluated and
        /// written with their FIELD objects, as one undo step of the command; refused on a locked layer.
        /// </summary>
        private static CadEditResult WriteFieldWords(CadCommandContext c, DxfEntity entity, string was, string words)
        {
            string handle = entity.Handle;

            if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.text-edit.the-is-on-a-locked-layer", CadDocument.KindName(entity), handle)
                );
            }

            CadFieldContext context = FieldContext(c.Session, CadFieldContexts.Demand);
            return c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Contents", was, words) },
                s =>
                {
                    if (!s.IsHandled(handle))
                    {
                        DxfEntity edited = s.Document.FindEntity(handle);
                        string before = StartKey(edited);
                        CadFields.Set(edited, words, context);
                        RefitOrRealignIfDriven(s.Document, edited, before);
                    }
                }
            );
        }

        /// <summary>Gives an MTEXT the width, attachment, line spacing and background mask its editor set, the attachment point kept where it is.</summary>
        internal static void ApplyBox(DxfMText mtext, CadInPlaceEdit edit)
        {
            if (edit.NewWidth.HasValue && edit.NewWidth.Value >= 0.0)
            {
                mtext.Width = edit.NewWidth.Value;
            }

            if (edit.NewAttachment.HasValue && edit.NewAttachment.Value >= 1 && edit.NewAttachment.Value <= 9)
            {
                mtext.Attachment = (DxfAttachmentPoint)edit.NewAttachment.Value;
            }

            if (edit.NewLineSpacing.HasValue && edit.NewLineSpacing.Value >= 0.25 && edit.NewLineSpacing.Value <= 4.0)
            {
                mtext.LineSpacingFactor = edit.NewLineSpacing.Value;
            }

            if (edit.NewMask != null)
            {
                try
                {
                    edit.NewMask.ApplyTo(mtext);
                }
                catch (InvalidOperationException exception)
                {
                    // A file older than R2000 has no background to give.
                    GeometryHelperLog.Warn(
                        "CadCommands: the MTEXT editor's background mask was not written.",
                        exception
                    );
                }
            }
        }

        /// <summary>
        /// Takes out of an edit the mask of an MTEXT with none in a drawing that gives no new one, a DXF older than R2000, and
        /// says so in the words Properties refuses it with: the words and the box are written all the same.
        /// </summary>
        internal static void LeaveOutARefusedMask(CadCommandContext c, bool masked, CadInPlaceEdit edit)
        {
            if (edit.NewMask?.UseMask == true && !masked && !c.Database.File.Supports(1015))
            {
                c.Write(CadTexts.Get("cmd.text-edit.a-dxf-older-than-r2000-ac1015"));
                edit.NewMask = null;
            }
        }

        /// <summary>
        /// Gives an MTEXT the defined height and columns its editor set (<see cref="CadInPlaceEdit.NewFrame"/>), or those it
        /// opened with where it set none (<see cref="CadInPlaceEdit.Frame"/>), as AutoCAD's own calls set them; the message of
        /// a file that keeps no such columns, null where all was set.
        /// </summary>
        internal static string ApplyFrame(DxfMText mtext, CadInPlaceEdit edit)
        {
            CadMTextFrame frame = edit.NewFrame ?? edit.Frame;

            if (frame == null)
            {
                return null;
            }

            try
            {
                frame.ApplyTo(mtext);
                return null;
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Warn("CadCommands: the MTEXT editor's columns were not written.", exception);
                return CadTexts.Format("cmd.text-edit.the-columns-were-not-written", exception.Message);
            }
        }

        /// <summary>The height of a dimension's text as its style gives it, for the edit box: 2.5 where it gives none.</summary>
        private static double DimensionTextHeight(DxfDimension dimension)
        {
            try
            {
                foreach (DxfEntity part in dimension.DimBlock)
                {
                    if (part is DxfMText mtext && mtext.TextHeight > 0.0)
                    {
                        return mtext.TextHeight;
                    }
                }
            }
            catch (Exception)
            {
                // A dimension with no block to read gives the default.
            }

            return 2.5;
        }
    }
}
