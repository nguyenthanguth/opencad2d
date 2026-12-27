using System;
using System.Threading;

namespace OpenCAD2D
{
    /// <summary>A part of a long work that only reads, for the window to run off its thread ("LONGRUN").</summary>
    internal sealed class CadLongRunRequest
    {
        internal CadLongRunRequest(CadProgressMeter meter, Action<CancellationToken> work)
        {
            Meter = meter;
            Work = work;
        }

        /// <summary>The meter of the whole work.</summary>
        internal CadProgressMeter Meter { get; }

        /// <summary>The part, given the token that stops it.</summary>
        internal Action<CancellationToken> Work { get; }
    }
}
