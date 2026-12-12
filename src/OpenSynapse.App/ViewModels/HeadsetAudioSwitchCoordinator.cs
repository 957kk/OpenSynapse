using OpenSynapse.Core.Audio;
using OpenSynapse.Core.Diagnostics;
using OpenSynapse.Core.Storage;
using OpenSynapse.Windows.Devices;

namespace OpenSynapse.App.ViewModels;

/// <summary>
/// Applies the opt-in headset power policy to the Windows default playback device.
/// The policy is fed with the raw radio-link sample from the device watch loop and
/// runs the actual Core Audio switch on a worker thread so the UI pass never waits
/// on an undocumented COM call.
/// </summary>
internal sealed class HeadsetAudioSwitchCoordinator
{
    private const string LogCategory = "headset-audio-switch";
    private readonly AppBehaviorSettings? _settings;
    private readonly LocalDiagnosticLog _log;
    private readonly HeadsetPowerAudioSwitchPolicy _policy = new();
    private readonly SemaphoreSlim _applyGate = new(1, 1);
    private string? _devicePath;

    internal HeadsetAudioSwitchCoordinator(AppBehaviorSettings? settings, LocalDiagnosticLog log)
    {
        _settings = settings;
        _log = log;
    }

    /// <summary>The container of the tracked headset, learned from the first sample.</summary>
    internal string? KnownHeadsetContainerId { get; private set; }

    internal string? KnownHeadsetName { get; private set; }

    internal void Observe(RazerHeadsetAudioConnection connection, bool? linkState)
    {
        if (_settings is not { HeadsetAudioSwitchEnabled: true })
        {
            _policy.Reset();
            return;
        }

        // Follow one headset. A second wireless headset is ignored rather than
        // letting two devices drive one policy and fight over the default endpoint.
        if (_devicePath is null)
        {
            _devicePath = connection.DevicePath;
            KnownHeadsetContainerId = connection.ContainerId;
            KnownHeadsetName = connection.Name;
            _log.TryWrite(LogCategory,
                $"tracking pid=0x{connection.ProductId:X4} transport={connection.Transport} " +
                $"container={connection.ContainerId ?? "-"}");
        }
        else if (!StringComparer.OrdinalIgnoreCase.Equals(_devicePath, connection.DevicePath))
        {
            return;
        }

        var action = _policy.Observe(linkState);
        if (action == HeadsetPowerAudioSwitchAction.None)
        {
            return;
        }

        _ = ApplyAsync(action, connection);
    }

    private async Task ApplyAsync(
        HeadsetPowerAudioSwitchAction action,
        RazerHeadsetAudioConnection connection)
    {
        if (!await _applyGate.WaitAsync(0).ConfigureAwait(false))
        {
            _log.TryWrite(LogCategory, $"skipped {action}: an earlier switch is still running.");
            return;
        }

        try
        {
            await Task.Run(() => Apply(action, connection)).ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or System.Runtime.InteropServices.COMException or
                UnauthorizedAccessException or IOException)
        {
            _log.TryWrite(LogCategory, $"{action} failed: {exception.Message}");
        }
        finally
        {
            _applyGate.Release();
        }
    }

    private void Apply(HeadsetPowerAudioSwitchAction action, RazerHeadsetAudioConnection connection)
    {
        var endpoints = WindowsPlaybackEndpointCatalog.EnumerateActive();
        var headset = FindByContainer(endpoints, connection.ContainerId);
        if (headset is null)
        {
            _log.TryWrite(LogCategory,
                $"no playback endpoint matches container {connection.ContainerId ?? "-"}; nothing to switch.");
            return;
        }

        var current = endpoints.FirstOrDefault(endpoint => endpoint.IsDefaultMultimedia) ??
                      endpoints.FirstOrDefault(endpoint => endpoint.IsDefaultConsole);
        var fallback = ResolveFallback(endpoints);

        if (action == HeadsetPowerAudioSwitchAction.SwitchToHeadset)
        {
            if (current?.Id == headset.Id)
            {
                _log.TryWrite(LogCategory, "headset is already the default playback device.");
                return;
            }

            // Only take over from the configured fallback (or an unassigned
            // default). A device the user picked by hand stays untouched.
            if (current is not null && (fallback is null || current.Id != fallback.Id))
            {
                _log.TryWrite(LogCategory,
                    $"left \"{current.FriendlyName}\" alone: it is neither the headset nor the fallback.");
                return;
            }

            SetDefault(headset, "headset");
            return;
        }

        if (current?.Id != headset.Id)
        {
            _log.TryWrite(LogCategory,
                $"headset is off but \"{current?.FriendlyName ?? "another device"}\" is the default; not switching.");
            return;
        }

        if (fallback is null)
        {
            _log.TryWrite(LogCategory,
                "headset is off and no fallback playback device is configured.");
            return;
        }

        SetDefault(fallback, "fallback");
    }

    private void SetDefault(WindowsPlaybackEndpoint endpoint, string target)
    {
        if (WindowsPlaybackEndpointCatalog.TrySetDefault(endpoint.Id, out var error))
        {
            _log.TryWrite(LogCategory,
                $"headset {target} -> default is now \"{endpoint.FriendlyName}\" ({endpoint.Id}).");
            return;
        }

        _log.TryWrite(LogCategory,
            $"could not switch to {target} \"{endpoint.FriendlyName}\": {error}");
    }

    private WindowsPlaybackEndpoint? ResolveFallback(
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints)
    {
        if (_settings is null)
        {
            return null;
        }

        // The endpoint id is stable until the driver rebuilds the endpoint; the
        // friendly name covers a reinstall or a dongle moved to another port.
        var storedId = _settings.HeadsetAudioSwitchFallbackEndpointId;
        if (!string.IsNullOrWhiteSpace(storedId))
        {
            var byId = endpoints.FirstOrDefault(endpoint =>
                StringComparer.OrdinalIgnoreCase.Equals(endpoint.Id, storedId));
            if (byId is not null)
            {
                return byId;
            }
        }

        var storedName = _settings.HeadsetAudioSwitchFallbackEndpointName;
        if (!string.IsNullOrWhiteSpace(storedName))
        {
            return endpoints.FirstOrDefault(endpoint =>
                StringComparer.OrdinalIgnoreCase.Equals(endpoint.FriendlyName, storedName));
        }

        return null;
    }

    private static WindowsPlaybackEndpoint? FindByContainer(
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints,
        string? containerId)
    {
        if (!Guid.TryParse(containerId, out var container) ||
            !WindowsPlaybackEndpointCatalog.IsRealContainer(container))
        {
            return null;
        }

        return endpoints.FirstOrDefault(endpoint => endpoint.ContainerId == container);
    }
}
