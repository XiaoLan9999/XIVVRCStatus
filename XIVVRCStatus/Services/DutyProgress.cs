using System;

namespace XIVVRCStatus.Services;

internal sealed class DutyProgress
{
    private uint dutyId;
    private DateTime? startedUtc;

    public bool InCutscene { get; private set; }
    public bool CompletionPending { get; private set; }
    public TimeSpan? Elapsed { get; private set; }

    // Only framework updates advance the clock. Rendering previews never consumes a transition.
    public bool Update(uint id, bool started, bool cutscene, DateTime utcNow)
    {
        if (id != dutyId)
        {
            dutyId = id;
            startedUtc = null;
            Elapsed = null;
            CompletionPending = false;
        }

        var wasInCutscene = InCutscene;
        InCutscene = cutscene;
        if (id == 0 || cutscene)
        {
            return false;
        }

        if (started)
        {
            startedUtc ??= utcNow;
            Elapsed = utcNow - startedUtc.Value;
            CompletionPending = false;
            return false;
        }

        if (startedUtc == null)
        {
            return wasInCutscene && CompletionPending;
        }

        startedUtc = null;
        Elapsed = null;
        CompletionPending = true;
        return true;
    }

    public void MarkSent()
    {
        if (!InCutscene)
        {
            CompletionPending = false;
        }
    }
}
