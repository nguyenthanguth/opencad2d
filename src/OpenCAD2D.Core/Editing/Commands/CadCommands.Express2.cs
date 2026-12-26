namespace OpenCAD2D
{
    /// <summary>The registry entries of the Express Tools commands added after the first eight.</summary>
    internal static partial class CadCommands
    {
        private static void AddMoreExpressTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("TCASE", TCase, true));
            registry.Add(new CadCommand("-TCASE", TCase, true));
            registry.Add(new CadCommand("TCIRCLE", TCircle, true));
            registry.Add(new CadCommand("TEXTFIT", TextFit, true));
            registry.Add(new CadCommand("TEXTMASK", TextMask, true));
            registry.Add(new CadCommand("TEXTUNMASK", TextUnmask, true));
            registry.Add(new CadCommand("EXTRIM", Extrim));
            registry.Add(new CadCommand("MOCORO", Mocoro, true));
            registry.Add(new CadCommand("BSCALE", BScale, true));
            registry.Add(new CadCommand("PSBSCALE", PsBScale, true));
            registry.Add(new CadCommand("PSTSCALE", PsTScale, true));
            registry.Add(new CadCommand("ALIGNSPACE", AlignSpace));
            registry.Add(new CadCommand("CLIPIT", ClipIt));
            registry.Add(new CadCommand("GETSEL", GetSel));
            registry.Add(new CadCommand("SSX", Ssx));
            registry.Add(new CadCommand("FASTSEL", FastSel));
            registry.Add(new CadCommand("FSMODE", FsMode));
            registry.Add(new CadCommand("QLATTACH", QlAttach));
            registry.Add(new CadCommand("QLATTACHSET", QlAttachSet));
            registry.Add(new CadCommand("QLDETACHSET", QlDetachSet));
            registry.Add(new CadCommand("BREAKLINE", BreakLine));
            registry.Add(new CadCommand("EXOFFSET", ExOffset, true));
            registry.Add(new CadCommand("SUPERHATCH", SuperHatch));
            registry.Add(new CadCommand("XLIST", XList));
            registry.Add(new CadCommand("-XLIST", XList));
            registry.Add(new CadCommand("DIMEX", DimEx));
            registry.Add(new CadCommand("DIMIM", DimIm));
            registry.Add(new CadCommand("BLOCKTOXREF", BlockToXref));
            registry.Add(new CadCommand("-BLOCKTOXREF", BlockToXref));
            registry.Add(new CadCommand("LAYOUTMERGE", LayoutMerge));
            registry.Add(new CadCommand("-LAYOUTMERGE", LayoutMerge));
        }
    }
}
