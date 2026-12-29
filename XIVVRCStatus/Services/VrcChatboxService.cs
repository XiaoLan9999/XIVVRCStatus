using System;
using System.Net;
using System.Net.Sockets;

namespace XIVVRCStatus.Services;

public sealed class VrcChatboxService
{
    private readonly Configuration configuration;
    private readonly StatusProvider statusProvider;
    private readonly TimeProvider clock;
    private readonly Action<byte[], IPEndPoint> sendPacket;
    private long lastRefresh;
    private long? lastAttempt;
    private int refreshDelay = 1;
    private bool refreshRequested;
    private volatile bool statusChanged;

    public VrcChatboxService(Configuration configuration, ActionTrackerService actionTracker)
        : this(configuration, new StatusProvider(configuration, actionTracker), TimeProvider.System, SendUdp)
    {
    }

    internal VrcChatboxService(Configuration configuration, StatusProvider statusProvider,
        TimeProvider clock, Action<byte[], IPEndPoint> sendPacket)
    {
        this.configuration = configuration;
        this.statusProvider = statusProvider;
        this.clock = clock;
        this.sendPacket = sendPacket;
        lastRefresh = clock.GetTimestamp();
    }

    public DateTime? LastSentUtc { get; private set; }
    public string LastMessage { get; private set; } = string.Empty;
    public string LastError { get; private set; } = string.Empty;

    public void Update()
    {
        if (statusProvider.UpdateDuty(clock.GetUtcNow().UtcDateTime)
            && configuration.ActiveStatusTemplate.Contains("{duty_progress}", StringComparison.OrdinalIgnoreCase))
        {
            // Consecutive duties can render identical completion messages.
            RequestImmediateSend();
        }

        if (!configuration.Enabled)
        {
            return;
        }

        var now = clock.GetTimestamp();
        var refreshDue = refreshRequested || clock.GetElapsedTime(lastRefresh, now).TotalSeconds >= refreshDelay;
        if (!refreshDue && !statusChanged)
        {
            return;
        }

        if (lastAttempt is { } previous && clock.GetElapsedTime(previous, now) < TimeSpan.FromSeconds(1))
        {
            return;
        }

        lastAttempt = now;
        refreshRequested = false;
        statusChanged = false;
        var sent = TrySendStatus(skipUnchanged: !refreshDue);
        if (refreshDue || sent)
        {
            lastRefresh = now;
            refreshDelay = Math.Clamp(configuration.RefreshIntervalSeconds, 1, 300);
        }
    }

    public void RequestImmediateSend() => refreshRequested = true;

    internal void RequestStatusCheck() => statusChanged = true;

    public string GetPreview()
    {
        return TryBuildStatus(out var message, out var error) ? message : error;
    }

    public bool SendStatus() => TrySendStatus(skipUnchanged: false);

    private bool TrySendStatus(bool skipUnchanged)
    {
        if (!TryBuildStatus(out var message, out var error))
        {
            LastError = error;
            return false;
        }

        if ((skipUnchanged && message == LastMessage) || !SendText(message))
        {
            return false;
        }

        statusProvider.MarkSent();
        return true;
    }

    public bool ClearChatbox()
    {
        return SendText(string.Empty, true, false);
    }

    private bool TryBuildStatus(out string message, out string error)
    {
        if (!statusProvider.TryCapture(out var snapshot, out error))
        {
            message = string.Empty;
            return false;
        }

        message = TemplateRenderer.Render(configuration.ActiveStatusTemplate, snapshot);
        if (string.IsNullOrWhiteSpace(message))
        {
            error = configuration.DisplayLanguage == DisplayLanguage.Chinese
                ? "渲染后的状态文本为空。"
                : "The rendered status message is empty.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private bool SendText(string text)
    {
        return SendText(text, configuration.SendImmediately, configuration.PlayNotificationSound);
    }

    private bool SendText(string text, bool sendImmediately, bool playNotificationSound)
    {
        if (!IPAddress.TryParse(configuration.TargetIp, out var ipAddress))
        {
            LastError = IsChinese ? "目标 IP 不是有效的 IP 地址。" : "Target IP is not a valid IP address.";
            return false;
        }

        if (configuration.TargetPort is < 1 or > 65535)
        {
            LastError = IsChinese ? "目标端口必须在 1 到 65535 之间。" : "Target port must be between 1 and 65535.";
            return false;
        }

        try
        {
            var packet = OscMessageEncoder.BuildChatboxInput(
                ChatboxText.Sanitize(text),
                sendImmediately,
                playNotificationSound);
            var endpoint = new IPEndPoint(ipAddress, configuration.TargetPort);

            sendPacket(packet, endpoint);

            lastAttempt = clock.GetTimestamp();
            LastSentUtc = clock.GetUtcNow().UtcDateTime;
            LastMessage = text;
            LastError = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            LastError = IsChinese ? $"OSC 发送失败：{exception.Message}" : $"OSC send failed: {exception.Message}";
            Plugin.Log.Warning(exception, "Failed to send VRChat OSC chatbox message.");
            return false;
        }
    }

    private static void SendUdp(byte[] packet, IPEndPoint endpoint)
    {
        using var client = new UdpClient(endpoint.AddressFamily);
        client.Send(packet, packet.Length, endpoint);
    }

    private bool IsChinese => configuration.DisplayLanguage == DisplayLanguage.Chinese;
}
