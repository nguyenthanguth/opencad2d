using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;

namespace OpenCAD2D.Wpf
{
    /// <summary>The drawings open as a plugin reaches them (<see cref="CadDocuments"/>), through the members the remote channel uses.</summary>
    public sealed partial class MainViewModel
    {
        private CadDocuments _pluginDocuments;

        // The drawing just made whose DocumentCreated waits for the activation events of its showing, which AutoCAD raises first.
        private CadDocument _createdPending;

        /// <summary>
        /// Gets the drawings of the window as a plugin's callback and a plugin's command see them: listed, opened, made, shown
        /// and closed by the same code a user's action and a Remote call run, and the events of their coming and going, which the
        /// window raises through it. One object serves every session and callback.
        /// </summary>
        internal CadDocuments PluginDocuments
        {
            get
            {
                if (_pluginDocuments == null)
                {
                    _pluginDocuments = new CadDocuments(new DocumentHost(this), null)
                    {
                        IdleWatcher = WatchIdle,
                        ReadOnlyOpener = OpenReadOnlyForRemote,
                    };
                }

                return _pluginDocuments;
            }
        }

        // How many questions about closing a drawing or the app are open: a dialog runs a message loop of its own, where the window's
        // thread goes idle, and a handler of Idle that closed or opened a drawing there would change what the question is about.
        private int _closeQuestions;

        /// <summary>Runs the closing of a drawing or the quit with <see cref="CadDocuments.Idle"/> held back from its start to its end: the questions, the Save As dialog of a drawing with no file and the save itself run message loops of their own.</summary>
        private bool Closing(Func<bool> close) => Question(close);

        /// <summary>Asks a question about closing a drawing or the app, with <see cref="CadDocuments.Idle"/> held back while its dialog is open.</summary>
        private T Question<T>(Func<T> ask)
        {
            _closeQuestions++;

            try
            {
                return ask();
            }
            finally
            {
                _closeQuestions--;
            }
        }

        /// <summary>Starts or stops raising <see cref="CadDocuments.Idle"/> each time the window's thread has nothing to do, as the first handler is added and the last is taken off.</summary>
        private void WatchIdle(bool on)
        {
            if (on)
            {
                ComponentDispatcher.ThreadIdle += OnThreadIdle;
            }
            else
            {
                ComponentDispatcher.ThreadIdle -= OnThreadIdle;
            }
        }

        private void OnThreadIdle(object sender, System.EventArgs e)
        {
            if (_closeQuestions == 0)
            {
                PluginDocuments.RaiseIdle();
            }
        }

        /// <summary>Notes that a drawing was just made and listed, so that <see cref="CadDocuments.DocumentCreated"/> is raised when it is shown, after <see cref="CadDocuments.DocumentToBeActivated"/>.</summary>
        private void NoteCreated(CadDocument document) => _createdPending = document;

        /// <summary>Raises <see cref="CadDocuments.DocumentCreated"/> for the drawing noted by <see cref="NoteCreated"/>, if it is still waiting and is <paramref name="document"/> (or any, with null).</summary>
        private void RaiseCreatedIfPending(CadDocument document)
        {
            CadDocument made = _createdPending;

            if (made != null && (document == null || ReferenceEquals(made, document)))
            {
                _createdPending = null;
                PluginDocuments.RaiseCreated(made);
            }
        }

        /// <summary>Whether a drawing is in the list: one let go of, or replaced, is not.</summary>
        private bool IsListed(CadDocument document) => _files.Values.Any(f => ReferenceEquals(f.Document, document));

        /// <summary>
        /// Raises the events before a drawing is shown: the drawing shown stops being (<see cref="CadDocuments.DocumentToBeDeactivated"/>,
        /// not for one let go of or replaced), the new one is about to be (<see cref="CadDocuments.DocumentToBeActivated"/>), and a
        /// drawing just made is created (<see cref="CadDocuments.DocumentCreated"/>), in the order AutoCAD 2021 gives them.
        /// </summary>
        private void AnnounceActivating(CadDocument old, CadDocument next)
        {
            CadDocuments documents = PluginDocuments;

            if (old != null && IsListed(old))
            {
                documents.RaiseToBeDeactivated(old);
            }

            documents.RaiseToBeActivated(next);
            RaiseCreatedIfPending(next);
        }

        private sealed class DocumentHost : ICadDocumentHost
        {
            private readonly MainViewModel _model;

            public DocumentHost(MainViewModel model)
            {
                _model = model;
            }

            public IReadOnlyList<CadDocument> Documents => _model.RemoteDocuments();

            public CadDocument ActiveDocument => _model.Document;

            public CadDocument Open(string path) => _model.OpenForRemote(path);

            public CadDocument New(string template) => _model.NewForRemote(template);

            public void Activate(CadDocument document) => _model.ShowDocument(document);

            public CadCommandSession SessionOf(CadDocument document) => _model.SessionOfDocument(document);

            public void Save(CadDocument document) => _model.SaveForRemote(document);

            public void Close(CadDocument document) => _model.CloseForRemote(document);
        }
    }
}
