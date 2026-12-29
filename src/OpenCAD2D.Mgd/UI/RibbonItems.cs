using System;
using System.Windows.Controls;
using System.Windows.Input;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>Words on a ribbon panel, AutoCAD's <c>RibbonLabel</c>.</summary>
    public class RibbonLabel : RibbonItem
    {
        /// <summary>Makes a label, which shows its words and no tooltip.</summary>
        public RibbonLabel()
        {
            ShowText = true;
            IsToolTipEnabled = false;
        }

        /// <summary>Gets how the words run: across.</summary>
        public Orientation Orientation => Orientation.Horizontal;
    }

    /// <summary>
    /// A box to type into, AutoCAD's <c>RibbonTextBox</c>. Enter, or leaving the box where
    /// <see cref="AcceptTextOnLostFocus"/>, takes what was typed into <see cref="TextValue"/> and <see cref="Value"/>; with
    /// <see cref="InvokesCommand"/> it then runs <see cref="CommandHandler"/> with the box as the parameter.
    /// </summary>
    public class RibbonTextBox : RibbonItem
    {
        /// <summary>The name of <see cref="CommandHandler"/>.</summary>
        public static readonly string CommandHandlerPropertyName = "CommandHandler";

        /// <summary>The name of <see cref="Value"/>.</summary>
        public static readonly string ValuePropertyName = "Value";

        /// <summary>The name of <see cref="Prompt"/>.</summary>
        public static readonly string PromptPropertyName = "Prompt";

        /// <summary>The name of <see cref="InvokesCommand"/>.</summary>
        public static readonly string InvokesCommandPropertyName = "InvokesCommand";

        /// <summary>The name of <see cref="IsEmptyTextValid"/>.</summary>
        public static readonly string IsEmptyTextValidPropertyName = "IsEmptyTextValid";

        /// <summary>The name of <see cref="AcceptTextOnLostFocus"/>.</summary>
        public static readonly string AcceptTextOnLostFocusPropertyName = "AcceptTextOnLostFocus";

        /// <summary>The name of <see cref="SelectTextOnFocus"/>.</summary>
        public static readonly string SelectTextOnFocusPropertyName = "SelectTextOnFocus";

        private ICommand _handler;
        private string _textValue;
        private object _value;
        private string _prompt;
        private bool _invokes;
        private bool _emptyValid = true;
        private bool _acceptOnLostFocus = true;
        private bool _selectOnFocus;

        /// <summary>Makes an empty box 200 wide.</summary>
        public RibbonTextBox()
        {
            ShowImage = false;
            Width = 200;
            MinWidth = 100;
        }

        /// <summary>Gets or sets what runs once text is taken, where <see cref="InvokesCommand"/>.</summary>
        public ICommand CommandHandler
        {
            get => _handler;
            set => Set(ref _handler, value, CommandHandlerPropertyName);
        }

        /// <summary>Gets or sets the text in the box.</summary>
        public string TextValue
        {
            get => _textValue;
            set => Set(ref _textValue, value, "TextValue");
        }

        /// <summary>
        /// Gets or sets the value behind the text: setting 12 shows "12", null shows nothing. Setting
        /// <see cref="TextValue"/> leaves it, as in AutoCAD 2021.
        /// </summary>
        public object Value
        {
            get => _value;
            set
            {
                if (Equals(_value, value))
                {
                    return;
                }

                _value = value;
                TextValue = ConvertToString(value);
                NotifyPropertyChanged(ValuePropertyName);
            }
        }

        /// <summary>Gets or sets the words an empty box shows.</summary>
        public string Prompt
        {
            get => _prompt;
            set => Set(ref _prompt, value, PromptPropertyName);
        }

        /// <summary>Gets or sets whether text taken runs <see cref="CommandHandler"/>.</summary>
        public bool InvokesCommand
        {
            get => _invokes;
            set => Set(ref _invokes, value, InvokesCommandPropertyName);
        }

        /// <summary>Gets or sets whether an empty box may be taken; where not, the box keeps what it held.</summary>
        public bool IsEmptyTextValid
        {
            get => _emptyValid;
            set => Set(ref _emptyValid, value, IsEmptyTextValidPropertyName);
        }

        /// <summary>Gets or sets whether leaving the box takes what was typed.</summary>
        public bool AcceptTextOnLostFocus
        {
            get => _acceptOnLostFocus;
            set => Set(ref _acceptOnLostFocus, value, AcceptTextOnLostFocusPropertyName);
        }

        /// <summary>Gets or sets whether the text is selected as the box is entered.</summary>
        public bool SelectTextOnFocus
        {
            get => _selectOnFocus;
            set => Set(ref _selectOnFocus, value, SelectTextOnFocusPropertyName);
        }

        /// <summary>Makes the value of text typed: the text itself.</summary>
        /// <param name="source">The text.</param>
        /// <returns>The value.</returns>
        protected virtual object ConvertFromString(string source) => source;

        /// <summary>Makes the text of a value: as it writes itself, empty for null.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        protected virtual string ConvertToString(object value) => value?.ToString() ?? string.Empty;

        // What Enter in the box does.
        internal void Take(string typed)
        {
            typed = typed ?? string.Empty;

            if (typed.Length == 0 && !IsEmptyTextValid)
            {
                return;
            }

            Value = ConvertFromString(typed);
            TextValue = typed;
            ICommand handler = CommandHandler;

            if (InvokesCommand && handler != null && handler.CanExecute(this))
            {
                ToolOwner.Run(handler.GetType().Assembly, () => handler.Execute(this));
            }
        }
    }

    /// <summary>Rows of items one under the other, AutoCAD's <c>RibbonRowPanel</c>: a <see cref="RibbonRowBreak"/> starts a row.</summary>
    public class RibbonRowPanel : RibbonItem
    {
        /// <summary>Makes a row panel with no item.</summary>
        public RibbonRowPanel()
        {
            Items.Holder = this;
            Width = 200;
            MinWidth = 100;
        }

        /// <summary>Gets the items, left to right and, past a row break, on the next row.</summary>
        public RibbonItemCollection Items { get; } = new RibbonItemCollection();

        /// <summary>Gets the items one by one, those of row panels in place of the row panels.</summary>
        /// <returns>The items.</returns>
        public RibbonItemEnumerator GetItemEnumerator() => new RibbonItemEnumerator(Items);
    }

    /// <summary>Starts the next row of a panel or a row panel, AutoCAD's <c>RibbonRowBreak</c>.</summary>
    public class RibbonRowBreak : RibbonItem
    {
        /// <summary>Makes a break.</summary>
        public RibbonRowBreak()
        {
            Width = 200;
            MinWidth = 100;
        }
    }

    /// <summary>Puts the items after it into the panel's slide-out, AutoCAD's <c>RibbonPanelBreak</c>.</summary>
    public class RibbonPanelBreak : RibbonItem
    {
        /// <summary>Makes a break.</summary>
        public RibbonPanelBreak()
        {
            Width = 200;
            MinWidth = 100;
        }
    }

    /// <summary>A line or a gap between items, AutoCAD's <c>RibbonSeparator</c>.</summary>
    public class RibbonSeparator : RibbonItem
    {
        /// <summary>The name of <see cref="SeparatorStyle"/>.</summary>
        public static readonly string SeparatorStylePropertyName = "SeparatorStyle";

        private RibbonSeparatorStyle _style = RibbonSeparatorStyle.Line;

        /// <summary>Makes a separator drawn as a line.</summary>
        public RibbonSeparator() { }

        /// <summary>Gets or sets whether it is a line, a gap or nothing.</summary>
        public RibbonSeparatorStyle SeparatorStyle
        {
            get => _style;
            set => Set(ref _style, value, SeparatorStylePropertyName);
        }
    }
}
