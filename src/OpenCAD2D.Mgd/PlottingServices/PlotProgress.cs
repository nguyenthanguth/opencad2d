using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>
    /// How far a plot is, as AutoCAD's <c>PlotProgress</c>: shown by the app's own panel of a long work, whose Cancel and
    /// Esc cancel it. With no window nothing is shown and nothing cancels it.
    /// </summary>
    public class PlotProgress : DisposableWrapper, IDisposable
    {
        private CadProgressMeter _meter;
        private bool _visible;
        private bool _begun;
        private int _plotPosition;
        private int _sheetPosition;
        private PlotCancelStatus _plot;
        private SheetCancelStatus _sheet;

        private protected PlotProgress() { }

        /// <summary>Gets or sets whether the progress is shown.</summary>
        public bool IsVisible
        {
            get => _visible;
            set
            {
                Alive();
                _visible = value;
                Show();
            }
        }

        /// <summary>Gets or sets the place of the whole plot's bar at its start.</summary>
        public int LowerPlotProgressRange { get; set; }

        /// <summary>Gets or sets the place of the whole plot's bar at its end.</summary>
        public int UpperPlotProgressRange { get; set; } = 100;

        /// <summary>Gets or sets the place of the sheet's bar at its start.</summary>
        public int LowerSheetProgressRange { get; set; }

        /// <summary>Gets or sets the place of the sheet's bar at its end.</summary>
        public int UpperSheetProgressRange { get; set; } = 100;

        /// <summary>Gets or sets how far the whole plot is; kept while the progress is shown, as AutoCAD 2021 keeps it.</summary>
        public int PlotProgressPos
        {
            get => _plotPosition;
            set
            {
                if (_visible)
                {
                    _plotPosition = value;
                    int span = UpperPlotProgressRange - LowerPlotProgressRange;

                    if (span > 0)
                    {
                        _meter?.Report(Math.Clamp((value - LowerPlotProgressRange) / (double)span, 0.0, 1.0));
                    }
                }
            }
        }

        /// <summary>Gets or sets how far the sheet is; kept while the progress is shown.</summary>
        public int SheetProgressPos
        {
            get => _sheetPosition;
            set => _sheetPosition = _visible ? value : _sheetPosition;
        }

        /// <summary>Gets or sets what the plot says it does.</summary>
        public string StatusMsgString { get; set; } = string.Empty;

        /// <summary>Gets or sets whether the plot is cancelled.</summary>
        public PlotCancelStatus PlotCancelStatus
        {
            get
            {
                Ask();
                return _plot;
            }
            set => _plot = value;
        }

        /// <summary>Gets or sets whether the sheet is cancelled.</summary>
        public SheetCancelStatus SheetCancelStatus
        {
            get => _sheet;
            set => _sheet = value;
        }

        /// <summary>Gets whether the plot is cancelled.</summary>
        public bool IsPlotCancelled => PlotCancelStatus != PlotCancelStatus.Continue;

        /// <summary>Gets whether the sheet is cancelled; a plot cancelled cancels its sheet.</summary>
        public bool IsSheetCancelled => SheetCancelStatus != SheetCancelStatus.Continue || IsPlotCancelled;

        /// <summary>Lets the window draw and hear Esc while the plot works.</summary>
        public void Heartbeat()
        {
            Alive();
            Ask();
        }

        // Esc and the panel's Cancel are heard by the meter as the plot asks whether to stop.
        private void Ask()
        {
            if (_meter != null)
            {
                try
                {
                    _meter.ThrowIfCancelled();
                }
                catch (OperationCanceledException)
                {
                    _plot = PlotCancelStatus.CanceledByCancelAllButton;
                }
            }
        }

        private protected void Alive()
        {
            if (IsDisposed)
            {
                throw new NullReferenceException();
            }
        }

        private protected virtual string Title => "Plotting";

        private protected void Begin(bool begun)
        {
            Alive();
            _begun = begun;
            Show();
        }

        private void Show()
        {
            if (_visible && _begun && _meter == null)
            {
                _meter = HostApplicationServices.Here()?.Progress.Start(Title, null, true);
            }
            else if (!_visible || !_begun)
            {
                _meter?.Dispose();
                _meter = null;
            }
        }

        /// <summary>Takes the progress away as the object ends.</summary>
        /// <param name="A_0">True when <see cref="Runtime.DisposableWrapper.Dispose()"/> was called.</param>
        protected override void Dispose(bool A_0)
        {
            _meter?.Dispose();
            _meter = null;
            base.Dispose(A_0);
        }
    }

    /// <summary>The progress of a plot with the texts and the steps AutoCAD's <c>PlotProgressDialog</c> has.</summary>
    public sealed class PlotProgressDialog : PlotProgress, IDisposable
    {
        private readonly string[] _texts =
        {
            "Plotting",
            "Sheet name",
            "Sheet name",
            "Status",
            "Sheet progress",
            "Sheet set progress",
            "Cancelling",
            "Cancelling the sheet",
            "Cancel Sheet",
            "Cancel Job",
        };

        private readonly int _sheets;

        /// <summary>Makes the progress of a plot.</summary>
        /// <param name="isPreview">Whether the plot is a preview.</param>
        /// <param name="sheetCount">How many sheets.</param>
        /// <param name="showCancelSheetButton">Ignored: the app's panel has one Cancel.</param>
        public PlotProgressDialog(bool isPreview, int sheetCount, bool showCancelSheetButton)
        {
            _sheets = sheetCount;
            _ = isPreview;
            _ = showCancelSheetButton;
        }

        private protected override string Title => _texts[(int)PlotMessageIndex.DialogTitle];

        /// <summary>Gets whether one sheet is plotted.</summary>
        public bool IsSingleSheetPlot => _sheets == 1;

        private int At(PlotMessageIndex index) =>
            index >= 0 && (int)index < _texts.Length ? (int)index : throw new Exception(ErrorStatus.InvalidInput);

        /// <summary>Gets a text of the dialog.</summary>
        /// <param name="index">Which.</param>
        /// <returns>The text.</returns>
        public string get_PlotMsgString(PlotMessageIndex index) => _texts[At(index)];

        /// <summary>Sets a text of the dialog; the panel shows the title.</summary>
        /// <param name="index">Which.</param>
        /// <param name="value">The text.</param>
        public void set_PlotMsgString(PlotMessageIndex index, string value) =>
            _texts[At(index)] = value ?? string.Empty;

        /// <summary>Shows the progress, where it is visible.</summary>
        public void OnBeginPlot() => Begin(true);

        /// <summary>Begins a sheet: it is not cancelled.</summary>
        public void OnBeginSheet()
        {
            Alive();
            SheetCancelStatus = SheetCancelStatus.Continue;
        }

        /// <summary>Ends a sheet.</summary>
        public void OnEndSheet() => Alive();

        /// <summary>Takes the progress away.</summary>
        public void OnEndPlot() => Begin(false);

        /// <summary>Takes the progress away and lets go of it.</summary>
        public void Destroy() => Dispose();
    }
}
