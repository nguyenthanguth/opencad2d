using System;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The managers of the drawing, each shown through a function the workspace sets, so that a test drives them with none:
    /// the Block Attribute Manager (BATTMAN), Edit Attributes (INSERT with ATTDIA 1), Purge (PURGE) and the question before
    /// each object it purges, Object Grouping (CLASSICGROUP), Leader Settings (QLEADER) and Geometric Tolerance (TOLERANCE).
    /// With none set, each command asks its typed form or says it has none.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>Gets or sets how the workspace shows the Block Attribute Manager; the action it closed with is in its request.</summary>
        public Func<BlockAttributeManagerViewModel, bool> ShowBlockAttributeManager { get; set; }

        /// <summary>Gets or sets how the workspace shows Edit Attributes; the action it closed with is in its request.</summary>
        public Func<EditAttributesViewModel, bool> ShowEditAttributes { get; set; }

        /// <summary>Gets or sets how the workspace shows Purge; Select Objects, where pressed, is in its request.</summary>
        public Func<PurgeViewModel, bool> ShowPurge { get; set; }

        /// <summary>
        /// Gets or sets how the workspace asks whether to purge one object, "Purge layer "TMP"?": true purges it, false keeps
        /// it, null stops the purge. With none set, Purge purges without asking.
        /// </summary>
        public Func<string, bool?> ConfirmPurgeItem { get; set; }

        /// <summary>Gets or sets how the workspace shows Object Grouping; the action it closed with is in its request.</summary>
        public Func<GroupManagerViewModel, bool> ShowGroupManager { get; set; }

        /// <summary>Gets or sets how the workspace shows the Layer States Manager; the action it closed with is in its request.</summary>
        public Func<LayerStatesViewModel, bool> ShowLayerStates { get; set; }

        /// <summary>Gets or sets how the workspace shows Edit Drawing Scales (SCALELISTEDIT); the action it closed with is in its request.</summary>
        public Func<ScaleListEditViewModel, bool> ShowScaleList { get; set; }

        /// <summary>Gets or sets how the workspace shows Leader Settings (QLEADER's Settings); the action it closed with is in its request.</summary>
        public Func<LeaderSettingsViewModel, bool> ShowLeaderSettings { get; set; }

        /// <summary>Gets or sets how the workspace shows the Field dialog (FIELD, and Insert Field of the text editor); the action it closed with is in its request.</summary>
        internal Func<FieldDialogViewModel, bool> ShowField { get; set; }

        /// <summary>A Field dialog for the drawing shown: its previews are evaluated with the session's system variables.</summary>
        internal CadFieldRequest NewFieldRequest() =>
            new CadFieldRequest(
                Session != null
                    ? CadCommands.FieldContext(Session, CadFieldContexts.Demand)
                    : new CadFieldContext(Document)
            );

        /// <summary>
        /// Asks for a field in the Field dialog where the dialog that asks cannot be left to pick, as the attribute dialogs:
        /// Select object gives the object selected in the drawing, said at once where none is.
        /// </summary>
        /// <param name="request">The dialog, with the field to edit loaded where one is.</param>
        /// <returns>The field in its markers; null where the dialog was cancelled or the window shows none.</returns>
        internal string AskField(CadFieldRequest request)
        {
            string code = null;
            AskField(request, c => code = c, false);
            return code;
        }

        /// <summary>
        /// Asks for a field in the Field dialog while a text editor is open. Select object takes the object selected in the
        /// drawing; with none selected the dialog goes away, "Select object:" is written and the next object clicked is taken
        /// (<see cref="PickFieldObject"/>), the dialog coming back with it, as AutoCAD 2021's Select object button does.
        /// </summary>
        /// <param name="request">The dialog, with the field to edit loaded where one is.</param>
        /// <param name="insert">What takes the field's code, now or after the pick.</param>
        internal void AskFieldInEditor(CadFieldRequest request, Action<string> insert) =>
            AskField(request, insert, true);

        private void AskField(CadFieldRequest request, Action<string> insert, bool canPick)
        {
            _fieldPick = null;

            while (ShowField != null)
            {
                request.Action = CadFieldAction.Cancel;
                IsFieldDialogShown = true;

                try
                {
                    ShowField(new FieldDialogViewModel(request));
                }
                finally
                {
                    IsFieldDialogShown = false;
                }

                if (request.Action != CadFieldAction.SelectObject)
                {
                    if (request.Action == CadFieldAction.Ok && request.Code.Length > 0)
                    {
                        insert(request.Code);
                    }

                    return;
                }

                string picked = Document?.Selection.Handles.FirstOrDefault();

                if (picked != null)
                {
                    request.SetObject(picked);
                }
                else if (canPick)
                {
                    _fieldPick = handle =>
                    {
                        request.SetObject(handle);
                        AskField(request, insert, true);
                    };
                    Session?.Write("Select object:");
                    SyncHistory();
                    return;
                }
                else
                {
                    Session?.Write(
                        "Select an object of the drawing before the text editor is opened: the Object field reads it."
                    );
                }
            }
        }

        // What takes the object picked for a field of a text being edited; null where none is asked for.
        private Action<string> _fieldPick;

        /// <summary>Gets whether the Field dialog of a text being edited is open: the box losing the keyboard to it does not end the edit.</summary>
        internal bool IsFieldDialogShown { get; private set; }

        /// <summary>Gets whether an object is being picked for a field of the text being edited.</summary>
        internal bool IsPickingFieldObject => _fieldPick != null;

        /// <summary>Gives the object clicked to the field asked for.</summary>
        /// <param name="handle">The object's handle; null where nothing was under the click, which keeps asking.</param>
        /// <returns>Whether an object was being picked and the handle was taken.</returns>
        internal bool PickFieldObject(string handle)
        {
            Action<string> pick = _fieldPick;

            if (pick == null || handle == null)
            {
                return false;
            }

            _fieldPick = null;
            pick(handle);
            SyncHistory();
            return true;
        }

        /// <summary>Ends the pick of an object for a field, as Esc or closing the text editor does.</summary>
        internal void CancelFieldPick() => _fieldPick = null;

        /// <summary>
        /// What the % button (Insert field) of the attribute dialogs calls: the Field dialog over the drawing shown, its field in
        /// the markers the text takes; null where the window shows no Field dialog, which leaves the button grey.
        /// </summary>
        private Func<string> AskFieldInDialog =>
            ShowField == null ? (Func<string>)null : () => AskField(NewFieldRequest());

        /// <summary>Gets or sets how the workspace shows Geometric Tolerance (TOLERANCE, and the Tolerance of LEADER and QLEADER); the action it closed with is in its request.</summary>
        public Func<GeometricToleranceViewModel, bool> ShowGeometricTolerance { get; set; }

        /// <summary>A request of a manager: its dialog shown where the workspace shows it, the request answered.</summary>
        private void OnManagerRequested(CadUiRequestEventArgs e)
        {
            switch (e.Payload)
            {
                case CadAttributeManagerRequest manager when ShowBlockAttributeManager != null:
                    e.Handled = ShowBlockAttributeManager(
                        new BlockAttributeManagerViewModel(manager) { AskField = AskFieldInDialog }
                    );
                    break;
                case CadAttributeValuesRequest values when ShowEditAttributes != null:
                    e.Handled = ShowEditAttributes(new EditAttributesViewModel(values));
                    break;
                case CadPurgeRequest purge when ShowPurge != null:
                    var purging = new PurgeViewModel(purge);

                    // Find Non-Purgeable Items of the ribbon: the window opens on the named items in use.
                    if (_openNonPurgeable)
                    {
                        purging.Mode = purging.Modes[1];
                    }

                    e.Handled = ShowPurge(purging);
                    break;
                case string question when e.Name == "PURGEITEM" && ConfirmPurgeItem != null:
                    bool? answer = ConfirmPurgeItem(question);
                    e.Answer =
                        answer == null ? null
                        : answer.Value ? "Yes"
                        : "No";
                    e.Handled = true;
                    break;
                case CadGroupManagerRequest groups when ShowGroupManager != null:
                    e.Handled = ShowGroupManager(new GroupManagerViewModel(groups));
                    break;
                case CadLayerStatesRequest states when ShowLayerStates != null:
                    e.Handled = ShowLayerStates(new LayerStatesViewModel(states));
                    break;
                case CadScaleListRequest scales when ShowScaleList != null:
                    e.Handled = ShowScaleList(new ScaleListEditViewModel(scales));
                    break;
                case CadQLeaderRequest leader when ShowLeaderSettings != null:
                    e.Handled = ShowLeaderSettings(new LeaderSettingsViewModel(leader));
                    break;
                case CadFieldRequest field when ShowField != null:
                    e.Handled = ShowField(new FieldDialogViewModel(field));
                    break;
                case CadToleranceRequest tolerance when ShowGeometricTolerance != null:
                    e.Handled = ShowGeometricTolerance(new GeometricToleranceViewModel(tolerance));
                    break;
            }
        }

        /// <summary>
        /// Edit Drawing Scales through <paramref name="show"/>, over the drawing shown, with no command run or fed: what the window
        /// shows over Options, as AutoCAD's Options button does. On OK the list is written as one undo step, as SCALELISTEDIT does.
        /// </summary>
        /// <param name="show">How the dialog is shown: true where it answered the request.</param>
        internal void EditScaleList(Func<ScaleListEditViewModel, bool> show)
        {
            CadDocument document = _current?.Document;

            if (document == null || show == null)
            {
                return;
            }

            CadEditResult result = CadCommands.EditScaleList(document, request =>
                show(new ScaleListEditViewModel(request))
            );

            if (result != null && !result.Succeeded)
            {
                Say(result.Message);
            }
        }
    }
}
