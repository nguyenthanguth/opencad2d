using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>
    /// Draws objects otherwise than they draw themselves, as AutoCAD's <c>DrawableOverrule</c>: a pipe along a polyline,
    /// a text hidden, a line red by its extended data. What it draws is looked at, plotted and put in pictures; picking,
    /// snaps and extents stay the object's own. Each base method goes to the overrule added after this one, the last one's
    /// to the object.
    /// </summary>
    public abstract class DrawableOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected DrawableOverrule() { }

        /// <summary>
        /// Draws an object. The base draws the object's own drawing, in the look the traits have when it is called.
        /// </summary>
        /// <param name="drawable">The object, open for read.</param>
        /// <param name="wd">What it draws with.</param>
        /// <returns>False where <see cref="ViewportDraw"/> is to be asked too.</returns>
        public virtual bool WorldDraw(Drawable drawable, WorldDraw wd)
        {
            if (wd is ShapeWorldDraw { Chain: { } chain } && chain.Next(drawable) is DrawableOverrule next)
            {
                chain.Enter();

                try
                {
                    return next.WorldDraw(drawable, wd);
                }
                finally
                {
                    chain.Leave();
                }
            }

            drawable.WorldDraw(wd);
            return true;
        }

        /// <summary>Draws what depends on the view, after <see cref="WorldDraw"/> returned false.</summary>
        /// <param name="drawable">The object.</param>
        /// <param name="vd">What it draws with.</param>
        public virtual void ViewportDraw(Drawable drawable, ViewportDraw vd)
        {
            if (vd is ShapeViewportDraw { Chain: { } chain } && chain.Next(drawable) is DrawableOverrule next)
            {
                chain.Enter();

                try
                {
                    next.ViewportDraw(drawable, vd);
                }
                finally
                {
                    chain.Leave();
                }

                return;
            }

            drawable.ViewportDraw(vd);
        }

        /// <summary>
        /// Sets the look an object is drawn in before <see cref="WorldDraw"/>. The base sets nothing and returns 1 for an
        /// entity.
        /// </summary>
        /// <param name="drawable">The object.</param>
        /// <param name="traits">The object's own look, to be changed.</param>
        /// <returns>The flags of <c>DrawableAttributes</c>.</returns>
        public virtual int SetAttributes(Drawable drawable, DrawableTraits traits)
        {
            if (traits is ShapeTraits { Chain: { } chain } && chain.Next(drawable) is DrawableOverrule next)
            {
                chain.Enter();

                try
                {
                    return next.SetAttributes(drawable, traits);
                }
                finally
                {
                    chain.Leave();
                }
            }

            return drawable.SetAttributes(traits);
        }

        /// <summary>Gives the flags of the object's drawing by view.</summary>
        /// <param name="drawable">The object.</param>
        /// <param name="vd">What it draws with.</param>
        /// <returns>0 from an object.</returns>
        public virtual int ViewportDrawLogicalFlags(Drawable drawable, ViewportDraw vd) =>
            drawable.ViewportDrawLogicalFlags(vd);

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }
}
