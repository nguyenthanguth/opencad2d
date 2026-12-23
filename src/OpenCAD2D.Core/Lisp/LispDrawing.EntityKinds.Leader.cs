using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The groups of a MULTILEADER made by <c>entmake</c>: its context (300), the leaders (302) in it and their lines (304) are
    /// sections of their own, each closed (301, 303, 305), and what AutoCAD 2021 fills in where a list leaves a group out is
    /// filled into each (console, 2026-12-24). A list whose sections do not close, or with no words and no block, makes none:
    /// AutoCAD does not open a file that has one.
    /// </summary>
    internal static partial class LispDrawing
    {
        /// <summary>The body of a MULTILEADER with the defaults of each section; null where the list cannot be made.</summary>
        private static List<KeyValuePair<int, object>> FilledLeader(
            CadDocument document,
            List<KeyValuePair<int, object>> body
        )
        {
            int at = 0;
            List<KeyValuePair<int, object>> top = Sections(body, ref at, 0);

            if (top == null)
            {
                return null;
            }

            List<KeyValuePair<int, object>> context = top.Find(p => p.Key == 300 && p.Value is Section).Value
                is Section found
                ? found.Groups
                : null;

            if (context == null)
            {
                return null;
            }

            bool words = context.Exists(p => p.Key == 304 && p.Value is string);
            int flag = context.FindLast(p => p.Key == 290 && p.Value is int).Value as int? ?? (words ? 1 : 0);
            bool block = context.Exists(p => p.Key == 296 && p.Value is int has && has != 0);

            if (flag != 0 ? !words : !block)
            {
                return null;
            }

            object textStyle = Named(
                FindTableRecord(
                    document,
                    "STYLE",
                    string.IsNullOrEmpty(document.Database.Textstyle) ? "Standard" : document.Database.Textstyle
                )?.Handle
            );
            object lineType = Named(FindTableRecord(document, "LTYPE", "ByBlock")?.Handle);
            object style = Named(
                CadMLeaderStyleEditor.Find(document.Database, CadMLeaderStyleEditor.Current(document.Database))?.Handle
            );
            double[] origin = { 0.0, 0.0, 0.0 };
            double[] x = { 1.0, 0.0, 0.0 };
            double[] z = { 0.0, 0.0, 1.0 };

            var inContext = new List<KeyValuePair<int, object>>
            {
                Has(40, 1.0),
                Has(10, origin),
                Has(41, 0.18),
                Has(140, 0.18),
                Has(145, 0.09),
                Has(174, 1),
                Has(175, 6),
                Has(176, 0),
                Has(177, 0),
                Has(290, flag),
            };

            if (words)
            {
                inContext.AddRange(
                    new[]
                    {
                        Has(304),
                        Has(11, z),
                        Has(340, textStyle),
                        Has(12, origin),
                        Has(13, x),
                        Has(42, 0.0),
                        Has(43, 0.0),
                        Has(44, 0.0),
                        Has(45, 1.0),
                        Has(170, 1),
                        Has(90, -1073741824),
                        Has(171, 1),
                        Has(172, 5),
                        Has(91, -1073741824),
                        Has(141, 0.0),
                        Has(92, 0),
                        Has(291, 0),
                        Has(292, 0),
                        Has(173, 0),
                        Has(293, 0),
                        Has(142, 0.0),
                        Has(143, 0.0),
                        Has(294, 0),
                        Has(295, 0),
                    }
                );
            }

            inContext.AddRange(
                new[]
                {
                    Has(296, 0),
                    Has(110, origin),
                    Has(111, x),
                    Has(112, new[] { 0.0, 1.0, 0.0 }),
                    Has(297, 0),
                    Has(302),
                    Has(272, 9),
                    Has(273, 9),
                }
            );
            Fill(context, inContext);

            foreach (Section leader in context.Select(p => p.Value).OfType<Section>().ToList())
            {
                Fill(
                    leader.Groups,
                    new[]
                    {
                        Has(290, 0),
                        Has(291, 0),
                        Has(10, origin),
                        Has(11, origin),
                        Has(90, 0),
                        Has(40, 0.36),
                        Has(304),
                        Has(271, 0),
                    }
                );

                foreach (Section line in leader.Groups.Select(p => p.Value).OfType<Section>())
                {
                    // AutoCAD 2021 lists the overrides of a line too, which a file may leave out, as this program does.
                    Fill(line.Groups, new[] { Has(10), Has(91, 0) });
                }
            }

            Fill(
                top,
                new[]
                {
                    Has(270, 2),
                    Has(300),
                    Has(340, style),
                    Has(90, 0),
                    Has(170, 1),
                    Has(91, -1056964608),
                    Has(341, lineType),
                    Has(171, -2),
                    Has(290, 1),
                    Has(291, 1),
                    Has(41, 0.36),
                    Has(42, 0.18),
                    Has(172, 2),
                    Has(343, textStyle),
                    Has(173, 1),
                    Has(95, 6),
                    Has(174, 1),
                    Has(175, 0),
                    Has(92, -1056964608),
                    Has(292, 0),
                    Has(93, -1056964608),
                    Has(10, new[] { 1.0, 1.0, 1.0 }),
                    Has(43, 0.0),
                    Has(176, 0),
                    Has(293, 0),
                    Has(294, 0),
                    Has(178, 0),
                    Has(179, 1),
                    Has(45, 1.0),
                    Has(271, 0),
                    Has(272, 9),
                    Has(273, 9),
                    Has(295, 1),
                }
            );
            var made = new List<KeyValuePair<int, object>>();
            Flatten(top, made);
            return made;
        }

        private static object Named(string handle) => handle == null ? null : new LispEntityName(handle);

        /// <summary>A section of a MULTILEADER's list: the group that opens it, its groups and the one that closes it.</summary>
        private sealed class Section
        {
            internal KeyValuePair<int, object> Open;
            internal List<KeyValuePair<int, object>> Groups;
            internal KeyValuePair<int, object> Close;
        }

        // The groups from a place on up to the closing group of the code given (0 for the whole body), each section within
        // as one group of the code that opens it; null where a section does not close, or closes what is not open.
        private static List<KeyValuePair<int, object>> Sections(
            List<KeyValuePair<int, object>> body,
            ref int at,
            int closer
        )
        {
            var groups = new List<KeyValuePair<int, object>>();

            while (at < body.Count)
            {
                KeyValuePair<int, object> pair = body[at];
                string text = pair.Value as string;

                if ((pair.Key == 301 || pair.Key == 303 || pair.Key == 305) && text == "}")
                {
                    return pair.Key == closer ? groups : null;
                }

                int closes =
                    pair.Key == 300 && text == "CONTEXT_DATA{" ? 301
                    : pair.Key == 302 && text == "LEADER{" ? 303
                    : pair.Key == 304 && text == "LEADER_LINE{" ? 305
                    : 0;

                if (closes == 0)
                {
                    groups.Add(pair);
                    at++;
                    continue;
                }

                at++;
                List<KeyValuePair<int, object>> inner = Sections(body, ref at, closes);

                if (inner == null)
                {
                    return null;
                }

                groups.Add(
                    new KeyValuePair<int, object>(
                        pair.Key,
                        new Section
                        {
                            Open = pair,
                            Groups = inner,
                            Close = body[at],
                        }
                    )
                );
                at++;
            }

            return closer == 0 ? groups : null;
        }

        private static void Flatten(List<KeyValuePair<int, object>> groups, List<KeyValuePair<int, object>> into)
        {
            foreach (KeyValuePair<int, object> pair in groups)
            {
                if (pair.Value is Section section)
                {
                    into.Add(section.Open);
                    Flatten(section.Groups, into);
                    into.Add(section.Close);
                }
                else
                {
                    into.Add(pair);
                }
            }
        }
    }
}
