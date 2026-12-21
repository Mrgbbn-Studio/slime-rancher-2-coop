using SR2MP.Hosting;

const string SelectedSave = "20260722122725_36";
var passed = 0;
var failed = 0;

void Check(string name, Action test)
{
    try { test(); Console.WriteLine("PASS " + name); passed++; }
    catch (Exception ex) { Console.WriteLine("FAIL " + name + ": " + ex.Message); failed++; }
}
void Expect(bool condition, string message = "Unexpected result")
{
    if (!condition) throw new Exception(message);
}
void Invalid(string json)
{
    try { HostOptions.Parse(json); }
    catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException) { return; }
    throw new Exception("Invalid configuration accepted: " + json);
}
HostPolicy Policy() => new(new HostOptions { Enabled = true, SaveId = SelectedSave });
HostAction Observe(HostPolicy policy, int seconds, string? save = SelectedSave,
    bool ready = true, bool server = false, bool client = false)
    => policy.Observe(TimeSpan.FromSeconds(seconds), save, ready, server, client);

Check("Missing enabled never opens a host", () => Expect(!HostOptions.Parse("{}").Enabled));
Check("Player copies without host configuration can connect", () =>
    Expect(HostPolicy.AllowsClientConnection(false, null)));
Check("Explicitly disabled host mode permits client connection", () =>
    Expect(HostPolicy.AllowsClientConnection(false, new HostOptions())));
Check("Enabled host cannot connect and replace its world", () =>
    Expect(!HostPolicy.AllowsClientConnection(false, new HostOptions { Enabled = true, SaveId = SelectedSave })));
Check("Malformed host configuration blocks client connection", () =>
    Expect(!HostPolicy.AllowsClientConnection(true, null)));
Check("Default player client does not touch title input", () =>
    Expect(!new HostPromptGate().TryClaimAction(null, "waiting_save", true, false, false)));
Check("Disabled host does not touch title input", () =>
    Expect(!new HostPromptGate().TryClaimAction(new HostOptions(), "waiting_save", true, false, false)));
Check("Manual-load host does not touch title input", () =>
    Expect(!new HostPromptGate().TryClaimAction(new HostOptions { Enabled = true, AutoLoadSave = false }, "waiting_save", true, false, false)));
