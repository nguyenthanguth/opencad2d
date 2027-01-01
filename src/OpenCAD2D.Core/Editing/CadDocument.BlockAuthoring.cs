using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The authoring edits of the Block Editor, as AutoCAD 2021's: the visibility states of the block open (BVSTATE) and the
    /// objects they show (BVHIDE, BVSHOW), and the parameters and actions taken out of it. Each is an edit of the document, one
    /// undo step of its own or a part of the command's that makes it; the work on the evaluation graph is the library's
    /// (<see cref="DxfBlockVisibility"/>, <see cref="DxfBlockAuthoring"/>).
    /// </summary>
    public sealed partial class CadDocument
    {
        /// <summary>Why a visibility edit cannot be made now; null where it can: the editor is not open on a block, or the block has no visibility parameter.</summary>
        private string VisibilityRefused()
        {
            CadBlockEditor editor = _blockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                return CadTexts.Get("error.document.the-block-editor-is-not-open");
            }

            return !editor.Space.Block.GetVisibilityStates().Any()
                ? CadTexts.Get("error.document.no-visibility-parameter-present")
                : null;
        }

        /// <summary>
        /// Adds a visibility state to the block open, as the New of BVSTATE does: named as given, showing no object, every object the
        /// visibility parameter governs, or what the current state shows; it goes last in the list. The state shown is not changed.
        /// </summary>
        /// <param name="name">The name of the new state.</param>
        /// <param name="how">What the new state shows: "Hide all", "Show all" or "Current visibility".</param>
        /// <returns>What came of it: refused where the editor is not open on a block, the block has no visibility parameter, or
        /// the name is empty, of more than a line or another state's.</returns>
        internal CadEditResult AddVisibilityState(string name, string how)
        {
            string refused = VisibilityRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;
            string blockName = editor.Name;
            string current = editor.VisibilityState;
            DxfBlockVisibility.NewState mode =
                string.Equals(how, "Show all", StringComparison.OrdinalIgnoreCase) ? DxfBlockVisibility.NewState.ShowAll
                : string.Equals(how, "Current visibility", StringComparison.OrdinalIgnoreCase)
                    ? DxfBlockVisibility.NewState.Copy
                : DxfBlockVisibility.NewState.HideAll;

            if (!DxfBlockVisibility.IsFreeName(editor.Space.Block, name))
            {
                return CadEditResult.Refuse(
                    string.IsNullOrWhiteSpace(name)
                        ? CadTexts.Get("error.document.please-specify-a-name-for-the")
                        : CadTexts.Format("error.document.the-visibility-state-already-exists", name.Trim())
                );
            }

            return ApplyEdit(
                "BVSTATE",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Visibility state", null, name.Trim()), // not translated: the name of an edit, read by programs
                },
                s => DxfBlockVisibility.Add(s.Database.BlockTable[blockName], name, mode, current)
            );
        }

        /// <summary>Renames a visibility state of the block open.</summary>
        /// <param name="name">The state to rename.</param>
        /// <param name="to">Its new name.</param>
        /// <returns>What came of it: refused where there is no such state or the new name is empty or another state's.</returns>
        internal CadEditResult RenameVisibilityState(string name, string to)
        {
            string refused = VisibilityRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;
            string blockName = editor.Name;

            if (!editor.VisibilityStates.Any(n => string.Equals(n, name?.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.invalid-visibility-state"));
            }

            if (string.IsNullOrWhiteSpace(to) || to.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.invalid-name-for-a-visibility-state"));
            }

            if (
                !string.Equals(name.Trim(), to.Trim(), StringComparison.OrdinalIgnoreCase)
                && !DxfBlockVisibility.IsFreeName(editor.Space.Block, to)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.document.the-visibility-state-already-exists-not", to.Trim())
                );
            }

            string oldState = editor.VisibilityState;
            string newState = to.Trim();
            bool wasCurrent = string.Equals(oldState, name.Trim(), StringComparison.OrdinalIgnoreCase);
            CadEditResult result = ApplyEdit(
                "BVSTATE",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Visibility state", name.Trim(), newState), // not translated: the name of an edit, read by programs
                },
                s =>
                {
                    DxfBlockVisibility.Rename(s.Database.BlockTable[blockName], name, to);

                    if (wasCurrent)
                    {
                        s.Record(
                            new CadEditRecord(
                                CadEditRecordKind.SettingChanged,
                                null,
                                "Visibility state shown", // not translated: the name of an edit, read by programs
                                oldState,
                                newState
                            )
                            {
                                InMemory = true,
                                Replay = (document, forward) =>
                                    document._blockEditor?.ShowState(forward ? newState : oldState),
                            }
                        );
                    }
                }
            );

            if (result.Succeeded && wasCurrent)
            {
                _blockEditor.ShowState(newState);
            }

            return result;
        }

        /// <summary>Deletes visibility states of the block open, as the Delete of BVSTATE does.</summary>
        /// <param name="names">The states to delete.</param>
        /// <returns>What came of it: refused where one is the state shown ("Cannot delete the current visibility state."), is not
        /// one, or would be the last the block has; nothing is deleted then.</returns>
        internal CadEditResult DeleteVisibilityStates(IReadOnlyList<string> names)
        {
            string refused = VisibilityRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;
            string blockName = editor.Name;
            var found = new List<string>();

            foreach (string name in names)
            {
                string state = editor.VisibilityStates.FirstOrDefault(n =>
                    string.Equals(n, name?.Trim(), StringComparison.OrdinalIgnoreCase)
                );

                if (state == null)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.document.invalid-visibility-state"));
                }

                if (string.Equals(state, editor.VisibilityState, StringComparison.Ordinal))
                {
                    return CadEditResult.Refuse(
                        CadTexts.Get("error.document.cannot-delete-the-current-visibility-state")
                    );
                }

                if (!found.Contains(state))
                {
                    found.Add(state);
                }
            }

            if (found.Count >= editor.VisibilityStates.Count)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.only-one-visibility-state-defined-for"));
            }

            return ApplyEdit(
                "BVSTATE",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Visibility state", // not translated: the name of an edit, read by programs
                        string.Join(",", found),
                        null
                    ),
                },
                s =>
                {
                    foreach (string state in found)
                    {
                        DxfBlockVisibility.Delete(s.Database.BlockTable[blockName], state);
                    }
                }
            );
        }

        /// <summary>Moves a visibility state of the block open up or down the list, as the Move Up and Move Down of BVSTATE's dialog do.</summary>
        /// <param name="name">The state to move.</param>
        /// <param name="places">How many places: negative up, positive down.</param>
        /// <returns>What came of it: refused where there is no such state.</returns>
        internal CadEditResult MoveVisibilityState(string name, int places)
        {
            string refused = VisibilityRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;
            string blockName = editor.Name;

            if (!editor.VisibilityStates.Any(n => string.Equals(n, name?.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.invalid-visibility-state"));
            }

            return ApplyEdit(
                "BVSTATE",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Visibility state order", // not translated: the name of an edit, read by programs
                        null,
                        name.Trim()
                    ),
                },
                s => DxfBlockVisibility.Move(s.Database.BlockTable[blockName], name, places)
            );
        }

        /// <summary>
        /// Shows or hides objects of the block open in the state shown or in every state, as BVSHOW and BVHIDE do: an object the
        /// visibility parameter does not govern is governed by hiding it, shown in the states that are not asked to hide it.
        /// </summary>
        /// <param name="handles">The handles of the objects.</param>
        /// <param name="visible">True to show them, false to hide them.</param>
        /// <param name="allStates">Whether the change is made in every state, else in the state shown.</param>
        /// <returns>What came of it: refused where the block has no visibility parameter or an object is not of the block.</returns>
        internal CadEditResult SetObjectVisibility(IReadOnlyList<string> handles, bool visible, bool allStates)
        {
            string refused = VisibilityRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;
            string blockName = editor.Name;
            string state = allStates ? null : editor.VisibilityState;
            var entities = new List<DxfEntity>();

            foreach (string handle in handles)
            {
                DxfEntity entity = FindEntity(handle);

                if (
                    entity == null
                    || !string.Equals(entity.OwnerHandle, editor.Space.Block.Handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return CadEditResult.Refuse(CadTexts.Format("error.document.the-entity-is-not-in-the", handle));
                }

                entities.Add(entity);
            }

            var records = new List<CadEditRecord>
            {
                new CadEditRecord(
                    CadEditRecordKind.TableChanged,
                    null,
                    "Object visibility", // not translated: the name of an edit, read by programs
                    null,
                    visible ? "Visible" : "Invisible"
                ),
            };
            CadEditResult result = ApplyEdit(visible ? "BVSHOW" : "BVHIDE", records, s =>
            {
                DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                DxfBlockVisibility.SetVisible(
                    block,
                    handles.Select(h => FindEntity(h)).Where(e => e != null),
                    state,
                    visible
                );
            });

            if (result.Succeeded)
            {
                // The editor shows the state again, as the entities it hides or shows have changed.
                RedrawBlockEditor(editor);
            }

            return result;
        }

        /// <summary>
        /// Erases parameters and actions of the block open, as ERASE does in AutoCAD's Block Editor: a parameter with its grips and
        /// the actions that follow it, an action alone.
        /// </summary>
        /// <param name="handles">The handles of the elements.</param>
        /// <returns>What came of it: refused where the editor is not open on a block, a handle is of no element, or a parameter is
        /// an input of a lookup table or a block properties table.</returns>
        internal CadEditResult EraseBlockElements(IReadOnlyList<string> handles)
        {
            CadBlockEditor editor = _blockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-block-editor-is-not-open"));
            }

            string blockName = editor.Name;
            var wanted = new List<string>();

            foreach (string handle in handles)
            {
                if (editor.ElementOf(handle) == null)
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.document.the-block-has-no-parameter-or", handle)
                    );
                }

                wanted.Add(handle);
            }

            if (wanted.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return ApplyEdit(
                "ERASE",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Erase parameters and actions", // not translated: the name of an edit, read by programs
                        string.Join(",", wanted),
                        null
                    ),
                },
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];

                    foreach (string handle in wanted)
                    {
                        // An element already gone with its parameter is passed over.
                        DxfBlockElement element = CadBlockAuthoring.Find(block, handle);

                        if (element != null)
                        {
                            DxfDynamicBlockWriter.Erase(block, element.Node);
                        }
                    }
                }
            );
        }

        /// <summary>
        /// MOVE of parameters and actions of the block open: a parameter with its points, its label and its grips, an action its
        /// bar. One undo step.
        /// </summary>
        /// <param name="handles">The handles of the parameters and actions.</param>
        /// <param name="by">How far they are moved, millimetres.</param>
        /// <returns>What came of it: refused where the editor is not open on a block or a handle is of no element.</returns>
        internal CadEditResult MoveBlockElements(IReadOnlyList<string> handles, GeoVector3 by)
        {
            CadBlockEditor editor = _blockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-block-editor-is-not-open"));
            }

            string blockName = editor.Name;

            foreach (string handle in handles)
            {
                if (editor.ElementOf(handle) == null)
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.document.the-block-has-no-parameter-or", handle)
                    );
                }

                // It measures the geometry its constraints hold, so it stays where that is.
                if (editor.ElementOf(handle).Constraint != null)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.document.a-constraint-parameter-is-not-moved"));
                }
            }

            return ApplyEdit(
                "MOVE",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Move parameters and actions", // not translated: the name of an edit, read by programs
                        string.Join(",", handles),
                        null
                    ),
                },
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];

                    List<DxfBlockElement> moved = handles.Select(h => CadBlockAuthoring.Find(block, h)).ToList();
                    var parameters = new HashSet<int>(moved.Where(e => e.IsParameter).Select(e => e.Node));

                    foreach (string handle in handles)
                    {
                        DxfBlockElement element = CadBlockAuthoring.Find(block, handle);
                        DxfDynamicBlockWriter.Move(element, by);

                        // A stretch moved with its parameter takes its frame with it; its bar moved alone leaves it.
                        if (!element.IsParameter && parameters.Contains(element.ParameterNode))
                        {
                            DxfDynamicBlockWriter.MoveFrame(CadBlockAuthoring.Find(block, handle), by);
                        }
                    }
                }
            );
        }

        /// <summary>
        /// COPY of parameters and actions of the block open. A parameter is copied with its grips, under the next free name and
        /// labels; an action follows the copy of its parameter where that was copied too, and works on the copies of its
        /// objects, else on what it did before. What a block has one of (visibility, alignment, base point, block table) and a
        /// lookup action are not copied; the rest are. One undo step.
        /// </summary>
        /// <param name="handles">The handles of the parameters and actions.</param>
        /// <param name="by">How far the copies stand from them, millimetres.</param>
        /// <param name="objects">The handles of the objects copied with them, each to its copy's.</param>
        /// <param name="made">The handles of the copies.</param>
        /// <param name="left">The names of the elements asked for that are not copied.</param>
        /// <returns>What came of it: refused where the editor is not open on a block or a handle is of no element.</returns>
        internal CadEditResult CopyBlockElements(
            IReadOnlyList<string> handles,
            GeoVector3 by,
            IReadOnlyDictionary<string, string> objects,
            out List<string> made,
            out List<string> left
        )
        {
            var copies = new List<string>();
            made = copies;
            var skipped = new List<string>();
            var copied = new List<string>();
            left = skipped;
            CadBlockEditor editor = _blockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-block-editor-is-not-open"));
            }

            string blockName = editor.Name;

            foreach (string handle in handles)
            {
                CadAuthoringElement element = editor.ElementOf(handle);

                if (element == null)
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.document.the-block-has-no-parameter-or", handle)
                    );
                }

                switch (element.Kind)
                {
                    case DxfBlockElementKind.Visibility:
                    case DxfBlockElementKind.Alignment:
                    case DxfBlockElementKind.BasePoint:
                    case DxfBlockElementKind.BlockTable:
                    case DxfBlockElementKind.OtherParameter:
                    case DxfBlockElementKind.LookupAction:
                    case DxfBlockElementKind.OtherAction:
                        // A block of a sample drawing may hold an element with no name; it is named by its kind.
                        skipped.Add(element.Name.Length > 0 ? element.Name : element.TypeName);
                        break;
                    default:
                        copied.Add(handle);
                        break;
                }
            }

            if (copied.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            // Parameters first, so that an action copied with its parameter finds the copy, and flips last, so that a flip that
            // holds other actions finds theirs.
            List<string> ordered = copied
                .OrderBy(h =>
                    editor.ElementOf(h).IsParameter ? 0
                    : editor.ElementOf(h).Kind == DxfBlockElementKind.FlipAction ? 2
                    : 1
                )
                .ToList();

            return ApplyEdit(
                "COPY",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Copy parameters and actions", // not translated: the name of an edit, read by programs
                        string.Join(",", copied),
                        null
                    ),
                },
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                    var nodes = new Dictionary<int, int>();

                    foreach (string handle in ordered)
                    {
                        DxfBlockElement source = CadBlockAuthoring.Find(block, handle);
                        int node = source.IsParameter
                            ? DxfDynamicBlockWriter.CopyParameter(source, by)
                            : DxfDynamicBlockWriter.CopyAction(source, by, nodes, objects);

                        nodes[source.Node] = node;
                        copies.Add(DxfBlockAuthoring.Elements(block).Find(e => e.Node == node).Handle);
                    }
                }
            );
        }

        /// <summary>
        /// BCONSTRUCTION's Convert and Revert: makes objects of the block open construction geometry, or gives it back as
        /// ordinary geometry. One undo step; objects that are so already are passed over.
        /// </summary>
        /// <param name="handles">The handles of the objects.</param>
        /// <param name="convert">Whether to convert them, else to revert them.</param>
        /// <param name="changed">How many objects were changed.</param>
        /// <returns>What came of it: refused where the editor is not open on a block or an object is not in it.</returns>
        internal CadEditResult SetConstructionGeometry(IReadOnlyList<string> handles, bool convert, out int changed)
        {
            changed = 0;
            CadBlockEditor editor = _blockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-block-editor-is-not-open"));
            }

            var wanted = new List<string>();

            foreach (string handle in handles)
            {
                DxfEntity entity = FindEntity(handle);

                if (
                    entity == null
                    || !string.Equals(entity.OwnerHandle, editor.Space.Block.Handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return CadEditResult.Refuse(CadTexts.Format("error.document.the-entity-is-not-in-the", handle));
                }

                if (CadConstructionGeometry.Is(entity) != convert && !wanted.Contains(handle))
                {
                    wanted.Add(handle);
                }
            }

            if (wanted.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string blockName = editor.Name;
            CadEditResult result = ApplyEdit(
                "BCONSTRUCTION",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Construction geometry", // not translated: the name of an edit, read by programs
                        null,
                        convert ? "Convert" : "Revert"
                    ),
                },
                s =>
                {
                    foreach (string handle in wanted)
                    {
                        DxfEntity entity = s.Document.FindEntity(handle);

                        if (convert)
                        {
                            CadConstructionGeometry.Convert(entity);
                        }
                        else
                        {
                            CadConstructionGeometry.Revert(entity);
                        }
                    }

                    if (!convert)
                    {
                        DxfBlockVisibility.KeepFirstState(s.Database.BlockTable[blockName]);
                    }
                }
            );

            if (result.Succeeded)
            {
                changed = wanted.Count;
                RedrawBlockEditor(editor);
            }

            return result;
        }

        /// <summary>
        /// BATTORDER's OK: the attribute definitions of the block open put in the order of the handles, those not named
        /// following as they stand, constant ones left where they are. One undo step; the same order writes nothing.
        /// </summary>
        /// <param name="handles">The handles of definitions of the block that are not constant.</param>
        /// <returns>What came of it: refused where the editor is not open on a block.</returns>
        internal CadEditResult SetAttributeOrder(IReadOnlyList<string> handles)
        {
            CadBlockEditor editor = _blockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-block-editor-is-not-open"));
            }

            List<string> held = editor
                .Space.Block.OfType<DxfAttributeDefinition>()
                .Where(d => !d.IsErased && !d.Constant)
                .Select(d => d.Handle)
                .ToList();
            List<string> order = handles
                .Where(h => held.Contains(h, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            order.AddRange(held.Where(h => !order.Contains(h, StringComparer.OrdinalIgnoreCase)));

            if (order.SequenceEqual(held, StringComparer.OrdinalIgnoreCase))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string blockName = editor.Name;
            CadEditResult result = ApplyEdit(
                "BATTORDER",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Attribute order", null, blockName) // not translated: the name of an edit, read by programs
                    {
                        RedefinesBlock = true,
                    },
                },
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                    List<DxfAttributeDefinition> now = block.OfType<DxfAttributeDefinition>().ToList();
                    MoveToEndOfBlock(
                        order.Select(h =>
                            now.First(d => string.Equals(d.Handle, h, StringComparison.OrdinalIgnoreCase))
                        )
                    );
                }
            );

            if (result.Succeeded)
            {
                RedrawBlockEditor(editor);
            }

            return result;
        }

        /// <summary>
        /// Moves definitions to the end of the block they are in already, one after the other, which keeps each one's handle,
        /// all that hangs on it and its place in the block's draw order.
        /// </summary>
        internal static void MoveToEndOfBlock(IEnumerable<DxfAttributeDefinition> definitions)
        {
            foreach (DxfAttributeDefinition definition in definitions)
            {
                definition.Bind(definition.Item.File.Move(definition.Item, definition.Item.Space));
            }
        }

        /// <summary>BCONSTRUCTION's Show all and Hide all: whether the editor draws the construction geometry. No edit.</summary>
        internal void ShowConstructionGeometry(bool show)
        {
            CadBlockEditor editor = _blockEditor;
            editor.ConstructionHidden = !show;
            RedrawBlockEditor(editor);
            Selection.Clear();
            RaiseChanged(
                new CadDocumentChangedEventArgs(
                    CadChangeKind.Regen,
                    null,
                    Array.Empty<string>(),
                    new[] { editor.Space },
                    false
                )
            );
        }

        // The editor's space drawn again whole, where what it shows of the block has changed.
        private void RedrawBlockEditor(CadBlockEditor editor)
        {
            ForgetPreviewDisplay();
            _displays.Remove(editor.Space);
            _indexes.Remove(editor.Space);
            _stale.Remove(editor.Space);
            ForgetOffTextExtents();
        }
    }
}
