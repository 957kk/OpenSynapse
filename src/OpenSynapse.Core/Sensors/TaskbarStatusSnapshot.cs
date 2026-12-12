namespace OpenSynapse.Core.Sensors;

public readonly record struct TaskbarBatteryStatus(
    string Key,
    int Percent,
    bool? IsCharging,
    string Icon,
    string Name,
    bool IsOnline = true);

public readonly record struct TaskbarStatusSnapshot(
    IReadOnlyList<TaskbarBatteryStatus> Batteries,
    string OfflineText = "off");
