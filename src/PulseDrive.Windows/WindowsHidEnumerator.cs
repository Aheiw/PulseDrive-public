using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Windows
{
    public sealed class WindowsHidEnumerator
    {
        private const uint DigcfPresent = 0x00000002;
        private const uint DigcfDeviceInterface = 0x00000010;
        private const uint GenericRead = 0x80000000;
        private const uint ShareRead = 0x00000001;
        private const uint ShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private const int ErrorNoMoreItems = 259;
        private const int ErrorInsufficientBuffer = 122;
        private const int HidpStatusSuccess = 0x00110000;

        public Task<IList<HidEndpoint>> EnumerateAsync(
            CancellationToken cancellationToken,
            Action<string> diagnostic = null)
        {
            return Task.Run<IList<HidEndpoint>>(
                delegate { return Enumerate(cancellationToken, diagnostic); },
                cancellationToken);
        }

        private static IList<HidEndpoint> Enumerate(
            CancellationToken cancellationToken,
            Action<string> diagnostic)
        {
            Guid hidClassGuid;
            Native.HidD_GetHidGuid(out hidClassGuid);

            IntPtr deviceInfoSet = Native.SetupDiGetClassDevs(
                ref hidClassGuid,
                IntPtr.Zero,
                IntPtr.Zero,
                DigcfPresent | DigcfDeviceInterface);

            if (deviceInfoSet == new IntPtr(-1))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                List<HidEndpoint> endpoints = new List<HidEndpoint>();
                for (uint index = 0; ; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    Native.DeviceInterfaceData interfaceData = new Native.DeviceInterfaceData();
                    interfaceData.Size = Marshal.SizeOf(typeof(Native.DeviceInterfaceData));

                    if (!Native.SetupDiEnumDeviceInterfaces(
                        deviceInfoSet,
                        IntPtr.Zero,
                        ref hidClassGuid,
                        index,
                        ref interfaceData))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == ErrorNoMoreItems)
                        {
                            break;
                        }
                        throw new Win32Exception(error);
                    }

                    string devicePath;
                    try
                    {
                        devicePath = GetDevicePath(deviceInfoSet, ref interfaceData);
                    }
                    catch (Win32Exception error)
                    {
                        if (diagnostic != null)
                        {
                            diagnostic(String.Format(
                                "Read HID interface path for index {0} failed (win32={1}).",
                                index,
                                error.NativeErrorCode));
                        }
                        continue;
                    }
                    catch (InvalidOperationException)
                    {
                        if (diagnostic != null)
                        {
                            diagnostic(String.Format(
                                "Read HID interface path for index {0} failed (invalid interface details).",
                                index));
                        }
                        continue;
                    }

                    HidEndpoint endpoint = TryReadEndpoint(devicePath, diagnostic);
                    if (endpoint != null)
                    {
                        endpoints.Add(endpoint);
                    }
                }

                return endpoints.AsReadOnly();
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }
        }

        private static string GetDevicePath(
            IntPtr deviceInfoSet,
            ref Native.DeviceInterfaceData interfaceData)
        {
            uint requiredSize;
            if (Native.SetupDiGetDeviceInterfaceDetail(
                deviceInfoSet,
                ref interfaceData,
                IntPtr.Zero,
                0,
                out requiredSize,
                IntPtr.Zero))
            {
                throw new InvalidOperationException(
                    "Windows unexpectedly returned HID interface details without a buffer.");
            }

            int sizingError = Marshal.GetLastWin32Error();
            if (sizingError != ErrorInsufficientBuffer)
            {
                throw new Win32Exception(sizingError);
            }

            if (requiredSize < 6)
            {
                throw new InvalidOperationException("Windows returned an invalid HID interface path size.");
            }

            IntPtr detailData = Marshal.AllocHGlobal((int)requiredSize);
            try
            {
                Marshal.WriteInt32(detailData, IntPtr.Size == 8 ? 8 : 6);
                if (!Native.SetupDiGetDeviceInterfaceDetail(
                    deviceInfoSet,
                    ref interfaceData,
                    detailData,
                    requiredSize,
                    out requiredSize,
                    IntPtr.Zero))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                return Marshal.PtrToStringUni(IntPtr.Add(detailData, 4));
            }
            finally
            {
                Marshal.FreeHGlobal(detailData);
            }
        }

        private static HidEndpoint TryReadEndpoint(
            string devicePath,
            Action<string> diagnostic)
        {
            string diagnosticLabel = GetDiagnosticLabel(devicePath);
            using (SafeFileHandle handle = Native.CreateFile(
                devicePath,
                GenericRead,
                ShareRead | ShareWrite,
                IntPtr.Zero,
                OpenExisting,
                0,
                IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    ReportDiagnostic(
                        diagnostic,
                        diagnosticLabel,
                        "Open HID interface",
                        Marshal.GetLastWin32Error());
                    return null;
                }

                Native.HidAttributes attributes = new Native.HidAttributes();
                attributes.Size = Marshal.SizeOf(typeof(Native.HidAttributes));
                if (!Native.HidD_GetAttributes(handle, ref attributes))
                {
                    ReportDiagnostic(
                        diagnostic,
                        diagnosticLabel,
                        "Read HID attributes",
                        Marshal.GetLastWin32Error());
                    return null;
                }

                IntPtr preparsedData;
                if (!Native.HidD_GetPreparsedData(handle, out preparsedData))
                {
                    ReportDiagnostic(
                        diagnostic,
                        diagnosticLabel,
                        "Read HID preparsed data",
                        Marshal.GetLastWin32Error());
                    return null;
                }

                try
                {
                    Native.HidpCaps caps = new Native.HidpCaps();
                    int status = Native.HidP_GetCaps(preparsedData, ref caps);
                    if (status != HidpStatusSuccess)
                    {
                        if (diagnostic != null)
                        {
                            diagnostic(String.Format(
                                "Read HID capabilities for {0} failed (status=0x{1:X8}).",
                                diagnosticLabel,
                                status));
                        }
                        return null;
                    }

                    return new HidEndpoint(
                        devicePath,
                        attributes.VendorId,
                        attributes.ProductId,
                        caps.UsagePage,
                        caps.Usage,
                        caps.InputReportByteLength,
                        caps.OutputReportByteLength,
                        caps.FeatureReportByteLength,
                        ReadReportIds(preparsedData, 0, caps.NumberInputButtonCaps,
                            caps.NumberInputValueCaps),
                        ReadReportIds(preparsedData, 1, caps.NumberOutputButtonCaps,
                            caps.NumberOutputValueCaps),
                        ReadReportIds(preparsedData, 2, caps.NumberFeatureButtonCaps,
                            caps.NumberFeatureValueCaps));
                }
                finally
                {
                    if (!Native.HidD_FreePreparsedData(preparsedData))
                    {
                        ReportDiagnostic(
                            diagnostic,
                            diagnosticLabel,
                            "Free HID preparsed data",
                            Marshal.GetLastWin32Error());
                    }
                }
            }
        }

        private static IList<byte> ReadReportIds(
            IntPtr preparsedData, int reportType, ushort buttons, ushort values)
        {
            HashSet<byte> ids = new HashSet<byte>();
            if (!ReadCapabilityIds(preparsedData, reportType, buttons, true, ids) ||
                !ReadCapabilityIds(preparsedData, reportType, values, false, ids))
            {
                return null;
            }
            return new List<byte>(ids);
        }

        private static bool ReadCapabilityIds(
            IntPtr preparsedData, int reportType, ushort count,
            bool buttons, HashSet<byte> ids)
        {
            if (count == 0) return true;
            if (count > 4096) return false;
            // Both HIDP_BUTTON_CAPS and HIDP_VALUE_CAPS are 72 bytes;
            // ReportID is at byte 2 in the Windows SDK hidpi.h layouts.
            IntPtr buffer = Marshal.AllocHGlobal(count * 72);
            try
            {
                ushort returned = count;
                int status = buttons
                    ? Native.HidP_GetButtonCaps(reportType, buffer, ref returned, preparsedData)
                    : Native.HidP_GetValueCaps(reportType, buffer, ref returned, preparsedData);
                if (status != HidpStatusSuccess || returned > count) return false;
                for (int index = 0; index < returned; index++)
                {
                    ids.Add(Marshal.ReadByte(buffer, index * 72 + 2));
                }
                return true;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static string GetDiagnosticLabel(string devicePath)
        {
            string vendorId = ReadPathHexToken(devicePath, "vid_", 4);
            string productId = ReadPathHexToken(devicePath, "pid_", 4);
            if (vendorId == null || productId == null)
            {
                return "unclassified HID interface";
            }

            string label = String.Format("{0}:{1}", vendorId, productId);
            string interfaceNumber = ReadPathHexToken(devicePath, "mi_", 2);
            string collectionNumber = ReadPathHexToken(devicePath, "col", 2);
            if (interfaceNumber != null)
            {
                label += " mi=" + interfaceNumber;
            }
            if (collectionNumber != null)
            {
                label += " col=" + collectionNumber;
            }
            return label;
        }

        private static string ReadPathHexToken(string devicePath, string prefix, int length)
        {
            int prefixIndex = devicePath.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (prefixIndex < 0)
            {
                return null;
            }

            int valueIndex = prefixIndex + prefix.Length;
            if (valueIndex + length > devicePath.Length)
            {
                return null;
            }

            for (int index = valueIndex; index < valueIndex + length; index++)
            {
                char value = devicePath[index];
                bool isHexDigit =
                    (value >= '0' && value <= '9') ||
                    (value >= 'a' && value <= 'f') ||
                    (value >= 'A' && value <= 'F');
                if (!isHexDigit)
                {
                    return null;
                }
            }

            return devicePath.Substring(valueIndex, length).ToUpperInvariant();
        }

        private static void ReportDiagnostic(
            Action<string> diagnostic,
            string interfaceLabel,
            string operation,
            int error)
        {
            if (diagnostic != null)
            {
                diagnostic(String.Format(
                    "{0} for {1} failed (win32={2}).",
                    operation,
                    interfaceLabel,
                    error));
            }
        }

        private static class Native
        {
            [StructLayout(LayoutKind.Sequential)]
            internal struct DeviceInterfaceData
            {
                public int Size;
                public Guid InterfaceClassGuid;
                public int Flags;
                public IntPtr Reserved;
            }

            [StructLayout(LayoutKind.Sequential)]
            internal struct HidAttributes
            {
                public int Size;
                public ushort VendorId;
                public ushort ProductId;
                public ushort VersionNumber;
            }

            [StructLayout(LayoutKind.Sequential)]
            internal struct HidpCaps
            {
                public ushort Usage;
                public ushort UsagePage;
                public ushort InputReportByteLength;
                public ushort OutputReportByteLength;
                public ushort FeatureReportByteLength;
                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
                public ushort[] Reserved;
                public ushort NumberLinkCollectionNodes;
                public ushort NumberInputButtonCaps;
                public ushort NumberInputValueCaps;
                public ushort NumberInputDataIndices;
                public ushort NumberOutputButtonCaps;
                public ushort NumberOutputValueCaps;
                public ushort NumberOutputDataIndices;
                public ushort NumberFeatureButtonCaps;
                public ushort NumberFeatureValueCaps;
                public ushort NumberFeatureDataIndices;
            }

            [DllImport("hid.dll")]
            internal static extern void HidD_GetHidGuid(out Guid hidGuid);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_GetAttributes(
                SafeFileHandle hidDeviceObject,
                ref HidAttributes attributes);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_GetPreparsedData(
                SafeFileHandle hidDeviceObject,
                out IntPtr preparsedData);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

            [DllImport("hid.dll")]
            internal static extern int HidP_GetCaps(IntPtr preparsedData, ref HidpCaps capabilities);

            [DllImport("hid.dll")]
            internal static extern int HidP_GetButtonCaps(
                int reportType, IntPtr caps, ref ushort count, IntPtr preparsedData);

            [DllImport("hid.dll")]
            internal static extern int HidP_GetValueCaps(
                int reportType, IntPtr caps, ref ushort count, IntPtr preparsedData);

            [DllImport("setupapi.dll", SetLastError = true)]
            internal static extern IntPtr SetupDiGetClassDevs(
                ref Guid classGuid,
                IntPtr enumerator,
                IntPtr parentWindow,
                uint flags);

            [DllImport("setupapi.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool SetupDiEnumDeviceInterfaces(
                IntPtr deviceInfoSet,
                IntPtr deviceInfoData,
                ref Guid interfaceGuid,
                uint memberIndex,
                ref DeviceInterfaceData interfaceData);

            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool SetupDiGetDeviceInterfaceDetail(
                IntPtr deviceInfoSet,
                ref DeviceInterfaceData interfaceData,
                IntPtr detailData,
                uint detailDataSize,
                out uint requiredSize,
                IntPtr deviceInfoData);

            [DllImport("setupapi.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern SafeFileHandle CreateFile(
                string fileName,
                uint desiredAccess,
                uint shareMode,
                IntPtr securityAttributes,
                uint creationDisposition,
                uint flagsAndAttributes,
                IntPtr templateFile);
        }
    }
}
