using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a change of the drawing costs everyone who listens to it (audit pse2): the count of entities and the pairs of
    /// viewports and their boundaries are kept between edits and must still be right after each one, and the commands that
    /// change many objects (QDIM, CHANGE, SPELL) make them as one change of the drawing, one step of undo.
    /// </summary>
    public sealed class PerChangeCostTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>A gate that refuses the changes of the entities it was given and lets the rest through.</summary>
        private sealed class RefuseHandles : ICadEditGate
        {
            private readonly HashSet<string> _handles;

            public RefuseHandles(IEnumerable<string> handles) =>
                _handles = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);

            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = _handles.Contains(entity.Handle) ? "Refused by the test." : null;
                return reason == null;
            }
        }

        /// <summary>Counts the changes of the drawing announced from now on.</summary>
        private static Func<int> CountChanges(CadDocument document)
        {
            int count = 0;
            document.Changed += (sender, e) => count++;
            return () => count;
        }

        private static int Walked(CadDocument document)
        {
            int count = 0;

            foreach (DxfEntity entity in document.Database.ModelSpace)
            {
                count++;
            }

            return count;
        }

        private static CadDocument LinesDocument(int count, out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");
            handles = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 10.0, 0, 0), new GeoPoint3(i * 10.0 + 8.0, 5, 0));
                database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            return CadDocument.From(database, "lines.dxf");
        }

        #region EntityCount

        [Fact]
        public void EntityCount_FollowsEveryEdit_AsTheWalkOfTheModelDoes()
        {
            CadDocument document = LinesDocument(40, out List<string> handles);
            CadCommandSession session = Session(document);
            Assert.Equal(Walked(document), document.EntityCount);
            Assert.Equal(40, document.EntityCount);

            Run(session, "CIRCLE", P(500, 500), "20");
            Assert.Equal(41, document.EntityCount);
            Assert.Equal(Walked(document), document.EntityCount);

            Run(session, "PLINE", P(0, 100), P(50, 100), P(50, 150), Enter);
            document.ApplyEdit("MText", null, s => s.Append(
                    document.ModelSpace,
                    new DxfMText
                    {
                        Location = new GeoPoint3(0, 200, 0),
                        TextHeight = 2.5,
                        Contents = "Note",
                    }
                ));
            Assert.Equal(Walked(document), document.EntityCount);

            int before = document.EntityCount;
            Run(session, "ERASE", handles.Take(7).ToArray(), Enter);
            Assert.Equal(Walked(document), document.EntityCount);
            Assert.Equal(before - 7, document.EntityCount);

            Assert.True(document.Undo());
            Assert.Equal(before, document.EntityCount);
            Assert.Equal(Walked(document), document.EntityCount);

            Assert.True(document.Redo());
            Assert.Equal(before - 7, document.EntityCount);
            Assert.Equal(Walked(document), document.EntityCount);

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(Walked(document), document.EntityCount);
        }

        [Fact]
        public void EntityCount_ReadInsideAnEditHandler_IsTheCountOfTheDrawingAfterTheEdit()
        {
            CadDocument document = LinesDocument(5, out _);
            Assert.Equal(5, document.EntityCount);
            var seen = new List<int>();
            document.Changed += (sender, e) => seen.Add(document.EntityCount);

            document.ApplyEdit("Add", null, s =>
            {
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(10, 50, 0)));
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 60, 0), new GeoPoint3(10, 60, 0)));
            });

            Assert.Equal(new[] { 7 }, seen);
            Assert.Equal(7, Walked(document));
        }

        #endregion

        #region Viewport partners

        private static void ClippedViewport(
            CadDocument document,
            CadCommandSession session,
            out string viewport,
            out string boundary
        )
        {
            Run(session, "REC", P(0, 0), P(1000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 110));
            viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Run(session, "VPCLIP", new[] { viewport }, Enter);
            Run(session, P(20, 20), P(100, 20), P(100, 80), P(20, 80), Enter);
            boundary = Entity<DxfViewport>(document, viewport).NonRectClipEntity.Handle;
        }

        [Fact]
        public void ViewportPartners_AreReadAgainAfterEveryEdit_ClipUnclipEraseUndoRedo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Before any clip there is no pair, and asking twice gives the same.
            IReadOnlyList<string> none = CadViewportClips.WithPartners(document, new[] { "ZZ" });
            Assert.Equal(new[] { "ZZ" }, none);

            ClippedViewport(document, session, out string viewport, out string boundary);

            Assert.Equal(new[] { viewport, boundary }, CadViewportClips.WithPartners(document, new[] { viewport }));
            Assert.Equal(new[] { boundary, viewport }, CadViewportClips.WithPartners(document, new[] { boundary }));
            Assert.Equal(new[] { viewport }, CadViewportClips.WithoutPartners(document, new[] { viewport, boundary }));

            // A second viewport clipped to the same boundary joins the pair.
            Run(session, "MV", P(10, 10), P(110, 110));
            string second = All<DxfViewport>(document.CurrentSpace)
                .Single(v => v.Number > 1 && v.Handle != viewport)
                .Handle;
            Run(session, "VPCLIP", new[] { second }, new[] { boundary });
            IReadOnlyList<string> boundaryPartners = CadViewportClips.WithPartners(document, new[] { boundary });
            Assert.Equal(3, boundaryPartners.Count);
            Assert.Contains(viewport, boundaryPartners);
            Assert.Contains(second, boundaryPartners);

            // One undo takes the second clip back, and the pair of the first stays.
            Assert.True(document.Undo());
            Assert.Equal(new[] { boundary, viewport }, CadViewportClips.WithPartners(document, new[] { boundary }));
            Assert.Equal(new[] { second }, CadViewportClips.WithPartners(document, new[] { second }));

            Assert.True(document.Redo());
            Assert.Equal(3, CadViewportClips.WithPartners(document, new[] { boundary }).Count);

            // Taking the clip off the first viewport leaves it with no partner.
            Run(session, "VPCLIP", new[] { viewport }, "Delete");
            Assert.Equal(new[] { viewport }, CadViewportClips.WithPartners(document, new[] { viewport }));

            Assert.True(document.Undo());
            Assert.Equal(new[] { viewport, boundary }, CadViewportClips.WithPartners(document, new[] { viewport }));
        }

        [Fact]
        public void ViewportPartners_OfTwoDocuments_AreKeptApart()
        {
            CadDocument first = Blank();
            CadCommandSession firstSession = Session(first);
            ClippedViewport(first, firstSession, out string viewport, out string boundary);
            CadDocument second = Blank();

            Assert.Equal(2, CadViewportClips.WithPartners(first, new[] { viewport }).Count);
            Assert.Single(CadViewportClips.WithPartners(second, new[] { viewport }));
            Assert.Equal(2, CadViewportClips.WithPartners(first, new[] { boundary }).Count);
        }

        #endregion

        #region CHANGE

        private static CadCommandSession ChangeLines(
            CadDocument document,
            IReadOnlyList<string> handles,
            GeoPoint2 at,
            out Func<int> changes
        )
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            changes = CountChanges(document);
            Run(session, "CHANGE", handles.ToArray(), Enter, at);
            return session;
        }

        [Fact]
        public void Change_ChangePointOfManyLines_IsOneChangeOfTheDrawingAndOneUndoStep()
        {
            CadDocument document = LinesDocument(60, out List<string> handles);
            var before = handles
                .Select(h => Entity<DxfLine>(document, h))
                .Select(l => (l.StartPoint, l.EndPoint))
                .ToList();
            CadUndoStep step = document.NextUndo;

            CadCommandSession session = ChangeLines(document, handles, P(300, 20), out Func<int> changes);

            Assert.False(session.IsRunning);
            Assert.Equal(1, changes());
            Assert.Equal("CHANGE", document.NextUndo.Name);

            // A line of the selection that ends nearer the point than it starts gets that end moved onto the point.
            foreach (string handle in handles)
            {
                DxfLine line = Entity<DxfLine>(document, handle);
                Assert.True(
                    Math.Abs(line.StartPoint.X - 300) < 1E-9 || Math.Abs(line.EndPoint.X - 300) < 1E-9,
                    "line " + handle + " is not changed to the point"
                );
            }

            Assert.True(document.Undo());
            Assert.Same(step, document.NextUndo);

            for (int i = 0; i < handles.Count; i++)
            {
                DxfLine line = Entity<DxfLine>(document, handles[i]);
                Assert.Equal(before[i].StartPoint.X, line.StartPoint.X, 9);
                Assert.Equal(before[i].EndPoint.X, line.EndPoint.X, 9);
            }
        }

        [Fact]
        public void Change_ManyLines_GiveTheEndsOneByOneChangesGive()
        {
            // The same drawing changed one line at a time, a command each, is the result of all of them in one command.
            CadDocument together = LinesDocument(25, out List<string> handles);
            ChangeLines(together, handles, P(120, 12), out _);

            CadDocument oneByOne = LinesDocument(25, out List<string> sameHandles);
            CadCommandSession session = Session(oneByOne);
            session.Tolerance = Tolerance.Default;

            foreach (string handle in sameHandles)
            {
                Run(session, "CHANGE", new[] { handle }, Enter, P(120, 12));
            }

            for (int i = 0; i < handles.Count; i++)
            {
                DxfLine a = Entity<DxfLine>(together, handles[i]);
                DxfLine b = Entity<DxfLine>(oneByOne, sameHandles[i]);
                Assert.Equal(b.StartPoint.X, a.StartPoint.X, 9);
                Assert.Equal(b.StartPoint.Y, a.StartPoint.Y, 9);
                Assert.Equal(b.EndPoint.X, a.EndPoint.X, 9);
                Assert.Equal(b.EndPoint.Y, a.EndPoint.Y, 9);
            }
        }

        [Fact]
        public void Change_LinesAroundACircle_KeepTheOrderOfTheSelection()
        {
            CadDocument document = LinesDocument(6, out List<string> handles);
            var circle = new DxfCircle(new GeoPoint3(30, 40, 0), new GeoVector3(0, 0, 1), 10);
            document.ApplyEdit("circle", null, s => s.Append(document.ModelSpace, circle));
            var selection = new List<string>(handles.Take(3)) { circle.Handle };
            selection.AddRange(handles.Skip(3));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Func<int> changes = CountChanges(document);

            // The circle asks for its new radius, as it does alone; the lines before and after are changed in their own run.
            Run(session, "CHANGE", selection.ToArray(), Enter, P(300, 20));
            Run(session, P(30, 55));

            Assert.False(session.IsRunning);
            Assert.True(changes() >= 2);
            Assert.True(Entity<DxfCircle>(document, circle.Handle).Radius > 0);

            foreach (string handle in handles)
            {
                DxfLine line = Entity<DxfLine>(document, handle);
                Assert.True(Math.Abs(line.StartPoint.X - 300) < 1E-9 || Math.Abs(line.EndPoint.X - 300) < 1E-9);
            }
        }

        [Fact]
        public void Change_WhereTheGateRefusesOneLine_ChangesTheOthersAndTellsTheOne()
        {
            CadDocument document = LinesDocument(12, out List<string> handles);
            string refused = handles[4];
            DxfLine kept = Entity<DxfLine>(document, refused);
            double keptStart = kept.StartPoint.X;
            double keptEnd = kept.EndPoint.X;
            document.EditGate = new RefuseHandles(new[] { refused });

            CadCommandSession session = ChangeLines(document, handles, P(300, 20), out _);

            Assert.False(session.IsRunning);
            DxfLine after = Entity<DxfLine>(document, refused);
            Assert.Equal(keptStart, after.StartPoint.X, 9);
            Assert.Equal(keptEnd, after.EndPoint.X, 9);

            foreach (string handle in handles.Where(h => h != refused))
            {
                DxfLine line = Entity<DxfLine>(document, handle);
                Assert.True(Math.Abs(line.StartPoint.X - 300) < 1E-9 || Math.Abs(line.EndPoint.X - 300) < 1E-9);
            }
        }

        #endregion

        #region SPELL

        private static CadDocument Texts(int count, out List<string> handles, string word = "strucutral")
        {
            var database = new DxfDatabase("AC1027");
            handles = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var text = new DxfDBText
                {
                    Position = new GeoPoint3(0, i * 20.0, 0),
                    Height = 5,
                    TextString = "The " + word + " slab level " + i.ToString(CultureInfo.InvariantCulture),
                };
                database.ModelSpace.AppendEntity(text);
                text.SetDatabaseDefaults(database);
                handles.Add(text.Handle);
            }

            return CadDocument.From(database, "texts.dxf");
        }

        /// <summary>Runs SPELL over the drawing, answering "Change all" for the word and ignoring every other.</summary>
        private static CadCommandSession SpellChangeAll(
            CadDocument document,
            string word,
            string correct,
            out Func<int> changes
        )
        {
            CadCommandSession session = Session(document);
            changes = CountChanges(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "SPELL" && e.Payload is CadSpellCheck check)
                {
                    e.Handled = true;
                    check.Where = CadSpellCheck.EntireDrawing;
                    check.Start();
                    int guard = 0;

                    while (check.IsChecking && guard++ < 1000)
                    {
                        if (string.Equals(check.Word, word, StringComparison.OrdinalIgnoreCase))
                        {
                            check.ChangeAll(correct);
                        }
                        else
                        {
                            check.IgnoreAll();
                        }
                    }
                }
            };
            Run(session, "SPELL");
            return session;
        }

        [Fact]
        public void Spell_ChangeAllOfManyTexts_IsOneChangeOfTheDrawingAndOneUndoStep()
        {
            CadDocument document = Texts(40, out List<string> handles);

            CadCommandSession session = SpellChangeAll(document, "strucutral", "structural", out Func<int> changes);

            Assert.False(session.IsRunning);
            Assert.Equal(1, changes());
            Assert.Equal("SPELL", document.NextUndo.Name);

            for (int i = 0; i < handles.Count; i++)
            {
                Assert.Equal(
                    "The structural slab level " + i.ToString(CultureInfo.InvariantCulture),
                    Entity<DxfDBText>(document, handles[i]).TextString
                );
            }

            Assert.True(document.Undo());

            for (int i = 0; i < handles.Count; i++)
            {
                Assert.Equal(
                    "The strucutral slab level " + i.ToString(CultureInfo.InvariantCulture),
                    Entity<DxfDBText>(document, handles[i]).TextString
                );
            }

            Assert.True(document.Redo());
            Assert.Equal("The structural slab level 0", Entity<DxfDBText>(document, handles[0]).TextString);
        }

        [Fact]
        public void Spell_ChangeAllWhereTheGateRefusesOneText_ChangesTheOthers()
        {
            CadDocument document = Texts(10, out List<string> handles);
            string refused = handles[3];
            document.EditGate = new RefuseHandles(new[] { refused });

            SpellChangeAll(document, "strucutral", "structural", out _);

            foreach (string handle in handles)
            {
                string text = Entity<DxfDBText>(document, handle).TextString;
                Assert.Equal(handle == refused, text.Contains("strucutral"));
                Assert.Equal(handle != refused, text.Contains("structural"));
            }
        }

        #endregion

        #region QDIM

        private static CadDocument VerticalLines(int count, out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");
            handles = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 100.0, 0, 0), new GeoPoint3(i * 100.0, 200, 0));
                database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            return CadDocument.From(database, "verticals.dxf");
        }

        private static CadCommandSession QdimContinuous(
            CadDocument document,
            IReadOnlyList<string> handles,
            out Func<int> changes
        )
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            changes = CountChanges(document);
            Run(session, "QDIM", handles.ToArray(), Enter, "Continuous", P(handles.Count * 50.0, -60));
            return session;
        }

        [Fact]
        public void Qdim_ContinuousOfManyLines_IsOneChangeOfTheDrawingAndOneUndoStep()
        {
            CadDocument document = VerticalLines(30, out List<string> handles);
            int entities = document.EntityCount;

            CadCommandSession session = QdimContinuous(document, handles, out Func<int> changes);

            Assert.False(session.IsRunning);
            Assert.Equal(1, changes());
            Assert.Equal("QDIM", document.NextUndo.Name);
            List<DxfRotatedDimension> dimensions = All<DxfRotatedDimension>(document.ModelSpace);
            Assert.Equal(29, dimensions.Count);
            Assert.Equal(entities + 29, document.EntityCount);
            Assert.All(dimensions, d => Assert.Equal(100.0, d.Measurement, 6));
            Assert.All(dimensions, d => Assert.NotNull(d.DimAssoc));

            Assert.True(document.Undo());
            Assert.Empty(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(entities, document.EntityCount);

            Assert.True(document.Redo());
            Assert.Equal(29, All<DxfRotatedDimension>(document.ModelSpace).Count);
        }

        [Fact]
        public void Qdim_ContinuousOfManyLines_MakesTheDimensionsOneByOneMakes()
        {
            // The drawing the command makes is the same through its saved text however the edits are grouped.
            CadDocument document = VerticalLines(12, out List<string> handles);
            QdimContinuous(document, handles, out _);
            List<DxfRotatedDimension> dimensions = All<DxfRotatedDimension>(document.ModelSpace);

            Assert.Equal(11, dimensions.Count);
            Assert.Equal(
                dimensions.Count,
                dimensions.Select(d => d.Handle).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            );

            for (int i = 0; i < dimensions.Count; i++)
            {
                Assert.Equal(100.0, dimensions[i].Measurement, 6);
                Assert.Equal(i * 100.0, Math.Min(dimensions[i].XLine1Point.X, dimensions[i].XLine2Point.X), 6);
            }

            // A line moved after the command moves the dimensions tied to it.
            document.Selection.Set(new[] { handles[0] });
            CadCommandSession session = Session(document);
            Run(session, "MOVE", P(0, 0), P(-20, 0));
            Assert.Equal(120.0, dimensions[0].Measurement, 6);
        }

        [Fact]
        public void Qdim_RadiusOfLines_MakesNoDimensionAndLeavesNoStepAndNoChange()
        {
            CadDocument document = VerticalLines(3, out List<string> handles);
            CadUndoStep step = document.NextUndo;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Func<int> changes = CountChanges(document);
            Run(session, "QDIM", handles.ToArray(), Enter, "Radius", P(150, -60));

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(0, changes());
            Assert.Same(step, document.NextUndo);
        }

        #endregion
    }
}
