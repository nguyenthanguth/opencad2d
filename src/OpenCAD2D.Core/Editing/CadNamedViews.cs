using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The named views of a drawing, as -VIEW and the View Manager keep them and as <see cref="CadEditor"/> keeps them: a view
    /// is a record of the VIEW table (<see cref="DxfViewTableRecord"/>), its layer snapshot the hidden layer state ACAD_VIEWS_
    /// and its name. Each helper is one the commands call, with the context of the command whose undo step the edit joins, so
    /// that a view saved, restored or deleted through the editor is what the command makes of it.
    /// </summary>
    internal static class CadNamedViews
    {
        /// <summary>The names of the views that match a list of patterns, each with its wildcards, in ordinal order, letters of either case alike.</summary>
        internal static List<string> Matching(CadCommandContext c, string patterns)
        {
            string[] wanted = (string.IsNullOrWhiteSpace(patterns) ? "*" : patterns)
                .Split(',')
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToArray();
            var names = new List<string>();

            foreach (DxfViewTableRecord view in c.Database.ViewTable)
            {
                if (wanted.Any(p => CadWildcard.IsMatch(view.Name, p, true)))
                {
                    names.Add(view.Name);
                }
            }

            names.Sort(
                (a, b) =>
                {
                    int order = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                    return order != 0 ? order : string.CompareOrdinal(a, b);
                }
            );

            return names;
        }

        /// <summary>A view's name AutoCAD takes: not empty, 255 letters at most, no space at either end and none of &lt;&gt;/\":;?*|=`.</summary>
        internal static bool IsName(string name) =>
            !string.IsNullOrEmpty(name)
            && name.Length <= 255
            && name.Trim().Length == name.Length
            && name.IndexOfAny("<>/\\\":;?*|=`".ToCharArray()) < 0
            && !name.Any(ch => ch < ' ');

        internal static DxfViewTableRecord Find(CadCommandContext c, string name) =>
            string.IsNullOrEmpty(name) || !c.Database.ViewTable.Has(name) ? null : c.Database.ViewTable[name];

        internal static DisplayBox Box(GeoPoint2 a, GeoPoint2 b) => CadZoom.Window(a, b);

        /// <summary>The group order of AcDbViewTableRecord in AutoCAD 2021 DXF, used to read and write UCS groups 72/110-112/79/146/345.</summary>
        internal static readonly IReadOnlyList<int> ViewRecordOrder = Array.AsReadOnly(
            new[]
            {
                100,
                100,
                2,
                70,
                40,
                10,
                20,
                41,
                11,
                21,
                31,
                12,
                22,
                32,
                42,
                43,
                44,
                50,
                71,
                281,
                72,
                110,
                120,
                130,
                111,
                121,
                131,
                112,
                122,
                132,
                79,
                146,
                345,
                346,
                73,
                332,
                334,
                348,
                361,
            }
        );

        /// <summary>Named UCS remembered for a view saved before <see cref="CadUcsManager.WriteTo"/> adds its UCS table record on save.</summary>
        private static readonly ConditionalWeakTable<DxfViewTableRecord, string> SavedUcsNames =
            new ConditionalWeakTable<DxfViewTableRecord, string>();

        /// <summary>
        /// The box of the view on screen, as -VIEW Save saves it: through a viewport, what the viewport's frame shows of model
        /// space (AutoCAD 2021: a viewport 8.4 by 6.4 zoomed about (100, 100) to 50 high saves a model view 65.625 by 50).
        /// </summary>
        internal static DisplayBox ShownBox(CadCommandSession session) =>
            session.Document.ActiveViewport is DxfViewport viewport
                ? CadViewports.ViewBox(viewport)
                : session.CommandView.VisibleBox;

        /// <summary>A view of a box saved in the space worked in, an edit of the command's step: made, or redefined where the name has one; its layer snapshot and current UCS saved where asked.</summary>
        /// <remarks>
        /// Where <paramref name="through"/> is a twisted viewport the view is the viewport's own, as AutoCAD 2021 saves it: the
        /// centre, target and twist it keeps and its height, the width in the frame's shape.
        /// </remarks>
        internal static void Save(
            CadCommandContext c,
            string name,
            DisplayBox box,
            bool snapshot,
            bool saveUcs = false,
            DxfViewport through = null
        )
        {
            // A view through a twisted or clipped viewport is the viewport's own: its clip distances are from its target.
            bool turned = through != null && (through.TwistAngle != 0.0 || through.FrontClipOn || through.BackClipOn);
            bool paper = !c.Document.WorkingSpace.IsModel;
            CadUcs ucsToSave = saveUcs ? c.Document.Ucs.Current : null;
            CadEditResult saved = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "View", null, name)
                    {
                        IsLayerLook = true,
                        IsViewOrState = true,
                    },
                },
                s =>
                {
                    DxfViewTableRecord view = Find(c, name);
                    bool redefined = view != null;

                    if (view == null)
                    {
                        view = new DxfViewTableRecord
                        {
                            Name = name,
                            IsPaperspaceView = paper,
                            CenterPoint = new GeoPoint2((box.MinX + box.MaxX) / 2.0, (box.MinY + box.MaxY) / 2.0),
                            Height = box.Height,
                            Width = box.Width,
                        };
                        s.Database.ViewTable.Add(view);
                    }
                    else
                    {
                        view.IsPaperspaceView = paper;
                        Bound(view, box);
                    }

                    if (turned)
                    {
                        view.CenterPoint = through.ViewCenter;
                        view.Height = through.ViewHeight;
                        view.Width = through.ViewHeight * through.Width / through.Height;
                    }

                    view.Target = turned ? through.ViewTarget : GeoPoint3.Origin;
                    view.ViewTwist = turned ? through.TwistAngle : 0.0;

                    if (through == null)
                    {
                        CadTiledViewport tile = paper ? null : s.Document.TiledViewports.ClipNow();

                        // A new view of a tile that clips nothing is left as it is made.
                        if (redefined || (tile != null && (tile.ViewMode & 6) != 0))
                        {
                            TakeClip(view, tile);
                        }

                        if (tile != null)
                        {
                            TakeLook(view, s.Database);
                        }
                    }
                    else
                    {
                        view.FrontClipEnabled = through.FrontClipOn;
                        view.BackClipEnabled = through.BackClipOn;
                        view.FrontClipAtEye = through.FrontClipAtEyeOn;
                        view.FrontClipDistance = through.FrontClipDistance;
                        view.BackClipDistance = through.BackClipDistance;
                    }

                    // A view saved in a layout remembers the layout, as AutoCAD's -VIEW Save does; one of model space has none.
                    view.Layout = paper ? c.Document.CurrentSpace.Layout : null;
                    WriteUcs(view, s.Database, ucsToSave);

                    // The elevation goes with the UCS, as AutoCAD 2021 saves it from the current tile.
                    if (
                        through == null
                        && !paper
                        && ucsToSave != null
                        && Math.Abs(view.Elevation - s.Database.Elevation) > 1E-12
                    )
                    {
                        view.Elevation = s.Database.Elevation;
                    }
                }
            );

            if (snapshot && saved.Succeeded)
            {
                DxfViewTableRecord savedView = Find(c, name);

                if (savedView != null)
                {
                    Snapshot(c, savedView.Name, true);
                }
            }
        }

        // A view saved from no viewport takes the clipping of where it is saved from, as AutoCAD 2021's does: that of model
        // space's current tile, none on the paper. A view clipped 50 in front, saved over from an unclipped model space, is
        // clipped no more.
        private static void TakeClip(DxfViewTableRecord view, CadTiledViewport tile)
        {
            view.FrontClipEnabled = tile != null && (tile.ViewMode & 2) != 0;
            view.BackClipEnabled = tile != null && (tile.ViewMode & 4) != 0;

            if (tile != null)
            {
                view.FrontClipAtEye = (tile.ViewMode & 16) == 0;
                view.FrontClipDistance = tile.FrontClipDistance;
                view.BackClipDistance = tile.BackClipDistance;
            }
        }

        // A view saved on the Model tab is seen as the current tile is, as AutoCAD 2021's -VIEW Save keeps it: its view
        // direction, target, twist, lens, render mode (281) and visual style (348), each written only where it is not the
        // view's already.
        private static void TakeLook(DxfViewTableRecord view, DxfDatabase database)
        {
            if (!database.ViewportTable.Has("*Active"))
            {
                return;
            }

            DxfViewportTableRecord tile = database.ViewportTable["*Active"];

            if ((view.ViewDirection - tile.ViewDirection).Length > 1E-12)
            {
                view.ViewDirection = tile.ViewDirection;
            }

            if ((view.Target - tile.Target).Length > 1E-12)
            {
                view.Target = tile.Target;
            }

            if (Math.Abs(view.ViewTwist - tile.ViewTwist) > 1E-12)
            {
                view.ViewTwist = tile.ViewTwist;
            }

            if (Math.Abs(view.LensLength - tile.LensLength) > 1E-12)
            {
                view.LensLength = tile.LensLength;
            }

            DxfFile file = view.Item?.File;
            DxfItem record = file
                ?.TableItems("VPORT")
                .FirstOrDefault(i =>
                    !i.IsRemoved
                    && string.Equals(file.ValueOf(i, 2)?.Trim(), "*Active", StringComparison.OrdinalIgnoreCase)
                );

            if (record == null || !file.Supports(1021))
            {
                return;
            }

            var values = new List<KeyValuePair<int, string>>();

            foreach (int code in new[] { 281, 348 })
            {
                string held = file.ValueOf(record, code)?.Trim();

                if (held != null && held != (file.ValueOf(view.Item, code)?.Trim() ?? "0"))
                {
                    values.Add(new KeyValuePair<int, string>(code, held));
                }
            }

            if (values.Count > 0)
            {
                file.SetValues(view.Item, values, ViewRecordOrder, false);
            }
        }

        private static string FormatReal(double value) =>
            (value + 0.0).ToString("0.0###############", CultureInfo.InvariantCulture);

        private static bool TryReadReal(DxfFile file, DxfItem item, int code, out double value)
        {
            string raw = file.ValueOf(item, code);
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && Guard.IsFinite(value);
        }

        /// <summary>Writes or clears DXF groups 72, 110-132, 79, 146 and 345 on a VIEW record (R2000+).</summary>
        internal static void WriteUcs(DxfViewTableRecord view, DxfDatabase database, CadUcs ucs)
        {
            if (view?.Item?.File == null || !view.Item.File.Supports(1015))
            {
                return;
            }

            DxfFile file = view.Item.File;

            if (ucs == null)
            {
                SavedUcsNames.Remove(view);
                file.SetValues(
                    view.Item,
                    new[]
                    {
                        new KeyValuePair<int, string>(72, "0"),
                        new KeyValuePair<int, string>(110, null),
                        new KeyValuePair<int, string>(120, null),
                        new KeyValuePair<int, string>(130, null),
                        new KeyValuePair<int, string>(111, null),
                        new KeyValuePair<int, string>(121, null),
                        new KeyValuePair<int, string>(131, null),
                        new KeyValuePair<int, string>(112, null),
                        new KeyValuePair<int, string>(122, null),
                        new KeyValuePair<int, string>(132, null),
                        new KeyValuePair<int, string>(79, null),
                        new KeyValuePair<int, string>(146, null),
                        new KeyValuePair<int, string>(345, null),
                    },
                    ViewRecordOrder,
                    false
                );
                return;
            }

            string ucsHandle =
                !string.IsNullOrEmpty(ucs.Name) && database.UcsTable.Has(ucs.Name)
                    ? database.UcsTable[ucs.Name].Handle
                    : null;

            SavedUcsNames.Remove(view);

            if (!string.IsNullOrEmpty(ucs.Name))
            {
                SavedUcsNames.Add(view, ucs.Name);
            }

            file.SetValues(
                view.Item,
                new[]
                {
                    new KeyValuePair<int, string>(72, "1"),
                    new KeyValuePair<int, string>(110, FormatReal(ucs.Origin.X)),
                    new KeyValuePair<int, string>(120, FormatReal(ucs.Origin.Y)),
                    new KeyValuePair<int, string>(130, FormatReal(ucs.Origin.Z)),
                    new KeyValuePair<int, string>(111, FormatReal(ucs.XAxis.X)),
                    new KeyValuePair<int, string>(121, FormatReal(ucs.XAxis.Y)),
                    new KeyValuePair<int, string>(131, FormatReal(ucs.XAxis.Z)),
                    new KeyValuePair<int, string>(112, FormatReal(ucs.YAxis.X)),
                    new KeyValuePair<int, string>(122, FormatReal(ucs.YAxis.Y)),
                    new KeyValuePair<int, string>(132, FormatReal(ucs.YAxis.Z)),
                    new KeyValuePair<int, string>(79, "0"),
                    new KeyValuePair<int, string>(146, "0.0"),
                    new KeyValuePair<int, string>(345, ucsHandle),
                },
                ViewRecordOrder,
                false
            );
        }

        /// <summary>Backfills group 345 (named UCS table handle) on VIEW records whose UCS was added to <c>UcsTable</c> when saving.</summary>
        internal static void SyncUcsHandles(DxfDatabase database)
        {
            if (database?.ViewTable == null || database.UcsTable == null)
            {
                return;
            }

            foreach (DxfViewTableRecord view in database.ViewTable)
            {
                if (
                    view?.Item?.File == null
                    || !view.Item.File.Supports(1015)
                    || !SavedUcsNames.TryGetValue(view, out string ucsName)
                    || string.IsNullOrEmpty(ucsName)
                )
                {
                    continue;
                }

                if (!string.Equals(view.Item.File.ValueOf(view.Item, 72)?.Trim(), "1", StringComparison.Ordinal))
                {
                    continue;
                }

                string handle = database.UcsTable.Has(ucsName) ? database.UcsTable[ucsName].Handle : null;

                if (!string.IsNullOrEmpty(handle))
                {
                    view.Item.File.SetValues(
                        view.Item,
                        new[] { new KeyValuePair<int, string>(345, handle) },
                        ViewRecordOrder,
                        false
                    );
                }
            }
        }

        /// <summary>Reads the UCS saved with a VIEW record (group 72 == 1); null when none is associated or data is invalid.</summary>
        internal static CadUcs ReadUcs(CadCommandContext c, DxfViewTableRecord view)
        {
            if (view?.Item?.File == null)
            {
                return null;
            }

            DxfFile file = view.Item.File;
            string flag = file.ValueOf(view.Item, 72)?.Trim();

            if (!string.Equals(flag, "1", StringComparison.Ordinal))
            {
                return null;
            }

            if (
                !TryReadReal(file, view.Item, 110, out double ox)
                || !TryReadReal(file, view.Item, 120, out double oy)
                || !TryReadReal(file, view.Item, 130, out double oz)
                || !TryReadReal(file, view.Item, 111, out double xx)
                || !TryReadReal(file, view.Item, 121, out double xy)
                || !TryReadReal(file, view.Item, 131, out double xz)
                || !TryReadReal(file, view.Item, 112, out double yx)
                || !TryReadReal(file, view.Item, 122, out double yy)
                || !TryReadReal(file, view.Item, 132, out double yz)
            )
            {
                return null;
            }

            string ucsName = null;
            string handle345 = file.ValueOf(view.Item, 345)?.Trim();

            if (!string.IsNullOrEmpty(handle345))
            {
                foreach (DxfUcsTableRecord rec in c.Database.UcsTable)
                {
                    if (string.Equals(rec.Handle, handle345, StringComparison.OrdinalIgnoreCase))
                    {
                        ucsName = c.Document.Ucs.Find(rec.Name)?.Name;
                        break;
                    }
                }
            }
            else if (SavedUcsNames.TryGetValue(view, out string remembered))
            {
                ucsName = c.Document.Ucs.Find(remembered)?.Name;
            }

            try
            {
                return new CadUcs(
                    new GeoPoint3(ox, oy, oz),
                    new GeoVector3(xx, xy, xz),
                    new GeoVector3(yx, yy, yz),
                    ucsName
                );
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>A view's centre, height and width set from a box.</summary>
        internal static void Bound(DxfViewTableRecord view, DisplayBox box)
        {
            view.CenterPoint = new GeoPoint2((box.MinX + box.MaxX) / 2.0, (box.MinY + box.MaxY) / 2.0);
            view.Height = box.Height;
            view.Width = box.Width;
        }

        /// <summary>
        /// A view's layer snapshot saved from the layers as they stand, as the hidden state ACAD_VIEWS_ and its name with
        /// AutoCAD 2021's mask 0x8200, or deleted with the state; an edit of the command's step.
        /// </summary>
        internal static void Snapshot(CadCommandContext c, string name, bool save)
        {
            string state = CadLayerStates.ViewPrefix + name;
            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "View layer snapshot", // not translated: the name of an edit, read by programs
                        name,
                        save ? state : null
                    )
                    {
                        IsLayerLook = true,
                        IsViewOrState = true,
                    },
                },
                s =>
                {
                    DxfViewTableRecord view = Find(c, name);
                    string had = view.LayerState;

                    if (had.Length > 0 && !string.Equals(had, state, StringComparison.OrdinalIgnoreCase))
                    {
                        CadLayerStates.Delete(s.Database, had);
                    }

                    if (save)
                    {
                        CadLayerStates.Save(
                            s.Database,
                            state,
                            string.Empty,
                            CadLayerStates.Hidden | CadLayerStates.CurrentViewport
                        );
                        view.LayerState = state;
                    }
                    else
                    {
                        CadLayerStates.Delete(s.Database, state);
                        view.LayerState = string.Empty;
                    }
                }
            );
        }

        /// <summary>A view renamed, its layer snapshot's state given the name that goes with the new one.</summary>
        internal static void Rename(CadCommandContext c, string name, string newName)
        {
            DxfViewTableRecord view = Find(c, name);
            string state = view.LayerState;
            view.Name = newName;

            if (state.Length > 0 && CadLayerStates.Find(c.Database, state) != null)
            {
                string renamed = CadLayerStates.ViewPrefix + newName;
                CadLayerStates.Rename(c.Database, state, renamed);
                view.LayerState = renamed;
            }
        }

        /// <summary>Views erased with their layer snapshots, an edit of the command's step.</summary>
        internal static void Delete(CadCommandContext c, IReadOnlyList<string> names)
        {
            c.Apply(
                names
                    .Select(n => new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete view", n, null) // not translated: the name of an edit, read by programs
                    {
                        IsLayerLook = true,
                        IsViewOrState = true,
                    })
                    .ToArray(),
                s =>
                {
                    foreach (string name in names)
                    {
                        DxfViewTableRecord view = Find(c, name);
                        string state = view.LayerState;
                        view.Erase();

                        if (state.Length > 0)
                        {
                            CadLayerStates.Delete(s.Database, state);
                        }
                    }
                }
            );
        }

        /// <summary>
        /// A view shown: its space made current where the canvas shows another (a layout view in the layout it was saved in, else
        /// the layout on screen or the first layout), the canvas zoomed to it, and its layer snapshot restored, the one edit of
        /// the step. A view of model space given a viewport of the layout shown goes into that viewport, as AutoCAD 2021 puts it:
        /// the viewport shows the whole view, its centre the view's and its height the view's, or the view's width over the
        /// viewport's shape where that is more (a view 44.85 by 25.4 into a viewport 3 by 2 is shown 29.9 high), and the viewport
        /// is the one worked through afterwards.
        /// </summary>
        internal static void Restore(CadCommandContext c, string name, string viewport = null)
        {
            DxfViewTableRecord view = Find(c, name);

            if (view == null)
            {
                return;
            }

            // While a viewport is worked through it is model space: a view of model space goes into it, from the View Manager
            // as from -VIEW Restore.
            viewport = viewport ?? (view.IsPaperspaceView ? null : c.Document.ActiveViewport?.Handle);

            if (viewport != null)
            {
                RestoreInViewport(c, view, viewport);
                return;
            }

            // The centre is kept turned about the target (as a viewport keeps it): a twisted view is shown as the box round it.
            GeoPoint3 target = view.Target;
            double cos = Math.Cos(view.ViewTwist);
            double sin = Math.Sin(view.ViewTwist);
            var center = new GeoPoint2(
                target.X + cos * view.CenterPoint.X + sin * view.CenterPoint.Y,
                target.Y - sin * view.CenterPoint.X + cos * view.CenterPoint.Y
            );
            double wide = view.Width;
            double high = view.Height;

            if (view.ViewTwist != 0.0)
            {
                CadView.RotatedBounds(wide, high, view.ViewTwist, out wide, out high);
            }

            var box = new DisplayBox(
                center.X - wide / 2.0,
                center.Y - high / 2.0,
                center.X + wide / 2.0,
                center.Y + high / 2.0
            );
            CadSpace space = c.Document.CurrentSpace;
            string layout = view.IsPaperspaceView ? view.Layout?.Handle : null;
            CadSpace wanted = view.IsPaperspaceView
                ? c.Document.Spaces.FirstOrDefault(s =>
                    !s.IsModel
                    && layout != null
                    && string.Equals(s.Layout?.Handle, layout, StringComparison.OrdinalIgnoreCase)
                ) ?? (space.IsModel ? c.Document.Spaces.FirstOrDefault(s => !s.IsModel) : space)
                : c.Document.ModelSpace;

            if (wanted == null)
            {
                c.Write(CadTexts.Format("cmd.named-views.the-drawing-has-no-layout-to", view.Name));
                return;
            }

            if (wanted == space)
            {
                CadView shown = c.Session.CommandView;
                DisplayBox before = shown.VisibleBox;
                shown.ZoomTo(box, 0.0);
                c.OpenUndoStep();
                c.Document.RecordSpaceView(space, shown, before, c.Command.Name, false);
            }
            else
            {
                // Set PendingView before ShowSpace so a window listening to Document.Changed applies and records it
                // inside the open undo group; a headless session (View == null) applies it here in the same step, as
                // AutoCAD 2021 undoes cross-space -VIEW Restore in one U and records ZOOM Previous on the space landed in.
                c.OpenUndoStep();
                wanted.PendingView = box;
                CadEditResult shown = c.Document.ShowSpace(wanted, c.Command.Name);

                if (!shown.Succeeded)
                {
                    wanted.PendingView = null;
                    c.Write(shown.Message);
                    return;
                }

                if (wanted.PendingView.HasValue && c.Session.View == null)
                {
                    CadZoom.ApplyPendingView(c.Document, wanted, c.Session.ConsoleViewOf(wanted), c.Command.Name);
                }
            }

            // A model view restored on the Model tab gives the current tile its clipping, or takes the tile's away.
            if (wanted.IsModel)
            {
                c.Document.TiledViewports.GiveClip(view, c.Command.Name);
            }

            RestoreLayers(c, view);
            RestoreUcs(c, view);
        }

        /// <summary>A view's associated UCS restored into the active space, in the same undo step; non-planar or absent UCS is skipped.</summary>
        private static void RestoreUcs(CadCommandContext c, DxfViewTableRecord view)
        {
            CadUcs saved = ReadUcs(c, view);

            if (saved != null && saved.IsPlanar)
            {
                c.Document.Ucs.SetCurrent(saved);
            }
        }

        /// <summary>A view of model space shown through a viewport of the layout on screen, which is then the one worked through.</summary>
        internal static void RestoreInViewport(CadCommandContext c, DxfViewTableRecord view, string handle)
        {
            if (
                !(c.Document.FindEntity(handle) is DxfViewport viewport)
                || !(viewport.Height > 0.0)
                || !(viewport.Width > 0.0)
            )
            {
                return;
            }

            // The view shown whole: its height, or its width fitted to the viewport's shape where that takes more.
            double height = Math.Max(view.Height, view.Width * viewport.Height / viewport.Width);

            if (!(height > 0.0) || double.IsInfinity(height))
            {
                return;
            }
            c.OpenUndoStep();
            CadEditResult set = c.Document.SetViewportView(handle, view.CenterPoint, height, c.Command.Name);

            if (!set.Succeeded)
            {
                c.Write(set.Message);
                return;
            }

            TurnViewport(c, view, handle);
            GiveViewport(c, view, handle);
            c.Document.WorkThrough(handle, c.Command.Name);
            RestoreUcs(c, view);
        }

        /// <summary>A viewport given what a view restored into it gives beside its centre, height, target and twist.</summary>
        private static void GiveViewport(CadCommandContext c, DxfViewTableRecord view, string handle)
        {
            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "View", null, view.Name),
            };

            if (HasSnapshot(c.Database, view))
            {
                planned.Add(SnapshotRecord(view));
            }

            c.Apply(planned, s => GiveViewport(c, view, (DxfViewport)s.Document.FindEntity(handle), true));
        }

        /// <summary>
        /// Writes a view's clipping, UCS and layer snapshot into a viewport, as AutoCAD 2021 does on -VIEW Restore and MVIEW
        /// NAmed: the front and back clip as the view has them, off where it has none; its UCS where it keeps one and the
        /// viewport keeps one of its own (UCSVP), the viewport's left alone otherwise; and its layer snapshot as layers frozen
        /// in this viewport (<see cref="CadLayerStates.RestoreViewSnapshot"/>). A view 400 high with a UCS turned 30 degrees,
        /// clipped 50 in front and 20 behind, gives the viewport all three.
        /// </summary>
        internal static void GiveViewport(
            CadCommandContext c,
            DxfViewTableRecord view,
            DxfViewport viewport,
            bool currentLayer
        )
        {
            viewport.FrontClipDistance = view.FrontClipDistance;
            viewport.BackClipDistance = view.BackClipDistance;
            viewport.FrontClipOn = view.FrontClipEnabled;
            viewport.BackClipOn = view.BackClipEnabled;
            viewport.FrontClipAtEyeOn = view.FrontClipAtEye;
            CadUcs ucs = ReadUcs(c, view);

            if (ucs != null && viewport.UcsPerViewport)
            {
                viewport.SetUcs(ucs.Origin, ucs.XAxis, ucs.YAxis);

                if (view.UcsOrthographicType != DxfOrthographicView.NonOrthoView)
                {
                    viewport.SetUcs(view.UcsOrthographicType);
                }

                viewport.Elevation = view.Elevation;
                NameUcs(c, viewport, ucs.Name);
            }

            if (HasSnapshot(c.Database, view))
            {
                CadLayerStates.RestoreViewSnapshot(c.Database, view.LayerState, viewport, currentLayer);
            }
        }

        // The named system of a viewport's UCS (group 345), which the library reads and has no writer of. A system named since
        // the drawing was saved is not in its UCS table yet: it is written there with the viewport, so that there is a handle.
        private static void NameUcs(CadCommandContext c, DxfViewport viewport, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            DxfUcsTable table = c.Database.UcsTable;

            if (!table.Has(name))
            {
                CadUcs named = c.Document.Ucs.Find(name);

                if (named == null)
                {
                    return;
                }

                table.Add(
                    new DxfUcsTableRecord
                    {
                        Name = named.Name,
                        Origin = named.Origin,
                        XAxis = named.XAxis,
                        YAxis = named.YAxis,
                    }
                );
            }

            viewport.Item.File.SetValues(
                viewport.Item,
                new[] { new KeyValuePair<int, string>(345, table[name].Handle) },
                ViewportUcsOrder,
                false
            );
        }

        private static readonly IReadOnlyList<int> ViewportUcsOrder = Array.AsReadOnly(
            new[] { 71, 74, 110, 120, 130, 111, 121, 131, 112, 122, 132, 345, 346, 79, 146, 170, 61 }
        );

        /// <summary>Whether a view keeps a layer snapshot the drawing still holds.</summary>
        internal static bool HasSnapshot(DxfDatabase database, DxfViewTableRecord view) =>
            view.LayerState.Length > 0 && CadLayerStates.Find(database, view.LayerState) != null;

        /// <summary>The record of a view's layer snapshot restored into a viewport, which may thaw and switch on layers.</summary>
        internal static CadEditRecord SnapshotRecord(DxfViewTableRecord view) =>
            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Restore layer state", null, view.LayerState) // not translated: the name of an edit, read by programs
            {
                IsLayerLook = true,
                IsViewOrState = true,
            };

        /// <summary>A viewport given the target and twist of the view restored into it, where either differs.</summary>
        private static void TurnViewport(CadCommandContext c, DxfViewTableRecord view, string handle)
        {
            var viewport = (DxfViewport)c.Document.FindEntity(handle);
            GeoPoint3 target = view.Target;
            double twist = view.ViewTwist;
            Tolerance tolerance = c.Session.Tolerance;

            if (
                Math.Abs(viewport.TwistAngle - twist) <= tolerance.EqualVector
                && (viewport.ViewTarget - target).Length <= tolerance.EqualPoint
            )
            {
                return;
            }

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "View twist", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    var turned = (DxfViewport)s.Document.FindEntity(handle);
                    turned.ViewTarget = target;
                    turned.TwistAngle = twist;
                }
            );
        }

        /// <summary>A view's layer snapshot restored, as an edit of the command's step; nothing where the view keeps none.</summary>
        internal static void RestoreLayers(CadCommandContext c, DxfViewTableRecord view)
        {
            if (HasSnapshot(c.Database, view))
            {
                c.OpenUndoStep();
                c.Apply(new[] { SnapshotRecord(view) }, s =>
                    CadLayerStates.RestoreViewSnapshot(s.Database, view.LayerState, null, true)
                );
            }
        }
    }
}
