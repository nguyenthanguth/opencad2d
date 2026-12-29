using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>What can be drawn, as AutoCAD's <c>Drawable</c>: what every object of a drawing derives from.</summary>
    public abstract class Drawable : RXObject
    {
        private protected Drawable()
            : base(true) { }

        /// <summary>Gets the box the object fills in world coordinates; null where it has none.</summary>
        public virtual Extents3d? Bounds => null;

        /// <summary>Gets the id of the object; <see cref="ObjectId.Null"/> where it is in no drawing.</summary>
        public virtual ObjectId Id => ObjectId.Null;

        /// <summary>Gets whether the object is one a drawing keeps.</summary>
        public virtual bool IsPersistent => false;
    }
}
