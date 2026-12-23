using System;
using System.IO;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoFileTests
    {
        static readonly DateTime When = new(2026, 12, 23, 9, 5, 7);

        [Fact]
        public void Name_sorts_with_the_game_screenshots() =>
            Assert.Equal(Path.Combine("prints", "20261223-090507-foto.png"), PhotoFile.NextPath("prints", When, _ => false));

        [Fact]
        public void Second_photo_in_the_same_second_never_overwrites_the_first()
        {
            string first = PhotoFile.NextPath("prints", When, _ => false);
            string second = PhotoFile.NextPath("prints", When, path => path == first);
            string third = PhotoFile.NextPath("prints", When, path => path == first || path == second);
            Assert.Equal(Path.Combine("prints", "20261223-090507-foto-2.png"), second);
            Assert.Equal(Path.Combine("prints", "20261223-090507-foto-3.png"), third);
        }

        [Fact]
        public void Finished_photo_is_the_only_file_left() => InTemporaryFolder(folder =>
        {
            string path = Path.Combine(folder, "a-foto.png");
            PhotoFile.Save(path, file => file.WriteByte(7));
            Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(path));
            Assert.Single(Directory.GetFiles(folder));
        });

        [Fact]
        public void Interrupted_photo_leaves_no_file_behind() => InTemporaryFolder(folder =>
        {
            Assert.Throws<InvalidDataException>(() => PhotoFile.Save(Path.Combine(folder, "a-foto.png"), file =>
            {
                file.WriteByte(7);
                throw new InvalidDataException();
            }));
            Assert.Empty(Directory.GetFiles(folder));
        });

        [Fact]
        public void Existing_photo_survives_a_name_clash() => InTemporaryFolder(folder =>
        {
            string path = Path.Combine(folder, "a-foto.png");
            File.WriteAllBytes(path, new byte[] { 1 });
            Assert.Throws<IOException>(() => PhotoFile.Save(path, file => file.WriteByte(7)));
            Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(path));
            Assert.Single(Directory.GetFiles(folder));
        });

        static void InTemporaryFolder(Action<string> test)
        {
            string folder = Directory.CreateTempSubdirectory("photo-tests").FullName;
            try { test(folder); }
            finally { Directory.Delete(folder, recursive: true); }
        }
    }
}
