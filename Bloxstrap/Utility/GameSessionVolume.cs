using System.Runtime.InteropServices;

namespace Bloxstrap.Utility
{
    internal static class GameSessionVolume
    {
        // Core Audio interfaces use the native IUnknown slot order. Only the default render endpoint is queried.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevices
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevice
        {
            void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object manager);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IManager
        {
            void GetAudioSessionControl();
            void GetSimpleAudioVolume();
            void GetSessionEnumerator(out ISessions sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessions
        {
            void GetCount(out int count);
            void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISession
        {
            void GetState(out int state);
            void GetDisplayName();
            void SetDisplayName();
            void GetIconPath();
            void SetIconPath();
            void GetGroupingParam();
            void SetGroupingParam();
            void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier();
            [PreserveSig] int GetProcessId(out uint pid);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVolume
        {
            void SetMasterVolume(float volume, ref Guid context);
            void GetMasterVolume(out float volume);
        }

        internal static float? Access(int processId, float? requested)
        {
            if (processId <= 0 || requested is < 0 or > 1 || requested is float n && !float.IsFinite(n))
                return null;

            IDevices? devices = null;
            IDevice? device = null;
            object? manager = null;
            ISessions? sessions = null;
            try
            {
                devices = (IDevices)new DeviceEnumerator();
                devices.GetDefaultAudioEndpoint(0, 1, out device);
                Guid iid = typeof(IManager).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out manager);
                ((IManager)manager).GetSessionEnumerator(out sessions);
                sessions.GetCount(out int count);
                float? result = null;
                for (int i = 0; i < count; i++)
                {
                    sessions.GetSession(i, out object session);
                    try
                    {
                        if (session is not ISession control || control.GetProcessId(out uint pid) != 0 || pid != (uint)processId)
                            continue;
                        control.GetState(out int state);
                        if (state == 2 || session is not IVolume volume)
                            continue;
                        if (requested is float level)
                        {
                            Guid context = Guid.Empty;
                            volume.SetMasterVolume(level, ref context);
                        }
                        volume.GetMasterVolume(out float actual);
                        result ??= actual;
                    }
                    finally { Marshal.ReleaseComObject(session); }
                }
                return result;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException)
            {
                return null;
            }
            finally
            {
                if (sessions is not null) Marshal.ReleaseComObject(sessions);
                if (manager is not null) Marshal.ReleaseComObject(manager);
                if (device is not null) Marshal.ReleaseComObject(device);
                if (devices is not null) Marshal.ReleaseComObject(devices);
            }
        }
    }
}
