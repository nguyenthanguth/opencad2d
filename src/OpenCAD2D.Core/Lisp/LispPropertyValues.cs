using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>getpropertyvalue</c>, <c>setpropertyvalue</c>, <c>ispropertyreadonly</c> and <c>dumpallproperties</c>, the functions
    /// AutoCAD 2021 loads with <c>AcApp.crx</c>: each entity, layer and style has a table of properties under AutoCAD's names,
    /// read from the object itself in full (a radius 5.000000001 stays that), written as the object model writes, one undo
    /// step a call. Every failure is <c>ADS request error</c>, as AutoCAD words them all: a name the object does not have, one
    /// that is read only, a value of the wrong type or out of range, an entity on a locked layer.
    /// </summary>
    internal sealed partial class LispPropertyValues
    {
        private const string Failed = "ADS request error";

        private readonly LispInterpreter _lisp;
        private readonly CadCommandSession _session;
        private readonly LispActiveX _ax;

        private LispPropertyValues(LispInterpreter lisp, CadCommandSession session, LispActiveX ax)
        {
            _lisp = lisp;
            _session = session;
            _ax = ax;
        }

        private CadDocument Document => _session.Document;

        /// <summary>Defines the four functions in the interpreter of a session.</summary>
        /// <param name="lisp">The interpreter.</param>
        /// <param name="session">The session whose drawing they read and write.</param>
        /// <param name="ax">The object model, which makes the changes of entities.</param>
        internal static void Register(LispInterpreter lisp, CadCommandSession session, LispActiveX ax)
        {
            var values = new LispPropertyValues(lisp, session, ax);
            lisp.Define("GETPROPERTYVALUE", 0, -1, a => values.Guarded(() => values.Get(a)));
            lisp.Define("SETPROPERTYVALUE", 0, -1, a => values.Guarded(() => values.Set(a)));
            lisp.Define("ISPROPERTYREADONLY", 0, -1, a => values.Guarded(() => values.IsReadOnly(a)));
            lisp.Define("DUMPALLPROPERTIES", 0, -1, a => values.Guarded(() => values.Dump(a)));
        }

        private object Guarded(Func<object> action) =>
            _lisp.OnOwner(() =>
            {
                try
                {
                    return action();
                }
                catch (Exception exception)
                    when (exception is LispException
                        || exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is KeyNotFoundException
                        || exception is NotSupportedException
                        || exception is FormatException
                        || exception is OverflowException
                        || exception is InvalidCastException
                    )
                {
                    throw new LispException(Failed);
                }
            });

        private static Exception Fail() => new LispException(Failed);

        #region The functions

        // (getpropertyvalue e name) or (getpropertyvalue e collection index member).
        private object Get(object[] a)
        {
            if (a.Length < 2)
            {
                throw Fail();
            }

            Table table = TableOf(a[0]);
            Property property = table.Find(a[1]);

            if (property.Items != null)
            {
                return property.Items.Get(a);
            }

            return property.Get != null ? property.Get() : throw Fail();
        }

        // AutoCAD 2021 takes the first pair alone: what follows it is not looked at, whatever it says.
        private object Set(object[] a)
        {
            if (a.Length < 3)
            {
                throw Fail();
            }

            Table table = TableOf(a[0]);

            if (table.Erased != null)
            {
                SetErased((LispEntityName)a[0], table, a);
            }
            else
            {
                Set(table, a);
            }

            return null;
        }

        private static void Set(Table table, object[] a)
        {
            Property property = table.Find(a[1]);

            if (property.Items != null)
            {
                property.Items.Set(a);
            }
            else
            {
                (property.Set ?? throw Fail())(a[2]);
            }
        }

        // AutoCAD 2021 writes to an erased object, and U takes it back. The object is brought back under a savepoint of the
        // step, written, copied as entdel keeps it, and the savepoint read back, so that the drawing, the object's handle and
        // its place in the walk are as before; what entdel brings back and what getpropertyvalue reads go with the step. One a
        // command erased, which entdel does not bring back here, takes the write to no end.
        private void SetErased(LispEntityName name, Table gone, object[] a)
        {
            Property property = gone.Find(a[1]);

            if (property.Set == null && property.Items == null)
            {
                throw Fail();
            }

            LispDrawing.DrawingState state = _ax.State;
            string handle = gone.Erased;

            if (!state.Erased.TryGetValue(handle, out KeyValuePair<CadClipboardData, string> before))
            {
                return;
            }

            CadDocument document = Document;
            DxfEntity old = state.ErasedAs.TryGetValue(handle, out DxfEntity read)
                ? read
                : LispDrawing.ErasedEntity(document, handle);
            _session.OpenLispStep();
            CadGroupMark mark = document.MarkGroup();
            Action putBack = state.Keep(handle);
            CadClipboardData written;
            string made = null;

            try
            {
                if (LispDrawing.EntDel(_session, state, name) == null)
                {
                    throw Fail();
                }

                made = state.Resolve(name.Handle, document);
                Set(TableOf(name), a);
                written = CadCommands.CopyToClipboard(document, new[] { made }, null) ?? throw Fail();
            }
            finally
            {
                document.BackTo(mark);
                putBack();

                if (made != null)
                {
                    state.Forget(handle, made);
                }
            }

            var after = new KeyValuePair<CadClipboardData, string>(written, before.Value);
            DxfEntity now = DxfDatabase.Parse(written.Drawing).ModelSpace.Cast<DxfEntity>().FirstOrDefault();
            document.RecordSetting(
                "ERASE",
                "Erased object " + handle,
                () => string.Empty,
                () =>
                {
                    state.Erased[handle] = after;
                    state.ErasedAs[handle] = now;
                },
                (_, forward) =>
                {
                    state.Erased[handle] = forward ? after : before;
                    state.ErasedAs[handle] = forward ? now : old;
                },
                joinsPrevious: false,
                always: true,
                inMemory: true
            );
        }

        private object IsReadOnly(object[] a)
        {
            if (a.Length < 2)
            {
                throw Fail();
            }

            Property property = TableOf(a[0]).Find(a[1]);
            return property.Set == null && property.Items == null ? 1 : 0;
        }

        private object Dump(object[] a)
        {
            if (a.Length < 1 || a.Length > 2)
            {
                throw Fail();
            }

            Table table = TableOf(a[0]);
            var listed = new List<Property>(table.Properties.FindAll(p => p.Type != null));
            listed.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
            var text = new StringBuilder();
            text.Append("Begin dumping object (class: ").Append(table.ClassName).Append(")\n");

            foreach (Property property in listed)
            {
                Line(text, property);
                property.Items?.Dump?.Invoke(text);
            }

            text.Append("End object dump\n");
            _lisp.WriteFreshLine();
            _lisp.Write(text.ToString());
            return null;
        }

        // Name (type: double)  (RO)  (LocalName: Length) = 10.000000
        private static void Line(StringBuilder text, Property property)
        {
            text.Append(property.Name).Append(" (type: ").Append(property.Type).Append(')');

            if (property.Set == null)
            {
                text.Append("  (RO)");
            }

            if (property.Local != null)
            {
                text.Append("  (LocalName: ").Append(property.Local).Append(')');
            }

            if (property.Items != null)
            {
                text.Append('\n');
                return;
            }

            string value;

            try
            {
                value =
                    property.Shown != null ? property.Shown()
                    : property.Get != null ? Written(property.Get())
                    : null;
            }
            catch (Exception exception) when (exception is LispException || exception is InvalidOperationException)
            {
                value = null;
            }

            text.Append(" = ").Append(value ?? "Failed to get value").Append('\n');
        }

        private static string Written(object value)
        {
            switch (value)
            {
                case null:
                    return string.Empty;
                case double number:
                    return number.ToString("F6", CultureInfo.InvariantCulture);
                // AutoCAD writes where an object lies in its memory; here its handle stands for that.
                case LispEntityName name:
                    return name.Handle.ToLowerInvariant();
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        #endregion

        #region The table of an object

        private sealed class Property
        {
            internal string Name { get; set; }

            /// <summary>AutoCAD's name of the type, or null for a name the dump does not list (a whole point).</summary>
            internal string Type { get; set; }

            internal string Local { get; set; }

            /// <summary>Gives the value, or fails; null where there is never one.</summary>
            internal Func<object> Get { get; set; }

            /// <summary>Takes a value of LISP, checks it and writes it; null where the property is read only.</summary>
            internal Action<object> Set { get; set; }

            /// <summary>The words of the dump where they are not the value as it is (a color).</summary>
            internal Func<string> Shown { get; set; }

            internal Collection Items { get; set; }
        }

        /// <summary>A property that holds items, as a polyline's vertices: <c>(getpropertyvalue pl "Vertices" 0 "Position")</c>.</summary>
        private sealed class Collection
        {
            internal Func<object[], object> Get { get; set; }

            internal Action<object[]> Set { get; set; }

            internal Action<StringBuilder> Dump { get; set; }
        }

        private sealed class Table
        {
            internal string ClassName { get; set; }

            /// <summary>The handle where the object is erased; null where it lives.</summary>
            internal string Erased { get; set; }

            internal List<Property> Properties { get; } = new List<Property>();

            internal Property Find(object name)
            {
                string wanted = name as string ?? throw Fail();
                return Properties.Find(p => string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase))
                    ?? throw Fail();
            }

            internal Property Add(string name, string type, string local, Func<object> get, Action<object> set = null)
            {
                var property = new Property
                {
                    Name = name,
                    Type = type,
                    Local = local,
                    Get = get,
                    Set = set,
                };
                Properties.Add(property);
                return property;
            }

            internal void Real(string name, string local, Func<double> get, Action<double> set = null) =>
                Add(name, "double", local, () => get() + 0.0, set == null ? (Action<object>)null : v => set(Number(v)));

            internal void Flag(string name, string local, Func<bool> get, Action<bool> set = null) =>
                Add(
                    name,
                    "bool",
                    local,
                    () => get() ? 1 : 0,
                    set == null ? (Action<object>)null : v => set(Whole(v) == 1)
                );

            internal void Text(string name, string type, string local, Func<string> get, Action<string> set = null) =>
                Add(
                    name,
                    type,
                    local,
                    () => get() ?? string.Empty,
                    set == null ? (Action<object>)null : v => set(v as string ?? throw Fail())
                );

            internal void Id(string name, string local, Func<string> handle, Action<string> set = null) =>
                Add(
                    name,
                    "AcDbObjectId",
                    local,
                    () => handle() is string h && h.Length > 0 ? new LispEntityName(h) : throw Fail(),
                    set == null ? (Action<object>)null : v => set((v as LispEntityName ?? throw Fail()).Handle)
                );

            // "StartPoint" is the whole point, "StartPoint/X" one number of it; the dump lists the three.
            internal void Point(
                string name,
                string local,
                Func<GeoPoint3> get,
                Action<GeoPoint3> set = null,
                bool flat = false
            )
            {
                Add(
                    name,
                    null,
                    null,
                    () => List(get(), flat),
                    set == null ? (Action<object>)null : v => set(PointOf(v))
                );

                for (int axis = 0; axis < (flat ? 2 : 3); axis++)
                {
                    int i = axis;
                    Real(
                        name + "/" + "XYZ"[i],
                        local == null ? null : local + " " + "XYZ"[i],
                        () => Of(get(), i),
                        set == null
                            ? (Action<double>)null
                            : v =>
                            {
                                GeoPoint3 at = get();
                                set(new GeoPoint3(i == 0 ? v : at.X, i == 1 ? v : at.Y, i == 2 ? v : at.Z));
                            }
                    );
                }
            }

            internal void Vector(string name, string local, Func<GeoVector3> get) => Point(name, local, () =>
                {
                    GeoVector3 v = get();
                    return new GeoPoint3(v.X, v.Y, v.Z);
                });
        }

        private static double Of(GeoPoint3 point, int axis) =>
            axis == 0 ? point.X
            : axis == 1 ? point.Y
            : point.Z;

        private static object List(GeoPoint3 point, bool flat = false) =>
            LispInterpreter.ListOf(
                flat
                    ? new object[] { point.X + 0.0, point.Y + 0.0 }
                    : new object[] { point.X + 0.0, point.Y + 0.0, point.Z + 0.0 }
            );

        private static double Number(object value)
        {
            double number =
                value is double real ? real
                : value is int whole ? whole
                : throw Fail();
            return double.IsNaN(number) || double.IsInfinity(number) ? throw Fail() : number;
        }

        private static double Positive(double number) => number > 0.0 ? number : throw Fail();

        private static int Whole(object value) => value is int whole ? whole : throw Fail();

        private static int Within(int value, int low, int high) => value >= low && value <= high ? value : throw Fail();

        // Three numbers: AutoCAD 2021 refuses a point of two.
        private static GeoPoint3 PointOf(object value)
        {
            var numbers = new List<double>();

            for (object at = value; at != null; at = ((LispCons)at).Cdr)
            {
                if (numbers.Count == 3 || !(at is LispCons cell))
                {
                    throw Fail();
                }

                numbers.Add(Number(cell.Car));
            }

            return numbers.Count == 3 ? new GeoPoint3(numbers[0], numbers[1], numbers[2]) : throw Fail();
        }

        #endregion

        #region Colors and weights

        private static readonly string[] ColorWords =
        {
            "BYBLOCK",
            "red",
            "yellow",
            "green",
            "cyan",
            "blue",
            "magenta",
            "white",
        };

        // "256" by layer, "0" by block, an index, or "10,20,30" for a true color.
        private static string ColorValue(DxfColor color) =>
            color.IsByColor
                ? string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", color.Red, color.Green, color.Blue)
                : color.ColorIndex.ToString(CultureInfo.InvariantCulture);

        private static string ColorShown(DxfColor color) =>
            color.IsByColor ? ColorValue(color)
            : color.IsByLayer ? "BYLAYER"
            : color.ColorIndex >= 0 && color.ColorIndex < ColorWords.Length ? ColorWords[color.ColorIndex]
            : ColorValue(color);

        // A whole number, or words AutoCAD 2021 reads as a number: "red" and "BYLAYER" are 0, BYBLOCK, like any word. A true
        // color of three numbers takes each modulo 256, "300,1,1" as 44,1,1, and what follows them is not looked at.
        private static DxfColor ColorFrom(object value) => ColorFrom(value, false);

        // A layer takes -1 to -255 too: it is off, of that color (AutoCAD 2021 writes 62 -1).
        private static DxfColor ColorFrom(object value, bool offTaken)
        {
            if (value is string words && words.IndexOf(',') >= 0)
            {
                string[] parts = words.Split(',');
                byte Part(int i) => (byte)(int.Parse(parts[i], CultureInfo.InvariantCulture) & 0xFF);
                return parts.Length >= 3 ? DxfColor.FromRgb(Part(0), Part(1), Part(2)) : throw Fail();
            }

            int index;

            if (value is string typed)
            {
                string digits = typed.Trim();
                int end = digits.StartsWith("-", StringComparison.Ordinal) ? 1 : 0;

                while (end < digits.Length && digits[end] >= '0' && digits[end] <= '9')
                {
                    end++;
                }

                index = int.TryParse(
                    digits.Substring(0, end),
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out int read
                )
                    ? read
                    : 0;
            }
            else
            {
                index = Whole(value);
            }

            if (offTaken && index < 0)
            {
                index = -Within(index, -255, -1);
            }

            return index == 256 ? DxfColor.ByLayer
                : index == 0 ? DxfColor.ByBlock
                : DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)Within(index, 1, 255));
        }

        // A real is taken for 0.00 mm, as AutoCAD 2021 takes it, and so is a list, as a point; nil and T are ByLayer.
        private static DxfLineWeight WeightFrom(object value)
        {
            if (value == null || (value is LispSymbol symbol && symbol.Name == "T"))
            {
                return DxfLineWeight.ByLayer;
            }

            int weight = value is double || value is LispCons ? 0 : Whole(value);
            return Enum.IsDefined(typeof(DxfLineWeight), weight) ? (DxfLineWeight)weight : throw Fail();
        }

        // -1 by layer, -2 by block, or the per cent from solid, 0, to 90.
        private static int PercentOf(DxfTransparency transparency) =>
            transparency.IsByLayer ? -1
            : transparency.IsByBlock ? -2
            : (int)Math.Round((255 - transparency.Alpha) * 100.0 / 255.0, MidpointRounding.AwayFromZero);

        private static string TransparencyShown(DxfTransparency transparency) =>
            (
                transparency.IsByLayer ? 0
                : transparency.IsByBlock ? 0x01000000
                : 0x02000000 | transparency.Alpha
            ).ToString(CultureInfo.InvariantCulture);

        #endregion
    }
}
