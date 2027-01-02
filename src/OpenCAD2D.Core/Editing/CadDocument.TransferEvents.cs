using System;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>The events of <see cref="CadDocument"/> that tell of objects and drawings copied into, out of or inside the drawing, one for each, so that the session can raise them by name.</summary>
    internal enum CadTransferEvent
    {
        BeginDeepClone,
        BeginDeepCloneTranslation,
        DeepCloneEnded,
        DeepCloneAborted,
        BeginInsert,
        InsertEnded,
        InsertAborted,
        BeginWblockBlock,
        BeginWblockSelectedObjects,
        BeginWblockEntireDatabase,
        WblockEnded,
        WblockAborted,
        XrefBeginAttached,
        XrefAttachEnded,
        XrefAttachAborted,
        XrefBeginRestore,
        XrefRestoreEnded,
        XrefRestoreAborted,
        XrefSubCommandStart,
        XrefSubCommandEnd,
        XrefSubCommandAborted,

        /// <summary>A wblock is about to start: no event of C# here, OpenCAD2D.Mgd's <c>Database.WblockNotice</c>.</summary>
        WblockNotice,
    }

    /// <summary>
    /// The events of a document that tell of objects and drawings copied: the deep clone, insert, wblock and external reference events
    /// of AutoCAD 2021's <c>Database</c>, raised where the commands do those things.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A deep clone is the copy of objects with what they need: COPY and MIRROR, ROTATE or SCALE that keep the originals (one for each
    /// copy asked for), -BLOCK, -WBLOCK, COPYCLIP and CUTCLIP, PASTECLIP, -INSERT of a file, and an external reference attached,
    /// reloaded or bound. It raises <see cref="BeginDeepClone"/> before the copies are made, and, once they are in the drawing,
    /// <see cref="BeginDeepCloneTranslation"/> and <see cref="DeepCloneEnded"/> (or <see cref="DeepCloneAborted"/> where the copy
    /// failed). The objects the copies make are told by <see cref="ObjectAppended"/> between the first and the second. There are two exceptions. An
    /// attach or an overlay raises its deep clone before the insertion point is asked, as AutoCAD does, so the block and the INSERT are appended
    /// after <see cref="DeepCloneEnded"/> (and Esc at the insertion point gives <see cref="DeepCloneEnded"/> and then <see cref="XrefAttachAborted"/>). The
    /// copies of the Array option of COPY are made in one step: the pair of each copy is raised once that step is in the drawing.
    /// </para>
    /// <para>
    /// An insert is the bringing in of a drawing's file as a block (-INSERT of a file, the INSERT dialog) or of the objects of the
    /// Clipboard (PASTECLIP, PASTEBLOCK, PASTEORIG): <see cref="BeginInsert"/>, the deep clone events, then <see cref="InsertEnded"/>
    /// or <see cref="InsertAborted"/>. A wblock is the writing of a drawing of its own (-WBLOCK, WBLOCK, COPYCLIP, CUTCLIP, COPYBASE): the
    /// deep clone events (also for the whole drawing, which AutoCAD 2021 deep clones as well) with one of <see cref="BeginWblockBlock"/>,
    /// <see cref="BeginWblockSelectedObjects"/> or <see cref="BeginWblockEntireDatabase"/> just after <see cref="BeginDeepClone"/> (AutoCAD's
    /// order: <c>wblockNotice</c>, <c>beginDeepClone</c>, <c>beginWblock...</c>), then <see cref="WblockEnded"/> or
    /// <see cref="WblockAborted"/>. A block already in the drawing inserted (-INSERT of its name) raises none of these, as AutoCAD
    /// raises none for it, and neither does an insert or a wblock that is refused before it starts (a file that is not found, a name that
    /// is refused, no object selected).
    /// </para>
    /// <para>
    /// Where each external reference operation raises what, with the start and end of the operation as a whole around it:
    /// <c>XATTACH</c>, <c>-XREF Attach</c> and <c>Overlay</c> raise <see cref="XrefSubCommandStart"/>, then, once the file is chosen and
    /// before the insertion point and the scales are asked, <see cref="XrefBeginAttached"/> and the deep clone events, and, once the INSERT
    /// is in the drawing, <see cref="XrefAttachEnded"/>, and <see cref="XrefSubCommandEnd"/>; <c>-XREF Reload</c> raises
    /// <see cref="XrefSubCommandStart"/>, then for each reference whose file is found <see cref="XrefBeginAttached"/>, the deep clone events
    /// and <see cref="XrefAttachEnded"/> (AutoCAD 2021 reloads with the attach events, as its window showed: <c>beginAttach</c>, not
    /// <c>beginRestore</c>), and <see cref="XrefSubCommandEnd"/>; <c>Unload</c>, <c>Detach</c> and <c>Path</c> raise only the sub-command events,
    /// <c>Bind</c> those with the deep clone events inside them, and XBIND the same for the layers, blocks and other symbols it binds.
    /// An attach that stops where it fails, is refused or is cancelled raises <see cref="XrefAttachAborted"/> (once the attach itself has
    /// begun, so that Esc at the insertion point raises it) and <see cref="XrefSubCommandAborted"/> in place of the Ended events.
    /// <see cref="XrefBeginRestore"/>, <see cref="XrefRestoreEnded"/> and <see cref="XrefRestoreAborted"/> are for the references read when a
    /// drawing is opened or restored, which the app does not raise yet; the references read again when a drawing is opened, and the
    /// palette's own refresh, raise none.
    /// </para>
    /// <para>
    /// The handlers of every event here are called on the drawing's thread, in the order they were added, between the steps of the
    /// command that raised them, with the drawing as the command left it so far, and may not edit it: <see cref="ApplyEdit"/>,
    /// <see cref="Undo"/>, <see cref="BeginGroup"/> and the others the object events refuse throw
    /// <see cref="InvalidOperationException"/>, as AutoCAD forbids it. A handler that throws is written to the log and to the command
    /// line as <c>; error in event handler: message</c>, and the next is called. They are inside the command's
    /// <see cref="CadCommandSession.CommandWillStart"/> and <see cref="CadCommandSession.CommandEnded"/>. An event nobody listens to
    /// costs the command one null check. The reactors of AutoLISP (<c>vlr-deepclone-reactor</c> and <c>vlr-xref-reactor</c>) hear the
    /// same moments, after the handlers of C#, and so do those of <c>vlr-insert-reactor</c>, <c>vlr-wblock-reactor</c> and the xref ones.
    /// </para>
    /// </remarks>
    public sealed partial class CadDocument
    {
        /// <summary>Raised before objects are deep cloned, with the handles of the objects that are to be copied; <see cref="CadIdMappingEventArgs.CloneHandles"/> is empty. As AutoCAD 2021's <c>Database.BeginDeepClone</c>.</summary>
        public event EventHandler<CadIdMappingEventArgs> BeginDeepClone;

        /// <summary>Raised once the deep clone has made the copies, which are in the drawing, with the handles of the objects and of their copies, as AutoCAD 2021's <c>Database.BeginDeepCloneTranslation</c>.</summary>
        public event EventHandler<CadIdMappingEventArgs> BeginDeepCloneTranslation;

        /// <summary>Raised after <see cref="BeginDeepCloneTranslation"/> when the deep clone is done, as AutoCAD 2021's <c>Database.DeepCloneEnded</c>.</summary>
        public event EventHandler<CadIdMappingEventArgs> DeepCloneEnded;

        /// <summary>Raised in place of <see cref="BeginDeepCloneTranslation"/> and <see cref="DeepCloneEnded"/> where the copy failed or was refused, as AutoCAD 2021's <c>Database.DeepCloneAborted</c>.</summary>
        public event EventHandler<CadIdMappingEventArgs> DeepCloneAborted;

        /// <summary>Raised when a drawing's file or the objects of the Clipboard are about to be brought in as a block, as AutoCAD 2021's <c>Database.BeginInsert</c>.</summary>
        public event EventHandler<CadInsertEventArgs> BeginInsert;

        /// <summary>Raised when the insert is done, with what <see cref="BeginInsert"/> had, as AutoCAD 2021's <c>Database.InsertEnded</c>.</summary>
        public event EventHandler<CadInsertEventArgs> InsertEnded;

        /// <summary>Raised in place of <see cref="InsertEnded"/> where the insert had started and the drawing refused its edit. As AutoCAD 2021's <c>Database.InsertAborted</c>.</summary>
        public event EventHandler<CadInsertEventArgs> InsertAborted;

        /// <summary>Raised when a block is about to be written as a drawing, as AutoCAD 2021's <c>Database.BeginWblockBlock</c>; <see cref="CadWblockEventArgs.BlockName"/> is the block.</summary>
        public event EventHandler<CadWblockEventArgs> BeginWblockBlock;

        /// <summary>Raised when objects are about to be written as a drawing, as AutoCAD 2021's <c>Database.BeginWblockSelectedObjects</c>; <see cref="CadWblockEventArgs.Handles"/> and <see cref="CadWblockEventArgs.BasePoint"/> say which and where.</summary>
        public event EventHandler<CadWblockEventArgs> BeginWblockSelectedObjects;

        /// <summary>Raised when the whole drawing is about to be written, as AutoCAD 2021's <c>Database.BeginWblockEntireDatabase</c>.</summary>
        public event EventHandler<CadWblockEventArgs> BeginWblockEntireDatabase;

        /// <summary>Raised when the drawing is written, the file in place, as AutoCAD 2021's <c>Database.WblockEnded</c>.</summary>
        public event EventHandler<CadWblockEventArgs> WblockEnded;

        /// <summary>Raised in place of <see cref="WblockEnded"/> where nothing was written: the file name is invalid or the file could not be written. As AutoCAD 2021's <c>Database.WblockAborted</c>.</summary>
        public event EventHandler<CadWblockEventArgs> WblockAborted;

        /// <summary>Raised when an external reference is about to be attached, overlaid or reloaded, with its name and file, as AutoCAD 2021's <c>Database.XrefBeginAttached</c>.</summary>
        public event EventHandler<CadXrefEventArgs> XrefBeginAttached;

        /// <summary>Raised when the external reference is attached and its INSERT placed, or read again, as AutoCAD 2021's <c>Database.XrefAttachEnded</c>. AutoCAD raises it before the placing is asked; here it waits for the INSERT, so that it is raised only for an attach that is placed.</summary>
        public event EventHandler<CadXrefEventArgs> XrefAttachEnded;

        /// <summary>Raised in place of <see cref="XrefAttachEnded"/> where the attach stopped, as AutoCAD 2021's <c>Database.XrefAttachAborted</c>.</summary>
        public event EventHandler<CadXrefEventArgs> XrefAttachAborted;

        /// <summary>Raised when a reference is about to be restored as a drawing that has references is opened, as AutoCAD 2021's <c>Database.XrefBeginRestore</c>; not raised yet. -XREF Reload raises <see cref="XrefBeginAttached"/>, as AutoCAD's does.</summary>
        public event EventHandler<CadXrefEventArgs> XrefBeginRestore;

        /// <summary>Raised when the reference is restored, as AutoCAD 2021's <c>Database.XrefRestoreEnded</c>; not raised yet.</summary>
        public event EventHandler<CadXrefEventArgs> XrefRestoreEnded;

        /// <summary>Raised in place of <see cref="XrefRestoreEnded"/> where the reference could not be restored, as AutoCAD 2021's <c>Database.XrefRestoreAborted</c>; not raised yet.</summary>
        public event EventHandler<CadXrefEventArgs> XrefRestoreAborted;

        /// <summary>Raised when -XREF (or XATTACH) starts an operation, once it knows the references it acts on, as AutoCAD 2021's <c>Database.XrefSubCommandStart</c>; the operation cannot be vetoed.</summary>
        public event EventHandler<CadXrefSubCommandEventArgs> XrefSubCommandStart;

        /// <summary>Raised when the operation is done, as AutoCAD 2021's <c>Database.XrefSubCommandEnd</c>.</summary>
        public event EventHandler<CadXrefSubCommandEventArgs> XrefSubCommandEnd;

        /// <summary>Raised in place of <see cref="XrefSubCommandEnd"/> where the operation did nothing: the file is not found, the name is refused, the placing was cancelled. As AutoCAD 2021's <c>Database.XrefSubCommandAborted</c>.</summary>
        public event EventHandler<CadXrefSubCommandEventArgs> XrefSubCommandAborted;

        // What OpenCAD2D.Mgd raises a tool's events from: told after the handlers above and outside their guard, as its
        // handlers may write, as AutoCAD 2021's may.
        internal event Action<CadTransferEvent, EventArgs> TransferHeard;

        /// <summary>Gets whether a handler of C# is added to an event of the transfer family.</summary>
        /// <param name="which">The event.</param>
        /// <returns>True where one is.</returns>
        internal bool Hears(CadTransferEvent which)
        {
            if (TransferHeard != null)
            {
                return true;
            }

            switch (which)
            {
                case CadTransferEvent.BeginDeepClone:
                    return BeginDeepClone != null;
                case CadTransferEvent.BeginDeepCloneTranslation:
                    return BeginDeepCloneTranslation != null;
                case CadTransferEvent.DeepCloneEnded:
                    return DeepCloneEnded != null;
                case CadTransferEvent.DeepCloneAborted:
                    return DeepCloneAborted != null;
                case CadTransferEvent.BeginInsert:
                    return BeginInsert != null;
                case CadTransferEvent.InsertEnded:
                    return InsertEnded != null;
                case CadTransferEvent.InsertAborted:
                    return InsertAborted != null;
                case CadTransferEvent.BeginWblockBlock:
                    return BeginWblockBlock != null;
                case CadTransferEvent.BeginWblockSelectedObjects:
                    return BeginWblockSelectedObjects != null;
                case CadTransferEvent.BeginWblockEntireDatabase:
                    return BeginWblockEntireDatabase != null;
                case CadTransferEvent.WblockEnded:
                    return WblockEnded != null;
                case CadTransferEvent.WblockAborted:
                    return WblockAborted != null;
                case CadTransferEvent.XrefBeginAttached:
                    return XrefBeginAttached != null;
                case CadTransferEvent.XrefAttachEnded:
                    return XrefAttachEnded != null;
                case CadTransferEvent.XrefAttachAborted:
                    return XrefAttachAborted != null;
                case CadTransferEvent.XrefBeginRestore:
                    return XrefBeginRestore != null;
                case CadTransferEvent.XrefRestoreEnded:
                    return XrefRestoreEnded != null;
                case CadTransferEvent.XrefRestoreAborted:
                    return XrefRestoreAborted != null;
                case CadTransferEvent.XrefSubCommandStart:
                    return XrefSubCommandStart != null;
                case CadTransferEvent.XrefSubCommandEnd:
                    return XrefSubCommandEnd != null;
                case CadTransferEvent.WblockNotice:
                    return false;
                default:
                    return XrefSubCommandAborted != null;
            }
        }

        /// <summary>
        /// Calls the handlers added to one event of the transfer family, in the order they were added, with the drawing refusing edits
        /// meanwhile; one that throws is written to the log and to the command line, and the next is called. Does nothing where none
        /// is added.
        /// </summary>
        /// <param name="which">The event.</param>
        /// <param name="arguments">The arguments, of the type the event has.</param>
        internal void RaiseTransfer(CadTransferEvent which, EventArgs arguments)
        {
            RunOwnHandlers(which, arguments);
            TransferHeard?.Invoke(which, arguments);
        }

        private void RunOwnHandlers(CadTransferEvent which, EventArgs arguments)
        {
            switch (which)
            {
                case CadTransferEvent.BeginDeepClone:
                    RunTransferHandlers(BeginDeepClone, nameof(BeginDeepClone), (CadIdMappingEventArgs)arguments);
                    break;
                case CadTransferEvent.BeginDeepCloneTranslation:
                    RunTransferHandlers(
                        BeginDeepCloneTranslation,
                        nameof(BeginDeepCloneTranslation),
                        (CadIdMappingEventArgs)arguments
                    );
                    break;
                case CadTransferEvent.DeepCloneEnded:
                    RunTransferHandlers(DeepCloneEnded, nameof(DeepCloneEnded), (CadIdMappingEventArgs)arguments);
                    break;
                case CadTransferEvent.DeepCloneAborted:
                    RunTransferHandlers(DeepCloneAborted, nameof(DeepCloneAborted), (CadIdMappingEventArgs)arguments);
                    break;
                case CadTransferEvent.BeginInsert:
                    RunTransferHandlers(BeginInsert, nameof(BeginInsert), (CadInsertEventArgs)arguments);
                    break;
                case CadTransferEvent.InsertEnded:
                    RunTransferHandlers(InsertEnded, nameof(InsertEnded), (CadInsertEventArgs)arguments);
                    break;
                case CadTransferEvent.InsertAborted:
                    RunTransferHandlers(InsertAborted, nameof(InsertAborted), (CadInsertEventArgs)arguments);
                    break;
                case CadTransferEvent.BeginWblockBlock:
                    RunTransferHandlers(BeginWblockBlock, nameof(BeginWblockBlock), (CadWblockEventArgs)arguments);
                    break;
                case CadTransferEvent.BeginWblockSelectedObjects:
                    RunTransferHandlers(
                        BeginWblockSelectedObjects,
                        nameof(BeginWblockSelectedObjects),
                        (CadWblockEventArgs)arguments
                    );
                    break;
                case CadTransferEvent.BeginWblockEntireDatabase:
                    RunTransferHandlers(
                        BeginWblockEntireDatabase,
                        nameof(BeginWblockEntireDatabase),
                        (CadWblockEventArgs)arguments
                    );
                    break;
                case CadTransferEvent.WblockEnded:
                    RunTransferHandlers(WblockEnded, nameof(WblockEnded), (CadWblockEventArgs)arguments);
                    break;
                case CadTransferEvent.WblockAborted:
                    RunTransferHandlers(WblockAborted, nameof(WblockAborted), (CadWblockEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefBeginAttached:
                    RunTransferHandlers(XrefBeginAttached, nameof(XrefBeginAttached), (CadXrefEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefAttachEnded:
                    RunTransferHandlers(XrefAttachEnded, nameof(XrefAttachEnded), (CadXrefEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefAttachAborted:
                    RunTransferHandlers(XrefAttachAborted, nameof(XrefAttachAborted), (CadXrefEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefBeginRestore:
                    RunTransferHandlers(XrefBeginRestore, nameof(XrefBeginRestore), (CadXrefEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefRestoreEnded:
                    RunTransferHandlers(XrefRestoreEnded, nameof(XrefRestoreEnded), (CadXrefEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefRestoreAborted:
                    RunTransferHandlers(XrefRestoreAborted, nameof(XrefRestoreAborted), (CadXrefEventArgs)arguments);
                    break;
                case CadTransferEvent.XrefSubCommandStart:
                    RunTransferHandlers(
                        XrefSubCommandStart,
                        nameof(XrefSubCommandStart),
                        (CadXrefSubCommandEventArgs)arguments
                    );
                    break;
                case CadTransferEvent.XrefSubCommandEnd:
                    RunTransferHandlers(
                        XrefSubCommandEnd,
                        nameof(XrefSubCommandEnd),
                        (CadXrefSubCommandEventArgs)arguments
                    );
                    break;
                case CadTransferEvent.WblockNotice:
                    break;
                default:
                    RunTransferHandlers(
                        XrefSubCommandAborted,
                        nameof(XrefSubCommandAborted),
                        (CadXrefSubCommandEventArgs)arguments
                    );
                    break;
            }
        }

        private void RunTransferHandlers<T>(EventHandler<T> handlers, string name, T arguments)
            where T : EventArgs
        {
            if (handlers == null)
            {
                return;
            }

            // The object events' own count refuses an edit from the handler, as it does there.
            _objectHandlerDepth++;

            try
            {
                foreach (Delegate handler in handlers.GetInvocationList())
                {
                    try
                    {
                        ((EventHandler<T>)handler)(this, arguments);
                    }
                    catch (Exception exception)
                    {
                        GeometryHelperLog.Warn("CadDocument: a handler of " + name + " threw.", exception);
                        ObjectHandlerErrorWriter?.Invoke("; error in event handler: " + exception.Message); // not translated: what plugins and Remote read, or the name of an edit
                    }
                }
            }
            finally
            {
                _objectHandlerDepth--;
            }
        }
    }
}
