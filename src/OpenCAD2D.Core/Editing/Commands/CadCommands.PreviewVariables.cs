namespace OpenCAD2D
{
    /// <summary>
    /// The system variables of AutoCAD 2021 that set what is drawn under the cursor while a command waits, each with the range,
    /// the refusal and the start AutoCAD 2021 gives it (checked in its console and its window), kept by the app as AutoCAD keeps
    /// them in the registry. DRAGMODE 0 and 1 draw no ghost of the objects a command drags (MOVE, COPY, ROTATE, SCALE, MIRROR, grip
    /// edits, the block INSERT carries; 1 is AutoCAD's "only when DRAG is typed", and there is no DRAG) and COMMANDPREVIEW 0 draws no preview of the result of TRIM, EXTEND, BREAK, OFFSET, FILLET, CHAMFER and BLEND. DYNDIGRIP and
    /// DYNDIVIS set which dimensional input fields show while a grip is stretched and how many (see <c>MainViewModel.GripDimensionFields</c>).
    /// SELECTIONEFFECT 1 draws what the cursor is on with AutoCAD 2021's glow and 0 without it.
    /// DRAGP1, DRAGP2, SELECTIONAREA, SELECTIONAREAOPACITY, PREVIEWCREATIONTRANSPARENCY and the dynamic input variables
    /// DYNPIFORMAT, DYNPICOORDS, DYNPIVIS, DYNTOOLTIPS and DYNINFOTIPS keep their value for a routine that
    /// reads or sets them: the drawing of the window does not follow them yet. PREVIEWEFFECT is not here: AutoCAD 2021 has no such
    /// variable (getvar gives nil, SETVAR "Unknown variable name.").
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The key of DRAGMODE in <see cref="CadCommandSession.Remembered"/>: 0 no drag images, 1 only where DRAG is typed (there is none, so none), 2 automatic.</summary>
        internal const string DragModeKey = "dragmode";

        /// <summary>The key of COMMANDPREVIEW in <see cref="CadCommandSession.Remembered"/>: 1 previews the result of TRIM, EXTEND, BREAK, OFFSET, FILLET, CHAMFER and BLEND, 0 does not.</summary>
        internal const string CommandPreviewKey = "commandpreview";

        private static void AddPreviewVariablesTo(CadCommandRegistry registry)
        {
            AddPreview(registry, "DRAGMODE", 0, 2, 2);
            AddPreview(registry, "DRAGP1", 0, 32767, 5000);
            AddPreview(registry, "DRAGP2", 0, 32767, 10);
            AddPreview(registry, "SELECTIONEFFECT", 0, 1, 1);
            AddPreview(registry, "SELECTIONAREA", 0, 1, 1);
            AddPreview(registry, "SELECTIONAREAOPACITY", 0, 100, 25);
            AddPreview(registry, "COMMANDPREVIEW", 0, 1, 1);
            AddPreview(registry, "PREVIEWCREATIONTRANSPARENCY", 0, 90, 60);
            AddPreview(registry, "DYNPIFORMAT", 0, 1, 0);
            AddPreview(registry, "DYNPICOORDS", 0, 1, 0);
            AddPreview(registry, "DYNPIVIS", 0, 2, 1);
            AddPreview(registry, "DYNDIVIS", 0, 2, 1);
            AddPreview(registry, "DYNDIGRIP", 0, 31, 31);
            AddPreview(registry, "DYNTOOLTIPS", 0, 1, 1);
            AddPreview(registry, "DYNINFOTIPS", 0, 1, 1);
        }

        private static void AddPreview(CadCommandRegistry registry, string name, int least, int most, int start) =>
            registry.AddVariable(
                KeptWhole(name, least, most, name.ToLowerInvariant(), start).KeptIn(CadVariableStorage.App)
            );
    }
}
