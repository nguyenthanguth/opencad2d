namespace OpenCAD2D
{
    /// <summary>
    /// The display list of model space made for plotting, kept while the pages of one PDF are drawn: the plot of every layout
    /// shows model space through its viewports, and a list made for plotting is the same whichever page asks for it, so the
    /// first page makes it and the pages after it take it (four pages of a layout over 100 000 lines took 0.8 to 1.0 s and
    /// 248 MB with plot transparency on, the model made again for each page, and take 0.5 s and 81 MB). One list is kept: a page
    /// of another drawing, or one plotted with another transparency, replaces it, which keeps the pages that follow one another
    /// fast and holds no more than one drawing's model space.
    /// </summary>
    internal sealed class CadPlotModels
    {
        private CadDocument _document;
        private bool _resolveAlpha;
        private DisplayList2 _model;

        /// <summary>Gives the list of model space made for a document, as <see cref="CadDocument.GetPlotDisplay"/> makes it with the same transparency; null where the list kept is of another document or another transparency.</summary>
        /// <param name="document">The document.</param>
        /// <param name="resolveAlpha">Whether the list resolves the transparency of every entity, layer and reference.</param>
        internal DisplayList2 Find(CadDocument document, bool resolveAlpha) =>
            ReferenceEquals(_document, document) && _resolveAlpha == resolveAlpha ? _model : null;

        /// <summary>Keeps the list of model space made for a document, in place of the one kept.</summary>
        /// <param name="document">The document.</param>
        /// <param name="resolveAlpha">Whether the list resolves the transparency of every entity, layer and reference.</param>
        /// <param name="model">The list.</param>
        internal void Keep(CadDocument document, bool resolveAlpha, DisplayList2 model)
        {
            _document = document;
            _resolveAlpha = resolveAlpha;
            _model = model;
        }
    }
}
