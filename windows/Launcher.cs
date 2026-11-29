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

    [STAThread]
    private static void Main(string[] args)
    {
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
                OpenOrActivate(args);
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
        using (Process.Start(new ProcessStartInfo(browser, "--app=\"" + new Uri(page).AbsoluteUri + "\"")))
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed.TotalSeconds < 12 && FindYikeWindow() == IntPtr.Zero)
            {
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
