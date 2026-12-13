using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A justified TEXT sent to the app (fix3-txt1): AutoCAD draws it from its first point (group 10), so a program that left that point
    /// at the point the words stand about has it worked out in the app, and a program that sent a first point of its own, one read
    /// from an AutoCAD drawing, keeps it. A text it changes the words of and leaves the first point of has it worked out again; one
    /// whose colour it changes is left as it is.
    /// </summary>
    public class RemoteJustifiedTextTests
    {
        private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

        private static DxfDBText Centred(GeoPoint3 first, GeoPoint3 held, string words)
        {
            var text = new DxfDBText
            {
                Position = first,
                Height = 10.0,
                TextString = words,
            };
            text.Justify = DxfAttachmentPoint.MiddleCenter;
            text.AlignmentPoint = held;
            text.Position = first;
            return text;
        }

        private static (Harness harness, CadDocument document, CadRemoteDocument remote) Start()
        {
            var harness = new Harness();
            var host = new TestHost();
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A-101.dxf");
            host.Add(document);
            harness.Serve(host);
            return (harness, document, harness.Connect().Documents.Single());
        }

        [Fact]
        public void ATextSentWithItsFirstPointAtTheHeldPoint_HasItsFirstPointWorkedOutInTheApp()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                remote.Insert(Centred(new GeoPoint3(100, 50, 0), new GeoPoint3(100, 50, 0), "Words"));
                string handle = remote.CommitChanges().Single();

                var made = (DxfDBText)document.FindEntity(handle);
                Assert.Equal(100.0, made.AlignmentPoint.X, 9);
                Assert.True(
                    made.Position.X < 90.0,
                    "the first point is (" + made.Position.X + ", " + made.Position.Y + ")"
                );
            }
        }

        [Fact]
        public void ATextSentWithAFirstPointOfItsOwn_KeepsItBitForBit()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                var first = new GeoPoint3(83.21, 45.0, 0);
                remote.Insert(Centred(first, new GeoPoint3(100, 50, 0), "Words"));
                string handle = remote.CommitChanges().Single();

                var made = (DxfDBText)document.FindEntity(handle);
                Assert.Equal(Bits(83.21), Bits(made.Position.X));
                Assert.Equal(Bits(45.0), Bits(made.Position.Y));
            }
        }

        [Fact]
        public void ATextWhoseWordsAProgramChangesAndWhoseFirstPointItLeaves_HasItsFirstPointWorkedOutAgain()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                remote.Insert(Centred(new GeoPoint3(83.21, 45.0, 0), new GeoPoint3(100, 50, 0), "Words"));
                string handle = remote.CommitChanges().Single();
                var back = (DxfDBText)remote.GetObject(handle);
                back.TextString = "A much longer line of words";
                remote.Modify(back);
                remote.CommitChanges();

                var changed = (DxfDBText)document.FindEntity(handle);
                Assert.Equal("A much longer line of words", changed.TextString);
                Assert.True(
                    changed.Position.X < 70.0,
                    "the first point is (" + changed.Position.X + ", " + changed.Position.Y + ")"
                );
            }
        }

        [Fact]
        public void ATextWhoseWordsAndFirstPointAProgramChanges_KeepsTheFirstPointItSent()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                remote.Insert(Centred(new GeoPoint3(83.21, 45.0, 0), new GeoPoint3(100, 50, 0), "Words"));
                string handle = remote.CommitChanges().Single();
                var back = (DxfDBText)remote.GetObject(handle);
                back.TextString = "A much longer line of words";
                back.Position = new GeoPoint3(12.5, 45.0, 0);
                remote.Modify(back);
                remote.CommitChanges();

                var changed = (DxfDBText)document.FindEntity(handle);
                Assert.Equal(Bits(12.5), Bits(changed.Position.X));
            }
        }

        [Fact]
        public void ATextWhoseLayerAProgramChanges_IsLeftWhereItStood()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                remote.Insert(Centred(new GeoPoint3(83.21, 45.0, 0), new GeoPoint3(100, 50, 0), "Words"));
                string handle = remote.CommitChanges().Single();
                var back = (DxfDBText)remote.GetObject(handle);
                back.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                remote.Modify(back);
                remote.CommitChanges();

                var changed = (DxfDBText)document.FindEntity(handle);
                Assert.Equal(Bits(83.21), Bits(changed.Position.X));
                Assert.Equal(Bits(45.0), Bits(changed.Position.Y));
            }
        }
    }
}
