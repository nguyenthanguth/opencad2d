using System;
using System.Collections;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The saved states of a drawing's layers, as AutoCAD's <c>LayerStateManager</c>: saved, put back, renamed, deleted,
    /// written to and read from .las files.
    /// </summary>
    public sealed partial class LayerStateManager : RXObject
    {
        private readonly Database _database;

        /// <summary>Makes the manager of a drawing's states.</summary>
        /// <param name="database">The drawing.</param>
        public LayerStateManager(Database database)
            : base(true) => _database = database ?? throw new ArgumentNullException(nameof(database));

        private DxfDatabase Drawing => _database.Drawing;

        private DxfXrecord Find(string name) =>
            CadLayerStates.Find(Drawing, name) ?? throw new Exception(ErrorStatus.KeyNotFound);

        private void Write(Action write) =>
            StateWatch.Act(_database, () =>
                _database.Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () => Refusals.Run(write))
            );

        // What is about to be done to a state by a call of the tool's, told before it is.
        private void About(CadNotice kind, string name, string newName = null) =>
            _database.RaiseState(
                new CadNoticeEventArgs(
                    kind,
                    Drawing,
                    CadLayerStates.Find(Drawing, name)?.Handle,
                    CadLayerStates.NameOf(Drawing, name),
                    null,
                    newName
                ),
                false
            );

        private static void RequireName(string name)
        {
            if (!SymbolUtilityServices.IsName(name, false))
            {
                throw new Exception(ErrorStatus.InvalidKey);
            }
        }

        private DxfViewport Viewport(ObjectId id) =>
            id.IsNull
                ? null
                : id.Database.Find(id.Number) as DxfViewport ?? throw new Exception(ErrorStatus.NotThatKindOfClass);

        /// <summary>Gets the name of the state put back last; empty for none.</summary>
        public string LastRestoredLayerState =>
            CadLayerStates
                .Rows(Drawing, true)
                .Select(r => r.Name)
                .FirstOrDefault(n =>
                    (CadLayerStates.MaskOf(CadLayerStates.Find(Drawing, n).Data) & CadLayerStates.LastRestored) != 0
                )
            ?? string.Empty;

        /// <summary>Gets whether there is a state of a name.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where there is.</returns>
        public bool HasLayerState(string name) => CadLayerStates.Find(Drawing, name) != null;

        /// <summary>Gets the names of the states.</summary>
        /// <param name="bIncludeHidden">Whether the hidden ones are among them.</param>
        /// <param name="bIncludeXref">Whether those of attached drawings are.</param>
        /// <returns>The names.</returns>
        public ArrayList GetLayerStateNames(bool bIncludeHidden, bool bIncludeXref) =>
            new ArrayList(Drawing.LayerStateManager.GetLayerStateNames(bIncludeHidden, bIncludeXref).ToArray());

        /// <summary>Saves the layers as they stand; eDuplicateKey where a state has the name.</summary>
        /// <param name="name">The state's name.</param>
        /// <param name="mask">What is put back when the state is restored.</param>
        /// <param name="id">The viewport whose overrides are saved; null for none.</param>
        public void SaveLayerState(string name, LayerStateMasks mask, ObjectId id)
        {
            RequireName(name);

            if (HasLayerState(name))
            {
                throw new Exception(ErrorStatus.DuplicateKey);
            }

            DxfViewport viewport = Viewport(id);
            Write(() => CadLayerStates.Save(Drawing, name, string.Empty, (int)mask, viewport));
        }

        /// <summary>
        /// Puts the layers back as a state has them: what both the state's mask and <paramref name="clientMask"/> name, so
        /// that <see cref="LayerStateMasks.None"/> puts no property back, as in AutoCAD 2021.
        /// </summary>
        /// <param name="name">The state's name.</param>
        /// <param name="id">A viewport; null for the drawing.</param>
        /// <param name="undefinedLayerStatePolicy">Bit 1 turns off the layers the state has not.</param>
        /// <param name="clientMask">The properties put back.</param>
        public void RestoreLayerState(
            string name,
            ObjectId id,
            int undefinedLayerStatePolicy,
            LayerStateMasks clientMask
        )
        {
            DxfXrecord state = Find(name);
            int saved = CadLayerStates.MaskOf(state.Data);
            About(CadNotice.StateToBeRestored, name);
            Write(() =>
            {
                CadLayerStates.SetMask(state, saved & (int)clientMask);
                CadLayerStates.Restore(Drawing, name, (undefinedLayerStatePolicy & 1) != 0);
                CadLayerStates.SetMask(state, saved | CadLayerStates.LastRestored);
            });
        }

        /// <summary>Deletes a state.</summary>
        /// <param name="name">The state's name.</param>
        public void DeleteLayerState(string name)
        {
            Find(name);
            string found = CadLayerStates.NameOf(Drawing, name);
            About(CadNotice.StateToBeDeleted, name);
            Write(() => CadLayerStates.Delete(Drawing, found));
        }

        /// <summary>Gives a state another name.</summary>
        /// <param name="name">The name it has.</param>
        /// <param name="newName">The name it takes.</param>
        public void RenameLayerState(string name, string newName)
        {
            Find(name);
            RequireName(newName);
            string found = CadLayerStates.NameOf(Drawing, name);

            if (HasLayerState(newName) && !string.Equals(found, newName, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception(ErrorStatus.DuplicateKey);
            }

            About(CadNotice.StateToBeRenamed, name, newName);
            Write(() => CadLayerStates.Rename(Drawing, found, newName));
        }

        /// <summary>Gets what a state puts back.</summary>
        /// <param name="name">The state's name.</param>
        /// <returns>The properties.</returns>
        public LayerStateMasks GetLayerStateMask(string name) =>
            (LayerStateMasks)CadLayerStates.MaskOf(Find(name).Data);

        /// <summary>Sets what a state puts back.</summary>
        /// <param name="name">The state's name.</param>
        /// <param name="mask">The properties.</param>
        public void SetLayerStateMask(string name, LayerStateMasks mask)
        {
            DxfXrecord state = Find(name);
            int marks = CadLayerStates.MaskOf(state.Data) & ~0xFFFF;
            Write(() => CadLayerStates.SetMask(state, marks | (int)mask));
        }

        /// <summary>Gets the words that describe a state.</summary>
        /// <param name="name">The state's name.</param>
        /// <returns>The words.</returns>
        public string GetLayerStateDescription(string name) =>
            Find(name).Data.Where(g => g.TypeCode == 301).Select(g => g.Value).FirstOrDefault() ?? string.Empty;

        /// <summary>Sets the words that describe a state.</summary>
        /// <param name="name">The state's name.</param>
        /// <param name="description">The words.</param>
        public void SetLayerStateDescription(string name, string description)
        {
            DxfXrecord state = Find(name);
            Write(() => CadLayerStates.SetDescription(state, description));
        }

        /// <summary>Gets the names of the layers a state has, or of those it has not.</summary>
        /// <param name="name">The state's name.</param>
        /// <param name="bInvert">True for the drawing's layers that the state has not.</param>
        /// <returns>The names.</returns>
        public ArrayList GetLayerStateLayers(string name, bool bInvert)
        {
            string[] held = CadLayerStates.Layers(Drawing, Find(name).Data).Select(p => p.Key).ToArray();

            if (bInvert)
            {
                held = Drawing
                    .LayerTable.Where(l => !l.IsErased && !held.Contains(l.Name, StringComparer.OrdinalIgnoreCase))
                    .Select(l => l.Name)
                    .ToArray();
            }

            return new ArrayList(held);
        }

        /// <summary>Gets whether a state keeps what a viewport did its own way.</summary>
        /// <param name="name">The state's name.</param>
        /// <returns>True where it does.</returns>
        public bool LayerStateHasViewportData(string name) =>
            CadLayerStates
                .Layers(Drawing, Find(name).Data)
                .Any(p =>
                    p.Value.Any(g =>
                        g.TypeCode == 90
                        && (int.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture) & 0x20) != 0
                    )
                );

        /// <summary>Gets whether the layers stand as a state has them.</summary>
        /// <param name="name">The state's name.</param>
        /// <param name="idVp">A viewport; null for the drawing.</param>
        /// <returns>True where they do.</returns>
        public bool CompareLayerStateToDb(string name, ObjectId idVp)
        {
            Find(name);
            return CadLayerStates
                .Rows(Drawing, true)
                .Any(r => r.SameAsDrawing && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Gets the dictionary of the states; null where the drawing has none.</summary>
        /// <param name="createIfNotPresent">Whether it is made where there is none.</param>
        /// <returns>The id.</returns>
        public ObjectId LayerStatesDictionaryId(bool createIfNotPresent)
        {
            if (createIfNotPresent && CadLayerStates.Dictionary(Drawing) == null)
            {
                Write(() =>
                {
                    Drawing.LayerTable.CreateExtensionDictionary();
                    Drawing.LayerTable.ExtensionDictionary.SetAt("ACAD_LAYERSTATES", new DxfDBDictionary());
                });
            }

            return CadLayerStates.Dictionary(Drawing) is DxfDBDictionary states
                ? _database.IdOf(states)
                : ObjectId.Null;
        }

        /// <summary>Writes a state into a .las file.</summary>
        /// <param name="nameToExport">The state's name.</param>
        /// <param name="fileName">The file.</param>
        public void ExportLayerState(string nameToExport, string fileName)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileName);
            Find(nameToExport);
            System.IO.File.WriteAllText(fileName, CadLayerStates.ExportText(Drawing, nameToExport));
        }

        /// <summary>Copies a state of another drawing into this one.</summary>
        /// <param name="name">The state's name.</param>
        /// <param name="database">The drawing that has it.</param>
        public void ImportLayerStateFromDb(string name, Database database)
        {
            ArgumentNullException.ThrowIfNull(database);
            var other = new LayerStateManager(database);
            other.Find(name);
            string text = CadLayerStates.ExportText(database.Drawing, name);
            Write(() => CadLayerStates.Import(Drawing, text));
        }

        /// <summary>Reads the states of a .las file, each written anew where the drawing has one of its name.</summary>
        /// <param name="fileName">The file.</param>
        public void ImportLayerState(string fileName)
        {
            if (!System.IO.File.Exists(fileName))
            {
                throw new Exception(ErrorStatus.FileNotFound);
            }

            string text = System.IO.File.ReadAllText(fileName);
            bool read = false;
            Write(() => read = CadLayerStates.Import(Drawing, text) != null);

            if (!read)
            {
                throw new Exception(ErrorStatus.InvalidInput, Path.GetFileName(fileName) + " is no .las file.");
            }
        }
    }
}
