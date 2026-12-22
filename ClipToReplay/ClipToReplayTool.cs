using GBX.NET;
using GBX.NET.Engines.Game;
using GBX.NET.Exceptions;
using GBX.NET.Serialization;
using GbxToolAPI;
using System.Runtime.CompilerServices;
using TmEssentials;
using GameVersion = GbxToolAPI.GameVersion;

namespace ClipToReplay;

[ToolName("Clip to Replay")]
[ToolDescription("Joins map and clip together into a replay file.")]
[ToolGitHub("bigbang1112-cz/clip-to-replay")]
public class ClipToReplayTool : ITool, IHasOutput<BinFile>, IConfigurable<ClipToReplayConfig>
{
    private readonly CGameCtnChallenge? map;
    private readonly byte[]? mapData;
    private readonly CGameCtnMediaClip clip;

    private static readonly byte[] headerPart1 = [71, 66, 88, 6, 0, 66, 85];
    private static readonly byte[] headerPart2 = [82, 0, 48, 9, 3];
    private static readonly byte[] headerPart3 = [69, 0, 0, 0, 0, 0, 0, 0];

    public ClipToReplayConfig Config { get; set; } = new();

    public ClipToReplayTool(CGameCtnChallenge map, CGameCtnMediaClip clip)
    {
        this.map = map ?? throw new ArgumentNullException(nameof(map));
        this.clip = clip ?? throw new ArgumentNullException(nameof(clip));
    }

    public ClipToReplayTool(byte[] mapData, CGameCtnMediaClip clip)
    {
        this.mapData = mapData ?? throw new ArgumentNullException(nameof(mapData));
        this.clip = clip ?? throw new ArgumentNullException(nameof(clip));
    }

    public BinFile Produce()
    {
        var (md, fileName, packDescVersion) = PrepareMapData();

        using var ms = new MemoryStream();
        using var w = new GbxWriter(ms);

        w.Write(headerPart1);
        w.Write(Config.Uncompressed ? (byte)85 : (byte)67);
        w.Write(headerPart2);
        w.Write(0);
        w.Write(headerPart3);

        if (Config.Uncompressed)
        {
            WriteMapAndClip(w, md, packDescVersion);
        }
        else
        {
            WriteCompressedMapAndClip(w, md, packDescVersion);
        }

        return new BinFile(ms.ToArray(), fileName + ".Replay.Gbx");
    }

    private (byte[] MapData, string FileName, byte PackDescVersion) PrepareMapData()
    {
        var md = mapData;
        var m = map;
        Gbx<CGameCtnChallenge>? mapGbx = null;

        if (m is null)
        {
            if (md is null)
            {
                throw new Exception("No map data or map provided");
            }

            if (Config.OptimizeMap)
            {
                using var ms = new MemoryStream(md);
                mapGbx = Gbx.Parse<CGameCtnChallenge>(ms);
                m = mapGbx.Node;
            }
        }

        var fileName = Guid.NewGuid().ToString();
        var isTMUF = Config.IsTMUF;

        if (m is not null)
        {
            fileName = TextFormatter.Deformat(m.MapName) + "+Clip";
            var isManiaPlanet = GameVersion.IsManiaPlanet(m);
            isTMUF = isTMUF || !isManiaPlanet;

            if (Config.OptimizeMap)
            {
                m.RemoveChunk<CGameCtnChallenge.HeaderChunk03043007>();
            }

            using var ms = new MemoryStream();

            if (mapGbx is not null)
            {
                mapGbx.Save(ms);
            }
            else
            {
                m.Save(ms, new GbxWriteSettings { PackDescVersion = isManiaPlanet ? (byte)3 : (byte)2 });
            }

            md = ms.ToArray();
        }

        return (md!, fileName, isTMUF ? (byte)2 : (byte)3);
    }

    private void WriteMapAndClip(GbxWriter w, byte[] md, byte packDescVersion)
    {
        // GBX.NET 2.5.3 only applies PackDescVersion in Gbx.Save, which does not support replay records.
        SetPackDescVersion(w, packDescVersion);

        w.Write(0x03093002);
        w.WriteData(md);

        if (Config.IsTMUF)
        {
            w.Write(0x03093014);
            w.Write(9);
            w.Write(2);

            for (var i = 0; i < 2; i++)
            {
                var ghost = new CGameCtnGhost { PlayerModel = new Ident("StadiumCar", "Vehicles", "") };
                ghost.CreateChunk<CGameCtnGhost.Chunk03092018>();
                w.WriteNodeRef(ghost);
            }

            w.Write(0L);
        }

        w.Write(0x03093015);
        w.WriteNodeRef(clip);
        w.Write(0xFACADE01);
    }

    private void WriteCompressedMapAndClip(GbxWriter w, byte[] md, byte packDescVersion)
    {
        var lzo = Gbx.LZO ?? throw new LzoNotDefinedException();

        using var toCompressMs = new MemoryStream();
        using var toCompressW = new GbxWriter(toCompressMs);

        WriteMapAndClip(toCompressW, md, packDescVersion);

        var compressed = lzo.Compress(toCompressMs.ToArray());

        w.Write((uint)toCompressMs.Length);
        w.Write((uint)compressed.Length);
        w.Write(compressed);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_PackDescVersion")]
    private static extern void SetPackDescVersion(GbxWriter writer, byte version);
}
