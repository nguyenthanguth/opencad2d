using System;
using System.IO;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The drawing with no window a tool's own tests run its commands in.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class HeadlessDrawingTests
    {
        private static int Count(Database database)
        {
            using Transaction tr = database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)
                tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);
            int count = 0;

            foreach (ObjectId id in space)
            {
                count++;
            }

            return count;
        }

        [Fact]
        public void Load_GivesTheCommands_AndRunAnswersThem()
        {
            using var drawing = new HeadlessDrawing();

            drawing.Load(typeof(SampleTool.Commands).Assembly);
            string said = drawing.Run("TT", "1,2");

            Assert.False(drawing.IsRunning, said);
            Assert.Contains("Got (1,2,0)", said);
        }

        [Fact]
        public void Run_WhereAQuestionIsLeft_SaysSoAndEscEndsIt()
        {
            using var drawing = new HeadlessDrawing();
            drawing.Load(typeof(SampleTool.Commands).Assembly);

            drawing.Run("TWO", "0,0");
            Assert.True(drawing.IsRunning);
            drawing.Run("\u001b");

            Assert.False(drawing.IsRunning);
        }

        [Fact]
        public void WhatIsMadeInTheDrawing_IsSavedAndOpensAgain()
        {
            string file = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "m21-" + Guid.NewGuid().ToString("N") + ".dwg"
            );

            try
            {
                using (var drawing = new HeadlessDrawing())
                {
                    using (Transaction tr = drawing.Database.TransactionManager.StartTransaction())
                    {
                        var space = (BlockTableRecord)
                            tr.GetObject(
                                SymbolUtilityServices.GetBlockModelSpaceId(drawing.Database),
                                OpenMode.ForWrite
                            );
                        var line = new Line(new Point3d(0, 0, 0), new Point3d(30, 40, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        tr.Commit();
                    }

                    Assert.Equal(1, Count(drawing.Database));
                    drawing.Database.SaveAs(file, DwgVersion.Current);
                }

                using var again = new HeadlessDrawing(file);
                Assert.Equal(1, Count(again.Database));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void WhatAToolKeeps_DoesNotGoToTheUsersSettings()
        {
            string before = ApplicationServices.ToolSettings.Folder;

            try
            {
                ApplicationServices.ToolSettings.Folder = null;
                using var drawing = new HeadlessDrawing();
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

                Assert.False(
                    ApplicationServices.ToolSettings.Folder.StartsWith(appData, StringComparison.OrdinalIgnoreCase),
                    ApplicationServices.ToolSettings.Folder
                );
            }
            finally
            {
                ApplicationServices.ToolSettings.Folder = before;
            }
        }

        [Fact]
        public void AWorkingDatabaseATestsToolSet_DoesNotOutliveItsDrawing()
        {
            using (var first = new HeadlessDrawing())
            {
                HostApplicationServices.WorkingDatabase = first.Database;
            }

            using var second = new HeadlessDrawing();
            second.Load(typeof(SampleTool.Commands).Assembly);
            second.Run("COUNT");

            Assert.Null(HostApplicationServices.WorkingDatabase);
        }

        [Fact]
        public void Load_OfAnAssemblyWithNoCommand_IsRefusedWithWords()
        {
            using var drawing = new HeadlessDrawing();

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                drawing.Load(typeof(FactAttribute).Assembly)
            );

            Assert.Contains("no command", refused.Message);
        }
    }
}
