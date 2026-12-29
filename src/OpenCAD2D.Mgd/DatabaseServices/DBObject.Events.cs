using System;
using OpenCAD2D.ApplicationServices;

namespace OpenCAD2D.DatabaseServices
{
    // The events of one object. A handler belongs to the object of the drawing, so it stays when the wrapper it was added
    // through is closed (AutoCAD 2021, measured); those of an object in no drawing go with the wrapper until it is added.
    public abstract partial class DBObject
    {
        private ObjectListeners _detached;

        private ObjectListeners Listening => Home?.ListenersOf(Number) ?? (_detached ??= new ObjectListeners());

        private ObjectListeners Heard => Home?.Listeners(Number) ?? _detached;

        /// <summary>Gets whether U or REDO is being told of.</summary>
        public bool IsUndoing => Home?.IsUndoing ?? false;

        /// <summary>Gets whether the events of the object are running.</summary>
        public bool IsNotifying => Home?.IsNotifying(Number) ?? false;

        /// <summary>Raised before the object is first written.</summary>
        public event EventHandler OpenedForModify
        {
            add => Listening.OpenedForModify.Add(value);
            remove => Heard?.OpenedForModify.Remove(value);
        }

        /// <summary>Raised once a change of the object is made.</summary>
        public event EventHandler Modified
        {
            add => Listening.Modified.Add(value);
            remove => Heard?.Modified.Remove(value);
        }

        /// <summary>Raised once the object is erased, or brought back.</summary>
        public event ObjectErasedEventHandler Erased
        {
            add => Listening.Erased.Add(value);
            remove => Heard?.Erased.Remove(value);
        }

        /// <summary>Raised as U takes back a change of the object.</summary>
        public event EventHandler ModifyUndone
        {
            add => Listening.ModifyUndone.Add(value);
            remove => Heard?.ModifyUndone.Remove(value);
        }

        /// <summary>Raised as U or an abort takes back the adding of the object.</summary>
        public event EventHandler Unappended
        {
            add => Listening.Unappended.Add(value);
            remove => Heard?.Unappended.Remove(value);
        }

        /// <summary>Raised as REDO adds the object again.</summary>
        public event EventHandler Reappended
        {
            add => Listening.Reappended.Add(value);
            remove => Heard?.Reappended.Remove(value);
        }

        /// <summary>Raised where an abort takes back what was written into the object.</summary>
        public event EventHandler Cancelled
        {
            add => Listening.Cancelled.Add(value);
            remove => Heard?.Cancelled.Remove(value);
        }

        /// <summary>Raised last, once a change of the object is told.</summary>
        public event ObjectClosedEventHandler ObjectClosed
        {
            add => Listening.ObjectClosed.Add(value);
            remove => Heard?.ObjectClosed.Remove(value);
        }

        /// <summary>Raised as the drawing of the object goes.</summary>
        public event EventHandler Goodbye
        {
            add => Listening.Goodbye.Add(value);
            remove => Heard?.Goodbye.Remove(value);
        }

        // Told before the first write after the object was opened for write, as AutoCAD 2021 tells it once an open.
        private void TellOpening()
        {
            if (!_toldOpening && Home != null)
            {
                _toldOpening = true;
                Home.Opening(Number, false);
            }
        }
    }
}
