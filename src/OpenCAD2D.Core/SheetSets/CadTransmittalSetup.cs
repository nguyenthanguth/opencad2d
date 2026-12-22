using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D.SheetSets
{
    /// <summary>What ETRANSMIT writes: AutoCAD's Transmittal package type.</summary>
    public enum CadTransmittalPackageType
    {
        /// <summary>A zip file.</summary>
        Zip,

        /// <summary>A folder holding the set of files.</summary>
        Folder,
    }

    /// <summary>How the package gets its name: AutoCAD's Transmittal file name.</summary>
    public enum CadTransmittalNameRule
    {
        /// <summary>The name is asked for.</summary>
        Prompt,

        /// <summary>The package of the setup's name replaces one that is there.</summary>
        Overwrite,

        /// <summary>A number is put after the name where one of that name is there.</summary>
        Increment,
    }

    /// <summary>Where the files go in the package: AutoCAD's Path options.</summary>
    public enum CadTransmittalPathOption
    {
        /// <summary>Use organized folder structure: a file under the root folder keeps its place, one outside it goes in <c>Files</c>.</summary>
        OrganizedFolders,

        /// <summary>Place all files in one folder.</summary>
        OneFolder,

        /// <summary>Keep files and folders as is: every folder of the file's path, the drive letter the first.</summary>
        KeepAsIs,
    }

    /// <summary>
    /// A transmittal setup of ETRANSMIT, AutoCAD 2021's Modify Transmittal Setup: what the package is, where it goes, how
    /// the files are laid out in it and what is done to the copies. A setup as made here is AutoCAD's <c>Standard</c> as
    /// OpenCAD2D keeps it: a zip beside the drawing, its name asked for, every file in one folder, the default plotter
    /// None and the fonts included.
    /// </summary>
    public sealed class CadTransmittalSetup
    {
        /// <summary>The name of the setup that is always there and cannot be renamed or deleted.</summary>
        public const string StandardName = "Standard";

        private string _name = StandardName;
        private string _fileVersion = string.Empty;
        private string _folder = string.Empty;
        private string _rootFolder = string.Empty;
        private string _description = string.Empty;

        /// <summary>Gets or sets the name the setup is chosen by.</summary>
        /// <exception cref="ArgumentException">Thrown when the name is null or blank.</exception>
        public string Name
        {
            get => _name;
            set
            {
                Guard.Argument(!string.IsNullOrWhiteSpace(value), nameof(Name), "A transmittal setup needs a name.");
                _name = value.Trim();
            }
        }

        /// <summary>Gets or sets whether a zip or a folder is written.</summary>
        public CadTransmittalPackageType PackageType { get; set; } = CadTransmittalPackageType.Zip;

        /// <summary>
        /// Gets or sets the version the drawings of the package are saved in (<c>AC1032</c> for AutoCAD 2018, <c>AC1015</c>
        /// for 2000), a DWG as a DWG and a DXF as a DXF; empty, the default, to keep each drawing's format.
        /// </summary>
        public string FileVersion
        {
            get => _fileVersion;
            set => _fileVersion = (value ?? string.Empty).Trim();
        }

        /// <summary>Gets or sets the folder the package is written in; empty, the default, for the drawing's folder.</summary>
        public string Folder
        {
            get => _folder;
            set => _folder = (value ?? string.Empty).Trim();
        }

        /// <summary>Gets or sets how the package is named.</summary>
        public CadTransmittalNameRule NameRule { get; set; } = CadTransmittalNameRule.Prompt;

        /// <summary>Gets or sets where the files go in the package.</summary>
        public CadTransmittalPathOption PathOption { get; set; } = CadTransmittalPathOption.OneFolder;

        /// <summary>Gets or sets the root of the organized folder structure; empty, the default, for the drawing's folder.</summary>
        public string RootFolder
        {
            get => _rootFolder;
            set => _rootFolder = (value ?? string.Empty).Trim();
        }

        /// <summary>Gets or sets "Set default plotter to 'None'" in every layout of the copies.</summary>
        public bool PlotterNone { get; set; } = true;

        /// <summary>Gets or sets "Bind external references" in the copy of the drawing.</summary>
        public bool BindExternalReferences { get; set; }

        /// <summary>Gets or sets whether binding merges by name (Insert) rather than renaming after the reference (Bind).</summary>
        public bool BindAsInsert { get; set; }

        /// <summary>Gets or sets "Purge drawings": what nothing uses is purged from the copies.</summary>
        public bool Purge { get; set; }

        /// <summary>Gets or sets "Include fonts".</summary>
        public bool IncludeFonts { get; set; } = true;

        /// <summary>Gets or sets "Include unloaded file references".</summary>
        public bool IncludeUnloaded { get; set; }

        /// <summary>Gets or sets the description of the setup.</summary>
        public string Description
        {
            get => _description;
            set => _description = value ?? string.Empty;
        }

        /// <summary>Makes a copy that can be changed on its own.</summary>
        /// <returns>The copy.</returns>
        public CadTransmittalSetup Clone() => (CadTransmittalSetup)MemberwiseClone();
    }

    /// <summary>
    /// The transmittal setups kept in the settings, <c>Standard</c> first and the others in the order of their names, and
    /// the one that is current.
    /// </summary>
    public sealed class CadTransmittalSetups
    {
        private readonly List<CadTransmittalSetup> _setups = new List<CadTransmittalSetup>
        {
            new CadTransmittalSetup(),
        };
        private string _current = CadTransmittalSetup.StandardName;

        /// <summary>Gets the setups.</summary>
        public IReadOnlyList<CadTransmittalSetup> All => _setups;

        /// <summary>Gets or sets the current setup; a name no setup has leaves it as it is.</summary>
        public CadTransmittalSetup Current
        {
            get => Find(_current) ?? _setups[0];
            set => _current = value != null && Find(value.Name) != null ? Find(value.Name).Name : _current;
        }

        /// <summary>Finds a setup by its name, letter case ignored.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The setup, or null.</returns>
        public CadTransmittalSetup Find(string name) =>
            _setups.FirstOrDefault(s => string.Equals(s.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>Adds a setup, or puts it in the place of the one of its name.</summary>
        /// <param name="setup">The setup.</param>
        /// <exception cref="ArgumentNullException">Thrown when the setup is null.</exception>
        public void Put(CadTransmittalSetup setup)
        {
            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            CadTransmittalSetup there = Find(setup.Name);

            if (there != null)
            {
                _setups[_setups.IndexOf(there)] = setup;
                return;
            }

            _setups.Add(setup);
            Sort();
        }

        /// <summary>Renames a setup. Standard is not renamed, and no name is taken twice.</summary>
        /// <param name="name">The setup's name.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>Whether it was renamed.</returns>
        public bool Rename(string name, string newName)
        {
            CadTransmittalSetup setup = Find(name);

            if (
                setup == null
                || IsStandard(setup)
                || string.IsNullOrWhiteSpace(newName)
                || (Find(newName) != null && Find(newName) != setup)
            )
            {
                return false;
            }

            bool current = Current == setup;
            setup.Name = newName;
            _current = current ? setup.Name : _current;
            Sort();
            return true;
        }

        /// <summary>Deletes a setup; Standard stays.</summary>
        /// <param name="name">The setup's name.</param>
        /// <returns>Whether it was deleted.</returns>
        public bool Remove(string name)
        {
            CadTransmittalSetup setup = Find(name);
            return setup != null && !IsStandard(setup) && _setups.Remove(setup);
        }

        /// <summary>Gets whether a setup is the Standard one.</summary>
        /// <param name="setup">The setup.</param>
        /// <returns>True for Standard.</returns>
        public static bool IsStandard(CadTransmittalSetup setup) =>
            string.Equals(setup?.Name, CadTransmittalSetup.StandardName, StringComparison.OrdinalIgnoreCase);

        private void Sort() =>
            _setups.Sort(
                (a, b) =>
                {
                    int standard = IsStandard(b).CompareTo(IsStandard(a));

                    if (standard != 0)
                    {
                        return standard;
                    }

                    int by = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return by != 0 ? by : string.CompareOrdinal(a.Name, b.Name);
                }
            );
    }
}
