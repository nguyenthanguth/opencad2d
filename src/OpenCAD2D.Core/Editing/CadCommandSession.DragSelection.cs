using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What a drag of the objects selected does where it is let go.</summary>
    internal enum CadDragAction
    {
        /// <summary>MOVE: the left button, and Move Here of the right button's menu.</summary>
        Move,

        /// <summary>COPY: the left button let go with Ctrl held, and Copy Here.</summary>
        Copy,

        /// <summary>Paste as Block of the right button's menu: the objects stay, a block of them goes where they are let go.</summary>
        PasteAsBlock,
    }

    public sealed partial class CadCommandSession
    {
        /// <summary>
        /// Gets the objects a drag of the selection takes, in ordinal order: those a command takes as selected before it
        /// (none with PICKFIRST 0 or while a command runs), without those on locked layers, which stay where they are.
        /// </summary>
        internal System.Collections.Generic.List<string> DraggedObjects()
        {
            if (IsRunning)
            {
                return new System.Collections.Generic.List<string>();
            }

            System.Collections.Generic.List<string> selected = PreSelectedFor(Registry.FindByName("MOVE"));
            System.Collections.Generic.List<string> taken = CadCommandContext.OnOpenLayers(Document, selected, out _);

            // The parameters and actions of the block open in the Block Editor are no entities: MOVE takes them as they are.
            foreach (string handle in selected)
            {
                if (Document.FindEntity(handle) == null)
                {
                    taken.Add(handle);
                }
            }

            taken.Sort(System.StringComparer.OrdinalIgnoreCase);
            return taken;
        }

        /// <summary>
        /// Carries out a drag of the objects selected, from the point pressed to the point the button was let go at: MOVE or
        /// COPY with those two points as its base and second point, or a block of the objects with the first as its base
        /// put at the second, as PASTEBLOCK puts one, the Clipboard left alone. One undo step; a box 30 by 20 dragged from
        /// (0, 0) to (100, 0) by <see cref="CadDragAction.Copy"/> leaves two of them 100 apart. No object snap or ortho
        /// applies. The command Enter repeats stays what it was.
        /// </summary>
        /// <param name="from">The point pressed, in drawing units.</param>
        /// <param name="to">The point let go at.</param>
        /// <param name="action">What to do.</param>
        /// <returns>False, nothing done, where a command runs or there is nothing to take.</returns>
        internal bool DragSelection(GeoPoint2 from, GeoPoint2 to, CadDragAction action)
        {
            ThrowIfInEventHandler(nameof(DragSelection));

            if (IsRunning || DraggedObjects().Count == 0)
            {
                return false;
            }

            if (action == CadDragAction.PasteAsBlock)
            {
                var paste = new CadCommand("PASTEBLOCK", c => CadCommands.DragAsBlock(c, from, to), true);
                Run(paste, PreSelectedFor(paste));
                return true;
            }

            CadCommand command = Registry.FindByName(action == CadDragAction.Copy ? "COPY" : "MOVE");
            Run(command, PreSelectedFor(command));

            if (IsRunning && Current == command)
            {
                Feed(from);
            }

            if (IsRunning && Current == command)
            {
                Feed(to);
            }

            // COPY's Copy mode Multiple asks for another second point: Enter is its Exit.
            if (IsRunning && Current == command)
            {
                Enter();
            }

            return true;
        }
    }
}
