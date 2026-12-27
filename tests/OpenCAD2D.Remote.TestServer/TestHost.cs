using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote.TestServer
{
    /// <summary>
    /// Runs the work on the thread that calls it, one piece at a time, under a gate: the server has no window thread to hand
    /// work to, and the gate stands for it, so that what the console does to a drawing waits for the piece the server is in.
    /// </summary>
    internal sealed class InlineDispatcher : ICadRemoteDispatcher
    {
        private readonly object _gate;

        public InlineDispatcher(object gate)
        {
            _gate = gate;
        }

        public void Invoke(Action action)
        {
            lock (_gate)
            {
                action();
            }
        }
    }

    /// <summary>
    /// An app with no window and no drawing to begin with: the drawings that are made or opened, the one that is active, and
    /// a command session for each, as the window's view model would keep them.
    /// </summary>
    internal sealed class TestHost : ICadRemoteHost, ICadRemoteOutput
    {
        private readonly List<CadDocument> _documents = new List<CadDocument>();
        private readonly Dictionary<CadDocument, CadCommandSession> _sessions =
            new Dictionary<CadDocument, CadCommandSession>();
        private readonly CadLiveOutput _output;
        private int _newCount;

        public TestHost()
        {
            _output = new CadLiveOutput(SessionOf);
        }

        public string Title => "OpenCAD2D (test server)";

        public IReadOnlyList<CadDocument> Documents => _documents;

        public CadDocument ActiveDocument { get; private set; }

        /// <summary>Shows no drawing, as the app does with its Start tab in front: the drawings stay open.</summary>
        public void ShowStart() => ActiveDocument = null;

        public CadDocument Open(string path)
        {
            CadDocument open = _documents.FirstOrDefault(d =>
                d.HasFile && string.Equals(d.FileName, path, StringComparison.OrdinalIgnoreCase)
            );

            if (open != null)
            {
                ActiveDocument = open;
                return open;
            }

            try
            {
                return Add(CadDocument.Open(path));
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("Cannot open " + path + ": " + ex.Message);
            }
        }

        /// <summary>Makes <c>Drawing&lt;n&gt;.dxf</c> from an empty database; the template is ignored.</summary>
        public CadDocument New(string template) =>
            Add(CadDocument.From(new DxfDatabase("AC1027"), "Drawing" + (++_newCount) + ".dxf"));

        public void Activate(CadDocument document) => ActiveDocument = document;

        public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
            _output.RenderPng(document, request);

        public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) =>
            _output.WriteSvg(document, path, request);

        public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request) =>
            _output.PlotPdf(document, path, request);

        public IReadOnlyList<CadPlotPage> PublishPdf(
            CadDocument document,
            string path,
            IReadOnlyList<CadRemotePlotRequest> sheets
        ) => _output.PublishPdf(document, path, sheets);

        public CadCommandSession SessionOf(CadDocument document) => _sessions[document];

        /// <summary>
        /// Gives the session of every drawing, now and later, a view of a canvas of this size in pixels, 10 units high about the
        /// origin as the console's own starts: the drawings are then shown in a window of that size, as in the app.
        /// </summary>
        public void ShowInWindow(double width, double height)
        {
            _windowWidth = width;
            _windowHeight = height;
            _hasWindow = true;

            foreach (CadCommandSession session in _sessions.Values)
            {
                GiveView(session);
            }
        }

        private double _windowWidth;
        private double _windowHeight;
        private bool _hasWindow;

        private void GiveView(CadCommandSession session)
        {
            if (_hasWindow)
            {
                session.View = new CadView(_windowWidth, _windowHeight);
                session.View.ZoomToHeight(0.0, 0.0, 10.0);
            }
        }

        public void Type(CadDocument document, string line) => _sessions[document].FeedLine(line);

        /// <summary>Gets or sets whether a save shows another drawing, as a user does who clicks its tab while a large one is written.</summary>
        public bool SwitchOnSave { get; set; }

        public void Save(CadDocument document)
        {
            document.Save();

            if (SwitchOnSave)
            {
                ActiveDocument = _documents.FirstOrDefault(d => !ReferenceEquals(d, document));
            }
        }

        public void SaveAs(CadDocument document, string path, string version) => document.SaveAs(path, version, null);

        public void Close(CadDocument document)
        {
            _documents.Remove(document);
            _sessions.Remove(document);

            if (ReferenceEquals(ActiveDocument, document))
            {
                ActiveDocument = _documents.LastOrDefault();
            }
        }

        private CadDocument Add(CadDocument document)
        {
            // The app sets a drawing up on opening it, with the fonts and the measure of its canvas; a server that did not would
            // measure the words of its drawings another way than the app does.
            CadRender.Prepare(document);
            _documents.Add(document);
            _sessions[document] = new CadCommandSession(document) { PickAperture = 1.0 };
            GiveView(_sessions[document]);
            ActiveDocument = document;
            return document;
        }
    }
}
