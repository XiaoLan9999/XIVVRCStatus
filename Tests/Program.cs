using XIVVRCStatus.Services;

var clock = new ManualClock();
var config = new Configuration();
var provider = new StatusProvider(config, new ActionTrackerService());
var packets = new List<byte[]>();
var service = new VrcChatboxService(config, provider, clock, (data, _) => packets.Add(data));

void Tick(long ms, bool skillChanged = false)
{
    clock.Milliseconds = ms;
    if (skillChanged) service.RequestStatusCheck();
    service.Update();
}

Tick(999);
Check(packets.Count == 0, "startup delay");
Tick(1000);
Check(packets.Count == 1 && service.LastMessage == "Game", "first refresh");
for (var ms = 1001; ms < 2000; ms++) Tick(ms, true);
Check(provider.Captures == 1, "coalesce actions before building the next snapshot");
Tick(2000);
Check(provider.Captures == 2 && packets.Count == 1, "no duplicated packets for a template without skill");
Tick(16000);
Check(packets.Count == 2, "unchanged skill events do not postpone periodic refresh");

config.ActiveStatusTemplate = "{game} {skill}";
provider.Skill = "First";
Tick(16100, true);
provider.Skill = "Last";
Tick(16999, true);
Check(packets.Count == 2, "one second floor");
Tick(17000);
Check(packets.Count == 3 && packets[^1].SequenceEqual(
    OscMessageEncoder.BuildChatboxInput("Game Last", true, false)), "latest state encoded");
Check(service.SendStatus() && service.ClearChatbox() && packets.Count == 5, "manual send and clear");

config.Enabled = false;
provider.DutyId = 7;
provider.Started = true;
config.ActiveStatusTemplate = "{duty_progress}";
Tick(18000);
Tick(20000);
Check(provider.Duty.Elapsed == TimeSpan.FromSeconds(2), "elapsed time");
provider.Started = false;
Tick(21000);
for (var i = 0; i < 10; i++)
    Check(service.GetPreview() == "Complete", "preview never consumes completion");
Check(packets.Count == 5, "disabled automatic updates");

config.TargetPort = 0;
Check(!service.SendStatus() && provider.Duty.CompletionPending, "failed send keeps completion");
config.TargetPort = 9000;
provider.Cutscene = true;
Tick(22000);
Check(service.SendStatus() && provider.Duty.CompletionPending, "cutscene does not consume completion");
provider.Cutscene = false;
config.Enabled = true;
Tick(23000);
Check(service.LastMessage == "Complete" && !provider.Duty.CompletionPending, "successful send consumes completion");
Check(service.GetPreview() == "Ready", "completion shown once");
provider.Started = true;
Tick(24000);
Tick(25000);
provider.DutyId = 8;
Tick(26000);
Check(provider.Duty.Elapsed == TimeSpan.Zero, "different duty restarts timer");
provider.DutyId = 0;
Tick(27000);
Check(provider.Duty.Elapsed == null && !provider.Duty.CompletionPending, "leaving duty resets state");
provider.DutyId = 9;
provider.Started = true;
Tick(28000);
provider.Started = false;
Tick(29000);
Check(service.LastMessage == "Complete" && !provider.Duty.CompletionPending, "completion without preview");
config.ActiveStatusTemplate = "{game}";
service.RequestImmediateSend();
Tick(29001);
Check(service.LastMessage == "Complete", "settings refresh respects the minimum interval");
Tick(30000);
Check(service.LastMessage == "Game", "deferred settings refresh is retained");
Console.WriteLine("Automatic refresh, preview, completion lifecycle, and manual controls passed.");

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}
