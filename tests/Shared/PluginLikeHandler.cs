using System;
using System.Linq;
using System.Reflection.Emit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Handlers that do not belong to the app: a delegate built from a dynamic method has no declaring type, as a handler a plugin's
    /// loader or a script engine makes has none of OpenCAD2D's or GeometryHelper's assemblies, where a lambda written in a test is
    /// the app's own by its assembly.
    /// </summary>
    internal static class PluginLikeHandler
    {
        /// <summary>Makes a handler of the delegate type that throws an exception of the type, built with the message.</summary>
        /// <typeparam name="TDelegate">The delegate type of the event: <c>EventHandler</c> or <c>EventHandler&lt;T&gt;</c>.</typeparam>
        /// <typeparam name="TException">The exception, with a constructor that takes the message.</typeparam>
        /// <param name="message">The message of the exception.</param>
        internal static TDelegate Throwing<TDelegate, TException>(string message)
            where TDelegate : Delegate
            where TException : Exception
        {
            Type[] parameters = typeof(TDelegate)
                .GetMethod("Invoke")
                .GetParameters()
                .Select(p => p.ParameterType)
                .ToArray();
            var method = new DynamicMethod(
                "PluginLikeHandler",
                typeof(void),
                parameters,
                typeof(PluginLikeHandler).Module,
                true
            );
            ILGenerator il = method.GetILGenerator();
            il.Emit(OpCodes.Ldstr, message);
            il.Emit(OpCodes.Newobj, typeof(TException).GetConstructor(new[] { typeof(string) }));
            il.Emit(OpCodes.Throw);
            return (TDelegate)method.CreateDelegate(typeof(TDelegate));
        }
    }
}
