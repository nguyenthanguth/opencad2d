using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands of the user coordinate system: UCS, UCSICON, PLAN and UCSMAN, with AutoCAD's prompts. The presenter shows
    /// the drawing from above, so a system stays in the plan: its origin moves and it turns about Z, and the options that
    /// tilt it out of the plan (X, Y, Face, a Z axis off upright) say so and change nothing.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] UcsOptions =
        {
            "Face",
            "NAmed",
            "OBject",
            "Previous",
            "View",
            "World",
            "X",
            "Y",
            "Z",
            "ZAxis",
        };

        /// <summary>The words UCS takes beyond its options: the older prompts' ones, and E, AutoCAD 2021's hidden Entity for OBject.</summary>
        private static readonly HashSet<string> UcsTypedWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "O",
            "ORIGIN",
            "M",
            "MOVE",
            "3",
            "3POINT",
            "S",
            "SAVE",
            "R",
            "RESTORE",
            "D",
            "DEL",
            "DELETE",
            "?",
            "G",
            "ORTHOGRAPHIC",
            "A",
            "APPLY",
            "E",
        };

        internal static readonly string NotInPlan = CadTexts.Get("cmd.ucs.the-presenter-shows-the-drawing-from");

        /// <summary>
        /// UCS, as AutoCAD 2021 asks it: an origin, then a point on the X axis and one in the XY plane, each Enter keeping what
        /// it would change; or an option. M (Move), 3 (3point), S, R, D, ? and G (orthoGraphic) of the older prompts are taken
        /// as well. Refused in the Block Editor.
        /// </summary>
        private static IEnumerable<CadPrompt> Ucs(CadCommandContext c)
        {
            // The Block Editor works in the World UCS and refuses to change it, as AutoCAD 2021's does.
            if (c.Document.BlockEditor != null)
            {
                c.Write(CadTexts.Get("cmd.ucs.ucs-command-not-allowed-in-block"));
                yield break;
            }

            CadUcsManager systems = c.Document.Ucs;
            c.Write(CadTexts.Format("cmd.ucs.current-ucs-name", UcsName(systems.Current)));

            // What the command changes, the systems and the names saved or deleted, is one undo step.
            c.OpenUndoStep();
            string typed;

            // A word that is none of its options is refused and the origin asked again, as AutoCAD 2021 asks it.
            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.ucs.specify-origin-of-ucs"),
                    null,
                    UcsOptions,
                    "World",
                    true
                );
                typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().ToUpperInvariant() : null;

                if (typed != null && typed.Length > 1 && typed[0] == '_')
                {
                    typed = typed.Substring(1);
                }

                if (typed == null || UcsTypedWords.Contains(typed))
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.point-or-option"));
            }

            bool applied = false;

            if (c.Input.IsNone || c.Input.Is("World"))
            {
                systems.SetCurrent(CadUcs.World);
                applied = true;
            }
            else if (c.Input.IsPoint)
            {
                foreach (CadPrompt prompt in UcsByPoints(c, InputPoint3(c), false, () => applied = true))
                {
                    yield return prompt;
                }
            }
            else if (
                typed == "O"
                || typed == "ORIGIN"
                || typed == "M"
                || typed == "MOVE"
                || typed == "3"
                || typed == "3POINT"
            )
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.ucs.specify-new-origin-point"), null, null, "0,0,0");

                if (!c.Input.IsPoint && !c.Input.IsNone)
                {
                    yield break;
                }

                GeoPoint3 origin = c.Input.IsPoint ? InputPoint3(c) : c.Session.Ucs.Origin;

                if (typed.StartsWith("O", StringComparison.Ordinal) || typed.StartsWith("M", StringComparison.Ordinal))
                {
                    systems.SetCurrent(Moved(c.Session.Ucs, origin));
                    applied = true;
                }
                else
                {
                    foreach (CadPrompt prompt in UcsByPoints(c, origin, true, () => applied = true))
                    {
                        yield return prompt;
                    }
                }
            }
            else if (c.Input.Is("Previous"))
            {
                if (systems.Previous())
                {
                    applied = true;
                }
                else
                {
                    c.Write(CadTexts.Get("cmd.ucs.no-previous-coordinate-system-saved"));
                }
            }
            else if (c.Input.Is("View"))
            {
                // The view is always the plan, X to the right and Y up: the world's axes at the origin kept.
                systems.SetCurrent(Turned(c.Session.Ucs, c.Session.Ucs.Origin, 0.0));
                applied = true;
            }
            else if (c.Input.Is("Z"))
            {
                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.ucs.specify-rotation-angle-about-z-axis"),
                        Origin2(c.Session.Ucs),
                        null,
                        "90"
                    )
                    .Turning();

                if (c.Input.IsNone || c.Input.Kind == CadInputKind.Number)
                {
                    CadUcs ucs = c.Session.Ucs;
                    systems.SetCurrent(
                        Turned(ucs, ucs.Origin, ucs.AngleToWorld(c.Input.IsNone ? Math.PI / 2.0 : c.Input.Number))
                    );
                    applied = true;
                }
            }
            else if (c.Input.Is("ZAxis"))
            {
                foreach (CadPrompt prompt in UcsZAxis(c, () => applied = true))
                {
                    yield return prompt;
                }
            }
            else if (c.Input.Is("OBject") || typed == "E")
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.ucs.select-object-to-align-ucs"));

                if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
                {
                    CadUcs aligned = UcsOfObject(
                        c.Document.FindEntity(c.Input.Handles[0]),
                        c.Input.Point,
                        c.Session.Tolerance
                    );

                    if (aligned == null)
                    {
                        c.Write(CadTexts.Get("cmd.ucs.this-object-does-not-define-a"));
                    }
                    else if (!aligned.IsPlanar)
                    {
                        c.Write(NotInPlan);
                    }
                    else
                    {
                        systems.SetCurrent(aligned);
                        applied = true;
                    }
                }
            }
            else if (c.Input.Is("NAmed"))
            {
                while (true)
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.common.enter-an-option"),
                        new[] { "Restore", "Save", "Delete", "?" }
                    );

                    if (c.Input.Kind != CadInputKind.Keyword)
                    {
                        break;
                    }

                    string option = c.Input.Text;

                    foreach (CadPrompt prompt in UcsNamed(c, option, () => applied = true))
                    {
                        yield return prompt;
                    }

                    if (option != "?")
                    {
                        break;
                    }
                }
            }
            else if (
                typed == "S"
                || typed == "SAVE"
                || typed == "R"
                || typed == "RESTORE"
                || typed == "D"
                || typed == "DEL"
                || typed == "DELETE"
                || typed == "?"
            )
            {
                string option =
                    typed == "?" ? "?"
                    : typed.StartsWith("S", StringComparison.Ordinal) ? "Save"
                    : typed.StartsWith("R", StringComparison.Ordinal) ? "Restore"
                    : "Delete";

                foreach (CadPrompt prompt in UcsNamed(c, option, () => applied = true))
                {
                    yield return prompt;
                }
            }
            else if (typed == "G" || typed == "ORTHOGRAPHIC")
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "Top", "Bottom", "Front", "Back", "Left", "Right" },
                    "Top"
                );

                if (c.Input.IsNone || c.Input.Is("Top"))
                {
                    systems.SetCurrent(CadUcs.World);
                    applied = true;
                }
                else if (c.Input.Kind == CadInputKind.Keyword)
                {
                    c.Write(NotInPlan);
                }
            }
            else if (typed == "A" || typed == "APPLY")
            {
                c.Write(CadTexts.Get("cmd.ucs.each-space-has-one-view-here"));
            }
            else if (c.Input.Is("X") || c.Input.Is("Y") || c.Input.Is("Face"))
            {
                c.Write(CadTexts.Format("cmd.ucs.rotation-about-the-x-or-y", NotInPlan));
            }

            if (applied && systems.FollowToPlan)
            {
                PlanView(c, "UCS");
            }
        }

        /// <summary>UCS by an origin given, then a point on the positive X axis and one on the positive Y side, each Enter keeping the axes as they are.</summary>
        private static IEnumerable<CadPrompt> UcsByPoints(
            CadCommandContext c,
            GeoPoint3 origin,
            bool isThreePoint,
            Action onApplied
        )
        {
            CadUcs now = c.Session.Ucs;
            double tolerance = c.Session.Tolerance.EqualPoint;
            GeoPoint2 origin2 = Flat(origin);
            GeoPoint3 originInUcs = now.ToUcs(origin);
            string xDefault = isThreePoint
                ? PointDefault(c, originInUcs.X + 1.0, originInUcs.Y, originInUcs.Z)
                : "accept";
            string xMessage = isThreePoint
                ? CadTexts.Get("cmd.ucs.specify-point-on-positive-portion-of")
                : CadTexts.Get("cmd.ucs.specify-point-on-x-axis-or");
            GeoVector2 x;

            while (true)
            {
                yield return CadPrompt.ForPoint(xMessage, origin2, null, xDefault).FromZ(origin.Z);

                if (c.Input.IsNone)
                {
                    c.Document.Ucs.SetCurrent(Moved(now, origin));
                    onApplied();
                    yield break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                x = c.Input.Point - origin2;

                if (x.Length <= tolerance)
                {
                    c.Write(CadTexts.Get("cmd.ucs.coincident-with-first-point"));
                    continue;
                }

                break;
            }

            string yDefault = isThreePoint
                ? PointDefault(c, originInUcs.X, originInUcs.Y + 1.0, originInUcs.Z)
                : "accept";
            string yMessage = isThreePoint
                ? CadTexts.Get("cmd.ucs.specify-point-on-positive-y-portion")
                : CadTexts.Get("cmd.ucs.specify-point-on-the-xy-plane");

            while (true)
            {
                yield return CadPrompt.ForPoint(yMessage, origin2, null, yDefault).FromZ(origin.Z);

                if (c.Input.IsNone)
                {
                    break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoVector2 y = c.Input.Point - origin2;
                double side = (x.X * y.Y - x.Y * y.X) / x.Length;

                if (Math.Abs(side) <= tolerance)
                {
                    c.Write(CadTexts.Get("cmd.ucs.points-are-colinear"));
                    continue;
                }

                if (side < 0.0)
                {
                    c.Write(CadTexts.Format("cmd.ucs.the-point-lies-on-the-side", NotInPlan));
                    yield break;
                }

                break;
            }

            c.Document.Ucs.SetCurrent(Turned(now, origin, Math.Atan2(x.Y, x.X)));
            onApplied();
        }

        /// <summary>UCS ZAxis: a new origin, and a Z axis that stays upright, as the plan needs.</summary>
        private static IEnumerable<CadPrompt> UcsZAxis(CadCommandContext c, Action onApplied)
        {
            CadUcs now = c.Session.Ucs;
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.ucs.specify-new-origin-point"),
                null,
                new[] { "Object" },
                "0,0,0"
            );

            if (c.Input.Is("Object"))
            {
                c.Write(CadTexts.Format("cmd.ucs.a-z-axis-along-an-object", NotInPlan));
                yield break;
            }

            if (!c.Input.IsPoint && !c.Input.IsNone)
            {
                yield break;
            }

            GeoPoint3 origin = c.Input.IsPoint ? InputPoint3(c) : now.Origin;
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.ucs.specify-point-on-positive-portion-of-2"),
                Flat(origin),
                null,
                "Accept"
            );

            if (c.Input.IsPoint)
            {
                GeoPoint3 zPoint = InputPoint3(c);

                if (
                    (Flat(zPoint) - Flat(origin)).Length > c.Session.Tolerance.EqualPoint
                    || zPoint.Z < origin.Z - c.Session.Tolerance.EqualPoint
                )
                {
                    c.Write(CadTexts.Format("cmd.ucs.the-z-axis-has-to-stay", NotInPlan));
                    yield break;
                }
            }

            if (c.Input.IsPoint || c.Input.IsNone)
            {
                c.Document.Ucs.SetCurrent(Moved(now, origin));
                onApplied();
            }
        }

        /// <summary>UCS NAmed, Restore, Save, Delete and ?.</summary>
        private static IEnumerable<CadPrompt> UcsNamed(CadCommandContext c, string option, Action onApplied)
        {
            CadUcsManager systems = c.Document.Ucs;

            if (option == "?")
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.ucs.enter-ucs-name-s-to-list"), "*");
                ListUcs(c, c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text : "*");
                yield break;
            }

            if (option == "Restore")
            {
                while (true)
                {
                    yield return CadPrompt.ForString(
                        CadTexts.Prompt("cmd.ucs.enter-name-of-ucs-to-restore", "[?]", null)
                    );
                    string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                    if (name.Length == 0)
                    {
                        yield break;
                    }

                    if (name == "?")
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.ucs.enter-ucs-name-s-to-list"), "*");
                        ListUcs(
                            c,
                            c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text : "*"
                        );
                        continue;
                    }

                    CadUcs found = systems.Find(name);

                    if (found == null)
                    {
                        c.Write(CadTexts.Format("cmd.ucs.cannot-find-ucs", name));
                        continue;
                    }

                    if (!systems.Restore(name))
                    {
                        c.Write(CadTexts.Format("cmd.ucs.the-ucs-is-not-parallel-to", found.Name, NotInPlan));
                    }
                    else
                    {
                        onApplied();
                    }

                    yield break;
                }
            }

            if (option == "Save")
            {
                while (true)
                {
                    yield return CadPrompt.ForString(
                        CadTexts.Prompt("cmd.ucs.enter-name-to-save-current-ucs", "[?]", null)
                    );
                    string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                    if (name == "?")
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.ucs.enter-ucs-name-s-to-list"), "*");
                        ListUcs(
                            c,
                            c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text : "*"
                        );
                        continue;
                    }

                    if (name.Length == 0)
                    {
                        yield break;
                    }

                    if (systems.Find(name) != null && !ExpertAtLeast(c, 4))
                    {
                        yield return CadPrompt
                            .ForKeyword(
                                CadTexts.Format("cmd.ucs.ucs-already-exists-replace-it", systems.Find(name).Name),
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

                    try
                    {
                        systems.Save(name);
                        onApplied();
                    }
                    catch (ArgumentException exception)
                    {
                        c.Write(CadTexts.Format("cmd.ucs.invalid", exception.Message));
                    }

                    yield break;
                }
            }

            if (option == "Delete")
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.ucs.enter-ucs-name-s-to-delete"), "none");

                if (c.Input.Kind != CadInputKind.Text || string.IsNullOrWhiteSpace(c.Input.Text))
                {
                    yield break;
                }

                string names = c.Input.Text;
                int deleted = 0;

                foreach (CadUcs ucs in systems.Named)
                {
                    if (Matches(ucs.Name, names) && systems.Delete(ucs.Name))
                    {
                        deleted++;
                    }
                }

                c.Write(
                    deleted == 0
                        ? CadTexts.Get("cmd.ucs.no-matching-ucs-names-found")
                        : CadTexts.Plural(
                            "cmd.ucs.deleted-ucs-names",
                            deleted,
                            deleted.ToString(CultureInfo.InvariantCulture)
                        )
                );
            }
        }

        /// <summary>
        /// UCSICON: ON, OFF, Noorigin (the icon at the lower left corner) and ORigin (at the origin where it is in view). Each
        /// space and layout viewport keeps its own setting (<see cref="CadUcsManager.IconOn"/>): model space in the <c>*Active</c>
        /// VPORT (shared by tiled model viewports, where AutoCAD keeps one per viewport), each layout in its paper-space viewport
        /// (id 1), and each floating layout viewport in its own group 90 bits while active (MSPACE); All asks again and sets the
        /// current space's or viewport's icon. Selectable and Properties are not available. Each answer that changes the icon is
        /// one undo step, as AutoCAD 2021's: U gives the icon back as it was.
        /// </summary>
        private static IEnumerable<CadPrompt> UcsIcon(CadCommandContext c)
        {
            CadUcsManager systems = c.Document.Ucs;
            string[] options = { "ON", "OFF", "All", "Noorigin", "ORigin", "Selectable", "Properties" };
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                options,
                systems.IconOn ? "ON" : "OFF"
            );

            bool all = c.Input.Is("All");

            if (all)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "ON", "OFF", "Noorigin", "ORigin", "Selectable", "Properties" },
                    systems.IconOn ? "ON" : "OFF"
                );
            }

            if (c.Input.Is("ON") || c.Input.Is("OFF"))
            {
                if (all)
                {
                    systems.ChangeAllIconsOn(c.Input.Is("ON"));
                }
                else
                {
                    systems.ChangeIconOn(c.Input.Is("ON"));
                }
            }
            else if (c.Input.Is("Noorigin") || c.Input.Is("ORigin"))
            {
                if (all)
                {
                    systems.ChangeAllIconsAtOrigin(c.Input.Is("ORigin"));
                }
                else
                {
                    systems.ChangeIconAtOrigin(c.Input.Is("ORigin"));
                }
            }
            else if (c.Input.Is("Selectable") || c.Input.Is("Properties"))
            {
                c.Write(CadTexts.Get("cmd.ucs.the-ucs-icon-is-drawn-in"));
            }
        }

        /// <summary>
        /// PLAN: the view of the current UCS, a named one or the world, zoomed to the extents. The view of the presenter is not
        /// turned: where the system is turned, the grid and the crosshair follow it instead.
        /// </summary>
        private static IEnumerable<CadPrompt> Plan(CadCommandContext c)
        {
            CadUcsManager systems = c.Document.Ucs;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                new[] { "Current ucs", "Ucs", "World" },
                "Current"
            );
            CadUcs of = c.Session.Ucs;

            if (c.Input.Is("World"))
            {
                of = CadUcs.World;
            }
            else if (c.Input.Is("Ucs"))
            {
                while (true)
                {
                    yield return CadPrompt.ForString(CadTexts.Prompt("cmd.ucs.enter-name-of-ucs-or", "[?]", null));
                    string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                    if (name.Length == 0)
                    {
                        yield break;
                    }

                    if (name == "?")
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.ucs.enter-ucs-name-s-to-list"), "*");
                        ListUcs(
                            c,
                            c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text : "*"
                        );
                        continue;
                    }

                    of = systems.Find(name);

                    if (of == null)
                    {
                        c.Write(CadTexts.Format("cmd.ucs.cannot-find-ucs", name));
                        continue;
                    }

                    break;
                }
            }
            else if (!c.Input.IsNone && !c.Input.Is("Current ucs"))
            {
                yield break;
            }

            if (
                !of.IsPlanar
                || Math.Abs(Math.Sin(of.Angle)) > c.Session.Tolerance.EqualVector
                || Math.Cos(of.Angle) < 0.0
            )
            {
                c.Write(CadTexts.Get("cmd.ucs.plan-does-not-turn-this-view"));
            }

            PlanView(c, "PLAN");
        }

        /// <summary>Zooms the active space view (headless or windowed) to extents and writes the regeneration notice, shared by PLAN, UCSFOLLOW and -VIEW Orthographic Top.</summary>
        internal static void PlanView(CadCommandContext c, string commandName)
        {
            CadView view = c.Session.CommandView;
            DisplayBox was = view.VisibleBox;
            view.ZoomTo(c.Document.GetDisplay(c.Space).Bounds.Union(c.Space.PaperBounds));
            c.Document.RecordSpaceView(c.Document.CurrentSpace, view, was, commandName, false);
            c.Write(
                c.Space.IsModel ? CadTexts.Get("cmd.common.regenerating") : CadTexts.Get("cmd.ucs.regenerating-layout")
            );
        }

        /// <summary>
        /// UCSMAN (UC, DDUCS): the window's UCS dialog, shown again after each new origin picked for the depth of an
        /// orthographic system; OK gives the drawing everything the dialog changed as one undo step named UCSMAN, Cancel
        /// nothing. AutoCAD has no typed form of it, so with no window the command says so. Refused in the Block Editor.
        /// </summary>
        private static IEnumerable<CadPrompt> UcsManager(CadCommandContext c)
        {
            if (c.Document.BlockEditor != null)
            {
                c.Write(CadTexts.Get("cmd.ucs.ucsman-command-not-allowed-in-block"));
                yield break;
            }

            var request = new CadUcsDialogRequest(c.Document);
            request.Tab = c.Session.Remembered.TryGetValue("ucsman.tab", out double tab) ? (int)tab : 0;

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("UCSMAN", c.Document, request))
                {
                    c.Write(CadTexts.Get("cmd.ucs.ucsman-is-shown-by-the-window"));
                    yield break;
                }

                c.Session.Remembered["ucsman.tab"] = request.Tab;

                if (request.Action == CadDialogAction.PickPoint && request.PickRow != null)
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.ucs.specify-new-origin-point"));

                    if (c.Input.IsPoint)
                    {
                        request.TakeDepthPoint(P3(c.Input.Point));
                    }

                    request.PickRow = null;
                }
                else
                {
                    break;
                }
            }

            if (request.Action == CadDialogAction.Ok)
            {
                // Everything the dialog changed, the systems and the names, is one undo step.
                c.OpenUndoStep();
                request.Apply();
            }
        }

        /// <summary>The list of UCS ?, as AutoCAD writes it: each named system matching, its origin and axes in the coordinates of the current UCS.</summary>
        private static void ListUcs(CadCommandContext c, string pattern)
        {
            CadUcs current = c.Session.Ucs;
            CadUcs raw = c.Document.Ucs.Current;
            c.Write(
                CadTexts.Format(
                    "cmd.ucs.current-ucs-name-2",
                    (raw.Name != null ? "\"" + raw.Name + "\"" : UcsName(raw))
                )
            );
            c.Write(CadTexts.Get("cmd.ucs.saved-coordinate-systems"));
            int shown = 0;

            foreach (CadUcs ucs in c.Document.Ucs.Named)
            {
                if (!Matches(ucs.Name, pattern))
                {
                    continue;
                }

                shown++;
                GeoPoint3 origin = current.ToUcs(ucs.Origin);
                c.Write(string.Empty);
                c.Write(
                    ucs.IsPlanar
                        ? "\"" + ucs.Name + "\""
                        : CadTexts.Format("cmd.ucs.not-parallel-to-the-view", ucs.Name)
                );
                c.Write(
                    CadTexts.Line(
                        "cmd.ucs.origin-x-axis",
                        Triple(c, origin.X, origin.Y, origin.Z),
                        Axis(c, current, ucs.XAxis)
                    )
                );
                c.Write(
                    CadTexts.Line("cmd.ucs.y-axis-z-axis", Axis(c, current, ucs.YAxis), Axis(c, current, ucs.ZAxis))
                );
            }

            if (shown == 0)
            {
                c.Write(CadTexts.Get("cmd.ucs.no-matching-ucs-names-found"));
            }
        }

        private static readonly CadUcs NonPlanarSentinel = new CadUcs(
            GeoPoint3.Origin,
            GeoVector3.XAxis,
            -GeoVector3.YAxis
        );

        private static bool IsPlanarNormal(GeoVector3 normal, Tolerance tolerance)
        {
            double length = normal.Length;
            return length <= tolerance.EqualVector || (normal / length).IsEqualTo(GeoVector3.ZAxis, tolerance);
        }

        /// <summary>The system an object gives, as UCS OBject does; null for an object it takes none from, or a non-planar UCS when the object's plane is not parallel to the 2D view.</summary>
        private static CadUcs UcsOfObject(DxfEntity entity, GeoPoint2 picked, Tolerance tolerance)
        {
            switch (entity)
            {
                case DxfLine line:
                    if (!IsPlanarNormal(line.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    // The origin at the end nearer the pick (preserving its Z), the X axis along the line in its normal's plane.
                    GeoPoint2 start = Flat(line.StartPoint);
                    GeoPoint2 end = Flat(line.EndPoint);
                    bool fromEnd = (picked - end).Length < (picked - start).Length;
                    return Through(fromEnd ? line.EndPoint : line.StartPoint, fromEnd ? start : end, tolerance);
                case DxfCircle circle:
                    if (!IsPlanarNormal(circle.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    // The origin at the centre, the X axis through the pick.
                    return Through(circle.Center, picked, tolerance) ?? InPlaneAt(circle.Center, 0.0);
                case DxfArc arc:
                    if (!IsPlanarNormal(arc.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    // The origin at the centre, the X axis through the end nearer the pick.
                    GeoPoint2 centre = Flat(arc.Center);
                    GeoPoint2 first =
                        centre + new GeoVector2(Math.Cos(arc.StartAngle), Math.Sin(arc.StartAngle)) * arc.Radius;
                    GeoPoint2 last =
                        centre + new GeoVector2(Math.Cos(arc.EndAngle), Math.Sin(arc.EndAngle)) * arc.Radius;
                    return Through(
                        arc.Center,
                        (picked - last).Length < (picked - first).Length ? last : first,
                        tolerance
                    );
                case DxfPolyline polyline when polyline.NumberOfVertices >= 2:
                    if (!IsPlanarNormal(polyline.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    return UcsOfPolyline(polyline, picked, tolerance);
                case DxfDimension dimension:
                    if (!IsPlanarNormal(dimension.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    return InPlaneAt(dimension.TextPosition, -dimension.HorizontalRotation);
                case DxfDBText text:
                    if (!IsPlanarNormal(text.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    return InPlaneAt(text.Position, text.Rotation);
                case DxfMText mtext:
                    if (!IsPlanarNormal(mtext.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    return InPlaneAt(mtext.Location, mtext.Rotation);
                case DxfBlockReference insert:
                    if (!IsPlanarNormal(insert.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    return InPlaneAt(insert.Position, insert.Rotation);
                case DxfDBPoint point:
                    if (!IsPlanarNormal(point.Normal, tolerance))
                    {
                        return NonPlanarSentinel;
                    }

                    return InPlaneAt(point.Position, 0.0);
                default:
                    return null;
            }
        }

        /// <summary>A system in the plan at a 3D origin, its X axis at an angle from the world's.</summary>
        private static CadUcs InPlaneAt(GeoPoint3 origin, double angle)
        {
            CadUcs flat = CadUcs.InPlane(Flat(origin), angle);
            return new CadUcs(origin, flat.XAxis, flat.YAxis);
        }

        /// <summary>A system at a 3D point, its X axis towards another in the XY plane; null where the two coincide in XY.</summary>
        private static CadUcs Through(GeoPoint3 origin, GeoPoint2 toward, Tolerance tolerance)
        {
            GeoVector2 x = toward - Flat(origin);
            return x.Length <= tolerance.EqualPoint ? null : InPlaneAt(origin, Math.Atan2(x.Y, x.X));
        }

        /// <summary>UCS OBject on an LWPOLYLINE, matching AutoCAD 2021: arc center on an arc segment; else nearest vertex v_i with X toward v_1 (i=0) or v_{i-1} (i&gt;0).</summary>
        private static CadUcs UcsOfPolyline(DxfPolyline polyline, GeoPoint2 picked, Tolerance tolerance)
        {
            int count = polyline.NumberOfVertices;
            int segCount = polyline.Closed ? count : count - 1;

            if (segCount > 0)
            {
                try
                {
                    GeoPoint3 closest = polyline.GetClosestPointTo(P3(picked, polyline.Elevation), false);
                    double param = polyline.GetParameterAtPoint(closest);
                    int seg = Math.Max(0, Math.Min(segCount - 1, (int)Math.Floor(param)));

                    if (polyline.GetSegmentType(seg) == DxfSegmentType.Arc)
                    {
                        GeoArc3 arc = polyline.GetArcSegmentAt(seg);
                        GeoPoint2 start = Flat(arc.StartPoint);
                        GeoPoint2 end = Flat(arc.EndPoint);
                        GeoPoint2 toward = (picked - end).Length <= (picked - start).Length ? end : start;
                        return Through(
                            new GeoPoint3(arc.Center.X, arc.Center.Y, polyline.Elevation),
                            toward,
                            tolerance
                        );
                    }
                }
                catch (InvalidOperationException)
                {
                    // Fall through to vertex-based alignment for degenerate polylines.
                }
            }

            int nearest = 0;
            double bestDist = (picked - polyline.GetPoint2dAt(0)).Length;

            for (int i = 1; i < count; i++)
            {
                double dist = (picked - polyline.GetPoint2dAt(i)).Length;

                if (dist < bestDist - tolerance.EqualPoint)
                {
                    bestDist = dist;
                    nearest = i;
                }
            }

            GeoPoint3 origin = polyline.GetPoint3dAt(nearest);
            int neighbor = nearest == 0 ? 1 : nearest - 1;
            CadUcs aligned = Through(origin, polyline.GetPoint2dAt(neighbor), tolerance);

            if (aligned != null)
            {
                return aligned;
            }

            for (int i = 0; i < count; i++)
            {
                if (i != nearest)
                {
                    aligned = Through(origin, polyline.GetPoint2dAt(i), tolerance);

                    if (aligned != null)
                    {
                        return aligned;
                    }
                }
            }

            return null;
        }

        /// <summary>A system moved to a new 3D origin, its axes kept.</summary>
        private static CadUcs Moved(CadUcs ucs, GeoPoint3 origin) => new CadUcs(origin, ucs.XAxis, ucs.YAxis);

        /// <summary>A system in the plan at a 3D origin, its X axis at an angle from the world's.</summary>
        private static CadUcs Turned(CadUcs ucs, GeoPoint3 origin, double angle)
        {
            CadUcs turned = CadUcs.InPlane(Flat(origin), angle);
            return new CadUcs(origin, turned.XAxis, turned.YAxis);
        }

        private static string PointDefault(CadCommandContext c, double x, double y, double z) =>
            Length(c, x) + "," + Length(c, y) + "," + Length(c, z);

        private static GeoPoint2 Origin2(CadUcs ucs) => new GeoPoint2(ucs.Origin.X, ucs.Origin.Y);

        private static GeoPoint2 Flat(GeoPoint3 point) => new GeoPoint2(point.X, point.Y);

        /// <summary>The name AutoCAD writes for a system: its own, *WORLD* or *NO NAME*.</summary>
        private static string UcsName(CadUcs ucs) =>
            ucs.Name ?? (ucs.IsWorld ? "*WORLD*" : CadTexts.Get("cmd.ucs.no-name"));

        /// <summary>Whether a name matches one of the AutoCAD wildcard patterns typed, parted by commas, letters of either case the same.</summary>
        private static bool Matches(string name, string patterns)
        {
            foreach (string part in (patterns ?? string.Empty).Split(','))
            {
                string pattern = part.Trim();

                if (pattern.Length > 0 && CadWildcard.IsMatch(name, pattern, true))
                {
                    return true;
                }
            }

            return false;
        }

        private static string Axis(CadCommandContext c, CadUcs current, GeoVector3 axis) =>
            Triple(c, axis.DotProduct(current.XAxis), axis.DotProduct(current.YAxis), axis.DotProduct(current.ZAxis));

        private static string Triple(CadCommandContext c, double x, double y, double z) =>
            "<" + Length(c, x) + "," + Length(c, y) + "," + Length(c, z) + ">";
    }
}
