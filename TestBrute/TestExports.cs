using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;
using System.Windows;

namespace TestBrute;

public sealed class TestExports : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("jb-export-").FullName;
    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void SameRoomNamesNeverReplaceAnExistingPairOrHalfPair()
    {
        var first = new BatchExport(directory);
        var second = new BatchExport(directory);
        first.Save("Room01", "first", stream => stream.WriteByte(1));
        File.WriteAllText(Path.Combine(first.Folder, "Room01 (2).png"), "existing");
        first.Save("Room01", "second", stream => stream.WriteByte(2));
        second.Save("Room01", "third", stream => stream.WriteByte(3));
        Assert.NotEqual(first.Folder, second.Folder);
        Assert.Equal("existing", File.ReadAllText(Path.Combine(first.Folder, "Room01 (2).png")));
        Assert.False(File.Exists(Path.Combine(first.Folder, "Room01 (2).txt")));
        Check(first.Folder, "Room01", "first", 1);
        Check(first.Folder, "Room01 (3)", "second", 2);
        Check(second.Folder, "Room01", "third", 3);

        static void Check(string folder, string stem, string macro, byte image)
        {
            Assert.Equal(macro, File.ReadAllText(Path.Combine(folder, stem + ".txt")));
            Assert.Equal(new byte[] { image }, File.ReadAllBytes(Path.Combine(folder, stem + ".png")));
        }
    }

    [Fact]
    public void FailedRenderLeavesCompletedExportsAlone()
    {
        var batch = new BatchExport(directory);
        batch.Save("states", "saved", stream => stream.WriteByte(1));
        Assert.Throws<IOException>(() => batch.Save("states", "partial", stream =>
        {
            stream.WriteByte(2);
            throw new IOException("Could not write image");
        }));
        Assert.Equal(2, Directory.GetFiles(batch.Folder).Length);
        Assert.Equal("saved", File.ReadAllText(Path.Combine(batch.Folder, "states.txt")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LockedTraceCannotLoseASolution(bool layered)
    {
        if (Application.Current == null) new Application();
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\45.jmap")).CollisionMap;
        var search = new Search((401, 407), (434, 263), map) { UseLayeredBfs = layered, DisableCactus = true };
        const string variable = "JUMP_STATE_OUTPUT_DIRECTORY";
        var previous = Environment.GetEnvironmentVariable(variable);
        var file = Path.Combine(directory, "states.txt");
        try
        {
            Environment.SetEnvironmentVariable(variable, directory);
            File.WriteAllText(file, "previous");
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.True(search.RunAStar().Success);
                Assert.Equal(43, Assert.Single(search.Candidates).Frames);
                Assert.NotEmpty(search.Macro);
            }
            Assert.Equal("previous", File.ReadAllText(file));
            Assert.Single(Directory.GetFiles(directory));
            Assert.True(search.RunAStar().Success);
            Assert.Equal(44, File.ReadAllLines(file).Length);
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
    }
}
