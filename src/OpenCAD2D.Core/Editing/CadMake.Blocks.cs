using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    public static partial class CadMake
    {
        /// <summary>BEDIT on a block the drawing has: a name it has not is refused, not made, and neither is &lt;Current Drawing&gt;.</summary>
        private static IReadOnlyList<string> OpenBlockEditor(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "block").Trim();

            if (document.BlockEditor != null)
            {
                throw new InvalidOperationException(CadBlockEditor.NotAllowed);
            }

            if (!document.Database.BlockTable.Has(name))
            {
                throw new ArgumentException(
                    "The drawing has no block " + name + ": list_blocks shows the ones it has."
                );
            }

            Check(document.OpenBlockEditor(name));
            return new[] { document.BlockEditor.Name };
        }

        /// <summary>BCLOSE, saving the block first (BSAVE) where <c>save</c> is not false.</summary>
        private static IReadOnlyList<string> CloseBlockEditor(CadDocument document, CadMakeArgs args)
        {
            string name = document.BlockEditor?.Name;
            Check(document.CloseBlockEditor(args.Flag("save", true)));
            return new[] { name };
        }
    }
}
