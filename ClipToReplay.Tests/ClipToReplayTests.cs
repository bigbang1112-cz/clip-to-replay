using GBX.NET;
using GBX.NET.Engines.Game;
using GBX.NET.LZO;
using GBX.NET.Serialization;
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
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, true)]
    public void Produce_WritesSkinPackDescAndReplayGhostsForTargetGame(bool isForever, bool uncompressed, bool optimizeMap, bool hasRecording)
    {
        var skin = new PackDesc(@"Skins\Vehicles\StadiumCar\Test.zip", null, "https://example.test/Test.zip");
        var ghost = new CGameCtnGhost { SkinPackDescs = [skin] };
        ghost.CreateChunk<CGameCtnGhost.Chunk03092017>();

        if (hasRecording)
        {
            ghost.PlayerModel = new Ident("StadiumCar", "Vehicles", "Nadeo");
            ghost.CompressedData = CreateStationaryGhostSample();
            ghost.CreateChunk<CGameGhost.Chunk0303F005>();
            ghost.CreateChunk<CGameCtnGhost.Chunk03092018>();
        }

        var ghostBlock = new CGameCtnMediaBlockGhost { GhostModel = ghost };
        ghostBlock.CreateChunk<CGameCtnMediaBlockGhost.Chunk030E5001>();

        var track = new CGameCtnMediaTrack { Name = "Ghost", Blocks = [ghostBlock, ghostBlock] };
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
        var blocks = Assert.Single(replay.Node.Clip.Tracks).Blocks;
        var block = Assert.IsType<CGameCtnMediaBlockGhost>(blocks[0]);
        Assert.Same(block, blocks[1]);
        Assert.NotNull(block.GhostModel);
        Assert.NotNull(block.GhostModel.SkinPackDescs);
        var savedSkin = Assert.Single(block.GhostModel.SkinPackDescs);
        Assert.Equal(skin.FilePath, savedSkin.FilePath);
        Assert.Equal(skin.LocatorUrl, savedSkin.LocatorUrl);

        if (!isForever)
        {
            Assert.Empty(replay.Node.Ghosts ?? []);
            return;
        }

        // The replay's own ghosts are placeholders, never the ghost from the clip.
        Assert.NotNull(replay.Node.Ghosts);
        Assert.Equal(2, replay.Node.Ghosts.Count);
        Assert.All(replay.Node.Ghosts, placeholder =>
        {
            Assert.NotSame(block.GhostModel, placeholder);
            Assert.Equal("StadiumCar", placeholder.PlayerModel?.Id);
            Assert.Null(placeholder.CompressedData);
        });

        if (hasRecording)
        {
            Assert.NotNull(block.GhostModel.CompressedData);
            Assert.Equal(ghost.CompressedData!.Data, block.GhostModel.CompressedData.Data);
        }
    }

    private static ZlibData CreateStationaryGhostSample()
    {
        using var sampleData = new MemoryStream();
        using var writer = new GbxWriter(sampleData);
        writer.Write(0x0A02B000u); // CSceneVehicleCar
        writer.Write(true); // fixed sample interval
        writer.Write(0);
        writer.Write(100); // sample interval in milliseconds
        writer.Write(8); // Forever vehicle state format
        writer.WriteData(new byte[60]);
        writer.Write(1); // sample count
        writer.Write(0); // first sample offset

        sampleData.Position = 0;
        using var compressed = new MemoryStream();
        Gbx.ZLib.Compress(sampleData, compressed);
        return new ZlibData((int)sampleData.Length, compressed.ToArray(), exception: null);
    }
}
