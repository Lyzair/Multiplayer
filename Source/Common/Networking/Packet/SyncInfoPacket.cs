using System;
using System.Collections.Generic;

namespace Multiplayer.Common.Networking.Packet;

[PacketDefinition(Packets.Client_SyncInfo, allowFragmented: true)]
public record struct ClientSyncInfoPacket : IPacket
{
    // 8MiB. For some big saves, the sync opinion can reach ~2.5MiB, so this includes some leeway.
    public const int MaxLength = 1 << 23;
    public byte[] rawSyncOpinion;

    public SyncOpinion SyncOpinion
    {
        get => SyncOpinionBinder.Deserialize(rawSyncOpinion);
        set => rawSyncOpinion = SyncOpinionBinder.Serialize(value);
    }

    public void Bind(PacketBuffer buf)
    {
        buf.BindRemaining(ref rawSyncOpinion, maxLength: MaxLength);
    }

    private static readonly Binder<SyncOpinion> SyncOpinionBinder = BinderOf.Identity<SyncOpinion>();
}

[PacketDefinition(Packets.Server_SyncInfo, allowFragmented: true)]
public record struct ServerSyncInfoPacket : IPacket
{
    public byte[] rawSyncOpinion;
    public SyncOpinion SyncOpinion
    {
        get => SyncOpinionBinder.Deserialize(rawSyncOpinion);
        set => rawSyncOpinion = SyncOpinionBinder.Serialize(value);
    }

    public void Bind(PacketBuffer buf)
    {
        buf.BindRemaining(ref rawSyncOpinion, maxLength: ClientSyncInfoPacket.MaxLength);
    }

    private static readonly Binder<SyncOpinion> SyncOpinionBinder = BinderOf.Identity<SyncOpinion>();
}

public record struct SyncOpinion : IPacketBufferable
{
    public int startTick;
    public List<uint> commandRandomStates;
    public List<uint> worldRandomStates;
    public List<MapRandomState> mapRandomStates;
    public List<int> traceHashes;
    public bool simulating;
    public RoundModeEnum roundMode;
    public int firstWorldTick;

    public void Bind(PacketBuffer buf)
    {
        buf.Bind(ref startTick);

        buf.Bind(ref commandRandomStates, BinderOf.UInt());
        buf.Bind(ref worldRandomStates, BinderOf.UInt());
        buf.Bind(ref mapRandomStates, BinderOf.Identity<MapRandomState>());
        // Max 2M trace hashes. For some big saves, the trace hashes can reach ~600k entries, so this includes
        // some leeway.
        buf.Bind(ref traceHashes, BinderOf.Int(), maxLength: 1<<21);

        buf.Bind(ref simulating);
        buf.BindEnum(ref roundMode);
        buf.Bind(ref firstWorldTick);
    }

    private static readonly Binder<SyncOpinion> Binder = BinderOf.Identity<SyncOpinion>();

    /// <summary>The one byte format of an opinion: what Client_SyncInfo carries, the server keeps in
    /// <see cref="WorldData.syncInfos"/> and sends in Server_WorldData.</summary>
    public byte[] ToBytes() => Binder.Serialize(this);

    /// <summary>Reads <see cref="ToBytes"/> output; throws unless it spans exactly <paramref name="bytes"/>.</summary>
    public static SyncOpinion FromBytes(byte[] bytes)
    {
        var reader = new ByteReader(bytes);
        var opinion = default(SyncOpinion);
        Binder(new PacketReader(reader), ref opinion);
        if (reader.Left != 0)
            throw new ReaderException($"Sync opinion has {reader.Left} trailing bytes");
        return opinion;
    }

    /// <summary>
    /// Reads a desync bundle's sync_local/sync_remote entry: <see cref="ToBytes"/> format, else the legacy layout
    /// older bundles were written in (no clock data, or clock data appended after roundMode).
    /// </summary>
    public static SyncOpinion FromBundleBytes(byte[] bytes)
    {
        try
        {
            return FromBytes(bytes);
        }
        catch (Exception e) when (e is ReaderException or ArgumentException or IndexOutOfRangeException)
        {
            return FromLegacyBundleBytes(bytes);
        }
    }

    internal static SyncOpinion FromLegacyBundleBytes(byte[] bytes)
    {
        var data = new ByteReader(bytes);
        var opinion = new SyncOpinion
        {
            startTick = data.ReadInt32(),
            commandRandomStates = [..data.ReadPrefixedUInts()],
            worldRandomStates = [..data.ReadPrefixedUInts()],
            mapRandomStates = []
        };

        int mapCount = data.ReadInt32();
        for (int i = 0; i < mapCount; i++)
            opinion.mapRandomStates.Add(new MapRandomState
                { mapId = data.ReadInt32(), randomStates = [..data.ReadPrefixedUInts()], firstTick = -1 });

        opinion.traceHashes = [..data.ReadPrefixedInts()];
        opinion.simulating = data.ReadBool();
        opinion.roundMode = (RoundModeEnum)data.ReadShort();
        opinion.firstWorldTick = -1;

        // Bundles from protocol 60 appended firstWorldTick and each map's firstTick
        if (data.Left == 4 * (1 + mapCount))
        {
            opinion.firstWorldTick = data.ReadInt32();
            for (int i = 0; i < mapCount; i++)
            {
                var map = opinion.mapRandomStates[i];
                map.firstTick = data.ReadInt32();
                opinion.mapRandomStates[i] = map;
            }
        }

        return opinion;
    }
}

public record struct MapRandomState : IPacketBufferable
{
    public int mapId;
    public List<uint> randomStates;
    public int firstTick;

    public void Bind(PacketBuffer buf)
    {
        buf.Bind(ref mapId);
        buf.Bind(ref randomStates, BinderOf.UInt());
        buf.Bind(ref firstTick);
    }
}
