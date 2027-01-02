using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Windows;
using GeometryHelper.Dxf;
using Expression = System.Linq.Expressions.Expression;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The windows a command opens over a view model: every Show hook of the main view model keeps what it is given and
    /// answers that the dialog was cancelled, the commands are typed, and a window is made of each view model kept.
    /// </summary>
    internal static class LanguageFitHooks
    {
        /// <summary>
        /// The windows the walk leaves out, each with its reason. Any other window or palette nobody walks fails the test.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> Apart = new Dictionary<string, string>
        {
            ["CadAppWindow"] = "the frame of CadWorkspace, which is walked; its own caption buttons are icons",
            ["DclDialogWindow"] = "what a dialog of DCL says is its author's",
        };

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

        /// <summary>
        /// A window of each type the walk has not met, its view model made from what its constructors ask for: the view
        /// model of the drawing, the drawing, and empty values for the rest. A type that cannot be made so is left out.
        /// </summary>
        public static IEnumerable<(string Name, Func<Window> Make)> Rest(
            Func<MainViewModel> opened,
            Func<MainViewModel> blocks,
            ISet<string> met
        )
        {
            foreach (
                Type type in typeof(CadWorkspace)
                    .Assembly.GetTypes()
                    .Where(t => !t.IsAbstract && typeof(Window).IsAssignableFrom(t))
                    .Where(t => !met.Contains(t.Name) && !Apart.ContainsKey(t.Name))
                    .OrderBy(t => t.Name, StringComparer.Ordinal)
            )
            {
                if (Special.TryGetValue(type.Name, out Func<MainViewModel, Window> special))
                {
                    bool over = type == typeof(ReferenceEditWindow);
                    yield return ("made-" + type.Name, () => special((over ? blocks : opened)()));
                }
                else
                {
                    yield return ("made-" + type.Name, () => (Window)Made(type, opened(), 0));
                }
            }
        }

        // The windows whose view model wants more than empty values, each made as the app makes it.
        private static readonly Dictionary<string, Func<MainViewModel, Window>> Special = new Dictionary<
            string,
            Func<MainViewModel, Window>
        >
        {
            ["CustomImageSizeWindow"] = model => new CustomImageSizeWindow(
                new CustomImageSizeViewModel(CadPaper.Pixels(2480, 1754))
            ),
            ["MTextMaskWindow"] = model => new MTextMaskWindow(
                new MTextMaskViewModel(new CadMTextMask(true, 1.5, true, DxfColor.FromRgb(255, 0, 0)))
            ),
            ["DrawingWindowColorsWindow"] = model =>
            {
                GlobalSettingsViewModel options = model.CreateGlobalSettings(GlobalSettingsViewModel.TabNames[0]);
                options.BeginDrawingWindowColors(null);
                return new DrawingWindowColorsWindow(options);
            },
            ["RightClickCustomizationWindow"] = model =>
            {
                GlobalSettingsViewModel options = model.CreateGlobalSettings(GlobalSettingsViewModel.TabNames[0]);
                options.BeginSubDialog(OptionsSubDialog.RightClickCustomization);
                return new RightClickCustomizationWindow(options);
            },
            ["EditAttributeDefinitionWindow"] = model =>
            {
                var definition = new DxfAttributeDefinition { Tag = "GRID", Prompt = "Grid letter" };
                model.Document.Database.ModelSpace.AppendEntity(definition);
                return new EditAttributeDefinitionWindow(
                    new EditAttributeDefinitionViewModel(
                        new CadAttributeDefinitionEditRequest(model.Document, definition)
                    )
                );
            },
            ["EditLayerStateWindow"] = model =>
            {
                EditLayerStateViewModel shown = null;
                model.ShowLayerStates = dialog =>
                {
                    dialog.Request.New("Plan", string.Empty);
                    dialog.Request.Selected = "Plan";
                    shown = new EditLayerStateViewModel(dialog.Request.BeginEdit(), model.Document);
                    return true;
                };
                model.Execute("LAYERSTATE");
                return new EditLayerStateWindow(shown);
            },
            ["ImportPdfWindow"] = model => new ImportPdfWindow(
                new PdfImportViewModel(
                    new CadPdfImportRequest(model.Document, null, PdfImportSettings.Of(model.Session))
                )
            ),
            ["ReferenceEditWindow"] = model =>
            {
                ReferenceEditViewModel shown = null;
                model.ShowReferenceEdit = dialog =>
                {
                    shown = dialog;
                    return false;
                };
                model.Document.Selection.Set(
                    new[] { model.Document.Database.ModelSpace.OfType<DxfBlockReference>().First().Handle }
                );
                model.Execute("REFEDIT");
                return new ReferenceEditWindow(shown);
            },
        };

        private static object Made(Type type, MainViewModel model, int depth)
        {
            if (type == typeof(MainViewModel))
            {
                return model;
            }

            if (type.IsInstanceOfType(model.Document))
            {
                return model.Document;
            }

            if (type.IsInstanceOfType(model.Document.Database))
            {
                return model.Document.Database;
            }

            if (type == typeof(string))
            {
                return "A";
            }

            if (type.IsValueType)
            {
                return Activator.CreateInstance(type);
            }

            if (type.IsArray)
            {
                return Array.CreateInstance(type.GetElementType(), 0);
            }

            if (type.IsGenericType && type.IsInterface)
            {
                Type[] of = type.GetGenericArguments();
                Type list = typeof(List<>).MakeGenericType(of[0]);
                return type.IsAssignableFrom(list) ? Activator.CreateInstance(list) : null;
            }

            if (typeof(Delegate).IsAssignableFrom(type) || type.IsInterface || type.IsAbstract || depth > 2)
            {
                return null;
            }

            Exception last = null;

            foreach (
                ConstructorInfo constructor in type.GetConstructors(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                    )
                    .OrderBy(c => c.GetParameters().Length)
                    .ThenBy(c => c.ToString(), StringComparer.Ordinal)
            )
            {
                try
                {
                    return constructor.Invoke(
                        constructor.GetParameters().Select(p => Made(p.ParameterType, model, depth + 1)).ToArray()
                    );
                }
                catch (Exception exception)
                {
                    last = exception;
                }
            }

            throw new InvalidOperationException(type.Name + " cannot be made", last);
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
