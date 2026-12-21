namespace SR2MP;

/// <summary>Checks the game API targeted by this private fork without interactive update dialogs.</summary>
internal static class StartupCheck
{
    public static void Initialize()
    {
        var reported = MelonLoader.InternalUtils.UnityInformationHandler.GameVersion ?? string.Empty;
        var installed = reported.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (!string.Equals(installed, BuildInfo.ExactGameVersion, StringComparison.Ordinal))
        {
            SrLogger.LogError($"MRGBBN fork requires Slime Rancher 2 {BuildInfo.ExactGameVersion}; detected '{reported}'. " +
                              "Stopping before opening a world. Rebuild and validate against the installed game version.");
            Application.Quit();
            return;
        }

        // Upstream's online version check opens modal Windows dialogs and can terminate
        // a running host when a newer upstream release appears. This private fork uses
        // pinned dependencies and explicit upgrades instead.
        SrLogger.LogMessage($"MRGBBN experimental fork {BuildInfo.Version}; game {reported}. " +
                            "Use this identical fork on all players. Full gameplay compatibility is not certified.");
    }
}
