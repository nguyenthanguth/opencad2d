using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>
    /// One sheet of a list to publish, as AutoCAD's <c>DsdEntry</c>: the drawing's file, the layout, the name the sheet goes
    /// by and the page setup it is plotted with in place of its own.
    /// </summary>
    public sealed class DsdEntry : RXObject, IDisposable
    {
        private string _drawing = string.Empty;
        private string _layout = string.Empty;
        private string _title = string.Empty;
        private string _setup = string.Empty;
        private string _setupDrawing = string.Empty;

        /// <summary>Makes a sheet with every name empty.</summary>
        public DsdEntry()
            : base(true) { }

        /// <summary>Gets or sets the drawing's file.</summary>
        public string DwgName
        {
            get => _drawing;
            set => _drawing = value ?? string.Empty;
        }

        /// <summary>Gets or sets the layout's name, or <c>Model</c>.</summary>
        public string Layout
        {
            get => _layout;
            set => _layout = value ?? string.Empty;
        }

        /// <summary>
        /// Gets or sets the sheet's name: the file of a sheet published by itself, and its name in the list. A sheet with an
        /// empty one, published by itself, is the file <c>.pdf</c>, as AutoCAD 2021 writes it.
        /// </summary>
        public string Title
        {
            get => _title;
            set => _title = value ?? string.Empty;
        }

        /// <summary>Gets or sets the page setup the sheet is plotted with; empty for the layout's own.</summary>
        public string Nps
        {
            get => _setup;
            set => _setup = value ?? string.Empty;
        }

        /// <summary>Gets or sets the drawing the page setup is taken from; empty for the sheet's own drawing.</summary>
        public string NpsSourceDwg
        {
            get => _setupDrawing;
            set => _setupDrawing = value ?? string.Empty;
        }

        /// <summary>Gets the path the sheet was first listed by, as a list read says it; empty for a sheet made in code.</summary>
        public string OriginalSheetPath { get; internal set; } = string.Empty;

        // What a list read said of the sheet beyond these, written back.
        internal CadDsdSection Read { get; set; }

        /// <summary>Gives a copy.</summary>
        /// <returns>The copy.</returns>
        public DsdEntry Copy() => (DsdEntry)MemberwiseClone();
    }

    /// <summary>
    /// The sheets of a list to publish, as AutoCAD's <c>DsdEntryCollection</c>. A sheet added is copied; the one the
    /// collection gives is its own, so that a change of it shows.
    /// </summary>
    public sealed class DsdEntryCollection : DisposableWrapper, ICollection, IDisposable
    {
        private readonly List<DsdEntry> _entries = new List<DsdEntry>();

        /// <summary>Makes an empty collection.</summary>
        public DsdEntryCollection() { }

        /// <summary>Gets how many sheets there are.</summary>
        public int Count => _entries.Count;

        /// <summary>Gets or sets the sheet at a place; a sheet set is copied.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The sheet.</returns>
        public DsdEntry this[int index]
        {
            get =>
                index < 0 ? throw new ArgumentOutOfRangeException(nameof(index))
                : index >= _entries.Count ? throw new InvalidOperationException()
                : _entries[index];
            set => _entries[index] = value.Copy();
        }

        /// <summary>Adds a copy of a sheet after the others.</summary>
        /// <param name="value">The sheet.</param>
        /// <returns>Its place.</returns>
        public int Add(DsdEntry value)
        {
            _entries.Add(value.Copy());
            return _entries.Count - 1;
        }

        /// <summary>Puts a copy of a sheet at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The sheet.</param>
        public void Insert(int index, DsdEntry value) => _entries.Insert(index, value.Copy());

        /// <summary>Takes the sheet at a place out; place 0 of an empty collection is nothing to take.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index)
        {
            if (index != 0 || _entries.Count > 0)
            {
                _entries.RemoveAt(index);
            }
        }

        /// <summary>Takes every sheet out.</summary>
        public void Clear() => _entries.Clear();

        /// <summary>Copies the sheets into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where to begin.</param>
        public void CopyTo(DsdEntry[] array, int index) => _entries.CopyTo(array, index);

        /// <summary>Gets what walks the sheets.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _entries.GetEnumerator();

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_entries).CopyTo(array, index);

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => _entries;

        internal IEnumerable<DsdEntry> Entries => _entries;

        internal DsdEntryCollection Copied()
        {
            var copy = new DsdEntryCollection();
            _entries.ForEach(e => copy.Add(e));
            return copy;
        }
    }

    /// <summary>
    /// A list of sheets and where they go, as AutoCAD's <c>DsdData</c>, read from and written to a .dsd file as AutoCAD 2021
    /// writes one, by the reader and writer of the app's Publish dialog. A tool hands it to
    /// <see cref="Publishing.Publisher.PublishExecute"/>.
    /// </summary>
    public sealed class DsdData : RXObject, IDisposable
    {
        private const string Version = "DWF6Version";
        private const string MinorVersionSection = "DWF6MinorVersion";
        private const string SheetPrefix = "DWF6Sheet:";
        private const string Target = "Target";
        private const string BlockData = "AutoCAD Block Data";
        private const string Properties = "SheetSet Properties";

        private DsdEntryCollection _entries = new DsdEntryCollection();
        private readonly List<(string Name, string Data)> _unrecognized = new List<(string, string)>();
        private CadDsdFile _read;
        private string _category = string.Empty;
        private string _destination = string.Empty;
        private string _log = string.Empty;
        private string _password = string.Empty;
        private string _project = string.Empty;
        private string _selectionSet = string.Empty;
        private string _sheetSet = string.Empty;

        /// <summary>Makes an empty list: DWF of one sheet, no copies, the name of the file asked for.</summary>
        public DsdData()
            : base(true) { }

        /// <summary>Gets or sets what the sheets go to: one file of each, or one of all, as PDF.</summary>
        public SheetType SheetType { get; set; }

        /// <summary>Gets or sets the file of all the sheets, where <see cref="SheetType"/> makes one; the list's <c>DWF=</c>.</summary>
        public string DestinationName
        {
            get => _destination;
            set => _destination = value ?? string.Empty;
        }

        /// <summary>Gets or sets the folder the files of the sheets are written to; the list's <c>OUT=</c>.</summary>
        public string ProjectPath
        {
            get => _project;
            set => _project = value ?? string.Empty;
        }

        /// <summary>Gets or sets the password, which is kept here and written to no list, as AutoCAD 2021 writes none.</summary>
        public string Password
        {
            get => _password;
            set => _password = value ?? string.Empty;
        }

        /// <summary>Gets or sets the log file's name. It is kept and written to the list; no log is written.</summary>
        public string LogFilePath
        {
            get => _log;
            set => _log = value ?? string.Empty;
        }

        /// <summary>Gets or sets the category.</summary>
        public string CategoryName
        {
            get => _category;
            set => _category = value ?? string.Empty;
        }

        /// <summary>Gets or sets the name of a selection set of sheets.</summary>
        public string SelectionSetName
        {
            get => _selectionSet;
            set => _selectionSet = value ?? string.Empty;
        }

        /// <summary>Gets or sets the sheet set's name.</summary>
        public string SheetSetName
        {
            get => _sheetSet;
            set => _sheetSet = value ?? string.Empty;
        }

        /// <summary>Gets or sets whether the sheets are of a sheet set.</summary>
        public bool IsSheetSet { get; set; }

        /// <summary>Gets or sets whether the sheets are alike.</summary>
        public bool IsHomogeneous { get; set; }

        /// <summary>Gets or sets how many copies a printer prints of each sheet; a file is written once.</summary>
        public int NoOfCopies { get; set; }

        /// <summary>Gets or sets whether each sheet is given the plot stamp.</summary>
        public bool PlotStampOn { get; set; }

        /// <summary>Gets or sets whether the name of the file of all the sheets is asked for as they are published.</summary>
        public bool PromptForDwfName { get; set; } = true;

        /// <summary>Gets or sets the major version: 1, which is what a list written says.</summary>
        public int MajorVersion { get; set; } = 1;

        /// <summary>Gets or sets the minor version; a list read or written says 1.</summary>
        public int MinorVersion { get; set; }

        /// <summary>Gets the names of the sections this program does not know, a name for each of their lines.</summary>
        public StringCollection UnrecognizedDataSectionNames => Strings(_unrecognized.Select(u => u.Name));

        /// <summary>Gets the lines of the sections this program does not know, beside their names.</summary>
        public StringCollection UnrecognizedDataSections => Strings(_unrecognized.Select(u => u.Data));

        /// <summary>Gets a copy of the sheets.</summary>
        /// <returns>The sheets.</returns>
        public DsdEntryCollection GetDsdEntryCollection() => _entries.Copied();

        /// <summary>Sets the sheets to copies of those given.</summary>
        /// <param name="entries">The sheets.</param>
        public void SetDsdEntryCollection(DsdEntryCollection entries) => _entries = entries.Copied();

        /// <summary>Adds lines of a section of a tool's own, written to the list under its name.</summary>
        /// <param name="sectionName">The section.</param>
        /// <param name="sectionData">Its lines, <c>key=value</c> each.</param>
        public void SetUnrecognizedData(string sectionName, string sectionData) =>
            _unrecognized.Add((sectionName ?? string.Empty, sectionData ?? string.Empty));

        /// <summary>Adds lines of sections of a tool's own, a name for each.</summary>
        /// <param name="sectionNames">The sections.</param>
        /// <param name="sectionData">Their lines.</param>
        /// <exception cref="ArgumentException">Thrown when the two are not as many, where AutoCAD 2021 stops.</exception>
        public void SetUnrecognizedData(StringCollection sectionNames, StringCollection sectionData)
        {
            if (sectionNames.Count != sectionData.Count)
            {
                throw new ArgumentException("A name for each section's data.", nameof(sectionData));
            }

            for (int i = 0; i < sectionNames.Count; i++)
            {
                SetUnrecognizedData(sectionNames[i], sectionData[i]);
            }
        }

        /// <summary>Gives a copy that changes apart from this one.</summary>
        /// <returns>The copy.</returns>
        public DsdData Copy()
        {
            var copy = new DsdData();
            copy.Take(ToFile(false));
            copy._entries = _entries.Copied();
            copy._password = _password;
            copy.MajorVersion = MajorVersion;
            copy.MinorVersion = MinorVersion;
            copy.SheetType = SheetType;
            copy.NoOfCopies = NoOfCopies;
            copy._unrecognized.Clear();
            copy._unrecognized.AddRange(_unrecognized);
            return copy;
        }

        /// <summary>Reads a list, in place of all this one holds.</summary>
        /// <param name="fileName">The file.</param>
        /// <exception cref="InvalidOperationException">Thrown when there is no such file or it is no list.</exception>
        public void ReadDsd(string fileName)
        {
            CadDsdFile file;

            try
            {
                file = CadDsdFile.Parse(Lisp.LispTextEncoding.DecodeDetected(File.ReadAllBytes(fileName)), false);
            }
            catch (System.Exception exception) when (IsFileFailure(exception))
            {
                throw new InvalidOperationException(exception.Message, exception);
            }

            Take(file);
        }

        /// <summary>Writes the list, replacing a file of the name.</summary>
        /// <param name="fileName">The file.</param>
        /// <exception cref="InvalidOperationException">Thrown when the file cannot be written.</exception>
        public void WriteDsd(string fileName)
        {
            if (fileName == null)
            {
                throw new InvalidOperationException("A list is written to a file.");
            }

            try
            {
                ToFile(true).Write(fileName);
            }
            catch (System.Exception exception) when (IsFileFailure(exception))
            {
                throw new InvalidOperationException(exception.Message, exception);
            }
        }

        private static bool IsFileFailure(System.Exception exception) =>
            exception is IOException
            || exception is UnauthorizedAccessException
            || exception is ArgumentException
            || exception is NotSupportedException
            || exception is FormatException;

        private static StringCollection Strings(IEnumerable<string> values)
        {
            var strings = new StringCollection();
            strings.AddRange(values.ToArray());
            return strings;
        }

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static int Number(string text) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;

        private static bool True(string text) => Is(text, "TRUE") || text == "1";

        private static string Said(bool value) => value ? "TRUE" : "FALSE";

        // Takes what a list says.
        internal void Take(CadDsdFile file)
        {
            _read = file;
            _unrecognized.Clear();
            _entries = new DsdEntryCollection();

            foreach (CadDsdSection section in file.Sections)
            {
                if (section.Name.StartsWith(SheetPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string setup = section.Get("Setup") ?? string.Empty;
                    int bar = setup.IndexOf('|');
                    _entries.Add(
                        new DsdEntry
                        {
                            Title = section.Name.Substring(SheetPrefix.Length),
                            DwgName = section.Get("DWG"),
                            Layout = section.Get("Layout"),
                            Nps = bar < 0 ? setup : setup.Substring(0, bar),
                            NpsSourceDwg = bar < 0 ? string.Empty : setup.Substring(bar + 1),
                            OriginalSheetPath = section.Get("OriginalSheetPath") ?? string.Empty,
                            Read = section,
                        }
                    );
                }
                else if (
                    !new[] { Version, MinorVersionSection, Target, BlockData, Properties }.Any(n => Is(n, section.Name))
                )
                {
                    foreach (KeyValuePair<string, string> pair in section.Pairs)
                    {
                        _unrecognized.Add((section.Name, pair.Key + "=" + pair.Value));
                    }
                }
            }

            CadDsdSection target = file.Find(Target);
            CadDsdSection properties = file.Find(Properties);
            string Of(CadDsdSection section, string key) => section?.Get(key) ?? string.Empty;
            SheetType = (SheetType)Number(Of(target, "Type"));
            _destination = Of(target, "DWF");
            _project = Of(target, "OUT");
            _password = string.Empty;
            IsSheetSet = True(Of(properties, "IsSheetSet"));
            IsHomogeneous = True(Of(properties, "IsHomogeneous"));
            _sheetSet = Of(properties, "SheetSet Name");
            NoOfCopies = Number(Of(properties, "NoOfCopies"));
            PlotStampOn = True(Of(properties, "PlotStampOn"));
            _selectionSet = Of(properties, "SelectionSetName");
            _category = Of(properties, "CategoryName");
            _log = Of(properties, "LogFilePath");
            string prompt = Of(properties, "PromptForDwfName");
            PromptForDwfName = prompt.Length == 0 || True(prompt);
            MajorVersion = 1;
            MinorVersion = 1;
        }

        // The list's sections in AutoCAD 2021's order. A list written has a section a name, the last sheet of a title taking
        // the place of one before it; a list to publish has every sheet.
        internal CadDsdFile ToFile(bool written)
        {
            var file = new CadDsdFile();

            CadDsdSection Kept(CadDsdSection from, string name)
            {
                var section = new CadDsdSection(name);

                if (from != null)
                {
                    foreach (KeyValuePair<string, string> pair in from.Pairs)
                    {
                        section.Add(pair.Key, pair.Value);
                    }
                }

                return section;
            }

            CadDsdSection Own(string name) => Kept(_read?.Find(name), name);

            void Default(CadDsdSection section, string key, string value)
            {
                if (section.Get(key) == null)
                {
                    section.Set(key, value);
                }
            }

            CadDsdSection version = Own(Version);
            version.Set("Ver", "1");
            file.Sections.Add(version);
            CadDsdSection minor = Own(MinorVersionSection);
            minor.Set("MinorVer", "1");
            file.Sections.Add(minor);

            var sheets = new List<CadDsdSection>();

            foreach (DsdEntry entry in _entries.Entries)
            {
                CadDsdSection section = Kept(entry.Read, SheetPrefix + entry.Title);
                section.Set("DWG", entry.DwgName);
                section.Set("Layout", entry.Layout);
                section.Set(
                    "Setup",
                    entry.Nps.Length == 0 || entry.NpsSourceDwg.Length == 0
                        ? entry.Nps
                        : entry.Nps + "|" + entry.NpsSourceDwg
                );
                section.Set("OriginalSheetPath", entry.OriginalSheetPath);
                Default(section, "Has Plot Port", "0");
                Default(section, "Has3DDWF", "0");
                int same = written ? sheets.FindIndex(s => Is(s.Name, section.Name)) : -1;

                if (same < 0)
                {
                    sheets.Add(section);
                }
                else
                {
                    sheets[same] = section;
                }
            }

            sheets.ForEach(file.Sections.Add);

            CadDsdSection target = Own(Target);
            target.Set("Type", ((int)SheetType).ToString(CultureInfo.InvariantCulture));
            target.Set("DWF", _destination);
            target.Set("OUT", _project);
            target.Set("PWD", string.Empty);
            file.Sections.Add(target);

            foreach (
                IGrouping<string, (string Name, string Data)> group in _unrecognized.GroupBy(
                    u => u.Name,
                    StringComparer.OrdinalIgnoreCase
                )
            )
            {
                var section = new CadDsdSection(group.Key);

                foreach ((string _, string data) in group)
                {
                    foreach (string line in data.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
                    {
                        int equals = line.IndexOf('=');

                        if (equals > 0)
                        {
                            section.Add(line.Substring(0, equals), line.Substring(equals + 1));
                        }
                    }
                }

                if (section.Pairs.Count > 0)
                {
                    file.Sections.Add(section);
                }
            }

            CadDsdSection blocks = Own(BlockData);
            Default(blocks, "IncludeBlockInfo", "0");
            Default(blocks, "BlockTmplFilePath", string.Empty);
            file.Sections.Add(blocks);

            CadDsdSection properties = Own(Properties);
            properties.Set("IsSheetSet", Said(IsSheetSet));
            properties.Set("IsHomogeneous", Said(IsHomogeneous));
            properties.Set("SheetSet Name", _sheetSet);
            properties.Set("NoOfCopies", NoOfCopies.ToString(CultureInfo.InvariantCulture));
            properties.Set("PlotStampOn", Said(PlotStampOn));
            Default(properties, "ViewFile", "FALSE");
            Default(properties, "JobID", "0");
            properties.Set("SelectionSetName", _selectionSet);
            Default(properties, "AcadProfile", string.Empty);
            properties.Set("CategoryName", _category);
            properties.Set("LogFilePath", _log);
            Default(properties, "IncludeLayer", "FALSE");
            Default(properties, "LineMerge", "FALSE");
            Default(properties, "CurrentPrecision", string.Empty);
            properties.Set("PromptForDwfName", Said(PromptForDwfName));

            foreach (
                string key in new[]
                {
                    "PwdProtectPublishedDWF",
                    "PromptForPwd",
                    "RepublishingMarkups",
                    "PublishSheetSetMetadata",
                    "PublishSheetMetadata",
                }
            )
            {
                Default(properties, key, "FALSE");
            }

            Default(properties, "3DDWFOptions", "0 0");
            file.Sections.Add(properties);
            return file;
        }
    }
}
