using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CrossPet
{
    /// <summary>
    /// 某個程式自己的音量（Windows「音量混合器」裡那一條；Core Audio 的 ISimpleAudioVolume）。
    /// 音樂台外部播放器的音量條用它：Spotify 調的就是 Spotify 那條；瀏覽器裡的 YouTube 調的是整個瀏覽器那條（Windows 只分到程式）。
    /// 只動那一條，不動系統總音量。
    /// </summary>
    static class AppVolume
    {
        /// <summary>這個程式現在的音量 0～1；找不到它的聲音 = null</summary>
        public static float? Get(string process)
        {
            float? v = null;
            Each(process, s => { if (v == null && s.GetMasterVolume(out var f) == 0) v = f; });
            return v;
        }

        public static void Set(string process, float volume)
        {
            var g = Guid.Empty;
            volume = Math.Max(0, Math.Min(1, volume));
            Each(process, s => s.SetMasterVolume(volume, ref g));
        }

        /// <summary>預設播放裝置上、屬於這個程式（程序名，不含 .exe，不分大小寫）的每一個聲音工作階段</summary>
        static void Each(string process, Action<ISimpleAudioVolume> act)
        {
            if (string.IsNullOrEmpty(process)) return;
            object enumObj = null, mgrObj = null;
            IMMDevice dev = null; IAudioSessionEnumerator list = null;
            try
            {
                enumObj = new MMDeviceEnumerator();
                var en = (IMMDeviceEnumerator)enumObj;
                if (en.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out dev) != 0 || dev == null) return;
                var iid = typeof(IAudioSessionManager2).GUID;
                if (dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out mgrObj) != 0) return;
                var mgr = (IAudioSessionManager2)mgrObj;
                if (mgr.GetSessionEnumerator(out list) != 0 || list == null) return;
                list.GetCount(out var n);
                for (int i = 0; i < n; i++)
                {
                    if (list.GetSession(i, out var ctl) != 0 || ctl == null) continue;
                    try
                    {
                        if (ctl is IAudioSessionControl2 c2 && c2.GetProcessId(out var pid) == 0 && pid != 0 && Matches(pid, process) && ctl is ISimpleAudioVolume vol)
                            act(vol);
                    }
                    finally { Marshal.ReleaseComObject(ctl); }
                }
            }
            catch (Exception e) { Store.Log("調程式音量失敗: " + e.Message); }
            finally
            {
                if (list != null) Marshal.ReleaseComObject(list);
                if (mgrObj != null) Marshal.ReleaseComObject(mgrObj);
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (enumObj != null) Marshal.ReleaseComObject(enumObj);
            }
        }

        static bool Matches(uint pid, string process)
        {
            try { using (var p = Process.GetProcessById((int)pid)) return string.Equals(p.ProcessName, process, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        // ---- Core Audio 的 COM 介面（只宣告用得到的，前面的方法照順序佔位） ----
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator list);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName(out IntPtr name);
            [PreserveSig] int SetDisplayName(IntPtr name, ref Guid ctx);
            [PreserveSig] int GetIconPath(out IntPtr path);
            [PreserveSig] int SetIconPath(IntPtr path, ref Guid ctx);
            [PreserveSig] int GetGroupingParam(out Guid param);
            [PreserveSig] int SetGroupingParam(ref Guid param, ref Guid ctx);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
            [PreserveSig] int GetSessionIdentifier(out IntPtr id);
            [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
            [PreserveSig] int GetProcessId(out uint pid);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6F7EBED4A2A2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolume(out float level);
        }
    }
}
