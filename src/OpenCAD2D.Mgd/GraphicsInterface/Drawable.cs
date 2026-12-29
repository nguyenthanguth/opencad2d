using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>What can be drawn, as AutoCAD's <c>Drawable</c>: what every object of a drawing derives from.</summary>
    public abstract class Drawable : RXObject
    {
        private protected Drawable()
            : base(true) { }

        /// <summary>
        /// Makes a drawable of a tool's own, to be shown as a transient. AutoCAD 2021 refuses
        /// <c>IntPtr.Zero</c> with an <c>InvalidOperationException</c>, so no tool makes one there; here it is taken.
        /// </summary>
        /// <param name="unmanagedPointer">Not used: give <c>IntPtr.Zero</c>.</param>
        /// <param name="autoDelete">Whether disposing takes it away.</param>
        protected Drawable(IntPtr unmanagedPointer, bool autoDelete)
            : base(autoDelete) { }

        /// <summary>Gets the box the object fills in world coordinates; null where it has none.</summary>
        public virtual Extents3d? Bounds => null;

        /// <summary>Gets the id of the object; <see cref="ObjectId.Null"/> where it is in no drawing.</summary>
        public virtual ObjectId Id => ObjectId.Null;

        /// <summary>Gets whether the object is one a drawing keeps.</summary>
        public virtual bool IsPersistent => false;

        /// <summary>Gets the kind of drawable; geometry.</summary>
        public DrawableType DrawableType => DrawableType.Geometry;

        /// <summary>Sets the look the object is drawn in.</summary>
        /// <param name="traits">The look.</param>
        /// <returns>The flags of <c>DrawableAttributes</c>.</returns>
        public int SetAttributes(DrawableTraits traits) => SubSetAttributes(traits);

        /// <summary>Draws the object with what draws in world coordinates.</summary>
        /// <param name="wd">What draws.</param>
        /// <returns>False where <see cref="ViewportDraw"/> is to be asked too.</returns>
        public bool WorldDraw(WorldDraw wd) => SubWorldDraw(wd);

        /// <summary>Draws what of the object depends on the view.</summary>
        /// <param name="vd">What draws.</param>
        public void ViewportDraw(ViewportDraw vd) => SubViewportDraw(vd);

        /// <summary>Gives the flags of the drawing by view.</summary>
        /// <param name="vd">What draws.</param>
        /// <returns>The flags.</returns>
        public int ViewportDrawLogicalFlags(ViewportDraw vd) => SubViewportDrawLogicalFlags(vd);

        /// <summary>Sets the look the object is drawn in.</summary>
        /// <param name="traits">The look.</param>
        /// <returns>The flags of <c>DrawableAttributes</c>.</returns>
        protected abstract int SubSetAttributes(DrawableTraits traits);

        /// <summary>Draws the object in world coordinates.</summary>
        /// <param name="wd">What draws.</param>
        /// <returns>False where <see cref="SubViewportDraw"/> is to be asked too.</returns>
        protected abstract bool SubWorldDraw(WorldDraw wd);

        /// <summary>Draws what of the object depends on the view.</summary>
        /// <param name="vd">What draws.</param>
        protected abstract void SubViewportDraw(ViewportDraw vd);

        /// <summary>Gives the flags of the drawing by view.</summary>
        /// <param name="vd">What draws.</param>
        /// <returns>The flags.</returns>
        protected abstract int SubViewportDrawLogicalFlags(ViewportDraw vd);
    }
}
