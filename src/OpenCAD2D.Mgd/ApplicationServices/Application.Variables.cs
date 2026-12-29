using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    namespace Core
    {
        public abstract partial class Application
        {
            /// <summary>
            /// Gets a system variable's value, of the .NET type AutoCAD 2021 gives: a <see cref="short"/> for a whole number or
            /// a switch (an <see cref="int"/> for MATCHMODE and a few others), a <see cref="double"/>, a <see cref="string"/>,
            /// a <see cref="Point2d"/> or a <see cref="Point3d"/>. A variable is the drawing's own.
            /// </summary>
            /// <param name="name">The name, letters of either case alike.</param>
            /// <returns>The value.</returns>
            /// <exception cref="Runtime.Exception">Thrown eInvalidInput for a name that is no variable.</exception>
            public static object GetSystemVariable(string name) =>
                SystemVariables.Get(name) ?? throw new Runtime.Exception(ErrorStatus.InvalidInput);

            /// <summary>Gets a system variable's value as <see cref="GetSystemVariable"/>; null for a name that is none.</summary>
            /// <param name="name">The name.</param>
            /// <returns>The value, or null.</returns>
            public static object TryGetSystemVariable(string name) => SystemVariables.Get(name);

            /// <summary>
            /// Sets a system variable, as one step of undo with the command that runs. A whole number takes a <see cref="short"/>,
            /// an <see cref="int"/> (70000 is kept as 4464) or a whole <see cref="double"/>; a real takes a
            /// <see cref="double"/>, a <see cref="short"/> or an <see cref="int"/>; a 3D point takes a <see cref="Point3d"/> or a
            /// <see cref="Point2d"/>.
            /// </summary>
            /// <param name="name">The name, letters of either case alike.</param>
            /// <param name="value">The value.</param>
            /// <exception cref="ArgumentNullException">Thrown for a null name or value.</exception>
            /// <exception cref="ArgumentException">Thrown for a value of a type no variable takes, as a <see cref="float"/> or an array.</exception>
            /// <exception cref="Runtime.Exception">Thrown eInvalidInput for an unknown or read-only variable and for a value it refuses.</exception>
            public static void SetSystemVariable(string name, object value) => SystemVariables.Set(name, value);

            private static readonly EventList VariableChanging = new EventList();
            private static readonly EventList VariableChanged = new EventList();

            /// <summary>Raised before a system variable changes, by a tool, a command or AutoLISP.</summary>
            public static event SystemVariableChangingEventHandler SystemVariableChanging
            {
                add => Watch(VariableChanging, value);
                remove => Unwatch(VariableChanging, value);
            }

            /// <summary>Raised once a system variable is set.</summary>
            public static event SystemVariableChangedEventHandler SystemVariableChanged
            {
                add => Watch(VariableChanged, value);
                remove => Unwatch(VariableChanged, value);
            }

            // Sessions watch their variables only while a tool listens.
            private static void Watch(EventList list, Delegate handler)
            {
                list.Add(handler);
                CadCodeHost.VariableTold = Told;
            }

            private static void Unwatch(EventList list, Delegate handler)
            {
                list.Remove(handler);

                if (VariableChanging.IsEmpty && VariableChanged.IsEmpty)
                {
                    CadCodeHost.VariableTold = null;
                }
            }

            private static void Told(CadCommandSession session, string name, bool changing, object was)
            {
                // Those of a plugin that ended were taken away without telling: nothing is watched for nobody.
                if (VariableChanging.IsEmpty && VariableChanged.IsEmpty)
                {
                    CadCodeHost.VariableTold = null;
                    return;
                }

                if (changing)
                {
                    var args = new SystemVariableChangingEventArgs(name);

                    // As AutoCAD 2021, a handler reads the value the variable had, though OpenCAD2D may have written it already.
                    using (SystemVariables.Had(session, name, was))
                    {
                        VariableChanging.Invoke(h => ((SystemVariableChangingEventHandler)h)(null, args));
                    }
                }
                else
                {
                    var args = new SystemVariableChangedEventArgs(name);
                    VariableChanged.Invoke(h => ((SystemVariableChangedEventHandler)h)(null, args));
                }
            }
        }
    }
}
