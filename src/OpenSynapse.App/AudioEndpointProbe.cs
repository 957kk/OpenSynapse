using System.Text;
using Microsoft.Win32;
using OpenSynapse.Windows.Devices;

namespace OpenSynapse.App;

/// <summary>
/// Read-only hardware probe for the headset-triggered playback switch. It prints
/// the active playback endpoints, their PnP container ids and default roles, the
/// Razer headset link state, and whether each headset identity resolves to a
/// render endpoint by container id. Nothing is written to any device or setting.
/// </summary>
internal static class AudioEndpointProbe
{
    private const string RenderRoot =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    private const string FriendlyNameValue = "{a45c254e-df1c-4efd-8020-67d146a850e0},14";
    private const string ContainerValue = "{8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c},2";

    internal static int Run()
    {
        // The probe prints Windows endpoint names, which are localized.
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.WriteLine("OpenSynapse audio endpoint probe");
        Console.WriteLine("================================");

        IReadOnlyList<WindowsPlaybackEndpoint> endpoints;
        try
        {
            endpoints = WindowsPlaybackEndpointCatalog.EnumerateActive();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"endpoint enumeration failed: {exception}");
            return 2;
        }

        PrintEndpoints(endpoints);
        PrintRegistryEndpoints();

        IReadOnlyList<RazerHeadsetAudioConnection> headsets;
        try
        {
            headsets = RazerHeadsetAudioService.FindAllAsync(
                    message => Console.WriteLine($"  [discovery] {message}"))
                .GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"headset discovery failed: {exception}");
            return 3;
        }

        if (headsets.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("No Razer headset audio identity was found.");
            return 0;
        }

        Console.WriteLine();
        Console.WriteLine($"Razer headset identities: {headsets.Count}");
        var verdicts = new List<string>();
        foreach (var headset in headsets)
        {
            verdicts.Add(PrintHeadset(headset, endpoints));
        }

        Console.WriteLine();
        Console.WriteLine("Verdict");
        Console.WriteLine("-------");
        foreach (var verdict in verdicts)
        {
            Console.WriteLine(verdict);
        }

        return 0;
    }

    private static void PrintEndpoints(IReadOnlyList<WindowsPlaybackEndpoint> endpoints)
    {
        Console.WriteLine();
        Console.WriteLine($"Windows playback endpoints (active): {endpoints.Count}");
        for (var index = 0; index < endpoints.Count; index++)
        {
            var endpoint = endpoints[index];
            Console.WriteLine(
                $"  [{index}] {DefaultRoles(endpoint)}container={Describe(endpoint.ContainerId)}");
            Console.WriteLine($"       name={endpoint.FriendlyName}");
            Console.WriteLine($"       id={endpoint.Id}");
        }
    }

    private static string DefaultRoles(WindowsPlaybackEndpoint endpoint)
    {
        var roles = new List<string>(3);
        if (endpoint.IsDefaultConsole) roles.Add("console");
        if (endpoint.IsDefaultMultimedia) roles.Add("multimedia");
        if (endpoint.IsDefaultCommunications) roles.Add("communications");
        return roles.Count == 0 ? string.Empty : $"default:{string.Join(",", roles)} ";
    }

    private static void PrintRegistryEndpoints()
    {
        Console.WriteLine();
        Console.WriteLine("Registry render endpoints (cross-check, active only)");
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(RenderRoot);
            if (root is null)
            {
                Console.WriteLine("  registry key is unavailable");
                return;
            }

            var printed = 0;
            foreach (var guid in root.GetSubKeyNames())
            {
                using var device = root.OpenSubKey(guid);
                if (device is null) continue;
                if (device.GetValue("DeviceState") is not int state || state != 1) continue;
                using var properties = device.OpenSubKey("Properties");
                var name = properties?.GetValue(FriendlyNameValue) as string ?? string.Empty;
                var container = properties?.GetValue(ContainerValue);
                Console.WriteLine(
                    $"  {{0.0.0.00000000}}.{{{guid.Trim('{', '}')}}}");
                Console.WriteLine($"       name={name}");
                Console.WriteLine($"       container={Describe(container)}");
                printed++;
            }

            if (printed == 0)
            {
                Console.WriteLine("  no active render endpoint is present");
            }
        }
        catch (Exception exception)
        {
            Console.WriteLine($"  registry read failed: {exception.Message}");
        }
    }

    private static string PrintHeadset(
        RazerHeadsetAudioConnection headset,
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints)
    {
        Console.WriteLine();
        Console.WriteLine(
            $"pid=0x{headset.ProductId:X4} \"{headset.Name}\" transport={headset.Transport}");
        Console.WriteLine($"  device     = {headset.DevicePath}");
        Console.WriteLine($"  container  = {Describe(headset.ContainerId)}");
        Console.WriteLine($"  physical   = {headset.PhysicalDeviceKey ?? "-"}");
        Console.WriteLine($"  usbParent  = {headset.UsbParentDeviceId ?? "-"}");

        var supported = RazerHeadsetLinkState.IsSupported(headset);
        if (!supported)
        {
            Console.WriteLine("  link       = UNSUPPORTED (wired identity or no radio query)");
        }
        else
        {
            var link = RazerHeadsetLinkState.TryReadAsync(
                    headset,
                    message => Console.WriteLine($"  [link] {message}"))
                .GetAwaiter().GetResult();
            Console.WriteLine($"  link       = {Describe(link)}");
        }

        var containerMatch = FindByContainer(headset, endpoints);
        if (containerMatch is not null)
        {
            var index = IndexOf(endpoints, containerMatch);
            Console.WriteLine($"  endpoint   = [{index}] {containerMatch.FriendlyName}");
            Console.WriteLine(
                $"  verdict    = MATCH by container id (headset container {Describe(headset.ContainerId)})");
            return $"MATCH   pid 0x{headset.ProductId:X4} -> [{index}] {containerMatch.FriendlyName}";
        }

        var nameMatch = endpoints.FirstOrDefault(endpoint =>
            !string.IsNullOrWhiteSpace(headset.Name) &&
            endpoint.FriendlyName.Contains(headset.Name, StringComparison.OrdinalIgnoreCase));
        if (nameMatch is not null)
        {
            var index = IndexOf(endpoints, nameMatch);
            Console.WriteLine($"  endpoint   = [{index}] {nameMatch.FriendlyName} (friendly-name only)");
            Console.WriteLine("  verdict    = NO CONTAINER MATCH; only the friendly name matched");
            return $"NAME-ONLY pid 0x{headset.ProductId:X4} -> [{index}] {nameMatch.FriendlyName}";
        }

        Console.WriteLine("  endpoint   = none");
        Console.WriteLine("  verdict    = NO MATCH (neither container id nor friendly name)");
        return $"NO MATCH pid 0x{headset.ProductId:X4}";
    }

    private static WindowsPlaybackEndpoint? FindByContainer(
        RazerHeadsetAudioConnection headset,
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints)
    {
        if (!Guid.TryParse(headset.ContainerId, out var container) ||
            !WindowsPlaybackEndpointCatalog.IsRealContainer(container))
        {
            return null;
        }

        return endpoints.FirstOrDefault(endpoint => endpoint.ContainerId == container);
    }

    private static int IndexOf(
        IReadOnlyList<WindowsPlaybackEndpoint> endpoints,
        WindowsPlaybackEndpoint endpoint)
    {
        for (var index = 0; index < endpoints.Count; index++)
        {
            if (ReferenceEquals(endpoints[index], endpoint) || endpoints[index] == endpoint)
            {
                return index;
            }
        }

        return -1;
    }

    private static string Describe(bool? value) => value switch
    {
        true => "ON",
        false => "OFF",
        _ => "NO-RESPONSE",
    };

    private static string Describe(Guid? value) =>
        value is { } id ? id.ToString("D") : "-";

    private static string Describe(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "-" : value;

    private static string Describe(object? value) => value switch
    {
        null => "-",
        string text => Describe(text),
        byte[] bytes => new StringBuilder("0x").Append(Convert.ToHexString(bytes)).ToString(),
        _ => value.ToString() ?? "-",
    };
}
