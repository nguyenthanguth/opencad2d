namespace OpenCAD2D
{
    /// <summary>
    /// What the settings keep of the command line once it was dragged: whether it floats or is docked at the top or the bottom
    /// of the drawing area, and where it floats and how wide. It is not changed once made: a change is a new one in its place.
    /// </summary>
    internal sealed class CadCommandLinePlace
    {
        /// <summary>The dock of a floating command line.</summary>
        internal const string Float = "Float";

        /// <summary>The dock of a command line over the drawing, under the ribbon.</summary>
        internal const string Top = "Top";

        /// <summary>The dock of a command line under the drawing, where it has always been.</summary>
        internal const string Bottom = "Bottom";

        /// <summary>The least width of a floating command line.</summary>
        internal const double MinWidth = 260.0;

        internal CadCommandLinePlace(string dock, double left, double bottom, double width)
        {
            Dock = dock == Float || dock == Top ? dock : Bottom;
            Left = NotNegative(left);
            BottomGap = NotNegative(bottom);
            Width = width >= MinWidth && !double.IsInfinity(width) ? width : MinWidth;
        }

        /// <summary>Gets Float, Top or Bottom.</summary>
        internal string Dock { get; }

        /// <summary>Gets how far right of the drawing area's left edge the floating bar stands, in pixels.</summary>
        internal double Left { get; }

        /// <summary>Gets how far over the drawing area's bottom edge the floating bar stands, in pixels.</summary>
        internal double BottomGap { get; }

        /// <summary>Gets the width of the floating bar in pixels, 260 at least.</summary>
        internal double Width { get; }

        internal bool IsFloating => Dock == Float;

        internal CadCommandLinePlace WithDock(string dock) => new CadCommandLinePlace(dock, Left, BottomGap, Width);

        private static double NotNegative(double value) => value > 0.0 && !double.IsInfinity(value) ? value : 0.0;
    }
}
