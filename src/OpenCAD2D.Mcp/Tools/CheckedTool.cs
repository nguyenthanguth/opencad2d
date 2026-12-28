using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// A tool of the server that checks its arguments against its own input schema before it is called, as a step of a plan is checked,
    /// so that a missing or wrongly typed argument is answered with which argument it is and what the tool takes, and not with the
    /// SDK's "An error occurred invoking 'add_line'.".
    /// </summary>
    internal sealed class CheckedTool : DelegatingMcpServerTool
    {
        private static readonly AsyncLocal<string> ActiveTool = new AsyncLocal<string>();

        /// <summary>Gets the name of the MCP tool currently executing on this async flow, if any.</summary>
        internal static string CurrentToolName => ActiveTool.Value;

        private static readonly AsyncLocal<Call> ActiveCall = new AsyncLocal<Call>();

        /// <summary>Gets the call currently executing on this async flow, if any.</summary>
        internal static Call Current => ActiveCall.Value;

        /// <summary>What a call was given and what running it found: the block the Block Editor was open on.</summary>
        internal sealed class Call
        {
            public string Tool { get; set; }

            public JsonObject Arguments { get; set; }

            public string BlockEditor { get; set; }

            /// <summary>Gets or sets what says the client cancelled the request.</summary>
            public CancellationToken Stop { get; set; }
        }

        /// <summary>Stands a call of a tool up as the server does for a request: a test calls the tool itself and cancels it.</summary>
        internal static IDisposable Calling(string tool, CancellationToken stop)
        {
            Call outer = ActiveCall.Value;
            ActiveCall.Value = new Call
            {
                Tool = tool,
                Arguments = new JsonObject(),
                Stop = stop,
            };
            return new Ended(outer);
        }

        private sealed class Ended : IDisposable
        {
            private readonly Call _outer;

            public Ended(Call outer) => _outer = outer;

            public void Dispose() => ActiveCall.Value = _outer;
        }

        /// <summary>Wraps a tool.</summary>
        /// <param name="inner">The tool.</param>
        public CheckedTool(McpServerTool inner)
            : base(inner) { }

        /// <inheritdoc />
        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default
        )
        {
            var arguments = new JsonObject();
            IDictionary<string, JsonElement> given = request?.Params?.Arguments;

            if (given != null)
            {
                var kept = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

                foreach (string name in new SortedSet<string>(given.Keys, StringComparer.Ordinal))
                {
                    // A client that sends null for a declared optional argument means to leave it out; unknown null arguments stay so validation refuses them.
                    if (
                        given[name].ValueKind != JsonValueKind.Null
                        || !PlanSchema.IsOptionalProperty(ProtocolTool.InputSchema, name)
                    )
                    {
                        arguments[name] = JsonSerializer.SerializeToNode(given[name]);
                        kept[name] = given[name];
                    }
                }

                // The tool is called without them too: the SDK would refuse a null for a parameter of a type that has none.
                if (kept.Count != given.Count)
                {
                    request.Params.Arguments = kept;
                }
            }

            List<string> wrong = PlanSchema.Validate(ProtocolTool.InputSchema, arguments);

            if (wrong.Count == 0)
            {
                string previous = ActiveTool.Value;
                ActiveTool.Value = ProtocolTool.Name;
                Call outer = ActiveCall.Value;
                var call = new Call
                {
                    Tool = ProtocolTool.Name,
                    Arguments = arguments,
                    Stop = cancellationToken,
                };
                ActiveCall.Value = call;

                // What a share that did not answer left out, of a file worked on here or of the attached app's drawing.
                var silent = new List<string>();
                ICollection<string> outerHeard = OpenCAD2D.Remote.RemoteConnection.Heard.Value;
                OpenCAD2D.Remote.RemoteConnection.Heard.Value = silent;

                try
                {
                    using (CadShareProbe.Listen(silent))
                    {
                        CallToolResult result = await base.InvokeAsync(request, cancellationToken)
                            .ConfigureAwait(false);
                        Tell(result, call.BlockEditor);
                        Warn(result, silent);
                        return result;
                    }
                }
                finally
                {
                    OpenCAD2D.Remote.RemoteConnection.Heard.Value = outerHeard;
                    ActiveTool.Value = previous;
                    ActiveCall.Value = outer;
                }
            }

            return new CallToolResult
            {
                IsError = true,
                Content = new List<ContentBlock>
                {
                    new TextContentBlock { Text = ProtocolTool.Name + " was not run: " + string.Join(" ", wrong) },
                },
            };
        }

        // Writes what silent servers left out into the answer as warning, as plot_pdf says it of a page; an answer that is no
        // object of its own takes it as a text after it.
        private static void Warn(CallToolResult result, List<string> silent)
        {
            string warning;

            lock (silent)
            {
                if (silent.Count == 0)
                {
                    return;
                }

                warning = string.Join(" ", silent);
            }

            if (
                result.IsError != true
                && result.Content?.FirstOrDefault() is TextContentBlock text
                && text.Text.StartsWith("{", StringComparison.Ordinal)
                && JsonNode.Parse(text.Text) is JsonObject answer
            )
            {
                // plot_pdf has its page's warning there already, which may name the server itself.
                string said = answer["warning"]?.GetValue<string>();
                answer["warning"] =
                    said == null ? warning
                    : said.Contains(warning, StringComparison.Ordinal) ? said
                    : said + " " + warning;
                text.Text = answer.ToJsonString(Plain);
                return;
            }

            result.Content = new List<ContentBlock>(result.Content ?? (IList<ContentBlock>)Array.Empty<ContentBlock>())
            {
                new TextContentBlock { Text = "Warning: " + warning },
            };
        }

        /// <summary>Writes the open block's name into the answer of a tool that writes, as <c>blockEditor</c>.</summary>
        private static void Tell(CallToolResult result, string block)
        {
            if (
                block == null
                || result.IsError == true
                || !(result.Content?.FirstOrDefault() is TextContentBlock text)
                || !text.Text.StartsWith("{", StringComparison.Ordinal)
                || !(JsonNode.Parse(text.Text) is JsonObject answer)
                || answer.ContainsKey("blockEditor")
            )
            {
                return;
            }

            answer["blockEditor"] = block;
            text.Text = answer.ToJsonString(Plain);
        }

        private static readonly JsonSerializerOptions Plain = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
    }
}
