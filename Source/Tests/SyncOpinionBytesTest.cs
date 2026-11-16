using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;

namespace Tests;

[TestFixture]
public class SyncOpinionBytesTest
{
    private static SyncOpinion Sample() => new()
    {
        startTick = 1200,
        commandRandomStates = [1u, 2u],
        worldRandomStates = [3u],
        mapRandomStates =
        [
            new MapRandomState { mapId = 0, randomStates = [4u, 5u, 6u], firstTick = 296924 },
            new MapRandomState { mapId = 7, randomStates = [8u], firstTick = 296925 }
        ],
        traceHashes = [11, 12],
        simulating = true,
        roundMode = RoundModeEnum.ToNearest,
        firstWorldTick = 296924
    };

    private static void AssertSame(SyncOpinion read, SyncOpinion expected)
    {
        Assert.That(read.startTick, Is.EqualTo(expected.startTick));
        Assert.That(read.commandRandomStates, Is.EqualTo(expected.commandRandomStates));
        Assert.That(read.worldRandomStates, Is.EqualTo(expected.worldRandomStates));
        Assert.That(read.mapRandomStates.Count, Is.EqualTo(expected.mapRandomStates.Count));
        for (int i = 0; i < expected.mapRandomStates.Count; i++)
        {
            Assert.That(read.mapRandomStates[i].mapId, Is.EqualTo(expected.mapRandomStates[i].mapId));
            Assert.That(read.mapRandomStates[i].randomStates, Is.EqualTo(expected.mapRandomStates[i].randomStates));
            Assert.That(read.mapRandomStates[i].firstTick, Is.EqualTo(expected.mapRandomStates[i].firstTick));
        }
        Assert.That(read.traceHashes, Is.EqualTo(expected.traceHashes));
        Assert.That(read.simulating, Is.EqualTo(expected.simulating));
        Assert.That(read.roundMode, Is.EqualTo(expected.roundMode));
        Assert.That(read.firstWorldTick, Is.EqualTo(expected.firstWorldTick));
    }

    /// Server_WorldData carries the opinions the server stored from Client_SyncInfo, followed by nothing the
    /// opinion reader may touch. A join failed because the client read them in the old bundle layout.
    [Test]
    public void WorldDataOpinionsRoundTripWithFollowingData()
    {
        var sent = Sample();
        var raw = new ClientSyncInfoPacket { SyncOpinion = sent }.rawSyncOpinion;

        var writer = new ByteWriter();
        writer.WriteInt32(2);
        writer.WritePrefixedBytes(raw);
        writer.WritePrefixedBytes(raw);
        writer.WriteInt32(unchecked((int)0xC0FFEE));

        var reader = new ByteReader(writer.ToArray());
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
            AssertSame(SyncOpinion.FromBytes(reader.ReadPrefixedBytes()), sent);
        Assert.That(reader.ReadInt32(), Is.EqualTo(0xC0FFEE));
        Assert.That(reader.Left, Is.Zero);
    }

    [Test]
    public void LegacyBundleReaderCannotReadNetworkOpinions()
    {
        // The pre-fix client path: network bytes decoded in the bundle layout
        var raw = Sample().ToBytes();
        Assert.That(() => AssertSame(SyncOpinion.FromLegacyBundleBytes(raw), Sample()), NUnit.Framework.Throws.Exception);
    }

    [Test]
    public void FromBytesRejectsTrailingBytes()
    {
        var raw = Sample().ToBytes();
        Assert.Throws<ReaderException>(() => SyncOpinion.FromBytes([..raw, 0, 0, 0, 0]));
    }

    [Test]
    public void BundleBytesReadCurrentAndLegacyLayouts()
    {
        var expected = Sample();
        AssertSame(SyncOpinion.FromBundleBytes(expected.ToBytes()), expected);

        // Bundle layout of protocol 60: maps without firstTick, clock data appended after roundMode
        ByteWriter Legacy(bool clock)
        {
            var w = new ByteWriter();
            w.WriteInt32(expected.startTick);
            w.WritePrefixedUInts(expected.commandRandomStates);
            w.WritePrefixedUInts(expected.worldRandomStates);
            w.WriteInt32(expected.mapRandomStates.Count);
            foreach (var m in expected.mapRandomStates)
            {
                w.WriteInt32(m.mapId);
                w.WritePrefixedUInts(m.randomStates);
            }
            w.WritePrefixedInts(expected.traceHashes);
            w.WriteBool(expected.simulating);
            w.WriteShort((short)expected.roundMode);
            if (clock)
            {
                w.WriteInt32(expected.firstWorldTick);
                foreach (var m in expected.mapRandomStates)
                    w.WriteInt32(m.firstTick);
            }
            return w;
        }

        AssertSame(SyncOpinion.FromBundleBytes(Legacy(true).ToArray()), expected);

        var noClock = SyncOpinion.FromBundleBytes(Legacy(false).ToArray());
        Assert.That(noClock.firstWorldTick, Is.EqualTo(-1));
        Assert.That(noClock.mapRandomStates[1].randomStates, Is.EqualTo(expected.mapRandomStates[1].randomStates));
        Assert.That(noClock.traceHashes, Is.EqualTo(expected.traceHashes));
    }
}
