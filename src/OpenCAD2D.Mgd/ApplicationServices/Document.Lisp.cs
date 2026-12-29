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
    public sealed partial class Document
    {
        /// <summary>
        /// Gives the value of a symbol of the drawing's AutoLISP, the name in any case: a whole number as a short (one past
        /// 16 bits as an int), a real, a string, true for <c>T</c>, an <c>ObjectId</c>, a point for a list of 2 or 3 numbers,
        /// the result codes of any other list, a selection set, and a plain object for a function or a symbol.
        /// </summary>
        /// <param name="name">The symbol.</param>
        /// <returns>The value; null for nil, a symbol with no value and a text that is no symbol.</returns>
        /// <exception cref="Runtime.Exception">Thrown with eInvalidInput for no name.</exception>
        public object GetLispSymbol(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput);
            }

            return OnOwner(() =>
            {
                LispInterpreter lisp = Session.Lisp;
                object value = lisp.GetValue(name);

                switch (value)
                {
                    case null:
                        return null;
                    case int number:
                        return number >= short.MinValue && number <= short.MaxValue ? (object)(short)number : number;
                    case double or string:
                        return value;
                    case LispEntityName or LispSelectionSet or LispCons:
                        var values = new List<TypedValue>();
                        LispValues.Add(lisp, Database, value, values);
                        return values.Count == 1 ? values[0].Value : values.ToArray();
                    default:
                        return ReferenceEquals(value, lisp.True) ? true : new object();
                }
            });
        }

        /// <summary>
        /// Sets a symbol of the drawing's AutoLISP: from a short, an int or a long (16 bits are kept, as AutoCAD keeps them:
        /// 100000 reads back 34464), a double, a string, true, a <c>Point3d</c>, a <c>Point2d</c>, an <c>ObjectId</c>, a
        /// selection set, a <c>TypedValue</c> or null.
        /// </summary>
        /// <param name="name">The symbol.</param>
        /// <param name="value">The value.</param>
        /// <exception cref="Runtime.Exception">Thrown with eInvalidInput for no name or one that is no symbol, and eNullObjectId for a null id.</exception>
        /// <exception cref="ArgumentException">Thrown for a value of another kind.</exception>
        public void SetLispSymbol(string name, object value)
        {
            if (string.IsNullOrEmpty(name) || name.Any(c => char.IsWhiteSpace(c) || "()'\";".IndexOf(c) >= 0))
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput);
            }

            if (value is ObjectId { IsNull: true })
            {
                throw new Runtime.Exception(ErrorStatus.NullObjectId);
            }

            OnOwner(() =>
            {
                LispInterpreter lisp = Session.Lisp;
                object item = value is TypedValue typed ? typed.Value : value;
                lisp.SetValue(
                    name,
                    item switch
                    {
                        null => null,
                        short number => (int)number,
                        int number => (int)(ushort)number,
                        long number => (int)(ushort)number,
                        double or string => item,
                        true => lisp.True,
                        Point3d or Point2d or ObjectId => Editor.LispValue(item),
                        SelectionSet set => new LispSelectionSet(set.GetObjectIds().Select(i => i.Handle.ToString())),
                        _ => throw new ArgumentException("Value does not fall within the expected range."),
                    }
                );
            });
        }
    }
}
