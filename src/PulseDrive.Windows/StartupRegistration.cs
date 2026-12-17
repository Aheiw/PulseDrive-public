using System;
using System.IO;
using Microsoft.Win32;

namespace PulseDrive.Windows
{
    public interface IStartupCommandStore
    {
        string Read(string valueName);
        void Write(string valueName, string command);
        void Delete(string valueName);
    }

    public sealed class StartupRegistration
    {
        private const string ValueName = "PulseDrive";
        private readonly IStartupCommandStore _store;

        public StartupRegistration()
            : this(new CurrentUserRunCommandStore())
        {
        }

        public StartupRegistration(IStartupCommandStore store)
        {
            if (store == null)
            {
                throw new ArgumentNullException("store");
            }
            _store = store;
        }

        public string RegisteredCommand
        {
            get { return _store.Read(ValueName); }
        }

        public bool IsEnabled
        {
            get { return !String.IsNullOrWhiteSpace(RegisteredCommand); }
        }

        public bool IsEnabledFor(string executablePath)
        {
            return String.Equals(
                RegisteredCommand,
                CreateCommand(executablePath),
                StringComparison.OrdinalIgnoreCase);
        }

        public void EnableFor(string executablePath)
        {
            _store.Write(ValueName, CreateCommand(executablePath));
        }

        public void Disable()
        {
            _store.Delete(ValueName);
        }

        private static string CreateCommand(string executablePath)
        {
            if (String.IsNullOrWhiteSpace(executablePath))
            {
                throw new ArgumentException("An executable path is required.", "executablePath");
            }
            if (executablePath.IndexOf('"') >= 0)
            {
                throw new ArgumentException("The executable path cannot contain quotes.", "executablePath");
            }

            return "\"" + Path.GetFullPath(executablePath) + "\"";
        }

        private sealed class CurrentUserRunCommandStore : IStartupCommandStore
        {
            private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

            public string Read(string valueName)
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return null;
                    }
                    return key.GetValue(
                        valueName,
                        null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                }
            }

            public void Write(string valueName, string command)
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        throw new IOException("The current-user startup registry key could not be opened.");
                    }
                    key.SetValue(valueName, command, RegistryValueKind.String);
                }
            }

            public void Delete(string valueName)
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key != null)
                    {
                        key.DeleteValue(valueName, false);
                    }
                }
            }
        }
    }
}
