using System;
using OpenCAD2D.ApplicationServices;

namespace OpenCAD2D.DatabaseServices
{
    // The events of the layouts, of every drawing shown, as AutoCAD's of its one manager.
    public partial class LayoutManager
    {
        private static readonly EventList _layoutCreated = new EventList();
        private static readonly EventList _layoutToBeRenamed = new EventList();
        private static readonly EventList _layoutRenamed = new EventList();
        private static readonly EventList _layoutToBeCopied = new EventList();
        private static readonly EventList _layoutCopied = new EventList();
        private static readonly EventList _layoutToBeRemoved = new EventList();
        private static readonly EventList _layoutRemoved = new EventList();
        private static readonly EventList _layoutSwitched = new EventList();
        private static readonly EventList _layoutsReordered = new EventList();
        private static readonly EventList _layoutsRefresh = new EventList();
        private static readonly EventList _plotStyleTableChanged = new EventList();
        private static readonly EventList _abortLayoutCopied = new EventList();
        private static readonly EventList _abortLayoutRemoved = new EventList();
        private static readonly EventList _abortLayoutRename = new EventList();

        /// <summary>Raised once a layout is made: by a tool, LAYOUT, a tab or a dialog.</summary>
        public event LayoutEventHandler LayoutCreated
        {
            add
            {
                _layoutCreated.Add(value);
                StateWatch.All();
            }
            remove => _layoutCreated.Remove(value);
        }

        /// <summary>Raised before a layout is given another name.</summary>
        public event LayoutRenamedEventHandler LayoutToBeRenamed
        {
            add
            {
                _layoutToBeRenamed.Add(value);
                StateWatch.All();
            }
            remove => _layoutToBeRenamed.Remove(value);
        }

        /// <summary>Raised once it has it.</summary>
        public event LayoutRenamedEventHandler LayoutRenamed
        {
            add
            {
                _layoutRenamed.Add(value);
                StateWatch.All();
            }
            remove => _layoutRenamed.Remove(value);
        }

        /// <summary>Raised before a layout is copied.</summary>
        public event LayoutEventHandler LayoutToBeCopied
        {
            add
            {
                _layoutToBeCopied.Add(value);
                StateWatch.All();
            }
            remove => _layoutToBeCopied.Remove(value);
        }

        /// <summary>Raised once the copy is made, with both.</summary>
        public event LayoutCopiedEventHandler LayoutCopied
        {
            add
            {
                _layoutCopied.Add(value);
                StateWatch.All();
            }
            remove => _layoutCopied.Remove(value);
        }

        /// <summary>Raised before a layout is deleted.</summary>
        public event LayoutEventHandler LayoutToBeRemoved
        {
            add
            {
                _layoutToBeRemoved.Add(value);
                StateWatch.All();
            }
            remove => _layoutToBeRemoved.Remove(value);
        }

        /// <summary>Raised once it is gone.</summary>
        public event LayoutEventHandler LayoutRemoved
        {
            add
            {
                _layoutRemoved.Add(value);
                StateWatch.All();
            }
            remove => _layoutRemoved.Remove(value);
        }

        /// <summary>Raised once another space is shown, with the block of its layout, as AutoCAD 2021.</summary>
        public event LayoutEventHandler LayoutSwitched
        {
            add
            {
                _layoutSwitched.Add(value);
                StateWatch.All();
            }
            remove => _layoutSwitched.Remove(value);
        }

        /// <summary>Never raised: AutoCAD 2021 raises nothing as the tabs' order changes.</summary>
        public event EventHandler LayoutsReordered
        {
            add
            {
                _layoutsReordered.Add(value);
                StateWatch.All();
            }
            remove => _layoutsReordered.Remove(value);
        }

        /// <summary>Never raised.</summary>
        public event EventHandler LayoutsRefresh
        {
            add
            {
                _layoutsRefresh.Add(value);
                StateWatch.All();
            }
            remove => _layoutsRefresh.Remove(value);
        }

