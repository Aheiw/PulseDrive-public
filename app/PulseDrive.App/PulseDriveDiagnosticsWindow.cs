using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class PulseDriveDiagnosticsWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#DCE4DF");
        private static readonly Brush AccentBrush = Brush("#16845B");
        private static readonly Brush WarningBrush = Brush("#9A5C13");

        private readonly DiagnosticsDocument _document;

        internal PulseDriveDiagnosticsWindow(
            IList<HidEndpoint> endpoints,
            DateTimeOffset? lastScan,
            string scanError,
            BatteryObservation mouseBattery,
            string mouseBatteryPath,
            BatteryObservation keyboardBattery,
            string keyboardBatteryPath,
            DragonflyR1SeDeviceIdentity mouseIdentity,
            string mouseIdentityPath,
            DragonflyR1SeDeviceInfo mouseDeviceInfo,
            string mouseDeviceInfoPath,
            DragonflyR1SeMouseSettings mouseSettings,
            string mouseSettingsPath,
            bool mouseSettingsStale,
            string mouseSettingsMessage,
            F87ProWirelessConfiguration keyboardSettings,
            string keyboardSettingsPath,
            bool keyboardSettingsStale,
            string keyboardSettingsMessage)
        {
            _document = CreateDocument(
                endpoints,
                lastScan,
                scanError,
                mouseBattery,
                mouseBatteryPath,
                keyboardBattery,
                keyboardBatteryPath,
                mouseIdentity,
                mouseIdentityPath,
                mouseDeviceInfo,
                mouseDeviceInfoPath,
                mouseSettings,
                mouseSettingsPath,
                mouseSettingsStale,
                mouseSettingsMessage,
                keyboardSettings,
                keyboardSettingsPath,
                keyboardSettingsStale,
                keyboardSettingsMessage);

            Title = "PulseDrive 诊断与证据";
            Width = 1080;
            Height = 680;
            MinWidth = 860;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            heading.Children.Add(new TextBlock
            {
                Text = "诊断与证据",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "当前扫描和已验证只读观测的脱敏摘要；导出不会发送 HID，也不包含设备路径。",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TextBlock summary = new TextBlock
            {
                Text = CreateSummary(_document),
                FontSize = 12,
                Foreground = _document.ScanError == null ? MutedBrush : WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            AutomationProperties.SetName(summary, "PulseDrive 诊断摘要");
            Grid.SetRow(summary, 1);
            root.Children.Add(summary);

            TextBlock observationSummary = new TextBlock
            {
                Text = CreateObservationSummary(_document),
                FontSize = 12,
                Foreground = HasStaleObservation(_document)
                    ? WarningBrush
                    : MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            AutomationProperties.SetName(observationSummary, "配置观测状态");
            Grid.SetRow(observationSummary, 2);
            root.Children.Add(observationSummary);

            ListView endpointsView = new ListView
            {
                Background = Brushes.White,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(endpointsView, "HID 端点清单");
            ScrollViewer.SetHorizontalScrollBarVisibility(
                endpointsView,
                ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("描述符", "Descriptor", 150));
            view.Columns.Add(Column("分类", "Connection", 150));
            view.Columns.Add(Column("IN / OUT", "InputOutput", 88));
            view.Columns.Add(Column("Feature", "Feature", 70));
            view.Columns.Add(Column("路径", "Path", 120));
            view.Columns.Add(Column("备注", "Note", 320));
            endpointsView.View = view;
            for (int index = 0; index < _document.Endpoints.Length; index++)
            {
                endpointsView.Items.Add(new EndpointRow(_document.Endpoints[index]));
            }
            Grid.SetRow(endpointsView, 3);
            root.Children.Add(endpointsView);

            Grid actions = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            actions.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            actions.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = GridLength.Auto
            });
            TextBlock footer = new TextBlock
            {
                Text = "目录计数：ATK " + _document.Catalogs.AtkOfficialFeatureCount +
                    " · F87 " + _document.Catalogs.F87OfficialFeatureCount +
                    " · 指派 " + _document.Catalogs.F87AssignmentCount +
                    " · 灯效 " + _document.Catalogs.F87LightingCount +
                    " · 音乐 " + _document.Catalogs.F87MusicCount,
                FontSize = 11,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(footer, 0);
            actions.Children.Add(footer);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button export = CreateButton("导出 JSON", AccentBrush, Brushes.White);
            export.ToolTip = "导出当前只读诊断摘要，不包含 HID 设备路径";
            export.Click += delegate { Export(); };
            buttons.Children.Add(export);
            Button close = CreateButton("关闭", Brushes.White, TextBrush);
            close.BorderBrush = CatalogBorderBrush;
            close.BorderThickness = new Thickness(1);
            close.Margin = new Thickness(8, 0, 0, 0);
            close.Click += delegate { Close(); };
            buttons.Children.Add(close);
            Grid.SetColumn(buttons, 1);
            actions.Children.Add(buttons);
            Grid.SetRow(actions, 4);
            root.Children.Add(actions);
        }

        private void Export()
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "导出 PulseDrive 诊断证据",
                Filter = "JSON 文件 (*.json)|*.json",
                DefaultExt = ".json",
                AddExtension = true,
                FileName = "pulsedrive-diagnostics-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                DataContractJsonSerializer serializer =
                    new DataContractJsonSerializer(typeof(DiagnosticsDocument));
                using (FileStream stream = new FileStream(
                    dialog.FileName,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None))
                {
                    serializer.WriteObject(stream, _document);
                    stream.Flush(true);
                }

                MessageBox.Show(
                    this,
                    "诊断摘要已导出。文件不包含设备路径、原始宏动作或未经验证的写入命令。",
                    "导出完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    this,
                    "导出失败：" + error.Message,
                    "导出诊断证据",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private static DiagnosticsDocument CreateDocument(
            IList<HidEndpoint> endpoints,
            DateTimeOffset? lastScan,
            string scanError,
            BatteryObservation mouseBattery,
            string mouseBatteryPath,
            BatteryObservation keyboardBattery,
            string keyboardBatteryPath,
            DragonflyR1SeDeviceIdentity mouseIdentity,
            string mouseIdentityPath,
            DragonflyR1SeDeviceInfo mouseDeviceInfo,
            string mouseDeviceInfoPath,
            DragonflyR1SeMouseSettings mouseSettings,
            string mouseSettingsPath,
            bool mouseSettingsStale,
            string mouseSettingsMessage,
            F87ProWirelessConfiguration keyboardSettings,
            string keyboardSettingsPath,
            bool keyboardSettingsStale,
            string keyboardSettingsMessage)
        {
            if (endpoints == null)
            {
                endpoints = new List<HidEndpoint>();
            }

            List<EndpointDocument> endpointDocuments =
                new List<EndpointDocument>(endpoints.Count);
            for (int index = 0; index < endpoints.Count; index++)
            {
                HidEndpoint endpoint = endpoints[index];
                endpointDocuments.Add(new EndpointDocument
                {
                    Descriptor = endpoint.DescriptorIdentity,
                    Connection = Classify(endpoint),
                    InputReportLength = endpoint.InputReportLength,
                    OutputReportLength = endpoint.OutputReportLength,
                    FeatureReportLength = endpoint.FeatureReportLength,
                    Path = "已脱敏",
                    Note = CreateEndpointNote(endpoint)
                });
            }

            HidEndpoint mouseEndpoint = FindMouseEndpoint(
                endpoints,
                mouseIdentityPath,
                mouseDeviceInfoPath,
                mouseSettingsPath,
                mouseBatteryPath);
            DragonflyR1SeMouseCapabilitySnapshot mouseSnapshot = null;
            DragonflyR1SeDeviceIdentity snapshotIdentity =
                MatchesEndpoint(mouseEndpoint, mouseIdentityPath)
                    ? mouseIdentity
                    : null;
            DragonflyR1SeDeviceInfo snapshotDeviceInfo =
                MatchesEndpoint(mouseEndpoint, mouseDeviceInfoPath)
                    ? mouseDeviceInfo
                    : null;
            BatteryObservation snapshotBattery =
                MatchesEndpoint(mouseEndpoint, mouseBatteryPath)
                    ? mouseBattery
                    : null;
            DragonflyR1SeMouseSettings snapshotSettings =
                !mouseSettingsStale &&
                MatchesEndpoint(mouseEndpoint, mouseSettingsPath)
                    ? mouseSettings
                    : null;
            if (mouseEndpoint != null &&
                (snapshotIdentity != null ||
                 snapshotDeviceInfo != null ||
                 snapshotBattery != null ||
                 snapshotSettings != null))
            {
                mouseSnapshot = DragonflyR1SeMouseCapabilitySnapshotCodec.Create(
                    mouseEndpoint,
                    DateTimeOffset.UtcNow,
                    snapshotIdentity,
                    snapshotDeviceInfo,
                    snapshotBattery,
                    snapshotSettings);
            }

            return new DiagnosticsDocument
            {
                Format = "PulseDrive.Diagnostics",
                SchemaVersion = 2,
                GeneratedAtUtc = DateTimeOffset.UtcNow.ToString(
                    "O",
                    System.Globalization.CultureInfo.InvariantCulture),
                LastScanAtUtc = lastScan.HasValue
                    ? lastScan.Value.ToUniversalTime().ToString(
                        "O",
                        System.Globalization.CultureInfo.InvariantCulture)
                    : null,
                ScanError = scanError,
                Endpoints = endpointDocuments.ToArray(),
                MouseBattery = ObservationDocument.Create(mouseBattery, mouseBatteryPath),
                KeyboardBattery = ObservationDocument.Create(
                    keyboardBattery,
                    keyboardBatteryPath),
                AtkCapabilitySnapshot = mouseSnapshot,
                KeyboardSettings = KeyboardSettingsDocument.Create(
                    keyboardSettings,
                    keyboardSettingsPath,
                    keyboardSettingsStale,
                    keyboardSettingsMessage),
                MouseSettings = MouseSettingsDocument.Create(
                    mouseSettings,
                    mouseSettingsPath,
                    mouseSettingsStale,
                    mouseSettingsMessage),
                Catalogs = new CatalogDocument
                {
                    AtkOfficialFeatureCount =
                        DragonflyR1SeOfficialFeatureCatalog.All.Count,
                    F87OfficialFeatureCount =
                        F87ProOfficialFeatureCatalog.All.Count,
                    F87AssignmentCount =
                        F87ProOfficialAssignmentCatalog.All.Count,
                    F87LightingCount =
                        F87ProOfficialLightingCatalog.All.Count,
                    F87MusicCount =
                        F87ProOfficialMusicCatalog.All.Count
                }
            };
        }

        private static bool HasStaleObservation(DiagnosticsDocument document)
        {
            return (document.KeyboardSettings != null &&
                    String.Equals(
                        document.KeyboardSettings.Freshness,
                        "Stale",
                        StringComparison.Ordinal)) ||
                (document.MouseSettings != null &&
                 String.Equals(
                     document.MouseSettings.Freshness,
                     "Stale",
                     StringComparison.Ordinal));
        }

        private static string CreateObservationSummary(
            DiagnosticsDocument document)
        {
            return "配置观测：F87 " +
                FormatSettingsState(document.KeyboardSettings) +
                " · ATK " +
                FormatSettingsState(document.MouseSettings);
        }

        private static string FormatSettingsState(
            KeyboardSettingsDocument settings)
        {
            if (settings == null)
            {
                return "未知";
            }

            string state = settings.HasValue
                ? settings.Freshness == "Fresh" ? "当前快照" : "已过期快照"
                : settings.Freshness == "Stale" ? "已过期（无可用值）" : "尚未读取";
            return String.IsNullOrWhiteSpace(settings.Detail)
                ? state
                : state + " · " + settings.Detail;
        }

        private static string FormatSettingsState(
            MouseSettingsDocument settings)
        {
            if (settings == null)
            {
                return "未知";
            }

            string state = settings.HasValue
                ? settings.Freshness == "Fresh" ? "当前快照" : "已过期快照"
                : settings.Freshness == "Stale" ? "已过期（无可用值）" : "尚未读取";
            return String.IsNullOrWhiteSpace(settings.Detail)
                ? state
                : state + " · " + settings.Detail;
        }

        private static bool MatchesEndpoint(
            HidEndpoint endpoint,
            string observationPath)
        {
            return endpoint != null &&
                !String.IsNullOrWhiteSpace(observationPath) &&
                String.Equals(
                    endpoint.DevicePath,
                    observationPath,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static HidEndpoint FindMouseEndpoint(
            IList<HidEndpoint> endpoints,
            string identityPath,
            string deviceInfoPath,
            string settingsPath,
            string batteryPath)
        {
            string[] paths =
            {
                identityPath,
                deviceInfoPath,
                settingsPath,
                batteryPath
            };
            for (int pathIndex = 0; pathIndex < paths.Length; pathIndex++)
            {
                string path = paths[pathIndex];
                if (String.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                for (int endpointIndex = 0;
                    endpointIndex < endpoints.Count;
                    endpointIndex++)
                {
                    HidEndpoint endpoint = endpoints[endpointIndex];
                    if (String.Equals(
                        endpoint.DevicePath,
                        path,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return endpoint;
                    }
                }
            }

            bool hasObservationPath = false;
            for (int pathIndex = 0; pathIndex < paths.Length; pathIndex++)
            {
                if (!String.IsNullOrWhiteSpace(paths[pathIndex]))
                {
                    hasObservationPath = true;
                    break;
                }
            }
            if (hasObservationPath)
            {
                return null;
            }

            HidEndpoint onlyCandidate = null;
            for (int index = 0; index < endpoints.Count; index++)
            {
                HidEndpoint endpoint = endpoints[index];
                if (endpoint.VendorId == 0x3554 &&
                    (endpoint.ProductId == 0xF58E ||
                     endpoint.ProductId == 0xF58F) &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 17 &&
                    endpoint.OutputReportLength == 17)
                {
                    if (onlyCandidate != null)
                    {
                        return null;
                    }
                    onlyCandidate = endpoint;
                }
            }

            return onlyCandidate;
        }

        private static string Classify(HidEndpoint endpoint)
        {
            if (F87ProConnectionClassifier.IsWirelessReceiverEndpoint(endpoint))
            {
                return "F87 Pro · 2.4G 接收器";
            }
            if (F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(endpoint))
            {
                return "F87 Pro · USB 有线证据";
            }
            if (endpoint.VendorId == 0x3554 &&
                (endpoint.ProductId == 0xF58E ||
                 endpoint.ProductId == 0xF58F) &&
                endpoint.UsagePage == 0xFF02 &&
                endpoint.Usage == 0x0002)
            {
                return endpoint.ProductId == 0xF58F
                    ? "ATK · USB 候选"
                    : "ATK · 2.4G 候选";
            }
            return "其他 HID";
        }

        private static string CreateEndpointNote(HidEndpoint endpoint)
        {
            if (F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(endpoint) &&
                endpoint.FeatureReportLength > 0)
            {
                return "有线产品标识已发现；Feature 报文协议仍待目标设备核对";
            }
            if (F87ProConnectionClassifier.IsWirelessReceiverEndpoint(endpoint))
            {
                return "当前工程的 F87 20 字节候选控制通道";
            }
            if (endpoint.VendorId == 0x3554 &&
                (endpoint.ProductId == 0xF58E ||
                 endpoint.ProductId == 0xF58F) &&
                endpoint.InputReportLength == 17 &&
                endpoint.OutputReportLength == 17)
            {
                return "当前工程的 ATK 17 字节 FF02 候选通道";
            }
            return "仅记录枚举结果，不代表可操作";
        }

        private static string CreateSummary(DiagnosticsDocument document)
        {
            StringBuilder summary = new StringBuilder();
            summary.Append("扫描端点 ");
            summary.Append(document.Endpoints.Length);
            summary.Append(" 个");
            if (!String.IsNullOrWhiteSpace(document.LastScanAtUtc))
            {
                summary.Append(" · 最近扫描 ");
                summary.Append(document.LastScanAtUtc);
            }
            if (!String.IsNullOrWhiteSpace(document.ScanError))
            {
                summary.Append(" · 扫描错误：");
                summary.Append(document.ScanError);
            }
            summary.Append("。导出内容只来自已在本机内存中观察到的数据。");
            return summary.ToString();
        }

        private static GridViewColumn Column(
            string header,
            string propertyName,
            double width)
        {
            return new GridViewColumn
            {
                Header = header,
                DisplayMemberBinding = new Binding(propertyName),
                Width = width
            };
        }

        private static Button CreateButton(
            string text,
            Brush background,
            Brush foreground)
        {
            return new Button
            {
                Content = text,
                Background = background,
                Foreground = foreground,
                Padding = new Thickness(14, 7, 14, 7),
                MinHeight = 32,
                FontSize = 12,
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(value));
        }

        private sealed class EndpointRow
        {
            internal EndpointRow(EndpointDocument document)
            {
                Descriptor = document.Descriptor;
                Connection = document.Connection;
                InputOutput = document.InputReportLength + " / " +
                    document.OutputReportLength;
                Feature = document.FeatureReportLength.ToString();
                Path = document.Path;
                Note = document.Note;
            }

            public string Descriptor { get; private set; }
            public string Connection { get; private set; }
            public string InputOutput { get; private set; }
            public string Feature { get; private set; }
            public string Path { get; private set; }
            public string Note { get; private set; }
        }

        [DataContract]
        private sealed class DiagnosticsDocument
        {
            [DataMember(Order = 1)]
            public string Format { get; set; }

            [DataMember(Order = 2)]
            public int SchemaVersion { get; set; }

            [DataMember(Order = 3)]
            public string GeneratedAtUtc { get; set; }

            [DataMember(Order = 4)]
            public string LastScanAtUtc { get; set; }

            [DataMember(Order = 5)]
            public string ScanError { get; set; }

            [DataMember(Order = 6)]
            public EndpointDocument[] Endpoints { get; set; }

            [DataMember(Order = 7, EmitDefaultValue = false)]
            public ObservationDocument MouseBattery { get; set; }

            [DataMember(Order = 8, EmitDefaultValue = false)]
            public ObservationDocument KeyboardBattery { get; set; }

            [DataMember(Order = 9, EmitDefaultValue = false)]
            public DragonflyR1SeMouseCapabilitySnapshot AtkCapabilitySnapshot { get; set; }

            [DataMember(Order = 10, EmitDefaultValue = false)]
            public KeyboardSettingsDocument KeyboardSettings { get; set; }

            [DataMember(Order = 11, EmitDefaultValue = false)]
            public MouseSettingsDocument MouseSettings { get; set; }

            [DataMember(Order = 12)]
            public CatalogDocument Catalogs { get; set; }
        }

        [DataContract]
        private sealed class EndpointDocument
        {
            [DataMember(Order = 1)]
            public string Descriptor { get; set; }

            [DataMember(Order = 2)]
            public string Connection { get; set; }

            [DataMember(Order = 3)]
            public int InputReportLength { get; set; }

            [DataMember(Order = 4)]
            public int OutputReportLength { get; set; }

            [DataMember(Order = 5)]
            public int FeatureReportLength { get; set; }

            [DataMember(Order = 6)]
            public string Path { get; set; }

            [DataMember(Order = 7)]
            public string Note { get; set; }
        }

        [DataContract]
        private sealed class ObservationDocument
        {
            [DataMember(Order = 1)]
            public string Device { get; set; }

            [DataMember(Order = 2)]
            public string Freshness { get; set; }

            [DataMember(Order = 3, EmitDefaultValue = false)]
            public int? Percent { get; set; }

            [DataMember(Order = 4, EmitDefaultValue = false)]
            public bool? IsCharging { get; set; }

            [DataMember(Order = 5)]
            public string ObservedAtUtc { get; set; }

            [DataMember(Order = 6)]
            public string Detail { get; set; }

            [DataMember(Order = 7)]
            public string Endpoint { get; set; }

            internal static ObservationDocument Create(
                BatteryObservation observation,
                string endpoint)
            {
                if (observation == null)
                {
                    return null;
                }

                return new ObservationDocument
                {
                    Device = observation.Device.ToString(),
                    Freshness = observation.Freshness.ToString(),
                    Percent = observation.Percent,
                    IsCharging = observation.IsCharging,
                    ObservedAtUtc = observation.ObservedAtUtc.ToUniversalTime().ToString(
                        "O",
                        System.Globalization.CultureInfo.InvariantCulture),
                    Detail = observation.Detail,
                    Endpoint = String.IsNullOrWhiteSpace(endpoint)
                        ? null
                        : "已脱敏"
                };
            }
        }

        [DataContract]
        private sealed class KeyboardSettingsDocument
        {
            [DataMember(Order = 1)]
            public bool HasValue { get; set; }

            [DataMember(Order = 2, EmitDefaultValue = false)]
            public string Freshness { get; set; }

            [DataMember(Order = 3, EmitDefaultValue = false)]
            public string Detail { get; set; }

            [DataMember(Order = 4, EmitDefaultValue = false)]
            public int? EffectId { get; set; }

            [DataMember(Order = 5, EmitDefaultValue = false)]
            public int? Brightness { get; set; }

            [DataMember(Order = 6, EmitDefaultValue = false)]
            public int? Speed { get; set; }

            [DataMember(Order = 7, EmitDefaultValue = false)]
            public bool? IsSpectrumMode { get; set; }

            [DataMember(Order = 8, EmitDefaultValue = false)]
            public decimal? SleepMinutes { get; set; }

            [DataMember(Order = 9, EmitDefaultValue = false)]
            public int? DebounceMilliseconds { get; set; }

            [DataMember(Order = 10, EmitDefaultValue = false)]
            public bool IsCustomMode { get; set; }

            [DataMember(Order = 11, EmitDefaultValue = false)]
            public bool IsStandardLightingMode { get; set; }

            [DataMember(Order = 12, EmitDefaultValue = false)]
            public int ReadableFrameCount { get; set; }

            [DataMember(Order = 13, EmitDefaultValue = false)]
            public string Endpoint { get; set; }

            internal static KeyboardSettingsDocument Create(
                F87ProWirelessConfiguration configuration,
                string endpoint,
                bool stale,
                string detail)
            {
                if (configuration == null && !stale &&
                    String.IsNullOrWhiteSpace(detail))
                {
                    return null;
                }

                KeyboardSettingsDocument document = new KeyboardSettingsDocument
                {
                    HasValue = configuration != null,
                    Freshness = configuration == null
                        ? stale ? "Stale" : "Unknown"
                        : stale ? "Stale" : "Fresh",
                    Detail = String.IsNullOrWhiteSpace(detail)
                        ? configuration == null
                            ? stale ? "配置快照已过期" : "尚未读取"
                            : stale ? "配置快照已过期" : "最近一次读取"
                        : detail,
                    Endpoint = String.IsNullOrWhiteSpace(endpoint)
                        ? null
                        : stale
                            ? "已脱敏（原接口可能已失效）"
                            : "已脱敏"
                };
                if (configuration == null)
                {
                    return document;
                }

                document.EffectId = configuration.EffectId;
                document.Brightness = configuration.Brightness;
                document.Speed = configuration.Speed;
                document.IsSpectrumMode = configuration.IsSpectrumMode;
                document.SleepMinutes = configuration.SleepMinutes;
                document.DebounceMilliseconds =
                    configuration.DebounceMilliseconds;
                document.IsCustomMode = configuration.IsCustomMode;
                document.IsStandardLightingMode =
                    configuration.IsStandardLightingMode;
                document.ReadableFrameCount =
                    configuration.CopyFrames().Count;
                return document;
            }
        }

        [DataContract]
        private sealed class MouseSettingsDocument
        {
            [DataMember(Order = 1)]
            public bool HasValue { get; set; }

            [DataMember(Order = 2, EmitDefaultValue = false)]
            public string Freshness { get; set; }

            [DataMember(Order = 3, EmitDefaultValue = false)]
            public string Detail { get; set; }

            [DataMember(Order = 4, EmitDefaultValue = false)]
            public int? ReportRateHertz { get; set; }

            [DataMember(Order = 5, EmitDefaultValue = false)]
            public int? DpiStageCount { get; set; }

            [DataMember(Order = 6, EmitDefaultValue = false)]
            public int? CurrentDpiStage { get; set; }

            [DataMember(Order = 7, EmitDefaultValue = false)]
            public int? DebounceMilliseconds { get; set; }

            [DataMember(Order = 8, EmitDefaultValue = false)]
            public string Endpoint { get; set; }

            internal static MouseSettingsDocument Create(
                DragonflyR1SeMouseSettings settings,
                string endpoint,
                bool stale,
                string detail)
            {
                if (settings == null && !stale &&
                    String.IsNullOrWhiteSpace(detail))
                {
                    return null;
                }

                MouseSettingsDocument document = new MouseSettingsDocument
                {
                    HasValue = settings != null,
                    Freshness = settings == null
                        ? stale ? "Stale" : "Unknown"
                        : stale ? "Stale" : "Fresh",
                    Detail = String.IsNullOrWhiteSpace(detail)
                        ? settings == null
                            ? stale ? "参数快照已过期" : "尚未读取"
                            : stale ? "参数快照已过期" : "最近一次读取"
                        : detail,
                    Endpoint = String.IsNullOrWhiteSpace(endpoint)
                        ? null
                        : stale
                            ? "已脱敏（原接口可能已失效）"
                            : "已脱敏"
                };
                if (settings == null)
                {
                    return document;
                }

                document.ReportRateHertz = settings.ReportRateHertz;
                document.DpiStageCount = settings.DpiStageCount;
                document.CurrentDpiStage = settings.CurrentDpiStage;
                document.DebounceMilliseconds =
                    settings.DebounceMilliseconds;
                return document;
            }
        }

        [DataContract]
        private sealed class CatalogDocument
        {
            [DataMember(Order = 1)]
            public int AtkOfficialFeatureCount { get; set; }

            [DataMember(Order = 2)]
            public int F87OfficialFeatureCount { get; set; }

            [DataMember(Order = 3)]
            public int F87AssignmentCount { get; set; }

            [DataMember(Order = 4)]
            public int F87LightingCount { get; set; }

            [DataMember(Order = 5)]
            public int F87MusicCount { get; set; }
        }
    }
}
