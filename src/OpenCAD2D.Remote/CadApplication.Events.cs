using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D.Remote
{
    public sealed partial class CadApplication
    {
        /// <summary>
        /// Reads the events of the app after the one of a number, as a program that polls does: commands starting and ending, system
        /// variables changing, objects appended, modified and erased, drawings saved, opened and closed (see <see cref="CadRemoteEvent"/>).
        /// The app keeps the last 10 000 events in a ring, each numbered, and starts keeping them when the first program asks, so that an
        /// app nobody asks costs nothing: the first call returns no events of the past. Hold on to <see cref="CadRemoteEvents.Next"/>
        /// and give it as <paramref name="since"/> next time; <see cref="CadRemoteEvents.Dropped"/> says the app had dropped some in between.
        /// Nothing in the app is changed, and the answer does not wait for other requests or for a dialog.
        /// </summary>
        /// <param name="since">The number of the last event already seen, 0 for none.</param>
        /// <param name="max">The most events to give, from 1 to 1000.</param>
        /// <param name="kinds">The kinds wanted, as <c>objectAppended</c>, or null for every kind; events of other kinds are passed over.</param>
        /// <returns>The events, where to read on from, and whether some were lost.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="since"/> is below 0 or <paramref name="max"/> is not from 1 to 1000.</exception>
        /// <exception cref="CadRemoteException">Thrown when a kind is not one the app logs, or the app is of a version that does not know the request (<c>Features</c> lacks <c>events</c>).</exception>
        public CadRemoteEvents GetEvents(long since = 0, int max = 1000, IReadOnlyCollection<string> kinds = null)
        {
            if (since < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(since), "since is 0 or more.");
            }

            if (max < 1 || max > 1000)
            {
                throw new ArgumentOutOfRangeException(nameof(max), "The most events is from 1 to 1000.");
            }

            var request = new JsonObject().Set("op", RemoteOps.Events).Set("since", since).Set("max", (long)max);

            if (kinds != null && kinds.Count > 0)
            {
                var wanted = new JsonArray();

                foreach (string kind in kinds)
                {
                    wanted.Add(kind);
                }

                request.Set("kinds", wanted);
            }

            JsonObject answer = _connection.Request(request);
            var events = new List<CadRemoteEvent>();

            foreach (object item in answer.GetArray("events"))
            {
                if (item is JsonObject row)
                {
                    events.Add(
                        new CadRemoteEvent(
                            row.GetLong("seq"),
                            row.GetString("kind") ?? string.Empty,
                            row.GetString("document") ?? string.Empty,
                            row.GetString("path") ?? string.Empty,
                            Stamp(row.GetString("time")),
                            row.GetString("command"),
                            row.GetString("variable"),
                            row.GetString("handle"),
                            row.GetString("entity"),
                            row.GetString("table"),
                            row.GetString("name"),
                            row.GetString("block"),
                            row.GetString("cause"),
                            row.ContainsKey("erased") ? row.GetBool("erased") : (bool?)null,
                            row.GetString("file"),
                            row.GetString("text")
                        )
                    );
                }
            }

            return new CadRemoteEvents(events, answer.GetLong("next"), answer.GetBool("dropped"));
        }

        private static DateTime Stamp(string text) =>
            DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out DateTime time
            )
                ? time
                : DateTime.MinValue;
    }
}
