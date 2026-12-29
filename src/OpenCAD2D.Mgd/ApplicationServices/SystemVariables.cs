using System;
using System.Collections.Generic;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    // The system variables of the drawing, in the types and with the refusals of AutoCAD 2021, measured of each of the 430.
    internal static class SystemVariables
    {
        // The whole numbers AutoCAD 2021 gives as Int32; every other one is Int16.
        private static readonly HashSet<string> Long = new HashSet<string>(StringComparer.Ordinal)
        {
            "CONSTRAINTBARMODE",
            "HPMAXLINES",
            "HPOBJWARNING",
            "MATCHMODE",
            "MILLISECS",
        };

        // Kept by OpenCAD2D under names AutoCAD 2021 refuses.
        private static readonly HashSet<string> NotAutoCads = new HashSet<string>(StringComparer.Ordinal)
        {
            "AUTOSNAPSIZE",
            "HYPERLINKOPTIONS",
        };

        // The value a variable had, which is read in its place while the handlers of its Changing event run.
        [ThreadStatic]
        private static Earlier _had;

        private sealed class Earlier : IDisposable
        {
            private readonly Earlier _outer;

            internal Earlier(CadCommandSession session, string name, object value)
            {
                _outer = _had;
                Session = session;
                Name = name;
                Value = value;
            }

            internal CadCommandSession Session { get; }

            internal string Name { get; }

            // Null once a handler has set the variable itself.
            internal object Value { get; set; }

            public void Dispose() => _had = _outer;
        }

        internal static IDisposable Had(CadCommandSession session, string name, object value) =>
            _had = new Earlier(session, name, value);

        private static bool IsEarlier(CadCommandSession session, string name) =>
            _had?.Value != null && ReferenceEquals(_had.Session, session) && _had.Name == name;

        internal static object Get(string name)
        {
            if (name == null)
            {
                return null;
            }

            CadCommandSession session = Session();
            return Application
                .DocumentManager.Of(session)
                .OnOwner(() =>
                {
                    CadSystemVariable variable = Find(session, name);
                    if (variable == null)
                    {
                        return null;
                    }

                    object value = IsEarlier(session, variable.Name) ? _had.Value : variable.ValueForLisp(session);
                    return Typed(variable.Name, value);
                });
        }

        internal static void Set(string name, object value)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            CadCommandSession session = Session();
            Application
                .DocumentManager.Of(session)
                .OnOwner(() =>
                {
                    CadSystemVariable variable = Find(session, name);

                    if (variable == null || variable.IsReadOnly)
                    {
                        throw Refused();
                    }

                    object taken = Taken(Typed(variable.Name, variable.ValueForLisp(session)), value);

                    if (IsEarlier(session, variable.Name))
                    {
                        _had.Value = null;
                    }

                    try
                    {
                        session.Editor.SetVariable(variable.Name, taken);
                    }
                    catch (ArgumentException refused)
                    {
                        throw new Runtime.Exception(ErrorStatus.InvalidInput, refused.Message);
                    }
                    catch (InvalidOperationException refused)
                    {
                        throw new Runtime.Exception(ErrorStatus.InvalidInput, refused.Message);
                    }
                });
        }

        private static CadCommandSession Session() =>
            HostApplicationServices.Here() ?? throw new Runtime.Exception(ErrorStatus.NoDocument);

        private static Runtime.Exception Refused() => new Runtime.Exception(ErrorStatus.InvalidInput);

        private static CadSystemVariable Find(CadCommandSession session, string name)
        {
            CadSystemVariable variable = LispDrawing.Named(session, name);
            return variable == null || NotAutoCads.Contains(variable.Name) ? null : variable;
        }

        // What AutoLISP's getvar gives, in the type of AutoCAD's .NET.
        private static object Typed(string name, object value)
        {
            switch (value)
            {
                case int whole when !Long.Contains(name):
                    return unchecked((short)whole);
                case double[] point when point.Length == 2:
                    return new Point2d(point[0], point[1]);
                case double[] point:
                    return new Point3d(point[0], point[1], point.Length > 2 ? point[2] : 0);
                default:
                    return value;
            }
        }

        // What AutoCAD 2021 takes for a variable that holds "now", as the int, double, string or double[] a variable takes.
        private static object Taken(object now, object value)
        {
            if (value is float || value is decimal || value is byte || value is sbyte || value is Array)
            {
                throw new ArgumentException("Value does not fall within the expected range.", nameof(value));
            }

            switch (now)
            {
                case short _:
                case int _:
                {
                    int whole =
                        value is short s ? s
                        : value is int i ? i
                        : value is double d && d == Math.Truncate(d) && Math.Abs(d) <= int.MaxValue ? (int)d
                        : throw Refused();
                    return now is short ? unchecked((short)whole) : whole;
                }

                case double _:
                    return value is double real ? real
                        : value is short few ? (double)few
                        : value is int many ? (object)(double)many
                        : throw Refused();
                case string _:
                    return value as string ?? throw Refused();
                case Point2d _:
                    return value is Point2d flat ? new[] { flat.X, flat.Y } : throw Refused();
                case Point3d _:
                    return value is Point3d point ? new[] { point.X, point.Y, point.Z }
                        : value is Point2d low ? new[] { low.X, low.Y, 0.0 }
                        : throw Refused();
                default:
                    throw Refused();
            }
        }
    }
}
