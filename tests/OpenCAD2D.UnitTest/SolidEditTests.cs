using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Solids, surfaces and regions go with the edit commands, as in AutoCAD 2021, and an object that cannot go (an extruded
    /// surface) is left as it is and said, the others done. The bodies are made in code: a flat face of 60 by 40 written as a
    /// 3DSOLID or an EXTRUDEDSURFACE, whose edges stand where the body does.
    /// </summary>
    public class SolidEditTests : IDisposable
    {
        private const string Surface = "1 object cannot be {0} (EXTRUDEDSURFACE 1): it is left as it is.";
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "solids-" + Guid.NewGuid().ToString("N"));

        public SolidEditTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        // A line from (100, 0) to (120, 0), a 3DSOLID of the corners (0, 0) and (60, 40), and an EXTRUDEDSURFACE the same size
        // 200 above it, in that order.
        private static DxfDatabase Drawing(string version = "AC1032")
        {
            var database = new DxfDatabase(version);
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(120, 0, 0)));

            foreach (double y in new[] { 0.0, 200.0 })
            {
                var box = new DxfPolyline { Closed = true };
                box.AddVertexAt(0, new GeoPoint2(0, y), 0.0, 0.0, 0.0);
                box.AddVertexAt(1, new GeoPoint2(60, y), 0.0, 0.0, 0.0);
                box.AddVertexAt(2, new GeoPoint2(60, y + 40), 0.0, 0.0, 0.0);
                box.AddVertexAt(3, new GeoPoint2(0, y + 40), 0.0, 0.0, 0.0);
                database.ModelSpace.AppendEntity(
                    DxfUnknownEntity.CreateRegion(DxfRegionShape.Create(new DxfCurve[] { box }, null, Tight), database)
                );
            }

            string text = database.ToText().Replace("\r\n", "\n");

            foreach (string kind in new[] { "3DSOLID", "EXTRUDEDSURFACE" })
            {
                int at = text.IndexOf(
                    "\nREGION\n",
                    text.IndexOf("\nENTITIES\n", StringComparison.Ordinal),
                    StringComparison.Ordinal
                );
                text = text.Substring(0, at) + "\n" + kind + "\n" + text.Substring(at + "\nREGION\n".Length);
            }

            return DxfDatabase.Parse(text);
        }

        private static CadCommandSession Start(string version = "AC1032")
        {
            CadCommandSession session = Session(CadDocument.From(Drawing(version), "solids.dxf"));
            session.Clipboard = new CadMemoryClipboard();
            return session;
        }

        private static string[] Handles(CadCommandSession session) =>
            session.Document.Database.ModelSpace.Select(e => e.Handle).ToArray();

        private static List<DxfUnknownEntity> Bodies(DxfBlockTableRecord block, string kind) =>
            block.OfType<DxfUnknownEntity>().Where(e => e.DxfName == kind).ToList();

        // The box of a body's vertices, in the plane: "x0,y0 x1,y1".
        private static string Where(DxfEntity body)
        {
            GeoPoint3[] points = Ends(body).ToArray();
            return Box(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
        }

        // The ends of a body's straight edges, as the library writes them for a solid saved as R12.
        private static IEnumerable<GeoPoint3> Ends(DxfEntity body)
        {
            var wires =
                (IReadOnlyList<DxfEntity>)
                    typeof(DxfUnknownEntity)
                        .GetMethod("WireParts", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(body, new object[] { 0 });
            return wires.OfType<DxfLine>().SelectMany(line => new[] { line.StartPoint, line.EndPoint });
        }

        private static string Box(double x0, double y0, double x1, double y1) =>
            FormattableString.Invariant(
                $"{Math.Round(x0, 6) + 0.0},{Math.Round(y0, 6) + 0.0} {Math.Round(x1, 6) + 0.0},{Math.Round(y1, 6) + 0.0}"
            );

        private static string Solid(CadCommandSession session) =>
            Where(Assert.Single(Bodies(session.Document.ModelSpace.Block, "3DSOLID")));

        private static string Extruded(CadCommandSession session) =>
            Where(Assert.Single(Bodies(session.Document.ModelSpace.Block, "EXTRUDEDSURFACE")));

        private static void Said(CadCommandSession session, string done) =>
            Assert.Contains(string.Format(Surface, done), session.History);

        public static IEnumerable<object[]> Commands() =>
            new[]
            {
                new object[]
                {
                    "MOVE",
                    "moved",
                    "0,100 60,140",
                    new object[] { "MOVE", null, Enter, P(0, 0), P(0, 100) },
                },
                new object[]
                {
                    "ROTATE",
                    "rotated",
                    "-40,0 0,60",
                    new object[] { "ROTATE", null, Enter, P(0, 0), "90" },
                },
                new object[] { "SCALE", "scaled", "0,0 120,80", new object[] { "SCALE", null, Enter, P(0, 0), "2" } },
                new object[]
                {
                    "MIRROR",
                    "mirrored",
                    "-60,0 0,40",
                    new object[] { "MIRROR", null, Enter, P(0, 0), P(0, 10), "Yes" },
                },
                new object[]
                {
                    "MIRROR3D",
                    "mirrored",
                    "-60,0 0,40",
                    new object[] { "MIRROR3D", null, Enter, "YZ", P(0, 0), "Yes" },
                },
                new object[]
                {
                    "ALIGN",
                    "moved",
                    "10,20 70,60",
                    new object[] { "ALIGN", null, Enter, P(0, 0), P(10, 20), Enter },
                },
            };

        [Theory]
        [MemberData(nameof(Commands))]
        public void TheSolidGoes_TheExtrudedSurfaceIsLeftAndSaid_AndOneUndoBringsAllBack(
            string command,
            string done,
            string at,
            object[] inputs
        )
        {
            CadCommandSession session = Start();
            string[] handles = Handles(session);
            inputs[1] = handles;

            Run(session, inputs);

            Assert.Equal(at, Solid(session));
            Assert.Equal("0,200 60,240", Extruded(session));
            Said(session, done);
            Assert.Equal(command, session.Document.NextUndo.Name);
            session.Document.Undo();
            Assert.Equal("0,0 60,40", Solid(session));
            Assert.Null(session.Document.NextUndo);
        }

        [Theory]
        [InlineData("COPY")]
        [InlineData("MIRROR")]
        public void TheSolidIsCopied_AndTheExtrudedSurfaceIsNot(string command)
        {
            CadCommandSession session = Start();

            if (command == "COPY")
            {
                Run(session, "COPY", Handles(session), Enter, P(0, 0), P(0, 100), Enter);
            }
            else
            {
                Run(session, "MIRROR", Handles(session), Enter, P(0, 50), P(10, 50), "No");
            }

            List<string> at = Bodies(session.Document.ModelSpace.Block, "3DSOLID").Select(Where).ToList();
            Assert.Equal(new[] { "0,0 60,40", command == "COPY" ? "0,100 60,140" : "0,60 60,100" }, at);
            Extruded(session);
            Assert.Equal(2, session.Document.ModelSpace.Block.OfType<DxfLine>().Count());
            Said(session, "copied");
        }

        [Theory]
        [InlineData("COPY")]
        [InlineData("ARRAY")]
        public void SeveralCopies_AreOfWhatGoes(string command)
        {
            CadCommandSession session = Start();

            if (command == "COPY")
            {
                Run(session, "COPY", Handles(session), Enter, P(0, 0), "A", "3", P(0, 100), Enter);
            }
            else
            {
                Run(session, "-ARRAY", Handles(session), Enter, "R", "3", "1", "100");
            }

            Assert.Equal(3, Bodies(session.Document.ModelSpace.Block, "3DSOLID").Count);
            Extruded(session);
            Said(session, "copied");
        }

        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1032")]
        public void TheSolidMoved_StandsThereAfterASaveAsDxfAndAsDwg(string version)
        {
            CadCommandSession session = Start(version);
            Run(session, "MOVE", Handles(session), Enter, P(0, 0), P(0, 100));

            foreach (string name in new[] { "moved.dxf", "moved.dwg" })
            {
                string path = Path.Combine(_folder, version + name);
                session.Document.SaveAs(path);
                CadDocument again = CadDocument.Open(path);

                Assert.Equal("0,100 60,140", Where(Assert.Single(Bodies(again.ModelSpace.Block, "3DSOLID"))));
            }
        }

        [Fact]
        public void ASurfaceAlone_IsSaidAndStaysAsItIs()
        {
            CadCommandSession session = Start();
            string surface = Bodies(session.Document.ModelSpace.Block, "EXTRUDEDSURFACE")[0].Handle;

            Run(session, "MOVE", new[] { surface }, Enter, P(0, 0), P(0, 100));

            Said(session, "moved");
            Assert.Equal("0,200 60,240", Extruded(session));
            Assert.Equal("0,0 60,40", Solid(session));
        }

        // A solid is not drawn, so no window of STRETCH takes it: picked by ALL or before the command it goes whole, as
        // AutoCAD 2021 moves one picked so.
        [Fact]
        public void Stretch_MovesTheSolidPickedByAllWhole_AndSaysTheSurfaceItCannot()
        {
            CadCommandSession session = Start();

            Run(session, "STRETCH", "C", P(125, 5), P(70, -5), "ALL", Enter, P(0, 0), P(0, 100));

            Assert.Equal("0,100 60,140", Solid(session));
            Assert.Equal("0,200 60,240", Extruded(session));
            Said(session, "moved");
        }

        [Fact]
        public void Block_PutsTheSolidInTheBlocksCoordinates()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;

            Run(session, "-BLOCK", "B", P(10, 20), new[] { solid }, Enter);

            DxfBlockTableRecord block = session.Document.Database.BlockTable["B"];
            Assert.Equal("-10,-20 50,20", Where(Assert.Single(Bodies(block, "3DSOLID"))));
        }

        [Fact]
        public void Wblock_PutsTheSolidAtTheBasePoint()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;
            string path = Path.Combine(_folder, "part.dxf");

            Run(session, "-WBLOCK", path, Enter, P(10, 20), new[] { solid }, Enter);

            Assert.Equal("-10,-20 50,20", Where(Assert.Single(Bodies(DxfDatabase.Open(path).ModelSpace, "3DSOLID"))));
        }

        [Fact]
        public void PasteClip_MovesTheSolidToThePoint_AndSaysWhatItCannot()
        {
            CadCommandSession session = Start();
            Run(session, "COPYBASE", P(0, 0), Handles(session), Enter);
            CadCommandSession into = Session(CadDocument.From(new DxfDatabase("AC1032"), "into.dxf"));
            into.Clipboard = session.Clipboard;

            Run(into, "PASTECLIP", P(300, 0));

            Assert.Equal("300,0 360,40", Solid(into));
            Assert.Empty(Bodies(into.Document.ModelSpace.Block, "EXTRUDEDSURFACE"));
            Assert.Single(into.Document.ModelSpace.Block.OfType<DxfLine>());
            Assert.Contains("1 object cannot be pasted (EXTRUDEDSURFACE 1): it is left out.", into.History);
        }

        [Fact]
        public void PasteBlockAndInsertExploded_MoveTheSolidWithTheRest()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);

            Run(session, "-INSERT", "*B", P(100, 100), "2", "0");

            Assert.Equal("100,100 220,180", Solid(session));
        }

        [Fact]
        public void Explode_OfAnInsertAtOneScale_GivesTheSolidWhereItIsDrawn()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "2", "2", "0");
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "EXPLODE", new[] { insert }, Enter);

            Assert.Equal("100,100 220,180", Solid(session));
        }

        [Fact]
        public void ChangeSpace_TakesTheSolidToThePaper_AndSaysWhatItCannot()
        {
            CadCommandSession session = Start();
            CadDocument document = session.Document;
            string[] handles = Handles(session);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.SetViewportView(viewport, P(0, 0), 1000.0, "ZOOM").Succeeded);
            Assert.True(document.EnterViewport(viewport));

            Run(session, "CHSPACE", handles, Enter);

            // The viewport shows the model at 1:10, its point (0, 0) at (110, 60) on the paper.
            Assert.Equal("110,60 116,64", Where(Assert.Single(Bodies(document.CurrentSpace.Block, "3DSOLID"))));
            Said(session, "moved");
        }

        [Fact]
        public void RefEdit_TakesTheSolidOutAndPutsItBack()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "2", "2", "0");
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Assert.True(session.Document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Assert.Equal("100,100 220,180", Solid(session));
            Run(session, "MOVE", new[] { Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle }, Enter);
            Run(session, P(0, 0), P(20, 0));
            Assert.True(session.Document.CloseRefEdit(true).Succeeded);

            DxfBlockTableRecord block = session.Document.Database.BlockTable["B"];
            Assert.Equal("10,0 70,40", Where(Assert.Single(Bodies(block, "3DSOLID"))));
        }

        [Fact]
        public void Explode_OfAnInsertScaledUnevenly_LeavesItAndSaysWhatItWouldLose()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "2", "3", "0");
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "EXPLODE", new[] { insert }, Enter);

            Assert.Contains(session.History, line => line.Contains("cannot be exploded (3DSOLID 1)"));
            Assert.Single(session.Document.ModelSpace.Block.OfType<DxfBlockReference>());
        }

        [Fact]
        public void Burst_OfAnInsert_GivesTheSolidWhereItIsDrawn()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "2", "2", "0");
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "BURST", new[] { insert }, Enter);

            Assert.Equal("100,100 220,180", Solid(session));
        }

        [Fact]
        public void NCopy_TakesTheSolidOfABlockToThePoint()
        {
            CadCommandSession session = Start();
            string[] handles = Handles(session);
            Run(session, "-BLOCK", "B", P(0, 0), new[] { handles[0], handles[1] }, Enter);
            Run(session, "-INSERT", "B", P(0, 500), "2", "2", "0");

            // The line of the block, from (100, 0), is picked at (210, 500) and copied 300 up.
            Run(session, "NCOPY", P(220, 500), Enter, P(0, 0), P(0, 300), Enter);
            Run(session, "NCOPY", P(220, 500), Enter, P(0, 0), P(0, 300), Enter);

            Assert.Equal(2, session.Document.ModelSpace.Block.OfType<DxfLine>().Count());
        }

        [Fact]
        public void Align_WithScale_ScalesTheSolidAboutTheFirstPoint()
        {
            CadCommandSession session = Start();

            Run(session, "ALIGN", Handles(session), Enter, P(0, 0), P(0, 100), P(60, 0), P(120, 100), Enter, "Y");

            Assert.Equal("0,100 120,180", Solid(session));
            Said(session, "aligned");
        }

        [Fact]
        public void PathArray_CopiesTheSolidAlongThePath()
        {
            CadCommandSession session = Start();
            var path = new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(300, 500, 0));
            string[] handles = Handles(session);
            session.Document.Database.ModelSpace.AppendEntity(path);

            Run(session, "ARRAYPATH", handles, Enter, new[] { path.Handle }, "AS", "No", "I", "100", "3", Enter);

            Assert.Equal(3, Bodies(session.Document.ModelSpace.Block, "3DSOLID").Count);
            Said(session, "copied");
        }

        // A file whose solid has no data of its shape is in no other version's form: the block is defined again with the rest.
        [Fact]
        public void InsertRedefiningABlock_LeavesTheSolidOut_AndTheDrawingIsNotHalfChanged()
        {
            string path = Path.Combine(_folder, "part.dxf");
            File.WriteAllText(
                path,
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1015\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
                    + "0\nLINE\n5\nA1\n100\nAcDbEntity\n8\n0\n100\nAcDbLine\n10\n0\n20\n0\n30\n0\n11\n5\n21\n5\n31\n0\n"
                    + "0\n3DSOLID\n5\nA2\n100\nAcDbEntity\n8\n0\n100\nAcDbModelerGeometry\n70\n1\n100\nAcDb3dSolid\n350\n0\n"
                    + "0\nENDSEC\n0\nEOF\n"
            );
            CadCommandSession session = Start();
            Run(session, "-BLOCK", "part", P(0, 0), new[] { Handles(session)[0] }, Enter);

            Run(session, "-INSERT", "part=" + path, "Yes", Esc);

            DxfEntity left = Assert.Single(session.Document.Database.BlockTable["part"]);
            Assert.Equal(5.0, Assert.IsType<DxfLine>(left).EndPoint.X);
            Assert.Contains(session.History, line =>
                line.Contains("Left out of the copy") && line.EndsWith("3DSOLID 1.")
            );
        }

        [Theory]
        [InlineData("ARRAYRECT")]
        [InlineData("ARRAYPOLAR")]
        public void AnAssociativeArray_TakesTheSolid_LeavesTheSurface_AndExplodesBackToIt(string command)
        {
            CadCommandSession session = Start();

            if (command == "ARRAYRECT")
            {
                Run(session, command, Handles(session), Enter, Enter);
            }
            else
            {
                Run(session, command, Handles(session), Enter, P(0, 500), Enter);
            }

            DxfBlockReference array = Assert.Single(session.Document.ModelSpace.Block.OfType<DxfBlockReference>());
            Run(session, "EXPLODE", new[] { array.Handle }, Enter);

            Assert.Contains(Bodies(session.Document.ModelSpace.Block, "3DSOLID"), body => Where(body) == "0,0 60,40");
            Assert.Equal("0,200 60,240", Extruded(session));
            Said(session, "arrayed");
        }

        // Cut, the surface could not be pasted at another point and would be lost.
        [Fact]
        public void CutClip_LeavesTheSurfaceInTheDrawing_AndPastesTheRest()
        {
            CadCommandSession session = Start();

            Run(session, "CUTCLIP", Handles(session), Enter);

            Assert.IsType<DxfUnknownEntity>(Assert.Single(session.Document.ModelSpace.Block));
            Said(session, "cut");
            Run(session, "PASTECLIP", P(300, 0));
            Assert.Equal("0,200 60,240", Extruded(session));
            Assert.Single(Bodies(session.Document.ModelSpace.Block, "3DSOLID"));
        }

        // The DWG writer does not write a surface: the drawing keeps it, alone or in a block, and a DXF takes it.
        [Theory]
        [InlineData("part.dwg", false, "EXTRUDEDSURFACE")]
        [InlineData("part.dwg", true, "EXTRUDEDSURFACE,INSERT")]
        [InlineData("part.dxf", false, "")]
        public void Wblock_Delete_KeepsWhatTheFileDoesNotHold(string name, bool inBlock, string kept)
        {
            CadCommandSession session = Start();

            if (inBlock)
            {
                Run(
                    session,
                    "COPYBASE",
                    P(0, 0),
                    Bodies(session.Document.ModelSpace.Block, "EXTRUDEDSURFACE").Select(e => e.Handle).ToArray(),
                    Enter
                );
                Run(session, "PASTEBLOCK", P(0, 0));
            }

            string path = Path.Combine(_folder, name);
            session.UiRequested += (sender, e) =>
            {
                var request = (CadWriteBlockRequest)e.Payload;
                request.Objects = Handles(session);
                request.ObjectAction = CadBlockObjectAction.Delete;
                request.FileName = path;
                request.Action = CadDialogAction.Ok;
                e.Handled = true;
            };

            Run(session, "WBLOCK");

            Assert.True(File.Exists(path));
            Assert.Equal(
                kept,
                string.Join(
                    ",",
                    session.Document.ModelSpace.Block.Select(e => (e as DxfUnknownEntity)?.DxfName ?? "INSERT")
                )
            );

            Assert.Equal(kept.Length > 0, session.History.Any(line => line.Contains("kept in the drawing")));
        }

        [Fact]
        public void CopyToLayer_LeavesNoCopyOfTheSurfaceOnIt()
        {
            CadCommandSession session = Start();
            session.Document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "X" });

            Run(session, "-COPYTOLAYER", Handles(session), Enter, "X", P(0, 0), P(0, 500));

            Assert.Equal("0,200 60,240", Extruded(session));
            Assert.Equal(2, Bodies(session.Document.ModelSpace.Block, "3DSOLID").Count);
            Said(session, "copied");
        }

        // A reference at (0, 0) takes the surface out, as it is moved nowhere, and is to put it back.
        [Fact]
        public void RefEdit_OfAReferenceAtTheOrigin_KeepsTheSurfaceInTheBlock()
        {
            CadCommandSession session = Start();
            Run(session, "-BLOCK", "B", P(0, 0), Handles(session), Enter);
            Run(session, "-INSERT", "B", P(0, 0), "1", "1", "0");
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Assert.True(session.Document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Extruded(session);
            Assert.True(session.Document.CloseRefEdit(true).Succeeded);

            Assert.Single(session.Document.ModelSpace.Block);
            Assert.Single(Bodies(session.Document.Database.BlockTable["B"], "EXTRUDEDSURFACE"));
            Assert.Empty(session.Document.RefEditNotes);
        }

        // The same of an external reference: the file written, which no undo takes back, still holds the surface.
        [Fact]
        public void RefEdit_OfAnExternalReferenceAtTheOrigin_KeepsTheSurfaceInItsFile()
        {
            string part = Path.Combine(_folder, "part.dxf");
            string path = Path.Combine(_folder, "host.dxf");
            Drawing().Save(part);
            var host = new DxfDatabase("AC1032");
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, host.AttachXref(".\\part.dxf", "PART"))
            );
            host.Save(path);
            CadCommandSession session = Session(CadDocument.Open(path));
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Assert.True(session.Document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Extruded(session);
            CadEditResult closed = session.Document.CloseRefEdit(true);

            Assert.True(closed.Succeeded, closed.Message);
            Assert.Single(Bodies(DxfDatabase.Open(part).ModelSpace, "EXTRUDEDSURFACE"));
            Assert.Single(session.Document.ModelSpace.Block);
        }

        // A surface pasted during the edit is in the working set, and cannot go into the block of a reference that moves it.
        [Fact]
        public void RefClose_LeavesASurfaceMadeDuringTheEditInTheDrawing_AndDoesNotCountItAdded()
        {
            CadCommandSession session = Start();
            string[] handles = Handles(session);
            Run(session, "-BLOCK", "B", P(0, 0), new[] { handles[1] }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "1", "1", "0");
            string insert = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            Run(session, "COPYBASE", P(0, 0), new[] { handles[2] }, Enter);
            Assert.True(session.Document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Run(session, "PASTECLIP", P(0, 0));

            Run(session, "REFCLOSE", "S");

            Assert.Null(session.Document.RefEdit);
            Assert.Equal(2, Bodies(session.Document.ModelSpace.Block, "EXTRUDEDSURFACE").Count);
            Assert.Equal(
                "0,0 60,40",
                Where(Assert.IsType<DxfUnknownEntity>(Assert.Single(session.Document.Database.BlockTable["B"])))
            );
            Said(session, "saved back");
            Assert.DoesNotContain(session.History, line => line.Contains("added to B"));
        }

        // The second item of an array stands 20 from the source: a surface pasted during its edit cannot go back, and is said.
        [Fact]
        public void ArrayClose_SaysTheSurfaceItLeavesInTheDrawing()
        {
            CadCommandSession session = Start();
            string[] handles = Handles(session);
            Run(session, "COPYBASE", P(0, 0), new[] { handles[2] }, Enter);
            Run(session, "ARRAYRECT", new[] { handles[0] }, Enter, "AS", "Y", "COU", "2", "1", "S", "30", "15", "X");
            string array = session.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            Run(session, "ARRAYEDIT", new[] { array }, "S", P(140, 0));
            Run(session, "PASTECLIP", P(0, 0));

            Run(session, "ARRAYCLOSE");

            Assert.Null(session.Document.RefEdit);
            Assert.Equal(2, Bodies(session.Document.ModelSpace.Block, "EXTRUDEDSURFACE").Count);
            Said(session, "saved back");
        }

        [Fact]
        public void VlaMove_MovesTheSolid()
        {
            CadCommandSession session = Start();
            string solid = Bodies(session.Document.ModelSpace.Block, "3DSOLID")[0].Handle;

            session.Feed("(vl-load-com)");
            session.Feed(
                "(vla-move (vlax-ename->vla-object (handent \""
                    + solid
                    + "\")) (vlax-3d-point 0 0 0) (vlax-3d-point 0 100 0))"
            );

            Assert.Equal("0,100 60,140", Solid(session));
        }
    }
}
