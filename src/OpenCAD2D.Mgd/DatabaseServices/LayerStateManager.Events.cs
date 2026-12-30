using System;
using OpenCAD2D.ApplicationServices;

namespace OpenCAD2D.DatabaseServices
{
    // The events of a drawing's layer states, held by the drawing: every manager of it is told alike.
    internal sealed class LayerStateEvents
    {
        internal readonly EventList LayerStateCreated = new EventList();
        internal readonly EventList LayerStateToBeRenamed = new EventList();
        internal readonly EventList LayerStateRenamed = new EventList();
        internal readonly EventList LayerStateToBeRestored = new EventList();
        internal readonly EventList LayerStateRestored = new EventList();
        internal readonly EventList LayerStateToBeDeleted = new EventList();
        internal readonly EventList LayerStateDeleted = new EventList();
        internal readonly EventList LayerStateCompareFailed = new EventList();
        internal readonly EventList AbortLayerStateDelete = new EventList();
        internal readonly EventList AbortLayerStateRename = new EventList();
        internal readonly EventList AbortLayerStateRestore = new EventList();
    }

    public sealed partial class LayerStateManager
    {
        /// <summary>Raised once a layer state is saved or imported anew.</summary>
        public event LayerStateEventHandler LayerStateCreated
        {
            add
            {
                _database.States.LayerStateCreated.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateCreated.Remove(value);
        }

        /// <summary>Raised before a layer state is given another name.</summary>
        public event LayerStateRenameEventHandler LayerStateToBeRenamed
        {
            add
            {
                _database.States.LayerStateToBeRenamed.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateToBeRenamed.Remove(value);
        }

        /// <summary>Raised once it has it.</summary>
        public event LayerStateRenameEventHandler LayerStateRenamed
        {
            add
            {
                _database.States.LayerStateRenamed.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateRenamed.Remove(value);
        }

        /// <summary>Raised before a layer state is restored.</summary>
        public event LayerStateEventHandler LayerStateToBeRestored
        {
            add
            {
                _database.States.LayerStateToBeRestored.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateToBeRestored.Remove(value);
        }

        /// <summary>Raised once it is restored.</summary>
        public event LayerStateEventHandler LayerStateRestored
        {
            add
            {
                _database.States.LayerStateRestored.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateRestored.Remove(value);
        }

        /// <summary>Raised before a layer state is deleted.</summary>
        public event LayerStateEventHandler LayerStateToBeDeleted
        {
            add
            {
                _database.States.LayerStateToBeDeleted.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateToBeDeleted.Remove(value);
        }

        /// <summary>Raised once it is gone.</summary>
        public event LayerStateDeletedEventHandler LayerStateDeleted
        {
            add
            {
                _database.States.LayerStateDeleted.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateDeleted.Remove(value);
        }

        /// <summary>Never raised.</summary>
        public event LayerStateEventHandler LayerStateCompareFailed
        {
            add
            {
                _database.States.LayerStateCompareFailed.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.LayerStateCompareFailed.Remove(value);
        }

        /// <summary>Raised where the edit that deleted a state is taken back before it ends.</summary>
        public event LayerStateEventHandler AbortLayerStateDelete
        {
            add
            {
                _database.States.AbortLayerStateDelete.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.AbortLayerStateDelete.Remove(value);
        }

        /// <summary>Raised where the edit that renamed a state is taken back before it ends.</summary>
        public event LayerStateRenameEventHandler AbortLayerStateRename
        {
            add
            {
                _database.States.AbortLayerStateRename.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.AbortLayerStateRename.Remove(value);
        }

        /// <summary>Raised where the edit that restored a state is taken back before it ends.</summary>
        public event LayerStateEventHandler AbortLayerStateRestore
        {
            add
            {
                _database.States.AbortLayerStateRestore.Add(value);
                StateWatch.Watch(_database);
            }
            remove => _database.States.AbortLayerStateRestore.Remove(value);
        }

        internal static void Tell(CadNotice kind, LayerStateManager sender, CadNoticeEventArgs e, bool aborted)
        {
            Database database = sender._database;
            LayerStateEvents states = database.States;
            ObjectId id = string.IsNullOrEmpty(e.Handle)
                ? ObjectId.Null
                : new ObjectId(database, System.Convert.ToUInt64(e.Handle, 16));
            Action<EventList> named = list =>
                list.Invoke(h => ((LayerStateEventHandler)h)(sender, new LayerStateEventArgs(id, e.Name)));
            Action<EventList> renamed = list =>
                list.Invoke(h =>
                    ((LayerStateRenameEventHandler)h)(sender, new LayerStateRenameEventArgs(e.Name, e.NewName))
                );

            switch (kind)
            {
                case CadNotice.StateCreated:
                    if (!aborted)
                    {
                        named(states.LayerStateCreated);
                    }

                    break;
                case CadNotice.StateToBeRenamed:
                    renamed(states.LayerStateToBeRenamed);
                    break;
                case CadNotice.StateRenamed:
                    renamed(aborted ? states.AbortLayerStateRename : states.LayerStateRenamed);
                    break;
                case CadNotice.StateToBeRestored:
                    named(states.LayerStateToBeRestored);
                    break;
                case CadNotice.StateRestored:
                    named(aborted ? states.AbortLayerStateRestore : states.LayerStateRestored);
                    break;
                case CadNotice.StateToBeDeleted:
                    named(states.LayerStateToBeDeleted);
                    break;
                case CadNotice.StateDeleted:
                    if (aborted)
                    {
                        named(states.AbortLayerStateDelete);
                    }
                    else
                    {
                        states.LayerStateDeleted.Invoke(h =>
                            ((LayerStateDeletedEventHandler)h)(sender, new LayerStateDeletedEventArgs(e.Name))
                        );
                    }

                    break;
            }
        }
    }
}
