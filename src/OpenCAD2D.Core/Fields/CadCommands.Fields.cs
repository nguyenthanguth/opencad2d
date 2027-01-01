using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// FIELD and UPDATEFIELD, and the variables FIELDEVAL and FIELDDISPLAY, as AutoCAD 2021's. FIELD shows the Field dialog
    /// (Select object asks "Select an object:" and shows it again) and, once OK, asks "Specify start point of multiline text" and
    /// makes an MTEXT of the field there; the Insert Field of the text editor gives the same field to the words being edited.
    /// UPDATEFIELD asks "Select objects:" and evaluates the fields of the texts selected again, saying "2 field(s) found. 2
    /// field(s) updated.". FIELDEVAL is the bits that update fields on their own (1 open, 2 save, 4 plot, 8 eTransmit, 16
    /// regen; 31 at the start) and FIELDDISPLAY 1 draws a field on a grey ground that is not plotted.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddFieldsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("FIELD", Field));
            registry.Add(new CadCommand("UPDATEFIELD", UpdateField, true));
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "FIELDEVAL",
                    true,
                    0,
                    31,
                    s => CadFields.Eval(s.Document.Database),
                    (c, v) => CadFields.SetEval(c.Database, v)
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "FIELDDISPLAY",
                        false,
                        0,
                        1,
                        s => s.Document.FieldDisplay ? 1 : 0,
                        (c, v) =>
                        {
                            c.Document.FieldDisplay = v != 0;
                            c.Document.Regen();
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
            );
        }

        /// <summary>The context fields are evaluated in for a command: the drawing, now, and the session's system variables.</summary>
        internal static CadFieldContext FieldContext(CadCommandSession session, int reason) =>
            new CadFieldContext(session.Document, reason) { Variable = VariableLookup(session) };

        private static readonly Lazy<CadCommandRegistry> DefaultFieldRegistry = new Lazy<CadCommandRegistry>(
            CadCommandRegistry.CreateDefault
        );

        /// <summary>What a field reads a system variable with in a session: <see cref="SessionVariable"/> of it.</summary>
        internal static Func<string, string> VariableLookup(CadCommandSession session) =>
            name => SessionVariable(session, name);

        /// <summary>
        /// What a field reads a system variable with when no command session is attached (as when a drawing is opened or saved
        /// without a session): creates a session against the shared default registry on first lookup and reads through
        /// <see cref="SessionVariable"/>, reusing the same system-variable table as a command session.
        /// </summary>
        internal static Func<string, string> VariableLookup(CadDocument document)
        {
            CadCommandSession session = null;
            return name =>
                SessionVariable(
                    session
                        ?? (
                            session = new CadCommandSession(
                                document,
                                DefaultFieldRegistry.Value,
                                attachFieldVariable: false
                            )
                        ),
                    name
                );
        }

        /// <summary>The value of a system variable as a field shows it: a text without its quotes, a real to six places at full precision, a point as x, y, z; null where there is none of the name.</summary>
        private static string SessionVariable(CadCommandSession session, string name)
        {
            CadSystemVariable variable = session.Registry.FindVariable(name);

            if (variable == null || !string.Equals(variable.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            switch (variable.Kind)
            {
                case CadVariableKind.Text:
                    string shownText = variable.GetValue(session);
                    return shownText.Length >= 2 && shownText[0] == '"'
                        ? shownText.Substring(1, shownText.Length - 2)
                        : shownText;
                case CadVariableKind.Real:
                    double[] realNumbers = variable.GetNumbers(session);

                    if (realNumbers != null && realNumbers.Length > 0)
                    {
                        return realNumbers[0].ToString("F6", CultureInfo.InvariantCulture);
                    }

                    string shownReal = variable.GetValue(session);
                    return double.TryParse(shownReal, NumberStyles.Float, CultureInfo.InvariantCulture, out double real)
                        ? real.ToString("F6", CultureInfo.InvariantCulture)
                        : shownReal;
                case CadVariableKind.Point:
                    if (variable.ValueForLisp(session) is double[] coords && coords.Length > 0)
                    {
                        var exact = new List<string>(coords.Length);

                        foreach (double coord in coords)
                        {
                            exact.Add(coord.ToString("F6", CultureInfo.InvariantCulture));
                        }

                        return string.Join(", ", exact);
                    }

                    string[] parts = variable.GetValue(session).Split(',');
                    var points = new List<string>();

                    foreach (string part in parts)
                    {
                        points.Add(
                            double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                                ? value.ToString("F6", CultureInfo.InvariantCulture)
                                : part.Trim()
                        );
                    }

                    return string.Join(", ", points);
                default:
                    string shown = variable.GetValue(session);
                    return shown == "ON" ? "1"
                        : shown == "OFF" ? "0"
                        : shown;
            }
        }

        /// <summary>
        /// Shows the Field dialog on a request until it ends with OK or Cancel, Select object asking for an object between: the
        /// words of the dialog are the field in its markers; null where it was cancelled or the window shows no dialog.
        /// </summary>
        internal static IEnumerable<CadPrompt> AskField(
            CadCommandContext c,
            CadFieldRequest request,
            Action<string> done
        )
        {
            while (true)
            {
                request.Action = CadFieldAction.Cancel;

                if (!c.Session.Request("FIELD", c.Document, request))
                {
                    c.Write(CadTexts.Get("cmd.fields.the-field-dialog-is-shown-by"));
                    done(null);
                    yield break;
                }

                if (request.Action == CadFieldAction.SelectObject)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.fields.select-an-object"));

                    if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
                    {
                        request.SetObject(c.Input.Handles[0]);
                    }

                    continue;
                }

                done(request.Action == CadFieldAction.Ok && request.Code.Length > 0 ? request.Code : null);
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> Field(CadCommandContext c)
        {
            var request = new CadFieldRequest(FieldContext(c.Session, CadFieldContexts.Demand));
            string code = null;

            foreach (CadPrompt prompt in AskField(c, request, text => code = text))
            {
                yield return prompt;
            }

            if (code == null)
            {
                yield break;
            }

            string style = TextStyle(c);
            DxfTextStyleTableRecord record = StyleRecord(c, style);
            double fixedHeight = record != null && record.TextSize > 0.0 ? record.TextSize : 0.0;
            double height = fixedHeight > 0.0 ? fixedHeight : TextSize(c);
            string attach = "TL";

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.fields.specify-start-point-of-multiline-text"),
                    null,
                    new[] { "Height", "Justify" }
                );

                if (c.Input.Is("Height"))
                {
                    do
                    {
                        yield return CadPrompt
                            .ForDistance(CadTexts.Get("cmd.fields.specify-height"), null, null, Length(c, height))
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"));
                    } while (NotPositive(c));

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        height = c.Input.Number;
                    }

                    continue;
                }

                if (c.Input.Is("Justify"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.fields.enter-justification"),
                        MTextJustifications,
                        attach
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        attach = c.Input.Text;
                    }

                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 at = c.Input.Point;
            double elevation = PointElevation(c);
            CadUcs ucs = c.Session.Ucs;
            int place = Math.Max(0, Array.IndexOf(MTextJustifications, attach));
            style = TextStyle(c);
            record = StyleRecord(c, style);

            if (fixedHeight <= 0.0)
            {
                SetTextSizeTyped(c, height);
            }

            DxfAnnotationScale scale =
                record != null && record.Annotative == DxfAnnotativeStates.True
                    ? CurrentScale(c.Database, c.Space.IsModel)
                    : null;
            var context = FieldContext(c.Session, CadFieldContexts.Demand);
            bool held = true;

            c.Apply(null, s =>
            {
                var text = new DxfMText
                {
                    Location = P3(at, elevation),
                    TextHeight = scale == null ? height : height / scale.Scale,
                    Width = 0.0,
                    Attachment = (DxfAttachmentPoint)(place + 1),
                    Contents = string.Empty,
                };

                if (!ucs.IsWorld)
                {
                    text.Rotation = ucs.AngleToWorld(0.0);
                }

                if (style != null)
                {
                    text.TextStyleName = style;
                }

                s.Append(c.Space, CurrentText(c, text));
                held = CadFields.Set(text, code, context);

                if (scale != null)
                {
                    MakeAnnotative(s.Database, text);
                }
            });

            if (!held)
            {
                c.Write(CadTexts.Get("cmd.fields.a-drawing-older-than-autocad-2004"));
            }
        }

        private static bool HasAttributeField(DxfBlockReference insert)
        {
            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                if (CadFields.Has(attribute))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<CadPrompt> UpdateField(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects")))
            )
            {
                yield return prompt;
            }

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            var handles = new List<string>();
            var blockHandles = new List<string>();
            var tableHandles = new List<string>();

            foreach (string handle in c.Input.Handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                if (CadFields.Has(entity))
                {
                    handles.Add(handle);
                }
                else if (entity is DxfBlockReference insert && HasAttributeField(insert))
                {
                    blockHandles.Add(handle);
                }
                else if (entity is DxfTable table && CadFields.HoldsField(table))
                {
                    tableHandles.Add(handle);
                }
            }

            int found = 0;
            int updated = 0;
            var planned = new List<CadEditRecord>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Contents",
                        CadFields.Words(entity),
                        null
                    )
                );
            }

            foreach (string handle in blockHandles)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Attributes", null, null));
            }

            foreach (string handle in tableHandles)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Cells", null, null));
            }

            if (handles.Count > 0 || blockHandles.Count > 0 || tableHandles.Count > 0)
            {
                CadFieldContext context = FieldContext(c.Session, CadFieldContexts.Demand);
                CadEditResult result = c.Apply(planned, s =>
                {
                    foreach (string handle in handles)
                    {
                        if (s.IsHandled(handle))
                        {
                            continue;
                        }

                        CadFields.Update(s.Document.FindEntity(handle), context, out int count, out int done);
                        found += count;
                        updated += done;
                    }

                    foreach (string handle in blockHandles)
                    {
                        if (s.IsHandled(handle) || !(s.Document.FindEntity(handle) is DxfBlockReference insert))
                        {
                            continue;
                        }

                        foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                        {
                            if (!CadFields.Has(attribute))
                            {
                                continue;
                            }

                            CadFields.Update(attribute, context, out int count, out int done);
                            found += count;
                            updated += done;
                        }
                    }

                    foreach (string handle in tableHandles)
                    {
                        if (s.IsHandled(handle) || !(s.Document.FindEntity(handle) is DxfTable table))
                        {
                            continue;
                        }

                        IReadOnlyList<DxfCellRange> fieldCells = table.GetFieldCells();
                        int cells = fieldCells.Count;
                        int changed = CadTableEditor.UpdateFields(
                            s.Document,
                            table,
                            CadFieldContexts.Demand,
                            context.Variable
                        );

                        if (changed > 0)
                        {
                            CadTableEditor.Redraw(table, s.Document);
                        }

                        int valid = 0;

                        foreach (DxfCellRange cell in fieldCells)
                        {
                            string shown = table.TextString(cell.TopRow, cell.LeftColumn);

                            if (
                                !string.Equals(shown, CadTableFormula.Error, StringComparison.Ordinal)
                                && !string.Equals(shown, CadFields.Error, StringComparison.Ordinal)
                            )
                            {
                                valid++;
                            }
                        }

                        found += cells;
                        updated += valid;
                    }
                });

                if (!result.Succeeded)
                {
                    yield break;
                }
            }

            c.Write(
                CadTexts.Join(
                    CadTexts.Plural("cmd.fields.fields-found", found),
                    " ",
                    CadTexts.Plural("cmd.fields.fields-updated", updated)
                )
            );
        }
    }
}
