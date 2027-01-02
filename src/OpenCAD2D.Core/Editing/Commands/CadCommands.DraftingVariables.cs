using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // The snap and grid variables of a session with no window, over what the drawing keeps; a window registers its own over
    // these, which follow its status bar.
    internal static partial class CadCommands
    {
        private const string SnapModeValueKey = "snapmode.value:";

        private static void AddDraftingVariablesTo(CadCommandRegistry registry)
        {
            // AutoCAD 2021 keeps a SNAPMODE of 2 for the session and saves it as 1.
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "SNAPMODE",
                    true,
                    0,
                    2,
                    s =>
                        !ReadDrafting(s, v => v.SnapOn, r => r.SnapEnabled, false) ? 0
                        : s.Remembered.TryGetValue(SnapModeValueKey + s.Document.CurrentSpace.Name, out double given)
                        && given != 0.0
                            ? (int)given
                        : 1,
                    (c, value) =>
                    {
                        // Any whole number but 0 turns the snap on, as the drawing keeps it; setvar's 3 or -1 is read back so.
                        c.Remember(SnapModeValueKey + c.Space.Name, value == 1 ? 0.0 : value);
                        WriteDrafting(c, v => v.SnapOn = value != 0, r => r.SnapEnabled = value != 0);
                    },
                    "$SNAPMODE"
                )
            );
            registry.AddVariable(
                Flag(
                    "GRIDMODE",
                    s => ReadDrafting(s, v => v.GridOn, r => r.GridEnabled, false),
                    (c, on) => WriteDrafting(c, v => v.GridOn = on, r => r.GridEnabled = on),
                    "$GRIDMODE"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Point(
                    "SNAPUNIT",
                    false,
                    s =>
                    {
                        // An isometric snap reads twice its spacing up: 4,6 as 4,12.
                        GeoVector2 unit = ReadDrafting(
                            s,
                            v => v.SnapIncrement,
                            r => r.SnapIncrements,
                            new GeoVector2(10.0, 10.0)
                        );
                        bool isometric = ReadDrafting(s, v => v.SnapIsometric, r => r.IsometricSnapEnabled, false);
                        return new GeoPoint3(unit.X, isometric ? 2.0 * unit.Y : unit.Y, 0.0);
                    },
                    (c, p) =>
                    {
                        // Both above nought, kept as typed.
                        if (p.X > 0.0 && p.Y > 0.0)
                        {
                            var unit = new GeoVector2(p.X, p.Y);
                            WriteDrafting(c, v => v.SnapIncrement = unit, r => r.SnapIncrements = unit);
                        }
                        else
                        {
                            c.Write(CadTexts.Get("cmd.drafting-variables.cannot-set-snapunit-to-that-value"));
                        }
                    },
                    "$SNAPUNIT"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Point(
                    "GRIDUNIT",
                    false,
                    s =>
                    {
                        GeoVector2 unit = ReadDrafting(
                            s,
                            v => v.GridIncrement,
                            r => r.GridIncrements,
                            new GeoVector2(10.0, 10.0)
                        );
                        return new GeoPoint3(unit.X, unit.Y, 0.0);
                    },
                    (c, p) =>
                    {
                        // Kept without its sign, as AutoCAD keeps -2,3 as 2,3; nought for the snap's.
                        var unit = new GeoVector2(Math.Abs(p.X), Math.Abs(p.Y));
                        WriteDrafting(c, v => v.GridIncrement = unit, r => r.GridIncrements = unit);
                    },
                    "$GRIDUNIT"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Point(
                    "SNAPBASE",
                    false,
                    s =>
                    {
                        GeoPoint2 at = ReadDrafting(s, v => v.SnapBasePoint, r => r.SnapBase, GeoPoint2.Origin);
                        return new GeoPoint3(at.X, at.Y, 0.0);
                    },
                    (c, p) => WriteDrafting(c, v => v.SnapBasePoint = p, r => r.SnapBase = p),
                    "$SNAPBASE"
                )
            );
            registry.AddVariable(
                Flag(
                    "SNAPSTYL",
                    s => ReadDrafting(s, v => v.SnapIsometric, r => r.IsometricSnapEnabled, false),
                    (c, on) => WriteDrafting(c, v => v.SnapIsometric = on, r => r.IsometricSnapEnabled = on),
                    "$SNAPSTYL"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "SNAPISOPAIR",
                    true,
                    0,
                    2,
                    s => ReadDrafting(s, v => v.SnapIsoPair, r => r.SnapPair, 0),
                    (c, pair) => WriteDrafting(c, v => v.SnapIsoPair = pair, r => r.SnapPair = pair),
                    "$SNAPISOPAIR"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "GRIDMAJOR",
                    true,
                    1,
                    100,
                    s => ReadDrafting(s, v => (int)v.GridMajor, r => r.GridMajor, 5),
                    (c, every) => WriteDrafting(c, v => v.GridMajor = (short)every, r => r.GridMajor = every),
                    "$GRIDMAJOR"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "GRIDDISPLAY",
                    true,
                    0,
                    15,
                    s =>
                        ReadDrafting(
                            s,
                            v =>
                                (v.GridBoundToLimits ? 0 : 1)
                                | (v.GridAdaptive ? 2 : 0)
                                | (v.GridSubdivisionRestricted ? 0 : 4)
                                | (v.GridFollow ? 8 : 0),
                            r => r.GridDisplay,
                            3
                        ),
                    (c, bits) =>
                        WriteDrafting(
                            c,
                            v =>
                            {
                                v.GridBoundToLimits = (bits & 1) == 0;
                                v.GridAdaptive = (bits & 2) != 0;
                                v.GridSubdivisionRestricted = (bits & 4) == 0;
                                v.GridFollow = (bits & 8) != 0;
                            },
                            r => r.GridDisplay = bits
                        ),
                    "$GRIDDISPLAY"
                )
            );
        }

        // What the drawing keeps of the snap or the grid of the space worked in: that of the viewport worked through, else of a
        // layout's viewport 1, else in model space of the *Active viewport.
        private static T ReadDrafting<T>(
            CadCommandSession session,
            Func<DxfViewport, T> viewport,
            Func<DxfViewportTableRecord, T> tile,
            T otherwise
        )
        {
            CadDocument document = session.Document;

            if (
                (document.ActiveViewport ?? CadViewportLayerEditor.SheetViewport(document.CurrentSpace))
                is DxfViewport v
            )
            {
                return viewport(v);
            }

            if (
                document.CurrentSpace.IsModel
                && ActiveTiles(document.Database).FirstOrDefault() is DxfViewportTableRecord r
            )
            {
                return tile(r);
            }

            return otherwise;
        }

        private static void WriteDrafting(
            CadCommandContext c,
            Action<DxfViewport> viewport,
            Action<DxfViewportTableRecord> tile
        )
        {
            if ((c.Document.ActiveViewport ?? CadViewportLayerEditor.SheetViewport(c.Space)) is DxfViewport v)
            {
                viewport(v);
            }
            else if (c.Space.IsModel)
            {
                // The current tile's alone, the first record: each viewport keeps its own.
                if (ActiveTiles(c.Database).FirstOrDefault() is DxfViewportTableRecord record)
                {
                    tile(record);
                }
            }
        }
    }
}
