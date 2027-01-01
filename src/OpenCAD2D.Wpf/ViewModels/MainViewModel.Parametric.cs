using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Parametric ribbon tab, as AutoCAD 2021's for what the presenter has: Geometric (Auto Constrain, the twelve
    /// geometric constraints, Show/Hide, Show All, Hide All), Dimensional (Linear with Horizontal and Vertical, Aligned, Radius,
    /// Diameter, Angular, Convert, Show/Hide, Show All, Hide All and, in its slide-out, the two constraint modes) and Manage
    /// (Delete Constraints, Parameters Manager). The launchers of Geometric and Dimensional open Constraint Settings on their
    /// tabs. A button starts its command through <see cref="MainViewModel.StartCommandCommand"/>, as the buttons of Home do;
    /// Show All and Hide All of Geometric work on the bars of the working space through the document.
    /// </summary>
    public sealed class ParametricRibbonViewModel : ObservableObject
    {
        internal ParametricRibbonViewModel(MainViewModel model)
        {
            Model = model;
            ShowAllCommand = new DelegateCommand(_ => model.ShowAllConstraintBars(true), _ => model.HasDocument);
            SettingsCommand = new DelegateCommand(
                _ => model.StartCommandCommand.Execute("CONSTRAINTSETTINGS"),
                _ => model.HasDocument
            );
            HideAllCommand = new DelegateCommand(_ => model.ShowAllConstraintBars(false), _ => model.HasDocument);
            DimensionalSettingsCommand = new DelegateCommand(
                _ => model.OpenConstraintSettings(1),
                _ => model.HasDocument
            );
            DisplayAllCommand = new DelegateCommand(
                p => model.DisplayAllDimensionalConstraints(((p as string) ?? string.Empty).EndsWith("Showall")),
                _ => model.HasDocument
            );
            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.HasDocument))
                {
                    DelegateCommand.RaiseCanExecuteChanged(
                        ShowAllCommand,
                        SettingsCommand,
                        HideAllCommand,
                        DimensionalSettingsCommand,
                        DisplayAllCommand
                    );
                }

                // CCONSTRAINTFORM typed on the command line, or the drawing changed: the pressed mode follows.
                if (
                    e.PropertyName == nameof(MainViewModel.Revision)
                    || e.PropertyName == nameof(MainViewModel.HasDocument)
                )
                {
                    Raise(nameof(IsDynamicMode));
                    Raise(nameof(IsAnnotationalMode));
                }
            };
        }

        /// <summary>Gets the window's view model, whose commands the buttons run.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets the command of Show All: every constraint bar of the working space shown.</summary>
        public ICommand ShowAllCommand { get; }

        /// <summary>Gets the command of the launcher of Geometric: Constraint Settings on its Geometric tab.</summary>
        public ICommand SettingsCommand { get; }

        /// <summary>Gets the command of the launcher of Dimensional: Constraint Settings on its Dimensional tab.</summary>
        public ICommand DimensionalSettingsCommand { get; }

        /// <summary>
        /// Gets the command of Show All and Hide All of Dimensional, given "DCDISPLAY Showall" or "DCDISPLAY Hideall": DCDISPLAY run
        /// with Showall or Hideall, as AutoCAD 2021's macros do.
        /// </summary>
        public ICommand DisplayAllCommand { get; }

        /// <summary>
        /// Gets or sets whether new dimensional constraints are dynamic (CCONSTRAINTFORM 0, the Dynamic Constraint Mode of the
        /// slide-out of Dimensional): true while that is the form in force. Setting true puts it in force as one undo step
        /// through SETVAR (matching typing CCONSTRAINTFORM); setting false changes nothing, one of the two modes always being in force.
        /// </summary>
        public bool IsDynamicMode
        {
            get => Model.Session != null && Model.Session.Constraints.Form == 0;
            set => SetForm(0, value);
        }

        /// <summary>
        /// Gets or sets whether new dimensional constraints are annotational (CCONSTRAINTFORM 1, the Annotational Constraint Mode
        /// of the slide-out of Dimensional): true while that is the form in force. Setting true puts it in force as one undo step
        /// through SETVAR (matching typing CCONSTRAINTFORM); setting false changes nothing, one of the two modes always being in force.
        /// </summary>
        public bool IsAnnotationalMode
        {
            get => Model.Session != null && Model.Session.Constraints.Form == 1;
            set => SetForm(1, value);
        }

        private void SetForm(int form, bool on)
        {
            if (on && Model.Session != null && Model.Session.Constraints.Form != form)
            {
                Model.SetRibbonVariable("CCONSTRAINTFORM", form);
            }

            Raise(nameof(IsDynamicMode));
            Raise(nameof(IsAnnotationalMode));
        }

        /// <summary>Gets the command of Hide All: every constraint bar of the working space hidden.</summary>
        public ICommand HideAllCommand { get; }
    }

    /// <summary>
    /// The Parametric tab, the Constraint Settings dialog of CONSTRAINTSETTINGS and the Parameters Manager palette of
    /// PARAMETERS, each shown through a function the workspace sets, so that a test drives them with none; with none,
    /// CONSTRAINTSETTINGS says the dialog is shown by the window.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private CadBuiltInTab _parametricTab;
        private ParametersPaletteViewModel _parameters;
        private bool _isParametersShown;
        private int _constraintSettingsTab;

        /// <summary>Gets the Parametric ribbon tab, always shown, after Annotate and before View.</summary>
        public CadWorkspaceExtension ParametricTab
        {
            get
            {
                if (_parametricTab == null)
                {
                    _parametricTab = new CadBuiltInTab(
                        CadTexts.Get("ui.main.parametric"),
                        new ParametricRibbonViewModel(this)
                    );
                    _builtInTabs.Add(_parametricTab);
                }

                return _parametricTab;
            }
        }

        /// <summary>Gets or sets how the workspace shows the Constraint Settings dialog: true when OK was pressed, the settings then taken.</summary>
        public Func<ConstraintSettingsViewModel, bool> ShowConstraintSettings { get; set; }

        /// <summary>Gets or sets how the workspace shows (true) or closes (false) the Parameters Manager palette.</summary>
        public Action<ParametersPaletteViewModel, bool> ShowParameters { get; set; }

        /// <summary>Gets whether the Parameters Manager palette is open.</summary>
        public bool IsParametersShown
        {
            get => _isParametersShown;
            private set => Set(ref _isParametersShown, value);
        }

        /// <summary>Tells the model the Parameters Manager palette is open or closed; the palette's <c>Closed</c> event calls it with false when its window closes.</summary>
        /// <param name="shown">Whether it is open.</param>
        public void NoteParametersShown(bool shown)
        {
            IsParametersShown = shown;

            if (Session != null)
            {
                Session.ParametersShown = shown;
            }
        }

        /// <summary>
        /// Closes the Parameters Manager palette through PARAMETERSCLOSE when it is already open, as AutoCAD 2021's ribbon
        /// macro does on a second press; returns false when closed so <see cref="StartButtonCommand"/> runs PARAMETERS.
        /// </summary>
        private bool ToggleParameters()
        {
            if (!IsParametersShown)
            {
                return false;
            }

            StartCommand("PARAMETERSCLOSE");
            return true;
        }

        /// <summary>
        /// The launchers of Geometric and Dimensional: CONSTRAINTSETTINGS started, the dialog opening on the tab given (0
        /// Geometric, 1 Dimensional), which the command itself, typed, opens on Geometric.
        /// </summary>
        /// <param name="tab">The tab.</param>
        internal void OpenConstraintSettings(int tab)
        {
            _constraintSettingsTab = tab;

            try
            {
                StartCommand("CONSTRAINTSETTINGS");
            }
            finally
            {
                _constraintSettingsTab = 0;
            }
        }

        /// <summary>CONSTRAINTSETTINGS' dialog: over the session's settings, OK giving the command those the boxes hold.</summary>
        private void OnConstraintSettingsRequested(CadUiRequestEventArgs e)
        {
            if (ShowConstraintSettings == null || !(e.Payload is CadConstraintSettingsRequest request))
            {
                return;
            }

            var dialog = new ConstraintSettingsViewModel(request) { Tab = _constraintSettingsTab };
            request.Action = CadDialogAction.Cancel;

            if (ShowConstraintSettings(dialog) && dialog.IsValid)
            {
                dialog.Commit();
            }

            e.Handled = true;
        }

        /// <summary>PARAMETERS (payload true) shows the Parameters Manager over the document, PARAMETERSCLOSE (false) closes it.</summary>
        private void OnParametersRequested(CadUiRequestEventArgs e)
        {
            if (ShowParameters == null)
            {
                return;
            }

            bool show = !(e.Payload is bool shown) || shown;
            if (_parameters == null)
            {
                _parameters = new ParametersPaletteViewModel();
                _parameters.Closed += (s, args) => NoteParametersShown(false);
            }

            _parameters.Document = Document;
            ShowParameters(_parameters, show);
            NoteParametersShown(show);
            e.Handled = true;
        }

        /// <summary>Makes the palette follow the document shown: called when the current drawing changes.</summary>
        private void FollowParametersDocument()
        {
            if (_parameters != null)
            {
                _parameters.Document = Document;
            }

            if (Session != null)
            {
                Session.ParametersShown = _isParametersShown;
            }
        }

        /// <summary>The ribbon's Show All and Hide All: the bars of every constrained object of the working space shown or hidden for good.</summary>
        internal void ShowAllConstraintBars(bool show)
        {
            CadDocument document = Document;

            if (document == null)
            {
                return;
            }

            if (show)
            {
                document.ConstraintBars.ShowAll(document.WorkingSpace);
            }
            else
            {
                document.ConstraintBars.HideAll(document.WorkingSpace);
            }

            Revision++;
        }

        /// <summary>
        /// Show All and Hide All of Dimensional: DCDISPLAY answered Showall or Hideall, as AutoCAD 2021's macros do; the
        /// objects selected before are selected again after it.
        /// </summary>
        /// <param name="show">True to show the dynamic dimensional constraints, false to hide them.</param>
        internal void DisplayAllDimensionalConstraints(bool show)
        {
            CadDocument document = Document;

            if (document == null)
            {
                return;
            }

            List<string> kept = document.Selection.Handles.OrderBy(h => h, StringComparer.Ordinal).ToList();
            document.Selection.Clear();
            StartCommand("DCDISPLAY");

            if (Session != null && Session.IsRunning && Session.Current?.Name == "DCDISPLAY")
            {
                Execute(show ? "Showall" : "Hideall");
            }

            if (kept.Count > 0)
            {
                document.Selection.Set(kept);
            }
        }

        /// <summary>Redraws the canvas where the constraint bars changed without the drawing changing.</summary>
        private void OnConstraintBarsChanged(object sender, EventArgs e) => Revision++;
    }
}
