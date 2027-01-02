using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Windows;
using Expression = System.Linq.Expressions.Expression;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The windows a command opens over a view model: every Show hook of the main view model keeps what it is given and
    /// answers that the dialog was cancelled, the commands are typed, and a window is made of each view model kept.
    /// </summary>
    internal static class LanguageFitHooks
    {
        // The lines that bring each dialog up; an empty line is Enter. "*" selects the first object of the drawing first.
        private static readonly string[] Commands =
        {
            "ABOUT",
            "QSELECT",
            "DWGPROPS",
            "*HYPERLINK",
            "*DIMINSPECT",
            "QUICKCALC",
            "TABLESTYLE",
            "TABLE",
            "STYLESMANAGER",
            "PLOTSTYLE",
            "LAYWALK",
            "LAYTRANS",
            "SELECTSIMILAR;SE",
            "REFEDIT",
            "WSSAVE",
            "TEXTSCR",
            "SPELL",
            "NEW",
            "LAYCUR",
            "INSERTOBJ",
            "CHARMAP",
            "MTEXT;0,0;50,50",
            "SCALELISTEDIT",
            "CUI",
            "SAVEAS",
            "LAYERSTATE",
            "MLEDIT",
            "IMPORT",
            "PDFIMPORT",
            "TRANSLATE",
            "SPELLDICTIONARIES",
            "FIND",
            "ATTEXT",
            "DDEDIT",
            "COLOR",
            "LAYER",
            "TEXTSTYLE",
            "DSETTINGS",
            "OPTIONS",
            "UNITS",
            "MATCHPROP;S",
            "GROUP",
        };

        public static IEnumerable<(string Name, Func<Window> Make)> Windows(Func<MainViewModel> opened)
        {
            Dictionary<Type, ConstructorInfo> makers = typeof(CadWorkspace)
                .Assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(Window).IsAssignableFrom(t))
                .SelectMany(t =>
                    t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                )
                .Where(c => c.GetParameters().Length == 1)
                .OrderBy(c => c.DeclaringType.Name, StringComparer.Ordinal)
                .GroupBy(c => c.GetParameters()[0].ParameterType)
                .ToDictionary(g => g.Key, g => g.First());
            var made = new HashSet<Type>();

            foreach (string command in Commands)
            {
                var kept = new List<object>();
                MainViewModel model = opened();
                Hook(model, kept);

                try
                {
                    if (command.StartsWith("*", StringComparison.Ordinal))
                    {
                        model.Document.Selection.Set(
                            new[]
                            {
                                model.Document.Database.ModelSpace.Cast<GeometryHelper.Dxf.DxfEntity>().First().Handle,
                            }
                        );
                    }

                    foreach (string line in command.TrimStart('*').Split(';'))
                    {
                        model.Execute(line);
                    }
                }
                catch (Exception)
                {
                    // A command that cannot be run so is no window; the walk says what was never made.
                }

                foreach (object shown in kept)
                {
                    if (makers.TryGetValue(shown.GetType(), out ConstructorInfo maker) && made.Add(maker.DeclaringType))
                    {
                        yield return ("hook-" + maker.DeclaringType.Name, () => (Window)maker.Invoke(new[] { shown }));
                    }
                }
            }
        }

        // Each hook "Show..." of the model keeps its view model and answers nothing.
        private static void Hook(MainViewModel model, List<object> kept)
        {
            Action<object> keep = kept.Add;

            foreach (
                PropertyInfo hook in typeof(MainViewModel)
                    .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(p => p.Name.StartsWith("Show", StringComparison.Ordinal) && p.CanWrite)
                    .Where(p => typeof(Delegate).IsAssignableFrom(p.PropertyType))
            )
            {
                MethodInfo call = hook.PropertyType.GetMethod("Invoke");
                ParameterExpression[] given = call.GetParameters()
                    .Select(p => Expression.Parameter(p.ParameterType))
                    .ToArray();
                var body = new List<Expression>();

                if (given.Length > 0)
                {
                    body.Add(
                        Expression.Invoke(Expression.Constant(keep), Expression.Convert(given[0], typeof(object)))
                    );
                }

                body.Add(Expression.Default(call.ReturnType));
                hook.SetValue(
                    model,
                    Expression.Lambda(hook.PropertyType, Expression.Block(call.ReturnType, body), given).Compile()
                );
            }
        }
    }
}
