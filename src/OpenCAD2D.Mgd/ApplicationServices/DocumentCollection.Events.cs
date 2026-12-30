using System;

namespace OpenCAD2D.ApplicationServices
{
    public sealed partial class DocumentCollection
    {
        private readonly EventList _created = new EventList();
        private readonly EventList _activated = new EventList();
        private readonly EventList _becameCurrent = new EventList();
        private readonly EventList _toBeActivated = new EventList();
        private readonly EventList _toBeDeactivated = new EventList();
        private readonly EventList _toBeDestroyed = new EventList();
        private readonly EventList _destroyed = new EventList();
        private readonly EventList _activationChanged = new EventList();

        // The window's drawings heard, so that they are heard once.
        private CadDocuments _heard;

        private bool _activationEnabled = true;

        private void Add(EventList list, Delegate handler)
        {
            list.Add(handler);
            Hook(Source);
        }

        internal void Listen() => Hook(Source);

        // The window gives its drawings before it loads a plugin, so a handler added in Initialize hears them.
        internal void Hook(CadDocuments documents)
        {
            if (documents == null || ReferenceEquals(documents, _heard))
            {
                return;
            }

            _heard = documents;
            documents.DocumentCreated += (s, e) => Tell(_created, documents, e.Document);
            documents.DocumentActivated += (s, e) =>
            {
                // Before any handler of a tool: it finds the drawing now shown.
                DatabaseServices.HostApplicationServices.Arrived();
                Tell(_activated, documents, e.Document);
                Tell(_becameCurrent, documents, e.Document);
            };
            documents.DocumentToBeActivated += (s, e) => Tell(_toBeActivated, documents, e.Document);
            documents.DocumentToBeDeactivated += (s, e) => Tell(_toBeDeactivated, documents, e.Document);
            documents.DocumentToBeDestroyed += (s, e) => Tell(_toBeDestroyed, documents, e.Document);
            documents.DocumentDestroyed += (s, e) =>
                _destroyed.Invoke(h =>
                    ((DocumentDestroyedEventHandler)h)(this, new DocumentDestroyedEventArgs(e.FileName))
                );
        }

        private void Tell(EventList list, CadDocuments documents, CadDocument document)
        {
            if (list.IsEmpty)
            {
                return;
            }

            var args = new DocumentCollectionEventArgs(Of(documents, document));
            list.Invoke(h => ((DocumentCollectionEventHandler)h)(this, args));
        }

        /// <summary>Gets or sets whether another drawing may be shown: false holds the one shown, a click included.</summary>
        public bool DocumentActivationEnabled
        {
            get => _activationEnabled;
            set
            {
                if (value == _activationEnabled)
                {
                    return;
                }

                _activationEnabled = value;
                CadDocuments documents = Source;

                if (documents != null)
                {
                    documents.IsActivationLocked = !value;
                }

                var args = new DocumentActivationChangedEventArgs(value);
                _activationChanged.Invoke(h => ((DocumentActivationChangedEventHandler)h)(this, args));
            }
        }

        /// <summary>Raised as a drawing is opened or made new.</summary>
        public event DocumentCollectionEventHandler DocumentCreated
        {
            add => Add(_created, value);
            remove => _created.Remove(value);
        }

        /// <summary>Raised once another drawing is shown.</summary>
        public event DocumentCollectionEventHandler DocumentActivated
        {
            add => Add(_activated, value);
            remove => _activated.Remove(value);
        }

        /// <summary>Raised once another drawing is the one commands work in, as <see cref="DocumentActivated"/>.</summary>
        public event DocumentCollectionEventHandler DocumentBecameCurrent
        {
            add => Add(_becameCurrent, value);
            remove => _becameCurrent.Remove(value);
        }

        /// <summary>Raised before a drawing is shown.</summary>
        public event DocumentCollectionEventHandler DocumentToBeActivated
        {
            add => Add(_toBeActivated, value);
            remove => _toBeActivated.Remove(value);
        }

        /// <summary>Raised before the drawing shown stops being.</summary>
        public event DocumentCollectionEventHandler DocumentToBeDeactivated
        {
            add => Add(_toBeDeactivated, value);
            remove => _toBeDeactivated.Remove(value);
        }

        /// <summary>Raised as a drawing is about to be closed, still whole.</summary>
        public event DocumentCollectionEventHandler DocumentToBeDestroyed
        {
            add => Add(_toBeDestroyed, value);
            remove => _toBeDestroyed.Remove(value);
        }

        /// <summary>Raised once a drawing is closed.</summary>
        public event DocumentDestroyedEventHandler DocumentDestroyed
        {
            add => Add(_destroyed, value);
            remove => _destroyed.Remove(value);
        }

        /// <summary>Raised as <see cref="DocumentActivationEnabled"/> changes.</summary>
        public event DocumentActivationChangedEventHandler DocumentActivationChanged
        {
            add => _activationChanged.Add(value);
            remove => _activationChanged.Remove(value);
        }
    }
}
