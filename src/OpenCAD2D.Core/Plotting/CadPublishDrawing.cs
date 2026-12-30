using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D
{
    /// <summary>
    /// A drawing a sheet list reads from its file: it is held only while the list has room for it, and read again when a
    /// sheet of it asks. What the list and the Publish dialog ask before a publish (the title, the layouts and the page
    /// setups) is noted as it is first read, so that asking them reads nothing.
    /// </summary>
    internal sealed class CadPublishDrawing
    {
        private readonly CadPublishList _list;
        private readonly Dictionary<string, object> _keys = new Dictionary<string, object>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly long _length;
        private readonly DateTime _written;
        private CadDocument _standIn;
        private long _measured;

        internal CadPublishDrawing(CadPublishList list, string path, CadDocument document)
        {
            _list = list;
            Path = path;
            Document = document;
            Title = document.Title;
            Stamp(path, out _length, out _written);
            Spaces = document
                .Spaces.Select(s => new Space(s.Name, s.IsModel, CadPlotSettings.CurrentPageSetupName(document, s)))
                .ToList();
            Layouts = CadSheetSetDrawings
                .SheetLayouts(document.Database)
                .Select(l => (l.Handle, l.LayoutName))
                .ToList();
            Setups = new CadImportedSetups(document.Database);
            Weight = WeightOf(path);
        }

        /// <summary>The full path of the file.</summary>
        internal string Path { get; }

        /// <summary>The drawing's name, as its title says it.</summary>
        internal string Title { get; }

        /// <summary>Model and the layouts, in the order of their tabs.</summary>
        internal IReadOnlyList<Space> Spaces { get; }

        /// <summary>The handle and name of each layout a sheet of a sheet set can be.</summary>
        internal IReadOnlyList<(string Handle, string Name)> Layouts { get; }

        /// <summary>The page setups the drawing has, by name and kind.</summary>
        internal CadImportedSetups Setups { get; }

        /// <summary>The drawing while it is held; null once it is let go.</summary>
        internal CadDocument Document { get; set; }

        /// <summary>The bytes of memory the held drawing is taken to weigh.</summary>
        internal long Weight { get; set; }

        /// <summary>When the drawing was last asked for.</summary>
        internal long Used { get; set; }

        /// <summary>Gets whether the file is gone, or written since the list read it.</summary>
        internal bool Changed
        {
            get
            {
                Stamp(Path, out long length, out DateTime written);
                return length != _length || written != _written;
            }
        }

        /// <summary>
        /// Weighs the held drawing with the external references it attaches, each file as <see cref="WeightOf"/> weighs a
        /// drawing: roughly what they hold once they are read. Weighed again only where it was asked for since.
        /// </summary>
        internal void Measure()
        {
            if (Document != null && _measured != Used)
            {
                _measured = Used;
                Weight = Math.Max(Weight, WeightOf(Path) + Document.Xrefs.ReferenceFiles().Sum(WeightOf));
            }
        }

        /// <summary>The drawing, read again from its file where it was let go; null where it cannot be read any more.</summary>
        internal CadDocument Open() => _list.Open(this);

        /// <summary>Whether the drawing has a space of a name: Model, or a layout.</summary>
        internal bool Has(string layoutName) =>
            string.Equals(layoutName, CadPublishSheet.ModelName, StringComparison.OrdinalIgnoreCase)
            || Spaces.Any(s => !s.IsModel && string.Equals(s.Name, layoutName, StringComparison.OrdinalIgnoreCase));

        /// <summary>The name of the page setup the layout of a sheet is set to; empty where it is set to none.</summary>
        internal string CurrentSetup(string layoutName) =>
            Spaces
                .FirstOrDefault(s =>
                    string.Equals(layoutName, CadPublishSheet.ModelName, StringComparison.OrdinalIgnoreCase)
                        ? s.IsModel
                        : !s.IsModel && string.Equals(s.Name, layoutName, StringComparison.OrdinalIgnoreCase)
                )
                ?.Setup
            ?? string.Empty;

        /// <summary>One object for a layout of the drawing however often it is read: what a tool is told a sheet's layout by.</summary>
        internal object KeyOf(string layoutName)
        {
            if (!_keys.TryGetValue(layoutName, out object key))
            {
                key = new object();
                _keys.Add(layoutName, key);
            }

            return key;
        }

        /// <summary>
        /// An empty drawing of the file's name, for what asks only where the drawing is: the plot style table of a sheet is
        /// looked for in the plot style folder and beside the drawing.
        /// </summary>
        internal CadDocument StandIn()
        {
            if (_standIn == null)
            {
                _standIn = CadDocument.From(new DxfDatabase("AC1032"), Path, true);
            }

            _standIn.PlotStyleFolder = _list.PlotStyleFolder;
            return _standIn;
        }

        /// <summary>
        /// The memory a drawing of a file is taken to need: twenty times a DWG's size and four times a DXF's, 200 000 lines
        /// being a DWG of 5.4 MB and some 108 MB read.
        /// </summary>
        internal static long WeightOf(string path)
        {
            Stamp(path, out long length, out _);
            return Math.Max(0L, length) * (CadDrawingFile.IsDwgName(path) ? 20L : 4L);
        }

        private static void Stamp(string path, out long length, out DateTime written)
        {
            length = -1L;
            written = DateTime.MinValue;

            try
            {
                var file = new FileInfo(path);

                if (file.Exists)
                {
                    length = file.Length;
                    written = file.LastWriteTimeUtc;
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("CadPublishDrawing: " + path + " could not be looked at.", exception);
            }
        }

        /// <summary>A space of the drawing as the list notes it.</summary>
        internal sealed class Space
        {
            internal Space(string name, bool isModel, string setup)
            {
                Name = name;
                IsModel = isModel;
                Setup = setup;
            }

            internal string Name { get; }

            internal bool IsModel { get; }

            internal string Setup { get; }
        }
    }

    /// <summary>
    /// The page setups of a drawing: those of a drawing that may still change are read from it each time, those of a file
    /// the list read are noted, so that the drawing need not be held for them.
    /// </summary>
    internal sealed class CadImportedSetups
    {
        private readonly DxfDatabase _live;
        private readonly IReadOnlyList<string> _names;
        private readonly Dictionary<string, bool> _isModel = new Dictionary<string, bool>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Dictionary<string, CadPlotSettings> _asModel = new Dictionary<string, CadPlotSettings>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Dictionary<string, CadPlotSettings> _asLayout = new Dictionary<string, CadPlotSettings>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>Notes the page setups of a drawing.</summary>
        internal CadImportedSetups(DxfDatabase database)
        {
            _names = CadPlotSettings.PageSetupNames(database);

            foreach (string name in _names)
            {
                _isModel[name] = CadPlotSettings.PageSetupIsModel(database, name);
                _asModel[name] = CadPlotSettings.ReadPageSetup(database, name, true);
                _asLayout[name] = CadPlotSettings.ReadPageSetup(database, name, false);
            }
        }

        private CadImportedSetups(DxfDatabase database, bool live)
        {
            _live = live ? database : null;
        }

        /// <summary>The page setups of an open drawing, read from it as they are asked for.</summary>
        internal static CadImportedSetups Of(DxfDatabase database) => new CadImportedSetups(database, true);

        internal IReadOnlyList<string> Names() => _live != null ? CadPlotSettings.PageSetupNames(_live) : _names;

        internal IReadOnlyList<string> Names(bool isModel) =>
            _live != null
                ? CadPlotSettings.PageSetupNames(_live, isModel)
                : _names.Where(n => _isModel[n] == isModel).ToList();

        internal bool IsModel(string name) =>
            _live != null
                ? CadPlotSettings.PageSetupIsModel(_live, name)
                : _isModel.TryGetValue(name.Trim(), out bool isModel) && isModel;

        internal CadPlotSettings Read(string name, bool isModel)
        {
            if (_live != null)
            {
                return CadPlotSettings.ReadPageSetup(_live, name, isModel);
            }

            return (isModel ? _asModel : _asLayout).TryGetValue(name.Trim(), out CadPlotSettings read)
                ? read?.Clone()
                : null;
        }
    }

    /// <summary>What a publish asks of a sheet whose drawing is let go, read while the drawing was held.</summary>
    internal sealed class CadSheetFacts
    {
        /// <summary>The settings of the sheet's page setup; null where the sheet is passed over.</summary>
        internal CadPlotSettings Settings { get; set; }

        /// <summary>The sheet's status as reading the settings leaves it.</summary>
        internal string Status { get; set; }

        /// <summary>The view a Display plot takes.</summary>
        internal DisplayBox Display { get; set; }

        /// <summary>Whether the plot area is empty.</summary>
        internal bool Empty { get; set; }
    }
}
