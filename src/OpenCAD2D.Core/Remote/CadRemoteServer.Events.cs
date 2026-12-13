using System;
using System.Collections.Generic;
using System.Globalization;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The event log a program polls.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>The most events one <c>events</c> request gives.</summary>
        private const int MostEvents = 1000;

        /// <summary>
        /// Answers <c>events</c>: the events logged after <c>since</c>, at most <c>max</c>, of the kinds in <c>kinds</c> where it is
        /// given. The first request starts the log (the window's thread starts listening then); until it comes the app does nothing
        /// for events. The ring is read under its own lock, so a poll is answered while a command waits for the user.
        /// </summary>
        private JsonObject Events(JsonObject request)
        {
            long since = request.GetLong("since", 0);
            long max = request.GetLong("max", MostEvents);

            if (since < 0)
            {
                throw new Refusal("since is 0 or more: the number of the last event you have seen, 0 for none.");
            }

            if (max < 1 || max > MostEvents)
            {
                throw new Refusal("max is from 1 to " + MostEvents + ".");
            }

            HashSet<string> kinds = null;
            JsonArray wanted = request.GetArray("kinds");

            if (wanted.Count > 0)
            {
                kinds = new HashSet<string>(StringComparer.Ordinal);

                foreach (object item in wanted)
                {
                    string kind = item as string;
                    string known =
                        kind == null
                            ? null
                            : Array.Find(CadEventKinds.All, k =>
                                string.Equals(k, kind, StringComparison.OrdinalIgnoreCase)
                            );

                    if (known == null)
                    {
                        throw new Refusal(
                            "There is no event kind "
                                + (kind ?? "(not a text)")
                                + ". The kinds are "
                                + string.Join(", ", CadEventKinds.All)
                                + "."
                        );
                    }

                    kinds.Add(known);
                }
            }

            if (!_events.IsStarted)
            {
                Dispatch(() =>
                {
                    _events.Start();
                    return 0;
                });
            }

            IReadOnlyList<CadLoggedEvent> events = _events.Log.Read(
                since,
                (int)max,
                kinds,
                out bool dropped,
                out long next
            );
            var rows = new JsonArray();

            foreach (CadLoggedEvent entry in events)
            {
                rows.Add(EventRow(entry));
            }

            return new JsonObject().Set("events", rows).Set("next", next).Set("dropped", dropped);
        }

        private static JsonObject EventRow(CadLoggedEvent entry)
        {
            JsonObject row = new JsonObject()
                .Set("seq", entry.Sequence)
                .Set("kind", entry.Kind)
                .Set("document", entry.Document ?? string.Empty)
                .Set("path", entry.Path ?? string.Empty)
                .Set("time", entry.Time.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));

            SetIfAny(row, "command", entry.Command);
            SetIfAny(row, "variable", entry.Variable);
            SetIfAny(row, "handle", entry.Handle);
            SetIfAny(row, "entity", entry.Entity);
            SetIfAny(row, "table", entry.Table);
            SetIfAny(row, "name", entry.Name);
            SetIfAny(row, "block", entry.Block);
            SetIfAny(row, "cause", entry.Cause);
            SetIfAny(row, "file", entry.File);
            SetIfAny(row, "text", entry.Text);

            if (entry.Erased.HasValue)
            {
                row.Set("erased", entry.Erased.Value);
            }

            return row;
        }

        private static void SetIfAny(JsonObject row, string name, string value)
        {
            if (value != null)
            {
                row.Set(name, value);
            }
        }
    }
}
