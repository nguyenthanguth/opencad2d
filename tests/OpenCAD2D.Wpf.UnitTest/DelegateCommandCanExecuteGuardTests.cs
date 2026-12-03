using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Guard test for UI-01: every <see cref="DelegateCommand"/> in OpenCAD2D.Wpf constructed with a non-null
    /// <c>canExecute</c> predicate must have <see cref="DelegateCommand.RaiseCanExecuteChanged()"/> called for it inside its
    /// own type, unless its predicate reads only state fixed at construction (listed below with a reason).
    /// </summary>
    public sealed class DelegateCommandCanExecuteGuardTests
    {
        private static readonly IReadOnlyDictionary<string, string> AllowedUnraised = new Dictionary<string, string>(
            StringComparer.Ordinal
        )
        {
            ["DataLinkManagerViewModel.CreateCommand"] =
                "Reads only CadDataLinks.CanHold(_document); _document is readonly and fixed at construction.",
            ["GlobalSettingsViewModel.OpenDefaultFolderCommand"] =
                "Reads only the parameter DefaultFolderRow.Exists, which is set once at row construction.",
            ["HatchTabViewModel.UseCurrentOriginCommand"] =
                "Reads only IsCreation (_handles == null); _handles is readonly and fixed at construction.",
            ["EditLayerStateRowViewModel.ChooseColorCommand"] =
                "Reads only !layer.IsMissing, fixed when the Edit Layer State dialog opens.",
            ["EditLayerStateRowViewModel.ChooseLinetypeCommand"] =
                "Reads only !layer.IsMissing, fixed when the Edit Layer State dialog opens.",
            ["AuthoringPaletteItemViewModel.Command"] =
                "Reads only the constructor parameter isEnabled, fixed for the lifetime of the item.",
            ["AppMenuItemViewModel.Command"] = "Reads only IsEnabled, a get-only property fixed at construction.",
            ["CadMenuItemViewModel.Command"] =
                "Reads only the constructor parameter isEnabled, fixed for the lifetime of the menu item.",
            ["SelectColorViewModel.ByLayerCommand"] =
                "Reads only OffersByLayerAndByBlock, a get-only property fixed at construction.",
            ["SelectColorViewModel.ByBlockCommand"] =
                "Reads only OffersByLayerAndByBlock, a get-only property fixed at construction.",
            ["TextEditorViewModel.AnnotativeCommand"] =
                "Reads only CanSetAnnotative (Edit.Handle, Edit.IsTableCell, _model.Document), fixed for the editor session.",
            ["TextEditorViewModel.MaskCommand"] = "Reads only !Edit.IsTableCell, fixed for the editor session.",
        };

        private static readonly Regex NewCommandRegex = new Regex(
            @"\bnew\s+DelegateCommand\s*\(",
            RegexOptions.Compiled
        );
        private static readonly Regex AssignRegex = new Regex(
            @"([A-Za-z_]\w*)\s*(?:\?\?=|=|=>)\s*(?:[^;?:]*\?\s*null\s*:\s*)?$",
            RegexOptions.Compiled
        );
        private static readonly Regex TypeDeclRegex = new Regex(
            @"\b(?:class|struct)\s+([A-Za-z_]\w*)\b",
            RegexOptions.Compiled
        );

        [Fact]
        public void EveryDelegateCommandWithCanExecute_IsRaisedInItsType_OrListedAsImmutable()
        {
            string wpfRoot = Source();
            string[] files = Directory
                .GetFiles(wpfRoot, "*.cs", SearchOption.AllDirectories)
                .Where(f =>
                    f.IndexOf(
                        Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase
                    ) < 0
                    && f.IndexOf(
                        Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase
                    ) < 0
                )
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToArray();

            var rawByFile = new Dictionary<string, string>(StringComparer.Ordinal);
            var cleanByFile = new Dictionary<string, string>(StringComparer.Ordinal);
            var cleanByType = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);

            foreach (string file in files)
            {
                string raw = File.ReadAllText(file);
                string clean = StripCommentsAndLiterals(raw);
                rawByFile[file] = raw;
                cleanByFile[file] = clean;

                foreach ((string typeName, int start, int length) in TypeBodies(clean))
                {
                    if (!cleanByType.TryGetValue(typeName, out StringBuilder sb))
                    {
                        sb = new StringBuilder();
                        cleanByType[typeName] = sb;
                    }

                    sb.AppendLine(clean.Substring(start, length));
                }
            }

            var typeText = cleanByType.ToDictionary(kv => kv.Key, kv => kv.Value.ToString(), StringComparer.Ordinal);
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var unraised = new List<string>();
            int checkedCount = 0;

            foreach (string file in files)
            {
                string clean = cleanByFile[file];
                string raw = rawByFile[file];

                foreach (Match match in NewCommandRegex.Matches(clean))
                {
                    if (!TryGetCanExecute(clean, match.Index + match.Length, out string canExecute))
                    {
                        continue;
                    }

                    if (canExecute == "null")
                    {
                        continue;
                    }

                    checkedCount++;
                    string ownerType = EnclosingType(clean, match.Index);
                    string commandName = TargetName(clean, match.Index);
                    string key = ownerType + "." + commandName;
                    seenKeys.Add(key);

                    string ownerSource = typeText.TryGetValue(ownerType, out string body) ? body : clean;

                    if (IsRaised(ownerSource, commandName))
                    {
                        continue;
                    }

                    if (AllowedUnraised.ContainsKey(key))
                    {
                        continue;
                    }

                    int line = raw.Substring(0, match.Index).Count(c => c == '\n') + 1;
                    string rel = file.Substring(wpfRoot.Length).TrimStart(Path.DirectorySeparatorChar);
                    unraised.Add($"{rel}:{line} {key} (canExecute: {canExecute})");
                }
            }

            Assert.True(
                checkedCount > 50,
                "Expected at least 50 DelegateCommands with canExecute, saw " + checkedCount
            );
            Assert.True(unraised.Count == 0, "Unraised DelegateCommands:\n" + string.Join("\n", unraised));

            List<string> staleExceptions = AllowedUnraised
                .Keys.Where(k => !seenKeys.Contains(k))
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();
            Assert.True(
                staleExceptions.Count == 0,
                "Stale AllowedUnraised entries:\n" + string.Join("\n", staleExceptions)
            );
        }

        private static bool IsRaised(string ownerSource, string commandName)
        {
            if (commandName == "<inline>")
            {
                return false;
            }

            string namePattern = Regex.Escape(commandName);
            var patterns = new List<string>
            {
                $@"\b{namePattern}\s*\??\.\s*RaiseCanExecuteChanged\s*\(",
                $@"\(\s*\(\s*DelegateCommand\s*\)\s*{namePattern}\s*\)\s*\??\.\s*RaiseCanExecuteChanged\s*\(",
                $@"\(\s*{namePattern}\s+as\s+DelegateCommand\s*\)\s*\??\.\s*RaiseCanExecuteChanged\s*\(",
                $@"DelegateCommand\s*\.\s*RaiseCanExecuteChanged\s*\([^;]*\b{namePattern}\b",
            };

            if (commandName.StartsWith("_", StringComparison.Ordinal) && commandName.Length > 1)
            {
                string prop = char.ToUpperInvariant(commandName[1]) + commandName.Substring(2);
                string propPat = Regex.Escape(prop);
                patterns.Add($@"\b{propPat}\s*\??\.\s*RaiseCanExecuteChanged\s*\(");
                patterns.Add($@"DelegateCommand\s*\.\s*RaiseCanExecuteChanged\s*\([^;]*\b{propPat}\b");
            }
            else if (char.IsUpper(commandName[0]))
            {
                string field = "_" + char.ToLowerInvariant(commandName[0]) + commandName.Substring(1);
                string fieldPat = Regex.Escape(field);
                patterns.Add($@"\b{fieldPat}\s*\??\.\s*RaiseCanExecuteChanged\s*\(");
                patterns.Add($@"DelegateCommand\s*\.\s*RaiseCanExecuteChanged\s*\([^;]*\b{fieldPat}\b");
            }

            foreach (string pattern in patterns)
            {
                if (Regex.IsMatch(ownerSource, pattern))
                {
                    return true;
                }
            }

            var arrayLoop = new Regex(
                @"new\s*(?:(?:ICommand|DelegateCommand)\s*)?\[\s*\]\s*\{(?<items>[^}]*)\}[^{]*\{[^}]*RaiseCanExecuteChanged\s*\(",
                RegexOptions.Singleline
            );

            foreach (Match m in arrayLoop.Matches(ownerSource))
            {
                if (Regex.IsMatch(m.Groups["items"].Value, $@"\b{namePattern}\b"))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<(string TypeName, int Start, int Length)> TypeBodies(string clean)
        {
            foreach (Match m in TypeDeclRegex.Matches(clean))
            {
                int brace = clean.IndexOf('{', m.Index);

                if (brace < 0)
                {
                    continue;
                }

                int semi = clean.IndexOf(';', m.Index);

                if (semi >= 0 && semi < brace)
                {
                    continue;
                }

                int depth = 1;
                int i = brace + 1;

                while (i < clean.Length && depth > 0)
                {
                    if (clean[i] == '{')
                    {
                        depth++;
                    }
                    else if (clean[i] == '}')
                    {
                        depth--;
                    }

                    i++;
                }

                yield return (m.Groups[1].Value, brace, i - brace);
            }
        }

        private static bool TryGetCanExecute(string clean, int openParenEnd, out string canExecute)
        {
            int i = openParenEnd;
            int depth = 1;
            int firstComma = -1;

            while (i < clean.Length && depth > 0)
            {
                char c = clean[i];

                if (c == '(' || c == '[' || c == '{')
                {
                    depth++;
                }
                else if (c == ')' || c == ']' || c == '}')
                {
                    depth--;

                    if (depth == 0)
                    {
                        break;
                    }
                }
                else if (c == ',' && depth == 1 && firstComma < 0)
                {
                    firstComma = i;
                }

                i++;
            }

            if (firstComma < 0)
            {
                canExecute = null;
                return false;
            }

            canExecute = Regex.Replace(clean.Substring(firstComma + 1, i - firstComma - 1), @"\s+", " ").Trim();
            return true;
        }

        private static string TargetName(string clean, int index)
        {
            int start = Math.Max(0, index - 120);
            string before = clean.Substring(start, index - start);
            Match m = AssignRegex.Match(before);
            return m.Success ? m.Groups[1].Value : "<inline>";
        }

        private static string EnclosingType(string clean, int index)
        {
            var stack = new Stack<(string Name, int Depth)>();
            int depth = 0;
            int pos = 0;

            foreach (Match m in TypeDeclRegex.Matches(clean))
            {
                if (m.Index > index)
                {
                    break;
                }

                while (pos < m.Index)
                {
                    if (clean[pos] == '{')
                    {
                        depth++;
                    }
                    else if (clean[pos] == '}')
                    {
                        depth--;

                        while (stack.Count > 0 && stack.Peek().Depth > depth)
                        {
                            stack.Pop();
                        }
                    }

                    pos++;
                }

                int brace = clean.IndexOf('{', m.Index);

                if (brace >= 0 && brace < index)
                {
                    stack.Push((m.Groups[1].Value, depth + 1));
                }
            }

            while (pos < index)
            {
                if (clean[pos] == '{')
                {
                    depth++;
                }
                else if (clean[pos] == '}')
                {
                    depth--;

                    while (stack.Count > 0 && stack.Peek().Depth > depth)
                    {
                        stack.Pop();
                    }
                }

                pos++;
            }

            return stack.Count > 0 ? stack.Peek().Name : "<unknown>";
        }

        private static string StripCommentsAndLiterals(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            int i = 0;

            while (i < raw.Length)
            {
                char c = raw[i];
                char next = i + 1 < raw.Length ? raw[i + 1] : '\0';

                if (c == '/' && next == '/')
                {
                    sb.Append("  ");
                    i += 2;

                    while (i < raw.Length && raw[i] != '\n')
                    {
                        sb.Append(' ');
                        i++;
                    }

                    continue;
                }

                if (c == '/' && next == '*')
                {
                    sb.Append("  ");
                    i += 2;

                    while (i < raw.Length)
                    {
                        if (raw[i] == '*' && i + 1 < raw.Length && raw[i + 1] == '/')
                        {
                            sb.Append("  ");
                            i += 2;
                            break;
                        }

                        sb.Append(raw[i] == '\n' ? '\n' : ' ');
                        i++;
                    }

                    continue;
                }

                if (c == '@' && next == '"')
                {
                    sb.Append("  ");
                    i += 2;

                    while (i < raw.Length)
                    {
                        if (raw[i] == '"' && i + 1 < raw.Length && raw[i + 1] == '"')
                        {
                            sb.Append("  ");
                            i += 2;
                            continue;
                        }

                        char ch = raw[i];
                        sb.Append(ch == '\n' ? '\n' : ' ');
                        i++;

                        if (ch == '"')
                        {
                            break;
                        }
                    }

                    continue;
                }

                if (c == '"')
                {
                    sb.Append(' ');
                    i++;

                    while (i < raw.Length)
                    {
                        if (raw[i] == '\\' && i + 1 < raw.Length)
                        {
                            sb.Append("  ");
                            i += 2;
                            continue;
                        }

                        char ch = raw[i];
                        sb.Append(ch == '\n' ? '\n' : ' ');
                        i++;

                        if (ch == '"')
                        {
                            break;
                        }
                    }

                    continue;
                }

                if (c == '\'')
                {
                    sb.Append(' ');
                    i++;

                    while (i < raw.Length)
                    {
                        if (raw[i] == '\\' && i + 1 < raw.Length)
                        {
                            sb.Append("  ");
                            i += 2;
                            continue;
                        }

                        char ch = raw[i];
                        sb.Append(ch == '\n' ? '\n' : ' ');
                        i++;

                        if (ch == '\'')
                        {
                            break;
                        }
                    }

                    continue;
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static string Source()
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;

            while (folder != null)
            {
                string candidate = Path.Combine(folder, "src", "OpenCAD2D.Wpf");

                if (File.Exists(Path.Combine(candidate, "Controls", "CadWorkspace.xaml")))
                {
                    return candidate;
                }

                folder = Path.GetDirectoryName(folder);
            }

            throw new DirectoryNotFoundException(
                "src\\OpenCAD2D.Wpf was not found above " + AppDomain.CurrentDomain.BaseDirectory
            );
        }
    }
}
