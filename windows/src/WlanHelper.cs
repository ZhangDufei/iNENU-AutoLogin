using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace INenuPortable
{
    public class WlanStatus
    {
        public bool Connected { get; set; }
        public string Ssid { get; set; }
        public string Bssid { get; set; }
        public uint SignalQuality { get; set; }
    }

    public class BssCandidate
    {
        public string Ssid { get; set; }
        public string Bssid { get; set; }
        public byte[] BssidBytes { get; set; }
        public int PhyTypeCode { get; set; }
        public int Rssi { get; set; }
        public uint LinkQuality { get; set; }
        public uint FrequencyKHz { get; set; }

        public bool Is5GhzOrHigher { get { return FrequencyKHz >= 4900000u; } }
        public bool IsWifi6OrHigher { get { return PhyTypeCode >= 10; } }
    }

    /// <summary>
    /// Read-only WLAN monitor + conservative disconnect/reconnect helper.
    /// NEVER modifies Windows Wi-Fi profiles, autoconfig, drivers, or system settings.
    /// </summary>
    public sealed class WlanHelper : IDisposable
    {
        private IntPtr _notifyClientHandle = IntPtr.Zero;
        private WlanNotificationCallback _callbackDelegate;
        private Action<string> _onWlanEvent;

        private const uint WLAN_NOTIFICATION_SOURCE_NONE = 0;
        private const uint WLAN_NOTIFICATION_SOURCE_ACM = 0x00000008;
        private const uint WLAN_NOTIFICATION_ACM_CONNECTION_COMPLETE = 10;
        private const uint WLAN_NOTIFICATION_ACM_DISCONNECTED = 21;
        private const int WLAN_INTF_OPCODE_CURRENT_CONNECTION = 7;

        private delegate void WlanNotificationCallback(ref WLAN_NOTIFICATION_DATA data, IntPtr context);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanQueryInterface(
            IntPtr hClientHandle,
            [MarshalAs(UnmanagedType.LPStruct)] Guid pInterfaceGuid,
            int OpCode,
            IntPtr pReserved,
            out uint pdwDataSize,
            out IntPtr ppData,
            out int pWlanOpcodeValueType);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanGetProfileList(
            IntPtr hClientHandle,
            [MarshalAs(UnmanagedType.LPStruct)] Guid pInterfaceGuid,
            IntPtr pReserved,
            out IntPtr ppProfileList);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanGetNetworkBssList(
            IntPtr hClientHandle,
            [MarshalAs(UnmanagedType.LPStruct)] Guid pInterfaceGuid,
            IntPtr pDot11Ssid,
            int dot11BssType,
            [MarshalAs(UnmanagedType.Bool)] bool bSecurityEnabled,
            IntPtr pReserved,
            out IntPtr ppWlanBssList);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanDisconnect(
            IntPtr hClientHandle,
            [MarshalAs(UnmanagedType.LPStruct)] Guid pInterfaceGuid,
            IntPtr pReserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanConnect(
            IntPtr hClientHandle,
            [MarshalAs(UnmanagedType.LPStruct)] Guid pInterfaceGuid,
            ref WLAN_CONNECTION_PARAMETERS pConnectionParameters,
            IntPtr pReserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanRegisterNotification(
            IntPtr hClientHandle,
            uint dwNotifSource,
            [MarshalAs(UnmanagedType.Bool)] bool bIgnoreDuplicate,
            WlanNotificationCallback funcCallback,
            IntPtr pCallbackContext,
            IntPtr pReserved,
            out uint pdwPrevNotifSource);

        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr pMemory);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_INTERFACE_INFO
        {
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strInterfaceDescription;
            public int isState;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_PROFILE_INFO
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strProfileName;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DOT11_SSID
        {
            public uint uSSIDLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] ucSSID;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WLAN_ASSOCIATION_ATTRIBUTES
        {
            public DOT11_SSID dot11Ssid;
            public int dot11BssType;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] dot11Bssid;
            public int dot11PhyType;
            public uint uDot11PhyIndex;
            public uint wlanSignalQuality;
            public uint ulRxRate;
            public uint ulTxRate;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_CONNECTION_ATTRIBUTES
        {
            public int isState;
            public int wlanConnectionMode;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strProfileName;
            public WLAN_ASSOCIATION_ATTRIBUTES wlanAssociationAttributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WLAN_RATE_SET
        {
            public uint uRateSetLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 126)]
            public ushort[] usRateSet;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WLAN_BSS_ENTRY
        {
            public DOT11_SSID dot11Ssid;
            public uint uPhyId;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] dot11Bssid;
            public int dot11BssType;
            public int dot11BssPhyType;
            public int lRssi;
            public uint uLinkQuality;
            [MarshalAs(UnmanagedType.U1)]
            public bool bInRegDomain;
            public ushort usBeaconPeriod;
            public ulong ullTimestamp;
            public ulong ullHostTimestamp;
            public ushort usCapabilityInformation;
            public uint ulChCenterFrequency;
            public WLAN_RATE_SET wlanRateSet;
            public uint ulIeOffset;
            public uint ulIeSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NDIS_OBJECT_HEADER
        {
            public byte Type;
            public byte Revision;
            public ushort Size;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DOT11_BSSID_LIST
        {
            public NDIS_OBJECT_HEADER Header;
            public uint uNumOfEntries;
            public uint uTotalNumOfEntries;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] Bssid0;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_CONNECTION_PARAMETERS
        {
            public int wlanConnectionMode;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string strProfile;
            public IntPtr pDot11Ssid;
            public IntPtr pDesiredBssidList;
            public int dot11BssType;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WLAN_NOTIFICATION_DATA
        {
            public uint NotificationSource;
            public uint NotificationCode;
            public Guid InterfaceGuid;
            public uint dwDataSize;
            public IntPtr pData;
        }

        private static string FormatMac(byte[] mac)
        {
            if (mac == null || mac.Length < 6) return "";
            return string.Format("{0:x2}:{1:x2}:{2:x2}:{3:x2}:{4:x2}:{5:x2}",
                mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
        }

        public static WlanStatus GetCurrentStatus()
        {
            try
            {
                return GetCurrentStatusNative();
            }
            catch
            {
                return GetCurrentStatusFallbackNetsh();
            }
        }

        private static WlanStatus GetCurrentStatusNative()
        {
            uint negotiatedVersion;
            IntPtr clientHandle;
            if (WlanOpenHandle(2, IntPtr.Zero, out negotiatedVersion, out clientHandle) != 0)
            {
                throw new InvalidOperationException("WlanOpenHandle failed");
            }

            try
            {
                IntPtr pList;
                if (WlanEnumInterfaces(clientHandle, IntPtr.Zero, out pList) != 0 || pList == IntPtr.Zero)
                {
                    return new WlanStatus { Connected = false, Ssid = "", Bssid = "" };
                }

                try
                {
                    int count = Marshal.ReadInt32(pList, 0);
                    int itemSize = Marshal.SizeOf(typeof(WLAN_INTERFACE_INFO));
                    long baseAddr = pList.ToInt64() + 8;

                    for (int i = 0; i < count; i++)
                    {
                        var info = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(
                            new IntPtr(baseAddr + (long)i * itemSize), typeof(WLAN_INTERFACE_INFO));
                        if (info.isState == 1)
                        {
                            uint dataSize;
                            IntPtr pConnData;
                            int valueType;
                            if (WlanQueryInterface(clientHandle, info.InterfaceGuid, WLAN_INTF_OPCODE_CURRENT_CONNECTION,
                                IntPtr.Zero, out dataSize, out pConnData, out valueType) == 0 && pConnData != IntPtr.Zero)
                            {
                                try
                                {
                                    var conn = (WLAN_CONNECTION_ATTRIBUTES)Marshal.PtrToStructure(
                                        pConnData, typeof(WLAN_CONNECTION_ATTRIBUTES));
                                    uint ssidLen = Math.Min(conn.wlanAssociationAttributes.dot11Ssid.uSSIDLength, 32u);
                                    string ssid = Encoding.UTF8.GetString(
                                        conn.wlanAssociationAttributes.dot11Ssid.ucSSID, 0, (int)ssidLen);
                                    return new WlanStatus
                                    {
                                        Connected = true,
                                        Ssid = ssid,
                                        Bssid = FormatMac(conn.wlanAssociationAttributes.dot11Bssid),
                                        SignalQuality = conn.wlanAssociationAttributes.wlanSignalQuality
                                    };
                                }
                                finally
                                {
                                    WlanFreeMemory(pConnData);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    WlanFreeMemory(pList);
                }
            }
            finally
            {
                WlanCloseHandle(clientHandle, IntPtr.Zero);
            }

            return new WlanStatus { Connected = false, Ssid = "", Bssid = "" };
        }

        /// <summary>
        /// Lists Wi-Fi profiles already saved on this computer (read-only),
        /// so reconnect NEVER tries a Wi-Fi name that the classmate hasn't saved.
        /// </summary>
        public static HashSet<string> GetSavedProfileNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            uint negotiatedVersion;
            IntPtr clientHandle;
            if (WlanOpenHandle(2, IntPtr.Zero, out negotiatedVersion, out clientHandle) != 0)
            {
                return names;
            }

            try
            {
                IntPtr pList;
                if (WlanEnumInterfaces(clientHandle, IntPtr.Zero, out pList) != 0 || pList == IntPtr.Zero)
                {
                    return names;
                }

                Guid ifGuid = Guid.Empty;
                try
                {
                    int count = Marshal.ReadInt32(pList, 0);
                    if (count > 0)
                    {
                        var info = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(
                            new IntPtr(pList.ToInt64() + 8), typeof(WLAN_INTERFACE_INFO));
                        ifGuid = info.InterfaceGuid;
                    }
                }
                finally
                {
                    WlanFreeMemory(pList);
                }

                if (ifGuid == Guid.Empty) return names;

                IntPtr pProfList;
                if (WlanGetProfileList(clientHandle, ifGuid, IntPtr.Zero, out pProfList) != 0 || pProfList == IntPtr.Zero)
                {
                    return names;
                }

                try
                {
                    uint num = (uint)Marshal.ReadInt32(pProfList, 0);
                    int entrySize = Marshal.SizeOf(typeof(WLAN_PROFILE_INFO));
                    long baseAddr = pProfList.ToInt64() + 8;

                    for (uint i = 0; i < num; i++)
                    {
                        var prof = (WLAN_PROFILE_INFO)Marshal.PtrToStructure(
                            new IntPtr(baseAddr + (long)i * entrySize), typeof(WLAN_PROFILE_INFO));
                        if (!string.IsNullOrWhiteSpace(prof.strProfileName))
                        {
                            names.Add(prof.strProfileName);
                        }
                    }
                }
                finally
                {
                    WlanFreeMemory(pProfList);
                }
            }
            catch { }
            finally
            {
                WlanCloseHandle(clientHandle, IntPtr.Zero);
            }

            return names;
        }

        public static List<BssCandidate> GetCachedBssCandidates(string ssidFilter)
        {
            var result = new List<BssCandidate>();
            uint negotiatedVersion;
            IntPtr clientHandle;
            if (WlanOpenHandle(2, IntPtr.Zero, out negotiatedVersion, out clientHandle) != 0)
            {
                return result;
            }

            try
            {
                IntPtr pList;
                if (WlanEnumInterfaces(clientHandle, IntPtr.Zero, out pList) != 0 || pList == IntPtr.Zero)
                {
                    return result;
                }

                Guid ifGuid = Guid.Empty;
                try
                {
                    int count = Marshal.ReadInt32(pList, 0);
                    if (count > 0)
                    {
                        var info = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(
                            new IntPtr(pList.ToInt64() + 8), typeof(WLAN_INTERFACE_INFO));
                        ifGuid = info.InterfaceGuid;
                    }
                }
                finally
                {
                    WlanFreeMemory(pList);
                }

                if (ifGuid == Guid.Empty) return result;

                IntPtr pBssList;
                if (WlanGetNetworkBssList(clientHandle, ifGuid, IntPtr.Zero, 3, false, IntPtr.Zero, out pBssList) != 0 || pBssList == IntPtr.Zero)
                {
                    return result;
                }

                try
                {
                    uint numItems = (uint)Marshal.ReadInt32(pBssList, 4);
                    int entrySize = Marshal.SizeOf(typeof(WLAN_BSS_ENTRY));
                    long baseAddr = pBssList.ToInt64() + 8;

                    for (uint i = 0; i < numItems; i++)
                    {
                        var entry = (WLAN_BSS_ENTRY)Marshal.PtrToStructure(
                            new IntPtr(baseAddr + (long)i * entrySize), typeof(WLAN_BSS_ENTRY));
                        uint len = Math.Min(entry.dot11Ssid.uSSIDLength, 32u);
                        if (len == 0) continue;
                        string ssid = Encoding.UTF8.GetString(entry.dot11Ssid.ucSSID, 0, (int)len);

                        if (!string.IsNullOrEmpty(ssidFilter) &&
                            !string.Equals(ssid, ssidFilter, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var bssidBytes = new byte[6];
                        if (entry.dot11Bssid != null && entry.dot11Bssid.Length >= 6)
                        {
                            Array.Copy(entry.dot11Bssid, bssidBytes, 6);
                        }

                        result.Add(new BssCandidate
                        {
                            Ssid = ssid,
                            Bssid = FormatMac(bssidBytes),
                            BssidBytes = bssidBytes,
                            PhyTypeCode = entry.dot11BssPhyType,
                            Rssi = entry.lRssi,
                            LinkQuality = entry.uLinkQuality,
                            FrequencyKHz = entry.ulChCenterFrequency
                        });
                    }
                }
                finally
                {
                    WlanFreeMemory(pBssList);
                }
            }
            catch { }
            finally
            {
                WlanCloseHandle(clientHandle, IntPtr.Zero);
            }

            return result
                .OrderByDescending(b => b.IsWifi6OrHigher)
                .ThenByDescending(b => b.Is5GhzOrHigher)
                .ThenByDescending(b => b.LinkQuality)
                .ThenByDescending(b => b.Rssi)
                .ToList();
        }

        public static bool ReconnectSafely(string targetProfile, HashSet<string> blacklistedBssids)
        {
            if (string.IsNullOrWhiteSpace(targetProfile)) return false;

            uint negotiatedVersion;
            IntPtr clientHandle;
            if (WlanOpenHandle(2, IntPtr.Zero, out negotiatedVersion, out clientHandle) != 0)
            {
                RunNetsh("wlan disconnect");
                Thread.Sleep(1500);
                RunNetsh("wlan connect name=\"" + targetProfile + "\"");
                return true;
            }

            try
            {
                IntPtr pList;
                if (WlanEnumInterfaces(clientHandle, IntPtr.Zero, out pList) != 0 || pList == IntPtr.Zero)
                {
                    return false;
                }

                Guid ifGuid = Guid.Empty;
                try
                {
                    int count = Marshal.ReadInt32(pList, 0);
                    if (count > 0)
                    {
                        var info = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(
                            new IntPtr(pList.ToInt64() + 8), typeof(WLAN_INTERFACE_INFO));
                        ifGuid = info.InterfaceGuid;
                    }
                }
                finally
                {
                    WlanFreeMemory(pList);
                }

                if (ifGuid == Guid.Empty) return false;

                var candidates = GetCachedBssCandidates(targetProfile);
                BssCandidate best = candidates.FirstOrDefault(c =>
                    c.LinkQuality >= 40 &&
                    (blacklistedBssids == null || !blacklistedBssids.Contains(c.Bssid)));

                WlanDisconnect(clientHandle, ifGuid, IntPtr.Zero);
                Thread.Sleep(1500);

                if (best != null && best.BssidBytes != null && best.BssidBytes.Length == 6)
                {
                    IntPtr pBssidList = IntPtr.Zero;
                    try
                    {
                        var bssidList = new DOT11_BSSID_LIST
                        {
                            Header = new NDIS_OBJECT_HEADER
                            {
                                Type = 0x80,
                                Revision = 1,
                                Size = (ushort)Marshal.SizeOf(typeof(DOT11_BSSID_LIST))
                            },
                            uNumOfEntries = 1,
                            uTotalNumOfEntries = 1,
                            Bssid0 = best.BssidBytes
                        };
                        pBssidList = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(DOT11_BSSID_LIST)));
                        Marshal.StructureToPtr(bssidList, pBssidList, false);

                        var connParams = new WLAN_CONNECTION_PARAMETERS
                        {
                            wlanConnectionMode = 0,
                            strProfile = targetProfile,
                            pDot11Ssid = IntPtr.Zero,
                            pDesiredBssidList = pBssidList,
                            dot11BssType = 1,
                            dwFlags = 0
                        };

                        if (WlanConnect(clientHandle, ifGuid, ref connParams, IntPtr.Zero) == 0)
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        if (pBssidList != IntPtr.Zero) Marshal.FreeHGlobal(pBssidList);
                    }
                }

                var fallbackParams = new WLAN_CONNECTION_PARAMETERS
                {
                    wlanConnectionMode = 0,
                    strProfile = targetProfile,
                    pDot11Ssid = IntPtr.Zero,
                    pDesiredBssidList = IntPtr.Zero,
                    dot11BssType = 1,
                    dwFlags = 0
                };
                if (WlanConnect(clientHandle, ifGuid, ref fallbackParams, IntPtr.Zero) != 0)
                {
                    RunNetsh("wlan connect name=\"" + targetProfile + "\"");
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                WlanCloseHandle(clientHandle, IntPtr.Zero);
            }
        }

        private static WlanStatus GetCurrentStatusFallbackNetsh()
        {
            string output = RunNetsh("wlan show interfaces");
            if (string.IsNullOrEmpty(output)) return new WlanStatus { Connected = false, Ssid = "", Bssid = "" };

            bool connected = Regex.IsMatch(output, @"(?im)^\s*(State|状态)\s*:\s*(connected|已连接)\s*$");
            Match ssidMatch = Regex.Match(output, @"(?im)^\s*SSID\s*:\s*(.+?)\s*$");
            if (connected && ssidMatch.Success)
            {
                return new WlanStatus { Connected = true, Ssid = ssidMatch.Groups[1].Value.Trim(), Bssid = "" };
            }
            return new WlanStatus { Connected = false, Ssid = "", Bssid = "" };
        }

        public void StartMonitoring(Action<string> onWlanEvent)
        {
            _onWlanEvent = onWlanEvent;
            try
            {
                uint negotiatedVersion;
                if (WlanOpenHandle(2, IntPtr.Zero, out negotiatedVersion, out _notifyClientHandle) != 0) return;

                _callbackDelegate = OnWlanNotification;
                uint prevSource;
                WlanRegisterNotification(_notifyClientHandle, WLAN_NOTIFICATION_SOURCE_ACM, true,
                    _callbackDelegate, IntPtr.Zero, IntPtr.Zero, out prevSource);
            }
            catch { }
        }

        private void OnWlanNotification(ref WLAN_NOTIFICATION_DATA data, IntPtr context)
        {
            if (data.NotificationSource != WLAN_NOTIFICATION_SOURCE_ACM) return;
            if (data.NotificationCode == WLAN_NOTIFICATION_ACM_CONNECTION_COMPLETE)
            {
                var h = _onWlanEvent;
                if (h != null) h("CONNECTED");
            }
            else if (data.NotificationCode == WLAN_NOTIFICATION_ACM_DISCONNECTED)
            {
                var h = _onWlanEvent;
                if (h != null) h("DISCONNECTED");
            }
        }

        private static string RunNetsh(string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    string stdout = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(3000);
                    return stdout;
                }
            }
            catch
            {
                return "";
            }
        }

        public void Dispose()
        {
            if (_notifyClientHandle != IntPtr.Zero)
            {
                try
                {
                    uint prev;
                    WlanRegisterNotification(_notifyClientHandle, WLAN_NOTIFICATION_SOURCE_NONE, true, null, IntPtr.Zero, IntPtr.Zero, out prev);
                    WlanCloseHandle(_notifyClientHandle, IntPtr.Zero);
                }
                catch { }
                _notifyClientHandle = IntPtr.Zero;
            }
        }
    }
}
