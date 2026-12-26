using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drag of the objects selected against MOVE, COPY and COPYBASE with PASTEBLOCK given the same two points: the drawing
    /// written is the same, byte for byte but for the times of the header.
    /// </summary>
    public sealed class DragSelectionParityTests
    {
        private static readonly GeoPoint2 From = P(12.5, 7.25);
        private static readonly GeoPoint2 To = P(512.5, 307.75);

        // Lines, a constrained pair, an associative hatch and dimension, a leader, a multileader, a group, an associative
        // array, a block with an attribute and, on the sheet, a viewport and a line.
        private static string Room()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Done(session, "LINE", P(0, 0), P(100, 0), P(100, 50), Enter);
            Done(session, "GCHORIZONTAL", P(50, 0));
            Done(session, "GCVERTICAL", P(100, 25));
            Done(session, "RECTANG", P(200, 0), P(260, 40));
            string plate = document.ModelSpace.Block.OfType<DxfPolyline>().Single().Handle;
            Done(session, "-HATCH", "S", new[] { plate }, Enter, Enter);
            Done(session, "DIMASSOC", "2", "DIMLINEAR", P(0, 0), P(100, 0), P(50, -20));
            Done(session, "MLEADER", P(100, 50), P(130, 70), "NOTE", Enter, Esc);
            Done(session, "CIRCLE", P(300, 0), "5");
            Done(session, "CIRCLE", P(320, 0), "5");
            string[] rings = document.ModelSpace.Block.OfType<DxfCircle>().Select(c => c.Handle).ToArray();
            Done(session, "-GROUP", "C", "RINGS", "", rings, Enter);
            Done(session, "LINE", P(400, 0), P(410, 0), Enter);
            string bar = document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            Done(session, "ARRAYRECT", new[] { bar }, Enter, Enter);
            var block = new DxfBlockTableRecord { Name = "TAGGED" };
            document.ApplyEdit("T", null, s =>
            {
                document.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                block.AppendEntity(
                    new DxfAttributeDefinition
                    {
                        Position = new GeoPoint3(0, 2, 0),
                        Height = 2.5,
                        Tag = "NO",
                    }
                );
                var insert = new DxfBlockReference(new GeoPoint3(0, 100, 0), block);
                insert.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference
                    {
                        Position = new GeoPoint3(0, 102, 0),
                        Height = 2.5,
                        Tag = "NO",
                        TextString = "7",
                    }
                );
                s.Append(document.ModelSpace, insert);
            });
            Done(session, "TILEMODE", "0", "MVIEW", P(10, 10), P(90, 70));
            Done(session, "LINE", P(120, 10), P(160, 10), Enter);
            Done(session, "TILEMODE", "1");
            Assert.False(session.IsRunning, session.Prompt?.Message);
            return document.Database.ToText();
        }

        private static void Done(CadCommandSession session, params object[] inputs)
        {
            Run(session, inputs);
            Assert.False(
                session.IsRunning,
                $"{inputs[0]}: {session.Prompt?.Message} {string.Join(" / ", session.History.Skip(Math.Max(0, session.History.Count - 6)))}"
            );
        }

        private static string Written(CadDocument document)
        {
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            var kept = new List<string>(lines.Length);
            string[] times =
            {
                "$TDCREATE",
                "$TDUCREATE",
                "$TDUPDATE",
                "$TDUUPDATE",
                "$TDINDWG",
                "$TDUSRTIMER",
                "$VERSIONGUID",
                "$FINGERPRINTGUID",
            };

            for (int i = 0; i < lines.Length; i++)
            {
                if (times.Contains(lines[i]))
                {
                    i += 2;
                    continue;
                }

                kept.Add(lines[i]);
            }

            return string.Join("\n", kept);
        }

        private static (CadDocument, CadCommandSession) Open(string text, bool sheet, int pickStyle, string[] ucs)
        {
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "room.dxf");
            CadCommandSession session = Session(document);

            if (sheet)
            {
                Run(session, "TILEMODE", "0");
            }

            if (ucs.Length > 0)
            {
                Run(
                    session,
                    new object[] { "UCS" }
                        .Concat(ucs)
                        .ToArray()
                );

                // A new origin asks for a point on the X axis: Enter accepts the axes as they are.
                if (session.IsRunning)
                {
                    session.Enter();
                }
            }

            document.PickStyle = pickStyle;
            Assert.False(session.IsRunning, session.Prompt?.Message);
            return (document, session);
        }

        // Every object of the space shown; with groups on or off, one ring of the group alone is picked first.
        private static string[] Picked(CadDocument document, bool all, bool viewports)
        {
            IEnumerable<DxfEntity> space = document.CurrentSpace.Block.Where(e =>
                !(e is DxfViewport v && (v.Number <= 1 || !viewports))
            );
            return all ? space.Select(e => e.Handle).ToArray() : new[] { space.OfType<DxfCircle>().First().Handle };
        }

        public static TheoryData<string, int, string, bool> Cases()
        {
            var cases = new TheoryData<string, int, string, bool>();

            foreach (string action in new[] { "MOVE", "COPY", "BLOCK" })
            {
                foreach (string ucs in new[] { "", "Z 30", "0,0,25" })
                {
                    cases.Add(action, 1, ucs, false);
                }

                cases.Add(action, 1, "", true);
            }

            foreach (int pickStyle in new[] { 0, 1, 2, 3 })
            {
                cases.Add("MOVE", pickStyle, "one", false);
            }

            return cases;
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void ADragWritesWhatTheCommandTypedWithTheSameTwoPointsWrites(
            string action,
            int pickStyle,
            string ucs,
            bool sheet
        )
        {
            string room = Room();
            bool all = ucs != "one";
            string[] turned = ucs.Length == 0 || !all ? Array.Empty<string>() : ucs.Split(' ');

            (CadDocument typed, CadCommandSession typing) = Open(room, sheet, pickStyle, turned);
            (CadDocument dragged, CadCommandSession dragging) = Open(room, sheet, pickStyle, turned);
            // A viewport cannot be pasted as a block, which both refuse: left out there.
            bool viewports = action != "BLOCK";
            typed.Selection.Set(Picked(typed, all, viewports));
            dragged.Selection.Set(Picked(dragged, all, viewports));
            string before = Written(typed);

            if (action == "BLOCK")
            {
                Run(typing, "COPYBASE", From, "PASTEBLOCK", To);
                Assert.True(dragging.DragSelection(From, To, CadDragAction.PasteAsBlock));
            }
            else
            {
                Run(typing, action, From, To);

                if (typing.IsRunning)
                {
                    typing.Enter();
                }

                Assert.True(
                    dragging.DragSelection(From, To, action == "COPY" ? CadDragAction.Copy : CadDragAction.Move)
                );
            }

            Assert.False(typing.IsRunning, typing.Prompt?.Message);
            Assert.False(dragging.IsRunning, dragging.Prompt?.Message);
            Assert.NotEqual(before, Written(typed));
            Assert.Equal(Written(typed), Written(dragged));

            Run(dragging, "U");
            Run(typing, "U");
            Assert.Equal(Written(typed), Written(dragged));
        }
    }
}
