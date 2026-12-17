using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Windows
{
    internal sealed class WindowsHidFeatureReportNative : IWindowsHidFeatureReportNative
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;

        public void GetFeatureReport(HidEndpoint endpoint, byte[] report)
        {
            using (SafeFileHandle handle = WindowsHidTransport.OpenFeatureHandle(
                endpoint,
                GenericRead,
                "read"))
            {
                if (!WindowsHidTransport.Native.HidD_GetFeature(
                    handle,
                    report,
                    (uint)report.Length))
                {
                    throw new Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "Reading the HID feature report failed.");
                }
            }
        }

        public void SetFeatureReport(HidEndpoint endpoint, byte[] report)
        {
            using (SafeFileHandle handle = WindowsHidTransport.OpenFeatureHandle(
                endpoint,
                GenericWrite,
                "write"))
            {
                if (!WindowsHidTransport.Native.HidD_SetFeature(
                    handle,
                    report,
                    (uint)report.Length))
                {
                    throw new Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "Writing the HID feature report failed.");
                }
            }
        }
    }
}
