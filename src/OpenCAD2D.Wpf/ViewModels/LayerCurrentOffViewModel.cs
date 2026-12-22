namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What Layer - Current Layer Off asks when the current layer is turned off in the Layer manager or by the light bulb of
    /// the Layer box, as AutoCAD 2021 asks it: "The current layer will be turned off. What do you want to do?", Turn the
    /// current layer off or Keep the current layer on, and whether to always perform the choice made.
    /// </summary>
    public sealed class LayerCurrentOffViewModel
    {
        /// <summary>
        /// Gets or sets whether Always perform my current choice is ticked: the choice given with it is kept in Global settings
        /// (<see cref="GlobalSettings.CurrentLayerOff"/>) and the question is not asked again; closing is not kept.
        /// </summary>
        public bool AlwaysPerform { get; set; }
    }
}
