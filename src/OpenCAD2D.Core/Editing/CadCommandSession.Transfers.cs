using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Where the commands tell of objects and drawings copied: the deep clone, insert, wblock and external reference events of the
    /// document (<see cref="CadDocument.BeginDeepClone"/> and the others), and the reactors of Visual LISP that AutoCAD 2021's console
    /// raises with them (<c>vlr-beginDeepCloneXlation</c>, <c>vlr-endDeepClone</c> and <c>vlr-xrefSubcommand...Item</c>), the
    /// handlers of C# first. A command calls these where it makes the copies; with nothing listening each is one null check.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The phases AutoCAD 2021 gives the first parameter of the reactions of an external reference operation (measured in
        // accoreconsole, probe ev5): 0 the operation starts, 2 a reference's turn starts, 3 it ends, 4 the operation ends, and 5 and 6 where
        // an attach stopped.
        private const int XrefStart = 0;
        private const int XrefItemStart = 2;
        private const int XrefItemEnd = 3;
        private const int XrefEnd = 4;
        private const int XrefAbortFirst = 5;
        private const int XrefAbortSecond = 6;

        /// <summary>Gets whether anything hears a deep clone: a handler of C# on one of its events, or a reactor of AutoLISP that answers one.</summary>
        internal bool HearsDeepClone =>
            Document.Hears(CadTransferEvent.BeginDeepClone)
            || Document.Hears(CadTransferEvent.BeginDeepCloneTranslation)
            || Document.Hears(CadTransferEvent.DeepCloneEnded)
            || Document.Hears(CadTransferEvent.DeepCloneAborted)
            || HearsReaction("vlr-beginDeepCloneXlation")
            || HearsReaction("vlr-endDeepClone")
            || HearsReaction("vlr-abortDeepClone");

        /// <summary>Raises <see cref="CadDocument.BeginDeepClone"/> before objects are copied; AutoCAD's console raises no reaction of AutoLISP here.</summary>
        /// <param name="sources">The handles of the objects to copy; null where it is a drawing or a file.</param>
        internal void RaiseDeepCloneBegins(IReadOnlyList<string> sources)
        {
            if (Document.Hears(CadTransferEvent.BeginDeepClone))
            {
                Document.RaiseTransfer(CadTransferEvent.BeginDeepClone, new CadIdMappingEventArgs(sources, null));
            }
        }

        /// <summary>
        /// Raises what ends a deep clone: <see cref="CadDocument.BeginDeepCloneTranslation"/> with <c>vlr-beginDeepCloneXlation</c> and
        /// <see cref="CadDocument.DeepCloneEnded"/> with <c>vlr-endDeepClone</c> where the copies were made (AutoCAD 2021, probe ev5: COPY,
        /// -BLOCK, -WBLOCK, -INSERT of a file and an external reference attached, reloaded or bound each raise the pair once for each copy
        /// made, between the command's start and end), <see cref="CadDocument.DeepCloneAborted"/> with <c>vlr-abortDeepClone</c> where not.
        /// </summary>
        /// <param name="sources">The handles of the objects copied; null where it is a drawing or a file.</param>
        /// <param name="clones">The handles of the copies; null where they are not in this drawing.</param>
        /// <param name="succeeded">Whether the copies were made.</param>
        internal void RaiseDeepCloneEnds(IReadOnlyList<string> sources, IReadOnlyList<string> clones, bool succeeded)
        {
            CadIdMappingEventArgs arguments = null;

            if (succeeded)
            {
                if (Document.Hears(CadTransferEvent.BeginDeepCloneTranslation))
                {
                    arguments = new CadIdMappingEventArgs(sources, clones);
                    Document.RaiseTransfer(CadTransferEvent.BeginDeepCloneTranslation, arguments);
                }

                // The one parameter is the id map AutoCAD gives, a pointer that AutoLISP cannot use: here 0.
                RaiseReaction("vlr-beginDeepCloneXlation", 0);

                if (Document.Hears(CadTransferEvent.DeepCloneEnded))
                {
                    Document.RaiseTransfer(
                        CadTransferEvent.DeepCloneEnded,
                        arguments ?? new CadIdMappingEventArgs(sources, clones)
                    );
                }

                RaiseReaction("vlr-endDeepClone");
                return;
            }

            if (Document.Hears(CadTransferEvent.DeepCloneAborted))
            {
                Document.RaiseTransfer(CadTransferEvent.DeepCloneAborted, new CadIdMappingEventArgs(sources, clones));
            }

            RaiseReaction("vlr-abortDeepClone", 0);
        }

        /// <summary>Raises <see cref="CadDocument.BeginInsert"/> before a file or the Clipboard's objects are brought in as a block.</summary>
        /// <param name="blockName">The block that is made or redefined; null for objects pasted as themselves.</param>
        /// <param name="fileName">The file; null for the Clipboard.</param>
        internal void RaiseInsertBegins(string blockName, string fileName)
        {
            if (Document.Hears(CadTransferEvent.BeginInsert))
            {
                Document.RaiseTransfer(CadTransferEvent.BeginInsert, new CadInsertEventArgs(blockName, fileName));
            }
        }

        /// <summary>Raises <see cref="CadDocument.InsertEnded"/> or, where it stopped, <see cref="CadDocument.InsertAborted"/>.</summary>
        /// <param name="blockName">The block that was made or redefined.</param>
        /// <param name="fileName">The file; null for the Clipboard.</param>
        /// <param name="succeeded">Whether the insert was made.</param>
        internal void RaiseInsertEnds(string blockName, string fileName, bool succeeded)
        {
            CadTransferEvent which = succeeded ? CadTransferEvent.InsertEnded : CadTransferEvent.InsertAborted;

            if (Document.Hears(which))
            {
                Document.RaiseTransfer(which, new CadInsertEventArgs(blockName, fileName));
            }
        }

        /// <summary>Raises the event that tells which of a block, objects or the whole drawing is about to be written.</summary>
        /// <param name="source">What is written.</param>
        /// <param name="fileName">The file; null for COPYCLIP.</param>
        /// <param name="blockName">The block, for a block.</param>
        /// <param name="handles">The objects, for objects.</param>
        /// <param name="basePoint">The point that becomes the origin of the drawing written.</param>
        internal void RaiseWblockBegins(
            CadWriteBlockSource source,
            string fileName,
            string blockName,
            IReadOnlyList<string> handles,
            GeoPoint3 basePoint
        )
        {
            CadTransferEvent which =
                source == CadWriteBlockSource.Block ? CadTransferEvent.BeginWblockBlock
                : source == CadWriteBlockSource.EntireDrawing ? CadTransferEvent.BeginWblockEntireDatabase
                : CadTransferEvent.BeginWblockSelectedObjects;

            if (Document.Hears(which))
            {
                Document.RaiseTransfer(which, new CadWblockEventArgs(fileName, blockName, handles, basePoint));
            }
        }

        /// <summary>Raises <see cref="CadDocument.WblockEnded"/> or, where nothing was written, <see cref="CadDocument.WblockAborted"/>.</summary>
        /// <param name="source">What was to be written.</param>
        /// <param name="fileName">The file; null for COPYCLIP.</param>
        /// <param name="blockName">The block, for a block.</param>
        /// <param name="handles">The objects, for objects.</param>
        /// <param name="basePoint">The point that became the origin of the drawing written.</param>
        /// <param name="succeeded">Whether the drawing was written.</param>
        internal void RaiseWblockEnds(
            CadWriteBlockSource source,
            string fileName,
            string blockName,
            IReadOnlyList<string> handles,
            GeoPoint3 basePoint,
            bool succeeded
        )
        {
            CadTransferEvent which = succeeded ? CadTransferEvent.WblockEnded : CadTransferEvent.WblockAborted;

            if (Document.Hears(which))
            {
                Document.RaiseTransfer(which, new CadWblockEventArgs(fileName, blockName, handles, basePoint));
            }
        }

        /// <summary>
        /// Raises the start of an external reference operation: <see cref="CadDocument.XrefSubCommandStart"/> and the first phase of the
        /// <c>vlr-xrefSubcommand...Item</c> reaction of the operation.
        /// </summary>
        /// <param name="operation">The operation.</param>
        /// <param name="names">The names of the references' blocks it acts on.</param>
        /// <param name="paths">Their paths.</param>
        internal void RaiseXrefOperationStarts(
            CadXrefOperation operation,
            IReadOnlyList<string> names,
            IReadOnlyList<string> paths
        )
        {
            if (Document.Hears(CadTransferEvent.XrefSubCommandStart))
            {
                Document.RaiseTransfer(
                    CadTransferEvent.XrefSubCommandStart,
                    new CadXrefSubCommandEventArgs(operation, names, paths)
                );
            }

            RaiseXrefReaction(operation, XrefStart, null, null);
        }

        /// <summary>Raises the end of an external reference operation, <see cref="CadDocument.XrefSubCommandEnd"/> with its last phase, or <see cref="CadDocument.XrefSubCommandAborted"/> with the two phases AutoCAD 2021 gives an attach that failed.</summary>
        /// <param name="operation">The operation.</param>
        /// <param name="names">The names of the references' blocks it acted on.</param>
        /// <param name="paths">Their paths.</param>
        /// <param name="succeeded">Whether the operation was done.</param>
        internal void RaiseXrefOperationEnds(
            CadXrefOperation operation,
            IReadOnlyList<string> names,
            IReadOnlyList<string> paths,
            bool succeeded
        )
        {
            CadTransferEvent which = succeeded
                ? CadTransferEvent.XrefSubCommandEnd
                : CadTransferEvent.XrefSubCommandAborted;

            if (Document.Hears(which))
            {
                Document.RaiseTransfer(which, new CadXrefSubCommandEventArgs(operation, names, paths));
            }

            if (succeeded)
            {
                RaiseXrefReaction(operation, XrefEnd, null, null);
            }
            else
            {
                RaiseXrefReaction(operation, XrefAbortFirst, null, null);
                RaiseXrefReaction(operation, XrefAbortSecond, null, null);
            }
        }

        /// <summary>
        /// Raises the start of one reference's turn: <see cref="CadDocument.XrefBeginAttached"/> for an attach or an overlay,
        /// <see cref="CadDocument.XrefBeginRestore"/> for a reload, and the reaction's second phase.
        /// </summary>
        /// <param name="operation">The operation.</param>
        /// <param name="name">The reference's block name.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="handle">The handle of the reference's block record, which AutoLISP is given as a whole number; null for an attach.</param>
        internal void RaiseXrefItemStarts(CadXrefOperation operation, string name, string file, string handle)
        {
            CadTransferEvent? which = BeginOf(operation);

            if (which.HasValue && Document.Hears(which.Value))
            {
                Document.RaiseTransfer(which.Value, new CadXrefEventArgs(name, file));
            }

            RaiseXrefReaction(operation, XrefItemStart, handle, file);
        }

        /// <summary>
        /// Raises the end of one reference's turn: <see cref="CadDocument.XrefAttachEnded"/> or <see cref="CadDocument.XrefAttachAborted"/>
        /// for an attach or an overlay, <see cref="CadDocument.XrefRestoreEnded"/> or <see cref="CadDocument.XrefRestoreAborted"/> for a
        /// reload, and the reaction's third phase where it was done.
        /// </summary>
        /// <param name="operation">The operation.</param>
        /// <param name="name">The reference's block name.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="handle">The handle of the reference's block record, taken before the operation (a detach takes the record away); null for an attach.</param>
        /// <param name="succeeded">Whether the reference was attached, read again, unloaded, detached or bound.</param>
        internal void RaiseXrefItemEnds(
            CadXrefOperation operation,
            string name,
            string file,
            string handle,
            bool succeeded
        )
        {
            bool attach = operation == CadXrefOperation.Attach || operation == CadXrefOperation.Overlay;
            CadTransferEvent? which =
                BeginOf(operation) == null ? (CadTransferEvent?)null
                : attach ? (succeeded ? CadTransferEvent.XrefAttachEnded : CadTransferEvent.XrefAttachAborted)
                : (succeeded ? CadTransferEvent.XrefRestoreEnded : CadTransferEvent.XrefRestoreAborted);

            if (which.HasValue && Document.Hears(which.Value))
            {
                Document.RaiseTransfer(which.Value, new CadXrefEventArgs(name, file));
            }

            // AutoCAD 2021 raises no third phase for a path edit (probe ev5).
            if (succeeded && operation != CadXrefOperation.Path)
            {
                RaiseXrefReaction(operation, XrefItemEnd, handle, file);
            }
        }

        private static CadTransferEvent? BeginOf(CadXrefOperation operation)
        {
            switch (operation)
            {
                case CadXrefOperation.Attach:
                case CadXrefOperation.Overlay:
                    return CadTransferEvent.XrefBeginAttached;
                case CadXrefOperation.Reload:
                    return CadTransferEvent.XrefBeginRestore;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Raises <c>vlr-xrefSubcommand...Item</c> of an operation with the parameters AutoCAD 2021 gives (probe ev5): the phase, then for
        /// an attach or an overlay <c>nil</c> at the start and the end and the file between, for the others 0 at the start and the end and the
        /// handle of the reference's block record as a whole number between; Path adds the saved path as a last parameter.
        /// </summary>
        private void RaiseXrefReaction(CadXrefOperation operation, int phase, string handle, string file)
        {
            if (_addedReactors == null)
            {
                return;
            }

            bool attach = operation == CadXrefOperation.Attach || operation == CadXrefOperation.Overlay;
            bool between = phase == XrefItemStart || phase == XrefItemEnd;
            object second;

            if (attach)
            {
                second = between ? file : null;
            }
            else
            {
                second = between ? HandleNumber(handle) : 0;
            }

            if (operation == CadXrefOperation.Path)
            {
                RaiseReaction("vlr-xrefSubcommandPathItem", phase, second, phase == XrefItemStart ? file : null);
            }
            else
            {
                RaiseReaction("vlr-xrefSubcommand" + operation + "Item", phase, second);
            }
        }

        /// <summary>The handle of a block record as the whole number AutoLISP is given; 0 where there is none or it is no number.</summary>
        private static int HandleNumber(string handle) =>
            handle != null
            && int.TryParse(handle, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int number)
                ? number
                : 0;

        /// <summary>Tells whether a reactor added answers a reaction.</summary>
        private bool HearsReaction(string reaction) =>
            _addedReactors != null && _addedReactors.Exists(r => r.TryGetReaction(reaction, out _, out _));
    }
}
