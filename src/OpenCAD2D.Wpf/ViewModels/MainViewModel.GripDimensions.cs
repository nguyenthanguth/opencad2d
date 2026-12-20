using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One field of the dimensional input shown while a grip is stretched (<see cref="MainViewModel.GripDimensionFields"/>): its
    /// name, "Length", "Length change", "Angle", "Angle change" or "Radius", and its value, "150.00" or "45.0" with the unit "°".
    /// </summary>
    public sealed class DynamicInputDimensionViewModel
    {
        internal DynamicInputDimensionViewModel(string name, string text, string unit, bool isActive, bool isLocked)
        {
            Name = name;
            Text = text;
            Unit = unit;
            IsActive = isActive;
            IsLocked = isLocked;
        }

        /// <summary>Gets what the field measures, "Length", "Length change (after)", "Radius".</summary>
        public string Name { get; }

        /// <summary>Gets the value: what is typed or locked, else what the object has with the grip at the cursor.</summary>
        public string Text { get; }

        /// <summary>Gets the unit written after the value: "°" for an angle, empty for a length.</summary>
        public string Unit { get; }

        /// <summary>Gets whether what is typed goes into this field, drawn framed in the accent.</summary>
        public bool IsActive { get; }

        /// <summary>Gets whether the field holds a number, typed or locked by Tab, drawn with a lock.</summary>
        public bool IsLocked { get; }

        /// <inheritdoc/>
        public override string ToString() => Name + " " + Text + Unit;
    }

    /// <summary>
    /// The dimensional input of a grip stretched, as AutoCAD 2021's DYNDIGRIP and DYNDIVIS give it: the fields show the
    /// object's own dimensions with the grip at the cursor, not the distance from the grip.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private const string GripStretchMessage = "Specify stretch point";

        private CadGripDimensions _gripDimensions;
        private CadPrompt _gripDimensionsPrompt;
        private int _gripDimensionsBits = -1;
        private string[] _gripLocked = Array.Empty<string>();
        private int _gripActive;

        /// <summary>
        /// Gets whether the fields are the dimensions of the object while a grip is stretched: a line's end, a vertex of a
        /// polyline, an end of an arc or a quadrant of a circle, DYN with dimension input on, and DYNDIGRIP naming a field the
        /// object has. The fields are then <see cref="GripDimensionFields"/>, not the length and angle from the grip
        /// (<see cref="IsDynamicInputPolar"/>).
        /// </summary>
        public bool IsGripDimensionInput => GripDimensionSet() != null;

        /// <summary>
        /// Gets the fields of <see cref="IsGripDimensionInput"/> that show, in the order Tab cycles them: DYNDIGRIP names the
        /// fields (1 resulting dimension, 2 length change, 4 absolute angle, 8 angle change, 16 arc radius, 31 all, the start
        /// value) and DYNDIVIS how many show (0 one, the one Tab has reached; 1 the first two, 2 all). A line from (0, 0) to
        /// (100, 0) with its end grip at (150, 0) shows "Length 150.00" and "Length change 50.00"; with DYNDIVIS 2 also
        /// "Angle 0.0°" and "Angle change 0.0°". A number typed goes into the field Tab has reached, and Enter or a click takes the
        /// point the numbers hold.
        /// </summary>
        public IReadOnlyList<DynamicInputDimensionViewModel> GripDimensionFields
        {
            get
            {
                CadGripDimensions dims = GripDimensionSet();

                if (dims == null)
                {
                    return Array.Empty<DynamicInputDimensionViewModel>();
                }

                List<int> shown = GripWindow(dims, out int active);
                GeoPoint2 at = HoldGrip(dims, _bandAt) ?? _bandAt;
                string typed = Bare(CommandText.Trim());
                var fields = new List<DynamicInputDimensionViewModel>(shown.Count);

                foreach (int i in shown)
                {
                    CadGripDimensionField kind = dims.Fields[i];
                    string text;
                    bool locked = true;

                    if (i == active && typed.Length > 0)
                    {
                        text = typed;
                    }
                    else if (_gripLocked[i] != null)
                    {
                        text = _gripLocked[i];
                    }
                    else
                    {
                        text = GripValueText(dims, i, at);
                        locked = false;
                    }

                    fields.Add(
                        new DynamicInputDimensionViewModel(
                            kind.Name,
                            text,
                            kind.IsAngle ? "°" : "",
                            i == active,
                            locked
                        )
                    );
                }

                return fields;
            }
        }

        /// <summary>The dimensions of the grip being stretched, or null: worked out once for each prompt and DYNDIGRIP.</summary>
        private CadGripDimensions GripDimensionSet()
        {
            if (!IsDimensionInputOn || !IsCommandPromptActive || !Session.IsGripEditing)
            {
                return null;
            }

            CadPrompt prompt = Session.Prompt;

            if (
                prompt.Kind != CadPromptKind.Point
                || !prompt.BasePoint.HasValue
                || prompt.Tracks
                || !prompt.Message.StartsWith(GripStretchMessage, StringComparison.Ordinal)
            )
            {
                return null;
            }

            int bits = Remembered("dyndigrip", 31);

            if (ReferenceEquals(prompt, _gripDimensionsPrompt) && bits == _gripDimensionsBits)
            {
                return _gripDimensions;
            }

            _gripDimensionsPrompt = prompt;
            _gripDimensionsBits = bits;
            _gripDimensions = null;
            IReadOnlyList<KeyValuePair<string, int>> hot = Session.HotGrips;

            // One hot grip taken from its own point: a base point chosen elsewhere is a distance from that point, as before.
            if (hot.Count == 1 && Session.Document.FindEntity(hot[0].Key) is DxfEntity entity)
            {
                CadGrip grip = CadGrips.FindShown(Session.Document, entity, hot[0].Value, Session.GripUnitsPerPixel);

                if (grip != null && (prompt.BasePoint.Value - grip.Point).Length <= Tolerance.Default.EqualPoint)
                {
                    _gripDimensions = CadGripDimensions.For(Session.Document, hot[0].Key, hot[0].Value, bits);
                }
            }

            _gripLocked = new string[_gripDimensions?.Fields.Count ?? 0];
            _gripActive = 0;
            return _gripDimensions;
        }

        private int Remembered(string key, int start) =>
            Session.Remembered.TryGetValue(key, out double value) ? (int)value : start;

        /// <summary>The fields that show, by DYNDIVIS, and the one Tab has reached: all, the first two, or the one.</summary>
        private List<int> GripWindow(CadGripDimensions dims, out int active)
        {
            int count = dims.Fields.Count;
            int divis = Remembered("dyndivis", 1);
            var shown = new List<int>();
            active = _gripActive >= 0 && _gripActive < count ? _gripActive : 0;

            if (divis <= 0)
            {
                shown.Add(active);
                return shown;
            }

            int visible = divis == 1 ? Math.Min(2, count) : count;

            for (int i = 0; i < visible; i++)
            {
                shown.Add(i);
            }

            if (!shown.Contains(active))
            {
                active = shown[0];
            }

            return shown;
        }

        /// <summary>The value of a field with the grip at a point, as the field shows it: lengths in the decimals of Global settings, angles counted as the drawing counts them.</summary>
        private string GripValueText(CadGripDimensions dims, int field, GeoPoint2 at)
        {
            double? value = dims.ValueAt(field, at);

            if (!value.HasValue)
            {
                return string.Empty;
            }

            CadGripDimensionField of = dims.Fields[field];
            double number = value.Value;

            if (!of.IsAngle)
            {
                return _settings.FormatNumber(Quiet(number), _settings.CoordinateDecimals);
            }

            // An angle change is the turn counted as the drawing counts: ANGDIR 1 counts it clockwise.
            double counted =
                of.Kind == CadGripDimensionKind.AbsoluteAngle
                    ? Session.CountAngle(Ucs.AngleToUcs(number))
                    : (Session.Document.Database.Angdir ? -number : number);
            return _settings.FormatNumber(Quiet(counted * 180.0 / Math.PI), _settings.AngleDecimals);
        }

        /// <summary>A number with the rounding left over from the measuring taken off, so that no field reads -0.00.</summary>
        private static double Quiet(double number) => Math.Abs(number) < 1E-9 ? 0.0 : number;

        /// <summary>A number typed into a field read as that field's: a length, a change in length or a radius in the drawing's units, an angle counted as the drawing counts them.</summary>
        private bool TryGripValue(CadGripDimensions dims, int field, string text, out double value)
        {
            CadGripDimensionField of = dims.Fields[field];
            value = 0.0;

            if (!of.IsAngle)
            {
                return TryFieldLength(text, out value);
            }

            if (of.Kind == CadGripDimensionKind.AbsoluteAngle)
            {
                if (!TryFieldAngle(text, false, out double direction))
                {
                    return false;
                }

                value = Ucs.AngleToWorld(direction);
                return true;
            }

            DxfDatabase database = Session.Document.Database;

            if (!CadUnits.TryAngle(text, database.Aunits, out double turn))
            {
                return false;
            }

            value = database.Angdir ? -turn : turn;
            return true;
        }

        /// <summary>The numbers locked, with the text typed into the active field, one for each field, null for a field with none; whether there is any.</summary>
        private double?[] GripTyped(CadGripDimensions dims, string[] locked, int active, string text, out bool any)
        {
            var typed = new double?[dims.Fields.Count];
            any = false;

            for (int i = 0; i < typed.Length; i++)
            {
                string held = i == active && text.Length > 0 ? text : locked[i];

                if (held != null && TryGripValue(dims, i, held, out double value))
                {
                    typed[i] = value;
                    any = true;
                }
            }

            return typed;
        }

        /// <summary>The point the numbers hold the grip to, null while none holds it.</summary>
        private GeoPoint2? HoldGrip(CadGripDimensions dims, GeoPoint2 cursor)
        {
            GripWindow(dims, out int active);
            double?[] typed = GripTyped(dims, _gripLocked, active, Bare(CommandText.Trim()), out bool any);
            return any ? dims.Hold(cursor, typed) : (GeoPoint2?)null;
        }

        /// <summary>Tab at a grip stretch: locks the number typed into the field it was typed into, and moves to the next field.</summary>
        private bool TabGripDimension(CadGripDimensions dims)
        {
            List<int> shown = GripWindow(dims, out int active);
            string typed = Bare(CommandText.Trim());

            if (typed.Length > 0)
            {
                if (!TryGripValue(dims, active, typed, out _))
                {
                    // A keyword or a coordinate typed whole is left as the command line takes it.
                    return true;
                }

                _gripLocked[active] = typed;
                CommandText = string.Empty;
            }

            // DYNDIVIS 0 shows one field and Tab goes on through all of them; else through those that show.
            _gripActive =
                Remembered("dyndivis", 1) <= 0
                    ? (active + 1) % dims.Fields.Count
                    : shown[(shown.IndexOf(active) + 1) % shown.Count];
            RaiseDynamicInput();
            return true;
        }

        /// <summary>
        /// Enter or a number typed at a grip stretch: the point the numbers hold, fed to the prompt as a click is; a keyword,
        /// or no number typed or locked, is left for the command line.
        /// </summary>
        private bool TakeGripDimension(CadGripDimensions dims, string typed)
        {
            GripWindow(dims, out int active);
            string[] locked = _gripLocked;
            _gripLocked = new string[locked.Length];
            _gripActive = 0;
            CloseDynamicInputMenu();
            string text = Bare(typed.Trim());

            if (text.Length > 0 && !TryGripValue(dims, active, text, out _))
            {
                string whole = WholeCoordinate(typed.Trim(), true);

                if (whole == null)
                {
                    return false;
                }

                Execute(whole);
                return true;
            }

            double?[] numbers = GripTyped(dims, locked, active, text, out bool any);

            if (!any)
            {
                return false;
            }

            Session.Feed(dims.Hold(_bandAt, numbers));
            SyncHistory();
            RunAfterCommand();
            return true;
        }
    }
}
