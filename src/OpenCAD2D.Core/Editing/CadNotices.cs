using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>What <see cref="CadNotices"/> tells of.</summary>
    internal enum CadNotice
    {
        LayoutCreated,
        LayoutToBeRenamed,
        LayoutRenamed,
        LayoutToBeCopied,
        LayoutCopied,
        LayoutToBeRemoved,
        LayoutRemoved,
        StateCreated,
        StateToBeRenamed,
        StateRenamed,
        StateToBeRestored,
        StateRestored,
        StateToBeDeleted,
        StateDeleted,
    }

    /// <summary>One notice: the drawing, the object's handle and name, and what a copy or a rename makes of them.</summary>
    internal sealed class CadNoticeEventArgs : EventArgs
    {
        internal CadNoticeEventArgs(
            CadNotice kind,
            DxfDatabase database,
            string handle,
            string name,
            string newHandle,
            string newName
        )
        {
            Kind = kind;
            Database = database;
            Handle = handle;
            Name = name;
            NewHandle = newHandle;
            NewName = newName;
        }

        internal CadNotice Kind { get; }

        internal DxfDatabase Database { get; }

        internal string Handle { get; }

        internal string Name { get; }

        internal string NewHandle { get; }

        internal string NewName { get; }
    }

    /// <summary>
    /// Where a layout or a layer state is made, renamed, copied, restored or taken out, whoever asks it (a command, a tab, a
    /// dialog, LISP, a tool): what OpenCAD2D.Mgd raises the events of <c>LayoutManager</c> and <c>LayerStateManager</c> from.
    /// Told in the middle of the edit, on its thread; a drawing nobody shows is told of too, and the listener tells them apart.
    /// </summary>
    internal static class CadNotices
    {
        // Above 0 on a thread while a layout is taken out: what that makes of its own is not told.
        [ThreadStatic]
        private static int _quiet;

        internal static event EventHandler<CadNoticeEventArgs> Told;

        internal static void Tell(
            CadNotice kind,
            DxfDatabase database,
            string handle,
            string name,
            string newHandle = null,
            string newName = null
        )
        {
            if (_quiet == 0)
            {
                Told?.Invoke(null, new CadNoticeEventArgs(kind, database, handle, name, newHandle, newName));
            }
        }

        /// <summary>Tells nothing of what runs until the result is disposed.</summary>
        internal static IDisposable Quiet()
        {
            _quiet++;
            return new Loud();
        }

        /// <summary>Gives a layout a name and tells of it, where it is another.</summary>
        internal static void RenameLayout(DxfDatabase database, DxfLayout layout, string name)
        {
            string old = layout.LayoutName;

            if (string.Equals(old, name, StringComparison.Ordinal))
            {
                layout.LayoutName = name;
                return;
            }

            Tell(CadNotice.LayoutToBeRenamed, database, layout.Handle, old, newName: name);
            layout.LayoutName = name;
            Tell(CadNotice.LayoutRenamed, database, layout.Handle, old, newName: name);
        }

        private sealed class Loud : IDisposable
        {
            public void Dispose() => _quiet--;
        }
    }
}
