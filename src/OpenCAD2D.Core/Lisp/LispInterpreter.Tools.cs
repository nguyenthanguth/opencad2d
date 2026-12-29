using System;
using System.Collections.Generic;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The functions tools give (<c>[LispFunction]</c>), and those <c>vl-acad-defun</c> offers to a tool's
    /// <c>Application.Invoke</c>. As AutoCAD 2021: a tool's function takes the name from a built-in and from an earlier
    /// <c>defun</c>, a later <c>defun</c> or <c>setq</c> takes it back, and of two tools the later is called. A tool unloaded
    /// gives the name its value of before.
    /// </summary>
    public sealed partial class LispInterpreter
    {
        private readonly Dictionary<CadLispExport, ToolBinding> _toolFunctions =
            new Dictionary<CadLispExport, ToolBinding>();

        // What a tool's function is bound to, and what its name held, and was made by defun as, when it was bound.
        private sealed class ToolBinding
        {
            internal LispBuiltin Function;
            internal object Previous;
            internal object PreviousDefined;
        }

        private readonly HashSet<string> _exposed = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Gets the value that prints nothing, as <c>(princ)</c> gives.</summary>
        internal object Nothing => _empty;

        /// <summary>Gets <c>T</c>.</summary>
        internal object True => _true;

        /// <summary>Gets or sets <c>command</c> as the drawing's interpreter made it, whatever the name holds now.</summary>
        internal LispFunction CommandFunction { get; set; }

        /// <summary>Binds the name of a tool's function to its body.</summary>
        internal void AddToolFunction(CadLispExport export, Func<object[], object> body)
        {
            LispSymbol symbol = Intern(export.Name.ToUpperInvariant());
            var function = new LispBuiltin(symbol.Name, 0, -1, body);
            _defined.TryGetValue(symbol, out object defined);
            _toolFunctions[export] = new ToolBinding
            {
                Function = function,
                Previous = symbol.Value,
                PreviousDefined = defined,
            };
            Bind(symbol, function);
        }

        /// <summary>
        /// Takes the function of the export out. Where its name still holds it, the name gets back what it held when the
        /// function was bound: an earlier tool's function, a <c>defun</c> or nothing. Where another tool's function was bound
        /// over it, that one hands the same back when it goes.
        /// </summary>
        internal void RemoveToolFunction(CadLispExport export)
        {
            if (!_toolFunctions.TryGetValue(export, out ToolBinding gone))
            {
                return;
            }

            _toolFunctions.Remove(export);
            LispSymbol symbol = Intern(gone.Function.Name);

            if (ReferenceEquals(symbol.Value, gone.Function))
            {
                symbol.Value = gone.Previous;

                if (gone.PreviousDefined == null)
                {
                    _defined.Remove(symbol);
                }
                else
                {
                    _defined[symbol] = gone.PreviousDefined;
                }

                return;
            }

            foreach (ToolBinding over in _toolFunctions.Values)
            {
                if (ReferenceEquals(over.Previous, gone.Function))
                {
                    over.Previous = gone.Previous;
                    over.PreviousDefined = gone.PreviousDefined;
                }
            }
        }

        /// <summary>
        /// Calls a function by its name from code that runs inside an evaluation, as <c>Application.Invoke</c> in a tool's
        /// <c>[LispFunction]</c> does. An error is written as at the top level, and the evaluation goes on, as in AutoCAD 2021.
        /// </summary>
        /// <returns>Whether it gave a value; false after an error, which has been written.</returns>
        internal bool TryCall(string name, object[] arguments, out object value)
        {
            int depth = _depth;
            value = null;

            try
            {
                value = Apply(Callable(Intern(name.ToUpperInvariant()), catchAll: false, takesValue: true), arguments);
                return true;
            }
            catch (LispException error) when (!error.IsHard)
            {
                Report(error);
                WriteFreshLine();
                _depth = depth;
                return false;
            }
        }

        // A c: function of a tool is a command typed, as one made by defun.
        private void Bind(LispSymbol symbol, LispBuiltin function)
        {
            symbol.Value = function;

            if (symbol.Name.StartsWith("C:", StringComparison.Ordinal))
            {
                _defined[symbol] = function;
            }
        }

        /// <summary>Gets whether <c>Application.Invoke</c> may call a name: a function of a tool, or one offered by <c>vl-acad-defun</c>.</summary>
        internal bool IsExposed(string name)
        {
            string upper = name.ToUpperInvariant();

            if (!_symbols.TryGetValue(upper, out LispSymbol symbol) || !(symbol.Value is LispFunction function))
            {
                return false;
            }

            if (_exposed.Contains(upper))
            {
                return true;
            }

            foreach (ToolBinding binding in _toolFunctions.Values)
            {
                if (ReferenceEquals(binding.Function, function))
                {
                    return true;
                }
            }

            return false;
        }

        private void DefineToolFunctions()
        {
            Define("VL-ACAD-DEFUN", 1, 1, a => Offer(a[0]));
            Define("VL-ACAD-UNDEFUN", 1, 1, a => Bool(_exposed.Remove(Offered(a[0]))));
        }

        private static string Offered(object name) =>
            name is LispSymbol symbol ? symbol.Name : throw TypeError("SYMBOLP", name);

        // AutoCAD 2021 answers a number (2047 for the first of a session).
        private object Offer(object name)
        {
            _exposed.Add(Offered(name));
            return _exposed.Count;
        }
    }
}
