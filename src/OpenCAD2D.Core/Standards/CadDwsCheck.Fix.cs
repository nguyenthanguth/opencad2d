using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // The fixes of CHECKSTANDARDS, and the mark that leaves a problem out of later checks.
    public static partial class CadDwsCheck
    {
        private const string Step = "CHECKSTANDARDS";

        /// <summary>
        /// Fixes a problem with a replacement, as AutoCAD's Fix does, as one undo step. A replacement of the object's own name gives
        /// it the standard's compared properties (a layer keeps whether it is plotted, on, frozen or locked). A replacement of
        /// another name takes its place: the objects of a layer, linetype, text style or dimension style, those in blocks, on
        /// locked and frozen layers among them, go to the replacement, which is made from the standards file where the drawing has
        /// none of the name, and the old one is removed where nothing else names it. What belongs to an external reference is left.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="problem">A problem of a check of this drawing.</param>
        /// <param name="replacement">One of <see cref="CadDwsProblem.Replacements"/>.</param>
        /// <returns>What came of it; refused where the object is not in the drawing any longer.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static CadEditResult Fix(CadDocument document, CadDwsProblem problem, CadDwsReplacement replacement)
        {
            Guard(document);

            if (problem == null)
            {
                throw new ArgumentNullException(nameof(problem));
            }

            if (replacement == null)
            {
                throw new ArgumentNullException(nameof(replacement));
            }

            DxfSymbolTableRecord own = Record(document.Database, problem.Kind, problem.Name);

            if (own == null)
            {
                return CadEditResult.Refuse(
                    KindName(problem.Kind) + " '" + problem.Name + "' is no longer in the drawing."
                );
            }

            bool same = string.Equals(own.Name, replacement.Name, StringComparison.OrdinalIgnoreCase);
            document.BeginGroup(Step);

            try
            {
                switch (problem.Kind)
                {
                    case CadDwsKind.Layer:
                        return same
                            ? Write(document, problem, db => SetLayer(db, db.LayerTable[problem.Name], replacement))
                            : ReplaceLayer(document, problem.Name, replacement);
                    case CadDwsKind.Linetype:
                        return Write(document, problem, db =>
                        {
                            if (same)
                            {
                                SetLinetype(db, problem.Name, replacement);
                            }
                            else
                            {
                                CadSymbolCopy.Linetype(db, replacement.Source, replacement.Name);
                                MoveLinetype(db, problem.Name, replacement.Name);
                            }
                        });
                    case CadDwsKind.TextStyle:
                        return Write(document, problem, db =>
                        {
                            if (same)
                            {
                                SetTextStyle(db.TextStyleTable[problem.Name], replacement);
                            }
                            else
                            {
                                ReplaceTextStyle(db, problem.Name, replacement);
                            }
                        });
                    default:
                        return FixDimensionStyle(document, problem, replacement, same);
                }
            }
            finally
            {
                document.EndGroup();
            }
        }

        private static CadEditResult Write(CadDocument document, CadDwsProblem problem, Action<DxfDatabase> write) =>
            document.ApplyEdit(Step, new[] { Planned(problem) }, s => write(s.Database));

        private static CadEditRecord Planned(CadDwsProblem problem) =>
            new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                KindName(problem.Kind) + " " + problem.Name,
                null,
                null
            );

        private static void SetLayer(DxfDatabase database, DxfLayerTableRecord layer, CadDwsReplacement replacement)
        {
            var standard = (DxfLayerTableRecord)replacement.Record;
            CadSymbolCopy.Linetype(database, replacement.Source, standard.LinetypeName);
            layer.Color = standard.Color;

            if (database.LinetypeTable.Has(standard.LinetypeName))
            {
                layer.LinetypeName = database.LinetypeTable[standard.LinetypeName].Name;
            }

            layer.LineWeight = standard.LineWeight;

            if (!database.PlotStyleMode && !replacement.Source.PlotStyleMode && standard.PlotStyleName != null)
            {
                layer.PlotStyleName = standard.PlotStyleName;
            }
        }

        // The objects move as LAYTRANS moves them, which also puts the current layer and the viewports' frozen layers right.
        private static CadEditResult ReplaceLayer(CadDocument document, string name, CadDwsReplacement replacement)
        {
            DxfDatabase database = document.Database;
            var standard = (DxfLayerTableRecord)replacement.Record;
            bool made = !database.LayerTable.Has(replacement.Name);
            CadTranslateLayer to = made
                ? CadTranslateLayer.Of(standard, replacement.Source)
                : CadTranslateLayer.Of(database.LayerTable[replacement.Name], database);
            to.Color = standard.Color;
            to.LinetypeName = standard.LinetypeName ?? "Continuous";
            to.LineWeight = standard.LineWeight;

            if (!database.PlotStyleMode && !replacement.Source.PlotStyleMode)
            {
                to.PlotStyleName = standard.PlotStyleName ?? string.Empty;
            }

            to.Source = replacement.Source;
            var settings = new CadLayerTranslatorSettings
            {
                ForceColorByLayer = false,
                ForceLinetypeByLayer = false,
                ForceTransparencyByLayer = false,
                TranslateObjectsInBlocks = true,
            };
            CadEditResult result = CadLayerEditor.Translate(
                document,
                new[] { new CadLayerMapping(name, to) },
                settings,
                null
            );

            if (result.Succeeded && made)
            {
                var planned = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer " + to.Name, null, null);
                CadEditResult rest = document.ApplyEdit(Step, new[] { planned }, s =>
                {
                    DxfLayerTableRecord layer = s.Database.LayerTable[replacement.Name];
                    layer.IsPlottable = standard.IsPlottable;

                    if (!string.IsNullOrEmpty(standard.Description))
                    {
                        layer.Description = standard.Description;
                    }
                });

                if (!rest.Succeeded)
                {
                    return rest;
                }
            }

            return result;
        }

        // A linetype of a file does not take another number of dashes, so one whose pattern differs is made anew: the old one
        // renamed aside, the standard's copied under its name, and what names the old one moved to it.
        private static void SetLinetype(DxfDatabase database, string name, CadDwsReplacement replacement)
        {
            var standard = (DxfLinetypeTableRecord)replacement.Record;
            DxfLinetypeTableRecord own = database.LinetypeTable[name];

            if (SamePattern(own, standard))
            {
                own.AsciiDescription = standard.AsciiDescription;
                return;
            }

            string spelled = own.Name;
            string aside = spelled + "$dws";

            while (database.LinetypeTable.Has(aside))
            {
                aside += "$";
            }

            own.Name = aside;
            var made = new DxfLinetypeTableRecord
            {
                Name = spelled,
                AsciiDescription = standard.AsciiDescription,
                NumDashes = standard.NumDashes,
            };
            CadSymbolCopy.Pattern(database, replacement.Source, standard, made);
            database.LinetypeTable.Add(made);
            MoveLinetype(database, aside, spelled);
        }

        /// <summary>Every entity of the drawing, those of blocks and the attributes of block references among them; external references left out.</summary>
        private static IEnumerable<DxfEntity> Entities(DxfDatabase database)
        {
            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (block.IsFromExternalReference)
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (entity.IsErased)
                    {
                        continue;
                    }

                    yield return entity;

                    if (entity is DxfBlockReference reference)
                    {
                        foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                        {
                            yield return attribute;
                        }
                    }
                }
            }
        }

        private static bool Is(string name, string other) =>
            string.Equals(name, other, StringComparison.OrdinalIgnoreCase);

        // A record something still names that this does not move (a multileader style, a table) is kept.
        private static void Remove(DxfSymbolTableRecord record)
        {
            try
            {
                record.Erase();
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelper.GeometryHelperLog.Warn(
                    "CadDwsCheck: " + record.Name + " is still used and kept.",
                    exception
                );
            }
        }

        // What names one linetype is made to name another, both of the drawing, and the first is removed.
        private static void MoveLinetype(DxfDatabase database, string name, string to)
        {
            DxfLinetypeTableRecord old = database.LinetypeTable[name];
            DxfLinetypeTableRecord made = database.LinetypeTable[to];

            foreach (DxfEntity entity in Entities(database).ToList())
            {
                if (Is(entity.Linetype, name))
                {
                    entity.Linetype = made.Name;
                }
            }

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                if (!layer.IsDependent && Is(layer.LinetypeName, name))
                {
                    layer.LinetypeName = made.Name;
                }
            }

            foreach (DxfDimStyleTableRecord style in database.DimStyleTable)
            {
                if (Is(style.Dimltype?.Name, name))
                {
                    style.Dimltype = made;
                }

                if (Is(style.Dimltex1?.Name, name))
                {
                    style.Dimltex1 = made;
                }

                if (Is(style.Dimltex2?.Name, name))
                {
                    style.Dimltex2 = made;
                }
            }

            if (Is(database.Celtype, name))
            {
                database.Celtype = made.Name;
            }

            Remove(old);
        }

        private static void SetTextStyle(DxfTextStyleTableRecord style, CadDwsReplacement replacement)
        {
            var standard = (DxfTextStyleTableRecord)replacement.Record;
            style.FileName = standard.FileName;
            style.BigFontFileName = standard.BigFontFileName;
            style.TextSize = standard.TextSize;
            style.XScale = standard.XScale;
            style.ObliquingAngle = standard.ObliquingAngle;
            style.FlagBits = standard.FlagBits;
            style.IsVertical = standard.IsVertical;
            style.Font = standard.Font;

            if (style.Annotative == DxfAnnotativeStates.True || standard.Annotative == DxfAnnotativeStates.True)
            {
                style.Annotative =
                    standard.Annotative == DxfAnnotativeStates.True
                        ? DxfAnnotativeStates.True
                        : DxfAnnotativeStates.False;

                if (standard.Annotative == DxfAnnotativeStates.True)
                {
                    CadCommands.SetPaperOrientation(style, standard.PaperOrientation == DxfPaperOrientationStates.True);
                }
            }
        }

        private static DxfTextStyleTableRecord MakeTextStyle(DxfDatabase database, DxfDatabase source, string name)
        {
            if (CadSymbolCopy.TextStyle(database, source, name))
            {
                DxfTextStyleTableRecord from = source.TextStyleTable[name];

                if (from.Annotative == DxfAnnotativeStates.True)
                {
                    database.TextStyleTable[name].Annotative = DxfAnnotativeStates.True;
                    CadCommands.SetPaperOrientation(
                        database.TextStyleTable[name],
                        from.PaperOrientation == DxfPaperOrientationStates.True
                    );
                }
            }

            return database.TextStyleTable.Has(name) ? database.TextStyleTable[name] : null;
        }

        private static void ReplaceTextStyle(DxfDatabase database, string name, CadDwsReplacement replacement)
        {
            DxfTextStyleTableRecord made = MakeTextStyle(database, replacement.Source, replacement.Name);
            DxfTextStyleTableRecord old = database.TextStyleTable[name];

            foreach (DxfEntity entity in Entities(database).ToList())
            {
                if (entity is DxfDBText text && Is(text.TextStyleName, name))
                {
                    text.TextStyleName = made.Name;
                }
                else if (entity is DxfMText mtext && Is(mtext.TextStyleName, name))
                {
                    mtext.TextStyleName = made.Name;
                }
            }

            foreach (DxfDimStyleTableRecord style in database.DimStyleTable)
            {
                if (Is(style.Dimtxsty?.Name, name))
                {
                    style.Dimtxsty = made;
                }
            }

            foreach (DxfLinetypeTableRecord linetype in database.LinetypeTable)
            {
                for (int i = 0; i < linetype.NumDashes; i++)
                {
                    if (Is(linetype.ShapeStyleAt(i)?.Name, name))
                    {
                        linetype.SetShapeStyleAt(i, made);
                    }
                }
            }

            if (Is(database.Textstyle, name))
            {
                database.Textstyle = made.Name;
            }

            Remove(old);
        }

        // The compared variables of the standard written into a style of the drawing, what they name brought in first.
        private static void SetDimensionStyle(
            DxfDatabase database,
            DxfDimStyleTableRecord style,
            CadDwsReplacement replacement
        )
        {
            var standard = (DxfDimStyleTableRecord)replacement.Record;
            SortedDictionary<string, object> read = CadDimStyleEditor.Read(standard);
            var values = new SortedDictionary<string, object>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, string> variable in ComparedVariables)
            {
                if (read.TryGetValue(variable.Key, out object value))
                {
                    values[variable.Key] = value;
                }
            }

            if (values.TryGetValue("Dimtxsty", out object textStyle) && textStyle is string styleName)
            {
                MakeTextStyle(database, replacement.Source, styleName);
            }

            foreach (string arrow in new[] { "Dimblk", "Dimblk1", "Dimblk2", "Dimldrblk" })
            {
                if (values.TryGetValue(arrow, out object block) && block is string blockName)
                {
                    CadSymbolCopy.BlockDefinition(database, replacement.Source, blockName);
                }
            }

            CadDimStyleEditor.Write(database, style, values);
            CadDimStyleEditor.SetAnnotative(style, standard.Annotative == DxfAnnotativeStates.True);
        }

        private static CadEditResult FixDimensionStyle(
            CadDocument document,
            CadDwsProblem problem,
            CadDwsReplacement replacement,
            bool same
        )
        {
            CadEditRecord planned = Planned(problem);
            return document.ApplyEdit(Step, new[] { planned }, s =>
            {
                DxfDatabase database = s.Database;
                string name = problem.Name;
                bool current = CadDimStyleEditor.IsStyleOrChild(CadDimStyleEditor.Current(database), name);

                if (same)
                {
                    SetDimensionStyle(database, database.DimStyleTable[name], replacement);
                }
                else
                {
                    if (!database.DimStyleTable.Has(replacement.Name))
                    {
                        database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = replacement.Name });
                        SetDimensionStyle(database, database.DimStyleTable[replacement.Name], replacement);
                    }

                    string made = database.DimStyleTable[replacement.Name].Name;

                    foreach (DxfEntity entity in Entities(database).ToList())
                    {
                        if (
                            entity is DxfDimension dimension
                            && CadDimStyleEditor.IsStyleOrChild(dimension.DimensionStyleName, name)
                        )
                        {
                            dimension.DimensionStyleName = made;
                        }
                        else if (
                            entity is DxfLeader leader
                            && CadDimStyleEditor.IsStyleOrChild(leader.DimensionStyleName, name)
                        )
                        {
                            leader.DimensionStyleName = made;
                        }
                        else if (
                            entity is DxfTolerance tolerance
                            && CadDimStyleEditor.IsStyleOrChild(tolerance.DimensionStyleName, name)
                        )
                        {
                            tolerance.DimensionStyleName = made;
                        }
                    }
                }

                string now = same ? name : replacement.Name;

                if (current)
                {
                    database.Dimstyle = database.DimStyleTable[now].Name;
                    database.SetDimstyleData(database.DimStyleTable[now]);
                }

                if (!same)
                {
                    // The styles AutoCAD keeps for one kind of dimension of it (ABC$0 of ABC) go with it.
                    foreach (
                        string child in database
                            .DimStyleTable.Select(d => d.Name)
                            .Where(n => !Is(n, name) && CadDimStyleEditor.IsStyleOrChild(n, name))
                            .ToList()
                    )
                    {
                        Remove(database.DimStyleTable[child]);
                    }

                    Remove(database.DimStyleTable[name]);
                }

                var reading = new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>();
                CadCommands.RedrawDimensions(database, CadDimStyleEditor.Dimensions(s.Document, now, reading));
                planned.Redrawn = CadDimStyleEditor.Redrawn(s.Document, reading, planned.Property, true);
            });
        }

        /// <summary>
        /// Fixes every problem of a report that has a recommended replacement (the names agree, the properties differ) with it, as
        /// AutoCAD's Automatically fix non-standard properties does; problems marked to be ignored are left. With a preferred file,
        /// only the replacements that file gives. One undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="report">A check of this drawing.</param>
        /// <param name="preferredFile">The standards file, by its path or name, the replacements are to come from; null or empty for any.</param>
        /// <returns>The problems fixed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the report is null.</exception>
        public static IReadOnlyList<CadDwsProblem> FixRecommended(
            CadDocument document,
            CadDwsReport report,
            string preferredFile = null
        )
        {
            Guard(document);

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            List<CadDwsProblem> due = report
                .Problems.Where(p =>
                    p.Recommended != null
                    && !p.IsIgnored
                    && (string.IsNullOrEmpty(preferredFile) || IsFile(p.Recommended.File, preferredFile))
                    && Record(document.Database, p.Kind, p.Name) != null
                )
                .ToList();

            if (due.Count == 0)
            {
                return due;
            }

            // Every recommended fix sets the properties of a record of the same name, so that all are one edit: a thousand
            // layers of a drawing of 100 000 objects are fixed as one is, not a thousand times over.
            List<CadEditRecord> planned = due.Select(Planned).ToList();
            CadEditResult result = document.ApplyEdit(Step, planned, s =>
            {
                DxfDatabase database = s.Database;
                var styles = new List<string>();

                foreach (CadDwsProblem problem in due)
                {
                    switch (problem.Kind)
                    {
                        case CadDwsKind.Layer:
                            SetLayer(database, database.LayerTable[problem.Name], problem.Recommended);
                            break;
                        case CadDwsKind.Linetype:
                            SetLinetype(database, problem.Name, problem.Recommended);
                            break;
                        case CadDwsKind.TextStyle:
                            SetTextStyle(database.TextStyleTable[problem.Name], problem.Recommended);
                            break;
                        default:
                            SetDimensionStyle(database, database.DimStyleTable[problem.Name], problem.Recommended);
                            styles.Add(problem.Name);
                            break;
                    }
                }

                if (styles.Count > 0)
                {
                    CadEditRecord record = planned[due.FindIndex(p => p.Kind == CadDwsKind.DimensionStyle)];
                    DrawStyled(s, styles, record);
                }
            });
            return result.Succeeded ? due : new List<CadDwsProblem>();
        }

        // The current style's variables given to the header, and the dimensions of the styles written drawn anew.
        private static void DrawStyled(CadEditScope scope, IReadOnlyList<string> styles, CadEditRecord record)
        {
            DxfDatabase database = scope.Database;
            string current = CadDimStyleEditor.Current(database);
            var dimensions = new List<DxfDimension>();
            var reading = new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>();

            foreach (string style in styles)
            {
                if (CadDimStyleEditor.IsStyleOrChild(current, style))
                {
                    database.Dimstyle = database.DimStyleTable[style].Name;
                    database.SetDimstyleData(database.DimStyleTable[style]);
                }

                dimensions.AddRange(CadDimStyleEditor.Dimensions(scope.Document, style, reading));
            }

            CadCommands.RedrawDimensions(database, dimensions);
            record.Redrawn = CadDimStyleEditor.Redrawn(scope.Document, reading, record.Property, true);
        }

        private static bool IsFile(string file, string named) =>
            Is(file, named) || Is(System.IO.Path.GetFileName(file), System.IO.Path.GetFileName(named));

        /// <summary>
        /// Marks a problem to be ignored, or takes the mark off, as AutoCAD keeps it: in the extension dictionary of the object,
        /// with the user's name. A check leaves a marked problem out unless it is asked to show the ignored ones. One undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="problem">A problem of a check of this drawing.</param>
        /// <param name="ignore">Whether to mark it.</param>
        /// <param name="user">The name kept with the mark.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing, the problem or the name is null.</exception>
        public static CadEditResult Ignore(CadDocument document, CadDwsProblem problem, bool ignore, string user)
        {
            Guard(document);

            if (problem == null)
            {
                throw new ArgumentNullException(nameof(problem));
            }

            if (user == null)
            {
                throw new ArgumentNullException(nameof(user));
            }

            if (Record(document.Database, problem.Kind, problem.Name) == null)
            {
                return CadEditResult.Refuse(
                    KindName(problem.Kind) + " '" + problem.Name + "' is no longer in the drawing."
                );
            }

            CadEditResult result = Write(document, problem, database =>
            {
                DxfSymbolTableRecord record = Record(database, problem.Kind, problem.Name);
                record.CreateExtensionDictionary();
                DxfDBDictionary extension = record.ExtensionDictionary;

                if (!extension.Contains(DictionaryKey))
                {
                    extension.SetAt(DictionaryKey, new DxfDBDictionary());
                }

                var held = (DxfDBDictionary)extension.GetAt(DictionaryKey);

                if (!held.Contains(FlagsKey))
                {
                    held.SetAt(FlagsKey, new DxfXrecord());
                }

                ((DxfXrecord)held.GetAt(FlagsKey)).Data = new[]
                {
                    new DxfTypedValue(90, ignore ? "1" : "0"),
                    new DxfTypedValue(300, ignore ? user : string.Empty),
                    new DxfTypedValue(301, string.Empty),
                };
            });

            if (result.Succeeded)
            {
                problem.IsIgnored = ignore;
                problem.IgnoredBy = ignore ? user : string.Empty;
            }

            return result;
        }
    }
}
