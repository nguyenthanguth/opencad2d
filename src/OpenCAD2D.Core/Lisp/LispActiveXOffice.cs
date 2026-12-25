using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The members of the document, the application and the blocks that office routines call beside those of
    /// <see cref="LispActiveX"/>'s document family: an object by its handle or ObjectID, <c>PurgeAll</c>, <c>Save</c>,
    /// <c>SaveAs</c>, <c>SendCommand</c>, the zooms and more <c>Add</c> methods. accoreconsole has no object model, so they
    /// follow the ActiveX reference.
    /// </summary>
    internal sealed partial class LispActiveX
    {
        private void RegisterOfficeMembers()
        {
            Func<LispVlaObject, bool> app = OfKinds(LispVlaKind.Application);
            Func<LispVlaObject, bool> doc = OfKinds(LispVlaKind.Document);
            Func<LispVlaObject, bool> block = OfKinds(LispVlaKind.Block);

            Method("HandleToObject", doc, 1, new[] { LispAxType.String }, (o, a) => ObjectOfHandle((string)a[0]));
            Method("ObjectIdToObject", doc, 1, new[] { LispAxType.Double }, (o, a) => ObjectOfId(a[0]));
            Method("PurgeAll", doc, 0, NoParameters, (o, a) => PurgeAll());
            Method("Save", doc, 0, NoParameters, (o, a) => Save());
            Method("SaveAs", doc, 1, new[] { LispAxType.String, LispAxType.Any, LispAxType.Any }, (o, a) =>
            {
                if (a.Length > 2 && !IsLeftOut(a[2]))
                {
                    throw Automation("Passwords and signatures are not supported: leave vSecurityParams out");
                }

                return SaveAs(
                    (string)a[0],
                    a.Length > 1 && !IsLeftOut(a[1]) ? (int?)IntOf(a[1] is LispVariant type ? type.Value : a[1]) : null
                );
            });
            Method("SendCommand", doc, 1, new[] { LispAxType.String }, (o, a) =>
            {
                Session.QueueSentCommand((string)a[0] ?? string.Empty);
                return null;
            });

            Method("ZoomAll", app, 0, NoParameters, (o, a) => Zoom(e => e.ZoomAll()));
            Method("ZoomWindow", app, 2, new[] { LispAxType.Point, LispAxType.Point }, (o, a) =>
            {
                GeoPoint3 first = ToPoint(a[0]);
                GeoPoint3 second = ToPoint(a[1]);
                return Zoom(e => e.ZoomWindow(new GeoPoint2(first.X, first.Y), new GeoPoint2(second.X, second.Y)));
            });
            Method("ZoomCenter", app, 2, new[] { LispAxType.Point, LispAxType.Double }, (o, a) =>
            {
                GeoPoint3 center = ToPoint(a[0]);
                double height = Positive(a[1]);
                return Zoom(e => e.ZoomCenter(new GeoPoint2(center.X, center.Y), height));
            });
            Method("ZoomScaled", app, 2, new[] { LispAxType.Double, LispAxType.Int }, (o, a) =>
            {
                double factor = Positive(a[0]);
                int type = (int)a[1];

                // acZoomScaledAbsolute, acZoomScaledRelative and acZoomScaledRelativePSpace: n, nX and nXP of ZOOM.
                if (type < 0 || type > 2)
                {
                    throw Automation("Invalid argument");
                }

                return Zoom(e => e.ZoomScaled(factor, type == 2, type == 1));
            });
            Method("ZoomPrevious", app, 0, NoParameters, (o, a) => Zoom(e => e.ZoomPrevious()));

            Method("AddPolyline", block, 1, new[] { LispAxType.Points3D }, (o, a) => AddPolyline(o, (double[])a[0]));
            Method("AddEllipse", block, 3, new[] { LispAxType.Point, LispAxType.Point, LispAxType.Double }, (o, a) =>
                AddEllipse(o, ToPoint(a[0]), ToPoint(a[1]), Positive(a[2]))
            );
            Method("AddRay", block, 2, new[] { LispAxType.Point, LispAxType.Point }, (o, a) =>
                AddEndlessLine(o, new DxfRay(), ToPoint(a[0]), ToPoint(a[1]))
            );
            Method("AddXline", block, 2, new[] { LispAxType.Point, LispAxType.Point }, (o, a) =>
                AddEndlessLine(o, new DxfXline(), ToPoint(a[0]), ToPoint(a[1]))
            );
            Method(
                "AddSolid",
                block,
                4,
                new[] { LispAxType.Point, LispAxType.Point, LispAxType.Point, LispAxType.Point },
                (o, a) =>
                {
                    var solid = new DxfSolid(ToPoint(a[0]), ToPoint(a[1]), ToPoint(a[2]), ToPoint(a[3]));
                    return AppendToBlock(o, db => WithDefaults(solid, db));
                }
            );
            Method(
                "AddAttribute",
                block,
                6,
                new[]
                {
                    LispAxType.Double,
                    LispAxType.Int,
                    LispAxType.String,
                    LispAxType.Point,
                    LispAxType.String,
                    LispAxType.String,
                },
                (o, a) =>
                    AddAttribute(o, Positive(a[0]), (int)a[1], (string)a[2], ToPoint(a[3]), (string)a[4], (string)a[5])
            );
            Method("AddDimAligned", block, 3, new[] { LispAxType.Point, LispAxType.Point, LispAxType.Point }, (o, a) =>
            {
                GeoPoint3 first = ToPoint(a[0]);
                GeoPoint3 second = ToPoint(a[1]);
                return AddLinearDimension(
                    o,
                    first,
                    second,
                    ToPoint(a[2]),
                    Math.Atan2(second.Y - first.Y, second.X - first.X),
                    true
                );
            });
            Method(
                "AddDimRotated",
                block,
                4,
                new[] { LispAxType.Point, LispAxType.Point, LispAxType.Point, LispAxType.Double },
                (o, a) => AddLinearDimension(o, ToPoint(a[0]), ToPoint(a[1]), ToPoint(a[2]), Finite(a[3]), false)
            );
            Method("AddDimRadial", block, 3, new[] { LispAxType.Point, LispAxType.Point, LispAxType.Double }, (o, a) =>
            {
                GeoPoint3 center = ToPoint(a[0]);
                GeoPoint3 chord = Apart(center, ToPoint(a[1]));
                double leader = NonNegative(a[2]);
                return AddDimension(o, () => new DxfRadialDimension(center, chord, leader, string.Empty, null));
            });
            Method(
                "AddDimDiametric",
                block,
                3,
                new[] { LispAxType.Point, LispAxType.Point, LispAxType.Double },
                (o, a) =>
                {
                    GeoPoint3 chord = ToPoint(a[0]);
                    GeoPoint3 far = Apart(chord, ToPoint(a[1]));
                    double leader = NonNegative(a[2]);
                    return AddDimension(o, () => new DxfDiametricDimension(chord, far, leader, string.Empty, null));
                }
            );
        }

        /// <summary>Whether an optional argument is left out: nil or an empty variant.</summary>
        private static bool IsLeftOut(object value) => value == null || (value is LispVariant empty && empty.Type <= 1);

        private LispVlaObject ObjectOfHandle(string handle) =>
            LispDrawing.TryNormalizeHandle(handle, out string normalized)
            && Wrap(State.Resolve(normalized, Document)) is LispVlaObject found
                ? found
                : throw Automation("Unknown handle");

        /// <summary>An ObjectID here is the number of the handle.</summary>
        private LispVlaObject ObjectOfId(object id)
        {
            double number = Finite(id);

            return number >= 1.0 && number < long.MaxValue && number == Math.Floor(number)
                ? ObjectOfHandle(((long)number).ToString("X", CultureInfo.InvariantCulture))
                : throw Automation("Invalid argument");
        }

        /// <summary>The error of what the Block Editor, the edit of a reference in place or a dry run refuses of a command.</summary>
        private void RefuseAs(string command)
        {
            if (Document.BlockEditor != null && CadCommands.LeavesBlockEditor(command))
            {
                throw Automation(CadBlockEditor.NotAllowed);
            }

            if (Document.RefEdit != null && CadCommands.LeavesRefEdit(command))
            {
                throw Automation(Document.RefEdit.NotAllowedFor(command));
            }

            if (CadCommands.RefusedInDryRun(command) && Document.RefuseIfDryRun(out string dryRun))
            {
                throw Automation(dryRun);
            }
        }

        private object PurgeAll()
        {
            RefuseAs("-PURGE");
            Session.OpenLispStep();
            Session.HoldLispStep();
            CadCommands.PurgeUnusedNames(Document, (records, apply) => Session.Apply("ACTIVEX", records, apply));
            return null;
        }

        private object Save()
        {
            RefuseAs("QSAVE");

            // AutoCAD 2021 (vla-save of a drawing opened read-only): "Automation Error. Error saving the document".
            if (Document.IsReadOnly)
            {
                throw Automation("Error saving the document");
            }

            if (!Document.HasFile)
            {
                throw Automation("The drawing has no file yet: save it with SaveAs.");
            }

            if (Document.NeedsSaveAs)
            {
                throw Automation("The drawing was opened from a DXF of R12: save it with SaveAs.");
            }

            return Write(() =>
            {
                Document.Save(CadCommands.KeepsBackup(Session), CadCommands.VariableLookup(Session));
                CadCommands.SayLeftOut(Document, Session.Write);
            });
        }

        /// <summary>
        /// <c>SaveAs</c>: the file in the format the <c>acSaveAsType</c> number says, else the one its extension says, a DWG of
        /// AutoCAD 2018 for a name with none; a file that is there is replaced. A window saves it as its Save As does, so that
        /// a file open as another drawing is refused and the drawing is listed by its new file; a template is refused.
        /// </summary>
        private object SaveAs(string name, int? type)
        {
            RefuseAs("SAVEAS");
            string file = (name ?? string.Empty).Trim();

            if (
                file.Length == 0
                || file[file.Length - 1] == '\\'
                || file[file.Length - 1] == '/'
                || (
                    (type == null || type == -1)
                    && (CadDrawingFile.IsTemplateName(file) || CadDrawingFile.IsStandardsName(file))
                )
            )
            {
                throw Automation("Invalid argument");
            }

            string extension;
            string version = "AC1032";

            if (type == null || type == -1)
            {
                extension = file.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) ? ".dxf" : ".dwg";
            }
            else
            {
                // acR12_dxf is 1; from R2000 on a DWG is 12 times the release after it and its DXF one more.
                int format = type.Value;
                extension = format == 1 || (format % 4) == 1 ? ".dxf" : ".dwg";
                switch (format)
                {
                    case 1:
                        version = "AC1009";
                        break;
                    case 12:
                    case 13:
                        version = "AC1015";
                        break;
                    case 24:
                    case 25:
                        version = "AC1018";
                        break;
                    case 36:
                    case 37:
                        version = "AC1021";
                        break;
                    case 48:
                    case 49:
                        version = "AC1024";
                        break;
                    case 60:
                    case 61:
                        version = "AC1027";
                        break;
                    case 64:
                    case 65:
                        break;
                    default:
                        throw Automation("Invalid argument");
                }
            }

            string target = file.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? file : file + extension;
            target = CadDataSource.Resolve(target, Document.DrawingFolder) ?? target;

            if (CadPaths.HasReservedDeviceName(target))
            {
                throw Automation("Invalid argument");
            }

            string refused = null;
            Write(() =>
            {
                var job = new CadExportJob(
                    "Save Drawing As",
                    CadExportJob.DwgSaveTypes.Concat(CadExportJob.DxfSaveTypes).ToList(),
                    extension == ".dxf"
                        ? CadExportJob.DxfTypeOfVersion(version)
                        : CadExportJob.DwgTypeOfVersion(version),
                    target
                );
                CadUiRequestEventArgs asked = Session.Ask("ACTIVEXSAVEAS", Document, job);

                if (asked.Handled)
                {
                    refused = string.IsNullOrEmpty(asked.Answer) ? null : asked.Answer;
                    return;
                }

                Document.SaveAs(
                    target,
                    version,
                    null,
                    CadCommands.KeepsBackup(Session),
                    CadCommands.VariableLookup(Session),
                    null
                );
                CadCommands.SayLeftOut(Document, Session.Write);
            });

            return refused == null ? (object)null : throw Automation(refused);
        }

        private object Write(Action save)
        {
            try
            {
                Document.SavingInGroup(save);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is InvalidOperationException
                )
            {
                throw Automation(exception.Message);
            }

            return null;
        }

        private object Zoom(Action<CadEditor> zoom)
        {
            try
            {
                zoom(Session.Editor);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                throw Automation(exception.Message);
            }

            return null;
        }

        private static GeoPoint3 Apart(GeoPoint3 from, GeoPoint3 to) =>
            Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y))) > 1E-9
                ? to
                : throw Automation("Invalid argument");

        private LispVlaObject AddPolyline(LispVlaObject target, double[] values)
        {
            var points = new List<GeoPoint3>();

            for (int i = 0; i + 2 < values.Length; i += 3)
            {
                points.Add(new GeoPoint3(values[i], values[i + 1], values[2]));
            }

            if (points.Count < 2)
            {
                throw Automation("Invalid argument");
            }

            return AppendToBlock(target, db =>
                WithDefaults(
                    new DxfPolyline2d(
                        DxfPoly2dType.SimplePoly,
                        points,
                        values[2],
                        false,
                        0.0,
                        0.0,
                        points.Select(p => 0.0)
                    ),
                    db
                )
            );
        }

        private LispVlaObject AddEllipse(LispVlaObject target, GeoPoint3 center, GeoPoint3 majorAxis, double ratio)
        {
            var axis = new GeoVector3(majorAxis.X, majorAxis.Y, majorAxis.Z);

            if (ratio > 1.0 || !(axis.Length > 1E-9))
            {
                throw Automation("Invalid argument");
            }

            return AppendToBlock(target, db =>
                WithDefaults(new DxfEllipse(center, new GeoVector3(0.0, 0.0, 1.0), axis, ratio, 0.0, 2.0 * Math.PI), db)
            );
        }

        private LispVlaObject AddEndlessLine(LispVlaObject target, DxfEntity line, GeoPoint3 first, GeoPoint3 second)
        {
            var way = new GeoVector3(second.X - first.X, second.Y - first.Y, second.Z - first.Z);
            double length = way.Length;

            if (!(length > 1E-9))
            {
                throw Automation("Invalid argument");
            }

            way = way / length;

            if (line is DxfRay ray)
            {
                ray.BasePoint = first;
                ray.UnitDir = way;
            }
            else
            {
                var xline = (DxfXline)line;
                xline.BasePoint = first;
                xline.UnitDir = way;
            }

            return AppendToBlock(target, db => WithDefaults(line, db));
        }

        /// <summary>
        /// <c>AddAttribute</c>: an attribute definition in the current text style, its tag in capitals as -ATTDEF keeps it;
        /// the mode adds 1 invisible, 2 constant, 4 verify, 8 preset.
        /// </summary>
        private LispVlaObject AddAttribute(
            LispVlaObject target,
            double height,
            int mode,
            string prompt,
            GeoPoint3 position,
            string tag,
            string value
        )
        {
            string kept = (tag ?? string.Empty).Trim().ToUpperInvariant();

            if (kept.Length == 0 || kept.IndexOf(' ') >= 0 || mode < 0 || mode > 63)
            {
                throw Automation("Invalid argument");
            }

            if ((mode & 32) != 0)
            {
                throw Automation("AddAttribute does not make an attribute of several lines");
            }

            return AppendToBlock(target, db =>
            {
                DxfTextStyleTableRecord style =
                    !string.IsNullOrEmpty(db.Textstyle) && db.TextStyleTable.Has(db.Textstyle)
                        ? db.TextStyleTable[db.Textstyle]
                        : null;
                DxfAttributeDefinition definition = WithDefaults(
                    new DxfAttributeDefinition(position, value ?? string.Empty, kept, prompt ?? string.Empty, style),
                    db
                );
                definition.Height = height;
                definition.Invisible = (mode & 1) != 0;
                definition.Constant = (mode & 2) != 0;
                definition.Verifiable = (mode & 4) != 0;
                definition.Preset = (mode & 8) != 0;
                definition.LockPositionInBlock = (mode & 16) != 0;
                return definition;
            });
        }

        /// <summary>An aligned or rotated dimension, its dimension line through a point and turned by an angle.</summary>
        private LispVlaObject AddLinearDimension(
            LispVlaObject target,
            GeoPoint3 first,
            GeoPoint3 second,
            GeoPoint3 through,
            double angle,
            bool aligned
        )
        {
            if (aligned)
            {
                second = Apart(first, second);
            }

            double x = Math.Cos(angle);
            double y = Math.Sin(angle);
            double along = ((second.X - through.X) * x) + ((second.Y - through.Y) * y);
            var line = new GeoPoint3(through.X + (x * along), through.Y + (y * along), through.Z);

            return AddDimension(target, () =>
                aligned
                    ? (DxfDimension)new DxfAlignedDimension(first, second, line, string.Empty, null)
                    : new DxfRotatedDimension(angle, first, second, line, string.Empty, null)
            );
        }

        /// <summary>A dimension in the current style, with its picture drawn as <c>entmake</c> draws one.</summary>
        private LispVlaObject AddDimension(LispVlaObject target, Func<DxfDimension> make) =>
            AppendToBlock(
                target,
                db =>
                {
                    DxfDimension dimension = WithDefaults(make(), db);
                    UseCurrentDimStyle(db, style => dimension.DimensionStyle = style);
                    var picture = new DxfBlockTableRecord { Name = "*D" };
                    db.BlockTable.Add(picture);
                    dimension.DimBlock = picture;
                    return dimension;
                },
                (s, space, dimension) => CadCommands.Redraw(dimension, s.Database)
            );

        /// <summary>Gives the current dimension style of the drawing (<c>DIMSTYLE</c>), as the dimension commands take it.</summary>
        private static void UseCurrentDimStyle(DxfDatabase database, Action<DxfDimStyleTableRecord> use)
        {
            if (!string.IsNullOrEmpty(database.Dimstyle) && database.DimStyleTable.Has(database.Dimstyle))
            {
                use(database.DimStyleTable[database.Dimstyle]);
            }
        }
    }
}
