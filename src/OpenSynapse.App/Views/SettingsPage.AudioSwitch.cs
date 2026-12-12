using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenSynapse.Core.Storage;
using OpenSynapse.Windows.Devices;

namespace OpenSynapse.App.Views;

public sealed partial class SettingsPage
{
    private bool _audioSwitchUiReady;

    private sealed record PlaybackDeviceChoice(string Id, string Name);

    private void InitializeHeadsetAudioSwitchUi()
    {
        var settings = Host.BehaviorSettings;
        var endpoints = EnumeratePlaybackEndpoints();
        _audioSwitchUiReady = false;
        HeadsetAudioSwitchToggle.IsOn = settings.HeadsetAudioSwitchEnabled;
        HeadsetAudioFallbackPicker.ItemsSource = BuildPlaybackChoices(endpoints);
        HeadsetAudioFallbackPicker.SelectedValue = settings.HeadsetAudioSwitchFallbackEndpointId;
        _audioSwitchUiReady = true;
        RefreshHeadsetAudioSwitchStatus(endpoints, settings);
    }

    private void HeadsetAudioSwitchToggled(object sender, RoutedEventArgs e)
    {
        if (!_behaviorUiReady || !_audioSwitchUiReady || sender is not ToggleSwitch toggle)
        {
            return;
        }

        var settings = Host.BehaviorSettings;
        var previous = settings.HeadsetAudioSwitchEnabled;
        try
        {
            settings.HeadsetAudioSwitchEnabled = toggle.IsOn;
            settings.Save();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidOperationException or System.Security.SecurityException)
        {
            settings.HeadsetAudioSwitchEnabled = previous;
            _audioSwitchUiReady = false;
            toggle.IsOn = previous;
            _audioSwitchUiReady = true;
            ViewModel.ReportApplicationError(
                AppStrings.FormatText("BehaviorSettingError", exception.Message));
        }

        RefreshHeadsetAudioSwitchStatus(EnumeratePlaybackEndpoints(), settings);
    }

    private void HeadsetAudioFallbackChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_behaviorUiReady || !_audioSwitchUiReady ||
            HeadsetAudioFallbackPicker.SelectedItem is not PlaybackDeviceChoice choice)
        {
            return;
        }

        var settings = Host.BehaviorSettings;
        var previousId = settings.HeadsetAudioSwitchFallbackEndpointId;
        var previousName = settings.HeadsetAudioSwitchFallbackEndpointName;
        try
        {
            settings.HeadsetAudioSwitchFallbackEndpointId = choice.Id;
            settings.HeadsetAudioSwitchFallbackEndpointName = choice.Name;
            settings.Save();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidOperationException or System.Security.SecurityException)
        {
            settings.HeadsetAudioSwitchFallbackEndpointId = previousId;
            settings.HeadsetAudioSwitchFallbackEndpointName = previousName;
            _audioSwitchUiReady = false;
            HeadsetAudioFallbackPicker.SelectedValue = previousId;
            _audioSwitchUiReady = true;
            ViewModel.ReportApplicationError(
                AppStrings.FormatText("BehaviorSettingError", exception.Message));
        }

        RefreshHeadsetAudioSwitchStatus(EnumeratePlaybackEndpoints(), settings);
    }

    private void RefreshHeadsetAudioSwitchStatus(
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints,
        AppBehaviorSettings settings)
    {
        if (!settings.HeadsetAudioSwitchEnabled)
        {
            HeadsetAudioSwitchStatusText.Text = AppStrings.Text("HeadsetAudioSwitchStatusOff");
            return;
        }

        if (string.IsNullOrWhiteSpace(settings.HeadsetAudioSwitchFallbackEndpointId))
        {
            HeadsetAudioSwitchStatusText.Text = AppStrings.Text("HeadsetAudioSwitchStatusNeedsDevice");
            return;
        }

        var headsetName = ResolveHeadsetEndpointName(endpoints);
        if (headsetName is null)
        {
            HeadsetAudioSwitchStatusText.Text = AppStrings.Text("HeadsetAudioSwitchStatusNoHeadset");
            return;
        }

        var fallbackName = endpoints
            .FirstOrDefault(endpoint => StringComparer.OrdinalIgnoreCase.Equals(
                endpoint.Id, settings.HeadsetAudioSwitchFallbackEndpointId))?.FriendlyName ??
            settings.HeadsetAudioSwitchFallbackEndpointName ?? "—";
        HeadsetAudioSwitchStatusText.Text = AppStrings.FormatText(
            "HeadsetAudioSwitchStatusReady", headsetName, fallbackName);
    }

    private List<PlaybackDeviceChoice> BuildPlaybackChoices(
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints)
    {
        var headsetContainer = ParseHeadsetContainer();
        return endpoints
            // The headset itself is not a fallback; listing it would let the user
            // select the device the feature is supposed to switch away from.
            .Where(endpoint => headsetContainer is null || endpoint.ContainerId != headsetContainer)
            .Select(endpoint => new PlaybackDeviceChoice(endpoint.Id, endpoint.FriendlyName))
            .ToList();
    }

    private string? ResolveHeadsetEndpointName(IReadOnlyList<WindowsPlaybackEndpoint> endpoints)
    {
        if (ParseHeadsetContainer() is not { } container)
        {
            return null;
        }

        var endpoint = endpoints.FirstOrDefault(item => item.ContainerId == container);
        return endpoint?.FriendlyName ?? ViewModel.AudioSwitch.KnownHeadsetName;
    }

    private Guid? ParseHeadsetContainer() =>
        Guid.TryParse(ViewModel.AudioSwitch.KnownHeadsetContainerId, out var container) &&
        WindowsPlaybackEndpointCatalog.IsRealContainer(container)
            ? container
            : null;

    private static IReadOnlyList<WindowsPlaybackEndpoint> EnumeratePlaybackEndpoints()
    {
        try
        {
            return WindowsPlaybackEndpointCatalog.EnumerateActive();
        }
        catch (Exception)
        {
            return [];
        }
    }
}
