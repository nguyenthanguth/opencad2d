using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Layer states, as AutoCAD 2021 keeps and asks them: LAYERSTATE, the Layer States Manager, where the window has one,
    /// and -LAYER's stAte option, its ?, Save, Restore, Edit, Name, Delete, Import and EXport in AutoCAD's words. The states
    /// are the XRECORDs of ACAD_LAYERSTATES (<see cref="CadLayerStates"/>); each run is one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] LayerStateOptions =
        {
            "?",
            "Save",
            "Restore",
            "Edit",
            "Name",
            "Delete",
            "Import",
            "EXport",
        };

        /// <summary>LAYERSTATE: the Layer States Manager, its changes one undo step; with no window, -LAYER's stAte prompts.</summary>
        private static IEnumerable<CadPrompt> LayerStateManager(CadCommandContext c)
        {
            var request = new CadLayerStatesRequest(c.Document);
            ReadLayerStates(c, request);
            request.Action = CadDialogAction.Cancel;
            request.Changing = (what, texts) =>
            {
                string said = ChangeLayerStateInDialog(c, request, what, texts);
                ReadLayerStates(c, request);
                return said;
            };
            request.Editing = edit =>
            {
                string said = WriteLayerStateEdit(c, edit);
                ReadLayerStates(c, request);
                return said;
            };

            bool asked = c.Session.Request("LAYERSTATE", c.Document, request);
            request.Changing = null;
            request.Editing = null;

            if (!asked)
            {
                foreach (CadPrompt prompt in LayerStateTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (request.Action == CadDialogAction.Ok && CadLayerStates.Find(c.Database, request.Selected) != null)
            {
                DxfViewport viewport = request.AsViewportOverrides
                    ? CadViewportLayerEditor.LayerViewport(c.Document)
                    : null;

                if (viewport != null && string.CompareOrdinal(c.Database.Version, "AC1015") >= 0)
                {
                    RestoreLayerStateInViewport(c, request.Selected, viewport, request.TurnOffMissing);
                }
                else
                {
                    RestoreLayerState(c, request.Selected, request.TurnOffMissing);
                }
            }
        }

        /// <summary>The states read into the request; the one chosen forgotten where it is gone, and the state the drawing is as named.</summary>
        private static void ReadLayerStates(CadCommandContext c, CadLayerStatesRequest request)
        {
            request.States = CadLayerStates.Rows(c.Database, !request.HideXrefStates);

            if (
                request.Selected != null
                && !request.States.Any(s => string.Equals(s.Name, request.Selected, StringComparison.OrdinalIgnoreCase))
            )
            {
                request.Selected = null;
            }

            CadLayerStateRow same = request.States.FirstOrDefault(s =>
                s.SameAsDrawing && (s.Mask & CadLayerStates.LastRestored) != 0
            ) ?? request.States.FirstOrDefault(s => s.SameAsDrawing);
            request.Current = same?.Name ?? "*UNSAVED*";
        }

        /// <summary>A change of the dialog's made at once, an edit of the command's step; what it says where it is refused, else null.</summary>
        private static string ChangeLayerStateInDialog(
            CadCommandContext c,
            CadLayerStatesRequest request,
            string what,
            string[] texts
        )
        {
            string chosen = CadLayerStates.NameOf(c.Database, request.Selected);

            switch (what)
            {
                case "List":
                    return null;
                case "New":
                    string name = (texts[0] ?? string.Empty).Trim();

                    if (!CadLayerStates.IsName(name))
                    {
                        return CadTexts.Get("cmd.layer-states.invalid-layer-state-name");
                    }

                    if (CadLayerStates.Find(c.Database, name) != null)
                    {
                        return CadTexts.Format("cmd.layer-states.a-layer-state-named-already-exists", name);
                    }

                    SaveLayerState(c, name, (texts.Length > 1 ? texts[1] : null) ?? string.Empty, CadLayerStates.All);
                    request.Selected = name;
                    return null;
                case "Replace":
                    string replaced = CadLayerStates.NameOf(c.Database, (texts[0] ?? string.Empty).Trim());

                    if (replaced == null)
                    {
                        return CadTexts.Get("cmd.layer-states.unknown-layer-state-name");
                    }

                    int kept =
                        CadLayerStates.MaskOf(CadLayerStates.Find(c.Database, replaced).Data)
                        & ~CadLayerStates.LastRestored;
                    SaveLayerState(c, replaced, (texts.Length > 1 ? texts[1] : null) ?? string.Empty, kept);
                    request.Selected = replaced;
                    return null;
                case "Import":
                    return ImportLayerStates(c, texts[0], out List<string> read)
                        ?? Chosen(request, read.LastOrDefault());
            }

            if (chosen == null)
            {
                return CadTexts.Get("cmd.layer-states.choose-a-layer-state-in-the");
            }

            switch (what)
            {
                case "Update":
                    DxfXrecord record = CadLayerStates.Find(c.Database, chosen);
                    int mask = CadLayerStates.MaskOf(record.Data) & ~CadLayerStates.LastRestored;
                    SaveLayerState(c, chosen, CadLayerStates.Text(record.Data, 301), mask);
                    return null;
                case "Rename":
                    string typed = (texts[0] ?? string.Empty).Trim();

                    if (!CadLayerStates.IsName(typed))
                    {
                        return CadTexts.Get("cmd.layer-states.invalid-layer-state-name");
                    }

                    string other = CadLayerStates.NameOf(c.Database, typed);

                    if (other != null && !string.Equals(other, chosen, StringComparison.Ordinal))
                    {
                        return CadTexts.Format("cmd.layer-states.a-layer-state-named-already-exists", typed);
                    }

                    c.OpenUndoStep();
                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer state", chosen, typed) // not translated: the name of an edit, read by programs
                            {
                                IsLayerLook = true,
                                IsViewOrState = true,
                            },
                        },
                        s => CadLayerStates.Rename(s.Database, chosen, typed)
                    );
                    request.Selected = typed;
                    return null;
                case "Delete":
                    c.OpenUndoStep();
                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer state", chosen, null) // not translated: the name of an edit, read by programs
                            {
                                IsLayerLook = true,
                                IsViewOrState = true,
                            },
                        },
                        s => CadLayerStates.Delete(s.Database, chosen)
                    );
                    request.Selected = null;
                    return null;
                case "Mask":
                    int wanted = int.Parse(texts[0], NumberStyles.Integer, CultureInfo.InvariantCulture);
                    int had = CadLayerStates.MaskOf(CadLayerStates.Find(c.Database, chosen).Data);
                    int written = (wanted & CadLayerStates.All) | (had & ~CadLayerStates.All);

                    if (written != had)
                    {
                        c.OpenUndoStep();
                        c.Apply(
                            new[]
                            {
                                new CadEditRecord(
                                    CadEditRecordKind.TableChanged,
                                    null,
                                    "Layer state mask", // not translated: the name of an edit, read by programs
                                    chosen,
                                    Values(written)
                                )
                                {
                                    IsLayerLook = true,
                                    IsViewOrState = true,
                                },
                            },
                            s => CadLayerStates.SetMask(CadLayerStates.Find(s.Database, chosen), written)
                        );
                    }

                    return null;
                default:
                    return ExportLayerState(c, chosen, texts[0]);
            }
        }

        /// <summary>
        /// OK of Edit Layer State: the state's layers and the properties it restores written as the dialog left them, an edit of
        /// the command's step; nothing where they are as the state has them. The drawing's layers are left alone.
        /// </summary>
        private static string WriteLayerStateEdit(CadCommandContext c, CadLayerStateEdit edit)
        {
            DxfXrecord record = CadLayerStates.Find(c.Database, edit.Name);

            if (record == null)
            {
                return CadTexts.Get("cmd.layer-states.unknown-layer-state-name");
            }

            List<DxfTypedValue> data = edit.Data(record);

            if (
                data.Count == record.Data.Count
                && data.Zip(record.Data, (a, b) => a.TypeCode == b.TypeCode && a.Value == b.Value).All(same => same)
            )
            {
                return null;
            }

            string name = edit.Name;
            c.OpenUndoStep();
            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Edit layer state", name, name) // not translated: the name of an edit, read by programs
                    {
                        IsLayerLook = true,
                        IsViewOrState = true,
                    },
                },
                s => CadLayerStates.Find(s.Database, name).Data = data
            );
            return null;
        }

        private static string Chosen(CadLayerStatesRequest request, string name)
        {
            if (name != null)
            {
                request.Selected = name;
            }

            return null;
        }

        /// <summary>
        /// -LAYER's stAte: AutoCAD's options until Enter, as AutoCAD 2021 asks them: ? lists the states, Save asks a name and
        /// then the properties to restore, Restore, Edit, Name and Delete a state, Import a .las file, EXport one state to one.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerStateTyped(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), LayerStateOptions);

                if (!c.Input.Is("?") && c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                if (c.Input.Is("?"))
                {
                    ListLayerStates(c);
                    continue;
                }

                if (c.Input.Is("Save"))
                {
                    string name = null;

                    while (name == null)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-states.enter-new-layer-state-name"));

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string typed = c.Input.Text.Trim();

                        if (!CadLayerStates.IsName(typed))
                        {
                            if (typed.Length > 0)
                            {
                                c.Write(CadTexts.Get("cmd.layer-states.invalid-layer-state-name"));
                            }

                            break;
                        }

                        if (CadLayerStates.Find(c.Database, typed) != null)
                        {
                            c.Write(
                                CadTexts.Format(
                                    "cmd.layer-states.layer-state-already-exists",
                                    CadLayerStates.NameOf(c.Database, typed)
                                )
                            );
                            continue;
                        }

                        name = typed;
                    }

                    if (name == null)
                    {
                        continue;
                    }

                    var mask = new Ref<int> { Value = CadLayerStates.All };

                    foreach (CadPrompt prompt in StatesToChange(c, mask))
                    {
                        yield return prompt;
                    }

                    SaveLayerState(c, name, string.Empty, mask.Value);
                    continue;
                }

                string option = c.Input.Text;

                if (option == "Import")
                {
                    yield return CadPrompt.ForString(
                        CadTexts.Get("cmd.layer-states.enter-file-name-to-import"),
                        Path.GetFileNameWithoutExtension(c.Document.FileName ?? "Drawing1")
                    );
                    string file =
                        c.Input.Kind == CadInputKind.Text
                            ? c.Input.Text
                            : Path.GetFileNameWithoutExtension(c.Document.FileName ?? "Drawing1");
                    string said = ImportLayerStates(c, file, out _);

                    if (said != null)
                    {
                        c.Write(said);
                    }

                    continue;
                }

                string asked =
                    option == "Restore" ? CadTexts.Get("cmd.layer-states.enter-name-of-layer-state-to-restore")
                    : option == "Edit" ? CadTexts.Get("cmd.layer-states.enter-name-of-layer-state-to-edit")
                    : option == "Name" ? CadTexts.Get("cmd.layer-states.enter-name-of-layer-state-to-rename")
                    : option == "Delete" ? CadTexts.Get("cmd.layer-states.enter-name-of-layer-state-to-delete")
                    : CadTexts.Get("cmd.layer-states.enter-name-of-layer-state-to-export");
                var chosen = new Ref<string>();

                foreach (CadPrompt prompt in AskLayerState(c, asked, chosen))
                {
                    yield return prompt;
                }

                if (chosen.Value == null)
                {
                    continue;
                }

                string state = chosen.Value;

                switch (option)
                {
                    case "Restore":
                        RestoreLayerState(c, state, false);
                        break;
                    case "Edit":
                        DxfXrecord record = CadLayerStates.Find(c.Database, state);
                        int had = CadLayerStates.MaskOf(record.Data);
                        var edited = new Ref<int> { Value = had };

                        foreach (CadPrompt prompt in StatesToChange(c, edited))
                        {
                            yield return prompt;
                        }

                        if (edited.Value != had)
                        {
                            c.OpenUndoStep();
                            c.Apply(
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.TableChanged,
                                        null,
                                        "Layer state mask", // not translated: the name of an edit, read by programs
                                        state,
                                        Values(edited.Value)
                                    )
                                    {
                                        IsLayerLook = true,
                                        IsViewOrState = true,
                                    },
                                },
                                s => CadLayerStates.SetMask(CadLayerStates.Find(s.Database, state), edited.Value)
                            );
                        }

                        break;
                    case "Name":
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-states.enter-new-layer-state-name"));
                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;
                        string taken = CadLayerStates.NameOf(c.Database, typed);

                        if (!CadLayerStates.IsName(typed))
                        {
                            c.Write(CadTexts.Get("cmd.layer-states.invalid-layer-state-name"));
                        }
                        else if (taken != null && !string.Equals(taken, state, StringComparison.Ordinal))
                        {
                            c.Write(CadTexts.Format("cmd.layer-states.a-layer-state-named-already-exists", typed));
                        }
                        else
                        {
                            c.OpenUndoStep();
                            Said(
                                c,
                                c.Apply(
                                    new[]
                                    {
                                        new CadEditRecord(
                                            CadEditRecordKind.TableChanged,
                                            null,
                                            "Layer state", // not translated: the name of an edit, read by programs
                                            state,
                                            typed
                                        )
                                        {
                                            IsLayerLook = true,
                                            IsViewOrState = true,
                                        },
                                    },
                                    s => CadLayerStates.Rename(s.Database, state, typed)
                                )
                            );
                        }

                        break;
                    case "Delete":
                        c.OpenUndoStep();
                        c.Apply(
                            new[]
                            {
                                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer state", state, null) // not translated: the name of an edit, read by programs
                                {
                                    IsLayerLook = true,
                                    IsViewOrState = true,
                                },
                            },
                            s => CadLayerStates.Delete(s.Database, state)
                        );
                        break;
                    default:
                        yield return CadPrompt.ForString(
                            CadTexts.Get("cmd.layer-states.export-state-to-file-name"),
                            state
                        );
                        string path = c.Input.Kind == CadInputKind.Text ? c.Input.Text : state;
                        string said = ExportLayerState(c, state, path);

                        if (said != null)
                        {
                            c.Write(said);
                        }

                        break;
                }
            }
        }

        /// <summary>Asks the name of a state until one of the drawing's is given, ? listing them; null in the result where Enter or a name it has not is given.</summary>
        private static IEnumerable<CadPrompt> AskLayerState(CadCommandContext c, string message, Ref<string> result)
        {
            result.Value = null;

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(message, new[] { "?" }, null).KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    ListLayerStates(c);
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string name = c.Input.Text.Trim();
                string found = CadLayerStates
                    .Rows(c.Database, true)
                    .Select(r => r.Name)
                    .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

                if (found == null)
                {
                    c.Write(CadTexts.Get("cmd.layer-states.unknown-layer-state-name"));
                    continue;
                }

                result.Value = found;
                yield break;
            }
        }

        /// <summary>The properties a state restores listed, Yes or No, and switched one by one as typed, until Enter.</summary>
        private static IEnumerable<CadPrompt> StatesToChange(CadCommandContext c, Ref<int> mask)
        {
            string[] keywords =
            {
                "On",
                "Frozen",
                "Lock",
                "Plot",
                "Newvpfreeze",
                "Color",
                "lineType",
                "lineWeight",
                "TRansparency",
                "plotStyle",
            };

            while (true)
            {
                c.Write(CadTexts.Get("cmd.layer-states.states"));

                foreach (KeyValuePair<string, int> property in CadLayerStates.Properties)
                {
                    c.Write(property.Key.PadRight(20) + ((mask.Value & property.Value) != 0 ? "Yes" : "No")); // not translated: a keyword of the command and Yes or No
                }

                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.layer-states.enter-states-to-change"), keywords);

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                int at = Array.IndexOf(keywords, c.Input.Text);
                mask.Value ^= CadLayerStates.Properties[at].Value;
            }
        }

        /// <summary>-LAYER State ?: the states, hidden ones left out, under AutoCAD's heading.</summary>
        private static void ListLayerStates(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.layer-states.layer-state"));
            c.Write("-----------------------------");

            foreach (CadLayerStateRow row in CadLayerStates.Rows(c.Database, true))
            {
                c.Write(row.Name);
            }
        }

        /// <summary>
        /// A state saved from the layers as they stand, an edit of the command's step; worked through a viewport of a layout, the
        /// layers as that viewport shows them.
        /// </summary>
        private static void SaveLayerState(CadCommandContext c, string name, string description, int mask)
        {
            string through = c.Document.ActiveViewport?.Handle;
            c.OpenUndoStep();
            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer state", null, name) // not translated: the name of an edit, read by programs
                    {
                        IsLayerLook = true,
                        IsViewOrState = true,
                    },
                },
                s =>
                    CadLayerStates.Save(
                        s.Database,
                        name,
                        description,
                        mask,
                        through == null ? null : s.Document.FindEntity(through) as DxfViewport
                    )
            );
        }

        /// <summary>A state restored into the layers, an edit of the command's step.</summary>
        internal static void RestoreLayerState(CadCommandContext c, string name, bool turnOffMissing)
        {
            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Restore layer state", null, name) // not translated: the name of an edit, read by programs
                {
                    IsLayerLook = true,
                    IsViewOrState = true,
                },
            };
            c.OpenUndoStep();
            c.Apply(planned, s => CadLayerStates.Restore(s.Database, name, turnOffMissing));
        }

        /// <summary>
        /// A state restored into one viewport of a layout as overrides of its layers and layers frozen there, an edit of the
        /// command's step: the layers themselves are left alone.
        /// </summary>
        private static void RestoreLayerStateInViewport(
            CadCommandContext c,
            string name,
            DxfViewport viewport,
            bool turnOffMissing
        )
        {
            string handle = viewport.Handle;
            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Restore layer state in " + handle, null, name), // not translated: the name of an edit, read by programs
                new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "VP Freeze", null, name), // not translated: the name of an edit, read by programs
            };
            c.OpenUndoStep();
            c.Apply(planned, s =>
                CadLayerStates.RestoreAsOverrides(
                    s.Database,
                    name,
                    (DxfViewport)s.Document.FindEntity(handle),
                    turnOffMissing
                )
            );
        }

        /// <summary>The states of a .las file read in, an edit of the command's step; what it says where it cannot, else null.</summary>
        private static string ImportLayerStates(CadCommandContext c, string typed, out List<string> read)
        {
            read = new List<string>();
            string path = typed;
            string text;

            try
            {
                // A name with characters no path takes (<> mm) is refused as a file not found, not thrown.
                path = CadLayerStates.LasPath(c.Document, typed);
                CadShareProbe.Shared.Demand(path);
                text = File.ReadAllText(path);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Debug(
                    "CadCommands: the layer states file " + path + " could not be read: " + exception.Message
                );
                return CadTexts.Format("cmd.layer-states.cannot-find-file", path);
            }

            List<string> names = null;
            c.OpenUndoStep();
            CadGroupMark mark = c.Document.MarkGroup();
            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Import layer states", null, path) }, // not translated: the name of an edit, read by programs
                s => names = CadLayerStates.Import(s.Database, text)
            );

            if (names == null)
            {
                c.Document.BackTo(mark);
                return CadTexts.Format("cmd.layer-states.the-file-is-not-a-layer", path);
            }

            read = names;
            return null;
        }

        /// <summary>A state written to a .las file as AutoCAD's Export writes it; what it says where it cannot, else null.</summary>
        private static string ExportLayerState(CadCommandContext c, string name, string typed)
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                return dryRun;
            }

            string path = typed;

            try
            {
                // A name with characters no path takes (<> mm) is refused as a file not written, not thrown.
                path = CadLayerStates.LasPath(c.Document, typed);
                CadSettingsFile.ReplacingText(
                    path,
                    CadLayerStates.ExportText(c.Database, name),
                    new System.Text.UTF8Encoding(false)
                );
                return null;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Warn(
                    "CadCommands: the layer state " + name + " could not be written to " + path + ".",
                    exception
                );
                return CadTexts.Format("cmd.layer-states.cannot-write-file", path);
            }
        }
    }
}
