using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    // Values of AutoLISP as the result codes a tool is given, and back, as AutoCAD 2021 converts them.
    internal static class LispValues
    {
        private enum Kind
        {
            None,
            Text,
            Binary,
            Point,
            Real,
            Short,
            Long,
            Huge,
            Name,
        }

        // What a DXF group of the code holds.
        private static Kind KindOf(int code)
        {
            if (code is -4 or (>= 0 and <= 9) or >= 100 and <= 109 or >= 300 and <= 309 or >= 410 and <= 419)
            {
                return Kind.Text;
            }

            if (code is >= 430 and <= 439 or >= 470 and <= 479 or >= 1000 and <= 1009 and not 1004)
            {
                return Kind.Text;
            }

            return code switch
            {
                >= 310 and <= 319 or 1004 => Kind.Binary,
                >= 10 and <= 18 or >= 210 and <= 213 or >= 1010 and <= 1013 => Kind.Point,
                >= 38 and <= 59 or >= 110 and <= 149 or >= 460 and <= 469 or >= 1040 and <= 1042 => Kind.Real,
                >= 60 and <= 79 or >= 170 and <= 179 or >= 270 and <= 299 => Kind.Short,
                >= 370 and <= 389 or >= 400 and <= 409 or 1070 => Kind.Short,
                >= 90 and <= 99 or >= 420 and <= 429 or >= 440 and <= 459 or 1071 => Kind.Long,
                >= 160 and <= 169 => Kind.Huge,
                -1 or -2 or >= 320 and <= 369 or >= 390 and <= 399 or 480 or 481 => Kind.Name,
                _ => Kind.None,
            };
        }

        // The arguments of a tool's [LispFunction]: null where there is none.
        internal static ResultBuffer Arguments(LispInterpreter lisp, Database database, object[] arguments)
        {
            if (arguments.Length == 0)
            {
                return null;
            }

            var values = new List<TypedValue>();

            foreach (object argument in arguments)
            {
                Add(lisp, database, argument, values);
            }

            return new ResultBuffer(values.ToArray());
        }

        // One value of AutoLISP as the items that stand for it.
        internal static void Add(LispInterpreter lisp, Database database, object value, List<TypedValue> values)
        {
            switch (value)
            {
                case null:
                    values.Add(new TypedValue((int)LispDataType.Nil));
                    return;
                case int number:
                    values.Add(
                        number >= short.MinValue && number <= short.MaxValue
                            ? new TypedValue((int)LispDataType.Int16, (short)number)
                            : new TypedValue((int)LispDataType.Int32, number)
                    );
                    return;
                case double number:
                    values.Add(new TypedValue((int)LispDataType.Double, number));
                    return;
                case string text:
                    values.Add(new TypedValue((int)LispDataType.Text, text));
                    return;
                case LispEntityName entity:
                    values.Add(new TypedValue((int)LispDataType.ObjectId, database.IdOfHandle(entity.Handle)));
                    return;
                case LispSelectionSet set:
                    values.Add(
                        new TypedValue(
                            (int)LispDataType.SelectionSet,
                            new SelectionSet.Objects(
                                set.Handles.Select(h => new SelectedObject(
                                        database.IdOfHandle(h),
                                        SelectionMethod.Unavailable,
                                        IntPtr.Zero
                                    ))
                                    .ToArray()
                            )
                        )
                    );
                    return;
                case LispCons list:
                    AddList(lisp, database, list, values);
                    return;
            }

            if (ReferenceEquals(value, lisp.True))
            {
                values.Add(new TypedValue((int)LispDataType.T_atom, true));
                return;
            }

            throw new LispException("invalid data type or data overflow: " + LispInterpreter.Print(value, true));
        }

        // A list: a point, a DXF group where the code says what the value is, or the items between the list's marks.
        private static void AddList(LispInterpreter lisp, Database database, LispCons list, List<TypedValue> values)
        {
            var items = new List<object>();
            object at = list;

            while (at is LispCons cell)
            {
                items.Add(cell.Car);
                at = cell.Cdr;
            }

            if (at == null)
            {
                int? code = items[0] as int?;

                if (code is int point && KindOf(point) == Kind.Point && TryPoint(items, 1, out Point3d given))
                {
                    values.Add(new TypedValue(point, given));
                    return;
                }

                if (TryPoint(items, 0, out Point3d plain))
                {
                    values.Add(
                        items.Count == 2
                            ? new TypedValue((int)LispDataType.Point2d, new Point2d(plain.X, plain.Y))
                            : new TypedValue((int)LispDataType.Point3d, plain)
                    );
                    return;
                }

                // Extended data: each application's name, then its groups, with no marks.
                if (code == -3 && items.Skip(1).All(a => a is LispCons { Car: string }))
                {
                    values.Add(new TypedValue(-3));

                    foreach (LispCons application in items.Skip(1).Cast<LispCons>())
                    {
                        values.Add(new TypedValue(1001, application.Car));

                        for (object group = application.Cdr; group is LispCons cell; group = cell.Cdr)
                        {
                            Add(lisp, database, cell.Car, values);
                        }
                    }

                    return;
                }
            }
            else if (items.Count == 1 && items[0] is int group && TryGroup(database, group, at, out TypedValue one))
            {
                values.Add(one);
                return;
            }

            values.Add(new TypedValue((int)LispDataType.ListBegin, -1));

            foreach (object item in items)
            {
                Add(lisp, database, item, values);
            }

            if (at == null)
            {
                values.Add(new TypedValue((int)LispDataType.ListEnd, -1));
            }
            else
            {
                Add(lisp, database, at, values);
                values.Add(new TypedValue((int)LispDataType.DottedPair, -1));
            }
        }

        // Two or three numbers from a place on.
        private static bool TryPoint(List<object> items, int from, out Point3d point)
        {
            point = default;
            int count = items.Count - from;

            if (count is not (2 or 3) || !items.Skip(from).All(i => i is int or double))
            {
                return false;
            }

            point = new Point3d(
                Convert.ToDouble(items[from]),
                Convert.ToDouble(items[from + 1]),
                count == 3 ? Convert.ToDouble(items[from + 2]) : 0.0
            );
            return true;
        }

        private static bool TryGroup(Database database, int code, object value, out TypedValue group)
        {
            object made = (KindOf(code), value) switch
            {
                (Kind.Text, string text) => text,
                (Kind.Binary, string hex) => Bytes(hex),
                (Kind.Real, int number) => (double)number,
                (Kind.Real, double number) => number,
                (Kind.Short, int number) => unchecked((short)number),
                (Kind.Long, int number) => number,
                (Kind.Huge, int number) => (long)number,
                (Kind.Name, LispEntityName entity) => database.IdOfHandle(entity.Handle),
                _ => null,
            };
            group = made == null ? default : new TypedValue(code, made);
            return made != null;
        }

        // Pairs of hexadecimal digits; null where the text is not that.
        private static byte[] Bytes(string hex)
        {
            if (hex.Length % 2 != 0 || !hex.All(Uri.IsHexDigit))
            {
                return null;
            }

            return Convert.FromHexString(hex);
        }

        // What a tool's function returned, as AutoLISP gets it; what AutoCAD 2021 refuses is refused in its words.
        internal static object Answer(LispInterpreter lisp, object answer)
        {
            switch (answer)
            {
                case null:
                    return null;
                // Sixteen bits are kept of a whole number, as AutoCAD 2021 keeps them: 100000 is -31072.
                case int number:
                    return (int)unchecked((short)number);
                case double or string:
                    return answer;
                case bool flag:
                    return flag ? lisp.True : null;
                case TypedValue value:
                    return Editor.LispValue(value.Value);
                case Point3d point:
                    return Editor.LispValue(point);
                case ObjectId id when !id.IsNull:
                    return Editor.LispValue(id);
                case SelectionSet set:
                    return Picked(set);
                case ResultBuffer buffer:
                    TypedValue[] items = buffer.AsArray();

                    if (items.Length == 0)
                    {
                        throw Refused();
                    }

                    List<object> read = Items(lisp, items, out bool oneList);
                    return oneList ? read[0] : LispInterpreter.ListOf(read);
                default:
                    throw Refused();
            }
        }

        internal static LispException Refused() => new LispException("ADS request error");

        private static LispSelectionSet Picked(SelectionSet set) =>
            new LispSelectionSet(set.GetObjectIds().Select(i => i.Handle.ToString()));

        // The values result codes stand for, in order; oneList says the whole is one list between its marks.
        internal static List<object> Items(LispInterpreter lisp, IEnumerable<TypedValue> items, out bool oneList)
        {
            var open = new Stack<List<object>>();
            var made = new List<object>();
            int lists = 0;

            foreach (TypedValue item in items)
            {
                object value;

                switch ((LispDataType)item.TypeCode)
                {
                    case LispDataType.ListBegin:
                        open.Push(made);
                        made = new List<object>();
                        continue;
                    case LispDataType.ListEnd:
                    case LispDataType.DottedPair:
                        if (open.Count == 0)
                        {
                            throw new LispException("extra :LE element in reslist");
                        }

                        if (item.TypeCode == (int)LispDataType.DottedPair && made.Count > 1)
                        {
                            value = made[made.Count - 1];

                            for (int i = made.Count - 2; i >= 0; i--)
                            {
                                value = new LispCons(made[i], value);
                            }
                        }
                        else
                        {
                            value = LispInterpreter.ListOf(made);
                        }

                        made = open.Pop();
                        lists += open.Count == 0 ? 1 : 0;
                        break;
                    case LispDataType.Nil:
                        value = null;
                        break;
                    case LispDataType.T_atom:
                        value = lisp.True;
                        break;
                    case LispDataType.Void:
                        value = lisp.Intern(":VOID");
                        break;
                    case LispDataType.None:
                        throw Refused();
                    case LispDataType.SelectionSet:
                        value = Picked((SelectionSet)item.Value);
                        break;
                    default:
                        value = Editor.LispValue(item.Value);

                        // A DXF group: (code . value), and (code x y z) for a point.
                        if (item.TypeCode < (int)LispDataType.None)
                        {
                            value = new LispCons((int)item.TypeCode, value);
                        }

                        break;
                }

                made.Add(value);
            }

            if (open.Count > 0)
            {
                throw new LispException("unclosed :LB in reslist");
            }

            oneList = lists == 1 && made.Count == 1;
            return made;
        }
    }
}
