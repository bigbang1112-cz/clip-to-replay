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
}
