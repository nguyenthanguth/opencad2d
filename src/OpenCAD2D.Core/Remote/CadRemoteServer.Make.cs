using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The edits a client asks the core to make in one call, and the objects it answers a command's prompt with.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>A line of a command that stands for the Esc key: it ends the command running.</summary>
        private const string EscapeLine = "\u001b";

        private JsonObject Make(CadDocument document, JsonObject request)
        {
            string what = request.GetString("what");

            if (!string.Equals(what, "handles", StringComparison.Ordinal))
            {
                RefuseIfBusy(document, _host.SessionOf(document), "Nothing was changed.");
            }

            var args = new CadMakeArgs();
            JsonObject given = request.GetObject("args");

            if (given != null)
            {
                foreach (KeyValuePair<string, object> member in given.Members)
                {
                    args.Set(member.Key, Plain(member.Value));
                }
            }

            try
            {
                using (var heard = new CadReadLoss())
                {
                    IReadOnlyList<string> results = CadMake.Run(document, what, args);
                    var answer = new JsonObject().Set("results", new JsonArray(results.Cast<object>()));

                    // Left out where nothing is to be said, so that the answer is as it was.
                    if (heard.Reshaped.Count > 0)
                    {
                        answer.Set("notices", new JsonArray(heard.Reshaped.Cast<object>()));
                    }

                    return answer;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                throw new Refusal(FirstLine(ex));
            }
        }

        /// <summary>A value of a request as the arguments of an edit carry it: text, number, bool, or a list or table of them.</summary>
        private static object Plain(object value)
        {
            switch (value)
            {
                case long whole:
                    return (double)whole;
                case JsonArray array when array.Count > 0 && array.All(i => i is JsonArray):
                    return array
                        .Select(i => ((JsonArray)i).Select(x => x as string ?? string.Empty).ToArray())
                        .ToArray();
                case JsonArray array when array.Count > 0 && array.All(i => i is long || i is double):
                    return array.Select(i => Convert.ToDouble(i, CultureInfo.InvariantCulture)).ToArray();
                case JsonArray array:
                    return array.Select(i => i as string ?? string.Empty).ToArray();
                default:
                    return value;
            }
        }

        private JsonObject FeedSelection(CadDocument document, JsonObject request)
        {
            if (!ReferenceEquals(document, _host.ActiveDocument))
            {
                _host.Activate(document);
            }

            CadCommandSession session = _host.SessionOf(document);
            int before = session.History.Count;
            bool taken = session.FeedSelection(NamesMember(request, "handles") ?? new List<string>());
            JsonArray output = OutputSince(session, before, session.IsRunning);
            return new JsonObject().Set("taken", taken).Set("completed", !session.IsRunning).Set("output", output);
        }
    }
}
