namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// A class of a tool made and told as the tool is loaded, and told again as it is unloaded or the app closes.
    /// </summary>
    public interface IExtensionApplication
    {
        /// <summary>Runs once, when the tool is loaded.</summary>
        void Initialize();

        /// <summary>Runs once, when the tool is unloaded or the app closes.</summary>
        void Terminate();
    }
}