        /// <summary>Never raised: a layout's plot style table tells nothing yet.</summary>
        public event PlotStyleTableChangedEventHandler PlotStyleTableChanged
        {
            add
            {
                _plotStyleTableChanged.Add(value);
                StateWatch.All();
            }
            remove => _plotStyleTableChanged.Remove(value);
        }

        /// <summary>Raised where the edit that copied a layout is taken back before it ends.</summary>
        public event LayoutEventHandler AbortLayoutCopied
        {
            add
            {
                _abortLayoutCopied.Add(value);
                StateWatch.All();
            }
            remove => _abortLayoutCopied.Remove(value);
        }

        /// <summary>Raised where the edit that deleted a layout is taken back before it ends.</summary>
        public event LayoutEventHandler AbortLayoutRemoved
        {
            add
            {
                _abortLayoutRemoved.Add(value);
                StateWatch.All();
            }
            remove => _abortLayoutRemoved.Remove(value);
        }

        /// <summary>Raised where the edit that renamed a layout is taken back before it ends.</summary>
        public event LayoutRenamedEventHandler AbortLayoutRename
        {
            add
            {
                _abortLayoutRename.Add(value);
                StateWatch.All();
            }
            remove => _abortLayoutRename.Remove(value);
        }

        internal static void Tell(CadNotice kind, LayoutManager sender, CadNoticeEventArgs e, bool aborted)
        {
            Database database = sender._database;
            ObjectId id = Id(database, e.Handle);
            Action<EventList, EventArgs> raise = (list, args) =>
                list.Invoke(h =>
                {
                    switch (h)
                    {
                        case LayoutEventHandler one:
                            one(sender, (LayoutEventArgs)args);
                            break;
                        case LayoutRenamedEventHandler renamed:
                            renamed(sender, (LayoutRenamedEventArgs)args);
                            break;
                        case LayoutCopiedEventHandler copied:
                            copied(sender, (LayoutCopiedEventArgs)args);
                            break;
                    }
                });

            switch (kind)
            {
                case CadNotice.LayoutCreated:
                    if (!aborted)
                    {
                        raise(_layoutCreated, new LayoutEventArgs(id, e.Name));
                    }

                    break;
                case CadNotice.LayoutToBeRenamed:
                    raise(_layoutToBeRenamed, new LayoutRenamedEventArgs(id, e.Name, e.NewName));
                    break;
                case CadNotice.LayoutRenamed:
                    raise(
                        aborted ? _abortLayoutRename : _layoutRenamed,
                        new LayoutRenamedEventArgs(id, e.Name, e.NewName)
                    );
                    break;
                case CadNotice.LayoutToBeCopied:
                    raise(_layoutToBeCopied, new LayoutEventArgs(id, e.Name));
                    break;
                case CadNotice.LayoutCopied:
                    if (aborted)
                    {
                        raise(_abortLayoutCopied, new LayoutEventArgs(id, e.Name));
                    }
                    else
                    {
                        raise(
                            _layoutCopied,
                            new LayoutCopiedEventArgs(id, e.Name, Id(database, e.NewHandle), e.NewName)
                        );
                    }

                    break;
                case CadNotice.LayoutToBeRemoved:
                    raise(_layoutToBeRemoved, new LayoutEventArgs(id, e.Name));
                    break;
                case CadNotice.LayoutRemoved:
                    raise(aborted ? _abortLayoutRemoved : _layoutRemoved, new LayoutEventArgs(id, e.Name));
                    break;
            }
        }

        private static ObjectId Id(Database database, string handle) =>
            string.IsNullOrEmpty(handle) ? ObjectId.Null : new ObjectId(database, System.Convert.ToUInt64(handle, 16));

        // Told where another space is shown.
        internal static void Switched(Database database, ObjectId block, string name)
        {
            var sender = new LayoutManager(database);
            _layoutSwitched.Invoke(h => ((LayoutEventHandler)h)(sender, new LayoutEventArgs(block, name)));
        }
    }
}
