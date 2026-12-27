namespace OpenCAD2D
{
    // The settings of CAD standards, AutoCAD's CAD Standards Settings and the plug-ins of the STANDARDS window, kept per user.
    public sealed partial class GlobalSettings
    {
        private int _standardsNotification = 2;
        private string _standardsPreferredFile = string.Empty;

        /// <summary>
        /// Gets or sets how a standards violation is told while drawing, as AutoCAD's STANDARDSVIOLATION: 0 not at all, 1 an alert
        /// once the command that made it has ended, 2 the status bar icon and its balloon; 2 by default.
        /// </summary>
        /// <exception cref="System.ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int StandardsNotification
        {
            get => _standardsNotification;
            set => _standardsNotification = (int)Range(value, 0, 2, nameof(StandardsNotification));
        }

        /// <summary>
        /// Gets or sets whether CHECKSTANDARDS fixes, without asking, what has the name of a standard and other properties; off
        /// by default.
        /// </summary>
        public bool StandardsAutoFix { get; set; }

        /// <summary>Gets or sets whether CHECKSTANDARDS lists the problems marked to be ignored; off by default.</summary>
        public bool StandardsShowIgnored { get; set; }

        /// <summary>Gets or sets the standards file the automatic fixes take their values from; empty for any.</summary>
        public string StandardsPreferredFile
        {
            get => _standardsPreferredFile;
            set => _standardsPreferredFile = value ?? string.Empty;
        }

        /// <summary>Gets or sets whether CHECKSTANDARDS checks the dimension styles: on by default.</summary>
        public bool StandardsCheckDimensionStyles { get; set; } = true;

        /// <summary>Gets or sets whether CHECKSTANDARDS checks the layers: on by default.</summary>
        public bool StandardsCheckLayers { get; set; } = true;

        /// <summary>Gets or sets whether CHECKSTANDARDS checks the linetypes: on by default.</summary>
        public bool StandardsCheckLinetypes { get; set; } = true;

        /// <summary>Gets or sets whether CHECKSTANDARDS checks the multileader styles: on by default.</summary>
        public bool StandardsCheckMultileaderStyles { get; set; } = true;

        /// <summary>Gets or sets whether CHECKSTANDARDS checks the text styles: on by default.</summary>
        public bool StandardsCheckTextStyles { get; set; } = true;

        private void WriteStandards(JsonText w)
        {
            w.Open("standards");
            w.Value("notification", StandardsNotification);
            w.Value("autoFix", StandardsAutoFix);
            w.Value("showIgnored", StandardsShowIgnored);
            w.Value("preferredFile", _standardsPreferredFile);
            w.Value("checkDimensionStyles", StandardsCheckDimensionStyles);
            w.Value("checkLayers", StandardsCheckLayers);
            w.Value("checkLinetypes", StandardsCheckLinetypes);
            w.Value("checkMultileaderStyles", StandardsCheckMultileaderStyles);
            w.Value("checkTextStyles", StandardsCheckTextStyles);
            w.Close();
        }
    }
}
