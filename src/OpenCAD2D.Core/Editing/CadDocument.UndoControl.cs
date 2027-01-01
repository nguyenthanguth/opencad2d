using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>What UNDO's Control option lets the undo list keep, as AutoCAD 2021's UNDO Control does.</summary>
    internal enum CadUndoControl
    {
        /// <summary>Every step is kept, the default.</summary>
        All,

        /// <summary>U and UNDO are turned off, and the steps made while it is on cannot be undone once it is turned back to All.</summary>
        None,

        /// <summary>Only the last step is kept: UNDO takes back one command, and the one before it is gone.</summary>
        One,
    }

    /// <summary>
    /// UNDO's own settings and its groups: Control (All, None, One), Auto, Combine and Layer, and BEgin and End, which make the
    /// commands between them one step of U and REDO under the name GROUP.
    /// </summary>
    public sealed partial class CadDocument
    {
        private CadUndoControl _undoControl;

        // The steps up to this position cannot be undone: where UNDO Control None or One was set, and, in One, the step before the last;
        // under All, where the budget of the list let go of the oldest steps or a reference edit was closed.
        private int _undoLimit;
        private int _undoGroup;
        private int _undoGroupCount;

        // The position the last UNDO BEgin was given at, -1 once an undo has gone back past it (or to it, the group closed): the next
        // form typed does not join the step before it. With it the marks there were then: those made after are the group's own.
        private int _groupBegunAt = -1;
        private int _marksAtBegin;

        /// <summary>Gets what UNDO Control keeps of the undo list.</summary>
        internal CadUndoControl UndoControl => _undoControl;

        /// <summary>Gets the number of steps dropped from the undo list: those no undo reaches, by UNDO Control None or One, by a reference edit closed, or, under All, by the budget of the list (<see cref="UndoBudgetBytes"/>); nought where none was.</summary>
        internal int UndoLimit => _undoLimit;

        /// <summary>
        /// Gets or sets UNDO Auto: whether a command made of several actions is one step. AutoCAD 2021 sets it with the menu macros
        /// that run several commands, which the presenter has none of, so it is kept and shown by UNDO and nothing more; true
        /// until set.
        /// </summary>
        internal bool UndoAuto { get; set; } = true;

        /// <summary>Gets or sets UNDO Control Combine: whether consecutive real-time zooms and pans are one step; false until set, as AutoCAD 2021 reads it on the machine measured (UNDOCTL 13).</summary>
        internal bool UndoCombine { get; set; }

        /// <summary>Gets or sets UNDO Control Layer, the layer dialog's operations combined; kept and shown, false until set, as AutoCAD 2021 reads it on the machine measured.</summary>
        internal bool UndoLayer { get; set; }

        /// <summary>
        /// Gets or sets whether U has told that the undo list is at its beginning ("Everything has been undone"), or the list was
        /// thrown away by UNDO Control One or None: U then says "Nothing to undo" and not the same words again, until REDO puts a
        /// step again. AutoCAD 2021 says it once: U twice on a drawing with no step writes "Everything has been undone" and then
        /// "Nothing to undo", and so does the U that finds nothing left after the steps were taken back one at a time.
        /// </summary>
        internal bool UndoListEnded { get; set; }

        /// <summary>
        /// Gets or sets the undo position at which the last U or UNDO took nothing back (the list was at its beginning), or -1 when
        /// the last one took a step or REDO has put one again. A REDO that finds nothing to redo says "REDO must immediately follow
        /// the U or UNDO command." right after such a U, as AutoCAD 2021 does, and "Nothing to redo" otherwise.
        /// </summary>
        internal int UndoTookNothingAt { get; set; } = -1;

        /// <summary>Gets whether UNDO BEgin has opened a group that UNDO End has not closed.</summary>
        internal bool IsUndoGroupOpen => _undoGroup != 0;

        /// <summary>Gets the number of the group UNDO BEgin has opened, 0 where none is open: each group has a number of its own, so that whoever began one can tell whether the one open now is still theirs.</summary>
        internal int UndoGroupId => _undoGroup;

        /// <summary>
        /// Sets what UNDO Control keeps. None and One drop the steps made so far (they cannot be undone, nor can those made while
        /// None is on once All is back) and turn Auto off, and U says "Nothing to undo" at once (<see cref="UndoListEnded"/>); All turns
        /// Auto on, as AutoCAD 2021 shows it.
        /// </summary>
        /// <param name="control">The control.</param>
        internal void SetUndoControl(CadUndoControl control)
        {
            if (control != CadUndoControl.All || _undoControl == CadUndoControl.None)
            {
                _undoLimit = _position;
            }

            if (control != CadUndoControl.All)
            {
                UndoListEnded = true;
            }

            _undoControl = control;
            UndoAuto = control == CadUndoControl.All;
            ForgetRedoUnderControl();
            DropKeptStates();

            if (control != CadUndoControl.All)
            {
                _undoGroup = 0;
                _undoMarks.Clear();
            }

            ForgetUndoMarks();
        }

        // The marks UNDO Mark set and UNDO Back / U / UNDO <N> have not taken: the position of the undo list each was set at, the latest last.
        private readonly List<int> _undoMarks = new List<int>();

        // Marks taken by U / UNDO <N> / UNDO Back, waiting to be restored by REDO / MREDO (latest-undone last).
        private readonly List<int> _redoneMarks = new List<int>();

        // Number of operations (steps + marks) undone by the last U / UNDO command; 0 once redone or cleared.
        private int _lastUndoBatch;

        /// <summary>
        /// Gets the number of active marks placed by UNDO Mark (the UNDOMARKS system variable). Those set in a group still open are
        /// not counted: AutoCAD 2021 reads 0 after BEgin and Mark, and 1 where one mark was set before BEgin.
        /// </summary>
        internal int UndoMarkCount => _undoGroup == 0 ? _undoMarks.Count : Math.Min(_marksAtBegin, _undoMarks.Count);

        /// <summary>Gets whether a mark set in the group still open is left, which UNDO Back goes to.</summary>
        internal bool HasGroupUndoMark => _undoGroup != 0 && _undoMarks.Count > _marksAtBegin;

        /// <summary>
        /// Gets whether UNDO BEgin has opened a group and no step of it is left to take back, nor a mark set in it: U and UNDO stop
        /// here and say that the group must be ended, as AutoCAD 2021 does, so that nothing from before the group goes. Not under
        /// UNDO Control One, whose UNDO offers no End: a group vla-StartUndoMark opened there holds nothing back.
        /// </summary>
        internal bool IsAtUndoGroupStart =>
            _undoGroup != 0
            && _undoControl == CadUndoControl.All
            && (_position == 0 || _steps[_position - 1].GroupId != _undoGroup)
            && !(HasGroupUndoMark && HasUndoMarkAtPosition);

        /// <summary>Gets or sets the number of operations undone by the last U or UNDO command, for REDO and MREDO Last.</summary>
        internal int LastUndoBatch
        {
            get => _lastUndoBatch;
            set
            {
                _lastUndoBatch = value;
                LastUndoTookBaseOnly = false;
            }
        }

        /// <summary>
        /// Gets or sets whether the last U or UNDO took only what was changed before the drawing had a step: MREDO Last after it
        /// puts nothing again and says nothing the first time, as AutoCAD 2021 does.
        /// </summary>
        internal bool LastUndoTookBaseOnly { get; set; }

        /// <summary>
        /// Gets or sets the step of the undo group a typed form left open, as one whose <c>(command)</c> changed nothing (REGEN,
        /// DIST, an ERASE of nothing) does in AutoCAD 2021 until the next command; null where none was left.
        /// </summary>
        internal CadUndoStep GroupLeftOpen { get; set; }

        /// <summary>
        /// Gets whether <see cref="GroupLeftOpen"/> is open still: its step done, and nothing after it but what forms of
        /// AutoLISP changed. UNDOCTL then has its 8, 13 in all.
        /// </summary>
        internal bool IsGroupLeftOpen
        {
            get
            {
                if (GroupLeftOpen == null || _undoControl != CadUndoControl.All)
                {
                    return false;
                }

                int i = _position - 1;

                while (i >= 0 && _steps[i].OfLisp)
                {
                    i--;
                }

                return i >= 0 && ReferenceEquals(_steps[i], GroupLeftOpen);
            }
        }

        /// <summary>
        /// Makes the step just made one with the group a form left open before it, where it is right before it: a command that
        /// changed something closed the group (<see cref="CadUndoStep.ClosesGroup"/>).
        /// </summary>
        internal void JoinGroupLeftOpen(CadUndoStep closer)
        {
            int at = _position - 1;

            if (
                _undoControl == CadUndoControl.All
                && GroupLeftOpen?.Routine != null
                && !GroupLeftOpen.WordedAsGroup
                && at > 0
                && ReferenceEquals(_steps[at], closer)
                && ReferenceEquals(_steps[at - 1], GroupLeftOpen)
            )
            {
                closer.ClosesGroup = true;
                closer.JoinsPrevious = true;
            }
        }

        /// <summary>Gets whether the step U takes next is that of the group left open.</summary>
        internal bool IsAtGroupLeftOpen => IsGroupLeftOpen && ReferenceEquals(_steps[_position - 1], GroupLeftOpen);

        /// <summary>
        /// Takes the command's word off the step of the group left open and gives it: the step stays, worded "GROUP", as AutoCAD
        /// 2021's U writes "(Lisp Expression)" and then "GROUP" and takes nothing visible with either.
        /// </summary>
        internal string TakeGroupLeftOpen()
        {
            // What forms change next joins the "GROUP" left, and one U takes both.
            GroupLeftOpen.WordedAsGroup = true;
            GroupLeftOpen.KeepsApart = false;
            return GroupLeftOpen.Routine;
        }

        /// <summary>Gets whether the top active undo mark stands at the current undo position.</summary>
        internal bool HasUndoMarkAtPosition => _undoMarks.Count > 0 && _undoMarks[_undoMarks.Count - 1] == _position;

        /// <summary>
        /// Gets whether no step made now may join the step before it: an UNDO Mark stands here, which U and UNDO Back stop at, or
        /// UNDO BEgin was given here, whose group is taken back apart from what came before it, as AutoCAD 2021 does.
        /// </summary>
        internal bool IsUndoBoundary => HasUndoMarkAt(_position) || _position == _groupBegunAt;

        /// <summary>
        /// Gets whether what forms of AutoLISP change next is taken back with the mark that stands here: not with one set before
        /// UNDO BEgin was given here, as the group stands between them.
        /// </summary>
        internal bool NextStepTakesMark =>
            HasUndoMarkAtPosition && (_position != _groupBegunAt || _undoMarks.Count > _marksAtBegin);

        /// <summary>Gets whether the step an undo took back last was made right after a mark (<see cref="CadUndoStep.TakesMark"/>).</summary>
        internal bool UndoneStepTakesMark => _position < _steps.Count && _steps[_position].TakesMark;

        /// <summary>Gets whether the top undone mark waiting for redo stands at the current undo position.</summary>
        internal bool HasRedoMarkAtPosition =>
            _redoneMarks.Count > 0 && _redoneMarks[_redoneMarks.Count - 1] == _position;

        /// <summary>Gets whether a step or an undone mark is available for REDO or MREDO.</summary>
        internal bool HasAnythingToRedo =>
            CanRedo || (_groupDepth == 0 && _undoControl != CadUndoControl.None && HasRedoMarkAtPosition);

        /// <summary>Whether any active undo mark stands at <paramref name="position"/>.</summary>
        private bool HasUndoMarkAt(int position)
        {
            for (int i = _undoMarks.Count - 1; i >= 0; i--)
            {
                if (_undoMarks[i] == position)
                {
                    return true;
                }

                if (_undoMarks[i] < position)
                {
                    break;
                }
            }

            return false;
        }

        /// <summary>Whether any undone mark waiting for redo stands at <paramref name="position"/>.</summary>
        private bool HasRedoMarkAt(int position)
        {
            for (int i = _redoneMarks.Count - 1; i >= 0; i--)
            {
                if (_redoneMarks[i] == position)
                {
                    return true;
                }

                if (_redoneMarks[i] > position)
                {
                    break;
                }
            }

            return false;
        }

        /// <summary>
        /// UNDO Mark: marks the place the undo list stands at now, as AutoCAD 2021 puts a mark in its undo list; marks stack, the
        /// latest taken first by <see cref="TakeUndoMark"/>. A real-time zoom or pan after the mark is a step of its own, as the
        /// mark ends the one before it, and any pending redo is cleared.
        /// </summary>
        internal void MarkUndo()
        {
            ForgetRedo();
            _realTimeStep = null;
            _realTimeViewStep = null;

            // A mark taken since BEgin may have been one from before it: the one set now is the group's still.
            _marksAtBegin = Math.Min(_marksAtBegin, _undoMarks.Count);
            _undoMarks.Add(_position);
        }

        /// <summary>Peeks the latest active mark position without removing it; false where there is none.</summary>
        internal bool PeekUndoMark(out int position)
        {
            if (_undoMarks.Count == 0)
            {
                position = 0;
                return false;
            }

            position = _undoMarks[_undoMarks.Count - 1];
            return true;
        }

        /// <summary>
        /// Consumes the top active mark if it stands at the current position and pushes it onto the redo mark stack so
        /// REDO and MREDO can restore it.
        /// </summary>
        internal bool UndoMarkAtPosition()
        {
            if (!HasUndoMarkAtPosition)
            {
                return false;
            }

            int mark = _undoMarks[_undoMarks.Count - 1];
            _undoMarks.RemoveAt(_undoMarks.Count - 1);
            _redoneMarks.Add(mark);
            return true;
        }

        /// <summary>Restores the top undone mark if it stands at the current position.</summary>
        internal bool RedoMarkAtPosition()
        {
            if (!HasRedoMarkAtPosition)
            {
                return false;
            }

            int mark = _redoneMarks[_redoneMarks.Count - 1];
            _redoneMarks.RemoveAt(_redoneMarks.Count - 1);
            _undoMarks.Add(mark);
            UndoListEnded = false;
            return true;
        }

        /// <summary>
        /// UNDO Back: takes the latest mark off, which is the position the steps are to be taken back to; false where there is
        /// none. A mark is gone once an undo has taken back the step it was set after, as in AutoCAD, and once Back has used it.
        /// </summary>
        /// <param name="position">The position of the undo list the mark was set at.</param>
        /// <returns>Whether a mark was left.</returns>
        internal bool TakeUndoMark(out int position)
        {
            if (_undoMarks.Count == 0)
            {
                position = 0;
                return false;
            }

            position = _undoMarks[_undoMarks.Count - 1];
            _undoMarks.RemoveAt(_undoMarks.Count - 1);
            return true;
        }

        /// <summary>Forgets the marks of steps that are no longer done or below the undo limit: after an undo, a reset, steps merged or control limit raised.</summary>
        private void ForgetUndoMarks() => _undoMarks.RemoveAll(mark => mark > _position || mark < _undoLimit);

        /// <summary>
        /// Under One only the last step is kept: the one before it cannot be undone. Under None none is. The drawings the steps
        /// below the limit kept are let go of (<see cref="DropKeptStates"/>), so that a long session under either holds the drawing
        /// as it is and one before it, not one for every edit.
        /// </summary>
        private void LimitUndo()
        {
            if (_undoControl == CadUndoControl.One)
            {
                _undoLimit = Math.Max(_undoLimit, _position - 1);
            }
            else if (_undoControl == CadUndoControl.None)
            {
                _undoLimit = _position;
            }

            ForgetUndoMarks();
            DropKeptStates();
        }

        /// <summary>
        /// Lets go of the oldest steps of the undo list while the drawings it keeps weigh more than <see cref="UndoBudget"/>, a
        /// drawing counting as an eighth of its text (<see cref="KeptState.Weight"/>) whether it is packed yet or not, so that the
        /// place of the cut is the same whatever the packing workers have done: a step of the maintainer's 801 MB drawing weighs
        /// 100 MB, and a long session kept every one (100 edits, 10 GB). The step just made is always left to undo, whatever its drawing weighs, a group (UNDO BEgin
        /// and End, or steps that join) is let go of whole or not at all, and the steps undone and put again are never touched.
        /// The steps let go of are as those UNDO Control One drops (<see cref="UndoLimit"/> is raised past them), so that U says
        /// "Everything has been undone" where the list now begins and "Nothing to undo" after. The Block Editor, whose close without
        /// saving reads back the drawing it opened at or last saved at, and whose save undoes to the one before BEDIT, holds those two itself
        /// (<see cref="CadBlockEditor.KeepForDiscard"/>, <see cref="CadBlockEditor.KeepForStart"/>),
        /// so its steps are let go of as any; a reference edit lets go of nothing from the step before it began, whose drawing its close
        /// leaves to undo, and of the steps before it as any.
        /// </summary>
        private void TrimUndoStates()
        {
            if (_undoControl != CadUndoControl.All || _position < 1)
            {
                return;
            }

            // BCLOSE Discard reads back the drawing the editor opened at or last saved at, and a save undoes to the drawing before BEDIT: the editor holds both, whatever the cut.
            CadBlockEditor editor = _blockEditor;

            if (editor != null && editor.DiscardTarget < _states.Count)
            {
                editor.KeepForDiscard(editor.DiscardTarget, _states[editor.DiscardTarget]);
                editor.KeepForStart(_states[editor.Start]);
            }

            // A reference edit's steps become one at REFCLOSE, whose undo reads the drawing before the first: nothing from where it
            // began is let go of, the steps before it are.
            int cap = _refEdit != null ? _refEdit.Start : int.MaxValue;

            // The drawing shown and the drawings a redo goes to stay.
            long held = 0;
            KeptState above = null;

            for (int i = _states.Count - 1; i >= _position; i--)
            {
                KeptState state = _states[i];
                held += state == null || ReferenceEquals(state, above) ? 0 : state.Weight;
                above = state;
            }

            // The oldest place kept: down from the step just made, whose drawing is kept whatever it weighs, while the budget holds.
            int oldest = _position;

            for (int i = _position - 1; i >= _undoLimit; i--)
            {
                KeptState state = _states[i];
                long weight = state == null || ReferenceEquals(state, above) ? 0 : state.Weight;

                if (i < _position - 1 && held + weight > UndoBudget)
                {
                    break;
                }

                held += weight;
                above = state;
                oldest = i;
            }

            oldest = Math.Min(oldest, cap);

            // A cut falls between two groups, not inside one.
            while (oldest > _undoLimit && !StartsAGroup(oldest))
            {
                oldest--;
            }

            if (oldest <= _undoLimit)
            {
                return;
            }

            // Every drawing below the cut goes, those below an older limit a reference edit set too (they are kept under All as
            // they always were, and DropKeptStates stops at the first place let go of): the places let go of are always a run from 0.
            for (int i = oldest - 1; i >= 0 && _states[i] != null; i--)
            {
                _states[i] = null;
            }

            _undoLimit = oldest;
            _undoMarks.RemoveAll(mark => mark < oldest);
        }

        /// <summary>Whether the step at a place of the list does not go with the one before it: it is not joined to it (<see cref="CadUndoStep.JoinsPrevious"/>) and not of the same group.</summary>
        private bool StartsAGroup(int place) =>
            !_steps[place].JoinsPrevious
            && !(_steps[place].GroupId != 0 && _steps[place].GroupId == _steps[place - 1].GroupId);

        /// <summary>
        /// Setting None or One forgets the steps undone before it (AutoCAD 2021: "Nothing to redo" after UNDO Control One), with the
        /// drawings they kept; steps undone under One afterwards are kept, one at most.
        /// </summary>
        private void ForgetRedoUnderControl()
        {
            if (_undoControl != CadUndoControl.All)
            {
                ForgetRedo();
            }
        }

        /// <summary>
        /// Lets go of the drawings kept for the positions below the undo limit, which no U reaches (the list keeps its length and
        /// its numbering, those places holding nothing): the drawings are what an undo list weighs, a whole drawing in bytes for
        /// every step. Done under None and One only (under All the list below a limit a reference edit set keeps its drawings, as it
        /// always has), and not while the Block Editor or a reference edit is open, whose discard reads the state it began at.
        /// </summary>
        private void DropKeptStates()
        {
            if (_undoControl == CadUndoControl.All || _blockEditor != null || _refEdit != null)
            {
                return;
            }

            // The places already let go of are those from 0 up to the first one that is not.
            for (
                int i = Math.Min(Math.Min(_undoLimit, _position), _states.Count) - 1;
                i >= 0 && _states[i] != null;
                i--
            )
            {
                _states[i] = null;
            }
        }

        /// <summary>Gets the number of different drawings the undo list holds in memory: one for the drawing shown, and one for each step that U or REDO can still reach.</summary>
        internal int KeptStateCount => _states.Where(s => s != null).Distinct().Count();

        /// <summary>
        /// UNDO BEgin: the steps made from now to UNDO End are a group, taken back and put again as one. Where a group is open
        /// already it is closed first, as AutoCAD 2021 does, and the new one begins.
        /// </summary>
        internal void BeginUndoGroup()
        {
            EndUndoGroup();
            _undoGroup = ++_undoGroupCount;
            _groupBegunAt = _position;
            _marksAtBegin = _undoMarks.Count;
        }

        /// <summary>
        /// UNDO End: closes the group; nothing is said where none is open. The marks set inside it are gone with it, as in
        /// AutoCAD 2021, where UNDOMARKS reads 0 after BEgin, Mark and End and UNDO Back then undoes everything. The steps of the
        /// group a U had taken back are forgotten, so that a REDO of the group brings what it kept.
        /// </summary>
        /// <param name="stepWhereEmpty">
        /// Whether a group with no step left is still a step, as for UNDO End and <c>vla-EndUndoMark</c>: AutoCAD 2021's U writes
        /// "GROUP" for a BEgin and End with nothing between them. A program that ends the group it began over the remote server
        /// leaves none.
        /// </param>
        internal void EndUndoGroup(bool stepWhereEmpty = false)
        {
            if (_undoGroup == 0)
            {
                return;
            }

            if (_undoMarks.Count > _marksAtBegin)
            {
                _undoMarks.RemoveRange(_marksAtBegin, _undoMarks.Count - _marksAtBegin);
            }

            if (_position < _steps.Count && _steps[_position].GroupId == _undoGroup)
            {
                ForgetRedo();
            }

            if (stepWhereEmpty && (_position == 0 || _steps[_position - 1].GroupId != _undoGroup))
            {
                CommitEmptyStep(EmptyGroupStep);
            }

            _undoGroup = 0;
        }

        /// <summary>The name of the step a group with nothing in it makes; UNDO itself makes no other, so U writes "GROUP" alone for it.</summary>
        private const string EmptyGroupStep = "UNDO";

        /// <summary>
        /// Ends the group numbered <paramref name="id"/> (<see cref="UndoGroupId"/>) as UNDO End does, and takes back the steps it made
        /// as one U would, forgetting them so that no REDO brings them again: for a program whose work in the group failed part way.
        /// A group of another number that is open is left open, and a group that made no step takes back nothing of what came
        /// before it.
        /// </summary>
        /// <param name="id">The number of the group the caller began.</param>
        /// <returns>Whether steps were taken back.</returns>
        internal bool CancelUndoGroup(int id)
        {
            if (_undoGroup == id)
            {
                EndUndoGroup();
            }

            if (id == 0 || !CanUndo || _steps[_position - 1].GroupId != id || !Undo())
            {
                return false;
            }

            ForgetRedo();
            return true;
        }

        private static bool IsCombinedViewStep(CadUndoStep step) =>
            step.Routine == null
            && (
                string.Equals(step.Name, "ZOOM", StringComparison.OrdinalIgnoreCase)
                || string.Equals(step.Name, "PAN", StringComparison.OrdinalIgnoreCase)
            );

        private static bool IsCombinedLayerStep(CadUndoStep step) =>
            step.Routine == null
            && (
                string.Equals(step.Name, "LAYER", StringComparison.OrdinalIgnoreCase)
                || string.Equals(step.Name, "-LAYER", StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>
        /// Whether two adjacent steps outside a BEgin..End group and not separated by an undo mark combine into one
        /// operation under UNDO Control Combine (ZOOM/PAN) or Layer (LAYER/-LAYER).
        /// </summary>
        private bool CombinesAdjacent(CadUndoStep first, CadUndoStep second, int boundary, bool redo) =>
            first.GroupId == 0
            && second.GroupId == 0
            && !(redo ? HasRedoMarkAt(boundary) : HasUndoMarkAt(boundary))
            && (
                (UndoCombine && IsCombinedViewStep(first) && IsCombinedViewStep(second))
                || (UndoLayer && IsCombinedLayerStep(first) && IsCombinedLayerStep(second))
            );

        /// <summary>
        /// The steps an undo takes, the last first, and the position it leaves: the last step; the steps joined to it (F7 pressed
        /// after a LINE is taken back with it, as AutoCAD's U takes both); consecutive ZOOM/PAN or LAYER/-LAYER steps when
        /// UNDO Control Combine or Layer is Yes; and, where the last step is one of a closed group, the whole of the group.
        /// While a group is open U takes one step of it at a time.
        /// </summary>
        private List<CadUndoStep> StepsToUndo(out int position)
        {
            position = _position;
            var undone = new List<CadUndoStep> { _steps[position - 1] };
            position--;

            while (position > UndoFloor)
            {
                CadUndoStep last = undone[undone.Count - 1];
                CadUndoStep before = _steps[position - 1];

                // Nothing from before a group still open goes with a step of it.
                if (_undoGroup != 0 && last.GroupId == _undoGroup && before.GroupId != _undoGroup)
                {
                    break;
                }

                if (
                    !last.JoinsPrevious
                    && !(last.GroupId != 0 && last.GroupId != _undoGroup && before.GroupId == last.GroupId)
                    && !CombinesAdjacent(last, before, position, false)
                )
                {
                    break;
                }

                undone.Add(before);
                position--;
            }

            return undone;
        }

        /// <summary>The steps a redo puts again, the first first, and the position it leaves: the next step, those joined or combined with it, and the rest of its closed group.</summary>
        private List<CadUndoStep> StepsToRedo(out int position)
        {
            position = _position;
            var redone = new List<CadUndoStep> { _steps[position] };
            position++;

            while (position < _steps.Count)
            {
                CadUndoStep last = redone[redone.Count - 1];
                CadUndoStep next = _steps[position];

                if (
                    !next.JoinsPrevious
                    && !(last.GroupId != 0 && last.GroupId != _undoGroup && next.GroupId == last.GroupId)
                    && !CombinesAdjacent(last, next, position, true)
                )
                {
                    break;
                }

                redone.Add(next);
                position++;
            }

            return redone;
        }

        /// <summary>
        /// What UNDO writes for the next undo, as AutoCAD 2021 words it: the name of the step ("LINE"), combined names
        /// ("ZOOM ZOOM", "-LAYER -LAYER"), or "GROUP" and the names of the steps of a group newest first ("GROUP ARC CIRCLE LINE");
        /// null where there is nothing to undo.
        /// </summary>
        internal string NextUndoLabel
        {
            get
            {
                if (!CanUndo)
                {
                    return null;
                }

                List<CadUndoStep> steps = StepsToUndo(out _);
                steps.Reverse();
                return LabelOf(steps, false);
            }
        }

        /// <summary>Whether the step REDO puts again next is what was changed before the first step (<see cref="CadUndoStep.IsBase"/>).</summary>
        internal bool IsNextRedoBase => _position < _steps.Count && _steps[_position].IsBase;

        /// <summary>What UNDO and REDO write for the next redo, oldest first for a group ("GROUP LINE CIRCLE ARC"); null where there is nothing to redo.</summary>
        internal string NextRedoLabel => CanRedo ? LabelOf(StepsToRedo(out _), true) : null;

        /// <summary>The words for one step: its name, or for a step of a routine's command the routine's word and GROUP, in the order U writes them and the reverse for REDO; GROUP first both ways where the command changed nothing (AutoCAD 2021: a routine's DIST is "GROUP TE" for U and for REDO).</summary>
        private static string RoutineLabel(CadUndoStep step, bool redo) =>
            step.Routine == null ? step.Name
            : step.WordedAsGroup ? "GROUP"
            : step.StandsAlone ? step.Routine
            : redo || (step.IsEmpty && !step.CountsAsChange) ? "GROUP " + step.Routine
            : CadTexts.Format("cmd.document.group", step.Routine);

        // A command that closed the group a form left open is one step with it: "CIRCLE GROUP TE" for U, "GROUP TE CIRCLE" for REDO.
        private static string ClosingLabel(CadUndoStep opener, CadUndoStep closer, bool redo) =>
            redo
                ? "GROUP " + opener.Routine + " " + (closer.Routine ?? closer.Name)
                : CadTexts.Format("cmd.document.group-2", (closer.Routine ?? closer.Name), opener.Routine);

        /// <summary>Adds a step of a group to the words U and REDO write for it; the step of a group with nothing in it has none.</summary>
        private static void AddName(List<string> names, CadUndoStep step)
        {
            // What AutoLISP changed has no word of its own in a group (AutoCAD 2021: "GROUP" and the commands' words).
            if (!step.OfLisp && (!step.IsEmpty || step.Name != EmptyGroupStep))
            {
                names.Add(step.Routine ?? step.Name);
            }
        }

        /// <summary>The label of steps passed in execution order (oldest first): newest first on undo, oldest first on redo.</summary>
        private string LabelOf(List<CadUndoStep> steps, bool redo)
        {
            // A closed UNDO BEgin..End group writes "GROUP" followed by its steps newest-first on undo and oldest-first on redo.
            if (steps[0].GroupId != 0 && steps[0].GroupId != _undoGroup)
            {
                var names = new List<string> { "GROUP" };

                if (redo)
                {
                    for (int i = 0; i < steps.Count; i++)
                    {
                        AddName(names, steps[i]);
                    }
                }
                else
                {
                    for (int i = steps.Count - 1; i >= 0; i--)
                    {
                        AddName(names, steps[i]);
                    }
                }

                return string.Join(" ", names);
            }

            // Consecutive ZOOM/PAN or LAYER/-LAYER steps combined by UNDO Control list each non-joined step's name.
            var combined = new List<string>();

            if (redo)
            {
                for (int i = 0; i < steps.Count; i++)
                {
                    if (i + 1 < steps.Count && steps[i + 1].ClosesGroup)
                    {
                        combined.Add(ClosingLabel(steps[i], steps[i + 1], true));
                        i++;
                    }
                    else if (!steps[i].JoinsPrevious || i == 0)
                    {
                        combined.Add(RoutineLabel(steps[i], true));
                    }
                }
            }
            else
            {
                for (int i = steps.Count - 1; i >= 0; i--)
                {
                    if (i > 0 && steps[i].ClosesGroup)
                    {
                        combined.Add(ClosingLabel(steps[i - 1], steps[i], false));
                        i--;
                    }
                    else if (!steps[i].JoinsPrevious || i == 0)
                    {
                        combined.Add(RoutineLabel(steps[i], false));
                    }
                }
            }

            return combined.Count == 1 ? combined[0] : string.Join(" ", combined);
        }
    }
}
