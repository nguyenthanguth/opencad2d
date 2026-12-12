using System;
using System.Collections.Generic;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>vl-load-com</c> and what it brings: AutoCAD 2021 has only <c>vlax-for</c> before it, and <c>:vlax-true</c> and
    /// <c>:vlax-false</c> evaluate to themselves; the first <c>(vl-load-com)</c> defines the <c>vla-</c> and <c>vlax-</c>
    /// functions. The families register what they define with <see cref="OnLoadCom"/>, and it is defined once per interpreter.
    /// </summary>
    public sealed partial class LispInterpreter
    {
        private readonly List<Action> _comLoaders = new List<Action>();

        /// <summary>Gets whether <c>(vl-load-com)</c> has run in this interpreter.</summary>
        internal bool IsComLoaded { get; private set; }

        /// <summary>Defines <c>:vlax-true</c>, <c>:vlax-false</c> and <c>vl-load-com</c>; called by the constructor.</summary>
        private void RegisterCom()
        {
            LispSymbol yes = InternPrinted(":vlax-true");
            yes.Value = yes;
            LispSymbol no = InternPrinted(":vlax-false");
            no.Value = no;
            InternPrinted("variant");
            InternPrinted("safearray");
            Define("VL-LOAD-COM", 0, 0, a => LoadCom());
            RegisterVariants();
        }

        /// <summary>Registers the variant and safearray functions with <see cref="OnLoadCom"/>; implemented where they are.</summary>
        partial void RegisterVariants();

        /// <summary>
        /// Has a family's functions defined at the first <c>(vl-load-com)</c>, or at once where it has run already.
        /// </summary>
        /// <param name="define">What defines the functions.</param>
        internal void OnLoadCom(Action define)
        {
            if (IsComLoaded)
            {
                define();
            }
            else
            {
                _comLoaders.Add(define);
            }
        }

        /// <summary>
        /// Gets the symbol of a name, printed as given: AutoCAD prints the types <c>variant</c> and <c>safearray</c> in lower
        /// case, while the symbol is still the one <c>'variant</c> reads. A symbol that exists already keeps its print name.
        /// </summary>
        /// <param name="printName">The name as it prints.</param>
        /// <returns>The symbol.</returns>
        internal LispSymbol InternPrinted(string printName)
        {
            string name = printName.ToUpperInvariant();

            if (!_symbols.TryGetValue(name, out LispSymbol symbol))
            {
                symbol = new LispSymbol(printName);
                _symbols.Add(name, symbol);
            }

            return symbol;
        }

        /// <summary>The body of <c>vl-load-com</c>: defines what the families registered, once; gives the empty symbol.</summary>
        private object LoadCom()
        {
            if (!IsComLoaded)
            {
                IsComLoaded = true;
                var before = new HashSet<LispSymbol>();

                foreach (LispSymbol symbol in _symbols.Values)
                {
                    if (symbol.Value is LispBuiltin)
                    {
                        before.Add(symbol);
                    }
                }

                foreach (Action define in _comLoaders)
                {
                    define();
                }

                _comLoaders.Clear();
                RegisterCase(before);
                RegisterConstants();
            }

            return _empty;
        }

        // The functions this library has before the load, where AutoCAD 2021 has them only after it and prints them in lower case
        // (probes s1 and s3 of the SUBR print names). vlax-for, vlax-add-cmd and vlax-remove-cmd, which AutoCAD has before the load
        // too, are not among them and stay upper case.
        private static readonly string[] LowerAtLoad =
        {
            "vlax-ldata-put",
            "vlax-ldata-get",
            "vlax-ldata-delete",
            "vlax-ldata-list",
            "vlax-ldata-test",
            "vlax-queueexpr",
        };

        // The ActiveX functions whose registered case is not all lower case (AutoCAD 2021, probe f2consts: vlax-curve-getEndParam,
        // vlax-map-Collection, vlax-vbDouble ...), and the old names variant, variant-value, variant-type, safearray,
        // safearray-value, safearray-get-dim, -get-l-bound, -get-u-bound, -get-element, -put-element and -type, which are lower
        // case too. Every other function this load defines whose name starts with vlax- is registered all lower case (vlax-invoke),
        // and the vla- ones are registered as the library spells them (vla-get-Name) by their own definition. vlax-for and textbox
        // exist before the load and stay as they are (VLAX-FOR, TEXTBOX).
        private static readonly string[] RegisteredCase =
        {
            "vla-get-LineWeight",
            "vla-put-LineWeight",
            "vla-get-angle",
            "vlax-curve-getArea",
            "vlax-curve-getClosestPointTo",
            "vlax-curve-getClosestPointToProjection",
            "vlax-curve-getDistAtParam",
            "vlax-curve-getDistAtPoint",
            "vlax-curve-getEndParam",
            "vlax-curve-getEndPoint",
            "vlax-curve-getFirstDeriv",
            "vlax-curve-getParamAtDist",
            "vlax-curve-getParamAtPoint",
            "vlax-curve-getPointAtDist",
            "vlax-curve-getPointAtParam",
            "vlax-curve-getSecondDeriv",
            "vlax-curve-getStartParam",
            "vlax-curve-getStartPoint",
            "vlax-curve-isClosed",
            "vlax-curve-isPeriodic",
            "vlax-curve-isPlanar",
            "vlax-dump-Object",
            "vlax-map-Collection",
            "vlax-vbArray",
            "vlax-vbBoolean",
            "vlax-vbDouble",
            "vlax-vbEmpty",
            "vlax-vbInteger",
            "vlax-vbLong",
            "vlax-vbNull",
            "vlax-vbObject",
            "vlax-vbSingle",
            "vlax-vbString",
            "vlax-vbVariant",
            "variant-value",
            "variant-type",
            "safearray-value",
            "safearray-get-dim",
            "safearray-get-l-bound",
            "safearray-get-u-bound",
            "safearray-get-element",
            "safearray-put-element",
            "safearray-type",
        };

        /// <summary>
        /// Gives the ActiveX functions this load defined the case they print in as AutoCAD registers them (probe f2consts of the L4
        /// acceptance: <c>(vl-prin1-to-string '(vla-get-Name vlax-get-acad-object vlax-for foo))</c> is
        /// <c>(vla-get-Name vlax-get-acad-object VLAX-FOR FOO)</c>), also for a symbol a routine read before the load.
        /// </summary>
        /// <param name="before">The symbols that held a built-in before the load: they keep their names.</param>
        private void RegisterCase(HashSet<LispSymbol> before)
        {
            foreach (LispSymbol symbol in _symbols.Values)
            {
                if (
                    symbol.Value is LispBuiltin
                    && !before.Contains(symbol)
                    && symbol.Name.StartsWith("VLAX-", StringComparison.Ordinal)
                )
                {
                    // The function prints as the symbol does, unless it is another's old name.
                    if (
                        symbol.Value is LispBuiltin builtin
                        && string.Equals(builtin.Name, symbol.Name, StringComparison.Ordinal)
                    )
                    {
                        builtin.Name = builtin.Name.ToLowerInvariant();
                    }

                    symbol.Name = symbol.Name.ToLowerInvariant();
                }
            }

            foreach (string name in LowerAtLoad)
            {
                if (
                    _symbols.TryGetValue(name.ToUpperInvariant(), out LispSymbol existing)
                    && existing.Value is LispBuiltin function
                )
                {
                    existing.Name = name;

                    // Only the library's own function: a routine that bound one of these names to another function (car)
                    // before the load leaves that function its own name.
                    if (string.Equals(function.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        function.Name = name;
                    }
                }
            }

            foreach (string registered in RegisteredCase)
            {
                LispSymbol symbol = Registered(registered);

                if (
                    symbol.Value is LispBuiltin builtin
                    && string.Equals(builtin.Name, registered, StringComparison.OrdinalIgnoreCase)
                )
                {
                    builtin.Name = registered;
                }
            }
        }

        /// <summary>
        /// Binds the constants of the enumerations of the ActiveX library (<c>acSelectionSetAll</c>, <c>acTrue</c>, <c>acRed</c> ...: 898
        /// names, AutoCAD 2021, probe f2consts) to their values, in the case the library spells them; a symbol a routine gave a value
        /// to before the load keeps it.
        /// </summary>
        private void RegisterConstants()
        {
            foreach (KeyValuePair<string, int> constant in LispActiveXConstants.All())
            {
                LispSymbol symbol = Registered(constant.Key);

                if (symbol.Value == null)
                {
                    symbol.Value = constant.Value;
                }
            }
        }

        /// <summary>The symbol of a name, which from now on prints as given (<c>vla-get-Name</c>, <c>acRed</c>), whatever case it was read in.</summary>
        /// <param name="printName">The name as the library registers it.</param>
        /// <returns>The symbol.</returns>
        internal LispSymbol Registered(string printName)
        {
            LispSymbol symbol = Intern(printName.ToUpperInvariant());
            symbol.Name = printName;
            return symbol;
        }
    }
}
