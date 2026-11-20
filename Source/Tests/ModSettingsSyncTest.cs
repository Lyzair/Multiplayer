using FluentAssertions;
using Multiplayer.Client.Util;

namespace Tests;

public class ModSettingsSyncTest
{
    private const string Xml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<SettingsBlock>\n\t<ModSettings Class=\"TailorMade.Settings\">\n" +
        "\t\t<forceFemaleBody>True</forceFemaleBody>\n\t\t<label>Ünïcødé ✓</label>\n\t</ModSettings>\n</SettingsBlock>\n";

    private static readonly ModSettingsKey A = new("astryl.tailormade", "TailorMadeMod");
    private static readonly ModSettingsKey B = new("6224y.onewithdeath", "OneWithDeathMod");

    [Test]
    public void PayloadRoundTripsAndCompresses()
    {
        ModSettingsSyncRules.Decode(ModSettingsSyncRules.Encode(Xml)).Should().Be(Xml);
        ModSettingsSyncRules.Decode(ModSettingsSyncRules.Encode("")).Should().Be("");

        var big = Xml + string.Concat(Enumerable.Repeat("<li>SomeDefName</li>\n", 5000));
        ModSettingsSyncRules.Encode(big).Length.Should().BeLessThan(ModSettingsSyncRules.MaxPayloadBytes);
        ModSettingsSyncRules.Decode(ModSettingsSyncRules.Encode(big)).Should().Be(big);
    }

    [Test]
    public void NormalizeDropsBomAndLineEndingDifferences()
    {
        ModSettingsSyncRules.NormalizeText("\uFEFF<a>\r\n<b/>\r</a>\n").Should().Be("<a>\n<b/>\n</a>\n");
    }

    [Test]
    public void IgnoreListAndMultiplayerAreSkipped()
    {
        string[] ignored = ["slim.quartermaster", "m00nl1ght.mappreview"];
        ModSettingsSyncRules.Participates("astryl.tailormade", ignored).Should().BeTrue();
        ModSettingsSyncRules.Participates("slim.quartermaster", ignored).Should().BeFalse();
        ModSettingsSyncRules.Participates("Slim.Quartermaster_steam", ignored).Should().BeFalse();
        ModSettingsSyncRules.Participates("rwmt.multiplayer", ignored).Should().BeFalse();
        ModSettingsSyncRules.Participates("rwmt.Multiplayer_copy", []).Should().BeFalse();
        ModSettingsSyncRules.Participates("", ignored).Should().BeFalse();
    }

    [Test]
    public void UnchangedWriteSendsNothing()
    {
        var q = new ModSettingsSyncQueue();
        q.Record(A, "x", "x", 0);
        q.PendingCount.Should().Be(0);
        q.TakeDue(10).Should().BeEmpty();
    }

    [Test]
    public void RapidWritesCoalesceToTheLastText()
    {
        var q = new ModSettingsSyncQueue { quietSeconds = 0.25, maxDelaySeconds = 1.0 };
        q.Record(A, "v1", "v0", 0.00);
        q.Record(A, "v2", "v1", 0.05);
        q.Record(A, "v3", "v2", 0.10);
        q.TakeDue(0.20).Should().BeEmpty();
        q.TakeDue(0.40).Should().Equal((A, "v3"));
        q.PendingCount.Should().Be(0);
    }

    [Test]
    public void ContinuousDragStillSendsAfterMaxDelay()
    {
        var q = new ModSettingsSyncQueue { quietSeconds = 0.25, maxDelaySeconds = 1.0 };
        for (var i = 0; i <= 10; i++)
            q.Record(A, $"v{i + 1}", $"v{i}", i * 0.1);
        q.TakeDue(1.0).Should().Equal((A, "v11"));
    }

    [Test]
    public void SentTextIsNotResentAndAppliedTextDeduplicates()
    {
        var q = new ModSettingsSyncQueue();
        q.Record(A, "v1", "v0", 0);
        q.TakeDue(5).Should().Equal((A, "v1"));

        // The mod rewrites the same settings before the command executed: nothing new to send.
        q.Record(A, "v1", "v1", 6);
        q.TakeDue(10).Should().BeEmpty();

        // Executed on this peer; a later rewrite of the applied text is still a no-op.
        q.MarkApplied(A, "v1");
        q.Record(A, "v1", "v1", 11);
        q.TakeDue(20).Should().BeEmpty();

        // Another peer's change arrives, then we write the text it set: no echo.
        q.MarkApplied(A, "w");
        q.Record(A, "w", "v1", 21);
        q.TakeDue(30).Should().BeEmpty();

        // A real change is sent.
        q.Record(A, "v2", "w", 31);
        q.TakeDue(40).Should().Equal((A, "v2"));
    }

    [Test]
    public void EditBackToTheInFlightTextIsDropped()
    {
        var q = new ModSettingsSyncQueue();
        q.Record(A, "v1", "v0", 0);
        q.TakeDue(5).Should().Equal((A, "v1"));
        q.Record(A, "v2", "v1", 6);
        q.Record(A, "v1", "v2", 6.1);
        q.TakeDue(10).Should().BeEmpty();
    }

    [Test]
    public void ModsAreKeptApartAndOrderedDeterministically()
    {
        var q = new ModSettingsSyncQueue();
        q.Record(A, "a1", "a0", 0);
        q.Record(B, "b1", "b0", 0);
        q.TakeDue(5).Should().Equal((B, "b1"), (A, "a1"));
    }

    [Test]
    public void ClearDropsEverything()
    {
        var q = new ModSettingsSyncQueue();
        q.Record(A, "a1", "a0", 0);
        q.MarkApplied(B, "b1");
        q.Clear();
        q.PendingCount.Should().Be(0);
        q.Record(B, "b1", "b0", 0);
        q.TakeDue(5).Should().Equal((B, "b1"));
    }
}
