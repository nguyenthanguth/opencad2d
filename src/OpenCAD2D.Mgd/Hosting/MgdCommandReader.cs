using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.ApplicationServices;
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

            // As in AutoCAD 2021, a tool that names its classes has the commands and the application of those alone.
            Type[] named = type.Assembly.GetCustomAttributes<CommandClassAttribute>().Select(a => a.Type).ToArray();
            Type entry = type.Assembly.GetCustomAttribute<ExtensionApplicationAttribute>()?.Type;

            // A class named has the commands its objects inherit too, as in AutoCAD 2021, which takes no static one so.
            // The order the class declares them in, which reflection does not promise to give.
            MethodInfo[] methods =
                named.Length == 0 ? type.GetMethods(all)
                : named.Contains(type) ? type.GetMethods(all & ~BindingFlags.DeclaredOnly)
                : Array.Empty<MethodInfo>();
            methods = methods
                .Where(m =>
                    m.IsDefined(typeof(CommandMethodAttribute), false)
                    || m.IsDefined(typeof(LispFunctionAttribute), false)
                )
                .Where(m => m.DeclaringType == type || (m.IsPublic && !m.IsStatic))
                .OrderBy(m => m.MetadataToken)
                .ToArray();
            bool application = IsApplication(type) && (entry == type || (entry == null && IsFirst(type)));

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

                foreach (LispFunctionAttribute attribute in method.GetCustomAttributes<LispFunctionAttribute>(false))
                {
                    if (!method.IsPublic || string.IsNullOrEmpty(attribute.GlobalName))
                    {
                        problems.Add(
                            "The function " + attribute.GlobalName + " (" + at + ") is left out: it is not public."
                        );
                        continue;
                    }

                    commands.Add(Function(type, method, objects, attribute.GlobalName));
                }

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

                    // A command of Defun is a function of AutoLISP and no command, as in AutoCAD 2021.
                    if ((attribute.Flags & CommandFlags.Defun) != 0)
                    {
                        commands.Add(Function(type, method, objects, attribute.GlobalName));
                        continue;
                    }

                    commands.Add(
                        new CadReadCommand
                        {
                            Name = attribute.GlobalName ?? string.Empty,
                            Group = string.IsNullOrWhiteSpace(attribute.GroupName) ? null : attribute.GroupName.Trim(),
                            StartsUndefined = (attribute.Flags & CommandFlags.Undefined) != 0,
                            NoHistory = (attribute.Flags & CommandFlags.NoHistory) != 0,
                            NoMultiple = (attribute.Flags & CommandFlags.NoMultiple) != 0,
                            NoUndoMarker = (attribute.Flags & CommandFlags.NoUndoMarker) != 0,
                            Method = method,
                            UsesSelection = (attribute.Flags & CommandFlags.UsePickSet) != 0,
                            IsTransparent = (attribute.Flags & CommandFlags.Transparent) != 0,
                            Body = context =>
                            {
                                if (Refused(context, attribute.Flags))
                                {
                                    return Array.Empty<CadPrompt>();
                                }

                                PickSet(context, attribute.Flags);
                                return CadCodeRun.Body(context, () =>
                                    Run(type, method, objects, context, attribute.Flags)
                                );
                            },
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
                System.Exception thrown = (exception as TargetInvocationException)?.InnerException ?? exception;
                string place = ToolFault.Place(thrown, type.Assembly);
                problems.Add(
                    "The class "
                        + type.FullName
                        + " could not be made"
                        + (place == null ? string.Empty : " (" + place + ")")
                        + ": "
                        + thrown.Message
                );
                return null;
            }
        }

        private static CadReadCommand Function(
            Type type,
            MethodInfo method,
            ConditionalWeakTable<CadDocument, object> objects,
            string name
        ) =>
            new CadReadCommand
            {
                Name = name,
                Method = method,
                Function = new CadLispExport
                {
                    Name = name,
                    Body = (session, arguments) =>
                        CadCodeRun.InLisp(session, () => LispFunctions.Call(type, method, objects, session, arguments)),
                },
            };

        // A tool still built against AutoCAD's libraries cannot load: it is told what to change.
        internal override string Refuses(Assembly assembly)
        {
            string[] references = assembly.GetReferencedAssemblies().Select(r => r.Name).ToArray();
            string[] theirs = references
                .Where(r => AutoCad.Contains(r, StringComparer.OrdinalIgnoreCase))
                .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return Words(assembly.GetName().Name, theirs, references.Contains("OpenCAD2D.Core"));
        }

        private static readonly string[] AutoCad =
        {
            "accoremgd",
            "acdbmgd",
            "acmgd",
            "AcCui",
            "AcWindows",
            "AdWindows",
        };

        internal static string Words(string name, string[] theirs, bool plugin) =>
            theirs.Length == 0 || plugin
                ? null
                : name
                    + " is built against AutoCAD's libraries ("
                    + string.Join(", ", theirs)
                    + "): refer to OpenCAD2D.Mgd.dll instead, change the namespaces from Autodesk.AutoCAD to OpenCAD2D, "
                    + "and build it for .NET 8 (net8.0-windows). OpenCAD2D.Converter makes such a copy of its source.";

        private static bool IsApplication(Type type) =>
            !type.IsAbstract && typeof(IExtensionApplication).IsAssignableFrom(type);

        // With no attribute AutoCAD 2021 initializes the first public application the assembly declares, and no other. Where
        // none is public, each is told why it is left out.
        private static bool IsFirst(Type type)
        {
            Type[] declared;

            try
            {
                declared = type.Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                declared = exception.Types.Where(t => t != null).ToArray();
            }

            Type first = declared
                .Where(t => IsApplication(t) && t.IsVisible && !t.ContainsGenericParameters)
                .OrderBy(t => t.MetadataToken)
                .FirstOrDefault();
            return first == null || first == type;
        }

        // The objects selected before a command, as AutoCAD 2021 leaves them: a command of UsePickSet takes them and uses
        // them up, unless PICKFIRST is 0; any other lets them go as it starts. One typed inside another command (a transparent
        // one) leaves them to that command, and one a program started without them (Remote) to the user.
        private static void PickSet(CadCommandContext context, CommandFlags flags)
        {
            bool takes = (flags & CommandFlags.UsePickSet) != 0;
            // Redraw leaves the objects selected as they are.
            bool keeps = (flags & CommandFlags.Redraw) != 0;

            if (context.Session.IsTransparent || context.Session.KeepsSelection)
            {
                return;
            }

            if ((!takes && !keeps) || context.Document.PickFirst == 0)
            {
                context.Document.Selection.Clear();
            }

            context.ClearsSelection = takes && !keeps;
        }

        // Where the flags keep a command from running here, the words of AutoCAD 2021 (which mark it as not run).
        private static bool Refused(CadCommandContext context, CommandFlags flags)
        {
            string words = null;

            if (
                (flags & CommandFlags.NoTileMode) != 0
                && context.Document.CurrentSpace.IsModel
                && context.Document.ActiveViewport == null
            )
            {
                words = "** Command not allowed in Model Tab **";
            }
            else if ((flags & CommandFlags.NoPaperSpace) != 0 && !context.Space.IsModel)
            {
                words = "** Command only valid in Model space **";
            }
            else if ((flags & CommandFlags.NoBlockEditor) != 0 && context.Document.BlockEditor != null)
            {
                words = CadBlockEditor.NotAllowed;
            }

            if (words != null)
            {
                context.Write(words);
            }

            return words != null;
        }

        // Where the tool throws, what its transactions hold open is aborted before the command's step ends; where the command
        // is ended under the code, the run is told so.
        private static void Run(
            Type type,
            MethodInfo method,
            ConditionalWeakTable<CadDocument, object> objects,
            CadCommandContext context,
            CommandFlags flags
        ) => DatabaseServices.ToolRun.Run(() => Invoke(type, method, objects, context), flags);

        private static void Invoke(
            Type type,
            MethodInfo method,
            ConditionalWeakTable<CadDocument, object> objects,
            CadCommandContext context
        )
        {
            // Without wrapping, so that a constructor that throws is said in its own words.
            object target = method.IsStatic
                ? null
                : objects.GetValue(context.Document, _ =>
                    Activator.CreateInstance(
                        type,
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DoNotWrapExceptions,
                        null,
                        null,
                        null
                    )
                );

            // A delegate, so that what the tool throws reaches the command line as it was thrown.
            ToolOwner.Run(type.Assembly, (Action)method.CreateDelegate(typeof(Action), target));
        }

        private sealed class Application : ICadPluginApplication
        {
            private readonly IExtensionApplication _application;

            internal Application(IExtensionApplication application) => _application = application;

            // What a tool's start throws is said with the class and, where the tool has its symbols, the line.
            public void Initialize(CadPluginHost host)
            {
                try
                {
                    ToolOwner.Run(_application.GetType().Assembly, _application.Initialize);
                }
                catch (System.Exception exception)
                {
                    Type type = _application.GetType();
                    throw new InvalidOperationException(
                        (ToolFault.Place(exception, type.Assembly) ?? type.FullName + ".Initialize")
                            + ": "
                            + exception.Message,
                        exception
                    );
                }
            }

            public void Terminate() => _application.Terminate();
        }
    }
}
