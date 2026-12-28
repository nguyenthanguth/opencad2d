namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The abilities an app announces in the <c>features</c> member of its hello answer, one word each: a client that wants an
    /// operation newer than the protocol's first words asks <see cref="CadApplication.Features"/> for the word instead of sending
    /// the request and reading an error. The protocol itself stays at version 1.
    /// </summary>
    /// <remarks>
    /// A package that adds an operation adds its word to <see cref="All"/>, one word to a line. An app of an older version sends no
    /// <c>features</c>, which a client reads as an empty list.
    /// </remarks>
    internal static class RemoteFeatures
    {
        /// <summary>The words this app announces, in the order they were added.</summary>
        public static readonly string[] All =
        {
            "objectsShallow",
            "block",
            "renderPng",
            "plotPdf",
            "publishPdf",
            "exportSvg",
            "saveCopy",
            "audit",
            "timings",
            "exportPath",
            "plotStyle",
            "ignoreSelection",
            "find",
            "hatchFromHandles",
            "undo",
            "redo",
            "undoGroup",
            "offsetThrough",
            "dryRun",
            "selectedHandles",
            "refuseLockedDelete",
            "dynamicBlocks",
            "makeDynamic",
            "editBlocks",
            "events",
            "tableNames",
            "undoGroupCancel",
            "queryDxfType",
            "work",
        };
    }
}
