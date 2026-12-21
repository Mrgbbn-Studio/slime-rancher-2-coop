namespace SR2MP.Hosting;

internal enum HostAction
{
    None,
    Start,
    Stop
}

/// <summary>Only claims one ordinary title-screen input for an opted-in unattended host.</summary>
internal sealed class HostPromptGate
{
    private bool actionClaimed;

    internal bool TryClaimAction(HostOptions? options, string? state, bool promptVisible,
        bool worldPresent, bool clientConnected, bool userSelectionRequired = false)
    {
        if (actionClaimed || options?.Enabled != true || !options.AutoLoadSave ||
            state != "waiting_save" || !promptVisible || worldPresent || clientConnected || userSelectionRequired)
            return false;
        actionClaimed = true;
        return true;
    }
}

/// <summary>Requires two consecutive ready samples for the same world before startup.</summary>
internal sealed class HostWorldReadiness
{
    private string? previousSave;
    internal bool IsReady { get; private set; }

    internal bool Observe(string? saveId, bool ready)
    {
        IsReady = ready && saveId != null && string.Equals(saveId, previousSave, StringComparison.Ordinal);
        previousSave = ready ? saveId : null;
        return IsReady;
    }
}

/// <summary>Pure state machine. Faults and manual stops require a process restart.</summary>
internal sealed class HostPolicy
{
    private readonly HostOptions options;
    private readonly TimeSpan timeout;
    private bool terminal;
    private bool startIssued;

    internal string State { get; private set; }
    internal string Message { get; private set; }

    internal static bool AllowsClientConnection(bool configurationFailed, HostOptions? options)
        => !configurationFailed && options?.Enabled != true;

    internal HostPolicy(HostOptions options)
    {
        options.Validate();
        this.options = options;
        timeout = TimeSpan.FromSeconds(options.ReadinessTimeoutSeconds);
        State = options.Enabled ? "waiting_save" : "disabled";
        Message = options.Enabled ? "Waiting for the explicitly configured world to load." : "Automatic hosting is disabled.";
    }

    internal HostAction Observe(TimeSpan elapsed, string? loadedSaveId, bool worldReady,
        bool serverRunning, bool clientConnected)
    {
        if (!options.Enabled)
            return HostAction.None;
        if (terminal)
            return serverRunning ? HostAction.Stop : HostAction.None;
        if (clientConnected)
            return Fault("Host mode cannot join another server.", serverRunning);
        if (loadedSaveId != null && !string.Equals(loadedSaveId, options.SaveId, StringComparison.Ordinal))
            return Fault("The loaded world does not match the configured saveId. Hosting is blocked.", serverRunning);

        if (State == "hosting")
        {
            if (!worldReady || loadedSaveId == null)
                return Fault("The active world was unloaded. Hosting has stopped.", serverRunning);
            if (!serverRunning)
            {
                terminal = true;
                State = "stopped";
                Message = "Hosting stopped. Restart the game to start another managed session.";
            }
            return HostAction.None;
        }

        if (serverRunning && (!worldReady || loadedSaveId == null))
            return Fault("A server was started before the configured world was verified.", true);

        if (elapsed >= timeout)
            return Fault(startIssued ? "Hosting did not become ready before the timeout." :
                "The configured world did not become ready before the timeout.", serverRunning);

        if (worldReady && loadedSaveId != null)
        {
            if (serverRunning)
            {
                State = "hosting";
                Message = "The configured world is hosting.";
                return HostAction.None;
            }
            if (!startIssued)
            {
                startIssued = true;
                State = "starting";
                Message = "Starting the configured world host.";
                return HostAction.Start;
            }
        }

        if (!startIssued)
        {
            State = loadedSaveId == null ? "waiting_save" : "waiting_world";
            Message = loadedSaveId == null ? "Waiting for the explicitly configured world to load." :
                "The configured save was read; waiting for its scene and player.";
        }
        return HostAction.None;
    }

    internal HostAction Fault(string message, bool serverRunning)
    {
        State = "error";
        Message = message;
        terminal = true;
        return serverRunning ? HostAction.Stop : HostAction.None;
    }

    internal void BeginStop()
    {
        terminal = true;
        State = "stopping";
        Message = "Closing the host and saving the configured world.";
    }

    internal void CompleteStop()
    {
        State = "stopped";
        Message = "The configured world was saved and flushed; the game is exiting.";
    }
}