Check("Unattended host continues only an actually visible prompt once", () =>
{
    var gate = new HostPromptGate();
    var options = new HostOptions { Enabled = true, SaveId = SelectedSave };
    Expect(!gate.TryClaimAction(options, "waiting_save", false, false, false));
    Expect(gate.TryClaimAction(options, "waiting_save", true, false, false));
    Expect(!gate.TryClaimAction(options, "waiting_save", true, false, false));
});
Check("Title input is blocked on timeout or another session", () =>
{
    var options = new HostOptions { Enabled = true, SaveId = SelectedSave };
    Expect(!new HostPromptGate().TryClaimAction(options, "error", true, false, false));
    Expect(!new HostPromptGate().TryClaimAction(options, "waiting_save", true, true, false));
    Expect(!new HostPromptGate().TryClaimAction(options, "waiting_save", true, false, true));
});
Check("An account-selection prompt is left to the normal user flow", () =>
{
    var gate = new HostPromptGate();
    var options = new HostOptions { Enabled = true, SaveId = SelectedSave };
    Expect(!gate.TryClaimAction(options, "waiting_save", true, false, false, true));
    Expect(gate.TryClaimAction(options, "waiting_save", true, false, false, false));
});
Check("Attempted title action is never retried after callback failure", () =>
{
    var gate = new HostPromptGate();
    var policy = Policy();
    var options = new HostOptions { Enabled = true, SaveId = SelectedSave };
    Expect(gate.TryClaimAction(options, policy.State, true, false, false));
    // A native callback exception does not prove whether its asynchronous transition started.
    Expect(Observe(policy, 1, null, false) == HostAction.None && policy.State == "waiting_save");
    Expect(!gate.TryClaimAction(options, policy.State, true, false, false));
    Expect(Observe(policy, 2) == HostAction.Start);
});
Check("Startup requires two stable samples for same world", () =>
{
    var readiness = new HostWorldReadiness();
    Expect(!readiness.Observe(SelectedSave, true));
    Expect(readiness.Observe(SelectedSave, true));
    Expect(!readiness.Observe("20260722122725_37", true));
});
Check("World streaming resets initial readiness", () =>
{
    var readiness = new HostWorldReadiness();
    readiness.Observe(SelectedSave, true);
    Expect(!readiness.Observe(SelectedSave, false));
    Expect(!readiness.Observe(SelectedSave, true));
    Expect(readiness.Observe(SelectedSave, true));
    Expect(!readiness.Observe(null, true));
});
Check("Explicit config values are parsed", () =>
{
    var config = HostOptions.Parse("{\"enabled\":true,\"saveId\":\"" + SelectedSave + "\",\"port\":2525,\"autoLoadSave\":false}");
    Expect(config.Enabled && config.SaveId == SelectedSave && config.Port == 2525 && !config.AutoLoadSave);
});
Check("Empty selected world rejected", () => Invalid("{\"enabled\":true}"));
Check("Traversal selected world rejected", () => Invalid("{\"enabled\":true,\"saveId\":\"../save\"}"));
Check("Autosave filename cannot replace world id", () => Expect(!HostOptions.IsSaveId(SelectedSave + "_0.sav")));
Check("Duplicate keys rejected", () => Invalid("{\"enabled\":false,\"enabled\":true}"));
Check("Typos rejected", () => Invalid("{\"enable\":true}"));
Check("Wrong JSON field type rejected", () => Invalid("{\"enabled\":\"true\"}"));
Check("Invalid port rejected", () => { Invalid("{\"port\":0}"); Invalid("{\"port\":65536}"); });
Check("Invalid readiness timeout rejected", () => { Invalid("{\"readinessTimeoutSeconds\":14}"); Invalid("{\"readinessTimeoutSeconds\":1801}"); });
Check("Invalid frame rate rejected", () => { Invalid("{\"targetFrameRate\":14}"); Invalid("{\"targetFrameRate\":121}"); });
Check("Autosave name maps only to exact world", () =>
{
    Expect(HostOptions.SaveIdFromFileName(SelectedSave + "_0.sav") == SelectedSave);
    Expect(HostOptions.SaveIdFromFileName(SelectedSave + "_17") == SelectedSave);
    Expect(HostOptions.SaveIdFromFileName("../" + SelectedSave + "_0.sav") == null);
    Expect(HostOptions.SaveIdFromFileName(SelectedSave) == null);
});
Check("Disabled host never acts", () => Expect(Observe(new HostPolicy(new HostOptions()), 300, server: true) == HostAction.None));
Check("No world means wait, never host", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1, null, false) == HostAction.None && policy.State == "waiting_save");
});
Check("World must finish loading before host", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1, ready: false) == HostAction.None && policy.State == "waiting_world");
    Expect(Observe(policy, 2) == HostAction.Start);
});
Check("Host starts once and records readiness", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1) == HostAction.Start);
    Expect(Observe(policy, 2) == HostAction.None);
    Expect(Observe(policy, 3, server: true) == HostAction.None && policy.State == "hosting");
    Expect(Observe(policy, 9999, server: true) == HostAction.None && policy.State == "hosting");
});
Check("Wrong world fails closed permanently", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1, "20260722122725_37") == HostAction.None && policy.State == "error");
    Expect(Observe(policy, 2) == HostAction.None && policy.State == "error");
    Expect(Observe(policy, 3, server: true) == HostAction.Stop);
});
Check("Wrong world on open server stops it", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1, "20260722122725_37", server: true) == HostAction.Stop);
});
Check("Client connection prevents hosting", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1, client: true) == HostAction.None && policy.State == "error");
});
Check("Readiness deadline prevents late startup", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 180) == HostAction.None && policy.State == "error");
});
Check("Binding timeout is terminal", () =>
{
    var policy = Policy();
    Observe(policy, 1);
    Expect(Observe(policy, 180) == HostAction.None && policy.State == "error");
});
Check("Lost world closes existing host", () =>
{
    var policy = Policy();
    Observe(policy, 1); Observe(policy, 2, server: true);
    Expect(Observe(policy, 3, null, false, true) == HostAction.Stop && policy.State == "error");
});
Check("Manual stop stays stopped", () =>
{
    var policy = Policy();
    Observe(policy, 1); Observe(policy, 2, server: true);
    Expect(Observe(policy, 3) == HostAction.None && policy.State == "stopped");
    Expect(Observe(policy, 4) == HostAction.None && policy.State == "stopped");
});
Check("Open listener without verified world is closed", () =>
{
    var policy = Policy();
    Expect(Observe(policy, 1, null, false, true) == HostAction.Stop && policy.State == "error");
});
Check("Shutdown latches state until saved acknowledgement", () =>
{
    var policy = Policy();
    Observe(policy, 1); Observe(policy, 2, server: true);
    policy.BeginStop();
    Expect(policy.State == "stopping");
    Expect(Observe(policy, 3) == HostAction.None);
    Expect(Observe(policy, 4, server: true) == HostAction.Stop);
    policy.CompleteStop();
    Expect(policy.State == "stopped");
});
Check("Failed shutdown remains an error", () =>
{
    var policy = Policy();
    policy.BeginStop();
    policy.Fault("Save failed", false);
    Expect(Observe(policy, 3) == HostAction.None && policy.State == "error");
});

Console.WriteLine($"{passed} passed; {failed} failed.");
return failed == 0 ? 0 : 1;
