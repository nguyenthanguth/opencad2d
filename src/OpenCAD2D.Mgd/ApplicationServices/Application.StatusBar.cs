namespace OpenCAD2D.ApplicationServices
{
    public abstract partial class Application
    {
        /// <summary>Gets the status bar, where a tool puts its panes and tray items.</summary>
        public static Windows.StatusBar StatusBar => Windows.ToolStatus.Bar;
    }
}
