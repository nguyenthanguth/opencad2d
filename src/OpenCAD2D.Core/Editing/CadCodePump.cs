using System.Collections.Concurrent;
using System.Threading;

namespace OpenCAD2D
{
    /// <summary>
    /// Where the continuations of a tool's <c>async void</c> command go when it runs on a thread of its own with no window:
    /// they run on that thread, one after another, until the last <c>async void</c> method is done. With none they would run
    /// on the thread pool, where the command is gone and an exception ends the process.
    /// </summary>
    internal sealed class CadCodePump : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object State)> _queue =
            new BlockingCollection<(SendOrPostCallback, object)>();

        private int _operations;

        /// <inheritdoc/>
        public override void Post(SendOrPostCallback d, object state) => _queue.Add((d, state));

        /// <inheritdoc/>
        public override SynchronizationContext CreateCopy() => this;

        /// <inheritdoc/>
        public override void OperationStarted() => Interlocked.Increment(ref _operations);

        /// <inheritdoc/>
        public override void OperationCompleted()
        {
            // Wakes the pump, which may be waiting for a continuation that is not to come.
            Interlocked.Decrement(ref _operations);
            _queue.Add((null, null));
        }

        /// <summary>Runs what is posted until no operation is left; what one throws, it throws.</summary>
        internal void Run()
        {
            while (Volatile.Read(ref _operations) > 0 || _queue.Count > 0)
            {
                (SendOrPostCallback callback, object state) = _queue.Take();
                callback?.Invoke(state);
            }
        }
    }
}
