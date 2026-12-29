using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace OpenCAD2D.Hosting
{
    // Says where in a tool's own source an exception was thrown: the method, and the file and line where the tool's
    // build left its symbols (a converted tool's does).
    internal static class ToolFault
    {
        // "Stairs.App.Initialize, App.cs line 12"; null where nothing of the tool is on the stack, as where a method could
        // not be compiled for a type that is not there.
        internal static string Place(Exception exception, Assembly tool)
        {
            for (Exception at = exception; at != null; at = at.InnerException)
            {
                // The innermost says most: a static constructor that threw is inside what names its class.
                if (at.InnerException != null && Place(at.InnerException, tool) is string inner)
                {
                    return inner;
                }

                StackFrame frame = new StackTrace(at, true)
                    .GetFrames()
                    .FirstOrDefault(f => f.GetMethod()?.DeclaringType?.Assembly == tool);

                if (frame != null)
                {
                    MethodBase method = frame.GetMethod();
                    string file = frame.GetFileName();
                    return method.DeclaringType.FullName
                        + "."
                        + method.Name
                        + (
                            file == null ? string.Empty : $", {Path.GetFileName(file)} line {frame.GetFileLineNumber()}"
                        );
                }
            }

            return null;
        }
    }
}
