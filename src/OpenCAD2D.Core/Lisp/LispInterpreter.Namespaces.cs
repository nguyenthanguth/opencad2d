using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace OpenCAD2D.Lisp
{
    public sealed partial class LispInterpreter
    {
        private readonly List<string> _exported = new List<string>();

        /// <summary>The number <see cref="LispApplication"/> gave this interpreter, to tell its own propagations from the others'.</summary>
        internal long ApplicationId;

        /// <summary>The last propagation this interpreter has looked at.</summary>
        internal long AppliedSequence;

        private sealed class DetachedSymbol
        {
            internal readonly string Name;

            internal DetachedSymbol(string name) => Name = name;
        }

        private sealed class DetachedBuiltin
        {
            internal readonly string Name;

            internal DetachedBuiltin(string name) => Name = name;
        }

        private sealed class DetachedLambda
        {
            internal readonly string Name;
            internal readonly string[] Parameters;
            internal readonly string[] Locals;
            internal readonly object Body;

            internal DetachedLambda(string name, string[] parameters, string[] locals, object body)
            {
                Name = name;
                Parameters = parameters;
                Locals = locals;
                Body = body;
            }
        }

        private void RegisterNamespaces()
        {
            Define("VL-BB-SET", 2, 2, a =>
            {
                LispApplication.SetBlackboard(NameOfSymbol(a[0]), Detach(a[1]));
                return a[1];
            });
            Define("VL-BB-REF", 1, 1, a => CopyInto(LispApplication.GetBlackboard(NameOfSymbol(a[0]))));
            Define("VL-PROPAGATE", 1, 1, Propagate);
            Define("VL-LOAD-ALL", 1, 1, LoadAll);
            Define("VL-DOC-REF", 1, 1, a =>
                _symbols.TryGetValue(NameOfSymbol(a[0]), out LispSymbol s) ? s.Value : null
            );
            Define("VL-DOC-SET", 2, 2, a => Intern(NameOfSymbol(a[0])).Value = a[1]);

            Define("VL-DOC-EXPORT", 1, 1, a =>
            {
                string name = NameOfSymbol(a[0]);

                if (!_exported.Contains(name))
                {
                    _exported.Add(name);
                }

                return _true;
            });
            Define("VL-LIST-EXPORTED-FUNCTIONS", 0, 1, a =>
            {
                if (a.Length > 0 && a[0] != null)
                {
                    throw ApplicationNotFound(a[0]);
                }

                return ListOf(_exported.ConvertAll(n => (object)n));
            });
            Define("VL-DOC-IMPORT", 1, -1, a => throw ApplicationNotFound(a[0]));
            Define("VL-UNLOAD-VLX", 1, 1, a => throw ApplicationNotFound(a[0]));
            Define("VL-VLX-LOADED-P", 1, 1, a => null);
            Define("VL-LIST-LOADED-VLX", 0, 0, a => null);
            Define("VL-GET-RESOURCE", 1, 2, a => null);

            Refuse("VL-VBALOAD", "VBA");
            Refuse("VL-VBARUN", "VBA");
            Refuse("VL-ARX-IMPORT", "ObjectARX");
            Refuse("VL-ACAD-DEFUN", "ObjectARX");
            Refuse("VL-ACAD-UNDEFUN", "ObjectARX");
        }

        /// <summary>
        /// Defines a function of AutoCAD alone, which the presenter does not have: calling it is an error naming it and what it
        /// would need, <c>vl-vbarun: VBA is not supported by OpenCAD2D</c>, never a silent nil.
        /// </summary>
        private void Refuse(string name, string needs) =>
            Define(name, 0, -1, a =>
                throw new LispException(name.ToLowerInvariant() + ": " + needs + " is not supported by OpenCAD2D")
            );

        /// <summary>Takes the name of a symbol an argument gives: a symbol, or a string for the symbol of that name.</summary>
        private static string NameOfSymbol(object value)
        {
            if (value is LispSymbol symbol)
            {
                return symbol.Name.ToUpperInvariant();
            }

            return value is string text ? text.ToUpperInvariant() : throw TypeError("symbolp", value);
        }

        /// <summary>The error a VLX function gives for an application that is not loaded: no VLX is, in the presenter.</summary>
        private static LispException ApplicationNotFound(object name) =>
            new LispException("LISP Application is not found " + LispPrinter.Print(name, false));

        /// <summary>
        /// <c>(vl-propagate symbol)</c>: the symbol's value goes to every other interpreter of the process, at its next
        /// evaluation, and is what the function gives; a symbol with no value gives nil and goes nowhere.
        /// </summary>
        private object Propagate(object[] a)
        {
            LispSymbol symbol = a[0] as LispSymbol ?? throw TypeError("symbolp", a[0]);

            if (symbol.Value == null)
            {
                return null;
            }

            LispApplication.Propagate(this, symbol.Name.ToUpperInvariant(), Detach(symbol.Value), IsDefined(symbol));
            return symbol.Value;
        }

        /// <summary><c>(vl-load-all file)</c>: loads the file as <c>load</c> does, and in every other interpreter at its next evaluation.</summary>
        private object LoadAll(object[] a)
        {
            string name = Str(a[0]);
            object last = LoadFile(name, false, null, out string path);

            if (path != null)
            {
                LispApplication.PropagateLoad(this, path);
            }

            return last;
        }

        /// <summary>Takes a symbol and its value from another interpreter, the value copied.</summary>
        /// <param name="name">The name, in upper case.</param>
        /// <param name="value">The value in the other interpreter.</param>
        /// <param name="defined">True when it is a function made by <c>defun</c>.</param>
        internal void ApplyPropagated(string name, object value, bool defined)
        {
            object copy;

            try
            {
                copy = CopyInto(value);
            }
            catch (LispException)
            {
                // A value nested past the stack limit is not taken.
                return;
            }

            LispSymbol symbol = Intern(name);
            symbol.Value = copy;

            if (defined && copy != null)
            {
                _defined[symbol] = copy;
            }
        }

        /// <summary>Loads a file another interpreter loaded; an error in it is not reported, since nobody is waiting for it.</summary>
        /// <param name="path">The full path of the file.</param>
        internal void ApplyLoaded(string path)
        {
            try
            {
                LoadFile(path, false, null);
            }
            catch (LispException error)
            {
                Restore(error.Frames);
            }
            catch (Exception exception) when (!(exception is ThreadAbortException)) { }
        }

        /// <summary>
        /// Detaches a value from this interpreter before storing it on the process-wide blackboard or propagation queue so
        /// that closed interpreters and documents are never pinned and mutable safearrays are not shared across documents.
        /// </summary>
        private static object Detach(object value)
        {
            switch (value)
            {
                case null:
                case int _:
                case double _:
                case string _:
                case LispEntityName _:
                case DetachedSymbol _:
                case DetachedBuiltin _:
                case DetachedLambda _:
                    return value;

                case LispSymbol symbol:
                    return new DetachedSymbol(symbol.Name);

                case LispCons cons:
                    CheckStack();
                    var items = new List<object>();
                    object cell = cons;

                    while (cell is LispCons c)
                    {
                        items.Add(Detach(c.Car));
                        cell = c.Cdr;
                    }

                    object list = Detach(cell);

                    for (int i = items.Count - 1; i >= 0; i--)
                    {
                        list = new LispCons(items[i], list);
                    }

                    return list;

                case LispLambda lambda:
                    CheckStack();
                    var parameters = new string[lambda.Parameters.Length];
                    var locals = new string[lambda.Bound.Length - parameters.Length];

                    for (int i = 0; i < lambda.Bound.Length; i++)
                    {
                        string upper = lambda.Bound[i].Name.ToUpperInvariant();

                        if (i < parameters.Length)
                        {
                            parameters[i] = upper;
                        }
                        else
                        {
                            locals[i - parameters.Length] = upper;
                        }
                    }

                    return new DetachedLambda(lambda.Name, parameters, locals, Detach(lambda.Body));

                case LispBuiltin builtin:
                    return new DetachedBuiltin(builtin.Name);

                case LispSafeArray array:
                    return CloneSafeArray(array, Detach);

                case LispVariant variant:
                    if (variant.Type >= 8192 && variant.Value is LispSafeArray wrapped)
                    {
                        return LispVariant.OfArray(CloneSafeArray(wrapped, Detach));
                    }

                    if (variant.Type == 9)
                    {
                        throw new LispException(
                            "Visual LISP: Illegal inter-doc import/export object " + Print(value, true)
                        );
                    }

                    return variant;

                case LispReactor _:
                case LispSelectionSet _:
                case LispFile _:
                case LispVlaObject _:
                    throw new LispException(
                        "Visual LISP: Illegal inter-doc import/export object " + Print(value, true)
                    );

                default:
                    return value;
            }
        }

        private static LispSafeArray CloneSafeArray(LispSafeArray source, Func<object, object> transform)
        {
            CheckStack();
            var lower = (int[])source.Lower.Clone();
            var upper = (int[])source.Upper.Clone();
            var copy = new LispSafeArray(source.ElementType, lower, upper);

            for (int i = 0; i < source.Items.Length; i++)
            {
                object item = source.Items[i];
                copy.Items[i] = source.ElementType == 12 || source.ElementType == 9 ? transform(item) : item;
            }

            return copy;
        }

        private LispSymbol CopySymbolName(string name)
        {
            if (name.Length == 0)
            {
                return _empty;
            }

            // The one symbol that is not upper case is the lower-case quote of a function value's wrapper.
            return name == "quote" ? _quoteLower : Intern(name.ToUpperInvariant());
        }

        private LispBuiltin CopyBuiltinName(string name) =>
            _symbols.TryGetValue(name.ToUpperInvariant(), out LispSymbol symbol) ? symbol.Value as LispBuiltin : null;

        /// <summary>
        /// Makes a copy of a value as this interpreter would hold it, for a value that crosses from another: symbols are
        /// interned again by name, lists copied through, a built-in function is this interpreter's own of that name (nil when it
        /// has none), a function written in AutoLISP is rebuilt from its arguments and body, and safearrays are cloned.
        /// </summary>
        /// <param name="value">The value, as another interpreter held it.</param>
        /// <returns>The copy.</returns>
        internal object CopyInto(object value)
        {
            switch (value)
            {
                case DetachedSymbol detachedSymbol:
                    return CopySymbolName(detachedSymbol.Name);

                case LispSymbol symbol:
                    return CopySymbolName(symbol.Name);

                case LispCons cons:
                    CheckStack();
                    var items = new List<object>();
                    object cell = cons;

                    while (cell is LispCons c)
                    {
                        items.Add(CopyInto(c.Car));
                        cell = c.Cdr;
                    }

                    object list = CopyInto(cell);

                    for (int i = items.Count - 1; i >= 0; i--)
                    {
                        list = new LispCons(items[i], list);
                    }

                    return list;

                case DetachedLambda detachedLambda:
                    CheckStack();
                    var detachedParams = new LispSymbol[detachedLambda.Parameters.Length];
                    var detachedLocals = new LispSymbol[detachedLambda.Locals.Length];

                    for (int i = 0; i < detachedParams.Length; i++)
                    {
                        detachedParams[i] = Intern(detachedLambda.Parameters[i].ToUpperInvariant());
                    }

                    for (int i = 0; i < detachedLocals.Length; i++)
                    {
                        detachedLocals[i] = Intern(detachedLambda.Locals[i].ToUpperInvariant());
                    }

                    return new LispLambda(
                        detachedLambda.Name,
                        detachedParams,
                        detachedLocals,
                        CopyInto(detachedLambda.Body)
                    );

                case LispLambda lambda:
                    CheckStack();
                    var parameters = new LispSymbol[lambda.Parameters.Length];
                    var locals = new LispSymbol[lambda.Bound.Length - parameters.Length];

                    for (int i = 0; i < lambda.Bound.Length; i++)
                    {
                        LispSymbol made = Intern(lambda.Bound[i].Name.ToUpperInvariant());

                        if (i < parameters.Length)
                        {
                            parameters[i] = made;
                        }
                        else
                        {
                            locals[i - parameters.Length] = made;
                        }
                    }

                    return new LispLambda(lambda.Name, parameters, locals, CopyInto(lambda.Body));

                case DetachedBuiltin detachedBuiltin:
                    return CopyBuiltinName(detachedBuiltin.Name);

                case LispBuiltin builtin:
                    return CopyBuiltinName(builtin.Name);

                case LispSafeArray array:
                    return CloneSafeArray(array, CopyInto);

                case LispVariant variant when variant.Type >= 8192 && variant.Value is LispSafeArray wrapped:
                    return LispVariant.OfArray(CloneSafeArray(wrapped, CopyInto));

                default:
                    return value;
            }
        }
    }
}
