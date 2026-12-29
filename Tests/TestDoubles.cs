// The test executable has no Dalamud references. Only the game input and host configuration are simulated.
namespace XIVVRCStatus.Services;

public enum DisplayLanguage { English, Chinese }
public sealed class Configuration
{
    public string ActiveStatusTemplate { get; set; } = "{game}";
    public bool Enabled { get; set; } = true;
    public int RefreshIntervalSeconds => 15;
    public DisplayLanguage DisplayLanguage => DisplayLanguage.English;
    public bool SendImmediately => true;
    public bool PlayNotificationSound => false;
    public string TargetIp => "127.0.0.1";
    public int TargetPort { get; set; } = 9000;
}

internal sealed class ManualClock : TimeProvider
{
    public long Milliseconds { get; set; }
    public override long TimestampFrequency => 1000;
    public override long GetTimestamp() => Milliseconds;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddMilliseconds(Milliseconds);
}

public sealed class ActionTrackerService { }

public sealed class StatusProvider
{
    internal readonly DutyProgress Duty = new();
    public uint DutyId { get; set; }
    public bool Started { get; set; }
    public bool Cutscene { get; set; }
    public string Skill { get; set; } = "";
    public int Captures { get; private set; }

    public StatusProvider(Configuration config, ActionTrackerService tracker) { }

    public bool UpdateDuty(DateTime now) => Duty.Update(DutyId, Started, Cutscene, now);
    public void MarkSent() => Duty.MarkSent();

    public bool TryCapture(out StatusSnapshot snapshot, out string error)
    {
        Captures++;
        error = "";
        var progress = Duty.InCutscene ? "Cutscene" : Duty.CompletionPending ? "Complete" : "Ready";
        snapshot = new StatusSnapshot("Game", "", "", "", "", "", "", "", "", "",
            progress, "", "", "", "", "", "", "", Skill, "", "");
        return true;
    }
}

internal static class Plugin
{
    internal static class Log
    {
        public static void Warning(Exception exception, string message) => throw new Exception(message, exception);
    }
}
