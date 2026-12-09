using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit56 group parity rows (H4, M2, M3, M7, M8, L2),
    /// verified against AutoCAD 2021 headless accoreconsole transcripts.
    /// </summary>
    public sealed class Audit56GroupParityTests
    {
        private static CadDocument WithLines(int count, out string[] handles)
        {
            var db = new DxfDatabase("AC1027");
            handles = new string[count];

            for (int i = 0; i < count; i++)
            {
                var line = new DxfLine(new GeoPoint3(0, i * 10, 0), new GeoPoint3(10, i * 10, 0));
                db.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
            }

            return CadDocument.From(db, "audit56-groups.dxf");
        }

        private static string[] Members(CadDocument document, string groupName) =>
            ((DxfGroup)document.Database.GroupDictionary.GetAt(groupName))
                .GetAllEntityIds()
                .Select(e => e.Handle)
                .ToArray();

        private static List<DxfGroup> AnonymousGroups(CadDocument document) =>
            document
                .Groups()
                .Where(g => g.IsAnonymous || g.Name.StartsWith("*", StringComparison.Ordinal))
                .OrderBy(g => g.Name, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void H4_CopyMirrorRotateScaleCopy_OfWholeSelectableGroup_CreatesAnonymousGroupAndPreservesOrder()
        {
            CadDocument doc = WithLines(5, out string[] h);
            CadCommandSession session = Session(doc);

            // Create named group GA, reverse its order to [h1, h0], and verify COPY preserves member order.
            Run(session, "-GROUP", "_C", "GA", "Desc GA", new[] { h[0] }, new[] { h[1] }, Enter);
            Run(session, "-GROUP", "_O", "GA", "_R");
            Assert.Equal(new[] { h[1], h[0] }, Members(doc, "GA"));

            // (a) COPY whole group with PICKSTYLE=1 (picking 1 line selects both) -> creates *A1 (anon, selectable, empty desc).
            doc.PickStyle = 1;
            Run(session, "COPY", new[] { h[0] }, Enter, "0,0", "100,0", Enter);

            List<DxfGroup> anons = AnonymousGroups(doc);
            DxfGroup a1 = Assert.Single(anons);
            Assert.Equal("*A1", a1.Name);
            Assert.True(a1.IsAnonymous);
            Assert.True(a1.Selectable);
            Assert.Equal(string.Empty, a1.Description);
            DxfEntity[] a1Members = a1.GetAllEntityIds();
            Assert.Equal(2, a1Members.Length);
            Near(new GeoPoint3(100, 10, 0), ((DxfLine)a1Members[0]).StartPoint, Tolerance.Default.EqualPoint);
            Near(new GeoPoint3(100, 0, 0), ((DxfLine)a1Members[1]).StartPoint, Tolerance.Default.EqualPoint);

            // (b) Undo COPY removes *A1; Redo restores *A1.
            Assert.True(doc.Undo());
            Assert.Empty(AnonymousGroups(doc));
            Assert.True(doc.Redo());
            Assert.Single(AnonymousGroups(doc));

            // (c) COPY partial group (PICKSTYLE=0, 1 of 2 members) -> no new anonymous group.
            doc.PickStyle = 0;
            Run(session, "COPY", new[] { h[0] }, Enter, "0,0", "200,0", Enter);
            Assert.Single(AnonymousGroups(doc));

            // (d) COPY whole group with PICKSTYLE=0 (manual selection of both) -> creates *A2.
            Run(session, "COPY", new[] { h[0], h[1] }, Enter, "0,0", "300,0", Enter);
            Assert.Equal(2, AnonymousGroups(doc).Count);

            // (e) COPY Multiple (2 displacements) -> creates 2 separate anonymous groups (*A3 and *A4).
            Run(session, "COPY", new[] { h[0], h[1] }, Enter, "0,0", "400,0", "500,0", Enter);
            Assert.Equal(4, AnonymousGroups(doc).Count);

            // (f) MIRROR (keep source), ROTATE Copy, SCALE Copy -> each creates a new anonymous group.
            Run(session, "MIRROR", new[] { h[0], h[1] }, Enter, "50,0", "50,10", "_N");
            Assert.Equal(5, AnonymousGroups(doc).Count);

            Run(session, "ROTATE", new[] { h[0], h[1] }, Enter, "0,0", "_C", "90");
            Assert.Equal(6, AnonymousGroups(doc).Count);

            Run(session, "SCALE", new[] { h[0], h[1] }, Enter, "0,0", "_C", "2");
            Assert.Equal(7, AnonymousGroups(doc).Count);
        }

        [Fact]
        public void H4_Copy_SkipsNonSelectableGroupAndFrozenPartialGroup_AndCopiesOverlappingGroups()
        {
            CadDocument doc = WithLines(5, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            // Non-selectable group GNON = {h2, h3}: copying all members must NOT create an anonymous group.
            Run(session, "-GROUP", "_C", "GNON", "NonSel", new[] { h[2], h[3] }, Enter);
            Run(session, "-GROUP", "_S", "GNON", "_Y");
            Assert.False(((DxfGroup)doc.Database.GroupDictionary.GetAt("GNON")).Selectable);
            Run(session, "COPY", new[] { h[2], h[3] }, Enter, "0,0", "100,0", Enter);
            Assert.Empty(AnonymousGroups(doc));

            // Overlapping selectable groups GA={h0, h1} and GB={h1, h2}: copying h0,h1,h2 creates 2 anonymous groups.
            Run(session, "-GROUP", "_C", "GA", "A", new[] { h[0], h[1] }, Enter);
            Run(session, "-GROUP", "_C", "GB", "B", new[] { h[1], h[2] }, Enter);
            Run(session, "COPY", new[] { h[0], h[1], h[2] }, Enter, "0,0", "200,0", Enter);
            Assert.Equal(2, AnonymousGroups(doc).Count);

            // Group GFRZ with 1 member on a frozen layer: PICKSTYLE=1 pick copies only the thawed member -> no new group.
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LFRZ" });
            Entity<DxfLine>(doc, h[4]).Layer = "LFRZ";
            Run(session, "-GROUP", "_C", "GFRZ", "WithFrozen", new[] { h[3], h[4] }, Enter);
            doc.Database.LayerTable["LFRZ"].IsFrozen = true;
            doc.PickStyle = 1;
            Run(session, "COPY", new[] { h[3] }, Enter, "0,0", "300,0", Enter);
            Assert.Equal(2, AnonymousGroups(doc).Count);
        }

        [Fact]
        public void H4_CopyArray_CopyToLayer_GripCopy_AndCadEditorCopy_CreateAnonymousGroupsAndPreserveOrder()
        {
            CadDocument doc = WithLines(4, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            // Create named group GA with reversed member order [h1, h0] and destination layer LX.
            Run(session, "-GROUP", "_C", "GA", "Desc GA", new[] { h[0] }, new[] { h[1] }, Enter);
            Run(session, "-GROUP", "_O", "GA", "_R");
            Assert.Equal(new[] { h[1], h[0] }, Members(doc, "GA"));
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LX" });

            // (a) COPY Array of 3 of GA creates 2 new anonymous selectable groups (*A1, *A2) with preserved order.
            Run(session, "COPY", new[] { h[0], h[1] }, Enter, "0,0", "_A", "3", "100,0", Enter);
            List<DxfGroup> afterArray = AnonymousGroups(doc);
            Assert.Equal(2, afterArray.Count);
            Assert.All(afterArray, g =>
            {
                Assert.True(g.IsAnonymous);
                Assert.True(g.Selectable);
                Assert.Equal(string.Empty, g.Description);
                Assert.Equal(2, g.NumEntities);
            });
            Near(
                new GeoPoint3(100, 10, 0),
                ((DxfLine)afterArray[0].GetAllEntityIds()[0]).StartPoint,
                Tolerance.Default.EqualPoint
            );
            Near(
                new GeoPoint3(100, 0, 0),
                ((DxfLine)afterArray[0].GetAllEntityIds()[1]).StartPoint,
                Tolerance.Default.EqualPoint
            );
            Near(
                new GeoPoint3(200, 10, 0),
                ((DxfLine)afterArray[1].GetAllEntityIds()[0]).StartPoint,
                Tolerance.Default.EqualPoint
            );
            Near(
                new GeoPoint3(200, 0, 0),
                ((DxfLine)afterArray[1].GetAllEntityIds()[1]).StartPoint,
                Tolerance.Default.EqualPoint
            );

            // (b) -COPYTOLAYER of GA creates another selectable anonymous group whose members are placed on layer LX.
            Run(session, "-COPYTOLAYER", new[] { h[0], h[1] }, Enter, "LX", Enter);
            List<DxfGroup> afterLayerCopy = AnonymousGroups(doc);
            Assert.Equal(3, afterLayerCopy.Count);
            DxfEntity[] layerCopyMembers = afterLayerCopy[2].GetAllEntityIds();
            Assert.Equal(2, layerCopyMembers.Length);
            Assert.All(layerCopyMembers, m => Assert.Equal("LX", m.Layer));
            Near(new GeoPoint3(0, 10, 0), ((DxfLine)layerCopyMembers[0]).StartPoint, Tolerance.Default.EqualPoint);
            Near(new GeoPoint3(0, 0, 0), ((DxfLine)layerCopyMembers[1]).StartPoint, Tolerance.Default.EqualPoint);

            // (c) Grip MOVE Copy of GA creates another selectable anonymous group preserving member order.
            doc.Selection.Set(new[] { h[0], h[1] });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(h[0], 0) }));
            Run(session, Enter, "_C", "0,50", Enter);
            doc.Selection.Clear();
            List<DxfGroup> afterGripCopy = AnonymousGroups(doc);
            Assert.Equal(4, afterGripCopy.Count);
            DxfEntity[] gripMembers = afterGripCopy[3].GetAllEntityIds();
            Assert.Equal(2, gripMembers.Length);
            Near(new GeoPoint3(0, 60, 0), ((DxfLine)gripMembers[0]).StartPoint, Tolerance.Default.EqualPoint);
            Near(new GeoPoint3(0, 50, 0), ((DxfLine)gripMembers[1]).StartPoint, Tolerance.Default.EqualPoint);

            // (d) Public CadEditor.Copy of GA creates another selectable anonymous group preserving member order.
            IReadOnlyList<DxfLine> editorCopies = session.Editor.Copy(
                new[] { Entity<DxfLine>(doc, h[0]), Entity<DxfLine>(doc, h[1]) },
                new GeoVector2(0, 100)
            );
            Assert.Equal(2, editorCopies.Count);
            List<DxfGroup> afterEditorCopy = AnonymousGroups(doc);
            Assert.Equal(5, afterEditorCopy.Count);
            DxfEntity[] editorMembers = afterEditorCopy[4].GetAllEntityIds();
            Assert.Equal(2, editorMembers.Length);
            Near(new GeoPoint3(0, 110, 0), ((DxfLine)editorMembers[0]).StartPoint, Tolerance.Default.EqualPoint);
            Near(new GeoPoint3(0, 100, 0), ((DxfLine)editorMembers[1]).StartPoint, Tolerance.Default.EqualPoint);

            // (e) Copying ungrouped objects or a partial group creates no new anonymous group, while copying a full
            // selectable group whose members lack {ACAD_REACTORS} (as some third-party DXF writers emit) still creates *A1.
            session.Editor.Copy(
                new[] { Entity<DxfLine>(doc, h[2]), Entity<DxfLine>(doc, h[3]) },
                new GeoVector2(0, 200)
            );
            session.Editor.Copy(new[] { Entity<DxfLine>(doc, h[0]) }, new GeoVector2(0, 300));
            Assert.Equal(5, AnonymousGroups(doc).Count);

            CadDocument strippedSource = WithLines(3, out string[] sh);
            CadCommandSession strippedSourceSession = Session(strippedSource);
            Run(strippedSourceSession, "-GROUP", "_C", "GA", "A", new[] { sh[0], sh[1] }, Enter);
            string groupHandle = ((DxfGroup)strippedSource.Database.GroupDictionary.GetAt("GA")).Handle;
            string reactorBlock = "102\n{ACAD_REACTORS\n330\n" + groupHandle + "\n102\n}\n";
            string rawDxf = strippedSource.Database.ToText().Replace("\r\n", "\n");
            Assert.Contains(reactorBlock, rawDxf);
            CadDocument noReactorsDoc = CadDocument.From(
                DxfDatabase.Parse(rawDxf.Replace(reactorBlock, string.Empty)),
                "noreactors.dxf"
            );
            Assert.Empty(noReactorsDoc.FindEntity(sh[0]).GetPersistentReactorIds());
            Assert.Equal(2, ((DxfGroup)noReactorsDoc.Database.GroupDictionary.GetAt("GA")).NumEntities);
            CadCommandSession noReactorsSession = Session(noReactorsDoc);
            noReactorsDoc.PickStyle = 0;
            Run(noReactorsSession, "COPY", new[] { sh[0], sh[1] }, Enter, "0,0", "100,0", Enter);
            DxfGroup copiedNoReactors = Assert.Single(AnonymousGroups(noReactorsDoc));
            Assert.Equal("*A1", copiedNoReactors.Name);
            Assert.Equal(2, copiedNoReactors.NumEntities);
        }

        [Fact]
        public void M2_Group_SameObjectSet_PromptsConfirmationAndMatchesAutoCad2021()
        {
            CadDocument doc = WithLines(4, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            Run(session, "GROUP", "N", "GA", new[] { h[0], h[1] }, Enter);
            Assert.Single(doc.Groups());

            // Selecting same objects (reverse order) triggers exact AutoCAD 2021 prompt and refuses invalid answers.
            Run(session, "GROUP", new[] { h[1], h[0] }, Enter);
            Assert.Equal(
                "A group with same objects already exists.  Create a new group anyway? [Yes/No]: <N>:",
                session.PromptText
            );
            int beforeInvalid = session.History.Count;
            Run(session, "BOGUS");
            Assert.Contains("Yes or No, please.", session.History.Skip(beforeInvalid));
            Assert.Equal(
                "A group with same objects already exists.  Create a new group anyway? [Yes/No]: <N>:",
                session.PromptText
            );

            // Default Enter (<N>) declines silently without creating a group.
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Single(doc.Groups());

            // Explicit Yes creates an unnamed group with "Unnamed group has been created.".
            int beforeYes = session.History.Count;
            Run(session, "GROUP", new[] { h[0], h[1] }, Enter, "_Y");
            Assert.Contains("Unnamed group has been created.", session.History.Skip(beforeYes));
            Assert.Equal(2, doc.Groups().Count);

            // Named GROUP with same objects also prompts; Yes creates named group.
            int beforeNamed = session.History.Count;
            Run(session, "GROUP", "_N", "GDUP", new[] { h[0], h[1] }, Enter);
            Assert.Equal(
                "A group with same objects already exists.  Create a new group anyway? [Yes/No]: <N>:",
                session.PromptText
            );
            Run(session, "_Y");
            Assert.Contains("Group \"GDUP\" has been created.", session.History.Skip(beforeNamed));
            Assert.True(doc.Database.GroupDictionary.Contains("GDUP"));

            // PICKFIRST pre-selection of same objects also prompts.
            doc.Selection.Set(new[] { h[0], h[1] });
            Run(session, "GROUP");
            Assert.Equal(
                "A group with same objects already exists.  Create a new group anyway? [Yes/No]: <N>:",
                session.PromptText
            );
            Run(session, "_N");
            Assert.Equal(3, doc.Groups().Count);

            // Unselectable group with same objects also triggers the prompt.
            Run(session, "-GROUP", "_C", "GNON", "", new[] { h[2], h[3] }, Enter);
            Run(session, "-GROUP", "_S", "GNON", "_Y");
            Run(session, "GROUP", new[] { h[2], h[3] }, Enter);
            Assert.Equal(
                "A group with same objects already exists.  Create a new group anyway? [Yes/No]: <N>:",
                session.PromptText
            );
            Run(session, "_N");

            // -GROUP Create does NOT prompt for duplicate object sets.
            Run(session, "-GROUP", "_C", "GDASH", "", new[] { h[0], h[1] }, Enter);
            Assert.False(session.IsRunning);
            Assert.True(doc.Database.GroupDictionary.Contains("GDASH"));
        }

        [Fact]
        public void M3_UngroupAndGroupEdit_LoopOnNonMemberWithExactMessageAndSupportHiddenPrevious()
        {
            CadDocument doc = WithLines(5, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            Run(session, "-GROUP", "_C", "G1", "", new[] { h[0], h[1] }, Enter);
            Run(session, "-GROUP", "_C", "G2", "", new[] { h[2], h[3] }, Enter);

            // (a) UNGROUP pick non-member writes "Object is not a member of a group." and loops to "Select group or [Name]:".
            int before = session.History.Count;
            Run(session, "UNGROUP", new[] { h[4] });
            Assert.Contains("Object is not a member of a group.", session.History.Skip(before));
            Assert.Equal("Select group or [Name]:", session.PromptText);

            // (b) Invalid text at UNGROUP writes "Expects a point or ALL/Previous".
            before = session.History.Count;
            Run(session, "BADTEXT");
            string[] invalidOut = session.History.Skip(before).ToArray();
            Assert.Contains("*Invalid selection*", invalidOut);
            Assert.Contains("Expects a point or ALL/Previous", invalidOut);
            Assert.Equal("Select group or [Name]:", session.PromptText);
            Run(session, Enter);

            // (c) UNGROUP Previous with non-member loops; with grouped selection explodes the first group.
            Run(session, "SELECT", new[] { h[4] }, Enter);
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "UNGROUP", "_P");
            Assert.Contains("Object is not a member of a group.", session.History.Skip(before));
            Assert.Equal("Select group or [Name]:", session.PromptText);
            Run(session, Enter);

            Run(session, "SELECT", new[] { h[0] }, new[] { h[2] }, Enter);
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "UNGROUP", "_P");
            Assert.False(session.IsRunning);
            Assert.Contains("Group G1 exploded.", session.History.Skip(before));
            Assert.False(doc.Database.GroupDictionary.Contains("G1"));
            Assert.True(doc.Database.GroupDictionary.Contains("G2"));

            // (d) UNGROUP with PICKFIRST non-member writes "Object is not a member of a group." and asks "Select group or [Name]:".
            doc.Selection.Set(new[] { h[4] });
            before = session.History.Count;
            Run(session, "UNGROUP");
            Assert.Contains("Object is not a member of a group.", session.History.Skip(before));
            Assert.Equal("Select group or [Name]:", session.PromptText);
            Run(session, Enter);
            doc.Selection.Clear();

            // (e) GROUPEDIT non-member writes "Object is not a member of a group.", invalid text writes "Expects a point or Previous", and _P edits previous group.
            before = session.History.Count;
            Run(session, "GROUPEDIT", new[] { h[4] });
            Assert.Contains("Object is not a member of a group.", session.History.Skip(before));
            Assert.Equal("Select group or [Name]:", session.PromptText);

            before = session.History.Count;
            Run(session, "BADTEXT");
            Assert.Contains("Expects a point or Previous", session.History.Skip(before));

            Run(session, Enter);
            Run(session, "SELECT", new[] { h[2] }, Enter);
            doc.Selection.Clear();
            Run(session, "GROUPEDIT", "_P");
            Assert.Equal("Enter an option [Add objects/Remove objects/REName]:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void M3_UngroupAndGroupEditPrevious_ChecksFirstObjectOnlyAndReportsEmptyPrevious()
        {
            CadDocument doc = WithLines(5, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            Run(session, "-GROUP", "_C", "GA", "A", new[] { h[0], h[1] }, Enter);
            Run(session, "-GROUP", "_C", "GB", "B", new[] { h[3], h[4] }, Enter);

            // Previous = [h2 (ungrouped), h0 (in GA)]: UNGROUP _P looks only at h2 -> GA kept, re-prompts.
            Run(session, "SELECT", new[] { h[2] }, new[] { h[0] }, Enter);
            doc.Selection.Clear();
            int before = session.History.Count;
            Run(session, "UNGROUP", "_P");
            Assert.Equal("Select group or [Name]:", session.PromptText);
            Assert.Contains("Object is not a member of a group.", session.History.Skip(before));
            Assert.True(doc.Database.GroupDictionary.Contains("GA"));
            Run(session, Enter);

            // Previous = [h2 (ungrouped), h0 (in GA)]: GROUPEDIT _P also looks only at h2 -> re-prompts, does not open GA.
            before = session.History.Count;
            Run(session, "GROUPEDIT", "_P");
            Assert.Equal("Select group or [Name]:", session.PromptText);
            Assert.Contains("Object is not a member of a group.", session.History.Skip(before));
            Run(session, Enter);

            // Empty previous selection (fresh session): both UNGROUP _P and GROUPEDIT _P write "No previous selection set." and re-prompt.
            CadCommandSession fresh = Session(doc);
            before = fresh.History.Count;
            Run(fresh, "UNGROUP", "_P");
            Assert.Contains("No previous selection set.", fresh.History.Skip(before));
            Assert.Equal("Select group or [Name]:", fresh.PromptText);
            Run(fresh, Enter);

            before = fresh.History.Count;
            Run(fresh, "GROUPEDIT", "_P");
            Assert.Contains("No previous selection set.", fresh.History.Skip(before));
            Assert.Equal("Select group or [Name]:", fresh.PromptText);
            Run(fresh, Enter);

            // Previous = [h0 (in GA), h3 (in GB)]: GROUPEDIT _P edits GA (first object), not GB.
            Run(session, "SELECT", new[] { h[0] }, new[] { h[3] }, Enter);
            doc.Selection.Clear();
            Run(session, "GROUPEDIT", "_P", "_REN");
            Assert.Equal("Enter a new name for group or [?] <GA>:", session.PromptText);
            Run(session, Esc);

            // Previous = [h0 (in GA), h2 (ungrouped)]: UNGROUP _P explodes GA (first object) and leaves GB.
            Run(session, "SELECT", new[] { h[0] }, new[] { h[2] }, Enter);
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "UNGROUP", "_P");
            Assert.False(session.IsRunning);
            Assert.Contains("Group GA exploded.", session.History.Skip(before));
            Assert.False(doc.Database.GroupDictionary.Contains("GA"));
            Assert.True(doc.Database.GroupDictionary.Contains("GB"));
        }

        [Fact]
        public void M7_QuestionMarkAsksPatternAndDuplicateNamesMatchAutoCad2021()
        {
            CadDocument doc = WithLines(3, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            Run(session, "-GROUP", "_C", "GX", "X desc", new[] { h[0] }, Enter);
            Run(session, "-GROUP", "_C", "GY", "Y desc", new[] { h[1] }, Enter);

            // (a) '?' at GROUP -> Name, -GROUP Create, -GROUP Add, -GROUP REName (both prompts), UNGROUP -> Name, GROUPEDIT -> REName asks "Enter group name(s) to list <*>:".
            Run(session, "GROUP", "_N", "?");
            Assert.Equal("Enter group name(s) to list <*>:", session.PromptText);
            int before = session.History.Count;
            Run(session, "GX");
            Assert.Contains("  GX                              Yes", session.History.Skip(before));
            Assert.DoesNotContain("  GY                              Yes", session.History.Skip(before));
            Assert.Equal("Enter a group name or [?]:", session.PromptText);

            // (b) GROUP -> Name duplicate prints "Group GX already exists." without quotes.
            before = session.History.Count;
            Run(session, "GX");
            Assert.Contains("Group GX already exists.", session.History.Skip(before));
            Assert.DoesNotContain("Group \"GX\" already exists.", session.History.Skip(before));
            Run(session, Esc);

            // '?' at -GROUP Create
            Run(session, "-GROUP", "_C", "?");
            Assert.Equal("Enter group name(s) to list <*>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter a group name or [?]:", session.PromptText);
            Run(session, Esc);

            // '?' at -GROUP Add and UNGROUP -> Name
            Run(session, "-GROUP", "_A", "?");
            Assert.Equal("Enter group name(s) to list <*>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter a group name or [?]:", session.PromptText);
            Run(session, Esc);

            Run(session, "UNGROUP", "_N", "?");
            Assert.Equal("Enter group name(s) to list <*>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter a group name or [?]:", session.PromptText);
            Run(session, Esc);

            // '?' at GROUPEDIT -> REName and duplicate name without quotes
            Run(session, "GROUPEDIT", "_N", "GX", "_REN", "?");
            Assert.Equal("Enter group name(s) to list <*>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter a new name for group or [?] <GX>:", session.PromptText);

            before = session.History.Count;
            Run(session, "GY");
            Assert.Contains("Group GY already exists.", session.History.Skip(before));
            Assert.DoesNotContain("Group \"GY\" already exists.", session.History.Skip(before));
            Assert.Equal("Enter a new name for group or [?] <GX>:", session.PromptText);
            Run(session, Esc);

            // (c) -GROUP REName to existing group name exits silently keeping old group unchanged.
            before = session.History.Count;
            Run(session, "-GROUP", "_REN", "GX", "GY");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(before), l => l.Contains("already exists"));
            Assert.True(doc.Database.GroupDictionary.Contains("GX"));
            Assert.True(doc.Database.GroupDictionary.Contains("GY"));
        }

        [Fact]
        public void M8_GroupUnnamedAndEmptyMessages_AndGroupEditRenameAnonymousPrompt()
        {
            CadDocument doc = WithLines(2, out string[] h);
            CadCommandSession session = Session(doc);

            // (a) GROUP with empty selection prints "Nothing selected, no group created.".
            int before = session.History.Count;
            Run(session, "GROUP", Enter);
            Assert.False(session.IsRunning);
            Assert.Contains("Nothing selected, no group created.", session.History.Skip(before));
            Assert.Empty(doc.Groups());

            // GROUP with Name set then empty selection also prints "Nothing selected, no group created.".
            before = session.History.Count;
            Run(session, "GROUP", "_N", "GEMPTY", Enter);
            Assert.False(session.IsRunning);
            Assert.Contains("Nothing selected, no group created.", session.History.Skip(before));
            Assert.Empty(doc.Groups());

            // (b) GROUP unnamed prints "Unnamed group has been created.".
            before = session.History.Count;
            Run(session, "GROUP", new[] { h[0], h[1] }, Enter);
            Assert.Contains("Unnamed group has been created.", session.History.Skip(before));
            Assert.DoesNotContain("Group \"*A1\" has been created.", session.History.Skip(before));

            // (c) GROUPEDIT -> REName on anonymous *A1 omits <*A1> default (space before colon).
            Run(session, "GROUPEDIT", "_N", "*A1", "_REN");
            Assert.Equal("Enter a new name for group or [?] :", session.PromptText);
            Run(session, "NAMED_A1");
            Assert.False(session.IsRunning);
            Assert.True(doc.Database.GroupDictionary.Contains("NAMED_A1"));
            Assert.False(((DxfGroup)doc.Database.GroupDictionary.GetAt("NAMED_A1")).IsAnonymous);
        }

        [Fact]
        public void L2_ChooseGroupNoColon_DashGroupAddDuplicatesAndRemoveTotals()
        {
            CadDocument doc = WithLines(5, out string[] h);
            CadCommandSession session = Session(doc);
            doc.PickStyle = 0;

            Run(session, "-GROUP", "_C", "GA", "", new[] { h[0], h[1] }, Enter);
            Run(session, "-GROUP", "_C", "GB", "", new[] { h[1], h[2] }, Enter);

            // (a) ChooseGroup prompt has NO trailing colon in both UNGROUP and GROUPEDIT.
            Run(session, "UNGROUP", new[] { h[1] });
            Assert.Equal("Object is a member of more than one group [Accept/Next] <Accept>", session.PromptText);
            Run(session, Esc);

            Run(session, "GROUPEDIT", new[] { h[1] });
            Assert.Equal("Object is a member of more than one group [Accept/Next] <Accept>", session.PromptText);
            Run(session, Esc);

            // (b) -GROUP Add reports existing group members as duplicates immediately and tracks total on pick 2+.
            // GA has {h0, h1} (2 members).
            Run(session, "-GROUP", "_A", "GA");
            int before = session.History.Count;
            session.FeedSelection(new[] { h[0] });
            Assert.Equal("1 found (1 duplicate)", session.History.Skip(before).Last());

            before = session.History.Count;
            session.FeedSelection(new[] { h[2] });
            Assert.Equal("1 found, 3 total", session.History.Skip(before).Last());

            before = session.History.Count;
            session.FeedSelection(new[] { h[2] });
            Assert.Equal("1 found (1 duplicate), 3 total", session.History.Skip(before).Last());

            before = session.History.Count;
            session.FeedSelection(new[] { h[3] });
            Assert.Equal("1 found, 4 total", session.History.Skip(before).Last());
            Run(session, Enter);
            Assert.Equal(4, Members(doc, "GA").Length);

            // -GROUP Add picking only an existing member reports duplicate immediately and "Nothing selected." on Enter.
            before = session.History.Count;
            Run(session, "-GROUP", "_A", "GA", new[] { h[0] }, Enter);
            string[] addDupOnly = session.History.Skip(before).ToArray();
            Assert.Contains("1 found (1 duplicate)", addDupOnly);
            Assert.Contains("Nothing selected.", addDupOnly);

            // (c) -GROUP Remove prints remaining member count as ", N total" on pick 2+.
            // GA has 4 members {h0, h1, h2, h3}.
            Run(session, "-GROUP", "_R", "GA");
            before = session.History.Count;
            session.FeedSelection(new[] { h[0] });
            Assert.Equal("1 found, 1 removed", session.History.Skip(before).Last());

            before = session.History.Count;
            session.FeedSelection(new[] { h[1] });
            Assert.Equal("1 found, 1 removed, 2 total", session.History.Skip(before).Last());

            before = session.History.Count;
            session.FeedSelection(new[] { h[4] });
            Assert.Equal("1 found, unable to remove, 2 total", session.History.Skip(before).Last());

            before = session.History.Count;
            session.FeedSelection(new[] { h[2] });
            Assert.Equal("1 found, 1 removed, 1 total", session.History.Skip(before).Last());
            Run(session, Enter);
            Assert.Equal(new[] { h[3] }, Members(doc, "GA"));
        }
    }
}
