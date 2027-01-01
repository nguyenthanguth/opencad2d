using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>TCASE, the Express Tools command: the case of the words of texts, attributes and dimensions.</summary>
    internal static partial class CadCommands
    {
        private const string TCaseKey = "tcase.case";

        private static readonly string[] TCaseModes = { "Sentence", "Lower", "Upper", "Title", "toGgle" };

        /// <summary>
        /// TCASE and -TCASE: "Select case [Sentence/Lower/Upper/Title/toGgle] &lt;Upper&gt;:" for the TEXT, MTEXT, attribute
        /// definitions, dimensions and block references with attributes selected. "hELLO wORLD. next" comes out as
        /// "Hello world. Next" in Sentence case and "Hello World. Next" in Title case; codes of MTEXT and of TEXT (%%u) stay.
        /// </summary>
        private static IEnumerable<CadPrompt> TCase(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), IsCased))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            int mode = (int)c.Remembered(TCaseKey, 2.0);
            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.tcase.select-case"), TCaseModes, TCaseModes[mode]);
            mode = Chosen(c, TCaseModes, mode);

            if (mode < 0)
            {
                yield break;
            }

            c.Remember(TCaseKey, mode);
            var planned = new List<CadEditRecord>();
            var changes = new List<Action<CadDocument>>();

            foreach (string handle in c.Selected)
            {
                List<Action<CadDocument>> made = CaseChanges(c.Document.FindEntity(handle), mode);

                if (made.Count > 0)
                {
                    planned.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Contents"));
                    changes.AddRange(made);
                }
            }

            if (planned.Count == 0)
            {
                yield break;
            }

            c.Apply(planned, s =>
            {
                using (new Lisp.LispActiveX.MeasuringScope(s.Document))
                {
                    foreach (Action<CadDocument> change in changes)
                    {
                        change(s.Document);
                    }
                }
            });
        }

        private static bool IsCased(DxfEntity entity) =>
            entity is DxfMText
            || entity is DxfDBText
            || entity is DxfDimension
            || entity is DxfBlockReference insert && insert.AttributeCollection.Count > 0;

        // What writes the new words of one object; empty where none of its words changes.
        private static List<Action<CadDocument>> CaseChanges(DxfEntity entity, int mode)
        {
            var changes = new List<Action<CadDocument>>();

            if (entity is DxfBlockReference insert)
            {
                foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                {
                    if (attribute.IsMTextAttribute)
                    {
                        DxfMText lines = attribute.MTextAttribute;
                        string now = CasedContents(lines.Contents, mode);

                        if (now != lines.Contents)
                        {
                            lines.Contents = now;
                            changes.Add(_ => attribute.MTextAttribute = lines);
                        }
                    }
                    else
                    {
                        AddCasedText(changes, attribute, mode);
                    }
                }
            }
            else if (entity is DxfMText words)
            {
                string now = CasedContents(words.Contents, mode);

                if (now != words.Contents)
                {
                    changes.Add(_ => words.Contents = now);
                }
            }
            else if (entity is DxfDimension dimension)
            {
                string own = dimension.DimensionText ?? string.Empty;
                // \X puts what follows it under the dimension line: each side is words of its own.
                string now = string.Join(
                    "\\X",
                    own.Split(new[] { "\\X" }, StringSplitOptions.None).Select(part => CasedContents(part, mode))
                );

                if (now != own)
                {
                    changes.Add(_ =>
                    {
                        dimension.DimensionText = now;
                        Redraw(dimension);
                    });
                }
            }
            else if (entity is DxfAttributeDefinition definition)
            {
                if (definition.IsMTextAttributeDefinition)
                {
                    DxfMText lines = definition.MTextAttributeDefinition;
                    string now = CasedContents(lines.Contents, mode);

                    if (now != lines.Contents)
                    {
                        lines.Contents = now;
                        changes.Add(_ => definition.MTextAttributeDefinition = lines);
                    }
                }
                else
                {
                    AddCasedText(changes, definition, mode);
                }

                string prompt = CasedText(definition.Prompt ?? string.Empty, mode);

                if (prompt != (definition.Prompt ?? string.Empty))
                {
                    changes.Add(_ => definition.Prompt = prompt);
                }
            }
            else if (entity is DxfDBText text)
            {
                AddCasedText(changes, text, mode);
            }

            return changes;
        }

        private static void AddCasedText(List<Action<CadDocument>> changes, DxfDBText text, int mode)
        {
            string now = CasedText(text.TextString, mode);

            if (now != text.TextString)
            {
                changes.Add(document =>
                {
                    text.TextString = now;
                    RealignMade(document, text);
                });
            }
        }

        // The words of a TEXT in another case, its %% codes (%%u, %%c, %%nnn) left as they are and not counted as letters.
        private static string CasedText(string text, int mode)
        {
            var letters = new List<(int Start, int Length, char Letter)>();

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '%' && i + 2 < text.Length && text[i + 1] == '%')
                {
                    int end = i + 2;

                    while (end < i + 5 && end < text.Length && char.IsDigit(text[end]))
                    {
                        end++;
                    }

                    i = Math.Max(end, i + 3) - 1;
                    continue;
                }

                letters.Add((i, 1, text[i]));
            }

            return Recased(text, letters, mode);
        }

        // The words of MTEXT contents in another case, the format codes left as they are; the words of a stack are words.
        private static string CasedContents(string contents, int mode)
        {
            string plain = CadFind.Plain(contents, out List<int> starts, out List<int> ends);
            var letters = new List<(int Start, int Length, char Letter)>(plain.Length);

            for (int i = 0; i < plain.Length; i++)
            {
                letters.Add((starts[i], ends[i] - starts[i], plain[i]));
            }

            for (int i = 0; i + 1 < contents.Length; i++)
            {
                if (contents[i] != '\\')
                {
                    continue;
                }

                if (contents[++i] != 'S')
                {
                    continue;
                }

                while (++i < contents.Length && contents[i] != ';')
                {
                    if (contents[i] == '\\')
                    {
                        i++;
                    }
                    else if (contents[i] != '^' && contents[i] != '/' && contents[i] != '#')
                    {
                        letters.Add((i, 1, contents[i]));
                    }
                }
            }

            letters.Sort((a, b) => a.Start.CompareTo(b.Start));
            return Recased(contents, letters, mode);
        }

        // Writes over each letter of a text the letter it becomes, by AutoCAD's rules for each case: Sentence, the first
        // letter after each full stop; Title, the first after each space or paragraph; the rest lower.
        private static string Recased(string text, List<(int Start, int Length, char Letter)> letters, int mode)
        {
            var made = new char[letters.Count];
            bool first = true;

            for (int i = 0; i < letters.Count; i++)
            {
                char letter = letters[i].Letter;

                switch (mode)
                {
                    case 0:
                        bool blank = letter == ' ' || letter == '\t' || letter == '\n';
                        made[i] = first && !blank ? char.ToUpperInvariant(letter) : char.ToLowerInvariant(letter);
                        first = letter == '.' || first && blank;
                        break;
                    case 1:
                        made[i] = char.ToLowerInvariant(letter);
                        break;
                    case 2:
                        made[i] = char.ToUpperInvariant(letter);
                        break;
                    case 3:
                        made[i] = first ? char.ToUpperInvariant(letter) : char.ToLowerInvariant(letter);
                        first = letter == ' ' || letter == '\n';
                        break;
                    default:
                        made[i] = char.IsUpper(letter) ? char.ToLowerInvariant(letter) : char.ToUpperInvariant(letter);
                        break;
                }
            }

            var result = new StringBuilder(text);

            // From the last letter back, so that the places before are not moved.
            for (int i = letters.Count - 1; i >= 0; i--)
            {
                if (made[i] != letters[i].Letter)
                {
                    result.Remove(letters[i].Start, letters[i].Length).Insert(letters[i].Start, made[i]);
                }
            }

            return result.ToString();
        }
    }
}
