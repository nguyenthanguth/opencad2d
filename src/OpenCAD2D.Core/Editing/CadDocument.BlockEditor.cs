using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The Block Editor, as AutoCAD 2021's BEDIT: a block of the drawing (or model space itself, as &lt;Current Drawing&gt;)
    /// shown alone in a space of its own, where every drawing and modify command works on the block's entities.
    /// </summary>
    /// <remarks>
    /// The edits are written into the block at once and each is a step of undo, as in AutoCAD; undo stops at the state the
    /// block was opened or last saved in. Save Block (BSAVE) makes them final: the steps of the session so far become one,
    /// "BEDIT", and every INSERT of the block is drawn anew; closing without saving puts the block's definition back as it
    /// stood when the block was opened or last saved, and keeps the layers, styles and variables set in the editor. After the editor closes, one undo takes back the whole session. A door of 4 objects
    /// opened, given a fifth line and saved, is one step "BEDIT" that every INSERT of the door shows with its five; a dynamic
    /// panel given a circle and saved has each INSERT of Width 150 or 200 placing a new *U block, stretched to its width,
    /// with the circle.
    /// </remarks>
    public sealed partial class CadDocument
    {
        private CadBlockEditor _blockEditor;
        private bool _modifiedBeforeBlockEditor;

        /// <summary>Raised when the Block Editor opens, closes, or turns to another block (Save Block As).</summary>
        public event EventHandler BlockEditorChanged;

        /// <summary>Gets the Block Editor open on this drawing; null where none is.</summary>
        public CadBlockEditor BlockEditor => _blockEditor;

        /// <summary>The step undo stops at: where the Block Editor opened or last saved, else the first.</summary>
        private int UndoFloor => Math.Max(_blockEditor?.Floor ?? _refEdit?.Floor ?? 0, _undoLimit);

        /// <summary>The number of steps done, which undo takes back one by one.</summary>
        internal int UndoPosition => _position;

        /// <summary>Gets whether a step from <paramref name="position"/> to the one done last holds an edit: the steps of commands that changed nothing do not.</summary>
        internal bool HasEditsSince(int position)
        {
            for (int i = Math.Max(position, 0); i < _position; i++)
            {
                if (!_steps[i].IsEmpty)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The spaces of the tabs and, while it is open, the Block Editor's, which edits find by name as the others.</summary>
        internal List<CadSpace> AllSpaces
        {
            get
            {
                lock (_handleLock)
                {
                    var all = new List<CadSpace>(_spaces);

                    if (_blockEditor != null && !all.Contains(_blockEditor.Space))
                    {
                        all.Add(_blockEditor.Space);
                    }

                    return all;
                }
            }
        }

        /// <summary>Whether the Block Editor is open on the block of a name, whose entities its space then shows as its own.</summary>
        private bool EditsBlock(string block) =>
            _blockEditor != null
            && !_blockEditor.IsCurrentDrawing
            && string.Equals(_blockEditor.Name, block, StringComparison.OrdinalIgnoreCase);

        /// <summary>The Block Editor's space where the name is its own (<c>Block Editor: DOOR</c>), which no tab has; else null.</summary>
        internal CadSpace EditorSpaceNamed(string name) =>
            _blockEditor != null && string.Equals(_blockEditor.Space.Name, name, StringComparison.OrdinalIgnoreCase)
                ? _blockEditor.Space
                : null;

        /// <summary>The space of a name, the Block Editor's among them; null for none or a null name.</summary>
        private CadSpace SpaceNamed(string name) =>
            name == null ? null : AllSpaces.Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Opens the Block Editor on a block, as BEDIT: the block shown alone in a space of its own, made the current space;
        /// a name the drawing has no block of makes a new, empty block, its origin at (0, 0); &lt;Current Drawing&gt; opens
        /// model space itself. The selection is let go. The editor works in the World UCS, as AutoCAD's does, and UCS refuses
        /// to change it; closing the editor, whichever way, puts the UCS of model space back (<see cref="CadUcsManager"/>).
        /// </summary>
        /// <param name="name">The name of the block, or <see cref="CadBlockEditor.CurrentDrawing"/>.</param>
        /// <returns>What came of it: refused where the editor is open already ("Not allowed in the Block Editor."), a command's
        /// group of edits is open, the name is not one AutoCAD takes, or it names a layout, an external reference or an
        /// anonymous block.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public CadEditResult OpenBlockEditor(string name)
        {
            ThrowIfInObjectHandler(nameof(OpenBlockEditor));

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            name = name.Trim();

            if (_blockEditor != null)
            {
                return CadEditResult.Refuse(CadBlockEditor.NotAllowedSaid);
            }

            if (_refEdit != null)
            {
                return CadEditResult.Refuse(_refEdit.NotAllowedFor("BEDIT"));
            }

            if (_groupDepth > 0)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.a-command-is-running-end-it"));
            }

            bool whole = string.Equals(name, CadBlockEditor.CurrentDrawing, StringComparison.OrdinalIgnoreCase);

            if (!whole && !CadCommands.IsBlockName(name))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.invalid-block-name"));
            }

            bool exists = !whole && Database.BlockTable.Has(name);

            if (exists)
            {
                DxfBlockTableRecord found = Database.BlockTable[name];

                if (
                    found.IsLayout
                    || found.IsAnonymous
                    || found.IsFromExternalReference
                    || found.Name.StartsWith("*", StringComparison.Ordinal)
                )
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.document.the-block-cannot-be-edited-in", found.Name)
                    );
                }

                name = found.Name;
            }

            EnsureStart();
            bool modifiedBeforeBlockEditor = _modifiedSinceSave;
            int start = _position;

            // The drawing before BEDIT, which closing a new block without saving reads back: UNDO Control None lets go of the drawings below
            // the step that makes the block, so it is kept here.
            KeptState startState = _states[start];

            if (!whole && !exists)
            {
                string made = name;
                CadEditResult result = ApplyEdit(
                    "BEDIT",
                    new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "New block", null, made) }, // not translated: the name of an edit, read by programs
                    s =>
                    {
                        var record = new DxfBlockTableRecord { Name = made, Origin = new GeoPoint3(0.0, 0.0, 0.0) };
                        s.Database.BlockTable.Add(record);
                        DxfUnits units = s.Database.Insunits;
                        KeepValue(() => record.Units = units, record.Units != units);
                    }
                );

                if (!result.Succeeded)
                {
                    return result;
                }

                _states[start] = startState;
            }

            CadSpace space = whole
                ? ModelSpace
                : new CadSpace(this, CadBlockEditor.SpacePrefix + name, true, Database.BlockTable[name], null);
            _modifiedBeforeBlockEditor = modifiedBeforeBlockEditor;
            Show(
                new CadBlockEditor(
                    this,
                    whole ? CadBlockEditor.CurrentDrawing : name,
                    space,
                    !whole && !exists,
                    start,
                    _position,
                    CurrentSpace
                )
            );
            _blockEditor.WasDynamic = !whole && space.Block.IsDynamicBlock;
            Ucs.EnterBlockEditor();
            GeometryHelperLog.Info("CadDocument: the Block Editor opened " + _blockEditor.Name + ".");
            return CadEditResult.Done(Array.Empty<CadEditRecord>());
        }

        /// <summary>
        /// Shows another visibility state of the block open in the Block Editor, as AutoCAD's Visibility State box: the
        /// entities the state hides are no longer drawn or picked, those it shows and those no state lists are. A view of the
        /// block, not an edit of it: nothing is written and no undo step made.
        /// </summary>
        /// <param name="state">The name of the state, one of <see cref="CadBlockEditor.VisibilityStates"/>.</param>
        /// <returns>What came of it: refused where the editor is not open or the block has no state of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public CadEditResult SetBlockEditorVisibilityState(string state)
        {
            ThrowIfInObjectHandler(nameof(SetBlockEditorVisibilityState));

            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            CadBlockEditor editor = _blockEditor;

            if (editor == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.the-block-editor-is-not-open-2"));
            }

            string found = null;

            foreach (string name in editor.VisibilityStates)
            {
                if (string.Equals(name, state.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    found = name;
                }
            }

            if (found == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.document.the-block-has-no-visibility-state", editor.Name, state)
                );
            }

            editor.ShowState(found);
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
            return CadEditResult.Done(Array.Empty<CadEditRecord>());
        }

        private bool _showHidden;

        /// <summary>
        /// Gets or sets whether the Block Editor draws the objects its visibility state hides, greyed, to be seen and picked, as
        /// AutoCAD's BVMODE of 1; false, BVMODE 0, leaves them out. Not saved with the drawing.
        /// </summary>
        internal bool ShowHiddenObjects
        {
            get => _showHidden;
            set
            {
                if (_showHidden == value)
                {
                    return;
                }

                _showHidden = value;

                if (_blockEditor == null)
                {
                    return;
                }

                RedrawBlockEditor(_blockEditor);
                Selection.Clear();
                RaiseChanged(
                    new CadDocumentChangedEventArgs(
                        CadChangeKind.Regen,
                        null,
                        Array.Empty<string>(),
                        new[] { _blockEditor.Space },
                        false
                    )
                );
            }
        }

        /// <summary>
        /// The handles of the entities of a block a space draws that the Block Editor's visibility state shows and hides, as
        /// <see cref="CadBlockEditor.StateSets"/> gives them; false where the block is not the one open or has no state.
        /// </summary>
        internal bool StateSetsOf(DxfBlockTableRecord block, out HashSet<string> shown, out HashSet<string> hidden)
        {
            shown = null;
            hidden = null;
            return _blockEditor != null
                && ReferenceEquals(_blockEditor.Space.Block, block)
                && _blockEditor.StateSets(out shown, out hidden);
        }

        /// <summary>
        /// Saves the block open in the Block Editor, as BSAVE: its edits made final, every INSERT of it drawn anew (their
        /// attributes are not synchronised, as AutoCAD's ATTSYNC is not run), the anonymous *U blocks the INSERTs of a dynamic
        /// block place worked out anew from it at their values, as AutoCAD's <c>UpdateAnonymousBlocks</c> works them, and the
        /// steps of the session so far one undo step, "BEDIT". Undo inside the editor then stops here. For &lt;Current Drawing&gt;
        /// model space keeps its edits.
        /// </summary>
        /// <returns>What came of it: refused where the editor is not open or a command's group of edits is; done with no
        /// record where nothing was changed since the block was opened or last saved.</returns>
        public CadEditResult SaveBlock()
        {
            ThrowIfInObjectHandler(nameof(SaveBlock));

            string refused = BlockEditorRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;

            if (!editor.HasUnsavedChanges)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            UpdateAnonymousBlocks(editor);

            if (!editor.IsCurrentDrawing)
            {
                // The dimensions of the space tied into the INSERTs of the block follow what was saved, a step the save merges.
                var saved = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, editor.Name) // not translated: the name of an edit, read by programs
                {
                    RedrawsUsersOfBlock = !editor.Space.Block.IsDynamicBlock,
                };
                ApplyEdit("BSAVE", new[] { saved }, s => { });
            }

            var redrawn = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, editor.Name) // not translated: the name of an edit, read by programs
            {
                // Only the references to the block, and the blocks that place it, are drawn again; where the editor holds the
                // drawing itself no block is saved, and the INSERTs of a dynamic block name a *U block of their own.
                RedrawsUsersOfBlock = !editor.IsCurrentDrawing && !editor.Space.Block.IsDynamicBlock,
                RedefinesBlock = !editor.IsCurrentDrawing,
            };
            RestoreSessionStart(editor);
            Merge(editor.Start, "BEDIT", redrawn);
            editor.Saved();
            Announce(CadChangeKind.Edit, "BSAVE", new[] { redrawn });
            GeometryHelperLog.Info("CadDocument: the Block Editor saved " + editor.Name + ".");
            return CadEditResult.Done(new[] { redrawn });
        }

        /// <summary>
        /// Works out anew the anonymous *U blocks the INSERTs of a dynamic block place, from the block as it is saved, as
        /// AutoCAD's <c>UpdateAnonymousBlocks</c> does when its Block Editor saves one: each INSERT keeps its values and places a
        /// new *U block, those that shared one sharing the new one. A step of its own, which the save merges into "BEDIT". A
        /// block the library does not work out keeps its *U blocks as they were.
        /// </summary>
        private void UpdateAnonymousBlocks(CadBlockEditor editor)
        {
            bool dynamic = !editor.IsCurrentDrawing && editor.Space.Block.IsDynamicBlock;

            if (editor.IsCurrentDrawing || !dynamic && !editor.WasDynamic)
            {
                return;
            }

            editor.WasDynamic = true;

            string name = editor.Name;
            ApplyEdit(
                "BSAVE",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Update anonymous blocks", null, name), // not translated: the name of an edit, read by programs
                },
                s =>
                {
                    if (dynamic)
                    {
                        UpdateAnonymousBlocksOf(s.Database, name);
                        return;
                    }

                    try
                    {
                        // Every parameter was taken out: the block references place the block itself again.
                        DxfDynamicBlockRepresentation.Release(s.Database.BlockTable[name]);
                    }
                    catch (NotSupportedException exception)
                    {
                        LogKept(name, exception);
                    }
                }
            );
        }

        /// <summary>The *U blocks of a dynamic block worked out anew from it, run inside an edit.</summary>
        private static void UpdateAnonymousBlocksOf(DxfDatabase database, string name)
        {
            try
            {
                // The objects erased are no longer governed by the visibility parameter nor shown by a state.
                DxfBlockVisibility.Prune(database.BlockTable[name]);
                List<string> made = DxfDynamicBlockRepresentation.UpdateAnonymous(database.BlockTable[name]);

                if (made.Count > 0)
                {
                    GeometryHelperLog.Debug(
                        "CadDocument: the anonymous blocks of " + name + " made anew: " + string.Join(", ", made) + "."
                    );
                }
            }
            catch (NotSupportedException exception)
            {
                LogKept(name, exception);
            }
        }

        private static void LogKept(string name, Exception exception) =>
            GeometryHelperLog.Debug(
                "CadDocument: the anonymous blocks of " + name + " were left as they were: " + exception.Message
            );

        /// <summary>
        /// Saves the content of the Block Editor as a new block, as BSAVEAS: the block opened is read back as it was opened or
        /// last saved, the new one holds the content as it is now with the base point, unit, description and flags of the block
        /// opened, and the editor goes on with the new block. The session stays one undo step.
        /// </summary>
        /// <param name="name">The name of the new block.</param>
        /// <returns>What came of it: refused where the editor is not open, a command's group of edits is open, the name is not
        /// one AutoCAD takes or a block of it exists already.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public CadEditResult SaveBlockAs(string name)
        {
            ThrowIfInObjectHandler(nameof(SaveBlockAs));

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string refused = BlockEditorRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            name = name.Trim();

            if (!CadCommands.IsBlockName(name))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.invalid-block-name"));
            }

            if (Database.BlockTable.Has(name))
            {
                return CadEditResult.Refuse(CadTexts.Format("error.document.block-already-exists", name));
            }

            CadBlockEditor editor = _blockEditor;

            // The content as it stands, kept in the drawing as it is now, which the one read back no longer holds.
            DxfDatabase edited = Database;
            List<DxfEntity> content = editor.Space.Block.Where(e => !e.IsErased).ToList();
            GeoPoint3 origin = editor.IsCurrentDrawing ? Database.Insbase : editor.Space.Block.Origin;
            DxfBlockTableRecord from = editor.IsCurrentDrawing ? null : editor.Space.Block;
            DxfUnits units = from?.Units ?? Database.Insunits;

            // Preserve pre-discard undo stack references (no DXF serialization) so a failed ApplyEdit of an existing
            // block restores all unsaved edits intact.
            int target = editor.DiscardTarget;
            List<CadUndoStep> savedSteps = target < _position ? _steps.GetRange(target, _position - target) : null;
            List<KeptState> savedStates = target < _position ? _states.GetRange(target + 1, _position - target) : null;
            int savedSavedPos = _savedPosition;
            bool savedModified = _modifiedSinceSave;
            List<int> savedMarks = target < _position ? new List<int>(_undoMarks) : null;

            RestoreDiscardState(editor);
            RestoreSessionStart(editor);

            // The block opened goes back as closing without saving puts it, what else was made in the editor kept.
            DiscardBlock(editor, name);
            editor.Space.IsBlockEditor = false;
            CadEditResult result = ApplyEdit(
                "BSAVEAS",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "New block", null, name) }, // not translated: the name of an edit, read by programs
                s => AddBlockCopy(s.Database, edited, from, editor.Name, name, content, origin, units)
            );

            if (!result.Succeeded)
            {
                // The block opened is shown again as it was read back; a new one never saved is gone, and the editor with it.
                if (editor.IsCurrentDrawing || Database.BlockTable.Has(editor.Name))
                {
                    if (savedSteps != null)
                    {
                        // The step that kept the rest goes with it.
                        _steps.RemoveRange(target, _steps.Count - target);
                        _states.RemoveRange(target + 1, _states.Count - target - 1);
                        _steps.AddRange(savedSteps);
                        _states.AddRange(savedStates);
                        _position = _steps.Count;
                        _savedPosition = savedSavedPos;
                        _modifiedSinceSave = savedModified;
                        _undoMarks.Clear();
                        _undoMarks.AddRange(savedMarks);
                        Reload(savedStates[savedStates.Count - 1], null);
                        ReplaySettings();

                        foreach (CadUndoStep step in savedSteps)
                        {
                            MoveLayerSets(step, false);
                            MoveUcs(step.Records, false);
                            MoveSpaceAndViewport(step.Records, false);
                            MoveViews(step.Records, false);
                        }

                        Show(editor);
                        return result;
                    }

                    if (!editor.IsCurrentDrawing)
                    {
                        ViewHistory.ClearSpace(editor.Space);
                    }

                    Show(
                        new CadBlockEditor(
                            this,
                            editor.Name,
                            editor.IsCurrentDrawing ? ModelSpace : SpaceOf(editor.Name),
                            false,
                            editor.Start,
                            _position,
                            editor.Previous
                        )
                    );
                }
                else
                {
                    Leave(editor, false);
                }

                return result;
            }

            if (!editor.IsCurrentDrawing)
            {
                ViewHistory.ClearSpace(editor.Space);
            }

            var space = new CadSpace(this, CadBlockEditor.SpacePrefix + name, true, Database.BlockTable[name], null);
            var saved = new CadBlockEditor(this, name, space, false, editor.Start, _position, editor.Previous);
            var redrawn = new CadEditRecord(CadEditRecordKind.TableChanged, null, "New block", null, name); // not translated: the name of an edit, read by programs
            RestoreSessionStart(editor);
            Merge(editor.Start, "BEDIT", redrawn);
            saved.Saved();
            Show(saved);
            Announce(CadChangeKind.Edit, "BSAVEAS", new[] { redrawn });
            GeometryHelperLog.Info("CadDocument: the Block Editor saved " + editor.Name + " as " + name + ".");
            return CadEditResult.Done(new[] { redrawn });
        }

        /// <summary>
        /// Closes the Block Editor, as BCLOSE: the block saved first (<see cref="SaveBlock"/>) where asked, else its definition put
        /// back as it was opened or last saved (a new block never saved not made at all), the rest of the drawing kept as it
        /// stands: a layer made in the editor stays, as one step "BEDIT". The space shown before BEDIT is shown again.
        /// </summary>
        /// <param name="save">Whether the changes are saved; false discards them.</param>
        /// <returns>What came of it: refused where the editor is not open or a command's group of edits is.</returns>
        public CadEditResult CloseBlockEditor(bool save)
        {
            ThrowIfInObjectHandler(nameof(CloseBlockEditor));
            string refused = BlockEditorRefused();

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            CadBlockEditor editor = _blockEditor;
            CadEditResult result = CadEditResult.Done(Array.Empty<CadEditRecord>());

            if (save)
            {
                result = SaveBlock();
            }
            else
            {
                RestoreDiscardState(editor);
                RestoreSessionStart(editor);
                DiscardBlock(editor);
            }

            Leave(editor, save);
            return result;
        }

        /// <summary>Takes the Block Editor down: the space shown before BEDIT shown again, the selection let go.</summary>
        private void Leave(CadBlockEditor editor, bool saved)
        {
            lock (_handleLock)
            {
                _blockEditor = null;
                ForgetBlockUsers();
                _displays.Remove(editor.Space);
                _indexes.Remove(editor.Space);
                _stale.Remove(editor.Space);
                ForgetOffTextExtents();

                if (!editor.IsCurrentDrawing)
                {
                    ViewHistory.ClearSpace(editor.Space);
                }

                _byHandle = null;
                _blockByHandle = null;
            }

            Selection.Clear();
            AssignCurrentSpace(
                _spaces.Contains(editor.Previous) ? editor.Previous : ModelSpace,
                false,
                clearViewHistory: false
            );
            editor.Space.IsBlockEditor = false;
            Ucs.LeaveBlockEditor();

            // Undo reaches past where the editor opened again: the drawing it goes to is read ahead, as after a step.
            ReadAround();
            GeometryHelperLog.Info(
                "CadDocument: the Block Editor closed " + editor.Name + (saved ? ", saved." : ", not saved.")
            );
            BlockEditorChanged?.Invoke(this, EventArgs.Empty);
            RaiseChanged(
                new CadDocumentChangedEventArgs(
                    CadChangeKind.Regen,
                    null,
                    Array.Empty<string>(),
                    AllSpaces.ToArray(),
                    false
                )
            );
        }

        /// <summary>Why the Block Editor cannot save or close now; null where it can.</summary>
        private string BlockEditorRefused()
        {
            if (_blockEditor == null)
            {
                return CadTexts.Get("error.document.the-block-editor-is-not-open-2");
            }

            return _groupDepth > 0 ? CadTexts.Get("error.document.a-command-is-running-end-it") : null;
        }

        /// <summary>Makes an editor the one shown: its space current, the selection let go, the index of handles made again.</summary>
        private void Show(CadBlockEditor editor)
        {
            lock (_handleLock)
            {
                _blockEditor = editor;
                ForgetBlockUsers();
                editor.Space.IsBlockEditor = true;
                _displays.Remove(editor.Space);
                _indexes.Remove(editor.Space);
                _stale.Remove(editor.Space);
                ForgetOffTextExtents();
                _byHandle = null;
                _blockByHandle = null;
            }

            Selection.Clear();
            AssignCurrentSpace(editor.Space, false, clearViewHistory: false);
            BlockEditorChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>A new space of the Block Editor over the block of a name in the drawing as it stands.</summary>
        private CadSpace SpaceOf(string name) =>
            new CadSpace(this, CadBlockEditor.SpacePrefix + name, true, Database.BlockTable[name], null);

        /// <summary>
        /// Saves a copy of a block of the drawing under a new name with the Block Editor closed, as BSAVEAS saves one, its
        /// parameters and actions with it: one undo step, which a group of edits takes in too.
        /// </summary>
        /// <param name="source">The block copied, one the drawing has.</param>
        /// <param name="name">The copy's name, which no block has.</param>
        /// <returns>What came of it.</returns>
        internal CadEditResult CopyBlock(string source, string name)
        {
            DxfDatabase read = Database;

            if (Database.BlockTable[source].IsDynamicBlock)
            {
                // The carrier that takes a dynamic block along is put into a copy of the drawing, not into the drawing.
                using var memory = new MemoryStream();
                Database.SaveState(memory);
                memory.Position = 0;
                read = DxfDatabase.OpenState(memory);
            }

            DxfBlockTableRecord from = read.BlockTable[source];
            return ApplyEdit(
                "BSAVEAS",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "New block", null, name) }, // not translated: the name of an edit, read by programs
                s =>
                    AddBlockCopy(
                        s.Database,
                        read,
                        from,
                        from.Name,
                        name,
                        from.Where(e => !e.IsErased).ToList(),
                        from.Origin,
                        from.Units
                    )
            );
        }

        /// <summary>
        /// Adds a block of a new name holding the content of a block read from <paramref name="source"/>, with its description,
        /// unit and flags; a dynamic block is taken whole, parameters and actions with it.
        /// </summary>
        private static void AddBlockCopy(
            DxfDatabase database,
            DxfDatabase source,
            DxfBlockTableRecord from,
            string sourceName,
            string name,
            List<DxfEntity> content,
            GeoPoint3 origin,
            DxfUnits units
        )
        {
            string description = from?.Comments ?? string.Empty;
            bool explodable = from?.Explodable ?? true;
            DxfBlockScaling scaling = from?.BlockScaling ?? DxfBlockScaling.Any;
            bool annotative = from != null && from.Annotative == DxfAnnotativeStates.True;
            var annotativeXData = annotative ? from.GetXDataForApplication("AcadAnnotative") : null;

            if (from != null && from.IsDynamicBlock && !database.BlockTable.Has(name))
            {
                if (CopyDynamicBlock(database, source, from, sourceName, name))
                {
                    DxfBlockTableRecord savedBlock = database.BlockTable[name];

                    // The objects added in this session are tagged as a save tags them, else AutoCAD draws it no more.
                    DxfDynamicBlockWriter.Tag(savedBlock);
                    KeepValue(
                        () => savedBlock.Comments = description,
                        description.Length > 0 && savedBlock.Comments != description
                    );
                    KeepValue(() => savedBlock.Units = units, savedBlock.Units != units);
                    KeepValue(() => savedBlock.Explodable = explodable, savedBlock.Explodable != explodable);
                    KeepValue(() => savedBlock.BlockScaling = scaling, savedBlock.BlockScaling != scaling);

                    if (annotative && savedBlock.Annotative != DxfAnnotativeStates.True && annotativeXData != null)
                    {
                        savedBlock.XData = annotativeXData;
                    }

                    return;
                }
            }

            var record = new DxfBlockTableRecord { Name = name, Origin = origin };
            database.BlockTable.Add(record);
            KeepValue(() => record.Comments = description, description.Length > 0);
            KeepValue(() => record.Units = units, record.Units != units);
            KeepValue(() => record.Explodable = explodable, record.Explodable != explodable);
            KeepValue(() => record.BlockScaling = scaling, record.BlockScaling != scaling);

            if (annotative && annotativeXData != null)
            {
                record.XData = annotativeXData;
            }

            if (content.Count > 0)
            {
                IReadOnlyList<DxfEntity> copies = source.CloneWithConstraints(content, record, null, out _);

                if (ReferenceEquals(source, database))
                {
                    CadArrays.ReassociateCopies(database, record, content, copies);
                }
            }
        }

        /// <summary>
        /// Copies a single dynamic block definition (including ACAD_ENHANCEDBLOCK) into <paramref name="target"/> under
        /// <paramref name="targetName"/> without appending or erasing any carrier INSERT in <paramref name="target"/>'s
        /// model space: the carrier is cloned into a scratch database's paper space so the scratch model space stays
        /// empty, then <see cref="DxfDatabase.Insert(GeoTransform3, DxfDatabase, bool)"/> transfers only the renamed
        /// block table record into <paramref name="target"/>.
        /// </summary>
        private static bool CopyDynamicBlock(
            DxfDatabase target,
            DxfDatabase source,
            DxfBlockTableRecord from,
            string sourceName,
            string targetName
        )
        {
            var singleBlock = new DxfDatabase(source.Version);
            DxfBlockTableRecord carrierSpace = source.PaperSpace ?? source.ModelSpace;
            var carrier = new DxfBlockReference(GeoPoint3.Origin, from);
            carrierSpace.AppendEntity(carrier);

            try
            {
                source.WblockCloneObjects(new DxfEntity[] { carrier }, singleBlock.PaperSpace);
            }
            finally
            {
                carrier.Erase();
            }

            if (!singleBlock.BlockTable.Has(sourceName))
            {
                return false;
            }

            singleBlock.BlockTable[sourceName].Name = targetName;
            target.Insert(GeoTransform3.Identity, singleBlock, false);
            return target.BlockTable.Has(targetName);
        }

        /// <summary>Points the Block Editor's space at its block in a drawing read again, as undo reads it; left as it is where the drawing has no such block.</summary>
        private void RebindBlockEditor(DxfDatabase database)
        {
            CadBlockEditor editor = _blockEditor;

            if (editor != null && !editor.IsCurrentDrawing && database.BlockTable.Has(editor.Name))
            {
                editor.Space.Rebind(database.BlockTable[editor.Name], null);
            }
        }

        /// <summary>
        /// Makes the steps from one on, up to the one done last, one step of a name, the record given added to theirs: the
        /// drawing before the first and after the last kept, those between forgotten, the steps undone before forgotten too.
        /// </summary>
        private void Merge(int from, string name, CadEditRecord added)
        {
            ForgetRedo();
            var records = new List<CadEditRecord>();
            var mergedFrom = new List<CadUndoStep>();

            for (int i = from; i < _position; i++)
            {
                mergedFrom.Add(_steps[i]);
                records.AddRange(_steps[i].Records);
            }

            records.Add(added);
            int count = _position - from;

            if (count == 0)
            {
                Commit(name, records);
                return;
            }

            // The drawing after the last step merged is kept whole where that step is of settings alone, which share the state
            // before them and put their settings on it again.
            bool keepWhole = SharesState(_steps[_position - 1]) && HasSettings(records);
            _steps.RemoveRange(from, count);
            var mergedStep = new CadUndoStep(name, records.ToArray())
            {
                // Of the group open where the group was begun before the first step merged.
                GroupId = _groupBegunAt <= from ? _undoGroup : 0,
            };
            MergeLayerSets(mergedStep, mergedFrom);
            _steps.Add(mergedStep);
            _states.RemoveRange(from + 1, count - 1);

            if (keepWhole)
            {
                _states[from + 1] = Keep();
            }

            if (_savedPosition == _position)
            {
                _savedPosition = from + 1;
            }
            else if (_savedPosition > from)
            {
                _savedPosition = -1;
            }

            _position = from + 1;
            ClampUndoLimit(true);
            ForgetUndoMarks();

            // The drawing the next undo goes to is now the one before the first step merged: read it ahead, as after a step.
            ReadAround();
        }

        /// <summary>
        /// Puts back, where the undo budget let go of it, the drawing the Block Editor reads back on closing without saving
        /// (<see cref="CadBlockEditor.KeepForDiscard"/> held it), so that <see cref="Discard"/> finds it.
        /// </summary>
        private void RestoreDiscardState(CadBlockEditor editor)
        {
            int target = editor.DiscardTarget;

            if (target < _states.Count && _states[target] == null)
            {
                KeptState held = editor.DiscardState(target);

                if (held != null)
                {
                    _states[target] = held;
                }
            }
        }

        /// <summary>
        /// Puts back, where the undo budget let go of it, the drawing before BEDIT (<see cref="CadBlockEditor.KeepForStart"/> held
        /// it), and the undo limit with it, before the session's steps are merged into one or read back: the merged step is undone to
        /// that drawing, so the limit stays where the editor began and the whole session can be undone, as it can without a budget.
        /// </summary>
        private void RestoreSessionStart(CadBlockEditor editor)
        {
            int start = editor.Start;

            if (start < _states.Count && _states[start] == null && editor.StartState != null)
            {
                _states[start] = editor.StartState;
                _undoLimit = Math.Min(_undoLimit, start);
            }
        }

        /// <summary>
        /// Keeps the undo limit within the list after steps were merged or discarded: no further than the last step, and after a merge
        /// under UNDO Control One one step short of it, so that the merged session is the one U takes back, as AutoCAD 2021 does. A
        /// discard leaves no step of its own, so under One the limit stays where the editor found it: the drawing before it may have
        /// been let go of.
        /// </summary>
        private void ClampUndoLimit(bool merged) =>
            _undoLimit = Math.Max(
                0,
                Math.Min(_undoLimit, _position - (merged && _undoControl == CadUndoControl.One ? 1 : 0))
            );

        /// <summary>
        /// BCLOSE with Discard, and BSAVEAS for the block it was opened on: that block's definition alone goes back, as AutoCAD
        /// 2021 takes it back. The styles, layers, blocks and variables made or changed in the editor stay
        /// (<see cref="CadBlockRestore"/>), as one step "BEDIT" that U takes back; where the session changed the block alone, the
        /// drawing is read back and no step stays. Model space open as &lt;Current Drawing&gt; is read back whole.
        /// </summary>
        private void DiscardBlock(CadBlockEditor editor, string saveAs = null)
        {
            int target = editor.DiscardTarget;
            byte[] kept = null;
            var records = new List<CadEditRecord>();

            if (!editor.IsCurrentDrawing && _states[target] != null && !_steps.Skip(target).All(EditsEntitiesAlone))
            {
                // A drawing written with no handles (R12) is read back whole: its records cannot be told apart.
                string block = Database.BlockTable[editor.Name].Handle;

                if (block != null)
                {
                    kept = CadBlockRestore.Restore(Snapshot().Unpack(), _states[target].Bytes.Unpack(), block, saveAs);
                }
            }

            Discard(target);

            if (kept == null || _position != target)
            {
                return;
            }

            EnsureStart();
            records.Add(new CadEditRecord(CadEditRecordKind.TableChanged, null, "Keep changes", null, editor.Name)); // not translated: the name of an edit, read by programs
            object unread = Database.UnreadState;
            Rebind(DxfDatabase.OpenState(kept, kept.Length), records);
            Database.UnreadState = unread;
            // In a group UNDO BEgin opened before BEDIT it is a step of the group; one opened in the editor stays
            // after it.
            _steps.Add(new CadUndoStep("BEDIT", records) { GroupId = _groupBegunAt > target ? 0 : _undoGroup });
            _states.Add(Keep());
            _position++;
            _modifiedSinceSave = true;
            LimitUndo();
            Announce(CadChangeKind.Edit, "BCLOSE", records);
        }

        // Whether a step holds nothing but changes of entities, which in the editor are the block's: a session of such steps
        // alone is read back as it is, with nothing to keep.
        private static bool EditsEntitiesAlone(CadUndoStep step) =>
            step.IsEmpty
            || (
                step.Records.Count > 0
                && step.Records.All(r =>
                    // A value the session keeps in memory goes with the step, as before.
                    (r.InMemory && !r.MarksModified)
                    || (
                        r.Handle != null
                        && r.Kind != CadEditRecordKind.TableChanged
                        && r.Kind != CadEditRecordKind.SettingChanged
                    )
                )
            );

        /// <summary>Reads the drawing back as it stood after a step, the steps after it forgotten, as the Block Editor's changes discarded.</summary>
        private void Discard(int target)
        {
            ForgetRedo();

            if (target == _position)
            {
                return;
            }

            // Steps of commands that changed nothing are dropped as they are: the drawing is as the target kept it, and is not read.
            if (!HasEditsSince(target))
            {
                _savedPosition = _savedPosition > target ? target : _savedPosition;
                _steps.RemoveRange(target, _steps.Count - target);
                _states.RemoveRange(target + 1, _states.Count - target - 1);
                _position = target;
                ClampUndoLimit(false);
                _modifiedSinceSave = _modifiedBeforeBlockEditor;
                ForgetUndoMarks();
                return;
            }

            KeptState state = _states[target];

            // A drawing let go of by UNDO Control cannot be read back: the block is left as it is rather than the list cut to nothing.
            if (state == null)
            {
                GeometryHelperLog.Warn(
                    "CadDocument: the drawing at undo position "
                        + target
                        + " was let go of; the Block Editor's changes stay."
                );
                return;
            }

            var discarded = new List<CadUndoStep>(_steps.Count - target);

            for (int i = _steps.Count - 1; i >= target; i--)
            {
                discarded.Add(_steps[i]);
            }

            if (_savedPosition > target)
            {
                _savedPosition = AllInMemoryBetween(target, _savedPosition) ? target : -1;
            }

            _steps.RemoveRange(target, _steps.Count - target);
            _states.RemoveRange(target + 1, _states.Count - target - 1);

            _position = target;
            ClampUndoLimit(false);
            _modifiedSinceSave = _modifiedBeforeBlockEditor;
            ForgetUndoMarks();

            // Read as an undo reads it: the drawing read ahead taken where it is the one, and those of the new place read ahead.
            Reload(state, null);
            ReplaySettings();

            foreach (CadUndoStep step in discarded)
            {
                MoveLayerSets(step, true);
                MoveUcs(step.Records, true);
                MoveSpaceAndViewport(step.Records, true);
                MoveViews(step.Records, true);
            }

            AnnounceRollback("BCLOSE", RecordsOf(discarded));
        }

        /// <summary>Sets a value of a block, leaving it out where the drawing's version holds none of it.</summary>
        private static void KeepValue(Action set, bool differs)
        {
            if (!differs)
            {
                return;
            }

            try
            {
                set();
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Debug("CadDocument: a value of a block was left out: " + exception.Message);
            }
        }
    }

    /// <summary>
    /// The Block Editor open on a drawing (<see cref="CadDocument.BlockEditor"/>): the block it shows, the space that shows it
    /// and whether it has changes not saved.
    /// </summary>
    public sealed partial class CadBlockEditor
    {
        /// <summary>The name the Edit Block Definition dialog lists first, which opens model space itself.</summary>
        public const string CurrentDrawing = "<Current Drawing>";

        /// <summary>What a command that leaves the block says while the editor is open.</summary>
        public const string NotAllowed = "Not allowed in the Block Editor."; // not translated: a public constant, compared with and handed to programs

        // NotAllowed as the window and the command line say it, with its key.
        internal static string NotAllowedSaid => CadTexts.Get("cmd.document.not-allowed-in-the-block-editor");

        /// <summary>The start of the name of the Block Editor's space, which no layout can have, as a colon is not allowed in one.</summary>
        internal static readonly string SpacePrefix = CadTexts.Get("cmd.document.block-editor");

        private readonly CadDocument _document;

        // The visibility state chosen in the Visibility State box; null for the block's first.
        private string _state;

        // The drawing at DiscardTarget, held here since the undo budget may let go of the list below it: closing without saving reads it back.
        private CadDocument.KeptState _discardState;

        private int _discardAt = -1;

        /// <summary>Holds the drawing kept at the place closing without saving reads back, where the budget is about to let go of the list below some step; null leaves what is held.</summary>
        internal void KeepForDiscard(int position, CadDocument.KeptState state)
        {
            if (state != null)
            {
                _discardState = state;
                _discardAt = position;
            }
        }

        /// <summary>The drawing held for a place of the undo list; null where none is held for it.</summary>
        internal CadDocument.KeptState DiscardState(int position) => position == _discardAt ? _discardState : null;

        // The drawing before BEDIT, held here for the same reason: the session's steps are merged into one at a save, which undoes to it.
        private CadDocument.KeptState _startState;

        /// <summary>Holds the drawing kept before BEDIT, where the budget is about to let go of the list below some step; null leaves what is held.</summary>
        internal void KeepForStart(CadDocument.KeptState state)
        {
            if (state != null)
            {
                _startState = state;
            }
        }

        /// <summary>The drawing held for the place before BEDIT; null where none is.</summary>
        internal CadDocument.KeptState StartState => _startState;

        internal CadBlockEditor(
            CadDocument document,
            string name,
            CadSpace space,
            bool isNew,
            int start,
            int floor,
            CadSpace previous
        )
        {
            _document = document;
            Name = name;
            Space = space;
            IsNew = isNew;
            Start = start;
            Floor = floor;
            Previous = previous;
        }

        /// <summary>Gets the name of the block, or <see cref="CurrentDrawing"/> where model space is open.</summary>
        public string Name { get; }

        /// <summary>Whether BCONSTRUCTION's Hide all has taken the construction geometry out of the editor; not saved.</summary>
        internal bool ConstructionHidden { get; set; }

        /// <summary>Gets whether model space itself is open (&lt;Current Drawing&gt;).</summary>
        public bool IsCurrentDrawing => ReferenceEquals(Space, _document.ModelSpace);

        /// <summary>Gets the space that shows the block, the document's current space while the editor is open.</summary>
        public CadSpace Space { get; }

        /// <summary>Gets whether the block was made by BEDIT and has not been saved yet: closing without saving makes no block.</summary>
        public bool IsNew { get; private set; }

        /// <summary>
        /// Gets the base point of the block, where the UCS icon stands: the origin of its definition, or the drawing's
        /// $INSBASE for &lt;Current Drawing&gt;.
        /// </summary>
        public GeoPoint3 BasePoint => IsCurrentDrawing ? _document.Database.Insbase : Space.Block.Origin;

        /// <summary>
        /// Gets whether the block has changes not saved: an edit since it was opened or last saved, or a new block never saved.
        /// Undoing back to where it was opened leaves none.
        /// </summary>
        public bool HasUnsavedChanges => IsNew || _document.HasEditsSince(Floor) || _document.IsInGroup;

        /// <summary>
        /// Gets or sets whether the block has been a dynamic block since it was opened: a save that leaves it none gives its
        /// block references the block itself again.
        /// </summary>
        internal bool WasDynamic { get; set; }

        /// <summary>The undo position before BEDIT, which the session's steps are merged from.</summary>
        internal int Start { get; }

        /// <summary>The undo position the block was opened or last saved at, which undo stops at.</summary>
        internal int Floor { get; private set; }

        /// <summary>The space shown before BEDIT, shown again when the editor closes.</summary>
        internal CadSpace Previous { get; }

        /// <summary>Where closing without saving reads the drawing back to: before BEDIT for a new block never saved, else the floor.</summary>
        internal int DiscardTarget => IsNew ? Start : Floor;

        /// <summary>Marks the block saved where the undo position now stands.</summary>
        internal void Saved()
        {
            IsNew = false;
            Floor = _document.UndoPosition;
        }

        /// <summary>
        /// Gets the visibility states of the block open, as AutoCAD's Visibility State box lists them, read anew from the block
        /// on each call (<see cref="DxfBlockTableRecord.GetVisibilityStates"/>); empty for a block of none, or for &lt;Current
        /// Drawing&gt;.
        /// </summary>
        public IReadOnlyList<string> VisibilityStates
        {
            get
            {
                var names = new List<string>();

                foreach (DxfBlockVisibilityState state in States())
                {
                    names.Add(state.Name);
                }

                return names;
            }
        }

        /// <summary>
        /// Gets the visibility state the editor shows, as AutoCAD's Visibility State box: the first of the block's when it
        /// opens; null for a block of none. The entities another state lists and this one does not are hidden; an entity no
        /// state lists, as one drawn in the editor, is shown in every state.
        /// </summary>
        public string VisibilityState
        {
            get
            {
                IReadOnlyList<DxfBlockVisibilityState> states = States();

                if (states.Count == 0)
                {
                    return null;
                }

                foreach (DxfBlockVisibilityState state in states)
                {
                    if (string.Equals(state.Name, _state, StringComparison.Ordinal))
                    {
                        return state.Name;
                    }
                }

                return states[0].Name;
            }
        }

        /// <summary>Shows a state of the block, the one of the name given.</summary>
        internal void ShowState(string name) => _state = name;

        /// <summary>
        /// The handles of the entities the state shown shows, drawn though the block keeps them invisible as its first state
        /// hides them, and of those it hides: those another state lists and it does not. False for a block of no state.
        /// </summary>
        internal bool StateSets(out HashSet<string> shown, out HashSet<string> hidden)
        {
            IReadOnlyList<DxfBlockVisibilityState> states = States();
            string current = VisibilityState;
            shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (current == null)
            {
                return false;
            }

            foreach (DxfBlockVisibilityState state in states)
            {
                foreach (DxfEntity entity in state.Entities)
                {
                    (state.Name == current ? shown : hidden).Add(entity.Handle);
                }
            }

            // An object the visibility parameter governs and the state does not show is hidden, though no other state shows it.
            foreach (string governed in DxfBlockVisibility.Governed(Space.Block))
            {
                hidden.Add(governed);
            }

            hidden.ExceptWith(shown);

            // Construction geometry is drawn or not by BCONSTRUCTION's Show all and Hide all, in every state.
            foreach (DxfEntity entity in CadConstructionGeometry.Of(Space.Block))
            {
                shown.Remove(entity.Handle);
                hidden.Remove(entity.Handle);
            }

            return true;
        }

        /// <summary>The block's visibility states; none for &lt;Current Drawing&gt;, or a block whose states cannot be read.</summary>
        private IReadOnlyList<DxfBlockVisibilityState> States()
        {
            if (IsCurrentDrawing || Space.Block == null)
            {
                return Array.Empty<DxfBlockVisibilityState>();
            }

            try
            {
                return Space.Block.GetVisibilityStates();
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is ArgumentException
                )
            {
                return Array.Empty<DxfBlockVisibilityState>();
            }
        }
    }

    /// <summary>The units a block can be given, as the Units row of the Block group names them: Unitless, Inches, Millimeters and the rest.</summary>
    internal static class CadBlockUnits
    {
        internal static readonly DxfUnits[] Values = (DxfUnits[])Enum.GetValues(typeof(DxfUnits));

        internal static readonly string[] Names = Array.ConvertAll(Values, CadCommands.UnitName);

        /// <summary>The place of a unit's name in <see cref="Names"/>, letters of either case alike; -1 for none.</summary>
        internal static int IndexOf(string name) =>
            Array.FindIndex(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }
}
