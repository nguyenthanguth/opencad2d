namespace OpenCAD2D
{
    /// <summary>
    /// What the settings keep of one palette beside its place and size: whether it floats or which side it is docked at, the
    /// side it had last, where it stands among those of its side, its share of their height and whether it may dock. It is not
    /// changed once made: a change is a new one in its place.
    /// </summary>
    internal sealed class CadPaletteState
    {
        /// <summary>The dock of a floating palette.</summary>
        internal const string Float = "Float";

        /// <summary>The dock of a palette left of the drawing.</summary>
        internal const string Left = "Left";

        /// <summary>The dock of a palette right of the drawing.</summary>
        internal const string Right = "Right";

        internal CadPaletteState(string dock, string side, int order, double share, bool allowDocking)
        {
            Dock = dock == Left || dock == Right ? dock : Float;
            Side =
                Dock != Float ? Dock
                : side == Left ? Left
                : Right;
            Order = order < 0 ? 0 : order;
            Share = share > 0.0 && !double.IsInfinity(share) ? share : 1.0;
            AllowDocking = allowDocking;
        }

        /// <summary>Gets Float, Left or Right.</summary>
        internal string Dock { get; }

        /// <summary>Gets the side the palette is docked at, or had last where it floats: Left or Right.</summary>
        internal string Side { get; }

        /// <summary>Gets where the palette stands among those docked at its side, the least at the top.</summary>
        internal int Order { get; }

        /// <summary>Gets the palette's share of the height of its side, against the shares of the others there.</summary>
        internal double Share { get; }

        /// <summary>Gets whether the palette may dock.</summary>
        internal bool AllowDocking { get; }

        internal bool IsFloating => Dock == Float;

        internal CadPaletteState WithDock(string dock, int order) =>
            new CadPaletteState(dock, Side, order, Share, AllowDocking);

        internal CadPaletteState WithShare(double share) => new CadPaletteState(Dock, Side, Order, share, AllowDocking);

        internal CadPaletteState WithAllowDocking(bool allow) => new CadPaletteState(Dock, Side, Order, Share, allow);
    }
}
