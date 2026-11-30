namespace OpenCAD2D
{
    /// <summary>Where a system variable's value is kept: what the System Variables window says under "Kept in".</summary>
    internal enum CadVariableStorage
    {
        /// <summary>In the drawing, as the header or a table of the file holds it: LTSCALE, CLAYER, EXTMIN. Saved with the drawing.</summary>
        Drawing,

        /// <summary>By the app, in its settings file (Global settings): PICKBOX, SAVETIME. Kept from one run to the next.</summary>
        App,

        /// <summary>For this run only, as CTAB, HPNAME or CMDECHO: it starts again from its first value the next time.</summary>
        NotSaved,
    }
}
