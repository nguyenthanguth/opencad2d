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
        private readonly Dictionary<CadLispExport, LispBuiltin> _toolFunctions =
            new Dictionary<CadLispExport, LispBuiltin>();

        // What a name held before the first tool took it.
        private readonly Dictionary<string, object> _beforeTools = new Dictionary<string, object>(
            StringComparer.Ordinal
        );

        private readonly HashSet<string> _exposed = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Gets the value that prints nothing, as <c>(princ)</c> gives.</summary>
        internal object Nothing => _empty;

        /// <summary>Gets <c>T</c>.</summary>
        internal object True => _true;

        /// <summary>Binds the name of a tool's function to its body.</summary>
        internal void AddToolFunction(CadLispExport export, Func<object[], object> body)
        {
            LispSymbol symbol = Intern(export.Name.ToUpperInvariant());

            if (!_beforeTools.ContainsKey(symbol.Name))
            {
                _beforeTools[symbol.Name] = symbol.Value;
            }

            var function = new LispBuiltin(symbol.Name, 0, -1, body);
            _toolFunctions[export] = function;
            Bind(symbol, function);
        }

        /// <summary>Gives a name back where it still holds the function of the export: to the last tool's left, else to what it held before.</summary>
        internal void RemoveToolFunction(CadLispExport export, IReadOnlyList<CadLispExport> left)
        {
            if (!_toolFunctions.TryGetValue(export, out LispBuiltin function))
            {
                return;
            }

            _toolFunctions.Remove(export);
            LispSymbol symbol = Intern(function.Name);

            if (!ReferenceEquals(symbol.Value, function))
            {
                return;
            }

            for (int i = left.Count - 1; i >= 0; i--)
            {
                if (_toolFunctions.TryGetValue(left[i], out LispBuiltin other) && other.Name == symbol.Name)
                {
                    Bind(symbol, other);
                    return;
                }
            }

            symbol.Value = _beforeTools[symbol.Name];
            _beforeTools.Remove(symbol.Name);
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

            return _exposed.Contains(upper) || (function is LispBuiltin made && _toolFunctions.ContainsValue(made));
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
