using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The user coordinate systems of a drawing open in the presenter, as AutoCAD keeps them: the current system of model
    /// space and that of paper space, up to ten earlier ones of each for UCS Previous, the named systems of the drawing's UCS
    /// table, and how the UCS icon is shown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// They are read from the drawing when first asked for: the current systems from the header (<c>$UCSORG</c>,
    /// <c>$UCSXDIR</c>, <c>$UCSYDIR</c>, <c>$UCSNAME</c> and the <c>$PUCS</c> ones of paper space), the named ones from the UCS
    /// table, and the UCS icon setting from the <c>*Active</c> VPORT record (group 74: bit 1 on, bit 2 at origin). As in
    /// AutoCAD 2021, a change of system is a step of the drawing's undo: every change (UCS in any of its forms,
    /// a named system saved, deleted or renamed) is one step named UCS, or part of the step of the command or group it is made
    /// in, and U takes it back with the earlier systems kept for UCS Previous, REDO puts it again. A 3point UCS, then World,
    /// then U, REDO and U gives back the 3point one with the World one in the list, as AutoCAD does. The drawing is given
    /// them when it is saved, the table, the header and the <c>*Active</c> VPORT written as AutoCAD writes them; one with
    /// nothing changed is saved with its own bytes.
    /// </para>
    /// <para>
    /// All the layouts share the one system of paper space the header keeps; AutoCAD keeps one in each layout as well.
    /// </para>
    /// </remarks>
    public sealed class CadUcsManager
    {
        private const int PreviousLimit = 10;

        private readonly CadDocument _document;
        private readonly SortedDictionary<string, CadUcs> _named = new SortedDictionary<string, CadUcs>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly SortedSet<string> _unread = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<CadUcs> _modelPrevious = new List<CadUcs>();
        private readonly List<CadUcs> _paperPrevious = new List<CadUcs>();

        // Whether each was changed since the drawing was opened, which a save writes; kept set by an undo, which writes the
        // system it goes back to again, as the drawing may have been saved with the one it left.
        private bool _modelChanged;
        private bool _paperChanged;
        private bool _tableChanged;
        private bool _iconChanged;

        // The systems and UCSICON bits as the drawing was opened or last saved, which IsModified is set against.
        private CadUcsState _saved;
        private int _savedIconBits;

        internal CadUcsManager(CadDocument document)
        {
            _document = document;
            DxfDatabase database = document.Database;

            foreach (DxfUcsTableRecord record in database.UcsTable)
            {
                CadUcs read = Read(record.Origin, record.XAxis, record.YAxis, record.Name);

                if (read == null || _named.ContainsKey(record.Name))
                {
                    _unread.Add(record.Name);
                }
                else
                {
                    _named.Add(record.Name, read);
                }
            }

            Model = Read(database.Ucsorg, database.Ucsxdir, database.Ucsydir, Listed(database.Ucsname)) ?? CadUcs.World;
            Paper = Read(database.Pucsorg, database.Pucsxdir, database.Pucsydir, Listed(database.Pucsname))
                ?? CadUcs.World;

            if (database.ViewportTable.Has("*Active"))
            {
                DxfViewportTableRecord active = database.ViewportTable["*Active"];
                _iconOn = active.IconEnabled;
                _iconAtOrigin = active.IconAtOrigin;
            }

            _saved = Capture();
            _savedIconBits = IconBits;
        }

        /// <summary>Raised when a current system, a named one or the icon changes.</summary>
        public event EventHandler Changed;

        /// <summary>Gets the current system of model space.</summary>
        public CadUcs Model { get; private set; }

        /// <summary>Gets the current system of paper space, which every layout shares.</summary>
        public CadUcs Paper { get; private set; }

        /// <summary>Gets the current system of the space the canvas shows.</summary>
        public CadUcs Current => CurrentOf(_document.WorkingSpace);

        /// <summary>
        /// Gets the system points are given in for the space the canvas shows: the current one, or the world where the current
        /// one is not parallel to the view (<see cref="CadUcs.IsPlanar"/>), as a system turned out of the plan read from a file.
        /// </summary>
        public CadUcs Working => WorkingOf(_document.WorkingSpace);

        /// <summary>Gets the named systems, in ordinal order of their names, letters of either case the same.</summary>
        public IReadOnlyList<CadUcs> Named => new List<CadUcs>(_named.Values);

        /// <summary>Gets or sets whether the UCS icon is shown (UCSICON ON and OFF, bit 1 of the <c>*Active</c> VPORT's group 74); read from the drawing on open and written on save, on until set as AutoCAD's.</summary>
        public bool IconOn
        {
            get => _iconOn;
            set => ChangeIcon(ref _iconOn, value);
        }

        private bool _iconOn = true;

        /// <summary>Gets or sets whether the UCS icon is drawn at the origin of the system where the origin is in view (UCSICON ORigin, bit 2 of the <c>*Active</c> VPORT's group 74), else at the lower left corner (Noorigin); read from the drawing on open and written on save, at the origin until set.</summary>
        public bool IconAtOrigin
        {
            get => _iconAtOrigin;
            set => ChangeIcon(ref _iconAtOrigin, value);
        }

        private bool _iconAtOrigin = true;

        /// <summary>Gets the UCSICON system variable value: bit 1 for <see cref="IconOn"/>, bit 2 for <see cref="IconAtOrigin"/> (0 to 3).</summary>
        internal int IconBits => (_iconOn ? 1 : 0) | (_iconAtOrigin ? 2 : 0);

        /// <summary>Sets <see cref="IconOn"/> and <see cref="IconAtOrigin"/> from the UCSICON bits (0 to 3), raising <see cref="Changed"/> once if either changed.</summary>
        internal void SetIconBits(int bits)
        {
            bool on = (bits & 1) != 0;
            bool atOrigin = (bits & 2) != 0;

            if (_iconOn != on || _iconAtOrigin != atOrigin)
            {
                _iconOn = on;
                _iconAtOrigin = atOrigin;
                _iconChanged = true;
                Raise();
            }
        }

        /// <summary>The edit record that replays a change of <see cref="IconBits"/> on undo and redo, shared by the UCSICON system variable and the UCSICON command.</summary>
        internal CadEditRecord IconBitsRecord(int bits)
        {
            int was = IconBits;
            return new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                CadDocument.UcsIconProperty,
                was.ToString(CultureInfo.InvariantCulture),
                bits.ToString(CultureInfo.InvariantCulture)
            )
            {
                Replay = ReplayIcon(was, bits),
            };
        }

        /// <summary>
        /// Turns the UCS icon on or off as one undo step of the drawing, or part of the step of the group open, as AutoCAD 2021's
        /// UCSICON and the UCS dialog do: U puts it back, and the drawing is modified. Nothing is recorded where it stays as it was.
        /// </summary>
        /// <param name="on">Whether the icon is shown.</param>
        /// <param name="stepName">The name of the undo step where recorded outside an open group.</param>
        /// <returns>What came of the edit: done, with no record where the setting did not change.</returns>
        internal CadEditResult ChangeIconOn(bool on, string stepName = CadDocument.UcsIconProperty) =>
            ChangeIconBits((IconBits & ~1) | (on ? 1 : 0), stepName);

        /// <summary>
        /// Puts the UCS icon at the origin or at the lower left corner as one undo step, as <see cref="ChangeIconOn"/> does.
        /// </summary>
        /// <param name="atOrigin">Whether it is drawn at the origin of the system where that is in view.</param>
        /// <param name="stepName">The name of the undo step where recorded outside an open group.</param>
        /// <returns>What came of the edit: done, with no record where the setting did not change.</returns>
        internal CadEditResult ChangeIconAtOrigin(bool atOrigin, string stepName = CadDocument.UcsIconProperty) =>
            ChangeIconBits((IconBits & ~2) | (atOrigin ? 2 : 0), stepName);

        /// <summary>Changes <see cref="IconBits"/> as one undo step (or part of the group open) using the same replay as <see cref="IconBitsRecord"/>.</summary>
        private CadEditResult ChangeIconBits(int bits, string stepName)
        {
            int was = IconBits;
            return _document.ApplySetting(
                stepName,
                CadDocument.UcsIconProperty,
                () => IconBits.ToString(CultureInfo.InvariantCulture),
                () => SetIconBits(bits),
                ReplayIcon(was, bits),
                false
            );
        }

        private static Action<CadDocument, bool> ReplayIcon(int was, int bits) =>
            (document, forward) => document.Ucs.SetIconBits(forward ? bits : was);

        /// <summary>Gets or sets whether the UCS icon can be selected (UCSSELECTMODE, "Allow Selecting UCS icon" of the UCS dialog); on until set, as AutoCAD's. The presenter draws the icon and does not select it, so the setting is kept and changes nothing else.</summary>
        public bool IconSelectable
        {
            get => _iconSelectable;
            set => Change(ref _iconSelectable, value);
        }

        private bool _iconSelectable = true;

        /// <summary>Gets or sets whether each viewport keeps its own UCS (UCSVP, "Save UCS with viewport" of the UCS dialog); on until set, as AutoCAD's. A space has one view here, so the setting is kept and changes nothing else.</summary>
        public bool SaveWithViewport
        {
            get => _saveWithViewport;
            set => Change(ref _saveWithViewport, value);
        }

        private bool _saveWithViewport = true;

        /// <summary>Gets or sets whether the view goes to the plan of the system when it changes (UCSFOLLOW, "Update view to Plan when UCS is changed" of the UCS dialog); off until set, as AutoCAD's. The view of the presenter is not turned, so the setting is kept and changes nothing else.</summary>
        public bool FollowToPlan
        {
            get => _followToPlan;
            set => Change(ref _followToPlan, value);
        }

        private bool _followToPlan;

        /// <summary>Gets whether the systems or the UCS icon differ from those the drawing was opened or last saved with: a change taken back by U is none.</summary>
        public bool IsModified => !Capture().SameAs(_saved) || IconBits != _savedIconBits;

        /// <summary>Gets the current system of a space: <see cref="Model"/> for model space, <see cref="Paper"/> for a layout.</summary>
        /// <param name="space">The space.</param>
        /// <returns>The system.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the space is null.</exception>
        public CadUcs CurrentOf(CadSpace space)
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            return space.IsModel ? Model : Paper;
        }

        /// <summary>Gets the system points are given in for a space, as <see cref="Working"/> says.</summary>
        /// <param name="space">The space.</param>
        /// <returns>The system.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the space is null.</exception>
        public CadUcs WorkingOf(CadSpace space)
        {
            CadUcs current = CurrentOf(space);
            return current.IsPlanar ? current : CadUcs.World;
        }

        /// <summary>Gets the named system of a name, letters of either case the same; null for none.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The system.</returns>
        public CadUcs Find(string name) =>
            name != null && _named.TryGetValue(name.Trim(), out CadUcs found) ? found : null;

        /// <summary>
        /// Makes a system current in the space the canvas shows, the one it replaces kept for <see cref="Previous"/>, ten at
        /// most. As in AutoCAD the current system is kept every time, a system of the same origin and axes as the current one,
        /// to the tolerance of <see cref="Tolerance.Default"/>, included: UCS World in the World UCS adds one more World for
        /// UCS Previous to give back.
        /// </summary>
        /// <param name="ucs">The system.</param>
        /// <exception cref="ArgumentNullException">Thrown when the system is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the system is not parallel to the view.</exception>
        public void SetCurrent(CadUcs ucs)
        {
            if (ucs == null)
            {
                throw new ArgumentNullException(nameof(ucs));
            }

            if (!ucs.IsPlanar)
            {
                throw new ArgumentException(
                    "The UCS " + ucs + " is not parallel to the view, which shows the drawing from above.",
                    nameof(ucs)
                );
            }

            Record(() =>
            {
                bool model = _document.WorkingSpace.IsModel;
                CadUcs now = model ? Model : Paper;
                Remember(model, now);

                if (
                    !(
                        now.IsSameAs(ucs, Tolerance.Default)
                        && string.Equals(now.Name, ucs.Name, StringComparison.Ordinal)
                    )
                )
                {
                    Put(model, ucs);
                }
            });
        }

        /// <summary>
        /// Makes a change of the systems one undo step, or part of the step of the group open (a command's, a routine's): the
        /// systems as they are before and after are kept, and U and REDO put them back by those, the drawing left alone. The
        /// step is recorded where the change leaves the systems as they were too, as UCS World in the World UCS adds a World
        /// to the list for UCS Previous.
        /// </summary>
        /// <param name="change">Makes the change.</param>
        /// <returns>False where the document refused it, after an edit of the group open failed.</returns>
        private bool Record(Action change)
        {
            CadUcsState before = Capture();
            CadUcsState after = null;
            return _document
                .RecordSetting(
                    CadDocument.UcsProperty,
                    CadDocument.UcsProperty,
                    () => Capture().Describe(),
                    () =>
                    {
                        change();
                        after = Capture();
                    },
                    (document, forward) => document.Ucs.Apply(forward ? after : before),
                    false,
                    true
                )
                .Succeeded;
        }

        private CadUcsState Capture() =>
            new CadUcsState(Model, Paper, _modelPrevious.ToArray(), _paperPrevious.ToArray(), _named);

        /// <summary>Puts the systems back as a step undone or redone left them; the drawing is given them at the next save.</summary>
        private void Apply(CadUcsState state)
        {
            Model = state.Model;
            Paper = state.Paper;
            _modelPrevious.Clear();
            _modelPrevious.AddRange(state.ModelPrevious);
            _paperPrevious.Clear();
            _paperPrevious.AddRange(state.PaperPrevious);
            _named.Clear();

            foreach (CadUcs ucs in state.Named)
            {
                _named.Add(ucs.Name, ucs);
            }

            Raise();
        }

        /// <summary>Keeps the current system of a space for <see cref="Previous"/>, the oldest dropped past ten.</summary>
        private void Remember(bool model, CadUcs now)
        {
            List<CadUcs> previous = model ? _modelPrevious : _paperPrevious;
            previous.Add(now);

            if (previous.Count > PreviousLimit)
            {
                previous.RemoveAt(0);
            }
        }

        // The system of model space when the Block Editor opened, and the earlier ones then kept with it on top.
        private CadUcs _beforeEditor;
        private CadUcs _modelBeforeEditor;
        private CadUcs[] _previousInEditor;
        private bool _wasModifiedBeforeEditor;

        /// <summary>
        /// The Block Editor opens, as AutoCAD 2021's does: model space works in the World UCS, the system it had kept for
        /// <see cref="Previous"/>. It is no step of undo: the editor's own steps are, and closing it puts the system back.
        /// </summary>
        internal void EnterBlockEditor()
        {
            _wasModifiedBeforeEditor = IsModified;
            _modelBeforeEditor = Model;
            Remember(true, Model);
            _beforeEditor = Model.Name == null ? Model : Model.WithName(null);
            _previousInEditor = _modelPrevious.ToArray();
            Put(true, CadUcs.World);
        }

        /// <summary>
        /// The Block Editor closes, saved or not: the system model space had when it opened is current again, with the name
        /// dropped as AutoCAD's UCSNAME is, and UCS Previous gives the World UCS first, then that system. The earlier systems
        /// are those kept when the editor opened, whatever a discard replayed since. A drawing that was unmodified, and whose system
        /// had no name, stays unmodified.
        /// </summary>
        internal void LeaveBlockEditor()
        {
            if (_beforeEditor == null)
            {
                return;
            }

            _modelPrevious.Clear();
            _modelPrevious.AddRange(_previousInEditor);
            Remember(true, CadUcs.World);
            Put(true, _beforeEditor);

            // The earlier systems are kept in memory and written nowhere: an editor that left the system as it found it, and
            // the drawing as unmodified, leaves it so.
            if (!_wasModifiedBeforeEditor && ReferenceEquals(Model, _modelBeforeEditor))
            {
                _saved = Capture();
            }

            _beforeEditor = null;
            _modelBeforeEditor = null;
            _previousInEditor = null;
        }

        /// <summary>Makes the system current before the last change current again in the space the canvas shows, as UCS Previous.</summary>
        /// <returns>False where there is none.</returns>
        public bool Previous()
        {
            bool model = _document.WorkingSpace.IsModel;
            List<CadUcs> previous = model ? _modelPrevious : _paperPrevious;

            if (previous.Count == 0)
            {
                return false;
            }

            return Record(() =>
            {
                // A system whose name was deleted or given to another since comes back with none.
                CadUcs back = previous[previous.Count - 1];
                previous.RemoveAt(previous.Count - 1);
                Put(model, Resolved(back));
            });
        }

        /// <summary>The system UCS Previous would make current in the space the canvas shows, as <see cref="Previous"/> gives it; null where there is none.</summary>
        internal CadUcs PeekPrevious()
        {
            List<CadUcs> previous = _document.WorkingSpace.IsModel ? _modelPrevious : _paperPrevious;
            return previous.Count == 0 ? null : Resolved(previous[previous.Count - 1]);
        }

        /// <summary>A system kept for UCS Previous as it comes back: the named one of its name where that is still the same system, else with no name.</summary>
        private CadUcs Resolved(CadUcs back)
        {
            CadUcs named = back.Name == null ? null : Find(back.Name);
            return named != null && named.IsSameAs(back, Tolerance.Default) ? named
                : back.Name == null ? back
                : back.WithName(null);
        }

        /// <summary>Saves the current system of the space the canvas shows under a name, replacing a named system of that name, and names the current system so, as UCS Save; the system as it was, unnamed, is kept for <see cref="Previous"/> first, as AutoCAD does.</summary>
        /// <param name="name">The name.</param>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is one AutoCAD does not take, or that of a system of the file the presenter could not read.</exception>
        public void Save(string name)
        {
            string checkedName = CheckName(name);
            Record(() =>
            {
                CadUcs saved = Current.WithName(checkedName);
                _named.Remove(checkedName);
                _named.Add(checkedName, saved);
                _tableChanged = true;
                Remember(_document.WorkingSpace.IsModel, Current);
                Put(_document.WorkingSpace.IsModel, saved);
            });
        }

        /// <summary>Makes a named system current in the space the canvas shows, as UCS Restore.</summary>
        /// <param name="name">The name, letters of either case the same.</param>
        /// <returns>False, nothing changed, where there is no system of the name or it is not parallel to the view.</returns>
        public bool Restore(string name)
        {
            CadUcs found = Find(name);

            if (found == null || !found.IsPlanar)
            {
                return false;
            }

            SetCurrent(found);
            return true;
        }

        /// <summary>Deletes a named system, as UCS Delete; a current system of that name is left with none, as AutoCAD's *NO NAME*.</summary>
        /// <param name="name">The name, letters of either case the same.</param>
        /// <returns>False where there is no system of the name.</returns>
        public bool Delete(string name)
        {
            CadUcs found = Find(name);

            if (found == null)
            {
                return false;
            }

            return Record(() =>
            {
                _named.Remove(found.Name);
                _tableChanged = true;
                NameCurrent(found.Name, null);
                Raise();
            });
        }

        /// <summary>Renames a named system, as the UCS dialog does; a current system of that name takes the new one.</summary>
        /// <param name="name">The name, letters of either case the same.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>False where there is no system of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the new name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the new name is one AutoCAD does not take, or another system's.</exception>
        public bool Rename(string name, string newName)
        {
            CadUcs found = Find(name);

            if (found == null)
            {
                return false;
            }

            string checkedName = CheckName(newName);

            if (
                !string.Equals(checkedName, found.Name, StringComparison.OrdinalIgnoreCase)
                && _named.ContainsKey(checkedName)
            )
            {
                throw new ArgumentException(
                    "There is a UCS named " + checkedName + " already, letters of either case the same.",
                    nameof(newName)
                );
            }

            return Record(() =>
            {
                _named.Remove(found.Name);
                _named.Add(checkedName, found.WithName(checkedName));
                _tableChanged = true;
                NameCurrent(found.Name, checkedName);
                Raise();
            });
        }

        /// <summary>Whether the drawing has a UCS of the name the presenter could not read and keeps as it is, so that no system can take the name.</summary>
        internal bool KeepsUnread(string name) => name != null && _unread.Contains(name.Trim());

        /// <summary>
        /// Puts the named systems as the UCS dialog leaves them, renames, deletions and saves together, in the one step the
        /// command's group is: the current systems follow the name their system has after it, or lose it where it is gone.
        /// </summary>
        /// <param name="after">Each named system the dialog leaves, with the name it had in the drawing, null for one saved by the dialog.</param>
        internal void ReplaceNamed(IReadOnlyList<KeyValuePair<string, CadUcs>> after)
        {
            Record(() =>
            {
                var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _named.Clear();

                foreach (KeyValuePair<string, CadUcs> pair in after)
                {
                    _named.Add(pair.Value.Name, pair.Value);

                    if (pair.Key != null)
                    {
                        renamed[pair.Key] = pair.Value.Name;
                    }
                }

                _tableChanged = true;
                Model = Followed(Model, renamed, ref _modelChanged);
                Paper = Followed(Paper, renamed, ref _paperChanged);
                Raise();
            });
        }

        /// <summary>A current system with the name its system has after a rename or deletion.</summary>
        private static CadUcs Followed(CadUcs current, Dictionary<string, string> renamed, ref bool changed)
        {
            if (current.Name == null)
            {
                return current;
            }

            renamed.TryGetValue(current.Name, out string name);

            if (string.Equals(name, current.Name, StringComparison.Ordinal))
            {
                return current;
            }

            changed = true;
            return current.WithName(name);
        }

        /// <summary>Writes the systems and the UCS icon into the drawing as AutoCAD writes them, where one has changed: the UCS table, the header and the <c>*Active</c> VPORT.</summary>
        internal void WriteTo(DxfDatabase database)
        {
            if (_modelChanged || _paperChanged || _tableChanged)
            {
                DxfUcsTable table = database.UcsTable;

                foreach (DxfUcsTableRecord record in new List<DxfUcsTableRecord>(table))
                {
                    if (!_named.ContainsKey(record.Name) && !_unread.Contains(record.Name))
                    {
                        try
                        {
                            record.Erase();
                        }
                        catch (InvalidOperationException exception)
                        {
                            GeometryHelperLog.Warn(
                                "CadUcsManager: the UCS " + record.Name + " was kept in the drawing.",
                                exception
                            );
                        }
                    }
                }

                foreach (CadUcs ucs in _named.Values)
                {
                    if (table.Has(ucs.Name))
                    {
                        DxfUcsTableRecord record = table[ucs.Name];
                        record.Name = ucs.Name;
                        record.Origin = ucs.Origin;
                        record.XAxis = ucs.XAxis;
                        record.YAxis = ucs.YAxis;
                    }
                    else
                    {
                        table.Add(
                            new DxfUcsTableRecord
                            {
                                Name = ucs.Name,
                                Origin = ucs.Origin,
                                XAxis = ucs.XAxis,
                                YAxis = ucs.YAxis,
                            }
                        );
                    }
                }

                if (_modelChanged)
                {
                    database.Ucs = new GeoCoordinateSystem3(Model.Origin, Model.XAxis, Model.YAxis);
                    database.Ucsname = Model.Name != null && table.Has(Model.Name) ? Model.Name : null;
                }

                if (_paperChanged)
                {
                    database.Pucs = new GeoCoordinateSystem3(Paper.Origin, Paper.XAxis, Paper.YAxis);
                    database.Pucsname = Paper.Name != null && table.Has(Paper.Name) ? Paper.Name : null;
                }
            }

            if (_iconChanged)
            {
                foreach (DxfViewportTableRecord viewport in database.ViewportTable)
                {
                    if (string.Equals(viewport.Name, "*Active", StringComparison.OrdinalIgnoreCase))
                    {
                        viewport.IconEnabled = _iconOn;
                        viewport.IconAtOrigin = _iconAtOrigin;
                    }
                }
            }
        }

        /// <summary>
        /// The drawing was saved with the systems and UCS icon written: nothing is changed since. What was changed before is
        /// written again at each save, as an undo reads back a drawing kept before it was.
        /// </summary>
        internal void Saved()
        {
            _saved = Capture();
            _savedIconBits = IconBits;
        }

        /// <summary>A system read from the drawing; null, with a warning, where its axes do not make one.</summary>
        private static CadUcs Read(GeoPoint3 origin, GeoVector3 xAxis, GeoVector3 yAxis, string name)
        {
            try
            {
                return new CadUcs(origin, xAxis, yAxis, name);
            }
            catch (ArgumentException exception)
            {
                GeometryHelperLog.Warn(
                    "CadUcsManager: the UCS "
                        + (name ?? "of the header")
                        + " has no axes that make one, and is left as the drawing has it.",
                    exception
                );
                return null;
            }
        }

        /// <summary>The name of a current system where the table lists it, else none.</summary>
        private string Listed(string name) => name != null && _named.ContainsKey(name) ? _named[name].Name : null;

        /// <summary>A name AutoCAD takes for a named system, not one of a system the presenter could not read.</summary>
        private string CheckName(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string trimmed = name.Trim();

            if (
                trimmed.Length == 0
                || trimmed.Length > 255
                || trimmed.IndexOfAny("<>/\\\":;?*|=`".ToCharArray()) >= 0
                || string.Equals(trimmed, "*WORLD*", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new ArgumentException(
                    "A UCS name is up to 255 letters with none of < > / \\ \" : ; ? * | = `: '"
                        + name
                        + "' is not one.",
                    nameof(name)
                );
            }

            if (_unread.Contains(trimmed))
            {
                throw new ArgumentException(
                    "The drawing has a UCS named "
                        + trimmed
                        + " the presenter could not read, which it keeps as it is.",
                    nameof(name)
                );
            }

            return trimmed;
        }

        /// <summary>The current systems named by an old name take the new one, or none where it is null.</summary>
        private void NameCurrent(string old, string name)
        {
            if (string.Equals(Model.Name, old, StringComparison.OrdinalIgnoreCase))
            {
                Model = Model.WithName(name);
                _modelChanged = true;
            }

            if (string.Equals(Paper.Name, old, StringComparison.OrdinalIgnoreCase))
            {
                Paper = Paper.WithName(name);
                _paperChanged = true;
            }
        }

        private void Put(bool model, CadUcs ucs)
        {
            if (model)
            {
                Model = ucs;
                _modelChanged = true;
            }
            else
            {
                Paper = ucs;
                _paperChanged = true;
            }

            Raise();
        }

        private void ChangeIcon(ref bool field, bool value)
        {
            if (field != value)
            {
                field = value;
                _iconChanged = true;
                Raise();
            }
        }

        private void Change(ref bool field, bool value)
        {
            if (field != value)
            {
                field = value;
                Raise();
            }
        }

        private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }
}
