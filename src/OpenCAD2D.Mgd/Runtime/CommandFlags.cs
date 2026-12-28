using System;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// How a command runs, with AutoCAD's numbers. OpenCAD2D follows <see cref="Transparent"/> and <see cref="UsePickSet"/>;
    /// the others are taken and change nothing yet.
    /// </summary>
    [Flags]
    public enum CommandFlags
    {
        /// <summary>A command of its own, not run inside another.</summary>
        Modal = 0,

        /// <summary>May run with an apostrophe at another command's prompt.</summary>
        Transparent = 1,

        /// <summary>Takes the objects selected before it was started.</summary>
        UsePickSet = 2,

        /// <summary>Redraws the selection and the grips.</summary>
        Redraw = 4,

        /// <summary>Not run in a perspective view.</summary>
        NoPerspective = 8,

        /// <summary>Not repeated by MULTIPLE.</summary>
        NoMultiple = 16,

        /// <summary>Not run in the Model tab.</summary>
        NoTileMode = 32,

        /// <summary>Not run in paper space.</summary>
        NoPaperSpace = 64,

        /// <summary>Not run in an OEM product.</summary>
        NoOem = 256,

        /// <summary>Runs only by its group's name.</summary>
        Undefined = 512,

        /// <summary>A command that is running.</summary>
        InProgress = 1024,

        /// <summary>Defined by AutoLISP.</summary>
        Defun = 2048,

        /// <summary>Runs in the stack of its caller.</summary>
        NoNewStack = 65536,

        /// <summary>Locks no document itself.</summary>
        NoInternalLock = 131072,

        /// <summary>Takes a read lock.</summary>
        DocReadLock = 524288,

        /// <summary>Takes the document alone.</summary>
        DocExclusiveLock = 1048576,

        /// <summary>Runs in the application context.</summary>
        Session = 2097152,

        /// <summary>May be interrupted.</summary>
        Interruptible = 4194304,

        /// <summary>Left out of the command history.</summary>
        NoHistory = 8388608,

        /// <summary>Makes no undo step.</summary>
        NoUndoMarker = 16777216,

        /// <summary>Not run in the Block Editor.</summary>
        NoBlockEditor = 33554432,

        /// <summary>Not recorded by the action recorder.</summary>
        NoActionRecording = 67108864,

        /// <summary>A macro of the action recorder.</summary>
        ActionMacro = 134217728,

        /// <summary>Infers no constraint.</summary>
        NoInferConstraint = 1073741824,

        /// <summary>Shows the dimensions of dynamic input.</summary>
        TempShowDynDimension = -2147483648,
    }
}
