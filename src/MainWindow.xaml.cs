using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TUFPowerControl;

public partial class MainWindow : Window
{
    private readonly string settingsDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TUFPowerControl");
    private string SettingsFile => Path.Combine(settingsDir, "last-mode.txt");

    public MainWindow()
    {
        InitializeComponent();
        ShowLastMode();
    }

    private void ShowLastMode()
    {
        string last = File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile).Trim() : "";
        SelectedText.Text = string.IsNullOrWhiteSpace(last) ? "Last selected: Not set" : $"Last selected: {last}";
        Highlight(last);
    }

    private void Battery_Click(object sender, RoutedEventArgs e) => ApplyMode("SUPER BATTERY SAVER");
    private void Balanced_Click(object sender, RoutedEventArgs e) => ApplyMode("BALANCED");
    private void Gaming_Click(object sender, RoutedEventArgs e) => ApplyMode("GAMING MODE");

    private async void ApplyMode(string mode)
    {
        SetButtonsEnabled(false);
        SelectedText.Text = $"Applying {mode}...";
        try
        {
            Directory.CreateDirectory(settingsDir);
            File.WriteAllText(SettingsFile, mode);

            if (mode == "SUPER BATTERY SAVER")
            {
                RunPowerCfg("SCHEME_MIN");
                TrySetBrightness(10);
                TrySetRefreshRate(60);
                CloseSelectedApps(new[] {
                    "chrome", "msedge", "firefox", "spotify", "Teams", "ms-teams",
                    "Zoom", "Discord", "WhatsApp", "Telegram", "Dropbox",
                    "GoogleDriveFS", "OneDrive", "EpicGamesLauncher", "steam"
                });
            }
            else if (mode == "BALANCED")
            {
                RunPowerCfg("SCHEME_BALANCED");
                TrySetRefreshRate(60);
            }
            else
            {
                CloseSelectedApps(new[] {
                    "chrome", "msedge", "firefox", "spotify", "Teams", "ms-teams",
                    "Zoom", "WhatsApp", "Telegram", "Dropbox", "GoogleDriveFS",
                    "OneDrive"
                });
                RunPowerCfg("SCHEME_MAX");
                TrySetBrightness(50);
                TrySetRefreshRate(144);
            }

            await Task.Delay(900);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Some settings could not be applied:\n{ex.Message}\n\nThe app will remain open.",
                "TUF Power Control", MessageBoxButton.OK, MessageBoxImage.Warning);
            SetButtonsEnabled(true);
            ShowLastMode();
        }
    }

    private void SetButtonsEnabled(bool enabled)
    {
        BatteryButton.IsEnabled = enabled;
        BalancedButton.IsEnabled = enabled;
        GamingButton.IsEnabled = enabled;
    }

    private void Highlight(string mode)
    {
        BatteryButton.BorderThickness = new Thickness(mode == "SUPER BATTERY SAVER" ? 4 : 2);
        BalancedButton.BorderThickness = new Thickness(mode == "BALANCED" ? 4 : 2);
        GamingButton.BorderThickness = new Thickness(mode == "GAMING MODE" ? 4 : 2);
    }

    private static void RunPowerCfg(string scheme)
    {
        using var p = Process.Start(new ProcessStartInfo {
            FileName = "powercfg.exe",
            Arguments = $"/setactive {scheme}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
        p?.WaitForExit(5000);
        if (p is not null && p.ExitCode != 0)
            throw new InvalidOperationException($"Windows could not activate power plan {scheme}. This plan may not be available.");
    }

    // Only asks listed user applications to close normally. It does not kill Windows services.
    private static void CloseSelectedApps(IEnumerable<string> processNames)
    {
        foreach (string name in processNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Process[] processes;
            try { processes = Process.GetProcessesByName(name); }
            catch { continue; }

            foreach (var process in processes)
            {
                try
                {
                    if (process.MainWindowHandle != IntPtr.Zero)
                        process.CloseMainWindow(); // graceful close; unsaved-work prompts may appear
                }
                catch { /* app may have exited */ }
                finally { process.Dispose(); }
            }
        }
    }

    private static void TrySetBrightness(byte level)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject item in searcher.Get())
            {
                item.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (uint)level });
                item.Dispose();
            }
        }
        catch { /* Some laptop panels/drivers do not expose WMI brightness control. */ }
    }

    private static void TrySetRefreshRate(int hz)
    {
        try
        {
            DEVMODE mode = new() { dmDeviceName = new string('\0', 32), dmFormName = new string('\0', 32), dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref mode)) return;
            mode.dmDisplayFrequency = hz;
            mode.dmFields = DM_DISPLAYFREQUENCY;
            ChangeDisplaySettings(ref mode, CDS_UPDATEREGISTRY);
        }
        catch { /* Requested refresh rate may not be supported by the active display mode. */ }
    }

    private const int ENUM_CURRENT_SETTINGS = -1;
    private const int CDS_UPDATEREGISTRY = 0x01;
    private const int DM_DISPLAYFREQUENCY = 0x00400000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettings(ref DEVMODE devMode, int flags);
}
