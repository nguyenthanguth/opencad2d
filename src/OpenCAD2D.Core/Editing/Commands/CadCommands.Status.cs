using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// STATUS: writes the report AutoCAD 2021's STATUS writes: how many objects the drawing holds and where it is; the limits of
    /// the space worked in, with "(Off)" where LIMCHECK is off; what the space uses, with "**Over" on the corner that is outside
    /// the limits; what the display shows; the insertion base, the snap resolution and the grid spacing; the current space,
    /// layout, layer, colour, linetype, material, lineweight, elevation and thickness; the switches Fill, Grid, Ortho, Qtext,
    /// Snap and Tablet; the object snap modes; and the free space of the disk of the drawing. The snap, grid and object snap
    /// settings are those of the window's variables where it has them (SNAPUNIT, GRIDUNIT, SNAPMODE, GRIDMODE, ORTHOMODE,
    /// OSMODE), and AutoCAD's defaults where it has none. The undo file size and the memory lines of AutoCAD's report are not
    /// written: the presenter keeps no undo file.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Status(CadCommandContext c)
        {
            foreach (string line in StatusLines(c))
            {
                c.Write(line);
            }

            yield break;
        }

        /// <summary>The lines of the report of STATUS.</summary>
        internal static List<string> StatusLines(CadCommandContext c)
        {
            DxfDatabase database = c.Database;
            // Through a viewport the space is model space, the layout still the one shown, as AutoCAD 2021 reports them.
            CadSpace space = c.Document.WorkingSpace;
            CadSpace shownSpace = c.Document.CurrentSpace;
            var lines = new List<string>();
            int objects = 0;

            foreach (CadSpace each in c.Document.Spaces)
            {
                foreach (DxfEntity entity in each.Block)
                {
                    objects++;
                }
            }

            lines.Add(
                CadTexts.Plural(
                    "cmd.status.objects-in",
                    objects,
                    string.IsNullOrEmpty(c.Document.FileName) ? c.Document.Title : c.Document.FileName
                )
            );
            CadLimits.Of(c.Document, out GeoPoint2 min, out GeoPoint2 max);
            string off = database.Limcheck ? string.Empty : CadTexts.Get("cmd.status.limits-off");
            lines.Add(
                space.IsModel
                    ? CadTexts.Format("cmd.status.model-space-limits-are", StatusCorner(c, min), off)
                    : CadTexts.Format("cmd.status.paper-space-limits-are", StatusCorner(c, min), off)
            );
            lines.Add(StatusRow(string.Empty, 23, StatusCorner(c, max)));

            DisplayBox used = c.Document.GetDisplay(space).ExtentsBounds;

            string uses = space.IsModel
                ? CadTexts.Get("cmd.status.model-space-uses")
                : CadTexts.Get("cmd.status.paper-space-uses");

            if (used.IsEmpty)
            {
                lines.Add(StatusRow(uses, 23, CadTexts.Get("cmd.status.nothing")));
            }
            else
            {
                double slack = c.Session.Tolerance.EqualPoint;
                bool below = used.MinX < min.X - slack || used.MinY < min.Y - slack;
                bool above = used.MaxX > max.X + slack || used.MaxY > max.Y + slack;
                string low = StatusRow(uses, 23, StatusCorner(c, new GeoPoint2(used.MinX, used.MinY)));
                lines.Add(below ? CadTexts.Join(low, " ", CadTexts.Get("cmd.status.over")) : low);
                string high = StatusRow(string.Empty, 23, StatusCorner(c, new GeoPoint2(used.MaxX, used.MaxY)));
                lines.Add(above ? CadTexts.Join(high, " ", CadTexts.Get("cmd.status.over")) : high);
            }

            DisplayBox shown = c.Session.View != null ? c.Session.WorkView.VisibleBox : DisplayBox.Empty;

            if (shown.IsEmpty)
            {
                shown = used.IsEmpty ? new DisplayBox(min.X, min.Y, max.X, max.Y) : used;
            }

            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.display-shows"),
                    23,
                    StatusCorner(c, new GeoPoint2(shown.MinX, shown.MinY))
                )
            );
            lines.Add(StatusRow(string.Empty, 23, StatusCorner(c, new GeoPoint2(shown.MaxX, shown.MaxY))));
            GeoPoint3 insertion = database.Insbase;
            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.insertion-base-is"),
                    23,
                    StatusCorner(c, new GeoPoint2(insertion.X, insertion.Y)) + "   Z:" + StatusLength(c, insertion.Z)
                )
            );
            double[] snap = StatusNumbers(c, "SNAPUNIT", 10.0, 10.0);
            double[] grid = StatusNumbers(c, "GRIDUNIT", 10.0, 10.0);
            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.snap-resolution-is"),
                    23,
                    StatusCorner(c, new GeoPoint2(snap[0], snap[1]))
                )
            );
            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.grid-spacing-is"),
                    23,
                    StatusCorner(c, new GeoPoint2(grid[0], grid[1]))
                )
            );
            lines.Add(string.Empty);
            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.current-space"),
                    22,
                    space.IsModel ? CadTexts.Get("cmd.status.model-space") : CadTexts.Get("cmd.status.paper-space")
                )
            );
            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.current-layout"),
                    22,
                    shownSpace.IsModel ? "Model" : shownSpace.Name // not translated: the name of the Model tab
                )
            );
            lines.Add(StatusRow(CadTexts.Get("cmd.status.current-layer"), 22, "\"" + database.Clayer + "\""));
            lines.Add(StatusRow(CadTexts.Get("cmd.status.current-color"), 22, ColorWords(database, database.Cecolor)));
            lines.Add(
                StatusRow(CadTexts.Get("cmd.status.current-linetype"), 22, LinetypeWords(database, database.Celtype))
            );
            lines.Add(
                StatusRow(
                    CadTexts.Get("cmd.status.current-material"),
                    22,
                    "BYLAYER -- \"Global\"" // not translated: names
                )
            );
            lines.Add(
                StatusRow(CadTexts.Get("cmd.status.current-lineweight"), 22, LineweightWords(database.Celweight))
            );
            lines.Add(
                CadTexts.Format(
                    "cmd.status.current-elevation-thickness",
                    StatusLength(c, space.IsModel ? database.Elevation : database.Pelevation),
                    StatusLength(c, database.Thickness)
                )
            );
            lines.Add(
                CadTexts.Format(
                    "cmd.status.fill-grid-ortho-qtext-snap-tablet",
                    OnOff(database.Fillmode),
                    OnOff(StatusNumbers(c, "GRIDMODE", 0.0)[0] != 0.0),
                    OnOff(StatusNumbers(c, "ORTHOMODE", 0.0)[0] != 0.0),
                    OnOff(database.Qtextmode),
                    OnOff(StatusNumbers(c, "SNAPMODE", 0.0)[0] != 0.0)
                )
            );
            lines.Add(SnapModesLine((int)StatusNumbers(c, "OSMODE", 0.0)[0]));
            string disk = DiskLine(c.Document.FileName);

            if (disk != null)
            {
                lines.Add(disk);
            }

            return lines;
        }

        // A label and its value, the value in the column the English label's width leaves it in.
        private static string StatusRow(string label, int width, string value) =>
            CadTexts.Join(CadTexts.Pad(label, width, CadTexts.StatusColumns), value);

        /// <summary>A corner as STATUS writes it: X: and Y: each in a field of ten, three spaces between.</summary>
        private static string StatusCorner(CadCommandContext c, GeoPoint2 point) =>
            "X:" + StatusLength(c, point.X) + "   Y:" + StatusLength(c, point.Y);

        /// <summary>A length formatted in the drawing's units in a field of ten, as STATUS writes coordinates.</summary>
        private static string StatusLength(CadCommandContext c, double value) => c.FormatLength(value).PadLeft(10);

        private static string OnOff(bool on) => on ? CadTexts.Get("cmd.status.on") : CadTexts.Get("cmd.status.off");

        /// <summary>The numbers of a variable the window defines, or those given where the registry has none.</summary>
        private static double[] StatusNumbers(CadCommandContext c, string name, params double[] none)
        {
            double[] numbers = c.Session.Registry.FindVariable(name)?.GetNumbers(c.Session);
            return numbers != null && numbers.Length >= none.Length ? numbers : none;
        }

        private static string ColorWords(DxfDatabase database, DxfColor color)
        {
            if (color.IsByBlock)
            {
                return "BYBLOCK";
            }

            if (!color.IsByLayer)
            {
                return IndexWords(color);
            }

            DxfColor layerColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 7);

            if (database.LayerTable.Has(database.Clayer))
            {
                layerColor = database.LayerTable[database.Clayer].Color;
            }

            return CadTexts.Join("BYLAYER -- ", IndexWords(layerColor));
        }

        /// <summary>A colour as STATUS and LIST name it: BYLAYER, BYBLOCK, 7 (white) for 1..7, 30 for another index, 12,34,56 for a true colour.</summary>
        private static string ListedColor(DxfColor color) =>
            color.IsByLayer ? "BYLAYER"
            : color.IsByBlock ? "BYBLOCK"
            : IndexWords(color);

        /// <summary>A colour as STATUS names it: 7 (white) for an index of the first seven, 30 for another, 12,34,56 for a true colour.</summary>
        private static string IndexWords(DxfColor color)
        {
            if (color.IsByColor)
            {
                return CadPropertyEditor.ColorName(color);
            }

            int index = color.ColorIndex;
            string number = index.ToString(CultureInfo.InvariantCulture);
            return index >= 1 && index <= 7 ? CadTexts.Join(number + " (", ColorWord(index), ")") : number;
        }

        // "white" of "7 (white)", by index.
        private static string ColorWord(int index)
        {
            switch (index)
            {
                case 1:
                    return CadTexts.Get("cmd.status.color-red");
                case 2:
                    return CadTexts.Get("cmd.status.color-yellow");
                case 3:
                    return CadTexts.Get("cmd.status.color-green");
                case 4:
                    return CadTexts.Get("cmd.status.color-cyan");
                case 5:
                    return CadTexts.Get("cmd.status.color-blue");
                case 6:
                    return CadTexts.Get("cmd.status.color-magenta");
                default:
                    return CadTexts.Get("cmd.status.color-white");
            }
        }

        private static string LinetypeWords(DxfDatabase database, string name) =>
            string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                ? "BYLAYER -- \"" + LayerLinetype(database) + "\""
            : string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase) ? "BYBLOCK"
            : "\"" + name + "\"";

        /// <summary>The linetype of the current layer, Continuous where the layer is not found.</summary>
        private static string LayerLinetype(DxfDatabase database) =>
            database.LayerTable.Has(database.Clayer) ? database.LayerTable[database.Clayer].LinetypeName : "Continuous";

        private static string LineweightWords(DxfLineWeight weight) =>
            weight == DxfLineWeight.ByLayer ? "BYLAYER"
            : weight == DxfLineWeight.ByBlock ? "BYBLOCK"
            : weight == DxfLineWeight.ByLineWeightDefault ? "DEFAULT"
            : (((int)weight) / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm";

        /// <summary>
        /// The "Object snap modes:" line of STATUS for an OSMODE: active snap names in alphabetical order (including
        /// Gcenter for bit 1024), "None" when zero; when bit 16384 (F3 running osnap off) is set, AutoCAD 2021 writes
        /// "Object snap modes:" alone with no active bits and appends a trailing comma after the listed bits otherwise.
        /// </summary>
        private static string SnapModesLine(int mode)
        {
            var modes = new List<string>();
            var names = new SortedDictionary<string, int>(StringComparer.Ordinal)
            {
                ["Apparent intersection"] = 2048, // not translated: the name of a snap
                ["Center"] = 4,
                ["Endpoint"] = 1,
                ["Extension"] = 4096,
                ["Gcenter"] = 1024,
                ["Insertion"] = 64,
                ["Intersection"] = 32,
                ["Midpoint"] = 2,
                ["Nearest"] = 512,
                ["Node"] = 8,
                ["Parallel"] = 8192,
                ["Perpendicular"] = 128,
                ["Quadrant"] = 16,
                ["Tangent"] = 256,
            };

            foreach (KeyValuePair<string, int> name in names)
            {
                if ((mode & name.Value) != 0)
                {
                    modes.Add(name.Key);
                }
            }

            string label = CadTexts.Get("cmd.status.object-snap-modes");

            if ((mode & 16384) != 0)
            {
                return modes.Count == 0 ? label : StatusRow(label, 22, string.Join(", ", modes) + ",");
            }

            return StatusRow(label, 22, modes.Count == 0 ? CadTexts.Get("cmd.status.none") : string.Join(", ", modes));
        }

        /// <summary>"Free dwg disk (D:) space: 1263438.1 MBytes" for the disk of the drawing's file; null where it is not known.</summary>
        private static string DiskLine(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
                {
                    return null;
                }

                string root = Path.GetPathRoot(path);
                var drive = new DriveInfo(root);
                return CadTexts.Format(
                    "cmd.status.free-dwg-disk-space",
                    root.TrimEnd('\\', '/'),
                    (drive.AvailableFreeSpace / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
                );
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
