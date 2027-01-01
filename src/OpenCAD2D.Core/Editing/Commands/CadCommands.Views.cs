using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Named views, as AutoCAD 2021 keeps and asks them: VIEW, the View Manager, where the window has one, and -VIEW, its ?,
    /// Delete, Orthographic, Restore, Save, sEttings and Window in AutoCAD's words. A view is a record of the VIEW table
    /// (<see cref="DxfViewTableRecord"/>), its layer snapshot the hidden layer state ACAD_VIEWS_ and its name; each run that
    /// changes the drawing is one undo step, restoring a view on screen is not, as ZOOM is not.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] ViewOptions =
        {
            "?",
            "Delete",
            "Orthographic",
            "Restore",
            "Save",
            "sEttings",
            "Window",
        };

        /// <summary>VIEW: the View Manager, shown again after each pick, until OK or Cancel; with no window, -VIEW's prompts.</summary>
        private static IEnumerable<CadPrompt> ViewManager(CadCommandContext c)
        {
            var request = new CadViewManagerRequest(c.Document);
            CadGroupMark mark = null;
            bool accepted = false;

            // Whatever way the dialog ends but OK (Cancel, Esc at a corner, an error), the changes it made while open are taken back.
            try
            {
                while (true)
                {
                    ReadViews(c, request);
                    request.Action = CadDialogAction.Cancel;
                    request.Pick = null;
                    request.Changing = (what, texts) =>
                    {
                        if (mark == null && what != "Apply")
                        {
                            c.OpenUndoStep();
                            mark = c.Document.MarkGroup();
                        }

                        string said = ChangeViewInDialog(c, request, what, texts);
                        ReadViews(c, request);
                        return said;
                    };

                    bool asked = c.Session.Request("VIEW", c.Document, request);
                    request.Changing = null;

                    if (!asked)
                    {
                        foreach (CadPrompt prompt in ViewTyped(c))
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    if (request.Action == CadDialogAction.Ok)
                    {
                        accepted = true;
                        if (request.ToRestore != null)
                        {
                            CadNamedViews.Restore(c, request.ToRestore);
                        }

                        yield break;
                    }

                    if (request.Action != CadDialogAction.SelectObjects)
                    {
                        yield break;
                    }

                    // Edit Boundaries… and Define window: two corners on the command line, the dialog hidden.
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                    if (!c.Input.IsPoint)
                    {
                        continue;
                    }

                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                    if (!c.Input.IsPoint)
                    {
                        continue;
                    }

                    DisplayBox box = CadNamedViews.Box(first, c.Input.Point);

                    if (!IsValidViewBox(box))
                    {
                        c.Write(CadTexts.Get("cmd.views.the-window-has-no-size"));
                        continue;
                    }

                    if (request.Pick == "NewWindow")
                    {
                        request.NewWindow = box;
                    }
                    else if (CadNamedViews.Find(c, request.Selected) != null)
                    {
                        if (mark == null)
                        {
                            c.OpenUndoStep();
                            mark = c.Document.MarkGroup();
                        }

                        string name = request.Selected;
                        c.Apply(
                            new[]
                            {
                                new CadEditRecord(
                                    CadEditRecordKind.TableChanged,
                                    null,
                                    "View boundaries", // not translated: the name of an edit, read by programs
                                    name,
                                    Values(box.MinX, box.MinY, box.MaxX, box.MaxY)
                                ),
                            },
                            s => CadNamedViews.Bound(CadNamedViews.Find(c, name), box)
                        );
                    }
                }
            }
            finally
            {
                if (!accepted && mark != null)
                {
                    c.Document.BackTo(mark);
                }
            }
        }

        /// <summary>The views read into the request, model views then layout views; the view on screen as Current.</summary>
        private static void ReadViews(CadCommandContext c, CadViewManagerRequest request)
        {
            var rows = new List<CadViewRow>();

            foreach (DxfViewTableRecord view in c.Database.ViewTable)
            {
                rows.Add(
                    new CadViewRow(
                        view.Name,
                        view.IsPaperspaceView,
                        view.LayerState.Length > 0,
                        view.CenterPoint.X,
                        view.CenterPoint.Y,
                        view.Height,
                        view.Width,
                        view.ViewTwist * 180.0 / Math.PI
                    )
                );
            }

            rows.Sort(
                (a, b) =>
                {
                    int order = a.IsPaperspace.CompareTo(b.IsPaperspace);
                    order = order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                    return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
                }
            );

            request.Views = rows;
            CadView shown = c.Session.View;
            DisplayBox box = shown == null ? DisplayBox.Empty : CadNamedViews.ShownBox(c.Session);
            request.CurrentView =
                shown == null
                    ? null
                    : new CadViewRow(
                        "Current",
                        !c.Document.WorkingSpace.IsModel,
                        false,
                        (box.MinX + box.MaxX) / 2.0,
                        (box.MinY + box.MaxY) / 2.0,
                        box.Height,
                        box.Width,
                        0.0
                    );

            if (request.Selected != null && CadNamedViews.Find(c, request.Selected) == null)
            {
                request.Selected = null;
            }

            if (request.ToRestore != null && CadNamedViews.Find(c, request.ToRestore) == null)
            {
                request.ToRestore = null;
            }
        }

        /// <summary>A change of the dialog's made at once, an edit of the command's step; what it says where it is refused, else null.</summary>
        private static string ChangeViewInDialog(
            CadCommandContext c,
            CadViewManagerRequest request,
            string what,
            string[] texts
        )
        {
            if (what == "New")
            {
                string name = (request.NewName ?? string.Empty).Trim();

                if (!CadNamedViews.IsName(name))
                {
                    return CadTexts.Get("cmd.views.invalid-view-name");
                }

                if (CadNamedViews.Find(c, name) != null && texts[0] != "1")
                {
                    return CadTexts.Format("cmd.views.a-view-named-already-exists", name);
                }

                DisplayBox? box = request.NewWindow ?? Shown(c);

                if (box == null)
                {
                    return CadTexts.Get("cmd.views.there-is-no-view-to-save");
                }

                CadNamedViews.Save(
                    c,
                    name,
                    box.Value,
                    request.NewLayerSnapshot,
                    through: request.NewWindow == null ? c.Document.ActiveViewport : null
                );
                request.Selected = CadNamedViews.Find(c, name).Name;
                request.NewWindow = null;
                request.IsNewViewOpen = false;
                return null;
            }

            if (what == "Apply")
            {
                if (request.ToRestore == null)
                {
                    return CadTexts.Get("cmd.views.choose-a-view-and-set-current");
                }

                CadNamedViews.Restore(c, request.ToRestore);
                return null;
            }

            DxfViewTableRecord view = CadNamedViews.Find(c, request.Selected);

            if (view == null)
            {
                return CadTexts.Get("cmd.views.choose-a-named-view-in-the");
            }

            string chosen = view.Name;

            switch (what)
            {
                case "Delete":
                    CadNamedViews.Delete(c, new[] { chosen });
                    request.Selected = null;
                    return null;
                case "Layers":
                    CadNamedViews.Snapshot(c, chosen, true);
                    return null;
                case "Rename":
                    string typed = (texts[0] ?? string.Empty).Trim();

                    if (!CadNamedViews.IsName(typed))
                    {
                        return CadTexts.Get("cmd.views.invalid-view-name");
                    }

                    DxfViewTableRecord other = CadNamedViews.Find(c, typed);

                    if (other != null && !string.Equals(other.Name, chosen, StringComparison.Ordinal))
                    {
                        return CadTexts.Format("cmd.views.a-view-named-already-exists", typed);
                    }

                    c.Apply(
                        new[]
                        {
                            // A view is read by nothing that is drawn: a viewport keeps the view it was given, not its name.
                            // not translated: the name of an edit, read by programs
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename view", chosen, typed)
                            {
                                DrawsNothing = true,
                            },
                        },
                        s => CadNamedViews.Rename(c, chosen, typed)
                    );
                    request.Selected = typed;
                    return null;
                default:
                    if (
                        !double.TryParse(texts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double height)
                        || !(height > 0.0)
                        || double.IsInfinity(height)
                        || !double.TryParse(
                            texts[1],
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double width
                        )
                        || !(width > 0.0)
                        || double.IsInfinity(width)
                    )
                    {
                        return CadTexts.Get("cmd.views.a-views-height-and-width-are");
                    }

                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "View size", // not translated: the name of an edit, read by programs
                                chosen,
                                Values(height, width)
                            ),
                        },
                        s =>
                        {
                            DxfViewTableRecord record = CadNamedViews.Find(c, chosen);
                            record.Height = height;
                            record.Width = width;
                        }
                    );
                    return null;
            }
        }

        /// <summary>-VIEW: AutoCAD 2021's options, as its -VIEW asks them.</summary>
        private static IEnumerable<CadPrompt> ViewTyped(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), ViewOptions);

                if (c.Input.Is("?"))
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.views.enter-view-name-s-to-list"), "*");
                    ListViews(c, c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*");
                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                switch (c.Input.Text)
                {
                    case "Delete":
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.views.enter-view-name-s-to-delete"));

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            List<string> names = CadNamedViews.Matching(c, c.Input.Text);

                            if (names.Count == 0)
                            {
                                c.Write(CadTexts.Get("cmd.views.no-matching-view-names-found"));
                            }
                            else
                            {
                                c.OpenUndoStep();
                                CadNamedViews.Delete(c, names);
                            }
                        }

                        yield break;
                    case "Orthographic":
                        yield return CadPrompt
                            .ForKeyword(
                                CadTexts.Get("cmd.common.enter-an-option"),
                                new[] { "Top", "Bottom", "Front", "BAck", "Left", "Right" },
                                "Top"
                            )
                            .WithDefaultTight();

                        if (c.Input.IsNone || c.Input.Is("Top"))
                        {
                            PlanView(c, "-VIEW");
                        }
                        else if (c.Input.Kind == CadInputKind.Keyword)
                        {
                            c.Write(CadTexts.Get("cmd.views.orthographic-views-other-than-top-look"));
                        }

                        yield break;
                    case "Restore":
                        while (true)
                        {
                            yield return CadPrompt.ForString(CadTexts.Get("cmd.views.enter-view-name-to-restore"));

                            if (c.Input.Kind != CadInputKind.Text || string.IsNullOrWhiteSpace(c.Input.Text))
                            {
                                yield break;
                            }

                            string typedName = c.Input.Text.Trim();
                            DxfViewTableRecord view = CadNamedViews.Find(c, typedName);

                            if (view == null)
                            {
                                c.Write(CadTexts.Format("cmd.views.cannot-find-view", typedName));
                                continue;
                            }

                            string restoreName = view.Name;
                            string through = null;

                            // A view of model space restored in a layout goes into a viewport: the one worked through, else one picked
                            // ("Restoring Model space view." and "Select Viewport for view:", as AutoCAD 2021 asks).
                            if (!view.IsPaperspaceView && !c.Document.CurrentSpace.IsModel)
                            {
                                through = c.Document.ActiveViewport?.Handle;

                                if (through == null)
                                {
                                    c.Write(CadTexts.Get("cmd.views.restoring-model-space-view"));

                                    while (through == null)
                                    {
                                        yield return CadPrompt.ForEntity(
                                            CadTexts.Get("cmd.views.select-viewport-for-view")
                                        );

                                        if (c.Input.Kind != CadInputKind.Selection)
                                        {
                                            break;
                                        }

                                        if (
                                            c.Document.FindEntity(c.Input.Handles[0]) is DxfViewport picked
                                            && picked.Number != 1
                                        )
                                        {
                                            through = picked.Handle;
                                        }
                                    }

                                    if (through == null)
                                    {
                                        yield break;
                                    }
                                }
                            }

                            CadNamedViews.Restore(c, restoreName, through);
                            yield break;
                        }
                    case "Save":
                    case "Window":
                        bool window = c.Input.Is("Window");
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.views.enter-view-name-to-save"));
                        string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                        if (!CadNamedViews.IsName(name))
                        {
                            if (name.Length > 0)
                            {
                                c.Write(CadTexts.Get("cmd.views.invalid-view-name"));
                            }

                            yield break;
                        }

                        DisplayBox? box = Shown(c);

                        if (window)
                        {
                            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                            if (!c.Input.IsPoint)
                            {
                                yield break;
                            }

                            GeoPoint2 first = c.Input.Point;
                            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                            if (!c.Input.IsPoint)
                            {
                                yield break;
                            }

                            box = CadNamedViews.Box(first, c.Input.Point);
                        }

                        if (box == null || !IsValidViewBox(box.Value))
                        {
                            c.Write(CadTexts.Get("cmd.views.there-is-no-view-to-save"));
                            yield break;
                        }

                        if (CadNamedViews.Find(c, name) != null && !ExpertAtLeast(c, 4))
                        {
                            yield return CadPrompt
                                .ForKeyword(
                                    CadTexts.Format(
                                        "cmd.views.view-already-exists-replace-it",
                                        CadNamedViews.Find(c, name).Name
                                    ),
                                    Array.Empty<string>(),
                                    "N"
                                )
                                .Hiding("Yes", "No")
                                .WithoutColon();

                            if (!c.Input.Is("Yes"))
                            {
                                yield break;
                            }
                        }

                        bool saveUcs = !window && UcsViewEnabled(c.Session);
                        c.OpenUndoStep();
                        CadNamedViews.Save(
                            c,
                            name,
                            box.Value,
                            false,
                            saveUcs,
                            window ? null : c.Document.ActiveViewport
                        );

                        if (saveUcs)
                        {
                            c.Write(CadTexts.Get("cmd.views.ucsview-1-ucs-will-be-saved"));
                        }

                        yield break;
                    default:
                        while (true)
                        {
                            yield return CadPrompt.ForKeyword(
                                CadTexts.Get("cmd.common.enter-an-option"),
                                new[]
                                {
                                    "Background",
                                    "Categorize",
                                    "Layer snapshot",
                                    "live Section",
                                    "Ucs",
                                    "Visual style",
                                }
                            );

                            if (c.Input.Kind != CadInputKind.Keyword)
                            {
                                break;
                            }

                            if (c.Input.Is("Ucs"))
                            {
                                bool current = UcsViewEnabled(c.Session);
                                yield return CadPrompt
                                    .ForKeyword(
                                        CadTexts.Get("cmd.views.save-current-ucs-with-named-views"),
                                        new[] { "Yes", "No" },
                                        current ? "Yes" : "No"
                                    )
                                    .WithKeywordsTight()
                                    .WithDefaultTight();

                                if (c.Input.Is("Yes") || c.Input.Is("No"))
                                {
                                    c.Remember(UcsViewKey, c.Input.Is("Yes") ? 1.0 : 0.0);
                                }

                                continue;
                            }

                            if (!c.Input.Is("Layer snapshot"))
                            {
                                c.Write(CadTexts.Get("cmd.views.a-drawing-here-is-2d-of"));
                                continue;
                            }

                            while (true)
                            {
                                yield return CadPrompt
                                    .ForKeywordOrText(
                                        CadTexts.Get("cmd.views.enter-view-name-to-edit-layer"),
                                        new[] { "?" },
                                        null
                                    )
                                    .KeepingSpacesWhenTyped();

                                if (c.Input.Is("?"))
                                {
                                    yield return CadPrompt.ForString(
                                        CadTexts.Get("cmd.views.enter-view-name-s-to-list"),
                                        "*"
                                    );
                                    ListViews(c, c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*");
                                    continue;
                                }

                                if (c.Input.Kind != CadInputKind.Text)
                                {
                                    break;
                                }

                                DxfViewTableRecord view = CadNamedViews.Find(c, c.Input.Text.Trim());

                                if (view == null)
                                {
                                    c.Write(CadTexts.Get("cmd.views.no-matching-view-names-found"));
                                    continue;
                                }

                                string chosen = view.Name;
                                yield return CadPrompt
                                    .ForKeyword(
                                        CadTexts.Get("cmd.common.enter-an-option"),
                                        new[] { "Save", "Delete" },
                                        "Cancel"
                                    )
                                    .Hiding("Cancel");

                                if (c.Input.Is("Save") || c.Input.Is("Delete"))
                                {
                                    c.OpenUndoStep();
                                    CadNamedViews.Snapshot(c, chosen, c.Input.Is("Save"));
                                }

                                break;
                            }
                        }

                        continue;
                }
            }
        }

        private static bool IsValidViewBox(DisplayBox box) =>
            box.Width > 0.0
            && box.Height > 0.0
            && !double.IsNaN(box.Width)
            && !double.IsInfinity(box.Width)
            && !double.IsNaN(box.Height)
            && !double.IsInfinity(box.Height)
            && !double.IsNaN(box.MinX)
            && !double.IsInfinity(box.MinX)
            && !double.IsNaN(box.MinY)
            && !double.IsInfinity(box.MinY)
            && !double.IsNaN(box.MaxX)
            && !double.IsInfinity(box.MaxX)
            && !double.IsNaN(box.MaxY)
            && !double.IsInfinity(box.MaxY);

        /// <summary>-VIEW ?: the views whose names match, each with M for model space or P for a layout, as AutoCAD 2021 lists them.</summary>
        private static void ListViews(CadCommandContext c, string pattern)
        {
            List<string> names = CadNamedViews.Matching(c, pattern);
            c.Write(CadTexts.Get("cmd.views.saved-views"));

            if (names.Count == 0)
            {
                c.Write(CadTexts.Join("  ", CadTexts.Get("cmd.views.no-matching-views-found")));
                return;
            }

            c.Write(CadTexts.Get("cmd.views.view-name-space"));

            foreach (string name in names)
            {
                c.Write(("\"" + name + "\"").PadRight(35) + (CadNamedViews.Find(c, name).IsPaperspaceView ? "P" : "M"));
            }
        }

        /// <summary>What the canvas shows of the space on screen; null where it shows none.</summary>
        private static DisplayBox? Shown(CadCommandContext c) => CadNamedViews.ShownBox(c.Session);
    }
}
