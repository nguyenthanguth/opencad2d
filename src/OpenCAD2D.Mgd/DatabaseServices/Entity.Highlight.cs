namespace OpenCAD2D.DatabaseServices
{
    // Highlighting, which is of the screen alone.
    public abstract partial class Entity
    {
        /// <summary>
        /// Highlights the entity on the screen, in the colour of the selection, until <see cref="Unhighlight()"/>, REDRAW or
        /// REGEN. An entity in no drawing on the screen, or inside a block, shows nothing.
        /// </summary>
        public void Highlight() => Highlighted(true);

        /// <summary>Takes the highlight of the entity away.</summary>
        public void Unhighlight() => Highlighted(false);

        internal void Highlighted(bool on)
        {
            if (Home?.Document is CadDocument drawing)
            {
                Home.OnOwner(() => HostApplicationServices.SessionFor(drawing)?.Highlight(Handle.ToString(), on));
            }
        }
    }
}
