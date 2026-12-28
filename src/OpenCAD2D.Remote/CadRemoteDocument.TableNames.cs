using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>The names of the linetypes, text styles and dimension styles of the drawing, given to the objects read from it on demand.</summary>
    public sealed partial class CadRemoteDocument
    {
        private readonly object _namesGate = new object();

        // The names the app's drawing had when they were asked for, by the table (0 linetypes, 1 text styles, 2 dimension styles):
        // each letters of either case alike, to the app's own spelling. Null until a name is set on an object read; kept when
        // this client changes the drawing, but then no longer fresh, which a commit of an object that took a name checks.
        private Dictionary<string, string>[] _names;
        private bool _namesFresh;

        /// <summary>The names a small drawing has been given a record of by <see cref="ResolveNames"/>, by table.</summary>
        private sealed class ResolvedNames
        {
            public readonly HashSet<string>[] Added =
            {
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            };
        }

        /// <summary>
        /// Makes the small drawing objects were read from give a record to the first linetype, text style or dimension style set
        /// by name on one of them that the app's drawing has and the small drawing has not, so that <c>line.Linetype = "DASHED"</c>
        /// is not refused on an object that does not use DASHED, as the library refuses a name its own drawing has no record of.
        /// The record is the name alone, in the app's own spelling: what the object uses keeps its own, and the app keeps its own
        /// record when the object is written back. Nothing is added or asked for until a name is set, so a read costs what it did
        /// without. The names are asked for (<see cref="RemoteOps.TableNames"/>) when the first is set, held until a name is set
        /// that is not among them, and asked again for it, so a style added in the app since is found. A name that is not the
        /// app's is refused as the library refuses it. An app that does not announce <c>tableNames</c> (an older one) gives none.
        /// The names a read object was given are told to <see cref="CopyLocked"/>, which asks again before a commit takes one in.
        /// </summary>
        private ResolvedNames ResolveNames(DxfDatabase source)
        {
            if (!_app.Features.Contains("tableNames"))
            {
                return null;
            }

            var resolved = new ResolvedNames();
            source.MissingNameResolver = (table, name) => AddKnownName(table, name, resolved);
            return resolved;
        }

        private bool AddKnownName(DxfSymbolTable table, string name, ResolvedNames resolved)
        {
            int kind =
                table is DxfLinetypeTable ? 0
                : table is DxfTextStyleTable ? 1
                : table is DxfDimStyleTable ? 2
                : -1;
            string known = kind < 0 ? null : SpellingOf(kind, name.Trim(), false);

            if (known == null)
            {
                return false;
            }

            DxfSymbolTableRecord record =
                kind == 0 ? new DxfLinetypeTableRecord()
                : kind == 1 ? new DxfTextStyleTableRecord()
                : (DxfSymbolTableRecord)new DxfDimStyleTableRecord();
            AddNamed(table, record, known);

            resolved.Added[kind].Add(known);
            return true;
        }

        /// <summary>
        /// Adds a record of the name alone to a table of a small drawing. A name of the app's drawing with a |, as x|zl, is no
        /// name of a new record, which the library refuses, but one a record is renamed to.
        /// </summary>
        internal static void AddNamed(DxfSymbolTable table, DxfSymbolTableRecord record, string name)
        {
            bool bar = name.IndexOf('|') >= 0;
            record.Name = bar ? "BAR-" + Guid.NewGuid().ToString("N") : name;
            table.Add(record);

            if (bar)
            {
                record.Name = name;
            }
        }

        /// <summary>
        /// Gets the app's spelling of a name of a table. A name among those held is the app's, unless <paramref name="current"/>
        /// asks for names asked of the app since this client last changed the drawing; one that is not is asked for again.
        /// </summary>
        private string SpellingOf(int kind, string name, bool current)
        {
            lock (_namesGate)
            {
                if (_names != null && (!current || _namesFresh))
                {
                    if (_names[kind].TryGetValue(name, out string held))
                    {
                        return held;
                    }

                    if (current)
                    {
                        return null;
                    }
                }
            }

            JsonObject asked = Ask(RemoteOps.TableNames);
            Dictionary<string, string>[] names =
            {
                NamesOf(asked.GetArray("linetypes")),
                NamesOf(asked.GetArray("textStyles")),
                NamesOf(asked.GetArray("dimStyles")),
            };

            lock (_namesGate)
            {
                _names = names;
                _namesFresh = true;
            }

            return names[kind].TryGetValue(name, out string spelling) ? spelling : null;
        }

        private static Dictionary<string, string> NamesOf(JsonArray array)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (object item in array)
            {
                if (item is string name && !names.ContainsKey(name))
                {
                    names[name] = name;
                }
            }

            return names;
        }

        /// <summary>
        /// Refuses an object read from the app that was given a record of a name by <see cref="ResolveNames"/> which the app's
        /// drawing no longer has, as the library refuses a name its drawing has not: a record of the name alone would be made in
        /// the app where it has none. The names are asked for again, once until this client next changes the drawing.
        /// </summary>
        private void VerifyResolved(DxfEntity entity, ResolvedNames resolved)
        {
            if (resolved == null)
            {
                return;
            }

            Verify(resolved, 0, "linetype", entity.Linetype);

            if (entity is DxfDBText single)
            {
                Verify(resolved, 1, "text style", single.TextStyleName);
            }
            else if (entity is DxfMText multi)
            {
                Verify(resolved, 1, "text style", multi.TextStyleName);
            }
            else if (entity is DxfDimension dimension)
            {
                Verify(resolved, 2, "dimension style", dimension.DimensionStyleName);
            }
            else if (entity is DxfLeader leader)
            {
                Verify(resolved, 2, "dimension style", leader.DimensionStyleName);
            }
            else if (entity is DxfTolerance tolerance)
            {
                Verify(resolved, 2, "dimension style", tolerance.DimensionStyleName);
            }
        }

        private void Verify(ResolvedNames resolved, int kind, string what, string name)
        {
            if (
                !string.IsNullOrEmpty(name)
                && resolved.Added[kind].Contains(name)
                && SpellingOf(kind, name, true) == null
            )
            {
                throw new ArgumentException(
                    "The drawing has no " + what + " named " + name + " now: it was set on the object when it had one."
                );
            }
        }
    }
}
