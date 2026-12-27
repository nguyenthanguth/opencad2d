using System;
using ModelContextProtocol;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// Tells a client, by MCP's progress notifications, how far a long work has got: a share of 0 to 1 the library reports
    /// becomes a percent from one value to another of the whole work, told when the percent goes up.
    /// </summary>
    internal sealed class McpProgress : IProgress<double>
    {
        private readonly IProgress<ProgressNotificationValue> _client;
        private readonly string _message;
        private int _told = -1;

        public McpProgress(IProgress<ProgressNotificationValue> client, string message)
        {
            _client = client;
            _message = message;
        }

        public void Report(double value)
        {
            int percent =
                value >= 1.0 ? 100
                : value > 0.0 ? (int)(value * 100.0)
                : 0;

            if (percent > _told)
            {
                _told = percent;
                _client?.Report(
                    new ProgressNotificationValue
                    {
                        Progress = percent,
                        Total = 100,
                        Message = _message,
                    }
                );
            }
        }

        /// <summary>The same telling over a part of the work, from one share of the whole to another.</summary>
        public IProgress<double> Part(double from, double to) => new Share(this, from, to);

        private sealed class Share : IProgress<double>
        {
            private readonly McpProgress _whole;
            private readonly double _from;
            private readonly double _to;

            public Share(McpProgress whole, double from, double to)
            {
                _whole = whole;
                _from = from;
                _to = to;
            }

            public void Report(double value) => _whole.Report(_from + value * (_to - _from));
        }
    }
}
