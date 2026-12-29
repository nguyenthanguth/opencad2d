using OpenCAD2D.GraphicsInterface;

namespace OpenCAD2D.DatabaseServices
{
    // How an object draws itself where it is asked to: an entity by its own drawing, another object not at all.
    public partial class DBObject
    {
        /// <inheritdoc/>
        protected override int SubSetAttributes(DrawableTraits traits) =>
            this is Entity ? (int)DrawableAttributes.IsAnEntity : (int)DrawableAttributes.None;

        /// <inheritdoc/>
        protected override bool SubWorldDraw(WorldDraw wd)
        {
            System.ArgumentNullException.ThrowIfNull(wd);

            if (this is Entity)
            {
                wd.Geometry.Draw(this);
            }

            return true;
        }

        /// <inheritdoc/>
        protected override void SubViewportDraw(ViewportDraw vd) { }

        /// <inheritdoc/>
        protected override int SubViewportDrawLogicalFlags(ViewportDraw vd) => 0;
    }
}
