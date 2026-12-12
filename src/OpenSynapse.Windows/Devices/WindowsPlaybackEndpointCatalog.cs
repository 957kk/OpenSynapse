using System.Runtime.InteropServices;

namespace OpenSynapse.Windows.Devices;

/// <summary>
/// One active Windows render endpoint. <see cref="ContainerId"/> is the PnP
/// container shared by every function of the same physical device, which is
/// what lets a Razer HID identity be matched to its audio endpoint without
/// relying on a friendly-name substring.
/// </summary>
public sealed record WindowsPlaybackEndpoint(
    string Id,
    Guid? ContainerId,
    string FriendlyName,
    bool IsDefaultConsole,
    bool IsDefaultMultimedia,
    bool IsDefaultCommunications);

/// <summary>
/// Read-only view of the active playback endpoints. Enumeration and the
/// property reads follow the same Core Audio ABI already used by
/// <see cref="WindowsSpeakerEndpoint"/> and <see cref="WindowsCoreAudioMuteEventSource"/>.
/// </summary>
public static class WindowsPlaybackEndpointCatalog
{
    private const int ERender = 0;
    private const uint DeviceStateActive = 1;
    private const int EConsole = 0;
    private const int EMultimedia = 1;
    private const int ECommunications = 2;
    private const uint CoInitMultithreaded = 0;
    private const int RpcEChangedMode = unchecked((int)0x80010106);
    private const uint StgmRead = 0;
    private const ushort VtLpwstr = 31;
    private const ushort VtClsid = 72;

    private static readonly Guid DeviceEnumeratorClassId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid PolicyConfigClassId = new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    private static readonly Guid FriendlyNameFormatId = new("A45C254E-DF1C-4EFD-8020-67D146A850E0");
    private static readonly Guid ContainerIdFormatId = new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C");
    private const uint FriendlyNamePropertyId = 14;
    private const uint ContainerIdPropertyId = 2;
    private static readonly int[] Roles = [EConsole, EMultimedia, ECommunications];
    // Virtual endpoints (Steam, vendor utilities, streaming devices) all report
    // this sentinel instead of a real PnP container.
    private static readonly Guid InvalidContainer = new("00000000-0000-0000-ffff-ffffffffffff");

    /// <summary>True when the endpoint belongs to a real PnP device container.</summary>
    public static bool IsRealContainer(Guid? container) =>
        container is { } id && id != Guid.Empty && id != InvalidContainer;

