using System;
using System.Runtime.InteropServices;

namespace GhostD
{
    // Endpoint peak meter; it reads a level only and never records audio.
    internal sealed class AudioLevel : IDisposable
    {
        private Meter meter;
        private DateTime retry;

        internal float Peak()
        {
            if (meter == null && DateTime.UtcNow >= retry)
            {
                retry = DateTime.UtcNow.AddSeconds(5);
                try { meter = (Meter)Output(typeof(Meter).GUID); }
                catch (COMException) { }
            }
            if (meter == null) return 0;
            try
            {
                float value;
                meter.Read(out value);
                return value;
            }
            catch (COMException) { Dispose(); return 0; }
        }

        private static object Output(Guid id)
        {
            object enumerator = null, device = null;
            try
            {
                enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                ((DeviceList)enumerator).Default(0, 1, out device);
                object result;
                ((Device)device).Activate(ref id, 23, IntPtr.Zero, out result);
                return result;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        // A separate endpoint is held only while the sound menu is open.
        internal static IVolume OpenVolume() { return (IVolume)Output(typeof(IVolume).GUID); }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IVolume
        {
            void RegisterNotify(IntPtr callback);
            void UnregisterNotify(IntPtr callback);
            void ChannelCount(out uint count);
            void Level(float db, IntPtr context);
            void SetScalar(float scalar, IntPtr context);
            void GetLevel(out float db);
            void GetScalar(out float scalar);
            void SetChannel(uint channel, float db, IntPtr context);
            void SetChannelScalar(uint channel, float level, IntPtr context);
            void GetChannel(uint channel, out float db);
            void GetChannelScalar(uint channel, out float scalar);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        public void Dispose()
        {
            if (meter == null) return;
            Marshal.ReleaseComObject(meter);
            meter = null;
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface DeviceList
        {
            void Enumerate(int flow, int flags, out IntPtr devices);
            void Default(int flow, int role, [MarshalAs(UnmanagedType.Interface)] out object device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Device
        {
            void Activate(ref Guid id, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Meter
        {
            void Read(out float value);
        }
    }
}
