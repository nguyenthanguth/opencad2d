using System;
using System.Collections.Generic;
using System.Threading;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// What every interpreter of the process shares, as AutoCAD's session shares it among its documents: the blackboard of
    /// <c>vl-bb-set</c> and <c>vl-bb-ref</c>, and the symbols and files that <c>vl-propagate</c> and <c>vl-load-all</c> hand to
    /// the other interpreters. An interpreter is never touched from another thread: what is propagated waits here, and each
    /// interpreter takes it, in the order it was made, at the start of its next top-level evaluation (a new interpreter at its
    /// first).
    /// </summary>
    internal static class LispApplication
    {
        private sealed class Propagation
        {
            internal long Sequence;
            internal long SourceId;
            internal string Symbol;
            internal object Value;
            internal bool Defined;
            internal string File;
        }

        private static readonly object s_lock = new object();
        private static readonly Dictionary<string, object> s_blackboard = new Dictionary<string, object>(
            StringComparer.Ordinal
        );
        private static readonly List<Propagation> s_propagations = new List<Propagation>();
        private static long s_sequence;
        private static long s_nextId;

        /// <summary>Gives a new interpreter its number, which tells it from the others, and nothing yet applied.</summary>
        /// <param name="lisp">The interpreter, called by its constructor.</param>
        internal static void Register(LispInterpreter lisp)
        {
            lisp.ApplicationId = Interlocked.Increment(ref s_nextId);
        }

        /// <summary>Sets a name of the blackboard.</summary>
        /// <param name="name">The name, in upper case.</param>
        /// <param name="value">The value as the setting interpreter holds it.</param>
        internal static void SetBlackboard(string name, object value)
        {
            object detached = Detach(value);

            lock (s_lock)
            {
                s_blackboard[name] = detached;
            }
        }

        /// <summary>Gets a name of the blackboard.</summary>
        /// <param name="name">The name, in upper case.</param>
        /// <returns>The value as the setting interpreter held it, to be copied by the reader; null for a name never set.</returns>
        internal static object GetBlackboard(string name)
        {
            lock (s_lock)
            {
                return s_blackboard.TryGetValue(name, out object value) ? value : null;
            }
        }

        /// <summary>Hands a symbol and its value to every other interpreter, now open or made later.</summary>
        /// <param name="source">The interpreter that has it.</param>
        /// <param name="symbol">The name, in upper case.</param>
        /// <param name="value">The value in the source.</param>
        /// <param name="defined">True when the value is a function made by <c>defun</c>, so that <c>c:name</c> stays a command.</param>
        internal static void Propagate(LispInterpreter source, string symbol, object value, bool defined)
        {
            string upper = symbol.ToUpperInvariant();
            object detached = Detach(value);

            lock (s_lock)
            {
                s_propagations.RemoveAll(p =>
                    p.Symbol != null && string.Equals(p.Symbol, upper, StringComparison.Ordinal)
                );
                s_propagations.Add(
                    new Propagation
                    {
                        Sequence = ++s_sequence,
                        SourceId = source.ApplicationId,
                        Symbol = upper,
                        Value = detached,
                        Defined = defined,
                    }
                );
            }
        }

        /// <summary>Hands a file to every other interpreter to load, now open or made later.</summary>
        /// <param name="source">The interpreter that loaded it.</param>
        /// <param name="path">The full path of the file.</param>
        internal static void PropagateLoad(LispInterpreter source, string path)
        {
            lock (s_lock)
            {
                s_propagations.RemoveAll(p =>
                    p.File != null && string.Equals(p.File, path, StringComparison.OrdinalIgnoreCase)
                );
                s_propagations.Add(
                    new Propagation
                    {
                        Sequence = ++s_sequence,
                        SourceId = source.ApplicationId,
                        File = path,
                    }
                );
            }
        }

        /// <summary>Gets whether there are propagations or loads not yet applied to <paramref name="lisp"/>.</summary>
        /// <param name="lisp">The interpreter.</param>
        /// <returns>True when <see cref="ApplyPending"/> has work to apply.</returns>
        internal static bool HasPending(LispInterpreter lisp)
        {
            lock (s_lock)
            {
                return lisp.AppliedSequence != s_sequence;
            }
        }

        /// <summary>
        /// Puts into an interpreter what the others propagated since it last looked, oldest first: the symbols with their values
        /// copied, the files loaded. A file that fails to load is skipped, as nobody is there to read the error. Called on the
        /// worker thread at the start of every top-level evaluation.
        /// </summary>
        /// <param name="lisp">The interpreter.</param>
        internal static void ApplyPending(LispInterpreter lisp)
        {
            List<Propagation> due = null;

            lock (s_lock)
            {
                if (lisp.AppliedSequence == s_sequence)
                {
                    return;
                }

                foreach (Propagation p in s_propagations)
                {
                    if (p.Sequence > lisp.AppliedSequence && p.SourceId != lisp.ApplicationId)
                    {
                        (due ?? (due = new List<Propagation>())).Add(p);
                    }
                }

                lisp.AppliedSequence = s_sequence;
            }

            if (due == null)
            {
                return;
            }

            foreach (Propagation p in due)
            {
                if (p.File != null)
                {
                    lisp.ApplyLoaded(p.File);
                }
                else
                {
                    lisp.ApplyPropagated(p.Symbol, p.Value, p.Defined);
                }
            }
        }

        /// <summary>Forgets the blackboard and everything propagated; for tests, which call it when they are done.</summary>
        internal static void Reset()
        {
            lock (s_lock)
            {
                s_blackboard.Clear();
                s_propagations.Clear();
            }
        }

        /// <summary>
        /// Detaches a value from its source interpreter before placing it in process-wide storage so that no source
        /// symbol table, built-in closure or document can be pinned or raced across threads, and rejects mutable or
        /// document-bound objects as AutoCAD 2021 does.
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
                case LispCatchAllError _:
                    return value;

                case LispSafeArray _:
                case LispVariant _:
                case LispReactor _:
                case LispSelectionSet _:
                case LispFile _:
                case LispVlaObject _:
                    throw new LispException(
                        "Visual LISP: Illegal inter-doc import/export object " + LispPrinter.Print(value, false)
                    );

                case LispSymbol symbol:
                    return new LispSymbol(symbol.Name);

                case LispBuiltin builtin:
                    return new LispBuiltin(builtin.Name.ToUpperInvariant(), 0, 0, null);

                case LispLambda lambda:
                    LispPrinter.CheckStack();
                    var parameters = new LispSymbol[lambda.Parameters.Length];
                    var locals = new LispSymbol[lambda.Bound.Length - parameters.Length];

                    for (int i = 0; i < lambda.Bound.Length; i++)
                    {
                        var made = new LispSymbol(lambda.Bound[i].Name.ToUpperInvariant());

                        if (i < parameters.Length)
                        {
                            parameters[i] = made;
                        }
                        else
                        {
                            locals[i - parameters.Length] = made;
                        }
                    }

                    return new LispLambda(lambda.Name, parameters, locals, Detach(lambda.Body));

                case LispCons cons:
                    LispPrinter.CheckStack();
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

                default:
                    throw new LispException(
                        "Visual LISP: Illegal inter-doc import/export object " + LispPrinter.Print(value, false)
                    );
            }
        }
    }
}
