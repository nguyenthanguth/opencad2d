using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D.Dcl
{
    /// <summary>
    /// Reads the text of a DCL file into its resolved definitions (D301-D309): the definitions, <c>@include</c>, and the
    /// predefined tiles of <see cref="DclBase"/>. A definition may name its parent before the parent is defined; the chain of
    /// parents is followed when the file is loaded, so every tile that comes out is a primitive with the attributes merged.
    /// </summary>
    internal static class DclParser
    {
        private const int MaxNestingDepth = 128;
        private const int MaxInheritanceDepth = 128;
        private const int MaxIncludeDepth = 128;
        private const int MaxResolvedTiles = 10000;

        private static readonly string[] Primitives =
        {
            "tile",
            "dialog",
            "cluster",
            "radio_cluster",
            "button",
            "edit_box",
            "list_box",
            "popup_list",
            "toggle",
            "radio_button",
            "text",
            "image",
            "image_button",
            "slider",
            "spacer",
        };

        private static readonly Lazy<IReadOnlyList<DclTile>> Predefined = new Lazy<IReadOnlyList<DclTile>>(() =>
            Translated(
                Load(
                    DclBase.Text,
                    DclBase.Path,
                    null,
                    new[] { DclBase.Path },
                    new Dictionary<string, DclTile>(),
                    Array.Empty<DclTile>(),
                    null,
                    new int[1]
                )
            )
        );

        // The labels of the app's own buttons (OK, Cancel, Help, Info) take their words from the language files, so that the
        // window can show them in its language; get_attr of AutoLISP reads the English. A routine's own labels are its own.
        private static IReadOnlyList<DclTile> Translated(IReadOnlyList<DclTile> tiles)
        {
            foreach (DclTile tile in tiles.SelectMany(t => new[] { t }.Concat(t.Descendants())))
            {
                switch (tile.Get("label"))
                {
                    case "  OK  ":
                        tile.Relabel(CadTexts.Join("  ", CadTexts.Get("ui.dcl.ok"), "  "));
                        break;
                    case "Cancel":
                        tile.Relabel(CadTexts.Get("ui.dcl.cancel"));
                        break;
                    case "&Help":
                        tile.Relabel(CadTexts.Get("ui.dcl.help"));
                        break;
                    case "&Info...":
                        tile.Relabel(CadTexts.Get("ui.dcl.info"));
                        break;
                }
            }

            return tiles;
        }

        /// <summary>Reads a DCL file: its includes, its definitions and the predefined tiles, each resolved to primitives.</summary>
        /// <param name="text">The file's text.</param>
        /// <param name="path">The file's full path, for the messages and the folder includes are looked for in first.</param>
        /// <param name="include">Finds a file an <c>@include</c> names, given the name as written and the including file's
        /// path: its full path and text, or null when it is not found.</param>
        /// <returns>The file's definitions.</returns>
        /// <exception cref="DclException">Thrown for a syntax error, a tile not defined, a predefined tile defined again, an include not found or one that loops.</exception>
        internal static DclFile Parse(
            string text,
            string path,
            Func<string, string, KeyValuePair<string, string>?> include
        )
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            var predefined = new Dictionary<string, DclTile>(StringComparer.Ordinal);

            foreach (DclTile tile in Predefined.Value)
            {
                predefined[tile.Name] = tile;
            }

            IReadOnlyList<DclTile> loaded = Load(
                text,
                path,
                include,
                new[] { path },
                predefined,
                Array.Empty<DclTile>(),
                null,
                new int[1]
            );

            // The predefined tiles first, then the included files' and the file's own; none of those may share a predefined name.
            return new DclFile(path, Predefined.Value.Select(tile => tile.Copy()).Concat(loaded));
        }

        /// <summary>
        /// Reads one file and what it includes. Gives the included definitions and then the file's own, each resolved against
        /// the file's own definitions, the included ones, the predefined ones and the primitives, in that order.
        /// </summary>
        private static IReadOnlyList<DclTile> Load(
            string text,
            string path,
            Func<string, string, KeyValuePair<string, string>?> include,
            IReadOnlyList<string> chain,
            IReadOnlyDictionary<string, DclTile> predefined,
            IReadOnlyList<DclTile> priorIncluded,
            Resolver parentScope,
            int[] tileCount
        )
        {
            var reader = new Reader(new DclLexer(text, path), path);
            var definitions = new List<RawTile>();
            var seenInFile = new Dictionary<string, RawTile>(StringComparer.Ordinal);
            var included = new List<DclTile>();

            while (true)
            {
                DclToken token = reader.Take();

                if (token.Kind == DclTokenKind.End)
                {
                    break;
                }

                if (token.Kind == DclTokenKind.At)
                {
                    DclToken word = reader.Expect(DclTokenKind.Name);

                    if (!string.Equals(word.Text, "include", StringComparison.Ordinal))
                    {
                        throw reader.Error("@" + word.Raw, token.Line);
                    }

                    DclToken name = reader.Expect(DclTokenKind.String);
                    reader.ConsumeOptionalSemicolon();
                    List<DclTile> includedSoFar = priorIncluded.Concat(included).ToList();
                    Resolver scopeBeforeInclude =
                        definitions.Count > 0
                            ? new Resolver(
                                new List<RawTile>(definitions),
                                includedSoFar,
                                parentScope,
                                predefined,
                                tileCount
                            )
                            : parentScope;
                    included.AddRange(
                        Include(
                            name.Text,
                            token.Line,
                            path,
                            include,
                            chain,
                            predefined,
                            includedSoFar,
                            scopeBeforeInclude,
                            tileCount
                        )
                    );
                }
                else if (token.Kind == DclTokenKind.Name)
                {
                    reader.Expect(DclTokenKind.Colon);
                    DclToken parent = reader.Expect(DclTokenKind.Name);

                    // A file may not define a predefined or primitive name again (AutoCAD: "warning: redefining object.").
                    if (predefined.ContainsKey(token.Text) || Array.IndexOf(Primitives, token.Text) >= 0)
                    {
                        throw new DclException(
                            path,
                            token.Line,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                CadTexts.Get("cmd.dcl-parser.warning-redefining-object-symbol"),
                                token.Text
                            ),
                            token.Text
                        );
                    }

                    var raw = new RawTile(token.Text, parent.Text, path, token.Line);
                    reader.ReadBody(raw, 0);

                    if (seenInFile.TryGetValue(raw.Name, out RawTile previous))
                    {
                        raw.Shadowed = previous;
                    }

                    seenInFile[raw.Name] = raw;
                    definitions.Add(raw);
                }
                else
                {
                    throw reader.Error(token);
                }
            }

            return new Resolver(
                definitions,
                priorIncluded.Concat(included),
                parentScope,
                predefined,
                tileCount
            ).ResolveAll(included);
        }

        private static IEnumerable<DclTile> Include(
            string name,
            int line,
            string path,
            Func<string, string, KeyValuePair<string, string>?> include,
            IReadOnlyList<string> chain,
            IReadOnlyDictionary<string, DclTile> predefined,
            IReadOnlyList<DclTile> priorIncluded,
            Resolver parentScope,
            int[] tileCount
        )
        {
            // The predefined set is in every file: including it adds nothing.
            if (
                string.Equals(name, "base", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "base.dcl", StringComparison.OrdinalIgnoreCase)
            )
            {
                return Enumerable.Empty<DclTile>();
            }

            if (chain.Count > MaxIncludeDepth)
            {
                throw new DclException(path, line, CadTexts.Get("cmd.dcl-parser.include-nesting-is-too-deep"));
            }

            KeyValuePair<string, string>? found = include?.Invoke(name, path);

            if (found == null)
            {
                throw new DclException(
                    path,
                    line,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        CadTexts.Get("cmd.dcl-parser.include-file-not-found"),
                        name
                    )
                );
            }

            string foundPath = found.Value.Key;

            if (chain.Any(visited => string.Equals(visited, foundPath, StringComparison.OrdinalIgnoreCase)))
            {
                throw new DclException(
                    path,
                    line,
                    string.Format(CultureInfo.InvariantCulture, CadTexts.Get("cmd.dcl-parser.include-of-loops"), name)
                );
            }

            return Load(
                found.Value.Value,
                foundPath,
                include,
                chain.Concat(new[] { foundPath }).ToArray(),
                predefined,
                priorIncluded,
                parentScope,
                tileCount
            );
        }

        /// <summary>A definition or an inner tile as written, before its parent is looked up.</summary>
        private sealed class RawTile
        {
            internal RawTile(string name, string parent, string file, int line)
            {
                Name = name;
                Parent = parent;
                File = file;
                Line = line;
            }

            internal string Name { get; }
            internal string Parent { get; }
            internal string File { get; }
            internal int Line { get; }
            internal RawTile Shadowed { get; set; }
            internal List<DclAttribute> Attributes { get; } = new List<DclAttribute>();
            internal List<RawTile> Children { get; } = new List<RawTile>();
        }

        /// <summary>Reads tokens with one token of look-ahead and the grammar of a tile's body.</summary>
        private sealed class Reader
        {
            private readonly DclLexer _lexer;
            private readonly string _path;
            private DclToken? _peeked;

            internal Reader(DclLexer lexer, string path)
            {
                _lexer = lexer;
                _path = path;
            }

            internal DclToken Take()
            {
                if (_peeked.HasValue)
                {
                    DclToken peeked = _peeked.Value;
                    _peeked = null;
                    return peeked;
                }

                return _lexer.Next();
            }

            internal DclToken Expect(DclTokenKind kind)
            {
                DclToken token = Take();

                if (token.Kind != kind)
                {
                    throw Error(token);
                }

                return token;
            }

            /// <summary>
            /// Reads the <c>;</c> that ends an entry. A tile or a closing brace where it should be is a missing semicolon, on the
            /// line of that token (AutoCAD gives no symbol for it); any other token is a syntax error at that token.
            /// </summary>
            internal void ExpectSemicolon()
            {
                DclToken token = Take();

                if (token.Kind == DclTokenKind.Colon || token.Kind == DclTokenKind.CloseBrace)
                {
                    throw DclException.MissingSemicolon(_path, token.Line);
                }

                if (token.Kind != DclTokenKind.Semicolon)
                {
                    throw Error(token);
                }
            }

            internal DclException Error(DclToken token) => Error(token.Raw, token.Line);

            internal DclException Error(string symbol, int line) => DclException.SyntaxError(_path, line, symbol);

            internal void ConsumeOptionalSemicolon()
            {
                DclToken next = Take();

                if (next.Kind != DclTokenKind.Semicolon)
                {
                    _peeked = next;
                }
            }

            /// <summary>Reads <c>{ entry* }</c> and the optional <c>;</c> after it into a tile.</summary>
            internal void ReadBody(RawTile tile, int depth)
            {
                if (depth > MaxNestingDepth)
                {
                    throw new DclException(_path, tile.Line, CadTexts.Get("cmd.dcl-parser.dialog-nesting-is-too-deep"));
                }

                Expect(DclTokenKind.OpenBrace);

                while (true)
                {
                    DclToken token = Take();

                    if (token.Kind == DclTokenKind.CloseBrace)
                    {
                        break;
                    }

                    if (token.Kind == DclTokenKind.Colon)
                    {
                        DclToken parent = Expect(DclTokenKind.Name);
                        var inner = new RawTile(parent.Text, parent.Text, _path, token.Line);
                        ReadBody(inner, depth + 1);
                        tile.Children.Add(inner);
                    }
                    else if (token.Kind == DclTokenKind.Name)
                    {
                        DclToken next = Take();

                        if (next.Kind == DclTokenKind.Equals)
                        {
                            DclToken value = Take();
                            DclValueKind kind;

                            switch (value.Kind)
                            {
                                case DclTokenKind.String:
                                    kind = DclValueKind.String;
                                    break;
                                case DclTokenKind.Integer:
                                    kind = DclValueKind.Integer;
                                    break;
                                case DclTokenKind.Real:
                                    kind = DclValueKind.Real;
                                    break;
                                case DclTokenKind.Name:
                                    kind = DclValueKind.Name;
                                    break;
                                default:
                                    throw Error(value);
                            }

                            ExpectSemicolon();
                            tile.Attributes.Add(new DclAttribute(token.Text, kind, value.Text, token.Line));
                        }
                        else if (next.Kind == DclTokenKind.Semicolon)
                        {
                            tile.Children.Add(new RawTile(token.Text, token.Text, _path, token.Line));
                        }
                        else if (next.Kind == DclTokenKind.Colon || next.Kind == DclTokenKind.CloseBrace)
                        {
                            throw DclException.MissingSemicolon(_path, next.Line);
                        }
                        else
                        {
                            throw Error(next);
                        }
                    }
                    else
                    {
                        throw Error(token);
                    }
                }

                // A ";" after the closing brace is optional.
                ConsumeOptionalSemicolon();
            }
        }

        /// <summary>Follows each definition's chain of parents down to a primitive, once.</summary>
        private sealed class Resolver
        {
            private readonly List<RawTile> _definitions;
            private readonly Dictionary<string, RawTile> _own = new Dictionary<string, RawTile>(StringComparer.Ordinal);
            private readonly Resolver _parentScope;
            private readonly Dictionary<string, DclTile> _outer = new Dictionary<string, DclTile>(
                StringComparer.Ordinal
            );
            private readonly Dictionary<RawTile, DclTile> _done = new Dictionary<RawTile, DclTile>();
            private readonly HashSet<RawTile> _busy = new HashSet<RawTile>();
            private readonly int[] _tileCount;

            internal Resolver(
                List<RawTile> definitions,
                IEnumerable<DclTile> included,
                Resolver parentScope,
                IReadOnlyDictionary<string, DclTile> predefined,
                int[] tileCount
            )
            {
                _definitions = definitions;
                _parentScope = parentScope;
                _tileCount = tileCount;

                foreach (RawTile definition in definitions)
                {
                    _own[definition.Name] = definition;
                }

                // Of two definitions with one name the later wins: the predefined first, then the included, in order.
                foreach (KeyValuePair<string, DclTile> pair in predefined)
                {
                    _outer[pair.Key] = pair.Value;
                }

                foreach (DclTile tile in included)
                {
                    _outer[tile.Name] = tile;
                }
            }

            /// <summary>Gives <paramref name="included"/> and then every definition of the file, resolved, in order.</summary>
            internal IReadOnlyList<DclTile> ResolveAll(IEnumerable<DclTile> included)
            {
                var all = new List<DclTile>(included);

                foreach (RawTile definition in _definitions)
                {
                    all.Add(ResolveDefinition(definition, 0));
                }

                return all;
            }

            private bool HasInScope(string name) =>
                _own.ContainsKey(name) || (_parentScope != null && _parentScope.HasInScope(name));

            private bool TryResolveInScope(string name, int depth, out DclTile resolved)
            {
                if (_own.TryGetValue(name, out RawTile raw))
                {
                    resolved = ResolveDefinition(raw, depth);
                    return true;
                }

                if (_parentScope != null)
                {
                    return _parentScope.TryResolveInScope(name, depth, out resolved);
                }

                resolved = null;
                return false;
            }

            private void CountTile(string file, int line)
            {
                if (++_tileCount[0] > MaxResolvedTiles)
                {
                    throw new DclException(file, line, CadTexts.Get("cmd.dcl-parser.dialog-has-too-many-tiles"));
                }
            }

            private DclTile ResolveDefinition(RawTile raw, int depth)
            {
                if (depth > MaxInheritanceDepth)
                {
                    throw new DclException(
                        raw.File,
                        raw.Line,
                        CadTexts.Get("cmd.dcl-parser.tile-inheritance-is-too-deep")
                    );
                }

                if (_done.TryGetValue(raw, out DclTile done))
                {
                    if (depth + done.InheritanceDepth > MaxInheritanceDepth)
                    {
                        throw new DclException(
                            raw.File,
                            raw.Line,
                            CadTexts.Get("cmd.dcl-parser.tile-inheritance-is-too-deep")
                        );
                    }

                    return done;
                }

                if (!_busy.Add(raw))
                {
                    // The chain of parents (or a tile inside the definition) comes back to the definition itself.
                    throw new DclException(
                        raw.File,
                        raw.Line,
                        string.Format(CultureInfo.InvariantCulture, CadTexts.Get("cmd.dcl-parser.tile-loops"), raw.Name)
                    );
                }

                DclTile resolved = ResolveTile(raw, depth, isDefinitionRoot: true);
                _busy.Remove(raw);
                _done[raw] = resolved;
                return resolved;
            }

            private DclTile ResolveTile(RawTile raw, int depth, bool isDefinitionRoot)
            {
                if (depth > MaxInheritanceDepth + MaxNestingDepth)
                {
                    throw new DclException(
                        raw.File,
                        raw.Line,
                        CadTexts.Get("cmd.dcl-parser.dialog-nesting-is-too-deep")
                    );
                }

                CountTile(raw.File, raw.Line);

                string kind;
                IEnumerable<DclAttribute> attributes;
                IEnumerable<DclTile> children;
                int parentInheritanceDepth = 0;

                RawTile ownParent = null;
                bool hasOwn = _own.TryGetValue(raw.Parent, out ownParent);

                if (isDefinitionRoot && hasOwn && string.Equals(raw.Name, raw.Parent, StringComparison.Ordinal))
                {
                    if (raw.Shadowed != null)
                    {
                        ownParent = raw.Shadowed;
                    }
                    else if (
                        _outer.ContainsKey(raw.Parent) || (_parentScope != null && _parentScope.HasInScope(raw.Parent))
                    )
                    {
                        hasOwn = false;
                    }
                }

                if (hasOwn)
                {
                    DclTile parent = ResolveDefinition(ownParent, depth + 1);
                    kind = parent.Kind;
                    attributes = parent.Attributes.Values;
                    children = parent.Children.Select(child => child.Copy(() => CountTile(raw.File, raw.Line)));
                    parentInheritanceDepth = parent.InheritanceDepth;
                }
                else if (_outer.TryGetValue(raw.Parent, out DclTile outerParent))
                {
                    kind = outerParent.Kind;
                    attributes = outerParent.Attributes.Values;
                    children = outerParent.Children.Select(child => child.Copy(() => CountTile(raw.File, raw.Line)));
                    parentInheritanceDepth = outerParent.InheritanceDepth;
                }
                else if (
                    _parentScope != null
                    && _parentScope.TryResolveInScope(raw.Parent, depth + 1, out DclTile priorParent)
                )
                {
                    kind = priorParent.Kind;
                    attributes = priorParent.Attributes.Values;
                    children = priorParent.Children.Select(child => child.Copy(() => CountTile(raw.File, raw.Line)));
                    parentInheritanceDepth = priorParent.InheritanceDepth;
                }
                else if (Array.IndexOf(Primitives, raw.Parent) >= 0)
                {
                    kind = raw.Parent;
                    attributes = Enumerable.Empty<DclAttribute>();
                    children = Enumerable.Empty<DclTile>();
                }
                else
                {
                    throw new DclException(
                        raw.File,
                        raw.Line,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            CadTexts.Get("cmd.dcl-parser.tile-is-not-defined"),
                            raw.Parent
                        ),
                        semantic: true
                    );
                }

                int inheritanceDepth = isDefinitionRoot ? parentInheritanceDepth + 1 : 0;

                if (inheritanceDepth > MaxInheritanceDepth)
                {
                    throw new DclException(
                        raw.File,
                        raw.Line,
                        CadTexts.Get("cmd.dcl-parser.tile-inheritance-is-too-deep")
                    );
                }

                // The parent's attributes first and the tile's own over them; the parent's children first, then its own.
                var tile = new DclTile(
                    kind,
                    raw.Name,
                    attributes.ToList().Concat(raw.Attributes),
                    children.ToList().Concat(raw.Children.Select(child => ResolveTile(child, depth + 1, false))),
                    raw.File,
                    raw.Line
                )
                {
                    InheritanceDepth = inheritanceDepth,
                };
                return tile;
            }
        }
    }
}
