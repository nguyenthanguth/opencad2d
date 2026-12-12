using Xunit;

namespace OpenCAD2D
{
    /// <summary>
    /// The tests that assert elapsed time, run with no other test beside them: run side by side, each one's collections and
    /// threads stretch the others' timers. A test that changes a process-wide setting for a moment, as the letter measure
    /// <c>CadRender</c> sets, sits here too, so that no test running beside it reads the changed value.
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ViewerSpeedCollection
    {
        /// <summary>The name of the collection.</summary>
        public const string Name = "Viewer speed";
    }
}
