using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The favorites of the Blocks palette in the settings: a block as its drawing's path and its name, a folder as its
    /// path, kept in the order added, merged between two copies of the program and left alone by Reset.
    /// </summary>
    public sealed class GlobalSettingsFavoritesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "drawing",
            "uia-tests",
            Guid.NewGuid().ToString("N")
        );

        public GlobalSettingsFavoritesTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private static string[] Blocks(GlobalSettings settings) =>
            settings.FavoriteBlocks.Select(f => f.Path + "|" + f.Block).ToArray();

        [Fact]
        public void FavoritesAreAddedOnceInOrderAndTakenOffWhateverTheLettersCase()
        {
            var settings = new GlobalSettings();
            settings.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900");
            settings.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_700");
            settings.AddFavoriteBlock(@"d:\lib\doors.DWG", "door_900");
            settings.AddFavoriteFolder(@"D:\Lib");
            settings.AddFavoriteFolder(@"d:\lib");

            Assert.Equal(new[] { @"D:\Lib\Doors.dwg|DOOR_900", @"D:\Lib\Doors.dwg|DOOR_700" }, Blocks(settings));
            Assert.Equal(new[] { @"D:\Lib" }, settings.FavoriteFolders);
            Assert.True(settings.IsFavoriteBlock(@"D:\LIB\Doors.dwg", "Door_700"));
            Assert.True(settings.RemoveFavoriteBlock(@"D:\Lib\Doors.dwg", "door_900"));
            Assert.False(settings.RemoveFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900"));
            Assert.True(settings.RemoveFavoriteFolder(@"D:\LIB"));
            Assert.Empty(settings.FavoriteFolders);
            Assert.Throws<ArgumentException>(() => settings.AddFavoriteBlock(string.Empty, "A"));
            Assert.Throws<ArgumentException>(() => settings.AddFavoriteBlock(@"D:\a.dwg", " "));
            Assert.Throws<ArgumentException>(() => settings.AddFavoriteFolder(null));
        }

        [Fact]
        public void FavoritesAreWrittenToTheFileAndReadBack()
        {
            string path = Path.Combine(_folder, "settings.json");
            var settings = new GlobalSettings();
            settings.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900");
            settings.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_700");
            settings.AddFavoriteFolder(@"D:\Templates");
            settings.Save(path);

            GlobalSettings read = GlobalSettings.Load(path);

            Assert.Equal(Blocks(settings), Blocks(read));
            Assert.Equal(new[] { @"D:\Templates" }, read.FavoriteFolders);
            Assert.Equal(Blocks(settings), Blocks(read.Clone()));
        }

        [Fact]
        public void TwoCopiesOfTheProgramKeepEachOthersFavorites()
        {
            string path = Path.Combine(_folder, "settings.json");
            var first = new GlobalSettings();
            first.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900");
            first.AddFavoriteFolder(@"D:\Old");
            first.Save(path);
            GlobalSettings one = GlobalSettings.Load(path);
            GlobalSettings other = GlobalSettings.Load(path);

            one.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_700");
            one.SaveChanged(path);
            other.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_800");
            other.RemoveFavoriteFolder(@"D:\Old");
            other.SaveChanged(path);

            GlobalSettings read = GlobalSettings.Load(path);
            Assert.Equal(
                new[] { @"D:\Lib\Doors.dwg|DOOR_700", @"D:\Lib\Doors.dwg|DOOR_800", @"D:\Lib\Doors.dwg|DOOR_900" },
                Blocks(read).OrderBy(b => b, StringComparer.Ordinal)
            );
            Assert.Empty(read.FavoriteFolders);

            // One taken off here stays off, though the other copy still holds it.
            other.RemoveFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900");
            other.SaveChanged(path);
            one.AddFavoriteFolder(@"D:\New");
            one.SaveChanged(path);
            read = GlobalSettings.Load(path);
            Assert.False(read.IsFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900"));
            Assert.Equal(new[] { @"D:\New" }, read.FavoriteFolders);
        }

        [Fact]
        public void FavoritesGoWithTheRecords()
        {
            var kept = new GlobalSettings();
            kept.AddFavoriteBlock(@"D:\Lib\Doors.dwg", "DOOR_900");
            kept.AddFavoriteFolder(@"D:\Lib");
            var fresh = new GlobalSettings();

            fresh.CopyRecordsFrom(kept);

            Assert.Equal(Blocks(kept), Blocks(fresh));
            Assert.Equal(kept.FavoriteFolders, fresh.FavoriteFolders);
        }
    }
}
