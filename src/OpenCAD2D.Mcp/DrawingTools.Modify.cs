using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The tools that change what is drawn the way the modify commands do: copy, mirror, offset, arrays, explode, join, break, trim,
    /// extend, fillet, chamfer, stretch, lengthen, draw order, and the edits of a text, a dimension and the look of objects. Each
    /// but copy types the command on the drawing's own command line with the inputs the tool builds from numbers, handles and names
    /// it has checked (never free text), so what comes of it is what the command makes; copy asks the drawing for its copies, as move
    /// does for its moves, and types nothing. Each call is one undo step.
    /// </summary>
    internal sealed partial class DrawingTools
    {
        private const string TargetsText =
            "Handles of the objects, as [\"2F\", \"30\"] (query_entities gives them), in the current layout.";

        private static IDrawingEditing Editing(IDrawingBackend drawing) =>
            drawing as IDrawingEditing ?? throw new InvalidOperationException("This drawing does not take this tool.");

        /// <summary>
        /// Runs the script a tool builds on the drawing and says what it did: the handles it made and took away, found by looking at
        /// the current layout before and after, and the given objects whose box moved. A command that did nothing is refused with
        /// what the command line said, unless the tool says it may change no box (draw order).
        /// </summary>
        private ModifiedResult Script(
            IDrawingBackend drawing,
            IReadOnlyList<string> given,
            bool mustChange,
            Func<CommandScript> build,
            Func<string, CommandScript> afterwards = null
        )
        {
            IDrawingEditing editing = Editing(drawing);

            // The tool types a command: it waits for the user's command to end, in the words every typing tool is refused with.
            (drawing as RemoteBackend)?.RefuseWhileRunning();
            string space = drawing.CurrentLayout;
            List<string> before = HandlesOf(editing, space);

            foreach (string handle in given)
            {
                if (!before.Contains(handle, StringComparer.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        "The layout "
                            + space
                            + " has no object "
                            + handle
                            + ": a command works in the current layout (set_current_layout changes it)."
                    );
                }
            }

            Dictionary<string, string> shapesBefore = Shapes(drawing, given);
            string output = editing.Run(build());

            // A second script, where the tool has one for what the command line said: it puts back what the first changed.
            CommandScript back = afterwards?.Invoke(output);

            if (back != null)
            {
                editing.Run(back);
            }

            List<string> after = HandlesOf(editing, space);
            var was = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);
            var is_ = new HashSet<string>(after, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> shapesAfter = Shapes(drawing, given.Where(h => is_.Contains(h)).ToList());
            var changed = new List<string>();

            foreach (string handle in given)
            {
                if (
                    shapesBefore.TryGetValue(handle, out string a)
                    && shapesAfter.TryGetValue(handle, out string b)
                    && a != b
                )
                {
                    changed.Add(handle);
                }
            }

            var result = new ModifiedResult
            {
                Created = after.Where(h => !was.Contains(h)).ToList(),
                Erased = before.Where(h => !is_.Contains(h)).ToList(),
                Changed = changed,
                Output = Tail(output),
            };

            if (mustChange && result.Created.Count == 0 && result.Erased.Count == 0 && result.Changed.Count == 0)
            {
                throw new InvalidOperationException(
                    "The command changed nothing. The command line said: " + Tail(output)
                );
            }

            return result;
        }

        /// <summary>The handles of every object of a layout, in drawing order, of every kind (a viewport too).</summary>
        private static List<string> HandlesOf(IDrawingEditing editing, string layout) =>
            editing.Make("handles", new CadMakeArgs().Set("layout", layout)).ToList();

        /// <summary>
        /// What each given object is now, as one text of its key geometry and its drawn box, each number to 0.0001 of a millimetre: two
        /// texts differ where the object was changed in place (a polyline given its rounded corners keeps its box, not its vertices).
        /// </summary>
        private static Dictionary<string, string> Shapes(IDrawingBackend drawing, IReadOnlyList<string> handles)
        {
            var shapes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (handles.Count == 0)
            {
                return shapes;
            }

            var wanted = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            BoxRows rows = drawing.BoundsOf(handles);
            var boxes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rows.Handles.Length; i++)
            {
                boxes[rows.Handles[i]] = string.Join(
                    ",",
                    Corners(rows.Boxes, i).Select(v => v.ToString("R", CultureInfo.InvariantCulture))
                );
            }

            IEnumerable<EntityRef> items = Editing(drawing).Objects(handles);
            foreach (EntityRef item in items)
            {
                if (wanted.Contains(item.Handle))
                {
                    EntityInfo info = EntityDescriber.Describe(item);
                    string geometry = string.Join(
                        ";",
                        info.Geometry.OrderBy(g => g.Key, StringComparer.Ordinal)
                            .Select(g => g.Key + "=" + Flat(g.Value))
                    );
                    shapes[item.Handle] =
                        info.Layer
                        + "|"
                        + geometry
                        + "|"
                        + (boxes.TryGetValue(item.Handle, out string box) ? box : string.Empty);
                }
            }

            return shapes;
        }

        private static string Flat(object value)
        {
            switch (value)
            {
                case double[] numbers:
                    return "["
                        + string.Join(",", numbers.Select(n => n.ToString("R", CultureInfo.InvariantCulture)))
                        + "]";
                case IEnumerable<double[]> lists:
                    return "[" + string.Join(";", lists.Select(Flat)) + "]";
                case double number:
                    return number.ToString("R", CultureInfo.InvariantCulture);
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>The last lines of what the command line wrote, as one line.</summary>
        private static string Tail(string output)
        {
            string[] lines = (output ?? string.Empty)
                .Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToArray();
            return string.Join(" | ", lines.Skip(Math.Max(0, lines.Length - 6)));
        }

        private ModifiedResult Modify(
            string tool,
            string[] handles,
            bool mustChange,
            Func<IDrawingBackend, List<string>, CommandScript> build,
            params string[] keep
        ) => Modify(tool, handles, mustChange, build, null, keep);

        /// <summary>As above, with a script made from what the command line said, which runs after the first and puts back what it changed.</summary>
        private ModifiedResult Modify(
            string tool,
            string[] handles,
            bool mustChange,
            Func<IDrawingBackend, List<string>, CommandScript> build,
            Func<string, CommandScript> afterwards,
            params string[] keep
        ) => _session.Run(tool, true, drawing => ModifyIn(drawing, handles, mustChange, build, afterwards, keep));

        /// <summary>The work of <see cref="Modify(string, string[], bool, Func{IDrawingBackend, List{string}, CommandScript}, Func{string, CommandScript}, string[])"/> on a drawing the session has already given.</summary>
        private ModifiedResult ModifyIn(
            IDrawingBackend drawing,
            string[] handles,
            bool mustChange,
            Func<IDrawingBackend, List<string>, CommandScript> build,
            Func<string, CommandScript> afterwards,
            string[] keep
        )
        {
            List<string> list = Handles(handles);

            if (keep.Length == 0)
            {
                return Script(drawing, list, mustChange, () => build(drawing, list), afterwards);
            }

            // The command leaves the radius or the distances it was given as the ones the next command offers (the user's, in the
            // app): they are put back, in the undo step of the command.
            IDrawingEditing editing = Editing(drawing);
            object[] was = keep.Select(drawing.Variable).ToArray();
            ModifiedResult made = null;
            editing.Group(() =>
            {
                try
                {
                    made = Script(drawing, list, mustChange, () => build(drawing, list), afterwards);
                }
                finally
                {
                    for (int i = 0; i < keep.Length; i++)
                    {
                        editing.SetVariable(keep[i], was[i]);
                    }
                }
            });
            return made;
        }

        [McpServerTool(Name = "copy", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Copies objects, as COPY with displacements typed: one copy for each displacement [dx, dy] given, in millimetres from the objects. Gives the handles of the copies, those of the first displacement first. One undo step. Made by the drawing itself, not by the COPY command: COPYMODE does not apply, nothing is written on the command line, and the objects the user has selected stay selected."
        )]
        public ModifiedResult Copy(
            [Description(HandlesText)] string[] handles,
            [Description("The displacements as [[dx, dy], ...], at least one; each makes a copy.")]
                double[][] displacements
        ) => _session.Run("copy", true, drawing =>
            {
                List<string> list = Handles(handles);

                if (displacements == null || displacements.Length == 0)
                {
                    throw new ArgumentException("Give at least one displacement [dx, dy].");
                }

                var moves = new List<GeoVector2>();

                foreach (double[] d in displacements)
                {
                    GeoPoint3 p = Point("a displacement", d);
                    moves.Add(new GeoVector2(p.X, p.Y));
                }

                return new ModifiedResult
                {
                    Created = drawing.Copy(list, moves),
                    Erased = new List<string>(),
                    Changed = new List<string>(),
                    Output = string.Empty,
                };
            });

        [McpServerTool(Name = "mirror", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Mirrors objects across the line through two points, as MIRROR: the mirrored copies are added and the objects kept, or erased where keep_source is false. A text keeps reading the right way (MIRRTEXT 0). Gives the handles of the new objects. One undo step."
        )]
        public ModifiedResult Mirror(
            [Description(TargetsText)] string[] handles,
            [Description("First point of the mirror line [x, y].")] double[] line_start,
            [Description("Second point of the mirror line [x, y].")] double[] line_end,
            [Description("False to erase the objects after mirroring them.")] bool keep_source = true
        ) => Modify("mirror", handles, true, (drawing, list) =>
            {
                GeoPoint3 a = Point("line_start", line_start);
                GeoPoint3 b = Point("line_end", line_end);

                if ((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) <= Tol.EqualPoint * Tol.EqualPoint)
                {
                    throw new ArgumentException("The two points of the mirror line are the same point.");
                }

                return new CommandScript()
                    .Word("MIRROR")
                    .Pick(list)
                    .Enter()
                    .Point(a.X, a.Y)
                    .Point(b.X, b.Y)
                    .Word(keep_source ? "N" : "Y");
            });

        [McpServerTool(Name = "offset", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Offsets a line, arc, circle, ellipse, polyline or spline to one side, as OFFSET: by a distance, or through a point. The side is the point given. Gives the handles of the offset curves. One undo step. In a server attached to an app (of this version) the drawing makes the offset itself, as move does: nothing is typed on the command line, and the user's OFFSET settings and selection are left as they are."
        )]
        public ModifiedResult Offset(
            [Description("The handle of the curve.")] string handle,
            [Description(
                "A point on the side to offset to [x, y]; with no distance, the point the offset curve passes through."
            )]
                double[] side,
            [Description("The distance in millimetres, above 0; leave out to offset through the point given as side.")]
                double? distance = null,
            [Description("True to erase the curve after offsetting it.")] bool erase_source = false
        ) => _session.Run("offset", true, drawing =>
            {
                string[] given = Handles(new[] { handle }).ToArray();
                GeoPoint3 p = Point("side", side);

                if (distance.HasValue && (!(distance.Value > 0.0) || double.IsInfinity(distance.Value)))
                {
                    throw new ArgumentException("The distance is a length above nought.");
                }

                // An app that offsets by its own edit is asked to: nothing is typed, so no setting of the user's OFFSET is touched.
                if (
                    Editing(drawing)
                        .TryOffset(
                            given[0],
                            new GeoPoint2(p.X, p.Y),
                            distance,
                            erase_source,
                            out IReadOnlyList<string> made
                        )
                )
                {
                    return new ModifiedResult
                    {
                        Created = made.ToList(),
                        Erased = erase_source ? new List<string> { given[0] } : new List<string>(),
                        Changed = new List<string>(),
                        Output = string.Empty,
                    };
                }

                return ModifyIn(
                    drawing,
                    given,
                    true,
                    (_, list) =>
                    {
                        CommandScript script = new CommandScript().Word("OFFSET");

                        // OFFSET remembers its Erase option from one run to the next: the option is always typed, so that an earlier
                        // offset that erased its source does not erase this one's.
                        script.Word("E").Word(erase_source ? "Y" : "N");

                        if (distance.HasValue)
                        {
                            script.Number(distance.Value);
                        }
                        else
                        {
                            script.Word("T");
                        }

                        return script.Pick(list).Point(p.X, p.Y).Enter();
                    },
                    output => PutBackErase(output, erase_source),
                    new[] { "OFFSETDIST" }
                );
            });

        /// <summary>
        /// The script that puts back the Erase option the user had before an offset typed its own: OFFSET writes the setting it found
        /// (<c>Erase source=Yes</c>) before the first answer; null where it said none or it was the one typed.
        /// </summary>
        private static CommandScript PutBackErase(string output, bool typed)
        {
            Match found = Regex.Match(output ?? string.Empty, "Erase source=(Yes|No)");

            if (!found.Success || (found.Groups[1].Value == "Yes") == typed)
            {
                return null;
            }

            // The two Enters end the command: the first leaves the distance prompt as it was, the second the object prompt.
            return new CommandScript().Word("OFFSET").Word("E").Word(typed ? "N" : "Y").Enter().Enter();
        }

        [McpServerTool(
            Name = "array_rectangular",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Copies objects into rows and columns, as -ARRAY Rectangular: rows counted up the y direction at the row distance, columns along x at the column distance (a negative distance goes the other way). The objects themselves are the first of the array. Gives the handles of the copies. One undo step."
        )]
        public ModifiedResult ArrayRectangular(
            [Description(TargetsText)] string[] handles,
            [Description("The number of rows, 1 or more.")] int rows,
            [Description("The number of columns, 1 or more.")] int columns,
            [Description("The distance between rows in millimetres.")] double row_distance,
            [Description("The distance between columns in millimetres.")] double column_distance
        ) => Modify("array_rectangular", handles, true, (drawing, list) =>
            {
                if (rows < 1 || columns < 1 || (long)rows * columns > 10000L)
                {
                    throw new ArgumentException("Rows and columns are 1 or more, and no more than 10 000 copies.");
                }

                if (rows * columns < 2)
                {
                    throw new ArgumentException("An array of one row and one column makes no copy.");
                }

                Finite("The distances", row_distance, column_distance);

                // -ARRAY asks a distance only along a direction that has more than one item.
                CommandScript script = new CommandScript()
                    .Word("-ARRAY")
                    .Pick(list)
                    .Enter()
                    .Word("R")
                    .Word(rows.ToString(CultureInfo.InvariantCulture))
                    .Word(columns.ToString(CultureInfo.InvariantCulture));

                if (rows > 1)
                {
                    script.Number(row_distance);
                }

                if (columns > 1)
                {
                    script.Number(column_distance);
                }

                return script;
            });

        [McpServerTool(
            Name = "array_polar",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Copies objects round a centre, as -ARRAY Polar: count items in all (the objects are the first) spread over the angle, counter-clockwise for a positive angle, each turned with the circle unless rotate_items is false. Gives the handles of the copies. One undo step."
        )]
        public ModifiedResult ArrayPolar(
            [Description(TargetsText)] string[] handles,
            [Description("The centre of the array [x, y].")] double[] center,
            [Description("The number of items, 2 or more, the objects included.")] int count,
            [Description("The angle to fill in degrees, 360 for a full circle; negative goes clockwise.")]
                double angle = 360.0,
            [Description("False to keep each copy turned as the objects are.")] bool rotate_items = true
        ) => Modify("array_polar", handles, true, (drawing, list) =>
            {
                GeoPoint3 c = Point("center", center);

                if (count < 2 || count > 10000)
                {
                    throw new ArgumentException("The number of items is 2 to 10 000.");
                }

                Finite("The angle", angle);

                if (angle == 0.0)
                {
                    throw new ArgumentException("The angle to fill is not 0.");
                }

                return new CommandScript()
                    .Word("-ARRAY")
                    .Pick(list)
                    .Enter()
                    .Word("P")
                    .Point(c.X, c.Y)
                    .Word(count.ToString(CultureInfo.InvariantCulture))
                    .Number(angle)
                    .Word(rotate_items ? "Y" : "N");
            });

        [McpServerTool(Name = "explode", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
        [Description(
            "Breaks objects into the parts they are made of, as EXPLODE: a polyline into lines and arcs, a block reference into its objects, a dimension into lines and text. The objects are replaced; undo brings them back. Gives the handles of the parts. One undo step."
        )]
        public ModifiedResult Explode([Description(TargetsText)] string[] handles) =>
            Modify("explode", handles, true, (drawing, list) => new CommandScript().Word("EXPLODE").Pick(list).Enter());

        [McpServerTool(Name = "join", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
        [Description(
            "Joins lines, arcs, polylines and splines that meet end to end into one object, as JOIN. The objects are replaced by the joined one. Gives the handles. One undo step."
        )]
        public ModifiedResult Join([Description(TargetsText)] string[] handles) =>
            Modify("join", handles, true, (drawing, list) =>
            {
                if (list.Count < 2)
                {
                    throw new ArgumentException("Join needs at least two objects.");
                }

                return new CommandScript().Word("JOIN").Pick(list).Enter();
            });

        [McpServerTool(Name = "break_at", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
        [Description(
            "Breaks an object at a point into two (as BREAK at one point), or with a second point cuts out the part between the two points, as BREAK. The points are on the object. Gives the handle of the part made. One undo step."
        )]
        public ModifiedResult BreakAt(
            [Description("The handle of the line, arc, circle or polyline.")] string handle,
            [Description("The first break point [x, y], on the object.")] double[] point,
            [Description("The second break point [x, y], on the object; leave out to break at the first point only.")]
                double[] second_point = null
        ) => Modify("break_at", new[] { handle }, true, (drawing, list) =>
            {
                GeoPoint3 a = Point("point", point);
                CommandScript script = new CommandScript().Word("BREAK").Pick(list).Word("F").Point(a.X, a.Y);

                if (second_point == null)
                {
                    return script.Word("@");
                }

                GeoPoint3 b = Point("second_point", second_point);
                return script.Point(b.X, b.Y);
            });

        [McpServerTool(Name = "trim", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
        [Description(
            "Trims objects at the cutting edges, as TRIM: each pick point is on the object, on the part to cut away. With no edges every object of the layout is an edge. Gives what changed. One undo step."
        )]
        public ModifiedResult Trim(
            [Description("The pick points as [[x, y], ...], each on the part of an object to trim away.")]
                double[][] pick_points,
            [Description("Handles of the cutting edges; every object where left out.")] string[] edges = null
        ) => _session.Run("trim", true, drawing =>
            {
                List<GeoPoint3> picks = Picks(pick_points);
                List<string> given = edges == null || edges.Length == 0 ? new List<string>() : Handles(edges);
                return Script(drawing, Everything(drawing), true, () =>
                {
                    CommandScript script = new CommandScript().Word("TRIM");
                    EdgesFirst(script, drawing, "T", given);

                    foreach (GeoPoint3 p in picks)
                    {
                        script.Point(p.X, p.Y);
                    }

                    return script.Enter();
                });
            });

        [McpServerTool(Name = "extend", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Extends objects to the boundary edges, as EXTEND: each pick point is on the object, near the end to extend. With no boundaries every object of the layout is a boundary. Gives what changed. One undo step."
        )]
        public ModifiedResult Extend(
            [Description("The pick points as [[x, y], ...], each on an object near the end to extend.")]
                double[][] pick_points,
            [Description("Handles of the boundary edges; every object where left out.")] string[] boundaries = null
        ) => _session.Run("extend", true, drawing =>
            {
                List<GeoPoint3> picks = Picks(pick_points);
                List<string> given =
                    boundaries == null || boundaries.Length == 0 ? new List<string>() : Handles(boundaries);
                return Script(drawing, Everything(drawing), true, () =>
                {
                    CommandScript script = new CommandScript().Word("EXTEND");
                    EdgesFirst(script, drawing, "B", given);

                    foreach (GeoPoint3 p in picks)
                    {
                        script.Point(p.X, p.Y);
                    }

                    return script.Enter();
                });
            });

        /// <summary>
        /// Gives TRIM or EXTEND its edges, in the mode the drawing is in (TRIMEXTENDMODE). In Quick mode (1) every object is an edge
        /// and the command asks the object to cut first, so edges given are chosen with the option (T, or B) and none given is
        /// typed at all. In Standard mode (0) the command asks the edges first, at "Select objects or &lt;select all&gt;": the
        /// edges given are the answer, and Enter alone takes every object.
        /// </summary>
        private static void EdgesFirst(
            CommandScript script,
            IDrawingBackend drawing,
            string option,
            IReadOnlyList<string> edges
        )
        {
            bool standard = Convert.ToInt32(drawing.Variable("TRIMEXTENDMODE"), CultureInfo.InvariantCulture) == 0;

            if (standard)
            {
                if (edges.Count > 0)
                {
                    script.Pick(edges);
                }

                script.Enter();
            }
            else if (edges.Count > 0)
            {
                script.Word(option).Pick(edges).Enter();
            }
        }

        /// <summary>The handles of every object of the current layout: the objects whose box a command may change that the tool cannot name.</summary>
        private static List<string> Everything(IDrawingBackend drawing)
        {
            // Asked for before the script is built: an app with a command of the user running is refused here, in the one sentence.
            (drawing as RemoteBackend)?.RefuseWhileRunning();
            return HandlesOf(Editing(drawing), drawing.CurrentLayout);
        }

        private static List<GeoPoint3> Picks(double[][] points)
        {
            if (points == null || points.Length == 0)
            {
                throw new ArgumentException("Give at least one pick point [x, y].");
            }

            return points.Select(p => Point("a pick point", p)).ToList();
        }

        [McpServerTool(Name = "fillet", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Rounds the corner of two objects with an arc of the radius, as FILLET (trimming both), or every corner of one polyline when only first is given. A radius of 0 makes a sharp corner. Gives the handle of the arc made. One undo step."
        )]
        public ModifiedResult Fillet(
            [Description("The first line, arc, circle or polyline.")] string first,
            [Description("The radius in millimetres, 0 or more.")] double radius,
            [Description("The second object; leave out to round every corner of the polyline first.")]
                string second = null,
            [Description("A point [x, y] on the first object, to choose the side where two objects cross.")]
                double[] first_point = null,
            [Description("A point [x, y] on the second object.")] double[] second_point = null
        ) =>
            Modify(
                "fillet",
                second == null ? new[] { first } : new[] { first, second },
                true,
                (drawing, list) =>
                {
                    if (!(radius >= 0.0) || double.IsInfinity(radius))
                    {
                        throw new ArgumentException("The radius is 0 or more.");
                    }

                    CommandScript script = new CommandScript().Word("FILLET").Word("R").Number(radius);

                    if (second == null)
                    {
                        return script.Word("P").Pick(new[] { list[0] });
                    }

                    Corner(drawing, script, list[0], first_point);
                    Corner(drawing, script, list.Count > 1 ? list[1] : list[0], second_point);
                    return script;
                },
                "FILLETRAD"
            );

        /// <summary>
        /// Answers the prompt for a corner's object with a point on it: the one given, else the middle of the object, so that the
        /// side of a corner the command keeps does not depend on where the object happens to start.
        /// </summary>
        private static CommandScript Corner(
            IDrawingBackend drawing,
            CommandScript script,
            string handle,
            double[] point
        )
        {
            if (point != null)
            {
                GeoPoint3 p = Point("a point of an object", point);
                return script.Point(p.X, p.Y);
            }

            DxfEntity entity = Editing(drawing).Objects(new[] { handle }).First().Entity;

            if (entity is DxfCurve curve && !(curve is DxfXline) && !(curve is DxfRay))
            {
                GeoPoint3 middle = curve.GetPointAtParameter((curve.StartParam + curve.EndParam) / 2.0);
                return script.Point(middle.X, middle.Y);
            }

            return script.Pick(new[] { handle });
        }

        [McpServerTool(Name = "chamfer", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Cuts the corner of two lines with a straight edge, as CHAMFER with two distances (trimming both): distance1 along the first line, distance2 along the second. Gives the handle of the chamfer made. One undo step."
        )]
        public ModifiedResult Chamfer(
            [Description("The first line.")] string first,
            [Description("The second line.")] string second,
            [Description("The distance cut from the first line, in millimetres, 0 or more.")] double distance1,
            [Description("The distance cut from the second line; the same as distance1 where left out.")]
                double? distance2 = null,
            [Description("A point [x, y] on the first line, to choose the side where the lines cross.")]
                double[] first_point = null,
            [Description("A point [x, y] on the second line.")] double[] second_point = null
        ) =>
            Modify(
                "chamfer",
                new[] { first, second },
                true,
                (drawing, list) =>
                {
                    double d2 = distance2 ?? distance1;

                    if (!(distance1 >= 0.0) || !(d2 >= 0.0) || double.IsInfinity(distance1) || double.IsInfinity(d2))
                    {
                        throw new ArgumentException("The distances are 0 or more.");
                    }

                    CommandScript script = new CommandScript().Word("CHAMFER").Word("D").Number(distance1).Number(d2);
                    Corner(drawing, script, list[0], first_point);
                    Corner(drawing, script, list.Count > 1 ? list[1] : list[0], second_point);
                    return script;
                },
                "CHAMFERA",
                "CHAMFERB"
            );

        [McpServerTool(Name = "stretch", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Stretches what a crossing window takes, as STRETCH: objects wholly inside the window move, those the window crosses have their ends inside it moved, by the displacement. Gives what changed. One undo step."
        )]
        public ModifiedResult Stretch(
            [Description("The crossing window [x1, y1, x2, y2] in millimetres.")] double[] window,
            [Description("The displacement [dx, dy] in millimetres.")] double[] displacement
        ) => _session.Run("stretch", true, drawing =>
            {
                DisplayBox box = Box("window", window)
                    ?? throw new ArgumentException("window is [x1, y1, x2, y2], four numbers.");
                GeoPoint3 d = Point("displacement", displacement);

                // The objects the window takes are the ones to watch for a change of their box.
                BoxRows near = drawing.Bounds(drawing.CurrentLayout);
                var watch = new List<string>();

                for (int i = 0; i < near.Handles.Length; i++)
                {
                    if (box.Inflate(Tol.EqualPoint).Intersects(Row(near.Boxes, i)))
                    {
                        watch.Add(near.Handles[i]);
                    }
                }

                return Script(drawing, watch, true, () =>
                    new CommandScript()
                        .Word("STRETCH")
                        .Word("C")
                        .Point(box.MinX, box.MinY)
                        .Point(box.MaxX, box.MaxY)
                        .Enter()
                        .Point(0.0, 0.0)
                        .Point(d.X, d.Y)
                );
            });

        [McpServerTool(Name = "lengthen", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Lengthens or shortens a line, arc or open polyline, as LENGTHEN: by a delta (positive grows, negative shrinks), to a total length, or to a percentage of its length. The end changed is the one nearest the end_point given. One undo step."
        )]
        public ModifiedResult Lengthen(
            [Description("The handle of the line, arc or open polyline.")] string handle,
            [Description("How: delta, total or percent.")] string mode,
            [Description("The delta or total length in millimetres, or the percentage (100 leaves the length).")]
                double value,
            [Description("A point [x, y] on the object near the end to change.")] double[] end_point
        ) => _session.Run("lengthen", true, drawing =>
            {
                List<string> list = Handles(new[] { handle });
                string word;

                switch ((mode ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "delta":
                        word = "DE";
                        break;
                    case "total":
                        word = "T";
                        break;
                    case "percent":
                        word = "P";
                        break;
                    default:
                        throw new ArgumentException("The mode is delta, total or percent.");
                }

                Finite("The value", value);
                GeoPoint3 p = Point("end_point", end_point);
                IDrawingEditing editing = Editing(drawing);
                DxfEntity entity = editing.Objects(list).FirstOrDefault()?.Entity;
                GeoPoint3 pick = LengthenPick(drawing, list[0], entity, p);

                ModifiedResult made = null;
                editing.Group(() =>
                {
                    try
                    {
                        made = Script(drawing, list, true, () =>
                            new CommandScript().Word("LENGTHEN").Word(word).Number(value).Point(pick.X, pick.Y).Enter()
                        );
                    }
                    catch (InvalidOperationException ex)
                        when (drawing is RemoteBackend && ex.Message.Contains("[Undo]", StringComparison.Ordinal))
                    {
                        // In attach mode Group does not auto-rollback: undo the stray LENGTHEN step on another entity.
                        drawing.Undo();
                        throw;
                    }
                });
                return made;
            });

        /// <summary>
        /// Chooses a point on <paramref name="entity"/> on the same half as <paramref name="requested"/>, preferring a
        /// point away from other objects' bounding boxes so LENGTHEN hits the requested handle rather than a crossing neighbour.
        /// </summary>
        private static GeoPoint3 LengthenPick(
            IDrawingBackend drawing,
            string handle,
            DxfEntity entity,
            GeoPoint3 requested
        )
        {
            if (
                !(entity is DxfCurve curve)
                || curve.Closed
                || !(
                    curve is DxfLine
                    || curve is DxfArc
                    || curve is DxfPolyline
                    || curve is DxfPolyline2d
                    || curve is DxfPolyline3d
                    || curve is DxfEllipse
                    || curve is DxfSpline
                )
            )
            {
                return requested;
            }

            double startParam = curve.StartParam;
            double endParam = curve.EndParam;

            if (!(endParam > startParam))
            {
                return requested;
            }

            GeoPoint3 closest = curve.GetClosestPointTo(requested, false);
            double closestParam = curve.GetParameterAtPoint(closest);
            double span = endParam - startParam;
            bool atStart = (closestParam - startParam) < span / 2.0;

            BoxRows all = drawing.Bounds(drawing.CurrentLayout);
            var others = new List<DisplayBox>();

            for (int i = 0; i < all.Handles.Length; i++)
            {
                if (!string.Equals(all.Handles[i], handle, StringComparison.OrdinalIgnoreCase))
                {
                    others.Add(Row(all.Boxes, i));
                }
            }

            double[] fractions = atStart
                ? new[] { 0.15, 0.05, 0.25, 0.35, 0.45, 0.02 }
                : new[] { 0.85, 0.95, 0.75, 0.65, 0.55, 0.98 };

            GeoPoint3 best = closest;
            double bestClearance = Clearance(closest, others);

            if (bestClearance > Tol.EqualPoint)
            {
                return closest;
            }

            foreach (double f in fractions)
            {
                GeoPoint3 candidate = curve.GetPointAtParameter(startParam + span * f);
                double clearance = Clearance(candidate, others);

                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    best = candidate;
                }
            }

            return best;
        }

        private static double Clearance(GeoPoint3 point, List<DisplayBox> others)
        {
            double min = double.PositiveInfinity;

            for (int i = 0; i < others.Count; i++)
            {
                DisplayBox b = others[i];
                double dx =
                    point.X < b.MinX ? b.MinX - point.X
                    : point.X > b.MaxX ? point.X - b.MaxX
                    : 0.0;
                double dy =
                    point.Y < b.MinY ? b.MinY - point.Y
                    : point.Y > b.MaxY ? point.Y - b.MaxY
                    : 0.0;
                double d = Math.Sqrt(dx * dx + dy * dy);

                if (d < min)
                {
                    min = d;
                }
            }

            return min;
        }

        [McpServerTool(
            Name = "set_draw_order",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Changes which object is drawn over which, as DRAWORDER: to the front or the back of the layout, or just above or under a reference object. One undo step."
        )]
        public ModifiedResult SetDrawOrder(
            [Description(TargetsText)] string[] handles,
            [Description("front, back, above or under.")] string where,
            [Description("The handle of the reference object, for above and under.")] string reference = null
        ) => Modify("set_draw_order", handles, false, (drawing, list) =>
            {
                string word = (where ?? string.Empty).Trim().ToLowerInvariant();
                CommandScript script = new CommandScript().Word("DRAWORDER").Pick(list).Enter();

                switch (word)
                {
                    case "front":
                        return script.Word("F");
                    case "back":
                        return script.Word("B");
                    case "above":
                    case "under":
                        if (
                            string.IsNullOrWhiteSpace(reference)
                            || list.Contains(reference.Trim(), StringComparer.OrdinalIgnoreCase)
                        )
                        {
                            throw new ArgumentException(
                                "above and under need the handle of a reference object not among handles."
                            );
                        }

                        return script.Word(word == "above" ? "A" : "U").Pick(new[] { reference.Trim() }).Enter();
                    default:
                        throw new ArgumentException("where is front, back, above or under.");
                }
            });

        [McpServerTool(Name = "redo", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Takes forward again the step the last undo took back. In a server attached to an app this puts forward again the step of the app's undo list that was taken back; for an app of this version nothing is typed on its command line, and it is refused, naming the command, while the user has a command running."
        )]
        public RedoResult Redo() => _session.Run("redo", true, drawing =>
            {
                bool redone = Editing(drawing).Redo();
                return new RedoResult
                {
                    Redone = redone,
                    Message = redone ? "The step was done again." : "There was nothing to do again.",
                };
            });
    }
}
