using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.ApplicationServices
{
    // The handlers a tool added to one event of the app or a drawing. Each is called by itself, so that one that throws stops
    // neither the others nor the app, and they are called from a copy, so that one may take itself or another away, as AutoCAD
    // 2021 does (measured: both of two handlers run although the first takes both away).
    internal sealed class EventList
    {
        // As deep as the command line lets its own handlers call one another.
        private const int MaxDepth = 100;

        private static readonly List<WeakReference<EventList>> All = new List<WeakReference<EventList>>();

        // Told true as the first handler comes and false as the last goes; null where nobody counts.
        private readonly Action<bool> _filled;
        private Delegate _handlers;
        private int _depth;

        // Whether the list is among All: one that was never given a handler has nothing to forget.
        private bool _listed;

        internal EventList(Action<bool> filled = null) => _filled = filled;

        internal bool IsEmpty => _handlers == null;

        // True where this was the first handler: the caller hooks the source then.
        internal bool Add(Delegate handler)
        {
            bool first = _handlers == null;
            _handlers = Delegate.Combine(_handlers, handler);

            if (!first || _handlers == null)
            {
                return false;
            }

            if (!_listed)
            {
                _listed = true;

                lock (All)
                {
                    All.Add(new WeakReference<EventList>(this));
                }
            }

            _filled?.Invoke(true);
            return true;
        }

        internal void Remove(Delegate handler)
        {
            bool held = _handlers != null;
            _handlers = Delegate.Remove(_handlers, handler);

            if (held && _handlers == null)
            {
                _filled?.Invoke(false);
            }
        }

        internal void Invoke(Action<Delegate> call)
        {
            if (_handlers == null || _depth >= MaxDepth)
            {
                return;
            }

            _depth++;

            try
            {
                foreach (Delegate handler in _handlers.GetInvocationList())
                {
                    try
                    {
                        ToolOwner.Run(handler.Method.Module.Assembly, () => call(handler));
                    }
                    catch (Exception exception)
                    {
                        Report(exception, handler.Method.Module.Assembly);
                    }
                }
            }
            finally
            {
                _depth--;
            }
        }

        internal static void Report(Exception exception, Assembly tool = null)
        {
            GeometryHelperLog.Warn("OpenCAD2D.Mgd: a handler of an event threw.", exception);
            string place = tool == null ? null : ToolFault.Place(exception, tool);
            HostApplicationServices
                .Here()
                ?.WriteCode(
                    "\n; error in event handler: "
                        + exception.Message
                        + (place == null ? string.Empty : " (" + place + ")")
                        + "\n"
                );
        }

        // A plugin that ends is let go: its handlers would hold its assemblies, and run code that was terminated.
        internal static void Forget(IReadOnlyList<Assembly> assemblies)
        {
            lock (All)
            {
                All.RemoveAll(reference => !reference.TryGetTarget(out _));

                foreach (WeakReference<EventList> reference in All)
                {
                    if (!reference.TryGetTarget(out EventList list) || list._handlers == null)
                    {
                        continue;
                    }

                    foreach (Delegate handler in list._handlers.GetInvocationList())
                    {
                        if (assemblies.Contains(handler.Method.Module.Assembly))
                        {
                            list.Remove(handler);
                        }
                    }
                }
            }
        }
    }
}
