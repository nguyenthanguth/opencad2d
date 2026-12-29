using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.Runtime
{
    /// <summary>The meter of the status bar, for a tool's long work.</summary>
    public class ProgressMeter : DisposableWrapper
    {
        private CadProgressMeter _meter;

        /// <summary>Makes a meter that is not started.</summary>
        public ProgressMeter() { }

        /// <summary>Shows the meter with no words.</summary>
        public virtual void Start() => Start(string.Empty);

        /// <summary>Shows the meter with words, as "Checking blocks"; one already shown is replaced.</summary>
        /// <param name="displayString">The words.</param>
        public virtual void Start(string displayString)
        {
            Stop();
            CadCommandSession session = HostApplicationServices.Here() ?? throw new Exception(ErrorStatus.NoDocument);
            _meter = session.Progress.Start(displayString ?? string.Empty);
        }

        /// <summary>Sets how many steps the work takes; the meter goes back to nothing done.</summary>
        /// <param name="max">The steps; 0 or less for work of no known length.</param>
        public virtual void SetLimit(int max) => _meter?.SetLimit(max > 0 ? max : 0);

        /// <summary>Counts one step; nothing where the meter is not started.</summary>
        public virtual void MeterProgress() => _meter?.MeterProgress();

        /// <summary>Takes the meter away; nothing where it is not started.</summary>
        public virtual void Stop()
        {
            _meter?.Dispose();
            _meter = null;
        }

        /// <summary>Takes the meter away as the tool disposes of it.</summary>
        /// <param name="A_0">Whether <see cref="DisposableWrapper.Dispose()"/> asked.</param>
        protected override void Dispose(bool A_0)
        {
            Stop();
            base.Dispose(A_0);
        }
    }
}
