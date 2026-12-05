using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        /// <summary>The dock modes <see cref="LayerManagerDock"/> takes: Float (floating palette), Left or Right.</summary>
        public static readonly IReadOnlyList<string> LayerManagerDockModes = new[] { "Float", "Left", "Right" };

        private double _fileListWidth = 288.0;
        private double _propertiesWidth = 312.0;
        private double _sidePanelWidth = 320.0;
        private string _layerManagerDock = "Float";
        private double _layerManagerWidth = 560.0;

        /// <summary>Gets or sets the width of the DRAWINGS list, in pixels, 180 to 600: 288 by default, as the user last dragged it.</summary>
        /// <exception cref="System.ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double FileListWidth
        {
            get => _fileListWidth;
            set => _fileListWidth = Range(value, 180.0, 600.0, nameof(FileListWidth));
        }

        /// <summary>Gets or sets the width of the PROPERTIES panel, in pixels, 180 to 600: 312 by default, as the user last dragged it.</summary>
        /// <exception cref="System.ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double PropertiesWidth
        {
            get => _propertiesWidth;
            set => _propertiesWidth = Range(value, 180.0, 600.0, nameof(PropertiesWidth));
        }

        /// <summary>
        /// Gets or sets the width of the panel an extension adds beside the DRAWINGS list, in pixels, 160 to 1 200: 320 by
        /// default, as the user last dragged it.
        /// </summary>
        /// <exception cref="System.ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double SidePanelWidth
        {
            get => _sidePanelWidth;
            set => _sidePanelWidth = Range(value, 160.0, 1200.0, nameof(SidePanelWidth));
        }

        /// <summary>Gets or sets whether the DRAWINGS list, with an extension's panel beside it, stands right of the canvas: off by default, left.</summary>
        public bool FileListOnRight { get; set; }

        /// <summary>Gets or sets whether the PROPERTIES panel stands left of the canvas: off by default, right.</summary>
        public bool PropertiesOnLeft { get; set; }

        /// <summary>
        /// Gets or sets whether the DRAWINGS list shows only the drawings open in the app, each once under the folder it was
        /// opened from (a drawing never saved under "Not saved"): on by default, as a settings file with no value reads; off, the
        /// list shows every DWG and DXF file of the folders it knows.
        /// </summary>
        public bool DrawingsShowOpenOnly { get; set; } = true;

        /// <summary>
        /// Gets or sets where the Layer Properties Manager palette sits, one of <see cref="LayerManagerDockModes"/>:
        /// Float (default), Left or Right.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="LayerManagerDockModes"/>.</exception>
        public string LayerManagerDock
        {
            get => _layerManagerDock;
            set => _layerManagerDock = OneOf(value, LayerManagerDockModes, nameof(LayerManagerDock));
        }

        /// <summary>
        /// Gets or sets the width of the docked Layer Properties Manager palette, in pixels, 360 to 1 200: 560 by default, as
        /// the user last dragged it.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double LayerManagerWidth
        {
            get => _layerManagerWidth;
            set => _layerManagerWidth = Range(value, 360.0, 1200.0, nameof(LayerManagerWidth));
        }

        /// <summary>
        /// Gets or sets whether the Layer Properties Manager palette was left open so it reopens at start-up when a drawing
        /// is shown: off by default.
        /// </summary>
        public bool LayerManagerOpen { get; set; }

        /// <summary>
        /// Gets or sets where the floating Layer Properties Manager palette stood, in virtual-screen pixels: null by default,
        /// which places it 40 DIP inside the canvas top-left at 860 by 480 DIP.
        /// </summary>
        internal CadWindowPlacement LayerManagerBounds { get; set; }
    }
}
