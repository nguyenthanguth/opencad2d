using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    // What joins the tools' library (OpenCAD2D.Mgd) to the writers of the window, which it does not reference.

    /// <summary>
    /// A PDF a tool plots page by page: each page is drawn as it is added, so that what the tool changes afterwards shows on
    /// the pages after it alone, and the file is written when the document ends.
    /// </summary>
    internal interface ICadPlotPages : IDisposable
    {
        /// <summary>Draws the next page; <paramref name="more"/> says whether other pages may follow the first.</summary>
        void Add(CadDocument document, CadPlotJob page, bool more);

        /// <summary>Writes the file of the pages added, replacing a file of the name in one piece.</summary>
        void Write(string path);
    }

    /// <summary>The payload of the request PLOTOUTPUT: the window sets <see cref="Pages"/>.</summary>
    internal sealed class CadPlotOutputRequest
    {
        internal ICadPlotPages Pages { get; set; }
    }

    /// <summary>
    /// The payload of the request PLOTPREVIEW: the window shows its preview of the page and sets <see cref="Plot"/> where the
    /// user asked for the plot.
    /// </summary>
    internal sealed class CadPlotPreviewRequest
    {
        internal CadPlotPreviewRequest(CadPlotJob page) => Page = page;

        internal CadPlotJob Page { get; }

        internal bool Plot { get; set; }
    }

    /// <summary>What is told of the plots the app itself makes: PLOT, -PLOT, PREVIEW's Plot, EXPORTPDF and PUBLISH.</summary>
    internal interface ICadPlotListener
    {
        void BeginPlot();

        void BeginDocument(CadDocument document, CadPlotJob first, string file);

        void BeginPage(CadDocument document, CadPlotJob page, bool last);

        void EndPage();

        void EndDocument(bool cancelled);

        void EndPlot(bool cancelled);
    }

    /// <summary>Tells the plots the app makes to the one listener, that of the tools' library.</summary>
    internal static class CadPlotListening
    {
        [ThreadStatic]
        private static int _quiet;

        /// <summary>Gets or sets who is told; null while no tool's library is there.</summary>
        internal static ICadPlotListener Listener { get; set; }

        /// <summary>Lets the writers be called with nothing told, for a plot whose events its caller raises itself.</summary>
        internal static IDisposable Quiet() => new Silence();

        /// <summary>
        /// Begins the telling of one file of one or several pages; null where nobody listens. <see cref="Told.Page"/> is
        /// called before each page is drawn and <see cref="Told.Dispose"/> once the file is written or given up.
        /// </summary>
        internal static Told File(IReadOnlyList<CadDocument> documents, IReadOnlyList<CadPlotJob> pages, string path)
        {
            ICadPlotListener listener = _quiet > 0 ? null : Listener;

            if (listener == null)
            {
                return null;
            }

            listener.BeginPlot();
            listener.BeginDocument(documents[0], pages[0], path);
            return new Told(listener, documents, pages);
        }

        internal sealed class Told : IDisposable
        {
            private readonly ICadPlotListener _listener;
            private readonly IReadOnlyList<CadDocument> _documents;
            private readonly IReadOnlyList<CadPlotJob> _pages;
            private bool _open;

            internal Told(
                ICadPlotListener listener,
                IReadOnlyList<CadDocument> documents,
                IReadOnlyList<CadPlotJob> pages
            )
            {
                _listener = listener;
                _documents = documents;
                _pages = pages;
            }

            /// <summary>Gets or sets whether the file was written: else the plot is told as cancelled.</summary>
            internal bool Written { get; set; }

            internal void Page(int index)
            {
                End();
                _listener.BeginPage(_documents[index], _pages[index], index == _pages.Count - 1);
                _open = true;
            }

            private void End()
            {
                if (_open)
                {
                    _open = false;
                    _listener.EndPage();
                }
            }

            public void Dispose()
            {
                End();
                _listener.EndDocument(!Written);
                _listener.EndPlot(!Written);
            }
        }

        private sealed class Silence : IDisposable
        {
            internal Silence() => _quiet++;

            public void Dispose() => _quiet--;
        }
    }
}
