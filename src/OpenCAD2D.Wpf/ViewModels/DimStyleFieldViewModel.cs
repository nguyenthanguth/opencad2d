using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a field of the New, Modify and Override dialogs of dimension styles is: a group's title, a number, an angle, a box to tick, a list, a text.</summary>
    public enum DimFieldKind
    {
        /// <summary>The title of a group of fields, as "Dimension lines".</summary>
        Header,

        /// <summary>A number, typed.</summary>
        Number,

        /// <summary>An angle in degrees, typed; kept in radians.</summary>
        Angle,

        /// <summary>A box ticked or not.</summary>
        Flag,

        /// <summary>One of a list.</summary>
        Choice,

        /// <summary>A text, typed.</summary>
        Text,
    }

    /// <summary>One item of a list field: its words and the value it stands for, and an arrowhead's picture.</summary>
    public sealed class DimChoice
    {
        private readonly Func<string, BitmapSource> _draw;
        private BitmapSource _picture;
        private bool _drawn;

        internal DimChoice(string label, object value, Func<string, BitmapSource> draw = null)
        {
            Label = label;
            Value = value;
            _draw = draw;
        }

        /// <summary>Gets the words, as "Closed filled".</summary>
        public string Label { get; }

        /// <summary>Gets the value it sets.</summary>
        public object Value { get; }

        /// <summary>Gets whether this is "User Arrow..." at the end of an arrowhead list, which asks for a block rather than naming an arrowhead.</summary>
        public bool IsUserArrowEntry => _draw != null && Label == UserArrowChooser.UserArrowEntry;

        /// <summary>
        /// Gets the picture of an arrowhead of the lists of arrowheads, 22 by 12 pixels, drawn the first time it is asked, as
        /// AutoCAD's lists show it: a leader of it pointing left, "Closed filled" a filled triangle; null for an item of any
        /// other list, and where it cannot be drawn; null for "User Arrow...", which draws nothing.
        /// </summary>
        public BitmapSource Picture
        {
            get
            {
                if (!_drawn && _draw != null && !IsUserArrowEntry)
                {
                    _drawn = true;
                    _picture = _draw(Label);
                }

                return _picture;
            }
        }

        /// <inheritdoc/>
        public override string ToString() => Label;
    }

    /// <summary>
    /// A field of the dialogs of a dimension style, as the design lays them out: its label with the dimension variable it sets
    /// beside it (as DIMASZ), and its value read from and written to the dialog's working values, a number typed as text; greyed
    /// where the values make it mean nothing, as Length is while fixed length extension lines are off.
    /// </summary>
    public sealed class DimFieldViewModel : ObservableObject
    {
        private readonly Func<object> _get;
        private readonly Action<object> _set;
        private readonly Action _changed;
        private readonly Func<bool> _enabled;
        private string _text;
        private bool _isActive;
        private bool _isLit;

        internal DimFieldViewModel(
            DimFieldKind kind,
            string label,
            string variable,
            Func<object> get,
            Action<object> set,
            IReadOnlyList<DimChoice> choices,
            Action changed,
            Func<bool> enabled = null,
            string shown = null
        )
        {
            Kind = kind;
            Label = label;
            PairWords = label;
            Variable = variable;
            VariableText = shown ?? variable;
            PreviewKey = kind == DimFieldKind.Header ? string.Empty : variable;
            _get = get;
            _set = set;
            _changed = changed;
            _enabled = enabled;
            Choices = choices ?? Array.Empty<DimChoice>();
            _text = TextOf(get?.Invoke());
        }

        /// <summary>Gets what the field is.</summary>
        public DimFieldKind Kind { get; }

        /// <summary>Gets the label, as "Arrow size:".</summary>
        public string Label { get; }

        /// <summary>Gets the variable it sets, as DIMASZ; empty for a group's title.</summary>
        public string Variable { get; }

        /// <summary>Gets the variables shown beside the label: the variable, or the two a field sets, as "DIMTIH · DIMTOH".</summary>
        public string VariableText { get; }

        /// <summary>
        /// Gets the width of the box beside the label, in device-independent pixels: 190 in the left column and the wide group, 150
        /// in the right column, as the design sets them; a box to tick takes only the room it needs.
        /// </summary>
        public double FieldWidth { get; internal set; } = 190;

        /// <summary>
        /// Gets whether the box sits under the label, the width of its group box, not beside it: a list of the right column, whose
        /// 150 would cut its words.
        /// </summary>
        public bool IsStacked { get; internal set; }

        /// <summary>
        /// Gets the words after the box of a field that shares a row with another, as "Dim line 1" for "Suppress dim line 1" on the
        /// row "Suppress: [ ] Dim line 1 [ ] Dim line 2"; the label for any other field.
        /// </summary>
        public string PairWords { get; internal set; }

        /// <summary>Gets whether the field can be changed: false where the values make it mean nothing, as the design greys it.</summary>
        public bool IsEnabled => _enabled == null || _enabled();

        /// <summary>Gets whether the "…" of the Text style field is shown, which opens the Text Style dialog.</summary>
        public bool HasTextStyleButton => Variable == "DIMTXSTY";

        /// <summary>
        /// Gets the key the preview knows the field by, as <see cref="CadDimStyleEditor.PartsOf"/> takes it: the variable, but for the
        /// second field of one variable (the centre mark's size <c>DIMCEN#</c>, the frame round the text <c>DIMGAP#</c>) and the
        /// placement of the alternate units (<c>DIMPOST\X</c>); empty for a group's title.
        /// </summary>
        public string PreviewKey { get; private set; } = string.Empty;

        /// <summary>Gets whether the field is the one the preview shows: the one under the pointer, else the one with the keyboard focus.</summary>
        public bool IsActive
        {
            get => _isActive;
            internal set => Set(ref _isActive, value);
        }

        /// <summary>Gets whether the field sets the part of the preview under the pointer, so that the form marks its row.</summary>
        public bool IsLit
        {
            get => _isLit;
            internal set => Set(ref _isLit, value);
        }

        /// <summary>Gets the value as the field shows it: the item of a list, <c>on</c> or <c>off</c> for a box, the text of the others.</summary>
        internal string ValueText =>
            Kind == DimFieldKind.Choice ? SelectedChoice?.Label ?? string.Empty
            : Kind == DimFieldKind.Flag ? (IsChecked ? "on" : "off")
            : _text;

        /// <summary>Gives the field a key of its own for the preview where its variable is another field's too.</summary>
        internal DimFieldViewModel WithKey(string key)
        {
            PreviewKey = key;
            return this;
        }

        /// <summary>
        /// Gets the swatch of a colour field as 0xRRGGBB: the colour chosen, white for ByBlock and ByLayer as the design draws
        /// them; null for a field of no colour, or a fill of none.
        /// </summary>
        public int? SwatchRgb =>
            _get?.Invoke() is DxfColor colour
                ? (colour.IsByBlock || colour.IsByLayer ? 0xFFFFFF : colour.ColorValue & 0xFFFFFF)
                : (int?)null;

        /// <summary>Gets the items of a list field.</summary>
        public IReadOnlyList<DimChoice> Choices { get; private set; }

        /// <summary>Gets or sets the text of a number, an angle or a text field, as typed; written when it reads.</summary>
        public string Text
        {
            get => _text;
            set
            {
                if (!Set(ref _text, value ?? string.Empty))
                {
                    return;
                }

                Raise(nameof(IsValid));

                if (Kind == DimFieldKind.Text)
                {
                    _set(_text);
                }
                else if (
                    double.TryParse(_text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    && !double.IsNaN(number)
                    && !double.IsInfinity(number)
                )
                {
                    _set(Kind == DimFieldKind.Angle ? number * Math.PI / 180.0 : number);
                }
                else
                {
                    return;
                }

                _changed();
            }
        }

        /// <summary>Gets whether the text typed reads as a number, for a number or an angle field; true for the others.</summary>
        public bool IsValid =>
            (Kind != DimFieldKind.Number && Kind != DimFieldKind.Angle)
            || double.TryParse((_text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        /// <summary>Gets or sets whether a box field is ticked.</summary>
        public bool IsChecked
        {
            get => _get?.Invoke() is bool on && on;
            set
            {
                _set(value);
                Raise(nameof(IsChecked));
                _changed();
            }
        }

        /// <summary>Gets or sets the item of a list field: that of the value the field reads, matched by its text.</summary>
        public DimChoice SelectedChoice
        {
            get
            {
                string now = CadDimStyleEditor.Text(_get?.Invoke());
                return Choices.FirstOrDefault(c =>
                    string.Equals(CadDimStyleEditor.Text(c.Value), now, StringComparison.OrdinalIgnoreCase)
                );
            }
            set
            {
                if (value == null)
                {
                    return;
                }

                _set(value.Value);
                Raise(nameof(SelectedChoice));
                _changed();
            }
        }

        /// <summary>Reads the value again, after another field set it.</summary>
        internal void Refresh()
        {
            string now = TextOf(_get?.Invoke());

            // A number being typed ("2." on its way to 2.5) is kept while it reads as the value it set.
            bool same =
                Kind == DimFieldKind.Text
                    ? _text == now
                    : double.TryParse(
                        (_text ?? string.Empty).Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double typed
                    )
                        && TextOf(Kind == DimFieldKind.Angle ? typed * Math.PI / 180.0 : typed) == now;

            if (!same)
            {
                _text = now;
                Raise(nameof(Text));
                Raise(nameof(IsValid));
            }

            Raise(nameof(IsChecked));
            Raise(nameof(SelectedChoice));
            Raise(nameof(IsEnabled));
            Raise(nameof(SwatchRgb));
        }

        /// <summary>Gives the list new items, the drawing's text styles after the Text Style dialog.</summary>
        internal void SetChoices(IReadOnlyList<DimChoice> choices)
        {
            Choices = choices;
            Raise(nameof(Choices));
            Raise(nameof(SelectedChoice));
        }

        private string TextOf(object value)
        {
            switch (value)
            {
                case double number when Kind == DimFieldKind.Angle:
                    return (number * 180.0 / Math.PI).ToString("0.####", CultureInfo.InvariantCulture);
                case double number:
                    return number.ToString("0.0###", CultureInfo.InvariantCulture);
                default:
                    return value as string ?? CadDimStyleEditor.Text(value);
            }
        }

        /// <inheritdoc/>
        public override string ToString() =>
            Label
            + " "
            + (
                Kind == DimFieldKind.Flag ? IsChecked.ToString()
                : Kind == DimFieldKind.Choice ? SelectedChoice?.Label
                : _text
            );
    }
}
