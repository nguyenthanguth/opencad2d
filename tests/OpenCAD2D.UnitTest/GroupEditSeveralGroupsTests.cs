using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GROUPEDIT on an object that is in more than one group asks "Object is a member of more than one group [Accept/Next]
    /// &lt;Accept&gt;" as AutoCAD 2021 does (checked in accoreconsole, probe c1 of the P2 batch: with the line in A and B, Accept
    /// went on to edit A alone), the groups offered by name, as UNGROUP offers them; Next goes on to the next group, round again.
    /// </summary>
    public class GroupEditSeveralGroupsTests
    {
        private const string Question = "Object is a member of more than one group [Accept/Next] <Accept>:";

        /// <summary>A plan with G2 holding A1 and A3 made first, then G1 holding A1 and A2: A1 is in both, G1 sorting first.</summary>
        private static CadDocument WithTwoGroups()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "-GROUP", "Create", "G2", "Second", new[] { "A1", "A3" }, Enter);
            Run(session, "-GROUP", "Create", "G1", "First", new[] { "A1", "A2" }, Enter);
            return document;
        }

        [Fact]
        public void AnObjectInTwoGroups_AsksAcceptOrNext_AndAcceptEditsTheFirstByName()
        {
            CadDocument document = WithTwoGroups();
            CadCommandSession session = Session(document);

            Run(session, "GROUPEDIT", new[] { "A1" });
            Assert.Equal(Question, session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter an option [Add objects/Remove objects/REName]:", session.PromptText);
            Run(session, "REName", "BEAMS", Enter);

            Assert.False(session.IsRunning);
            Assert.True(document.Database.GroupDictionary.Contains("BEAMS"));
            Assert.False(document.Database.GroupDictionary.Contains("G1"));
            Assert.True(document.Database.GroupDictionary.Contains("G2"));
        }

        [Fact]
        public void Next_GoesOnToTheNextGroup_AndAcceptEditsThatOne()
        {
            CadDocument document = WithTwoGroups();
            CadCommandSession session = Session(document);

            Run(session, "GROUPEDIT", new[] { "A1" }, "Next");
            Assert.Equal(Question, session.PromptText);
            Run(session, Enter);
            Run(session, "REName", "BEAMS", Enter);

            Assert.True(document.Database.GroupDictionary.Contains("G1"));
            Assert.False(document.Database.GroupDictionary.Contains("G2"));
            Assert.True(document.Database.GroupDictionary.Contains("BEAMS"));
        }

        [Fact]
        public void Next_PastTheLastGroup_GoesRoundToTheFirst()
        {
            CadDocument document = WithTwoGroups();
            CadCommandSession session = Session(document);

            Run(session, "GROUPEDIT", new[] { "A1" }, "Next", "Next", Enter, "REName", "BEAMS", Enter);

            Assert.False(document.Database.GroupDictionary.Contains("G1"));
            Assert.True(document.Database.GroupDictionary.Contains("G2"));
            Assert.True(document.Database.GroupDictionary.Contains("BEAMS"));
        }

        [Fact]
        public void AnObjectInOneGroup_IsNotAsked()
        {
            CadDocument document = WithTwoGroups();
            CadCommandSession session = Session(document);

            Run(session, "GROUPEDIT", new[] { "A2" });

            Assert.Equal("Enter an option [Add objects/Remove objects/REName]:", session.PromptText);
        }
    }
}
