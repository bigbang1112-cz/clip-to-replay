using GBX.NET;
using GBX.NET.Engines.Game;
using GBX.NET.LZO;
using GBX.NET.ZLib;

namespace ClipToReplay.Tests;

public class ClipToReplayTests
{
    static ClipToReplayTests()
    {
        Gbx.LZO ??= new MiniLZO();
        Gbx.ZLib = new ZLib();
    }

    [Fact]
    public async Task Produce_MapData_TMUF()
    {
        var mapData = await File.ReadAllBytesAsync("ClipToReplayTestMap.Challenge.Gbx");
        using var fs = new FileStream("ClipToReplayTestClip.Clip.Gbx", FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        var clip = Gbx.ParseNode<CGameCtnMediaClip>(fs);

        var tool = new ClipToReplayTool(mapData, clip)
        {
            Config = new() { IsTMUF = true }
        };

        var product = (byte[])tool.Produce();

        await File.WriteAllBytesAsync("ClipToReplayTestReplay.Replay.Gbx", product);

        var replay = Gbx.ParseNode<CGameCtnReplayRecord>(new MemoryStream(product));
        Assert.NotNull(replay.Challenge);
        Assert.Equal("ClipToReplayTestMap", replay.Challenge.MapName);
        Assert.NotNull(replay.Ghosts);
        Assert.Equal(2, replay.Ghosts.Count);
        Assert.NotNull(replay.Clip);
        Assert.Equal(clip.Tracks.Count, replay.Clip.Tracks.Count);
    }

    [Fact]
    public async Task Produce_MapData_TM2()
    {
        var mapData = await File.ReadAllBytesAsync("ClipToReplayTestMapTM2.Map.Gbx");
        using var fs = new FileStream("ClipToReplayTestClip.Clip.Gbx", FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        var clip = Gbx.ParseNode<CGameCtnMediaClip>(fs);

        var tool = new ClipToReplayTool(mapData, clip);

        var product = (byte[])tool.Produce();

        await File.WriteAllBytesAsync("ClipToReplayTestReplayTM2.Replay.Gbx", product);

        var replay = Gbx.ParseNode<CGameCtnReplayRecord>(new MemoryStream(product));
        Assert.NotNull(replay.Challenge);
        Assert.Equal("ClipToReplayTestMapTM2", replay.Challenge.MapName);
        Assert.NotNull(replay.Clip);
        Assert.Equal(clip.Tracks.Count, replay.Clip.Tracks.Count);
    }

    [Fact]
    public void Produce_MapNode_Uncompressed_TMUF()
    {
        var map = Gbx.ParseNode<CGameCtnChallenge>("ClipToReplayTestMap.Challenge.Gbx");
        var clip = Gbx.ParseNode<CGameCtnMediaClip>("ClipToReplayTestClip.Clip.Gbx");

        var tool = new ClipToReplayTool(map, clip)
        {
            Config = new() { IsTMUF = true, Uncompressed = true }
        };

        var product = (byte[])tool.Produce();

        var gbx = Gbx.Parse<CGameCtnReplayRecord>(new MemoryStream(product));
        Assert.Equal(GbxCompression.Uncompressed, gbx.Header.Basic.CompressionOfBody);
        Assert.NotNull(gbx.Node.Challenge);
        Assert.NotNull(gbx.Node.Ghosts);
        Assert.Equal(2, gbx.Node.Ghosts.Count);
        Assert.NotNull(gbx.Node.Clip);
        Assert.Equal(clip.Tracks.Count, gbx.Node.Clip.Tracks.Count);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    public void Produce_WritesSkinPackDescForTargetGame(bool isForever, bool uncompressed, bool optimizeMap)
    {
        var skin = new PackDesc(@"Skins\Vehicles\StadiumCar\Test.zip", null, "https://example.test/Test.zip");
        var ghost = new CGameCtnGhost { SkinPackDescs = [skin] };
        ghost.CreateChunk<CGameCtnGhost.Chunk03092017>();

        var ghostBlock = new CGameCtnMediaBlockGhost { GhostModel = ghost };
        ghostBlock.CreateChunk<CGameCtnMediaBlockGhost.Chunk030E5001>();

        var track = new CGameCtnMediaTrack { Name = "Ghost", Blocks = [ghostBlock] };
        track.CreateChunk<CGameCtnMediaTrack.Chunk03078001>();

        var clip = new CGameCtnMediaClip { Name = "Test", Tracks = [track] };
        clip.CreateChunk<CGameCtnMediaClip.Chunk03079005>();

        var mapPath = isForever ? "ClipToReplayTestMap.Challenge.Gbx" : "ClipToReplayTestMapTM2.Map.Gbx";
        var tool = new ClipToReplayTool(File.ReadAllBytes(mapPath), clip)
        {
            Config = new() { IsTMUF = isForever && !optimizeMap, OptimizeMap = optimizeMap, Uncompressed = uncompressed }
        };

        using var output = new MemoryStream((byte[])tool.Produce());
        var replay = Gbx.Parse<CGameCtnReplayRecord>(output);

        Assert.Equal<byte?>(isForever ? (byte)2 : (byte)3, replay.PackDescVersion);
        Assert.NotNull(replay.Node.Clip);
        var block = Assert.IsType<CGameCtnMediaBlockGhost>(Assert.Single(Assert.Single(replay.Node.Clip.Tracks).Blocks));
        Assert.NotNull(block.GhostModel);
        Assert.NotNull(block.GhostModel.SkinPackDescs);
        var savedSkin = Assert.Single(block.GhostModel.SkinPackDescs);
        Assert.Equal(skin.FilePath, savedSkin.FilePath);
        Assert.Equal(skin.LocatorUrl, savedSkin.LocatorUrl);
    }
}
