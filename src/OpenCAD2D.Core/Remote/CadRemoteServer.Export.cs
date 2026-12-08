using System;
using System.IO;
using System.Text;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The drawing as JSON and as a graph, answered to a program that reads drawings, or written to a file by the app.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>
        /// Answers an <c>export</c>: the text of <see cref="CadDrawingJson"/> or of <see cref="CadDrawingGraph"/> (with the request's <c>maxEdges</c> as its cap, if it has one).
        /// With a <c>path</c> the app writes the text to that .json file as UTF-8 and answers its <c>path</c> and <c>bytes</c> instead, so that a
        /// text of any size never crosses the pipe; with none, a text over 64 MiB is refused with the sentence that says so.
        /// </summary>
        private JsonObject Export(CadDocument document, JsonObject request)
        {
            string what = TextMember(request, "what");
            string layout = TextMember(request, "layout");

            if (what != "json" && what != "graph")
            {
                throw new Refusal("The member what has to be json or graph.");
            }

            double tolerance = NumberMember(request, "tolerance", 0.001);
            double cap = NumberMember(request, "maxEdges", int.MaxValue);
            if (TextMember(request, "path") != null && document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            string file = TextMember(request, "path") == null ? null : OutputTarget(document, request, ".json");

            try
            {
                // A request with no maxEdges has no cap; a cap below 1 is refused by the graph, one above an int is no cap.
                string text =
                    what == "graph"
                        ? CadDrawingGraph
                            .Build(
                                document,
                                layout,
                                tolerance,
                                cap >= int.MaxValue ? int.MaxValue
                                    : cap < 1 ? 0
                                    : (int)cap
                            )
                            .ToJson()
                        : CadDrawingJson.Write(document, layout);

                if (file != null)
                {
                    // The folder is made once the text is built, and any empty folders created are removed if writing fails.
                    var encoding = new UTF8Encoding(false);
                    WithOutputFolder(file, () =>
                    {
                        CadSettingsFile.ReplacingText(file, text, encoding);
                        return 0;
                    });
                    return new JsonObject().Set("path", file).Set("bytes", (long)encoding.GetByteCount(text));
                }

                // UTF-8 bytes, which is what crosses the pipe (before the JSON quotes it): a text of 64 MiB or less in characters
                // may be over it in bytes, so it is the bytes that are counted.
                long size = Utf8Length(text, MostReplyBytes);

                if (size > MostReplyBytes)
                {
                    throw new Refusal(
                        "The export is "
                            + (size / (1024 * 1024)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " MiB of UTF-8 text, over the "
                            + (MostReplyBytes / (1024 * 1024)).ToString(
                                System.Globalization.CultureInfo.InvariantCulture
                            )
                            + " MiB a reply holds: give a path, and the app writes the file (the MCP tool for it is export_to_file)."
                    );
                }

                return new JsonObject().Set("text", text);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException
                )
            {
                throw new Refusal(FirstLine(exception));
            }
        }

        /// <summary>The UTF-8 byte count of <paramref name="text"/> when it could exceed <paramref name="limit"/>, or its character length when it cannot.</summary>
        private static long Utf8Length(string text, int limit) =>
            text.Length > limit / 3 ? Encoding.UTF8.GetByteCount(text) : text.Length;
    }
}