    public static IReadOnlyList<WindowsPlaybackEndpoint> EnumerateActive()
    {
        var initialized = CoInitializeEx(0, CoInitMultithreaded);
        if (initialized < 0 && initialized != RpcEChangedMode)
        {
            Marshal.ThrowExceptionForHR(initialized);
        }

        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(DeviceEnumeratorClassId, throwOnError: true)!;
            enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(enumeratorType)!;
            var defaults = ReadDefaultIds(enumerator);
            Marshal.ThrowExceptionForHR(
                enumerator.EnumAudioEndpoints(ERender, DeviceStateActive, out collection));
            Marshal.ThrowExceptionForHR(collection.GetCount(out var count));

            var endpoints = new List<WindowsPlaybackEndpoint>((int)count);
            for (uint index = 0; index < count; index++)
            {
                IMMDevice? device = null;
                try
                {
                    Marshal.ThrowExceptionForHR(collection.Item(index, out device));
                    var id = ReadId(device);
                    endpoints.Add(new WindowsPlaybackEndpoint(
                        id,
                        ReadContainerId(device),
                        ReadFriendlyName(device),
                        Matches(defaults, EConsole, id),
                        Matches(defaults, EMultimedia, id),
                        Matches(defaults, ECommunications, id)));
                }
                catch (COMException)
                {
                    // One endpoint vanishing mid-enumeration must not hide the rest.
                }
                finally
                {
                    Release(device);
                }
            }

            return endpoints;
        }
        finally
        {
            Release(collection);
            Release(enumerator);
            if (initialized >= 0)
            {
                CoUninitialize();
            }
        }
    }

    /// <summary>
    /// Makes <paramref name="endpointId"/> the default playback device for the
    /// console, multimedia and communications roles, then verifies that Windows
    /// kept the selection. Returns false instead of throwing so a switch failure
    /// never reaches the device watch loop as an unhandled error.
    /// </summary>
    public static bool TrySetDefault(string endpointId, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(endpointId))
        {
            error = "No playback endpoint was selected.";
            return false;
        }

        var initialized = 0;
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        object? policyObject = null;
        try
        {
            initialized = CoInitializeEx(0, CoInitMultithreaded);
            if (initialized < 0 && initialized != RpcEChangedMode)
            {
                error = $"Core Audio initialization failed (0x{initialized:X8}).";
                return false;
            }

            var enumeratorType = Type.GetTypeFromCLSID(DeviceEnumeratorClassId, throwOnError: true)!;
            enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(enumeratorType)!;

            var result = enumerator.GetDevice(endpointId, out device);
            if (result < 0 || device is null)
            {
                error = $"The playback endpoint is unavailable (0x{result:X8}).";
                return false;
            }

            result = device.GetState(out var state);
            if (result < 0 || state != DeviceStateActive)
            {
                error = "The playback endpoint is not active.";
                return false;
            }

            var policyType = Type.GetTypeFromCLSID(PolicyConfigClassId, throwOnError: true)!;
            policyObject = Activator.CreateInstance(policyType)!;
            var policy = (IPolicyConfig)policyObject;
            foreach (var role in Roles)
            {
                result = policy.SetDefaultEndpoint(endpointId, role);
                if (result < 0)
                {
                    error = $"Windows rejected the playback device for role {role} (0x{result:X8}).";
                    return false;
                }
            }

            foreach (var role in Roles)
            {
                IMMDevice? actual = null;
                try
                {
                    result = enumerator.GetDefaultAudioEndpoint(ERender, role, out actual);
                    if (result < 0 || actual is null)
                    {
                        error = $"Windows did not report a default device for role {role}.";
                        return false;
                    }

                    if (!StringComparer.OrdinalIgnoreCase.Equals(ReadId(actual), endpointId))
                    {
                        error = $"Windows kept a different playback device for role {role}.";
                        return false;
                    }
                }
                finally
                {
                    Release(actual);
                }
            }

            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
        finally
        {
            Release(policyObject);
            Release(device);
            Release(enumerator);
            if (initialized >= 0)
            {
                CoUninitialize();
            }
        }
    }

    private static Dictionary<int, string> ReadDefaultIds(IMMDeviceEnumerator enumerator)    {
        var defaults = new Dictionary<int, string>(3);
        foreach (var role in new[] { EConsole, EMultimedia, ECommunications })
        {
            IMMDevice? device = null;
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(ERender, role, out device) >= 0)
                {
                    defaults[role] = ReadId(device);
                }
            }
            catch (COMException)
            {
                // A role can be unassigned on a fresh profile; the endpoint list
                // is still valid without it.
            }
            finally
            {
                Release(device);
            }
        }

        return defaults;
    }

    private static bool Matches(Dictionary<int, string> defaults, int role, string id) =>
        defaults.TryGetValue(role, out var value) &&
        StringComparer.OrdinalIgnoreCase.Equals(value, id);

    private static string ReadId(IMMDevice device)
    {
        Marshal.ThrowExceptionForHR(device.GetId(out var id));
        return id ?? string.Empty;
    }

    private static string ReadFriendlyName(IMMDevice device)
    {
        IPropertyStore? store = null;
        var value = default(PropVariant);
        try
        {
            if (device.OpenPropertyStore(StgmRead, out store) < 0 || store is null)
            {
                return string.Empty;
            }

            var key = new PropertyKey(FriendlyNameFormatId, FriendlyNamePropertyId);
            if (store.GetValue(ref key, out value) < 0 ||
                value.Type != VtLpwstr || value.Pointer == 0)
            {
                return string.Empty;
            }

            return Marshal.PtrToStringUni(value.Pointer) ?? string.Empty;
        }
        finally
        {
            Clear(ref value);
            Release(store);
        }
    }

    private static Guid? ReadContainerId(IMMDevice device)
    {
        IPropertyStore? store = null;
        var value = default(PropVariant);
        try
        {
            if (device.OpenPropertyStore(StgmRead, out store) < 0 || store is null)
            {
                return null;
            }

            var key = new PropertyKey(ContainerIdFormatId, ContainerIdPropertyId);
            if (store.GetValue(ref key, out value) < 0 ||
                value.Type != VtClsid || value.Pointer == 0)
            {
                return null;
            }

            var container = Marshal.PtrToStructure<Guid>(value.Pointer);
            return container == Guid.Empty ? null : container;
        }
        finally
        {
            Clear(ref value);
            Release(store);
        }
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.ReleaseComObject(value);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey
    {
        public readonly Guid FormatId;
        public readonly uint Id;

        public PropertyKey(Guid formatId, uint id)
        {
            FormatId = formatId;
            Id = id;
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Pointer;
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice endpoint);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint classContext, nint activationParameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object value);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport]
    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        // The ten untyped slots must stay declared so SetDefaultEndpoint keeps its
        // documented position in the undocumented PolicyConfig vtable.
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, uint coInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    private static void Clear(ref PropVariant value) => PropVariantClear(ref value);
}
