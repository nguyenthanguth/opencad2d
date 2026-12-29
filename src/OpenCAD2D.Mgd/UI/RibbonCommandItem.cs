using System;
using System.Windows.Controls;
using System.Windows.Input;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// An item that runs something when it is clicked, AutoCAD's <c>RibbonCommandItem</c>. The click asks
    /// <see cref="CommandHandler"/>'s <c>CanExecute</c> and calls its <c>Execute</c> on the window's thread, the item itself
    /// the parameter of both.
    /// </summary>
    public class RibbonCommandItem : RibbonItem
    {
        /// <summary>The name of <see cref="CommandHandler"/>.</summary>
        public static readonly string CommandHandlerPropertyName = "CommandHandler";

        /// <summary>The name of <see cref="CommandParameter"/>.</summary>
        public static readonly string CommandParameterPropertyName = "CommandParameter";

        /// <summary>The name of <see cref="IsCheckable"/>.</summary>
        public static readonly string IsCheckablePropertyName = "IsCheckable";

        /// <summary>The name of <see cref="IsChecked"/>.</summary>
        public static readonly string IsCheckedPropertyName = "IsChecked";

        private ICommand _handler;
        private object _parameter;
        private bool _isCheckable;
        private bool _isChecked;

        /// <summary>Makes an item with no command.</summary>
        public RibbonCommandItem() { }

        /// <summary>Gets or sets what the click runs; null for nothing.</summary>
        public ICommand CommandHandler
        {
            get => _handler;
            set => Set(ref _handler, value, CommandHandlerPropertyName);
        }

        /// <summary>Gets or sets what the tool keeps for its handler, which reads it from the item it is given.</summary>
        public object CommandParameter
        {
            get => _parameter;
            set => Set(ref _parameter, value, CommandParameterPropertyName);
        }

        /// <summary>Gets or sets whether a click turns the item on and off.</summary>
        public bool IsCheckable
        {
            get => _isCheckable;
            set => Set(ref _isCheckable, value, IsCheckablePropertyName);
        }

        /// <summary>Gets or sets whether the item is on.</summary>
        public virtual bool IsChecked
        {
            get => _isChecked;
            set => Set(ref _isChecked, value, IsCheckedPropertyName);
        }

        // What a click does before the handler runs.
        internal virtual void Check()
        {
            if (IsCheckable)
            {
                IsChecked = !IsChecked;
            }
        }

        internal void Click()
        {
            Check();
            Execute();
        }

        internal void Execute() => Run(CommandHandler, this);

        internal static void Run(ICommand handler, object parameter)
        {
            if (handler != null && handler.CanExecute(parameter))
            {
                ToolOwner.Run(handler.GetType().Assembly, () => handler.Execute(parameter));
            }
        }
    }

    /// <summary>
    /// A button of the ribbon, AutoCAD's <c>RibbonButton</c>: small with its words beside the picture, or large with them
    /// under it (<see cref="Orientation"/> vertical). A new button shows no words, as in AutoCAD 2021.
    /// </summary>
    public class RibbonButton : RibbonCommandItem
    {
        /// <summary>The name of <see cref="Orientation"/>.</summary>
        public static readonly string OrientationPropertyName = "Orientation";

        private Orientation _orientation = Orientation.Horizontal;

        /// <summary>Makes a button.</summary>
        public RibbonButton() { }

        /// <summary>Gets or sets whether the words are beside the picture or under it.</summary>
        public Orientation Orientation
        {
            get => _orientation;
            set => Set(ref _orientation, value, OrientationPropertyName);
        }
    }

    /// <summary>A button that stays on or off, AutoCAD's <c>RibbonToggleButton</c>: a click turns it, then runs its command.</summary>
    public class RibbonToggleButton : RibbonButton
    {
        /// <summary>The name of <see cref="CheckState"/>.</summary>
        public static readonly string CheckStatePropertyName = "CheckState";

        /// <summary>The name of <see cref="IsThreeState"/>.</summary>
        public static readonly string IsThreeStatePropertyName = "IsThreeState";

        private bool? _state = false;
        private bool _threeState;

        /// <summary>Makes a button that is off.</summary>
        public RibbonToggleButton() => IsCheckable = true;

        // The radio group the button is in; null for none.
        internal RibbonRadioButtonGroup Group { get; set; }

        /// <summary>Raised when <see cref="CheckState"/> changes.</summary>
        public event EventHandler CheckStateChanged;

        /// <summary>Gets or sets whether the button is on.</summary>
        public override bool IsChecked
        {
            get => _state == true;
            set => CheckState = value;
        }

        /// <summary>Gets or sets on, off, or neither, which is allowed where <see cref="IsThreeState"/>.</summary>
        /// <exception cref="ArgumentException">Thrown for null on a button of two states.</exception>
        public bool? CheckState
        {
            get => _state;
            set
            {
                if (value == null && !IsThreeState)
                {
                    throw new ArgumentException("CheckState can't be null when IsThreeState is false.");
                }

                if (_state == value)
                {
                    return;
                }

                _state = value;
                NotifyPropertyChanged(IsCheckedPropertyName);
                OnCheckStateChanged();
                NotifyPropertyChanged(CheckStatePropertyName);
                Group?.Turned(this);
            }
        }

        /// <summary>Gets or sets whether the button has a third state, neither on nor off.</summary>
        public bool IsThreeState
        {
            get => _threeState;
            set => Set(ref _threeState, value, IsThreeStatePropertyName);
        }

        // On or off as the button is drawn, told to no one: no code of a tool runs while the window reads the ribbon.
        internal void Settle(bool on) => _state = on;

        /// <summary>Raises <see cref="CheckStateChanged"/>.</summary>
        protected virtual void OnCheckStateChanged() => CheckStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A check box of the ribbon, AutoCAD's <c>RibbonCheckBox</c>: its words beside the box.</summary>
    public class RibbonCheckBox : RibbonCommandItem
    {
        private bool? _checked = false;

        /// <summary>Makes a box that is not ticked.</summary>
        public RibbonCheckBox()
        {
            IsCheckable = true;
            Width = 200;
        }

        /// <summary>Gets or sets whether the box is ticked; null for neither.</summary>
        public new bool? IsChecked
        {
            get => _checked;
            set => Set(ref _checked, value, IsCheckedPropertyName);
        }

        internal override void Check() => IsChecked = IsChecked != true;
    }
}
