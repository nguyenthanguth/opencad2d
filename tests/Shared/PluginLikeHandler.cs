using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Handlers that do not belong to the app: a delegate built from a dynamic method has no declaring type, as a handler a script
    /// engine makes has none of OpenCAD2D's or GeometryHelper's assemblies, and one built in an assembly of its own is a plugin's
    /// (whatever the plugin is called), where a lambda written in a test project is the app's own, the project having registered
    /// its assembly (<see cref="TestHandlerOwner"/>).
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
            var method = new DynamicMethod(
                "PluginLikeHandler",
                typeof(void),
                ParametersOf(typeof(TDelegate)),
                typeof(PluginLikeHandler).Module,
                true
            );
            EmitThrow(method.GetILGenerator(), typeof(TException), message);
            return (TDelegate)method.CreateDelegate(typeof(TDelegate));
        }

        /// <summary>Makes a handler like <see cref="Throwing{TDelegate, TException}"/> whose method is declared in a new assembly of the name given, as a plugin's is.</summary>
        /// <typeparam name="TDelegate">The delegate type of the event.</typeparam>
        /// <typeparam name="TException">The exception, with a constructor that takes the message.</typeparam>
        /// <param name="assemblyName">The name of the assembly, such as <c>OpenCAD2D.Stairs</c>.</param>
        /// <param name="message">The message of the exception.</param>
        internal static TDelegate ThrowingFromAssembly<TDelegate, TException>(string assemblyName, string message)
            where TDelegate : Delegate
            where TException : Exception
        {
            AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName(assemblyName),
                AssemblyBuilderAccess.Run
            );
            TypeBuilder type = assembly
                .DefineDynamicModule(assemblyName)
                .DefineType("Handlers", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Abstract);
            MethodBuilder method = type.DefineMethod(
                "Handle",
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(void),
                ParametersOf(typeof(TDelegate))
            );
            EmitThrow(method.GetILGenerator(), typeof(TException), message);
            Type made = type.CreateType();
            return (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), made.GetMethod("Handle"));
        }

        private static Type[] ParametersOf(Type delegateType) =>
            delegateType.GetMethod("Invoke").GetParameters().Select(p => p.ParameterType).ToArray();

        private static void EmitThrow(ILGenerator il, Type exception, string message)
        {
            il.Emit(OpCodes.Ldstr, message);
            il.Emit(OpCodes.Newobj, exception.GetConstructor(new[] { typeof(string) }));
            il.Emit(OpCodes.Throw);
        }
    }
}
