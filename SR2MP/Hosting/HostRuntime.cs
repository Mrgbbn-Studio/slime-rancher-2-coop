using System.Diagnostics;
using System.Text.Json;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Persist;
using Il2CppMonomiPark.SlimeRancher.UI.MainMenu;
using MelonLoader.Utils;
using SR2MP.Shared.Managers;
using Starlight.Storage;

namespace SR2MP.Hosting;

/// <summary>Game-backed host automation. This is not a standalone simulation server.</summary>
internal static class HostRuntime
{
    private static readonly Stopwatch Clock = new();
    private static readonly HostPromptGate PromptGate = new();
    private static readonly HostWorldReadiness WorldStability = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private static HostOptions? options;
    private static HostPolicy? policy;
    private static bool loadIssued;
    private static bool configurationFailed;
    private static string? error;
    private static string? lastReportedState;
    private static TimeSpan lastStatusWrite;
    private static bool attached;
    private static bool statusFailureLogged;
    private static bool saveInProgress;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Code Smell", "S1450",
        Justification = "Written by the StoreGameData Harmony postfix during SaveAllNow and read by the shutdown coordinator.")]
    private static bool saveWriteConfirmed;
    private static bool shutdownSaveConfirmed;

    private static string DirectoryPath => Path.Combine(MelonEnvironment.UserDataDirectory, "MrgbbnHost");
    private static string ConfigPath => Path.Combine(DirectoryPath, "host.json");
    internal static bool IsManagedHost => options?.Enabled == true && !configurationFailed;

    internal static void Initialize()
    {
        if (!File.Exists(ConfigPath))
            return; // Normal player clients retain the upstream behaviour.

        Clock.Restart();
        try
        {
            var file = new FileInfo(ConfigPath);
            if (file.Length > 16384)
                throw new FormatException("host.json is larger than 16 KiB.");
            options = HostOptions.Parse(File.ReadAllText(ConfigPath));
            policy = new HostPolicy(options);
        }
        catch (Exception ex)
        {
            configurationFailed = true;
            error = "Invalid host configuration: " + ex.Message;
            SrLogger.LogError(error);
        }
        WriteStatus();
    }

    internal static void Attach()
    {
        if (attached || options?.Enabled != true)
            return;
        attached = true;
        var hostObject = new GameObject("MRGBBN_HostSupervisor");
        hostObject.AddComponent<HostSupervisor>();
        Object.DontDestroyOnLoad(hostObject);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = options.TargetFrameRate;
    }

    internal static void SaveWritten(string fileName)
    {
        if (saveInProgress && options != null &&
            string.Equals(HostOptions.SaveIdFromFileName(fileName), options.SaveId, StringComparison.Ordinal))
            saveWriteConfirmed = true;
    }

    private static bool WorldPresent => SceneContext.Instance != null &&
        SceneContext.Instance.Player != null && SceneContext.Instance.GameModel != null &&
        SystemContext.Instance?.SceneLoader != null &&
        SystemContext.Instance.SceneLoader.IsCurrentSceneGroupGameplay();

    private static bool WorldReady => WorldPresent && !SystemContext.Instance.SceneLoader.IsSceneLoadInProgress;

    private static string? ReadActiveSave()
    {
        if (!WorldPresent || GameContext.Instance?.AutoSaveDirector == null)
            return null;
        var current = GameContext.Instance.AutoSaveDirector.CurrentSaveGameName();
        return HostOptions.IsSaveId(current) ? current : HostOptions.SaveIdFromFileName(current);
    }

    private static void TryLoadConfiguredWorld()
    {
        if (loadIssued || options?.AutoLoadSave != true || policy?.State != "waiting_save" ||
            WorldPresent || Main.Client.IsConnected || Main.Server.IsRunning ||
            GameContext.Instance?.AutoSaveDirector == null || SystemContext.Instance?.SceneLoader == null)
            return;
        var loader = SystemContext.Instance.SceneLoader;
        if (loader.IsSceneLoadInProgress)
            return;
        // The first boot uses MainMenuFromBoot, which need not equal MainMenuSceneGroup.
        // Require the real active landing UI instead of guessing scene-group aliases.
        var landingMenu = Resources.FindObjectsOfTypeAll<MainMenuLandingRootUI>()
            .FirstOrDefault(menu => menu != null && menu.isActiveAndEnabled && menu.gameObject.activeInHierarchy);
        if (landingMenu == null)
            return;

        loadIssued = true; // Never fall back to another world or retry a corrupted save.
        Summary? selected = null;
        var summaries = GameContext.Instance.AutoSaveDirector.GetSavesByGameName(options.SaveId);
        foreach (var summary in summaries)
        {
            if (summary == null || summary.IsInvalid || !string.Equals(summary.Name, options.SaveId, StringComparison.Ordinal))
                continue;
            if (selected == null || summary.SaveNumber > selected.SaveNumber)
                selected = summary;
        }
        if (selected == null)
        {
            policy.Fault("No readable autosave exists for the configured saveId. No world was created or substituted.", false);
            return;
        }
        SrLogger.LogMessage("MRGBBN host: loading the explicitly configured world.");
        GameContext.Instance.AutoSaveDirector.BeginLoad(selected.SaveIdentifier);
    }

    private static bool TryContinueTitlePrompt()
    {
        if (options?.AutoLoadSave != true || policy?.State != "waiting_save" || WorldPresent)
            return false;
        foreach (var prompt in Resources.FindObjectsOfTypeAll<StandaloneEngagementPrompt>())
        {
            if (prompt == null)
                continue;
            var visible = prompt.isActiveAndEnabled && prompt.gameObject.activeInHierarchy &&
                prompt.InteractionPrompt != null && prompt.InteractionPrompt.activeInHierarchy;
            if (!PromptGate.TryClaimAction(options, policy.State, visible, WorldPresent,
                    Main.Client.IsConnected, prompt._shouldForceUserSelection))
                continue;

            // Invoke the normal title input handler once. Account establishment and platform
            // checks remain inside the game's normal path; no success callback is called here.
            SrLogger.LogMessage("MRGBBN host: continuing the visible title prompt using its normal input handler.");
            try
            {
                // The IL2CPP interop CallbackContext is a reference wrapper around a value
                // type. default is null and cannot be marshalled into this native callback.
                prompt.OnInteract(new UnityEngine.InputSystem.InputAction.CallbackContext());
            }
            catch (Exception ex)
            {
                // Never retry or infer success from the call: subsequent ticks verify
                // actual game readiness, including any asynchronous platform setup.
                SrLogger.LogWarning("MRGBBN title input callback raised an exception; waiting for the game's normal transition within the configured timeout: " + ex);
            }
            return true;
        }
        return false;
    }

    internal static bool AuthorizeServerStart(int port)
    {
        if (configurationFailed)
            return false;
        if (options?.Enabled != true)
            return true;
        if (policy == null || policy.State is "error" or "stopped" or "stopping" || !WorldReady || !WorldStability.IsReady ||
            !string.Equals(ReadActiveSave(), options.SaveId, StringComparison.Ordinal) || port != options.Port ||
            Main.Client.IsConnected)
        {
            SrLogger.LogWarning("Managed host rejected a start request: world, state or port does not match host.json.");
            return false;
        }
        return true;
    }

    internal static bool AuthorizeClientConnect()
    {
        if (HostPolicy.AllowsClientConnection(configurationFailed, options))
            return true;
        SrLogger.LogWarning("Managed host cannot join another server. Disable host mode and restart to use this copy as a player client.");
        return false;
    }

    internal static void Tick()
    {
        if (options?.Enabled != true || policy == null)
            return;
        try
        {
            if (HandleStopRequest())
                return;
            var activeSave = ReadActiveSave();
            var stable = WorldStability.Observe(activeSave, WorldReady);
            var ready = policy.State == "hosting" ? WorldPresent : stable;
            var action = policy.Observe(Clock.Elapsed, activeSave, ready,
                Main.Server.IsRunning, Main.Client.IsConnected);
            if (TryContinueTitlePrompt())
            {
                WriteStatus();
                return; // Do not touch contexts while the title input starts a transition.
            }
            TryLoadConfiguredWorld();
            if (action == HostAction.Start)
            {
                // Back up before opening the UDP socket. A failed backup prevents hosting.
                if (!SaveBackupManager.BackupNow())
                    policy.Fault("Could not back up the selected world before hosting.", false);
                else
                {
                    MenuEUtil.CloseOpenMenu();
                    Main.Server.Start(options.Port, options.EnableIPv6);
                    if (!Main.Server.IsRunning)
                        policy.Fault("The host failed to bind its configured port; inspect the game log.", false);
                }
            }
            else if (action == HostAction.Stop)
                Main.Server.Close();
        }
        catch (Exception ex)
        {
            SrLogger.LogError("MRGBBN host supervisor exception: " + ex);
            policy.Fault("Host supervisor failed: " + ex.Message, Main.Server.IsRunning);
            if (Main.Server.IsRunning)
                Main.Server.Close();
        }

        if (lastReportedState != policy.State || Clock.Elapsed - lastStatusWrite >= TimeSpan.FromSeconds(5))
            WriteStatus();
    }

    private static bool HandleStopRequest()
    {
        var path = Path.Combine(DirectoryPath, "stop.request");
        if (!File.Exists(path) || options == null || policy == null || policy.State is "error" or "stopped")
            return false;
        var runId = Environment.GetEnvironmentVariable("MRGBBN_HOST_RUN_ID");
        if (string.IsNullOrEmpty(runId))
            return false;
        if (new FileInfo(path).Length > 1024)
            throw new FormatException("stop.request exceeds 1 KiB.");
        // The runner writes its launch UUID as plain UTF-8. Stale requests never affect a new run.
        if (!string.Equals(File.ReadAllText(path).Trim(), runId, StringComparison.Ordinal))
            return false;

        var correctWorld = string.Equals(ReadActiveSave(), options.SaveId, StringComparison.Ordinal);
        if (correctWorld && WorldPresent && !WorldReady)
            return false; // Defer a stop during scene streaming; the runner bounds the wait.

        if (!WorldReady || !correctWorld)
        {
            policy.Fault("Shutdown request rejected: the configured world is not ready to save.", Main.Server.IsRunning);
            if (Main.Server.IsRunning)
                Main.Server.Close();
            WriteStatus();
            return true;
        }

        var director = GameContext.Instance.AutoSaveDirector;
        var storage = director._storageProvider?.TryCast<FileStorageProvider>();
        if (storage == null)
            throw new InvalidOperationException("Managed shutdown requires the game's file storage provider.");

        policy.BeginStop();
        WriteStatus();
        if (Main.Server.IsRunning)
            Main.Server.Close();

        saveWriteConfirmed = false;
        saveInProgress = true;
        bool saved;
        try
        {
            saved = director.SaveAllNow();
        }
        finally
        {
            saveInProgress = false;
        }
        if (!saved || !saveWriteConfirmed)
            throw new IOException("The game did not confirm writing the configured save. The process will not exit automatically.");

        storage.Flush();
        if (!SaveBackupManager.BackupNow())
            throw new IOException("The save was flushed, but the final backup failed. The process will not exit automatically.");

        File.Delete(path);
        shutdownSaveConfirmed = true;
        policy.CompleteStop();
        WriteStatus();
        Application.Quit();
        return true;
    }

    private static void WriteStatus()
    {
        var state = configurationFailed ? "error" : policy?.State ?? "disabled";
        var message = configurationFailed ? error : policy?.Message;
        if (lastReportedState != state)
            SrLogger.LogMessage($"MRGBBN host: {state}: {message}");
        lastReportedState = state;
        lastStatusWrite = Clock.Elapsed;
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var payload = JsonSerializer.Serialize(new
            {
                state,
                message,
                updatedUtc = DateTimeOffset.UtcNow,
                processId = Environment.ProcessId,
                runId = Environment.GetEnvironmentVariable("MRGBBN_HOST_RUN_ID") ?? string.Empty,
                saveId = options?.SaveId,
                port = options?.Port,
                connectedClients = Main.Server?.IsRunning == true ? Main.Server.GetClientCount : 0,
                automaticSaveLoading = options?.AutoLoadSave == true,
                shutdownSaveConfirmed
            }, JsonOptions);
            var path = Path.Combine(DirectoryPath, "status.json");
            var temp = path + ".tmp";
            File.WriteAllText(temp, payload);
            File.Move(temp, path, true);
            statusFailureLogged = false;
        }
        catch (Exception ex)
        {
            if (!statusFailureLogged)
                SrLogger.LogWarning("Cannot write managed host status: " + ex.Message);
            statusFailureLogged = true;
        }
    }
}

[InjectIntoIL]
internal sealed class HostSupervisor : MonoBehaviour
{
    private float nextTick;

    public void Update()
    {
        if (UnityEngine.Time.realtimeSinceStartup < nextTick)
            return;
        nextTick = UnityEngine.Time.realtimeSinceStartup + 1f;
        HostRuntime.Tick();
    }
}

[HarmonyPatch(typeof(FileStorageProvider), nameof(FileStorageProvider.StoreGameData))]
internal static class HostSaveWrittenPatch
{
    public static void Postfix(string name) => HostRuntime.SaveWritten(name);
}
