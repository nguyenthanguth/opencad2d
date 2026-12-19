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

        // The names the app's drawing had when they were asked for: linetypes, text styles and dimension styles, letters of
        // either case alike; null until a name is set on an object read, and again after anything this client does to the drawing.
        private HashSet<string>[] _names;

        /// <summary>
        /// Makes the small drawing objects were read from give a record to the first linetype, text style or dimension style set
        /// by name on one of them that the app's drawing has and the small drawing has not, so that <c>line.Linetype = "DASHED"</c>
        /// is not refused on an object that does not use DASHED, as the library refuses a name its own drawing has no record of.
        /// The record is the name alone: what the object uses keeps its own, and the app keeps its own record when the object is
        /// written back. Nothing is added or asked for until a name is set, so a read costs what it did without. The names are
        /// asked for (<see cref="RemoteOps.TableNames"/>) when the first is set, held until the drawing is changed from here, and
        /// asked again for a name not among them, so a style added in the app since is found. A name that is not the app's is
        /// refused as the library refuses it. An app that does not announce <c>tableNames</c> (an older one) gives none.
        /// </summary>
        private void ResolveNames(DxfDatabase source)
        {
            if (_app.Features.Contains("tableNames"))
            {
                source.MissingNameResolver = AddKnownName;
            }
        }

        private bool AddKnownName(DxfSymbolTable table, string name)
        {
            string plain = name.Trim();
            int kind =
                table is DxfLinetypeTable ? 0
                : table is DxfTextStyleTable ? 1
                : table is DxfDimStyleTable ? 2
                : -1;

            if (kind < 0 || !HasName(kind, plain))
            {
                return false;
            }

            if (kind == 0)
            {
                table.Add(new DxfLinetypeTableRecord { Name = plain });
            }
            else if (kind == 1)
            {
                table.Add(new DxfTextStyleTableRecord { Name = plain });
            }
            else
            {
                table.Add(new DxfDimStyleTableRecord { Name = plain });
            }

            return true;
        }

        private bool HasName(int kind, string name)
        {
            lock (_namesGate)
            {
                if (_names != null && _names[kind].Contains(name))
                {
                    return true;
                }
            }

            JsonObject asked = Ask(RemoteOps.TableNames);
            var names = new[]
            {
                NamesOf(asked.GetArray("linetypes")),
                NamesOf(asked.GetArray("textStyles")),
                NamesOf(asked.GetArray("dimStyles")),
            };

            lock (_namesGate)
            {
                _names = names;
            }

            return names[kind].Contains(name);
        }

        private static HashSet<string> NamesOf(JsonArray array)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (object item in array)
            {
                if (item is string name)
                {
                    names.Add(name);
                }
            }

            return names;
        }
    }
}
