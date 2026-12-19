using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// The display lists of model space made for plotting, kept while the pages of one PDF are drawn: the plot of every layout
    /// shows model space through its viewports, and a list made for plotting is the same whichever page asks for it, so the
    /// first page makes it and the pages after it take it (a PDF of 4 layouts of a drawing that takes 12.9 s to draw took
    /// 49.3 s with plot transparency on, 26.1 s with it off, the model made again for each page).
    /// </summary>
    internal sealed class CadPlotModels
    {
        private readonly List<Entry> _entries = new List<Entry>();

        private sealed class Entry
        {
            public CadDocument Document;
            public bool ResolveAlpha;
            public DisplayList2 Model;
        }

        /// <summary>Gives the list of model space made for a document, as <see cref="CadDocument.GetPlotDisplay"/> makes it with the same transparency; null where none was kept.</summary>
        /// <param name="document">The document.</param>
        /// <param name="resolveAlpha">Whether the list resolves the transparency of every entity, layer and reference.</param>
        internal DisplayList2 Find(CadDocument document, bool resolveAlpha)
        {
            foreach (Entry entry in _entries)
            {
                if (ReferenceEquals(entry.Document, document) && entry.ResolveAlpha == resolveAlpha)
                {
                    return entry.Model;
                }
            }

            return null;
        }

        /// <summary>Keeps the list of model space made for a document.</summary>
        /// <param name="document">The document.</param>
        /// <param name="resolveAlpha">Whether the list resolves the transparency of every entity, layer and reference.</param>
        /// <param name="model">The list.</param>
        internal void Keep(CadDocument document, bool resolveAlpha, DisplayList2 model) =>
            _entries.Add(
                new Entry
                {
                    Document = document,
                    ResolveAlpha = resolveAlpha,
                    Model = model,
                }
            );
    }
}
