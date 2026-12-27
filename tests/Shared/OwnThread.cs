using System;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Work on a thread of its own, for a test that waits for it within a time limit: work queued on the thread pool waits for
/// a thread of the pool there, which a loaded run holds busy past the limit.
/// </summary>
internal static class OwnThread
{
    public static Task Run(Action work) =>
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public static Task<T> Run<T>(Func<T> work) =>
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
}
