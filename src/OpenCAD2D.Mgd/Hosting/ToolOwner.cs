using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Hosting
{
    // Whose code put something on the ribbon, so that unloading a tool takes away what it made: the nearest caller that is a
    // tool, told by its reference to this library. What the app's own code adds has no owner.
    //
    // The stack alone does not say it: where the change is the last thing a method of a tool does, the runtime leaves no frame
    // of that method (a tail call). So every call of this library into a tool goes through Run, which notes whose it is.
    internal static class ToolOwner
    {
        private static readonly ConditionalWeakTable<Assembly, object> Known =
            new ConditionalWeakTable<Assembly, object>();

        [ThreadStatic]
        private static Assembly _running;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Run(Assembly tool, Action call)
        {
            Assembly was = _running;
            _running = IsTool(tool) ? tool : null;

            try
            {
                call();
            }
            finally
            {
                _running = was;
            }
        }

        internal static Assembly Caller()
        {
            var trace = new StackTrace(false);

            for (int i = 0; i < trace.FrameCount; i++)
            {
                MethodBase method = trace.GetFrame(i).GetMethod();
                Type type = method?.DeclaringType;

                // Past the call into a tool stands only the app: no frame of the tool was left.
                if (type == typeof(ToolOwner) && method.Name == nameof(Run))
                {
                    break;
                }

                if (type != null && IsTool(type.Assembly))
                {
                    return type.Assembly;
                }
            }

            return _running;
        }

        private static bool IsTool(Assembly assembly) =>
            assembly != typeof(ToolOwner).Assembly
            && (bool)
                Known.GetValue(assembly, a =>
                    a.GetReferencedAssemblies().Any(r => r.Name == typeof(ToolOwner).Assembly.GetName().Name)
                );
    }
}
