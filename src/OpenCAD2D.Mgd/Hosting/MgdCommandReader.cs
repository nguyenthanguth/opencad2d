using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.Plugins;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.Hosting
{
    // Reads [CommandMethod] and IExtensionApplication from a plugin's classes.
    internal sealed class MgdCommandReader : CadCommandReader
    {
        internal override ICadPluginApplication Read(Type type, List<CadReadCommand> commands, List<string> problems)
        {
            const BindingFlags all =
                BindingFlags.Public
                | BindingFlags.NonPublic
                | BindingFlags.Static
                | BindingFlags.Instance
                | BindingFlags.DeclaredOnly;

            // The order the class declares them in, which reflection does not promise to give.
            MethodInfo[] methods = type.GetMethods(all)
                .Where(m => m.IsDefined(typeof(CommandMethodAttribute), false))
                .OrderBy(m => m.MetadataToken)
                .ToArray();
            bool application = !type.IsAbstract && typeof(IExtensionApplication).IsAssignableFrom(type);

            if (methods.Length == 0 && !application)
            {
                return null;
            }

            if (!type.IsVisible || type.ContainsGenericParameters)
            {
                problems.Add("The class " + type.FullName + " is left out: a tool's commands are in a public class.");
                return null;
            }

            // A method that is not static has one object of its class for each drawing, as in AutoCAD; let go with the plugin.
            var objects = new ConditionalWeakTable<CadDocument, object>();

            foreach (MethodInfo method in methods)
            {
                string at = type.FullName + "." + method.Name;

                foreach (CommandMethodAttribute attribute in method.GetCustomAttributes<CommandMethodAttribute>(false))
                {
                    if (
                        !method.IsPublic
                        || method.ContainsGenericParameters
                        || method.ReturnType != typeof(void)
                        || method.GetParameters().Length > 0
                    )
                    {
                        problems.Add(
                            "The command "
                                + attribute.GlobalName
                                + " ("
                                + at
                                + ") is left out: a command is a public method that takes nothing and returns nothing."
                        );
                        continue;
                    }

                    commands.Add(
                        new CadReadCommand
                        {
                            Name = attribute.GlobalName ?? string.Empty,
                            Method = method,
                            UsesSelection = (attribute.Flags & CommandFlags.UsePickSet) != 0,
                            IsTransparent = (attribute.Flags & CommandFlags.Transparent) != 0,
                            Body = context => CadCodeRun.Body(context, () => Invoke(method, objects, context)),
                        }
                    );
                }
            }

            if (!application)
            {
                return null;
            }

            try
            {
                return new Application((IExtensionApplication)Activator.CreateInstance(type));
            }
            catch (System.Exception exception)
            {
                problems.Add("The class " + type.FullName + " could not be made: " + exception.Message);
                return null;
            }
        }

        private static void Invoke(
            MethodInfo method,
            ConditionalWeakTable<CadDocument, object> objects,
            CadCommandContext context
        )
        {
            object target = method.IsStatic
                ? null
                : objects.GetValue(context.Document, _ => Activator.CreateInstance(method.DeclaringType));

            // A delegate, so that what the tool throws reaches the command line as it was thrown.
            ((Action)method.CreateDelegate(typeof(Action), target))();
        }

        private sealed class Application : ICadPluginApplication
        {
            private readonly IExtensionApplication _application;

            internal Application(IExtensionApplication application) => _application = application;

            public void Initialize(CadPluginHost host) => _application.Initialize();

            public void Terminate() => _application.Terminate();
        }
    }
}
