namespace OpenCAD2D
{
    /// <summary>The real-time mode of PAN or ZOOM a prompt asks the window for (<see cref="CadPrompt.Realtime"/>).</summary>
    public enum CadRealtimeMode
    {
        /// <summary>The prompt is not a real-time one.</summary>
        None,

        /// <summary>Real-time pan: the hand cursor, and a drag with the left button moves the view by the drag.</summary>
        Pan,

        /// <summary>
        /// Real-time zoom: the magnifier cursor, and a drag up zooms in and a drag down zooms out, about the centre of the view; a
        /// drag from the centre to the top of the window doubles the scale, and to the bottom halves it.
        /// </summary>
        Zoom,
    }
}
