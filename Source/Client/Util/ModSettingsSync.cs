using System;
using System.IO;
using System.Linq;
using System.Xml;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Multiplayer.Client.Util;

/// Keeps mod settings identical on every peer during a session. Join-time config sync (SyncConfigs) only compares
/// the settings files when a player joins, but many mods read their ModSettings in simulation, so a change made on
/// one peer mid-session (mod settings window, or a mod window that rewrites its settings) desyncs, and leaves the
/// files different for the next join.
///
/// Every mod settings write goes through LoadedModManager.WriteModSettings. When a peer writes a participating mod's
/// settings from the interface, the file text is queued (coalesced per mod, deduplicated) and sent as one synced
/// command. On execution every peer, the issuer included, loads that text into the live ModSettings instance
/// (ExposeData in loading mode, so mods holding a reference to their settings object, or settings in static fields
/// assigned by ExposeData, see the new values) and then calls Mod.WriteSettings, which runs the mod's own
/// write-time side effects and rewrites the file - so the next join compares equal. The issuer re-applies too: its
/// live object may already hold a newer edit, and re-loading the executed text keeps all peers equal at that tick.
///
/// Not covered: settings changed and read before the write (a mod settings window edits the live object while it
/// is open; the window writes on close), state a mod derives from its settings only at startup, settings kept
/// outside ModSettings.ExposeData (HugsLib settings, custom files), payloads above ModSettingsSyncRules.MaxPayloadBytes.
public static class ModSettingsSync
{
    /// The server's "sync configs" setting: off means settings are allowed to differ, so nothing is synced.
    public static bool configSyncEnabled = true;

    internal static readonly ModSettingsSyncQueue queue = new();
    private static bool applying;

    private static double Now => Multiplayer.clock.Elapsed.TotalSeconds;

    internal static bool ShouldCapture =>
        configSyncEnabled
        && !applying
        && !Multiplayer.IsReplay
        && !Multiplayer.arbiterInstance
        && Multiplayer.InInterface;

    public static void Reset() => queue.Clear();

    internal static void OnWritten(string modIdentifier, string modHandleName, ModSettings settings, string previousText)
    {
        var mod = settings?.Mod ?? LoadedModManager.runningModClasses.Values.FirstOrDefault(m =>
            m.Content?.FolderName == modIdentifier && m.GetType().Name == modHandleName);
        if (mod?.Content == null) return;
        if (!ModSettingsSyncRules.Participates(mod.Content.ModMetaData.PackageIdNonUnique, SyncConfigs.ignoredConfigsModIds))
            return;

        var path = LoadedModManager.GetSettingsFilename(modIdentifier, modHandleName);
        if (!File.Exists(path)) return;

        var text = ModSettingsSyncRules.NormalizeText(File.ReadAllText(path));
        queue.Record(Key(mod), text, previousText, Now);
    }

    /// Called every frame from OnMainThread while in a session.
    public static void Update()
    {
        if (queue.PendingCount == 0 || !Multiplayer.ShouldSync) return;

        foreach (var (key, text) in queue.TakeDue(Now))
        {
            var data = ModSettingsSyncRules.Encode(text);
            if (data.Length > ModSettingsSyncRules.MaxPayloadBytes)
            {
                Log.Warning($"MP: settings of {key} are too large to sync in session ({data.Length} bytes compressed); " +
                            "other players keep their values until the next join");
                continue;
            }

            SyncedApplyModSettings(key.PackageId, key.HandleName, data);
        }
    }

    [SyncMethod]
    static void SyncedApplyModSettings(string packageId, string handleName, byte[] data)
    {
        var mod = LoadedModManager.runningModClasses.Values.FirstOrDefault(m =>
            m.Content != null && m.Content.PackageIdPlayerFacing.EqualsIgnoreCase(packageId) && m.GetType().Name == handleName);
        if (mod == null)
        {
            Log.Warning($"MP: synced settings for {packageId}/{handleName}, but no such mod is running");
            return;
        }

        var key = Key(mod);
        var text = ModSettingsSyncRules.Decode(data);
        var path = LoadedModManager.GetSettingsFilename(mod.Content.FolderName, handleName);

        applying = true;
        try
        {
            if (mod.modSettings != null)
                LoadInto(mod.modSettings, text);

            // A replay viewer re-executes old commands: apply in memory for a faithful simulation, but never
            // overwrite the viewer's own settings files.
            if (Multiplayer.IsReplay || Multiplayer.arbiterInstance) return;

            if (mod.modSettings != null)
                mod.WriteSettings();
            else
                File.WriteAllText(path, text); // read by the mod's first GetSettings
        }
        catch (Exception e)
        {
            Log.Error($"MP: exception applying synced settings of {key}: {e}");
        }
        finally
        {
            applying = false;
        }

        queue.MarkApplied(key, text);
        if (File.Exists(path))
        {
            var written = ModSettingsSyncRules.NormalizeText(File.ReadAllText(path));
            if (written != text) queue.MarkApplied(key, written);
        }

        MpLog.Debug($"Applied synced settings of {key} ({text.Length} chars)");
    }

    /// Loads a settings file's text into an existing ModSettings object, like LoadedModManager.ReadModSettings
    /// does into a fresh one (Scribe_Deep would construct a new instance, breaking mods that keep a reference).
    private static void LoadInto(ModSettings settings, string text)
    {
        if (Scribe.mode != LoadSaveMode.Inactive)
            throw new InvalidOperationException($"Scribe is busy ({Scribe.mode})");

        var doc = new XmlDocument();
        doc.LoadXml(text);

        ScribeUtil.loading = true;
        ScribeUtil.InitFromXmlDoc(doc);
        try
        {
            if (Scribe.EnterNode("ModSettings"))
            {
                Scribe.loader.curParent = settings;
                try
                {
                    settings.ExposeData();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
        }
        catch
        {
            ScribeUtil.loading = false;
            Scribe.loader.ForceStop();
            throw;
        }

        ScribeUtil.FinalizeLoading();
    }

    private static ModSettingsKey Key(Mod mod) =>
        new(mod.Content.PackageIdPlayerFacing.ToLowerInvariant(), mod.GetType().Name);
}

[HarmonyPatch(typeof(LoadedModManager), nameof(LoadedModManager.WriteModSettings))]
static class CaptureModSettingsWritePatch
{
    static void Prefix(string modIdentifier, string modHandleName, ref string __state)
    {
        __state = null;
        if (!ModSettingsSync.ShouldCapture) return;

        try
        {
            var path = LoadedModManager.GetSettingsFilename(modIdentifier, modHandleName);
            __state = File.Exists(path) ? ModSettingsSyncRules.NormalizeText(File.ReadAllText(path)) : null;
        }
        catch (Exception e)
        {
            Log.Warning($"MP: reading settings file before write failed: {e.Message}");
        }
    }

    static void Postfix(string modIdentifier, string modHandleName, ModSettings settings, string __state)
    {
        if (!ModSettingsSync.ShouldCapture) return;

        try
        {
            ModSettingsSync.OnWritten(modIdentifier, modHandleName, settings, __state);
        }
        catch (Exception e)
        {
            Log.Error($"MP: capturing settings write of {modIdentifier}/{modHandleName} failed: {e}");
        }
    }
}
