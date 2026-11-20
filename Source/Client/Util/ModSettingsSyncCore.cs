#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Multiplayer.Client.Util
{
    /// Identifies one mod settings file: the mod's package id (player facing, lower case) and its Mod subclass name
    /// (RimWorld's "handle name", the second half of Config/Mod_{folder}_{handle}.xml).
    public readonly record struct ModSettingsKey(string PackageId, string HandleName)
    {
        public override string ToString() => $"{PackageId}/{HandleName}";
    }

    /// Game-free part of the in-session mod settings sync (ModSettingsSync): which mods take part, the payload codec
    /// and the coalescing queue between a mod writing its settings file and the synced command. Unit-tested.
    public static class ModSettingsSyncRules
    {
        /// Commands travel as one packet; the server limit for a command is 65,535 bytes. Stay well below it.
        public const int MaxPayloadBytes = 60_000;

        /// A mod takes part unless its settings are per-player (Multiplayer's ignored-config list, which MP-Compat
        /// extends at runtime) or it is Multiplayer itself. Same id normalisation as the join-time config compare.
        public static bool Participates(string packageIdNonUnique, IEnumerable<string> ignoredConfigsModIds)
        {
            if (string.IsNullOrEmpty(packageIdNonUnique)) return false;
            var id = NormalizeId(packageIdNonUnique);
            if (id == "rwmt.multiplayer") return false;
            return !ignoredConfigsModIds.Any(i => NormalizeId(i) == id);
        }

        public static string NormalizeId(string id)
        {
            id = id.ToLowerInvariant();
            foreach (var suffix in new[] { "_steam", "_copy" })
                if (id.EndsWith(suffix))
                    id = id.Substring(0, id.Length - suffix.Length);
            return id;
        }

        /// Settings file text as compared for dedupe: no UTF-8 BOM, LF line endings (the join-time compare
        /// normalises the same way).
        public static string NormalizeText(string text) =>
            text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');

        public static byte[] Encode(string xml)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                var bytes = Encoding.UTF8.GetBytes(xml);
                gzip.Write(bytes, 0, bytes.Length);
            }
            return output.ToArray();
        }

        public static string Decode(byte[] data)
        {
            using var input = new MemoryStream(data);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }

    /// Coalesces settings writes per mod: a slider dragged in a mod window writes the file every frame, but only the
    /// value the player settles on is sent. A pending write is due once the mod has been quiet for quietSeconds, or
    /// maxDelaySeconds after its first unsent write (a continuous drag still syncs about once a second).
    /// Dedupe: a write whose text equals the last text applied by a synced command (or the last one sent and not yet
    /// executed) is dropped, so re-saving unchanged settings (closing a window) sends nothing.
    public sealed class ModSettingsSyncQueue
    {
        private sealed class Pending
        {
            public string text = "";
            public double firstAt, lastAt;
        }

        private readonly Dictionary<ModSettingsKey, Pending> pending = new();
        private readonly Dictionary<ModSettingsKey, string> lastApplied = new();
        private readonly Dictionary<ModSettingsKey, string> lastSent = new();

        public double quietSeconds = 0.25;
        public double maxDelaySeconds = 1.0;

        public int PendingCount => pending.Count;

        /// A mod wrote its settings outside a synced command. previousText is the file before the write (null when
        /// unknown or absent).
        public void Record(ModSettingsKey key, string text, string? previousText, double now)
        {
            if (pending.TryGetValue(key, out var p))
            {
                p.text = text;
                p.lastAt = now;
                return;
            }

            if (text == previousText && !lastSent.ContainsKey(key)) return;
            if (KnownState(key) == text) return;

            pending[key] = new Pending { text = text, firstAt = now, lastAt = now };
        }

        /// Returns the writes to send now and marks them sent.
        public List<(ModSettingsKey key, string text)> TakeDue(double now)
        {
            var due = new List<(ModSettingsKey, string)>();
            foreach (var (key, p) in pending.OrderBy(kv => kv.Key.PackageId, StringComparer.Ordinal)
                         .ThenBy(kv => kv.Key.HandleName, StringComparer.Ordinal).ToList())
            {
                if (now - p.lastAt < quietSeconds && now - p.firstAt < maxDelaySeconds) continue;
                pending.Remove(key);
                if (KnownState(key) == p.text) continue;
                lastSent[key] = p.text;
                due.Add((key, p.text));
            }
            return due;
        }

        /// A synced settings command executed (on every peer, the issuer included).
        public void MarkApplied(ModSettingsKey key, string text)
        {
            lastApplied[key] = text;
            if (lastSent.TryGetValue(key, out var sent) && sent == text)
                lastSent.Remove(key);
        }

        public void Clear()
        {
            pending.Clear();
            lastApplied.Clear();
            lastSent.Clear();
        }

        private string? KnownState(ModSettingsKey key) =>
            lastSent.TryGetValue(key, out var sent) ? sent :
            lastApplied.TryGetValue(key, out var applied) ? applied : null;
    }
}
