using System.Reflection;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The faces of a font collection (msgothic.ttc holds MS Gothic and MS PGothic in 9 MB) are read from one copy of the
    /// file's bytes, not one copy for each face.
    /// </summary>
    public sealed class TrueTypeCollectionBytesTests
    {
        private static byte[] BytesOf(string family)
        {
            object font = CadTextInk.Of(CadSpatialIndex.FaceNamed(family), false, false).TrueType;
            Assert.NotNull(font);
            return (byte[])
                font.GetType().GetField("_bytes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(font);
        }

        [InstalledFontFact("MS Gothic", "MS PGothic")]
        public void TwoFacesOfACollection_ShareTheFilesBytes()
        {
            byte[] gothic = BytesOf("MS Gothic");
            byte[] proportional = BytesOf("MS PGothic");

            Assert.Same(gothic, proportional);
        }
    }
}
