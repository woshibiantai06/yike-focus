using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class Launcher
{
    private const int RestoreWindow = 9;
    private const int MaximizeWindow = 3;
    private const int CloseWindow = 0x0010;
    private static readonly Regex TimerTitle = new Regex(
        @"^\d+:\d{2}(?::\d{2})? · [^·]+ · (?:一刻|Yike)$", RegexOptions.CultureInvariant);

    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCallback callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    internal static void ReopenFromTray(string launcher, string page, string browser)
    {
        try
        {
            using (Process.Start(new ProcessStartInfo(launcher, DeviceUsage.Quote(page) + " " + DeviceUsage.Quote(browser))
                { UseShellExecute = false, CreateNoWindow = true })) {}
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show("找不到一刻的启动器，请从应用所在文件夹重新打开。\nOpen Yike again from its app folder.",
                "一刻 · Yike", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    internal static void CloseFromTray()
    {
        IntPtr window = FindYikeWindow();
        if (window != IntPtr.Zero) PostMessage(window, CloseWindow, IntPtr.Zero, IntPtr.Zero);
    }

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--usage-host")
        {
            DeviceUsage.Run(args[1], args[2], args[3]);
            return;
        }
        if (args.Length == 1 && args[0] == "--stop-usage")
        {
            DeviceUsage.Stop();
            return;
        }
        using (var opening = new Mutex(false, @"Local\YikeFocus.DesktopLauncher"))
        {
            try
            {
                if (!opening.WaitOne(0)) return;
            }
            catch (AbandonedMutexException)
            {
                // This process now owns the mutex.
            }

            try
            {
                if (args.Length > 1 && args[0] == "--startup-on")
                {
                    string startupBrowser = args.Length > 2 && File.Exists(args[2]) ? args[2] : FindBrowser();
                    DeviceUsage.SetStartup(true, Path.GetFullPath(args[1]), startupBrowser, Application.ExecutablePath);
                }
                else if (args.Length == 1 && args[0] == "--startup")
                {
                    string[] launchAtLogin = DeviceUsage.StartupArguments();
                    if (launchAtLogin != null) OpenOrActivate(launchAtLogin);
                }
                else OpenOrActivate(args);
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "一刻 · Yike", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                opening.ReleaseMutex();
            }
        }
    }

    private static void OpenOrActivate(string[] args)
    {
        IntPtr window = FindYikeWindow();
        if (window != IntPtr.Zero)
        {
            if (IsIconic(window)) ShowWindowAsync(window, RestoreWindow);
            SetForegroundWindow(window);
            return;
        }

        string page = args.Length > 0 ? Path.GetFullPath(args[0])
            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Yike-Focus-Desktop.html");
        if (!File.Exists(page))
        {
            throw new FileNotFoundException("找不到一刻页面。请把启动器和 HTML 放在同一个文件夹。\nKeep the launcher next to the Yike HTML file.");
        }
        string browser = args.Length > 1 && File.Exists(args[1]) ? args[1] : FindBrowser();
        var pageUrl = new UriBuilder(new Uri(page));
        try { pageUrl.Fragment = DeviceUsage.Connect(page, browser, Application.ExecutablePath) ?? ""; }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
        catch (System.ComponentModel.Win32Exception) {}
        using (Process.Start(new ProcessStartInfo(browser, "--start-maximized --app=" + DeviceUsage.Quote(pageUrl.Uri.AbsoluteUri))))
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed.TotalSeconds < 12)
            {
                window = FindYikeWindow();
                if (window != IntPtr.Zero)
                {
                    ShowWindowAsync(window, MaximizeWindow);
                    break;
                }
                Thread.Sleep(100);
            }
        }
    }

    private static IntPtr FindYikeWindow()
    {
        IntPtr match = IntPtr.Zero;
        var caption = new StringBuilder(140);
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || GetWindowText(window, caption, caption.Capacity) == 0) return true;
            string title = caption.ToString();
            if (title != "一刻 · 番茄钟" && title != "Yike · Focus timer" && !TimerTitle.IsMatch(title)) return true;

            int processId;
            GetWindowThreadProcessId(window, out processId);
            try
            {
                using (Process process = Process.GetProcessById(processId))
                {
                    if (process.ProcessName != "chrome" && process.ProcessName != "msedge") return true;
                }
            }
            catch (ArgumentException)
            {
                // The window closed while it was being inspected.
                return true;
            }
            match = window;
            return false;
        }, IntPtr.Zero);
        return match;
    }

    private static string FindBrowser()
    {
        foreach (string exe in new[] { "chrome.exe", "msedge.exe" })
        {
            const string appPaths = @"\Software\Microsoft\Windows\CurrentVersion\App Paths\";
            foreach (string hive in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
            {
                string path = Registry.GetValue(hive + appPaths + exe, "", null) as string;
                if (File.Exists(path)) return path;
            }
            string vendorPath = exe == "chrome.exe" ? @"Google\Chrome\Application" : @"Microsoft\Edge\Application";
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.LocalApplicationData })
            {
                string path = Path.Combine(Environment.GetFolderPath(folder), vendorPath, exe);
                if (File.Exists(path)) return path;
            }
        }
        throw new FileNotFoundException("请先安装 Chrome 或 Edge。\nInstall Chrome or Edge to open Yike.");
    }
}
