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

    /// <summary>
    /// The payload of the request PUBLISHTOOL: the window publishes the list of a tool's sheets with no dialog but the file's
    /// name, where <see cref="AskName"/> asks for it.
    /// </summary>
    internal sealed class CadToolPublishRequest
    {
        internal CadToolPublishRequest(CadPublishList list, bool askName)
        {
            List = list;
            AskName = askName;
        }

        internal CadPublishList List { get; }

        internal bool AskName { get; }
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

        /// <summary>A publish of a list begins, its steps planned.</summary>
        void BeginPublish(CadPublishList list, IReadOnlyList<CadPublishStep> steps);

        /// <summary>The publish is over: the files written, and whether it was cancelled or wrote nothing.</summary>
        void EndPublish(IReadOnlyList<string> files, bool failed);
    }

    /// <summary>Tells the plots the app makes to the one listener, that of the tools' library.</summary>
    internal static class CadPlotListening
    {
        [ThreadStatic]
        private static int _quiet;

        // The way back to the window's thread, for a publish that runs on a thread of its own.
        [ThreadStatic]
        private static Action<Action> _post;

        /// <summary>Gets or sets who is told; null while no tool's library is there.</summary>
        internal static ICadPlotListener Listener { get; set; }

        /// <summary>Lets the writers be called with nothing told, for a plot whose events its caller raises itself.</summary>
        internal static IDisposable Quiet() => new Silence();

        /// <summary>
        /// Has all that this thread plots told through <paramref name="post"/>, which runs what it is given on the window's
        /// thread and returns once it has run: a tool's handler runs there and no other.
        /// </summary>
        internal static IDisposable Posting(Action<Action> post)
        {
            _post = post;
            return new Unposting();
        }

        private static ICadPlotListener Heard =>
            _quiet > 0 || Listener == null ? null
            : _post == null ? Listener
            : new Posted(Listener, _post);

        /// <summary>Begins the telling of a publish; null where nobody listens.</summary>
        internal static Publishing Publish(CadPublishList list, IReadOnlyList<CadPublishStep> steps)
        {
            ICadPlotListener listener = Heard;
            listener?.BeginPublish(list, steps);
            return listener == null ? null : new Publishing(listener);
        }

        /// <summary>
        /// Begins the telling of one file of one or several pages; null where nobody listens. <see cref="Told.Page"/> is
        /// called before each page is drawn and <see cref="Told.Dispose"/> once the file is written or given up.
        /// </summary>
        internal static Told File(IReadOnlyList<CadDocument> documents, IReadOnlyList<CadPlotJob> pages, string path)
        {
            ICadPlotListener listener = Heard;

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

            /// <summary>Tells that the page drawn last is over, before the next one is asked about.</summary>
            internal void End()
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

        /// <summary>A publish told: <see cref="Files"/> set says it ran to its end.</summary>
        internal sealed class Publishing : IDisposable
        {
            private readonly ICadPlotListener _listener;

            internal Publishing(ICadPlotListener listener) => _listener = listener;

            /// <summary>Gets or sets the files written; null while the publish is not through.</summary>
            internal IReadOnlyList<string> Files { get; set; }

            /// <summary>Gets or sets whether it published nothing.</summary>
            internal bool Failed { get; set; }

            public void Dispose() => _listener.EndPublish(Files ?? new string[0], Failed || Files == null);
        }

        private sealed class Posted : ICadPlotListener
        {
            private readonly ICadPlotListener _to;
            private readonly Action<Action> _post;

            internal Posted(ICadPlotListener to, Action<Action> post)
            {
                _to = to;
                _post = post;
            }

            public void BeginPlot() => _post(_to.BeginPlot);

            public void BeginDocument(CadDocument document, CadPlotJob first, string file) =>
                _post(() => _to.BeginDocument(document, first, file));

            public void BeginPage(CadDocument document, CadPlotJob page, bool last) =>
                _post(() => _to.BeginPage(document, page, last));

            public void EndPage() => _post(_to.EndPage);

            public void EndDocument(bool cancelled) => _post(() => _to.EndDocument(cancelled));

            public void EndPlot(bool cancelled) => _post(() => _to.EndPlot(cancelled));

            public void BeginPublish(CadPublishList list, IReadOnlyList<CadPublishStep> steps) =>
                _post(() => _to.BeginPublish(list, steps));

            public void EndPublish(IReadOnlyList<string> files, bool failed) =>
                _post(() => _to.EndPublish(files, failed));
        }

        private sealed class Unposting : IDisposable
        {
            public void Dispose() => _post = null;
        }

        private sealed class Silence : IDisposable
        {
            internal Silence() => _quiet++;

            public void Dispose() => _quiet--;
        }
    }
}
