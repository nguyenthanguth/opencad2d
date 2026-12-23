using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ARRAY of a leader and ERASE of many notes take about what a plain line takes: the handle of a leader's note is read
    /// from its record, not by asking for the note, which walks the entities of every block.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Wx1LeaderSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const int Lines = 100000;
        private const int Texts = 10000;

        private static DxfDatabase Full()
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < Lines; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, -100, 0), new GeoPoint3(i + 1, -100, 0)));
            }

            for (int i = 0; i < Texts; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Contents = "t",
                        Location = new GeoPoint3(i, -200, 0),
                        TextHeight = 1.0,
                    }
                );
            }

            return database;
        }

        private static double Seconds(Action action)
        {
            var clock = Stopwatch.StartNew();
            action();
            return clock.Elapsed.TotalSeconds;
        }

        [Fact]
        public void ArrayOfALeader_TakesAboutWhatArrayOfALineTakes()
        {
            CadDocument document = CadDocument.From(Full(), "full.dxf");
            CadCommandSession session = Run(Session(document), "LEADER", "0,0", "5,5", Enter, "Note", Enter);
            string leader = document.Database.ModelSpace.OfType<DxfLeader>().Single().Handle;
            string line = document.Database.ModelSpace.OfType<DxfLine>().First().Handle;

            double plain = Seconds(() => Run(session, "-ARRAY", new[] { line }, Enter, "R", "20", "30", "100", "100"));
            double led = Seconds(() => Run(session, "-ARRAY", new[] { leader }, Enter, "R", "20", "30", "100", "100"));

            Assert.Equal(600, document.Database.ModelSpace.OfType<DxfLeader>().Count());
            Assert.True(led < plain * 4 + 1.0, $"A leader took {led:0.00} s, a line {plain:0.00} s.");
        }

        [Fact]
        public void EraseOfManyNotes_TakesAboutWhatEraseOfAsManyTextsTakes()
        {
            const int Count = 600;
            CadDocument document = CadDocument.From(Full(), "full.dxf");
            CadCommandSession session = Run(Session(document), "LEADER", "0,0", "5,5", Enter, "Note", Enter);
            string[] pair =
            {
                document.Database.ModelSpace.OfType<DxfLeader>().Single().Handle,
                document.Database.ModelSpace.OfType<DxfMText>().Last().Handle,
            };
            Run(session, "-ARRAY", pair, Enter, "R", "20", "30", "100", "100");
            List<DxfLeader> leaders = document.Database.ModelSpace.OfType<DxfLeader>().ToList();
            string[] notes = leaders.Select(l => l.Annotation.Handle).ToArray();
            string[] texts = document
                .Database.ModelSpace.OfType<DxfMText>()
                .Where(t => t.Contents == "t")
                .Take(Count)
                .Select(t => t.Handle)
                .ToArray();

            double plain = Seconds(() => Run(session, "ERASE", texts, Enter));
            double led = Seconds(() => Run(session, "ERASE", notes, Enter));

            Assert.Equal(Count, notes.Length);
            Assert.All(leaders, l => Assert.Equal(DxfAnnotationType.NoAnnotation, l.AnnoType));
            Assert.True(led < plain * 4 + 1.0, $"The notes took {led:0.00} s, the texts {plain:0.00} s.");
        }
    }
}
