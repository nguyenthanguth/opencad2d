using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// Where the commands tell of objects and drawings copied: the deep clone, insert, wblock and external reference events of the
    /// document (<see cref="CadDocument.BeginDeepClone"/> and the others), and the reactors of Visual LISP that AutoCAD 2021 raises with
    /// them (<c>vlr-beginDeepClone</c>, <c>vlr-beginInsert</c>, <c>vlr-beginWblock</c>, <c>vlr-beginAttach</c>, <c>vlr-xrefSubcommand...Item</c>
    /// and the rest, measured in its window, probe ev5), the handlers of C# first. A command calls these where it makes the copies; with
    /// nothing listening each is one null check.
    /// </summary>
    /// <remarks>
    /// The reactions that AutoCAD gives a database object (<c>beginInsert</c>, <c>beginAttach</c> and the others) are given the drawing's
    /// own object for this drawing (AutoCAD gives its <c>IAcadDatabase</c>) and <c>nil</c> for the other drawing a file is read into (OpenCAD2D
    /// has no object for the file it reads).
    /// </remarks>
    public sealed partial class CadCommandSession
    {
        // The phases AutoCAD 2021 gives the first parameter of the reactions of an external reference operation (measured in its
        // window, probe ev5): 0 the operation starts, 2 a reference's turn starts (7 for a block and 8 for a layer that XBIND binds),
        // 3 it ends, 4 the operation ends, 5 and 6 where an attach stopped, and 6 for a reference that could not be reloaded.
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
            || HearsReaction("vlr-beginDeepClone")
            || HearsReaction("vlr-beginDeepCloneXlation")
            || HearsReaction("vlr-endDeepClone")
            || HearsReaction("vlr-abortDeepClone");

        /// <summary>
        /// Raises <see cref="CadDocument.BeginDeepClone"/> and <c>vlr-beginDeepClone</c> (with this drawing's object) before objects are copied:
        /// AutoCAD 2021 raises it before the copies are made and before <c>vlr-beginDeepCloneXlation</c>.
        /// </summary>
        /// <param name="sources">The handles of the objects to copy; null where it is a drawing or a file.</param>
        /// <param name="intoAnotherDrawing">Whether the copies are made into a drawing that is written (-WBLOCK, COPYCLIP): AutoCAD gives that drawing's database, which AutoLISP cannot be given here, so the parameter is nil.</param>
        internal void RaiseDeepCloneBegins(IReadOnlyList<string> sources, bool intoAnotherDrawing = false)
        {
            if (Document.Hears(CadTransferEvent.BeginDeepClone))
            {
                Document.RaiseTransfer(CadTransferEvent.BeginDeepClone, new CadIdMappingEventArgs(sources, null));
            }

            if (intoAnotherDrawing)
            {
                RaiseReaction("vlr-beginDeepClone", (object)null);
            }
            else
            {
                RaiseWithDatabase("vlr-beginDeepClone");
            }
        }

        /// <summary>
        /// Raises what ends a deep clone: <see cref="CadDocument.BeginDeepCloneTranslation"/> with <c>vlr-beginDeepCloneXlation</c> and
        /// <see cref="CadDocument.DeepCloneEnded"/> with <c>vlr-endDeepClone</c> where the copies were made (AutoCAD 2021, probe ev5: COPY,
        /// MIRROR, ROTATE, SCALE, -BLOCK, -WBLOCK, -INSERT of a file, an external reference attached, reloaded or bound, and XBIND each raise
        /// the pair once for each copy made, between the command's start and end), <see cref="CadDocument.DeepCloneAborted"/> with
        /// <c>vlr-abortDeepClone</c> where not.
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

        /// <summary>Raises <see cref="CadDocument.BeginInsert"/> and <c>vlr-beginInsert</c> (this drawing, the block's name, nil) before a file or the Clipboard's objects are brought in as a block.</summary>
        /// <param name="blockName">The block that is made or redefined; null for objects pasted as themselves.</param>
        /// <param name="fileName">The file; null for the Clipboard.</param>
        internal void RaiseInsertBegins(string blockName, string fileName)
        {
            if (Document.Hears(CadTransferEvent.BeginInsert))
            {
                Document.RaiseTransfer(CadTransferEvent.BeginInsert, new CadInsertEventArgs(blockName, fileName));
            }

            RaiseWithDatabase("vlr-beginInsert", blockName ?? string.Empty, null);
        }

        /// <summary>Raises <c>vlr-otherInsert</c> (this drawing, nil), which AutoCAD 2021 raises after <c>vlr-beginDeepClone</c> and before <c>vlr-beginDeepCloneXlation</c> of an insert.</summary>
        internal void RaiseInsertOther() => RaiseWithDatabase("vlr-otherInsert", (object)null);

        /// <summary>Raises <see cref="CadDocument.InsertEnded"/> and <c>vlr-endInsert</c> or, where it stopped, <see cref="CadDocument.InsertAborted"/> and <c>vlr-abortInsert</c>.</summary>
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

            RaiseWithDatabase(succeeded ? "vlr-endInsert" : "vlr-abortInsert");
        }

        /// <summary>Raises <c>vlr-wblockNotice</c> (this drawing), which AutoCAD 2021 raises first of a wblock, before <c>vlr-beginDeepClone</c>.</summary>
        internal void RaiseWblockNotice()
        {
            if (Document.Hears(CadTransferEvent.WblockNotice))
            {
                Document.RaiseTransfer(CadTransferEvent.WblockNotice, EventArgs.Empty);
            }

            RaiseWithDatabase("vlr-wblockNotice");
        }

        /// <summary>
        /// Raises the event that tells which of a block, objects or the whole drawing is about to be written
        /// (<see cref="CadDocument.BeginWblockBlock"/> and its sisters) with <c>vlr-beginWblockId</c> (this drawing, nil, the block record's
        /// handle as a whole number), <c>vlr-beginWblockPt</c> (this drawing, nil, the base point) or <c>vlr-beginWblock</c> (this drawing, nil), and
        /// then <c>vlr-otherWblock</c> (this drawing, nil). AutoCAD 2021 raises them after <c>vlr-beginDeepClone</c>.
        /// </summary>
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

            if (source == CadWriteBlockSource.Block)
            {
                RaiseWithOpenDatabase(
                    "vlr-beginWblockId",
                    Document.Database.BlockTable.Has(blockName)
                        ? HandleNumber(Document.Database.BlockTable[blockName].Handle)
                        : 0
                );
            }
            else if (source == CadWriteBlockSource.EntireDrawing)
            {
                RaiseWithOpenDatabase("vlr-beginWblock");
            }
            else if (_addedReactors != null && HearsReaction("vlr-beginWblockPt"))
            {
                RaiseWithOpenDatabase(
                    "vlr-beginWblockPt",
                    LispInterpreter.ListOf(new object[] { basePoint.X, basePoint.Y, basePoint.Z })
                );
            }

            RaiseWithOpenDatabase("vlr-otherWblock");
        }

        /// <summary>Raises <see cref="CadDocument.WblockEnded"/> and <c>vlr-endWblock</c> or, where nothing was written, <see cref="CadDocument.WblockAborted"/> and <c>vlr-abortWblock</c>.</summary>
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

            RaiseReaction(succeeded ? "vlr-endWblock" : "vlr-abortWblock", (object)null);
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

        /// <summary>
        /// Raises the end of an external reference operation, <see cref="CadDocument.XrefSubCommandEnd"/> or <see cref="CadDocument.XrefSubCommandAborted"/>,
        /// with the last phase of the reaction: 4 where the operation was done, and for an attach or an overlay that stopped 5 and 6 instead
        /// (AutoCAD 2021, probe ev5: Esc at the insertion point gave 0, 2, 3, 5, 6); a reload, unload, detach, bind or path whose references could
        /// not be done still gets the 4 (a reload of a file that is gone gave 0, 2, 6, 4).
        /// </summary>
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

            if (succeeded || !IsAttach(operation))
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
        /// Raises the start of one reference's turn: the second phase of the reaction of the operation (the phase can be given for what
        /// XBIND binds). Nothing of C# is raised here: an attach or a reload raises <see cref="CadDocument.XrefBeginAttached"/> in
        /// <see cref="RaiseXrefAttachBegins"/>.
        /// </summary>
        /// <param name="operation">The operation.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="handle">The handle of the reference's block record (the record bound, for XBIND), which AutoLISP is given as a whole number; null for an attach.</param>
        /// <param name="phase">The phase to give: 2, or 7 for a block and 8 for a layer that XBIND binds.</param>
        internal void RaiseXrefItemStarts(CadXrefOperation operation, string file, string handle, int phase = 2) =>
            RaiseXrefReaction(operation, phase, handle, file);

        /// <summary>
        /// Raises the end of one reference's turn for an operation that has no attach in it (unload, detach, bind, path, XBIND): the third phase
        /// where it was done, and where it was not (a reference that could not be reloaded) the sixth, as AutoCAD 2021 gave.
        /// </summary>
        /// <param name="operation">The operation.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="handle">The handle of the reference's block record, taken before the operation (a detach takes the record away); null for an attach.</param>
        /// <param name="succeeded">Whether the reference was done.</param>
        internal void RaiseXrefItemEnds(CadXrefOperation operation, string file, string handle, bool succeeded) =>
            RaiseXrefReaction(operation, succeeded ? XrefItemEnd : XrefAbortSecond, handle, file);

        /// <summary>
        /// Raises <see cref="CadDocument.XrefBeginAttached"/> and <c>vlr-beginAttach</c> (this drawing, the path the reference saves, nil), as
        /// AutoCAD 2021 does for an attach, an overlay and a reload, after the second phase and before the deep clone.
        /// </summary>
        /// <param name="name">The reference's block name.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="savedPath">The path the reference saves.</param>
        internal void RaiseXrefAttachBegins(string name, string file, string savedPath)
        {
            if (Document.Hears(CadTransferEvent.XrefBeginAttached))
            {
                Document.RaiseTransfer(CadTransferEvent.XrefBeginAttached, new CadXrefEventArgs(name, file));
            }

            RaiseWithDatabase("vlr-beginAttach", savedPath ?? string.Empty, null);
        }

        /// <summary>
        /// Raises what AutoLISP hears of a reference that is loaded: for an attach or an overlay the third phase, <c>vlr-otherAttach</c> and
        /// <c>vlr-endAttach</c>, for a reload <c>vlr-otherAttach</c>, the third phase and <c>vlr-endAttach</c> (AutoCAD 2021, probe ev5).
        /// </summary>
        /// <param name="operation">The operation: an attach, an overlay or a reload.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="handle">The handle of the reference's block record; null for an attach.</param>
        internal void RaiseXrefLoaded(CadXrefOperation operation, string file, string handle)
        {
            if (IsAttach(operation))
            {
                RaiseXrefReaction(operation, XrefItemEnd, handle, file);
                RaiseWithDatabase("vlr-otherAttach", (object)null);
            }
            else
            {
                RaiseWithDatabase("vlr-otherAttach", (object)null);
                RaiseXrefReaction(operation, XrefItemEnd, handle, file);
            }

            RaiseWithDatabase("vlr-endAttach");
        }

        /// <summary>
        /// Raises <see cref="CadDocument.XrefAttachEnded"/> where the reference is attached (for an attach, once its INSERT is in the drawing), or
        /// <see cref="CadDocument.XrefAttachAborted"/> where it was not. AutoLISP hears nothing of an abort here: AutoCAD 2021 raised none for an attach
        /// stopped by Esc, only the fifth and sixth phases of the operation.
        /// </summary>
        /// <param name="name">The reference's block name.</param>
        /// <param name="file">The drawing it shows.</param>
        /// <param name="succeeded">Whether the reference was attached or read again.</param>
        internal void RaiseXrefAttachEnds(string name, string file, bool succeeded)
        {
            CadTransferEvent which = succeeded ? CadTransferEvent.XrefAttachEnded : CadTransferEvent.XrefAttachAborted;

            if (Document.Hears(which))
            {
                Document.RaiseTransfer(which, new CadXrefEventArgs(name, file));
            }
        }

        private static bool IsAttach(CadXrefOperation operation) =>
            operation == CadXrefOperation.Attach || operation == CadXrefOperation.Overlay;

        /// <summary>
        /// Raises <c>vlr-xrefSubcommand...Item</c> of an operation with the parameters AutoCAD 2021 gives (probe ev5): the phase, then for
        /// an attach or an overlay <c>nil</c> at the start and the end and the file between, for the others 0 at the start and the end and the
        /// handle of the reference's block record as a whole number between; Path adds the saved path to the phases 2 and 3 and
        /// <c>nil</c> to the others as a last parameter.
        /// </summary>
        private void RaiseXrefReaction(CadXrefOperation operation, int phase, string handle, string file)
        {
            if (_addedReactors == null)
            {
                return;
            }

            bool between = phase != XrefStart && phase != XrefEnd && phase != XrefAbortFirst;

            // The phase 6 ends an attach with nil like the others; for a reference of another operation that could not be done it carries its handle.
            if (phase == XrefAbortSecond && IsAttach(operation))
            {
                between = false;
            }

            object second = IsAttach(operation)
                ? (between ? file : null)
                : (between ? (object)HandleNumber(handle) : 0);

            if (operation == CadXrefOperation.Path)
            {
                RaiseReaction("vlr-xrefSubcommandPathItem", phase, second, phase == 2 || phase == 3 ? file : null);
            }
            else
            {
                RaiseReaction("vlr-xrefSubcommand" + operation + "Item", phase, second);
            }
        }

        /// <summary>
        /// Raises a reaction of a wblock that AutoCAD gives two databases, the drawing written first and the drawing open second: nil for the
        /// written one (AutoLISP cannot be given it here), this drawing's object, then the parameters.
        /// </summary>
        private void RaiseWithOpenDatabase(string reaction, params object[] more)
        {
            if (_addedReactors == null || !HearsReaction(reaction))
            {
                return;
            }

            var parameters = new object[more.Length + 2];
            parameters[1] = ReactorObjects.DocumentObject;
            Array.Copy(more, 0, parameters, 2, more.Length);
            RaiseReaction(reaction, parameters);
        }

        /// <summary>Raises a reaction that AutoCAD gives a database first: this drawing's object, then the parameters; nothing is built where no reactor answers it.</summary>
        private void RaiseWithDatabase(string reaction, params object[] more)
        {
            if (_addedReactors == null || !HearsReaction(reaction))
            {
                return;
            }

            var parameters = new object[(more?.Length ?? 0) + 1];
            parameters[0] = ReactorObjects.DocumentObject;

            for (int i = 0; more != null && i < more.Length; i++)
            {
                parameters[i + 1] = more[i];
            }

            RaiseReaction(reaction, parameters);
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
