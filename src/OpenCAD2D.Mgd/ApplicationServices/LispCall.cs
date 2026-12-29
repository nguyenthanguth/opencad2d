using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    // Application.Invoke: a c: function of AutoLISP applied to the values given, its value as result codes.
    internal static class LispCall
    {
        private const string Arguments = "*MGD-INVOKE*";

        internal static ResultBuffer Run(CadCommandSession session, TypedValue[] args)
        {
            string name = args != null && args.Length > 0 ? args[0].Value as string : null;

            // A name that is no symbol as it stands is no function, so that no text of it is read as AutoLISP.
            if (name == null || name.Any(c => char.IsWhiteSpace(c) || "()'\";.".IndexOf(c) >= 0))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            LispInterpreter lisp = session.Lisp;

            // A c: command of defun, a tool's [LispFunction] by its name, and what vl-acad-defun offers, as AutoCAD 2021.
            bool command =
                name.StartsWith("c:", System.StringComparison.OrdinalIgnoreCase) && lisp.IsCommand(name.Substring(2));

            if (!command && !lisp.IsExposed(name))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            lisp.SetValue(Arguments, LispInterpreter.ListOf(LispValues.Items(lisp, args.Skip(1), out _)));
            // The value is the caller's: nothing of it is written.
            LispResult result = session.RunHosted(() =>
                lisp.RunText("(apply (function " + name + ") " + Arguments + ")", echo: false)
            );

            if (result.IsWaiting)
            {
                session.EndCommands(CadEndReason.Cancel);
                throw new Exception(ErrorStatus.InvalidInput, name + " asks a question, which Invoke does not answer.");
            }

            if (result.Failed)
            {
                throw new Exception(ErrorStatus.InvalidInput, result.Error);
            }

            var values = new List<TypedValue>();
            Add(session, result.Value, values);
            return values.Count == 0 ? null : new ResultBuffer(values.ToArray());
        }

        private static void Add(CadCommandSession session, object value, List<TypedValue> values)
        {
            switch (value)
            {
                case null:
                case LispSymbol when ReferenceEquals(value, session.Lisp.Nothing):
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
                    var database = DatabaseServices.Database.Of(session.Document);
                    values.Add(new TypedValue((int)LispDataType.ObjectId, database.IdOfHandle(entity.Handle)));
                    return;
                case LispCons list:
                    AddList(session, list, values);
                    return;
                default:
                    // T, and a symbol by its name.
                    if (ReferenceEquals(value, session.Lisp.Bool(true)))
                    {
                        values.Add(new TypedValue((int)LispDataType.T_atom));
                    }
                    else
                    {
                        values.Add(new TypedValue((int)LispDataType.Text, LispInterpreter.Print(value, true)));
                    }

                    return;
            }
        }

        private static void AddList(CadCommandSession session, LispCons list, List<TypedValue> values)
        {
            var items = new List<object>();

            for (object at = list; at is LispCons cell; at = cell.Cdr)
            {
                items.Add(cell.Car);
            }

            if (items.Count is 2 or 3 && items.All(i => i is double))
            {
                values.Add(
                    items.Count == 2
                        ? new TypedValue((int)LispDataType.Point2d, new Point2d((double)items[0], (double)items[1]))
                        : new TypedValue(
                            (int)LispDataType.Point3d,
                            new Point3d((double)items[0], (double)items[1], (double)items[2])
                        )
                );
                return;
            }

            values.Add(new TypedValue((int)LispDataType.ListBegin));

            foreach (object item in items)
            {
                Add(session, item, values);
            }

            values.Add(new TypedValue((int)LispDataType.ListEnd));
        }
    }
}
