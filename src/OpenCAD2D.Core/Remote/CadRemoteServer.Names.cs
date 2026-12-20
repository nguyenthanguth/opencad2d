using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>The layers, linetypes, text styles, dimension styles and blocks that a copy into the drawing brings with the objects it copies.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>
        /// The names of the records of the five tables a copy of objects brings records to: layers, linetypes, text styles,
        /// dimension styles and blocks. Taken before a copy, so that what the copy brought is known after it: the records the
        /// commit names, and the layers, linetypes, styles and blocks the objects copied name, which the copy brings without a word.
        /// </summary>
        private sealed class BroughtNames
        {
            private readonly HashSet<string> _layers;
            private readonly HashSet<string> _linetypes;
            private readonly HashSet<string> _textStyles;
            private readonly HashSet<string> _dimStyles;
            private readonly HashSet<string> _blocks;

            private BroughtNames(DxfDatabase database)
            {
                _layers = Names(database.LayerTable.Cast<DxfSymbolTableRecord>());
                _linetypes = Names(database.LinetypeTable.Cast<DxfSymbolTableRecord>());
                _textStyles = Names(database.TextStyleTable.Cast<DxfSymbolTableRecord>());
                _dimStyles = Names(database.DimStyleTable.Cast<DxfSymbolTableRecord>());
                _blocks = Names(database.BlockTable.Cast<DxfSymbolTableRecord>());
            }

            /// <summary>The names of the five tables of a drawing now.</summary>
            internal static BroughtNames Of(DxfDatabase database) => new BroughtNames(database);

            private static HashSet<string> Names(IEnumerable<DxfSymbolTableRecord> records) =>
                new HashSet<string>(records.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);

            private static List<string> Brought(IEnumerable<DxfSymbolTableRecord> now, HashSet<string> before) =>
                now.Select(r => r.Name)
                    .Where(n => !string.IsNullOrEmpty(n) && !before.Contains(n))
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => n, StringComparer.Ordinal)
                    .ToList();

            /// <summary>
            /// Tells the edit of each name the drawing has now and had not when these names were taken, as the commands that make
            /// such a record tell it: a layer added; a text style or linetype that no drawing was drawn through, which draws
            /// nothing again, and one that was (an object named it before there was a record), which draws the drawing again; a
            /// block added, which draws nothing again unless an INSERT named it; a dimension style, which only the entities that
            /// read it draw again. The blocks of a dimension's picture and other anonymous ones are named by that object alone,
            /// which the edit tells as added, and are left out.
            /// </summary>
            internal void Record(CadDocument document, CadEditScope scope)
            {
                DxfDatabase database = document.Database;

                foreach (string name in Brought(database.LayerTable.Cast<DxfSymbolTableRecord>(), _layers))
                {
                    scope.Record(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer", null, name)
                        {
                            AddsLayer = true,
                        }
                    );
                }

                foreach (string name in Brought(database.TextStyleTable.Cast<DxfSymbolTableRecord>(), _textStyles))
                {
                    // No entity drawn names a style the drawing had not, unless one was drawn as if it had none.
                    scope.Record(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "New text style", null, name)
                        {
                            ForgetsNames = !document.TextStyleRead(name),
                        }
                    );
                }

                foreach (string name in Brought(database.LinetypeTable.Cast<DxfSymbolTableRecord>(), _linetypes))
                {
                    scope.Record(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "New linetype", null, name)
                        {
                            ForgetsNames = !document.LinetypeRead(name),
                        }
                    );
                }

                foreach (string name in Brought(database.BlockTable.Cast<DxfSymbolTableRecord>(), _blocks))
                {
                    if (name.StartsWith("*", StringComparison.Ordinal) || database.BlockTable[name].IsAnonymous)
                    {
                        continue;
                    }

                    scope.Record(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "New block", null, name)
                        {
                            AddsBlock = true,
                        }
                    );
                }

                foreach (string name in Brought(database.DimStyleTable.Cast<DxfSymbolTableRecord>(), _dimStyles))
                {
                    // Only a leader or a tolerance that already named the style reads it now.
                    var added = new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "New dimension style",
                        null,
                        name
                    );
                    added.Redrawn = CadDimStyleEditor.ReadersOf(document, name, added.Property);
                    scope.Record(added);
                }
            }
        }
    }
}
