using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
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
    /// table, and the UCS icon setting per space and per layout viewport — from the <c>*Active</c> VPORT record (group 74: bit
    /// 1 on, bit 2 at origin) for model space, from each layout's paper-space viewport (id 1, group 90 bits 0x20 and 0x40) for
    /// paper space, and from each layout viewport's own group 90 bits while working in it (MSPACE). As in
    /// AutoCAD 2021, a change of system is a step of the drawing's undo: every change (UCS in any of its forms,
    /// a named system saved, deleted or renamed) is one step named UCS, or part of the step of the command or group it is made
    /// in, and U takes it back with the earlier systems kept for UCS Previous, REDO puts it again. A 3point UCS, then World,
    /// then U, REDO and U gives back the 3point one with the World one in the list, as AutoCAD does. Layout and viewport icon
    /// bits are written directly into their VIEWPORT entities on change and undo/redo, while the UCS table, the header and the
    /// <c>*Active</c> VPORT are written at save; a drawing with nothing changed is saved with its own bytes.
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

        // UCSICON bits captured at open or last save, keyed by viewport handle (looked up only by IsIconModified through TryPeekKept, falling back to saved layouts when no handle index exists).
        private readonly Dictionary<string, SavedIcon> _savedIcons = new Dictionary<string, SavedIcon>(
            StringComparer.OrdinalIgnoreCase
        );

        // Layouts that had no sheet viewport (id 1) at open or last save (so their saved paper icon bits are 1).
        private readonly HashSet<string> _savedDefaultLayouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Subset of _savedDefaultLayouts touched by UCSICON since open or last save, tracked by layout key instead of
        // synthetic viewport handles so undone or reused handles cannot displace saved entries or match other viewports.
        private readonly HashSet<string> _touchedDefaultLayouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Whether each was changed since the drawing was opened, which a save writes; kept set by an undo, which writes the
        // system it goes back to again, as the drawing may have been saved with the one it left.
        private bool _modelChanged;
        private bool _paperChanged;
        private bool _tableChanged;
        private bool _modelIconChanged;

        // The systems and UCSICON bits as the drawing was opened or last saved, which IsModified is set against.
        private CadUcsState _saved;
        private int _modelIconBits = 3;
        private int _savedModelIconBits;

        internal CadUcsManager(CadDocument document)
        {
            _document = document;
            DxfDatabase database = document.Database;

            foreach (DxfUcsTableRecord record in database.UcsTable)
            {
                if (string.IsNullOrEmpty(record.Name))
                {
                    continue;
                }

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
                _modelIconBits = Bits(active.IconEnabled, active.IconAtOrigin);
            }

            _saved = Capture();
            CaptureSavedIcons();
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

        /// <summary>Gets or sets whether the UCS icon is shown in the current space or active layout viewport (UCSICON ON and OFF: bit 1 of the <c>*Active</c> VPORT's group 74 in model space, or flag 0x20 of the layout's sheet viewport in paper space or of the active layout viewport in MSPACE); read from the drawing on open; model space's value is written into <c>*Active</c> on save, a layout's or viewport's into its viewport entity at once.</summary>
        public bool IconOn
        {
            get => (IconBits & 1) != 0;
            set => SetIconBits((IconBits & ~1) | (value ? 1 : 0));
        }

        /// <summary>Gets or sets whether the UCS icon is drawn at the origin of the system in the current space or active layout viewport where the origin is in view (UCSICON ORigin: bit 2 of the <c>*Active</c> VPORT's group 74 in model space, or flag 0x40 of the layout's sheet viewport in paper space or of the active layout viewport in MSPACE), else at the lower left corner (Noorigin); read from the drawing on open; model space's value is written into <c>*Active</c> on save, a layout's or viewport's into its viewport entity at once.</summary>
        public bool IconAtOrigin
        {
            get => (IconBits & 2) != 0;
            set => SetIconBits((IconBits & ~2) | (value ? 2 : 0));
        }

        /// <summary>Gets the UCSICON system variable value for the current space or active layout viewport: bit 1 for <see cref="IconOn"/>, bit 2 for <see cref="IconAtOrigin"/> (0 to 3).</summary>
        internal int IconBits => IconBitsOf(_document.CurrentSpace ?? _document.ModelSpace, _document.ActiveViewport);

        /// <summary>Gets the UCSICON bits (0 to 3) of a space or an active layout viewport: the viewport's group 90 bits when <paramref name="activeViewport"/> is non-null, model space's from <c>*Active</c> VPORT group 74, or a layout's from its paper-space viewport (id 1) group 90 bits 0x20 and 0x40.</summary>
        internal int IconBitsOf(CadSpace space, DxfViewport activeViewport = null)
        {
            if (activeViewport != null)
            {
                return Bits(activeViewport.UcsIconVisible, activeViewport.UcsIconAtOrigin);
            }

            if (space == null || space.IsModel || space.Layout == null)
            {
                return _modelIconBits;
            }

            return ReadLayoutIconBits(space.Layout);
        }

        /// <summary>Gets whether the UCS icon is shown in a space or an active layout viewport.</summary>
        internal bool IconOnOf(CadSpace space, DxfViewport activeViewport = null) =>
            (IconBitsOf(space, activeViewport) & 1) != 0;

        /// <summary>Gets whether the UCS icon is drawn at the origin in a space or an active layout viewport.</summary>
        internal bool IconAtOriginOf(CadSpace space, DxfViewport activeViewport = null) =>
            (IconBitsOf(space, activeViewport) & 2) != 0;

        /// <summary>Copies model space's current UCSICON bits and active tile's UCSFOLLOW onto a newly created layout viewport, and enables per-viewport UCS (UCSVP = 1), as AutoCAD 2021's MVIEW does.</summary>
        internal void CopyModelIconTo(DxfViewport viewport)
        {
            if (viewport == null)
            {
                return;
            }

            viewport.UcsIconVisible = (_modelIconBits & 1) != 0;
            viewport.UcsIconAtOrigin = (_modelIconBits & 2) != 0;
            viewport.UcsPerViewport = true;
            viewport.UcsFollowModeOn = _document.TiledViewports.Current.UcsFollowModeOn;
        }

        /// <summary>Sets <see cref="IconOn"/> and <see cref="IconAtOrigin"/> for the current space or active layout viewport from the UCSICON bits (0 to 3), raising <see cref="Changed"/> once if either changed.</summary>
        internal void SetIconBits(int bits, CadEditScope scope = null) => SetIconBits(CurrentIconTarget(), bits, scope);

        private void SetIconBits(IconTarget target, int bits, CadEditScope scope = null)
        {
            int normalized = bits & 3;

            if (target.IsModel)
            {
                if (_modelIconBits != normalized)
                {
                    _modelIconBits = normalized;
                    _modelIconChanged = true;
                    Raise();
                }

                return;
            }

            DxfViewport viewport;
            DxfLayout layout = null;

            if (target.ViewportHandle != null)
            {
                viewport = FindViewport(target.ViewportHandle);
            }
            else
            {
                layout = FindLayout(target.LayoutKey);

                if (layout == null)
                {
                    return;
                }

                viewport = SheetViewport(layout);

                if (viewport == null)
                {
                    if (normalized == 1)
                    {
                        return;
                    }

                    viewport = InitializeSheetViewport(layout, scope);
                }
            }

            if (viewport == null)
            {
                return;
            }

            if (layout != null)
            {
                TouchDefaultLayout(LayoutKey(layout));
            }

            if (Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin) != normalized)
            {
                viewport.UcsIconVisible = (normalized & 1) != 0;
                viewport.UcsIconAtOrigin = (normalized & 2) != 0;
                Raise();
            }
        }

        private void ReplayIconBits(IconTarget target, int bits)
        {
            if (target.IsModel)
            {
                SetIconBits(target, bits);
                return;
            }

            if (target.ViewportHandle == null)
            {
                TouchDefaultLayout(target.LayoutKey);
            }

            DxfViewport viewport =
                target.ViewportHandle != null
                    ? FindViewport(target.ViewportHandle)
                    : SheetViewport(FindLayout(target.LayoutKey));

            if (viewport == null)
            {
                Raise();
                return;
            }

            int normalized = bits & 3;

            if (Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin) != normalized)
            {
                viewport.UcsIconVisible = (normalized & 1) != 0;
                viewport.UcsIconAtOrigin = (normalized & 2) != 0;
                Raise();
            }
        }

        /// <summary>The edit record that replays a change of <see cref="IconBits"/> on undo and redo, shared by the UCSICON system variable and the UCSICON command.</summary>
        internal CadEditRecord IconBitsRecord(int bits)
        {
            IconTarget target = CurrentIconTarget();
            int was = ReadIconBits(target);
            int normalized = bits & 3;
            return IconBitsRecord(target, was, normalized, NeedsSheetViewport(target, normalized));
        }

        private static CadEditRecord IconBitsRecord(IconTarget target, int was, int bits, bool addsViewport) =>
            new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                CadDocument.UcsIconProperty,
                was.ToString(CultureInfo.InvariantCulture),
                bits.ToString(CultureInfo.InvariantCulture)
            )
            {
                Replay = addsViewport
                    ? (Action<CadDocument, bool>)(
                        (document, _) =>
                        {
                            document.Ucs.TouchDefaultLayout(target.LayoutKey);
                            document.Ucs.Raise();
                        }
                    )
                    : ReplayIcon(target, was, bits),
            };

        /// <summary>
        /// Turns the UCS icon on or off as one undo step of the drawing, or part of the step of the group open, as AutoCAD 2021's
        /// UCSICON and the UCS dialog do: U puts it back, and the drawing is modified. Nothing is recorded where it stays as it was.
        /// </summary>
        /// <param name="on">Whether the icon is shown.</param>
        /// <param name="stepName">The name of the undo step where recorded outside an open group.</param>
        /// <returns>What came of the edit: done, with no record where the setting did not change.</returns>
        internal CadEditResult ChangeIconOn(bool on, string stepName = CadDocument.UcsIconProperty) =>
            ChangeIconBits(CurrentIconTarget(), (IconBits & ~1) | (on ? 1 : 0), stepName);

        /// <summary>Turns the UCS icon on or off for every active viewport on the current layout (or model space).</summary>
        internal CadEditResult ChangeAllIconsOn(bool on, string stepName = CadDocument.UcsIconProperty) =>
            ChangeAllIcons(1, on ? 1 : 0, stepName);

        /// <summary>
        /// Puts the UCS icon at the origin or at the lower left corner as one undo step, as <see cref="ChangeIconOn"/> does.
        /// </summary>
        /// <param name="atOrigin">Whether it is drawn at the origin of the system where that is in view.</param>
        /// <param name="stepName">The name of the undo step where recorded outside an open group.</param>
        /// <returns>What came of the edit: done, with no record where the setting did not change.</returns>
        internal CadEditResult ChangeIconAtOrigin(bool atOrigin, string stepName = CadDocument.UcsIconProperty) =>
            ChangeIconBits(CurrentIconTarget(), (IconBits & ~2) | (atOrigin ? 2 : 0), stepName);

        /// <summary>Puts the UCS icon at the origin or at the lower left corner for every active viewport on the current layout (or model space).</summary>
        internal CadEditResult ChangeAllIconsAtOrigin(bool atOrigin, string stepName = CadDocument.UcsIconProperty) =>
            ChangeAllIcons(2, atOrigin ? 2 : 0, stepName);

        private CadEditResult ChangeAllIcons(int mask, int value, string stepName)
        {
            CadSpace space = _document.CurrentSpace ?? _document.ModelSpace;

            if (space == null || space.IsModel || space.Layout == null)
            {
                return ChangeIconBits(IconTarget.Model, (_modelIconBits & ~mask) | value, stepName);
            }

            var targets = new List<IconTarget> { IconTarget.ForLayout(LayoutKey(space.Layout)) };

            foreach (DxfViewport viewport in space.Layout.GetViewports())
            {
                if (!viewport.IsErased && viewport.Id > 1 && !string.IsNullOrEmpty(viewport.Handle))
                {
                    targets.Add(IconTarget.ForViewport(viewport.Handle));
                }
            }

            bool ownGroup = !_document.IsInGroup;

            if (ownGroup)
            {
                _document.BeginGroup(stepName);
            }

            var records = new List<CadEditRecord>();
            CadEditResult refused = null;

            try
            {
                foreach (IconTarget target in targets)
                {
                    int current = ReadIconBits(target);
                    int next = (current & ~mask) | value;
                    CadEditResult step = ChangeIconBits(target, next, stepName);

                    if (!step.Succeeded)
                    {
                        refused = step;
                        break;
                    }

                    records.AddRange(step.Records);
                }

                if (ownGroup)
                {
                    if (refused != null)
                    {
                        _document.CancelGroup();
                    }
                    else
                    {
                        _document.EndGroup();
                    }
                }
            }
            catch
            {
                if (ownGroup && _document.IsInGroup)
                {
                    _document.CancelGroup();
                }

                throw;
            }

            return refused ?? CadEditResult.Done(records);
        }

        /// <summary>Changes <see cref="IconBits"/> for <paramref name="target"/> as one undo step (or part of the group open) using the same replay as <see cref="IconBitsRecord(int)"/>.</summary>
        private CadEditResult ChangeIconBits(IconTarget target, int bits, string stepName)
        {
            int was = ReadIconBits(target);
            int normalized = bits & 3;

            if (NeedsSheetViewport(target, normalized))
            {
                return _document.ApplyEdit(stepName, new[] { IconBitsRecord(target, was, normalized, true) }, s =>
                    SetIconBits(target, normalized, s)
                );
            }

            return _document.ApplySetting(
                stepName,
                CadDocument.UcsIconProperty,
                () => ReadIconBits(target).ToString(CultureInfo.InvariantCulture),
                () => SetIconBits(target, normalized),
                ReplayIcon(target, was, normalized),
                false
            );
        }

        private static Action<CadDocument, bool> ReplayIcon(IconTarget target, int was, int bits) =>
            (document, forward) => document.Ucs.ReplayIconBits(target, forward ? bits : was);

        /// <summary>Gets or sets whether the UCS icon can be selected (UCSSELECTMODE, "Allow Selecting UCS icon" of the UCS dialog); on until set, as AutoCAD's. The presenter draws the icon and does not select it, so the setting is kept and changes nothing else.</summary>
        public bool IconSelectable
        {
            get => _iconSelectable;
            set => Change(ref _iconSelectable, value);
        }

        private bool _iconSelectable = true;

        /// <summary>Gets or sets whether the current viewport keeps its own UCS (UCSVP, "Save UCS with viewport" of the UCS dialog): VPORT <c>*Active</c> group 65 per model tile, or VIEWPORT group 71 for each layout's paper space (id 1) and each floating layout viewport; on until set, as AutoCAD's.</summary>
        public bool SaveWithViewport
        {
            get => ReadViewportFlag(CurrentViewportFlagTarget(), isFollow: false);
            set => SetViewportFlag(CurrentViewportFlagTarget(), isFollow: false, value);
        }

        /// <summary>Gets or sets whether the current viewport goes to the plan of the UCS when it changes (UCSFOLLOW, "Update view to Plan when UCS is changed" of the UCS dialog): VPORT <c>*Active</c> group 71 bit 8 per model tile, or VIEWPORT group 90 bit 8 for each layout's paper space (id 1) and each floating layout viewport; off until set, as AutoCAD's. The view of the presenter is not turned, so the setting is kept per viewport in the drawing and changes nothing else.</summary>
        public bool FollowToPlan
        {
            get => ReadViewportFlag(CurrentViewportFlagTarget(), isFollow: true);
            set => SetViewportFlag(CurrentViewportFlagTarget(), isFollow: true, value);
        }

        /// <summary>Sets <see cref="SaveWithViewport"/> (UCSVP) for the current viewport or tile, initializing a layout's sheet viewport when needed.</summary>
        internal void SetSaveWithViewport(bool value, CadEditScope scope = null) =>
            SetViewportFlag(CurrentViewportFlagTarget(), isFollow: false, value, scope);

        /// <summary>Sets <see cref="FollowToPlan"/> (UCSFOLLOW) for the current viewport or tile, initializing a layout's sheet viewport when needed.</summary>
        internal void SetFollowToPlan(bool value, CadEditScope scope = null) =>
            SetViewportFlag(CurrentViewportFlagTarget(), isFollow: true, value, scope);

        /// <summary>The edit record that replays a change of <see cref="SaveWithViewport"/> (UCSVP) on undo and redo.</summary>
        internal CadEditRecord SaveWithViewportRecord(bool value) => ViewportFlagRecord(isFollow: false, value);

        /// <summary>The edit record that replays a change of <see cref="FollowToPlan"/> (UCSFOLLOW) on undo and redo.</summary>
        internal CadEditRecord FollowToPlanRecord(bool value) => ViewportFlagRecord(isFollow: true, value);

        /// <summary>Sets <see cref="IconSelectable"/> (UCSSELECTMODE) as an undoable setting (or part of the group open).</summary>
        internal CadEditResult ChangeIconSelectable(bool selectable, string stepName = "SETVAR")
        {
            bool was = _iconSelectable;
            return _document.RecordSetting(
                stepName,
                "UCSSELECTMODE",
                () => _iconSelectable ? "1" : "0",
                () => IconSelectable = selectable,
                (document, forward) => document.Ucs.IconSelectable = forward ? selectable : was,
                false,
                false,
                true,
                false
            );
        }

        /// <summary>Sets <see cref="SaveWithViewport"/> (UCSVP) for the current viewport as one undo step that leaves a clean drawing unmodified (or part of the group open).</summary>
        internal CadEditResult ChangeSaveWithViewport(bool save, string stepName = "SETVAR") =>
            ChangeViewportFlag(isFollow: false, save, stepName);

        /// <summary>Sets <see cref="FollowToPlan"/> (UCSFOLLOW) for the current viewport as one drawing-modifying undo step (or part of the group open).</summary>
        internal CadEditResult ChangeFollowToPlan(bool follow, string stepName = "SETVAR") =>
            ChangeViewportFlag(isFollow: true, follow, stepName);

        private CadEditResult ChangeViewportFlag(bool isFollow, bool value, string stepName)
        {
            IconTarget target = CurrentViewportFlagTarget();
            bool was = ReadViewportFlag(target, isFollow);

            if (NeedsSheetViewportForFlag(target, isFollow, value))
            {
                return _document.ApplyEdit(
                    stepName,
                    new[] { ViewportFlagRecord(target, isFollow, was, value, true) },
                    s => SetViewportFlag(target, isFollow, value, s)
                );
            }

            return _document.RecordSetting(
                stepName,
                isFollow ? "UCSFOLLOW" : "UCSVP",
                () => ReadViewportFlag(target, isFollow) ? "1" : "0",
                () => SetViewportFlag(target, isFollow, value),
                ReplayFlag(target, isFollow, was, value),
                false,
                false,
                !isFollow || target.IsModel,
                isFollow
            );
        }

        private CadEditRecord ViewportFlagRecord(bool isFollow, bool value)
        {
            IconTarget target = CurrentViewportFlagTarget();
            bool was = ReadViewportFlag(target, isFollow);
            return ViewportFlagRecord(target, isFollow, was, value, NeedsSheetViewportForFlag(target, isFollow, value));
        }

        private static CadEditRecord ViewportFlagRecord(
            IconTarget target,
            bool isFollow,
            bool was,
            bool value,
            bool addsViewport
        ) =>
            new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                isFollow ? "UCSFOLLOW" : "UCSVP",
                was ? "1" : "0",
                value ? "1" : "0"
            )
            {
                InMemory = (!isFollow || target.IsModel) && !addsViewport,
                MarksModified = isFollow,
                Replay = addsViewport
                    ? (Action<CadDocument, bool>)(
                        (document, _) =>
                        {
                            document.Ucs.TouchDefaultLayout(target.LayoutKey);
                            document.Ucs.Raise();
                        }
                    )
                    : ReplayFlag(target, isFollow, was, value),
            };

        private static Action<CadDocument, bool> ReplayFlag(IconTarget target, bool isFollow, bool was, bool value) =>
            (document, forward) => document.Ucs.ReplayViewportFlag(target, isFollow, forward ? value : was);

        private IconTarget CurrentViewportFlagTarget()
        {
            DxfViewport active = _document.ActiveViewport;

            if (active != null && !string.IsNullOrEmpty(active.Handle))
            {
                return IconTarget.ForViewport(active.Handle);
            }

            CadSpace space = _document.CurrentSpace ?? _document.ModelSpace;
            return space == null || space.IsModel || space.Layout == null
                ? IconTarget.ForModelTile(_document.TiledViewports.Current.Id)
                : IconTarget.ForLayout(LayoutKey(space.Layout));
        }

        private bool ReadViewportFlag(IconTarget target, bool isFollow)
        {
            if (target.IsModel)
            {
                CadTiledViewport tile = _document.TiledViewports.FindById(target.TileId);
                return isFollow ? tile.UcsFollowModeOn : tile.UcsPerViewport;
            }

            DxfViewport viewport =
                target.ViewportHandle != null
                    ? FindViewport(target.ViewportHandle)
                    : SheetViewport(FindLayout(target.LayoutKey));

            if (viewport == null)
            {
                return !isFollow;
            }

            return isFollow ? viewport.UcsFollowModeOn : viewport.UcsPerViewport;
        }

        private void SetViewportFlag(IconTarget target, bool isFollow, bool value, CadEditScope scope = null)
        {
            if (target.IsModel)
            {
                CadTiledViewport tile = _document.TiledViewports.FindById(target.TileId);
                bool current = isFollow ? tile.UcsFollowModeOn : tile.UcsPerViewport;

                if (current != value)
                {
                    if (isFollow)
                    {
                        tile.UcsFollowModeOn = value;
                    }
                    else
                    {
                        tile.UcsPerViewport = value;
                    }

                    _document.TiledViewports.MarkChanged();
                    Raise();
                }

                return;
            }

            DxfViewport viewport;
            DxfLayout layout = null;

            if (target.ViewportHandle != null)
            {
                viewport = FindViewport(target.ViewportHandle);
            }
            else
            {
                layout = FindLayout(target.LayoutKey);

                if (layout == null)
                {
                    return;
                }

                viewport = SheetViewport(layout);

                if (viewport == null)
                {
                    if (value == !isFollow)
                    {
                        return;
                    }

                    viewport = InitializeSheetViewport(layout, scope);
                }
            }

            if (viewport == null)
            {
                return;
            }

            if (layout != null)
            {
                TouchDefaultLayout(LayoutKey(layout));
            }

            bool was = isFollow ? viewport.UcsFollowModeOn : viewport.UcsPerViewport;

            if (was != value)
            {
                if (isFollow)
                {
                    viewport.UcsFollowModeOn = value;
                }
                else
                {
                    viewport.UcsPerViewport = value;
                }

                Raise();
            }
        }

        private void ReplayViewportFlag(IconTarget target, bool isFollow, bool value)
        {
            if (target.IsModel)
            {
                SetViewportFlag(target, isFollow, value);
                return;
            }

            if (target.ViewportHandle == null)
            {
                TouchDefaultLayout(target.LayoutKey);
            }

            DxfViewport viewport =
                target.ViewportHandle != null
                    ? FindViewport(target.ViewportHandle)
                    : SheetViewport(FindLayout(target.LayoutKey));

            if (viewport == null)
            {
                Raise();
                return;
            }

            bool was = isFollow ? viewport.UcsFollowModeOn : viewport.UcsPerViewport;

            if (was != value)
            {
                if (isFollow)
                {
                    viewport.UcsFollowModeOn = value;
                }
                else
                {
                    viewport.UcsPerViewport = value;
                }

                Raise();
            }
        }

        private bool NeedsSheetViewportForFlag(IconTarget target, bool isFollow, bool value)
        {
            if (target.IsModel || target.ViewportHandle != null || value == !isFollow)
            {
                return false;
            }

            DxfLayout layout = FindLayout(target.LayoutKey);
            return layout != null && SheetViewport(layout) == null;
        }

        /// <summary>Gets whether the systems or the UCS icon of any space differ from those the drawing was opened or last saved with: a change taken back by U is none.</summary>
        public bool IsModified => !Capture().SameAs(_saved) || IsIconModified();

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
        /// Gets the current system of model or paper space where it was changed since the drawing was opened, which the
        /// drawing's header does not say until the drawing is saved; null where it was not.
        /// </summary>
        /// <param name="model">Whether model space's is asked.</param>
        internal CadUcs ChangedSystem(bool model) =>
            model ? (_modelChanged ? Model : null) : (_paperChanged ? Paper : null);

        /// <summary>
        /// Sets the system of the current space with no undo step, as AutoCAD 2021 sets
        /// <c>Editor.CurrentUserCoordinateSystem</c>: U does not take it back.
        /// </summary>
        /// <param name="ucs">The system, parallel to the view.</param>
        internal void SetUnrecorded(CadUcs ucs)
        {
            bool model = _document.WorkingSpace.IsModel;
            CadUcs now = model ? Model : Paper;

            if (!now.IsSameAs(ucs, Tolerance.Default) || !string.Equals(now.Name, ucs.Name, StringComparison.Ordinal))
            {
                Remember(model, now);
                Put(model, ucs);
            }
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
                if (!string.IsNullOrEmpty(ucs.Name))
                {
                    _named.Add(ucs.Name, ucs);
                }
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
                RenamePrevious(found.Name, checkedName);
                Raise();
            });
        }

        /// <summary>Updates the current system's name in place without pushing onto the Previous stack, used by UCSMAN when a restored Previous system was named in the dialog.</summary>
        internal void AdoptCurrentName(string name)
        {
            Record(() =>
            {
                bool model = _document.WorkingSpace.IsModel;
                CadUcs now = model ? Model : Paper;

                if (!string.Equals(now.Name, name, StringComparison.Ordinal))
                {
                    Put(model, now.WithName(name));
                }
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
                bool previousChanged = false;

                for (int i = 0; i < _modelPrevious.Count; i++)
                {
                    _modelPrevious[i] = Followed(_modelPrevious[i], renamed, ref previousChanged);
                }

                for (int i = 0; i < _paperPrevious.Count; i++)
                {
                    _paperPrevious[i] = Followed(_paperPrevious[i], renamed, ref previousChanged);
                }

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

        /// <summary>Writes the systems and model space's UCS icon into the drawing as AutoCAD writes them, where one has changed: the UCS table, the header and the <c>*Active</c> VPORT (layout and floating viewport icon bits are already written on their VIEWPORT entities).</summary>
        internal void WriteTo(DxfDatabase database)
        {
            WriteIconTo(database);

            if (!_modelChanged && !_paperChanged && !_tableChanged)
            {
                return;
            }

            DxfUcsTable table = database.UcsTable;

            foreach (DxfUcsTableRecord record in new List<DxfUcsTableRecord>(table))
            {
                if (string.IsNullOrEmpty(record.Name))
                {
                    continue;
                }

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

            CadNamedViews.SyncUcsHandles(database);
        }

        // The groups of a VPORT record that hold its UCS: origin, X axis, Y axis.
        private static readonly int[] TileUcsCodes = { 110, 120, 130, 111, 121, 131, 112, 122, 132 };

        /// <summary>
        /// Writes into the record of the current tile what the tile shows: the UCSICON, and where the tile keeps its own UCS
        /// (UCSVP 1) the current system of model space and the elevation (groups 74, 110 to 132 and 146), each only where the
        /// record says otherwise.
        /// </summary>
        /// <param name="file">The drawing's file.</param>
        /// <param name="record">The first <c>*Active</c> record.</param>
        /// <param name="own">Whether the tile keeps its own UCS.</param>
        internal void WriteTile(DxfFile file, DxfItem record, bool own)
        {
            var values = new List<KeyValuePair<int, string>>();

            void Put(int code, double value, double otherwise)
            {
                double has =
                    Numbers.TryRead(file.ValueOf(record, code), out double read) && Guard.IsFinite(read)
                        ? read
                        : otherwise;

                if (Math.Abs(has - value) > 1E-12)
                {
                    values.Add(new KeyValuePair<int, string>(code, Numbers.Exact(value + 0.0)));
                }
            }

            Put(74, _modelIconBits, 3);

            // A record of R12 or R14 has no groups for a UCS.
            if (own && file.Supports(1015))
            {
                double[] system =
                {
                    Model.Origin.X,
                    Model.Origin.Y,
                    Model.Origin.Z,
                    Model.XAxis.X,
                    Model.XAxis.Y,
                    Model.XAxis.Z,
                    Model.YAxis.X,
                    Model.YAxis.Y,
                    Model.YAxis.Z,
                };
                // A record with no UCS of its own reads as the World UCS, and is given all nine groups of another.
                bool has = file.ValueOf(record, 111) != null;
                bool world = Model.IsSameAs(CadUcs.World, Tolerance.Default);

                if (has || !world)
                {
                    for (int i = 0; i < TileUcsCodes.Length; i++)
                    {
                        Put(TileUcsCodes[i], system[i], has ? (i == 3 || i == 7 ? 1.0 : 0.0) : double.MaxValue);
                    }
                }

                Put(146, _document.Database.Elevation, 0.0);
            }

            if (values.Count > 0)
            {
                file.SetValues(record, values, CadTiledViewports.Order, false);
            }
        }

        /// <summary>
        /// Shows what the record of the tile now current holds, as AutoCAD 2021 does when a viewport is clicked: its UCSICON,
        /// and where it keeps its own UCS (UCSVP 1) its system and its elevation. A tile that does not keep one shows the system
        /// of the tile before it, and a record with no system leaves the one shown.
        /// </summary>
        /// <param name="file">The drawing's file.</param>
        /// <param name="record">The first <c>*Active</c> record.</param>
        /// <param name="own">Whether the tile keeps its own UCS.</param>
        internal void ReadTile(DxfFile file, DxfItem record, bool own)
        {
            bool TryGet(int code, out double value) =>
                Numbers.TryRead(file.ValueOf(record, code), out value) && Guard.IsFinite(value);

            bool changed = false;

            if (TryGet(74, out double icon) && _modelIconBits != ((int)icon & 3))
            {
                _modelIconBits = (int)icon & 3;
                _modelIconChanged = true;
                changed = true;
            }

            if (own)
            {
                var system = new double[TileUcsCodes.Length];

                for (int i = 0; i < TileUcsCodes.Length; i++)
                {
                    if (!TryGet(TileUcsCodes[i], out system[i]))
                    {
                        system[i] = i == 3 || i == 7 ? 1.0 : 0.0;
                    }
                }

                var origin = new GeoPoint3(system[0], system[1], system[2]);
                var x = new GeoVector3(system[3], system[4], system[5]);
                var y = new GeoVector3(system[6], system[7], system[8]);
                CadUcs read = Read(origin, x, y, null);

                if (read != null && !Model.IsSameAs(read, Tolerance.Default))
                {
                    // The name of a named system of the same axes, the first in the order of the names.
                    foreach (CadUcs named in _named.Values)
                    {
                        if (named.IsSameAs(read, Tolerance.Default))
                        {
                            read = named;
                            break;
                        }
                    }

                    Model = read;
                    _modelChanged = true;
                    changed = true;
                }

                double elevation = TryGet(146, out double held) ? held : 0.0;

                if (Math.Abs(_document.Database.Elevation - elevation) > 1E-12)
                {
                    _document.Database.Elevation = elevation;
                    changed = true;
                }
            }

            if (changed)
            {
                Raise();
            }
        }

        private void WriteIconTo(DxfDatabase database)
        {
            if (!_modelIconChanged)
            {
                return;
            }

            bool on = (_modelIconBits & 1) != 0;
            bool atOrigin = (_modelIconBits & 2) != 0;
            bool written = false;

            foreach (DxfViewportTableRecord viewport in database.ViewportTable)
            {
                if (string.Equals(viewport.Name, "*Active", StringComparison.OrdinalIgnoreCase))
                {
                    viewport.IconEnabled = on;
                    viewport.IconAtOrigin = atOrigin;
                    written = true;
                    break;
                }
            }

            if (!written)
            {
                DxfViewportTableRecord active = database.ViewportTable.EnsureActive();
                active.IconEnabled = on;
                active.IconAtOrigin = atOrigin;
            }
        }

        /// <summary>
        /// The drawing was saved with the systems and UCS icon written: nothing is changed since. What was changed before is
        /// written again at each save, as an undo reads back a drawing kept before it was.
        /// </summary>
        internal void Saved()
        {
            _saved = Capture();
            CaptureSavedIcons();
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
                !CadLayerEditor.IsLayerName(trimmed)
                || string.Equals(trimmed, "*WORLD*", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new ArgumentException(
                    "A UCS name is up to 255 letters with none of < > / \\ \" : ; ? * | , = `: '"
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

        /// <summary>Updates entries in the Previous stacks that carry an old UCS name to its new name.</summary>
        private void RenamePrevious(string old, string name)
        {
            for (int i = 0; i < _modelPrevious.Count; i++)
            {
                if (string.Equals(_modelPrevious[i].Name, old, StringComparison.OrdinalIgnoreCase))
                {
                    _modelPrevious[i] = _modelPrevious[i].WithName(name);
                }
            }

            for (int i = 0; i < _paperPrevious.Count; i++)
            {
                if (string.Equals(_paperPrevious[i].Name, old, StringComparison.OrdinalIgnoreCase))
                {
                    _paperPrevious[i] = _paperPrevious[i].WithName(name);
                }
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

        private void CaptureSavedIcons()
        {
            _savedModelIconBits = _modelIconBits;
            _savedIcons.Clear();
            _savedDefaultLayouts.Clear();
            _touchedDefaultLayouts.Clear();

            foreach (CadSpace space in _document.Spaces)
            {
                if (!space.IsModel && space.Layout != null)
                {
                    string layoutKey = LayoutKey(space.Layout);
                    bool hasSheet = false;

                    foreach (DxfViewport viewport in space.Layout.GetViewports())
                    {
                        if (viewport.IsErased || string.IsNullOrEmpty(viewport.Handle))
                        {
                            continue;
                        }

                        if (viewport.Id == 1)
                        {
                            if (!hasSheet)
                            {
                                hasSheet = true;
                                _savedIcons[viewport.Handle] = new SavedIcon(
                                    Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin),
                                    layoutKey,
                                    true
                                );
                            }
                        }
                        else if (viewport.Id > 1)
                        {
                            _savedIcons[viewport.Handle] = new SavedIcon(
                                Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin),
                                layoutKey,
                                false
                            );
                        }
                    }

                    if (!hasSheet)
                    {
                        _savedDefaultLayouts.Add(layoutKey);
                    }
                }
            }
        }

        private bool IsIconModified()
        {
            if (_modelIconBits != _savedModelIconBits)
            {
                return true;
            }

            foreach (string layoutKey in _touchedDefaultLayouts)
            {
                DxfLayout layout = FindLayout(layoutKey);

                if (layout != null && ReadLayoutIconBits(layout) != 1)
                {
                    return true;
                }
            }

            if (_savedIcons.Count == 0)
            {
                return false;
            }

            foreach (KeyValuePair<string, SavedIcon> entry in _savedIcons)
            {
                if (!_document.TryPeekKept(entry.Key, out DxfItem item))
                {
                    return IsIconModifiedByLayout();
                }

                DxfViewport viewport =
                    item != null && !item.IsRemoved && DxfEntity.Of(item) is DxfViewport found && !found.IsErased
                        ? found
                        : null;

                if (viewport != null)
                {
                    CadSpace ownerSpace = _document.FindSpace(entry.Key);

                    if (
                        (viewport.Id == 1) != entry.Value.FallbackToLayout
                        || ownerSpace == null
                        || ownerSpace.IsModel
                        || ownerSpace.Layout == null
                        || !string.Equals(
                            LayoutKey(ownerSpace.Layout),
                            entry.Value.LayoutKey,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        viewport = null;
                    }
                }

                if (viewport != null)
                {
                    if (Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin) != entry.Value.Bits)
                    {
                        return true;
                    }
                }
                else if (entry.Value.FallbackToLayout)
                {
                    DxfLayout layout = FindLayout(entry.Value.LayoutKey);

                    if (layout != null && ReadLayoutIconBits(layout) != entry.Value.Bits)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void TouchDefaultLayout(string layoutKey)
        {
            if (!string.IsNullOrEmpty(layoutKey) && _savedDefaultLayouts.Contains(layoutKey))
            {
                _touchedDefaultLayouts.Add(layoutKey);
            }
        }

        private bool IsIconModifiedByLayout()
        {
            var savedLayouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> fallbackSheets = null;

            foreach (SavedIcon saved in _savedIcons.Values)
            {
                if (!string.IsNullOrEmpty(saved.LayoutKey))
                {
                    savedLayouts.Add(saved.LayoutKey);

                    if (saved.FallbackToLayout)
                    {
                        (
                            fallbackSheets
                            ?? (fallbackSheets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase))
                        )[saved.LayoutKey] = saved.Bits;
                    }
                }
            }

            foreach (CadSpace space in _document.Spaces)
            {
                if (space.IsModel || space.Layout == null)
                {
                    continue;
                }

                string layoutKey = LayoutKey(space.Layout);

                if (!savedLayouts.Contains(layoutKey))
                {
                    continue;
                }

                bool matchedSavedSheet = false;
                DxfViewport currentSheet = null;

                foreach (DxfViewport viewport in space.Layout.GetViewports())
                {
                    if (viewport.IsErased)
                    {
                        continue;
                    }

                    if (viewport.Id == 1 && currentSheet == null)
                    {
                        currentSheet = viewport;
                    }

                    if (
                        !string.IsNullOrEmpty(viewport.Handle)
                        && _savedIcons.TryGetValue(viewport.Handle, out SavedIcon saved)
                        && (viewport.Id == 1) == saved.FallbackToLayout
                        && string.Equals(saved.LayoutKey, layoutKey, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        if (Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin) != saved.Bits)
                        {
                            return true;
                        }

                        if (saved.FallbackToLayout)
                        {
                            matchedSavedSheet = true;
                        }
                    }
                }

                if (
                    !matchedSavedSheet
                    && fallbackSheets != null
                    && fallbackSheets.TryGetValue(layoutKey, out int savedSheetBits)
                )
                {
                    int currentBits =
                        currentSheet == null ? 1 : Bits(currentSheet.UcsIconVisible, currentSheet.UcsIconAtOrigin);

                    if (currentBits != savedSheetBits)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private IconTarget CurrentIconTarget()
        {
            DxfViewport active = _document.ActiveViewport;

            if (active != null && !string.IsNullOrEmpty(active.Handle))
            {
                return IconTarget.ForViewport(active.Handle);
            }

            CadSpace space = _document.CurrentSpace ?? _document.ModelSpace;
            return space == null || space.IsModel || space.Layout == null
                ? IconTarget.Model
                : IconTarget.ForLayout(LayoutKey(space.Layout));
        }

        private int ReadIconBits(IconTarget target)
        {
            if (target.IsModel)
            {
                return _modelIconBits;
            }

            if (target.ViewportHandle != null)
            {
                DxfViewport viewport = FindViewport(target.ViewportHandle);
                return viewport == null ? 3 : Bits(viewport.UcsIconVisible, viewport.UcsIconAtOrigin);
            }

            return ReadLayoutIconBits(FindLayout(target.LayoutKey));
        }

        private DxfViewport FindViewport(string handle) =>
            _document.FindEntity(handle) is DxfViewport viewport && !viewport.IsErased ? viewport : null;

        private DxfLayout FindLayout(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            foreach (DxfLayout layout in _document.Database.Layouts)
            {
                if (
                    !layout.ModelType
                    && !string.Equals(layout.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(LayoutKey(layout), key, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return layout;
                }
            }

            return null;
        }

        private bool NeedsSheetViewport(IconTarget target, int bits)
        {
            if (target.IsModel || target.ViewportHandle != null || (bits & 3) == 1)
            {
                return false;
            }

            DxfLayout layout = FindLayout(target.LayoutKey);
            return layout != null && SheetViewport(layout) == null;
        }

        private CadSpace FindSpace(DxfLayout layout)
        {
            foreach (CadSpace space in _document.Spaces)
            {
                if (ReferenceEquals(space.Layout, layout))
                {
                    return space;
                }
            }

            return null;
        }

        private DxfViewport InitializeSheetViewport(DxfLayout layout, CadEditScope scope)
        {
            if (
                layout == null
                || layout.ModelType
                || layout.BlockTableRecord == null
                || DxfBlockTableRecord.IsModelName(layout.BlockTableRecord.Name ?? string.Empty)
            )
            {
                return null;
            }

            DxfViewport sheet = layout.Initialize();
            sheet.UcsPerViewport = true;

            if (scope != null)
            {
                CadSpace space = FindSpace(layout);

                if (space != null)
                {
                    scope.Added(space, sheet);
                }
                else
                {
                    _document.InvalidateHandles();
                }
            }
            else
            {
                _document.InvalidateHandles();
            }

            return sheet;
        }

        private static string LayoutKey(DxfLayout layout) =>
            !string.IsNullOrEmpty(layout.Handle) ? layout.Handle : layout.LayoutName;

        private static int ReadLayoutIconBits(DxfLayout layout)
        {
            DxfViewport sheet = SheetViewport(layout);
            return sheet == null ? 1 : Bits(sheet.UcsIconVisible, sheet.UcsIconAtOrigin);
        }

        private static DxfViewport SheetViewport(DxfLayout layout)
        {
            if (layout == null)
            {
                return null;
            }

            foreach (DxfViewport viewport in layout.GetViewports())
            {
                if (!viewport.IsErased && viewport.Id == 1)
                {
                    return viewport;
                }
            }

            return null;
        }

        private static int Bits(bool on, bool atOrigin) => (on ? 1 : 0) | (atOrigin ? 2 : 0);

        private readonly struct IconTarget
        {
            public readonly string ViewportHandle;
            public readonly string LayoutKey;
            public readonly int TileId;

            private IconTarget(string viewportHandle, string layoutKey, int tileId = 0)
            {
                ViewportHandle = viewportHandle;
                LayoutKey = layoutKey;
                TileId = tileId;
            }

            public bool IsModel => ViewportHandle == null && LayoutKey == null;

            public static IconTarget Model => default;

            public static IconTarget ForModelTile(int tileId) => new IconTarget(null, null, tileId);

            public static IconTarget ForViewport(string handle) => new IconTarget(handle, null);

            public static IconTarget ForLayout(string key) => new IconTarget(null, key);
        }

        private readonly struct SavedIcon
        {
            public readonly int Bits;
            public readonly string LayoutKey;
            public readonly bool FallbackToLayout;

            public SavedIcon(int bits, string layoutKey, bool fallbackToLayout)
            {
                Bits = bits;
                LayoutKey = layoutKey;
                FallbackToLayout = fallbackToLayout;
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
