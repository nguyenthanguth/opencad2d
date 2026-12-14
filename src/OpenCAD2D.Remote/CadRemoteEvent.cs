using System;
using System.Collections.Generic;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// One thing that happened in the app, as <see cref="CadApplication.GetEvents"/> reads it from the app's event log: a command
    /// started or ended, a line of AutoLISP ran, a system variable changed, an object was appended, modified or erased, a drawing was
    /// saved, opened or closed. Which of the words below are filled depends on the <see cref="Kind"/>; the others are null.
    /// </summary>
    /// <remarks>
    /// The kinds are <c>commandWillStart</c>, <c>commandEnded</c>, <c>commandCancelled</c>, <c>commandFailed</c>, <c>unknownCommand</c>
    /// (with <see cref="Command"/>), <c>lispWillStart</c> (with <see cref="Text"/>), <c>lispEnded</c>, <c>lispCancelled</c>,
    /// <c>systemVariableChanged</c> (with <see cref="Variable"/>), <c>objectAppended</c>, <c>objectModified</c>, <c>objectErased</c> (with
    /// <see cref="Handle"/>, <see cref="Cause"/> and either <see cref="Entity"/> or <see cref="Table"/> and <see cref="Name"/>; for an
    /// entity of a block definition also <see cref="Block"/>; <c>objectErased</c> has <see cref="Erased"/>), <c>beginSave</c>,
    /// <c>saveComplete</c> (with <see cref="File"/>), <c>abortSave</c>, <c>beginDeepClone</c>, <c>deepCloneEnded</c>, <c>deepCloneAborted</c>,
    /// <c>beginInsert</c>, <c>insertEnded</c>, <c>insertAborted</c> (with <see cref="Name"/>, the block, and <see cref="File"/>), <c>beginWblock</c> (with
    /// <see cref="Text"/> <c>block</c>, <c>objects</c> or <c>drawing</c>), <c>wblockEnded</c>, <c>wblockAborted</c> (with <see cref="Name"/> and <see cref="File"/>),
    /// <c>xrefSubCommandStart</c>, <c>xrefSubCommandEnd</c>, <c>xrefSubCommandAborted</c> (with <see cref="Text"/>, the operation in lower case, <see cref="Name"/>, the
    /// references' blocks parted by commas, and <see cref="File"/>, the first path), <c>documentCreated</c>, <c>documentToBeActivated</c>,
    /// <c>documentActivated</c>, <c>documentToBeDeactivated</c>, <c>documentToBeDestroyed</c>, <c>documentDestroyed</c> (with
    /// <see cref="File"/>) and <c>beginQuit</c> (no <see cref="Document"/>). They are the events plugins hear in the app; the idle
    /// event is not logged.
    /// </remarks>
    public sealed class CadRemoteEvent
    {
        internal CadRemoteEvent(
            long sequence,
            string kind,
            string document,
            string path,
            DateTime time,
            string command,
            string variable,
            string handle,
            string entity,
            string table,
            string name,
            string block,
            string cause,
            bool? erased,
            string file,
            string text
        )
        {
            Sequence = sequence;
            Kind = kind;
            Document = document;
            Path = path;
            Time = time;
            Command = command;
            Variable = variable;
            Handle = handle;
            Entity = entity;
            Table = table;
            Name = name;
            Block = block;
            Cause = cause;
            Erased = erased;
            File = file;
            Text = text;
        }

        /// <summary>Gets its number: 1 for the first event the app logged, then one more each; the number to give <see cref="CadApplication.GetEvents"/> as <c>since</c> to read what came after it.</summary>
        public long Sequence { get; }

        /// <summary>Gets what happened, as <c>commandWillStart</c> or <c>objectAppended</c>.</summary>
        public string Kind { get; }

        /// <summary>Gets the title of the drawing it happened in, as <c>A-101.dwg</c>; empty for <c>beginQuit</c>, which belongs to the app.</summary>
        public string Document { get; }

        /// <summary>Gets the full path of the drawing's file as the <c>documents</c> request gives it; empty where the drawing has no file yet, and for <c>beginQuit</c>. It tells two drawings of one name in different folders apart.</summary>
        public string Path { get; }

        /// <summary>Gets the time the app logged it, in UTC.</summary>
        public DateTime Time { get; }

        /// <summary>Gets the command's name in capitals, as <c>LINE</c>; for the command events, otherwise null.</summary>
        public string Command { get; }

        /// <summary>Gets the name of the system variable, as <c>CLAYER</c>; for <c>systemVariableChanged</c>, otherwise null.</summary>
        public string Variable { get; }

        /// <summary>Gets the handle of the object; for the object events, otherwise null.</summary>
        public string Handle { get; }

        /// <summary>Gets the DXF name of the entity, as <c>LINE</c>; for an object event about an entity. Null for a table record, and where the entity is no longer there to read: an <c>objectErased</c> by U, an entity taken out of a block definition.</summary>
        public string Entity { get; }

        /// <summary>Gets the table a record belongs to, as <c>LAYER</c>; for an object event about a table record, otherwise null.</summary>
        public string Table { get; }

        /// <summary>Gets the name of the table record, as <c>WALLS</c>; for an object event about a table record, otherwise null.</summary>
        public string Name { get; }

        /// <summary>Gets the name of the block definition the entity is inside; for an object event about such an entity, otherwise null.</summary>
        public string Block { get; }

        /// <summary>Gets what changed the drawing: <c>edit</c>, <c>undo</c>, <c>redo</c> or <c>rollback</c>; for the object events, otherwise null.</summary>
        public string Cause { get; }

        /// <summary>Gets whether the object was erased (true) or brought back (false, as U of an ERASE does); for <c>objectErased</c>, otherwise null.</summary>
        public bool? Erased { get; }

        /// <summary>Gets the file's full path; for <c>beginSave</c>, <c>saveComplete</c> and <c>documentDestroyed</c>, otherwise null.</summary>
        public string File { get; }

        /// <summary>Gets the first line of the form of AutoLISP, cut at 200 characters; for <c>lispWillStart</c>, otherwise null.</summary>
        public string Text { get; }
    }

    /// <summary>The events <see cref="CadApplication.GetEvents"/> read, and where to read on from.</summary>
    public sealed class CadRemoteEvents
    {
        internal CadRemoteEvents(IReadOnlyList<CadRemoteEvent> events, long next, bool dropped)
        {
            Events = events;
            Next = next;
            Dropped = dropped;
        }

        /// <summary>Gets the events, the oldest first, in the order of their <see cref="CadRemoteEvent.Sequence"/>.</summary>
        public IReadOnlyList<CadRemoteEvent> Events { get; }

        /// <summary>
        /// Gets the number to give <see cref="CadApplication.GetEvents"/> as <c>since</c> next time: that of the last event read where
        /// <c>max</c> was reached (read on for the rest), otherwise that of the last event the app has logged, so that events of other
        /// kinds than the ones asked for are not read twice.
        /// </summary>
        public long Next { get; }

        /// <summary>
        /// Gets whether events were lost: the app's log keeps the last 10 000 and went round since the caller last looked, or the
        /// number given is past the last event (the app was started again). The events returned are then the oldest the app still has.
        /// </summary>
        public bool Dropped { get; }
    }
}
