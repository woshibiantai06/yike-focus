using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class DeviceUsage
{
    private const string MutexName = @"Local\YikeFocus.UsageHost";
    private const string StopEvent = @"Local\YikeFocus.StopUsageHost";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupSettings = @"Software\YikeFocus\Desktop";
    private const string RunName = "YikeFocus";
    private const int IdleLimit = 5 * 60 * 1000;
    private const string ExclusionsRoute = "/exclusions/v2";
    private const string TrayRoute = "/tray";
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YikeFocus", "device-usage");
    private static readonly string ConnectionPath = Path.Combine(DirectoryPath, "connection");
    private static readonly string EnabledPath = Path.Combine(DirectoryPath, "enabled");
    private static readonly string ExclusionsPath = Path.Combine(DirectoryPath, "exclusions-v2.json");
    private static readonly string LegacyExclusionsPath = Path.Combine(DirectoryPath, "exclusions.json");
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Encoding Windows1252 = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size;
        public uint Tick;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput state);

    private sealed class Span
    {
        public string app { get; set; }
        public string name { get; set; }
        public long start { get; set; }
        public long end { get; set; }
    }

    private readonly object gate = new object();
    private readonly string page;
    private readonly string browser;
    private readonly string launcher;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
    private Dictionary<string, string> exclusions;
    private Span pending;
    private Span current;
    private long previousSample;
    private int currentProcess;
    private bool enabled;
    private bool locked;
    private DateTime lastCleanup;

    private DeviceUsage(string page, string browser, string launcher)
    {
        this.page = page;
        this.browser = browser;
        this.launcher = launcher;
        exclusions = LoadExclusions();
        enabled = File.Exists(EnabledPath);
    }

    private Dictionary<string, string> LoadExclusions()
    {
        if (File.Exists(ExclusionsPath))
            return new Dictionary<string, string>(json.Deserialize<Dictionary<string, string>>(File.ReadAllText(ExclusionsPath)), StringComparer.OrdinalIgnoreCase);

        var apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(LegacyExclusionsPath)) return apps;
        foreach (var entry in json.Deserialize<Dictionary<string, string>>(File.ReadAllText(LegacyExclusionsPath)))
            apps[entry.Key] = RepairLegacyName(entry.Value);
        SaveExclusions(apps);
        return apps;
    }

    private static string RepairLegacyName(string name)
    {
        // Older hosts decoded UTF-8 query strings with the HTTP listener's Windows encoding.
        try { return StrictUtf8.GetString(Windows1252.GetBytes(name)); }
        catch (EncoderFallbackException) { return name; }
        catch (DecoderFallbackException) { return name; }
    }

    internal static string Quote(string argument) { return "\"" + argument + "\""; }

    internal static void SetStartup(bool enabled, string page, string browser, string launcher)
    {
        if (enabled)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(StartupSettings))
            {
                settings.SetValue("Page", page);
                settings.SetValue("Browser", browser);
            }
        }
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (!enabled) key.DeleteValue(RunName, false);
            else key.SetValue(RunName, Quote(launcher) + " --startup");
        }
    }

    internal static string[] StartupArguments()
    {
        using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(StartupSettings))
        {
            string page = settings == null ? null : settings.GetValue("Page") as string;
            if (!File.Exists(page)) return null;
            return new[] { page, settings.GetValue("Browser", "") as string };
        }
    }

    private static bool StartsAtLogin()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            return key != null && key.GetValue(RunName) is string;
    }

    internal static string Connect(string page, string browser, string launcher)
    {
        string tray = TrayRoute + "?launcher=" + Uri.EscapeDataString(launcher) + "&page=" + Uri.EscapeDataString(page)
            + "&browser=" + Uri.EscapeDataString(browser);
        string connection = ReadConnection(tray);
        if (connection != null) return connection;
        if (ReadConnection("/status") != null) Stop();
        Directory.CreateDirectory(DirectoryPath);
        string fingerprint;
        using (var sha = SHA256.Create())
        using (var executable = File.OpenRead(launcher))
            fingerprint = BitConverter.ToString(sha.ComputeHash(executable), 0, 8).Replace("-", "");
        string copy = Path.Combine(DirectoryPath, "host-" + fingerprint + ".exe");
        if (!File.Exists(copy)) File.Copy(launcher, copy);
        using (Process.Start(new ProcessStartInfo(copy,
            "--usage-host " + Quote(page) + " " + Quote(browser) + " " + Quote(launcher))
            { UseShellExecute = false, CreateNoWindow = true }))
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 1800)
            {
                Thread.Sleep(75);
                connection = ReadConnection(tray);
                if (connection != null) return connection;
            }
        }
        return null;
    }

    private static string ReadConnection(string path)
    {
        if (!File.Exists(ConnectionPath)) return null;
        try
        {
            string[] address = File.ReadAllLines(ConnectionPath);
            int port;
            if (address.Length != 2 || !int.TryParse(address[0], out port) || port <= 0 || port > 65535 || address[1].Length != 64)
                return null;
            var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + path);
            request.Proxy = null;
            request.Timeout = 300;
            request.Headers["Authorization"] = "Bearer " + address[1];
            using (request.GetResponse()) return "yike-host=" + port + "&yike-key=" + address[1];
        }
        catch (IOException) { return null; }
        catch (WebException) { return null; }
    }

    internal static void Stop()
    {
        EventWaitHandle signal;
        if (!EventWaitHandle.TryOpenExisting(StopEvent, out signal)) return;
        using (signal) signal.Set();
        using (var mutex = new Mutex(false, MutexName))
        {
            try { if (mutex.WaitOne(5000)) mutex.ReleaseMutex(); }
            catch (AbandonedMutexException) { mutex.ReleaseMutex(); }
        }
    }

    internal static void Run(string page, string browser, string launcher)
    {
        using (var mutex = new Mutex(false, MutexName))
        {
            try { if (!mutex.WaitOne(0)) return; }
            catch (AbandonedMutexException) {}
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                new DeviceUsage(page, browser, launcher).Serve();
            }
            catch (IOException) {}
            catch (UnauthorizedAccessException) {}
            catch (HttpListenerException) {}
            finally { mutex.ReleaseMutex(); }
        }
    }

    private void Serve()
    {
        var bytes = new byte[32];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
        string token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        using (var listener = new HttpListener())
        using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopEvent))
        {
            int port = Listen(listener);
            File.WriteAllLines(ConnectionPath, new[] { port.ToString(Invariant), token });
            var worker = new Thread(() => Respond(listener, token)) { IsBackground = true };
            worker.Start();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            try { RunTray(stop); }
            finally
            {
                SystemEvents.SessionSwitch -= OnSessionSwitch;
                listener.Close();
                worker.Join(2000);
                lock (gate) Flush();
                File.Delete(ConnectionPath);
            }
        }
    }

    private void RunTray(EventWaitHandle stop)
    {
        bool chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        using (var context = new ApplicationContext())
        using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
        using (var menu = new ContextMenuStrip())
        using (var tray = new NotifyIcon { Icon = icon ?? SystemIcons.Application, ContextMenuStrip = menu })
        using (var tick = new System.Windows.Forms.Timer { Interval = 2000 })
        {
            var status = menu.Items.Add("");
            status.Enabled = false;
            Action open = () => Launcher.ReopenFromTray(launcher, page, browser);
            menu.Items.Add(chinese ? "打开一刻" : "Open Yike", null, (sender, args) => open());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(chinese ? "退出一刻" : "Quit Yike", null, (sender, args) =>
            {
                Launcher.CloseFromTray();
                context.ExitThread();
            });
            Action updateStatus = () =>
            {
                bool recording;
                lock (gate) recording = enabled;
                status.Text = recording
                    ? (chinese ? "设备用时记录已开启" : "Device activity recording on")
                    : (chinese ? "设备用时记录已关闭" : "Device activity recording off");
                tray.Text = (chinese ? "一刻 · " : "Yike · ") + status.Text;
            };
            menu.Opening += (sender, args) => updateStatus();
            tray.MouseClick += (sender, args) => { if (args.Button == MouseButtons.Left) open(); };
            tick.Tick += (sender, args) =>
            {
                if (stop.WaitOne(0)) { context.ExitThread(); return; }
                lock (gate)
                {
                    try
                    {
                        if (enabled && !locked) Sample();
                        if (lastCleanup != DateTime.Today) CleanOldFiles();
                    }
                    catch (IOException) {}
                }
                updateStatus();
            };
            updateStatus();
            tray.Visible = true;
            tick.Start();
            Application.Run(context);
            tray.Visible = false;
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs args)
    {
        lock (gate)
        {
            switch (args.Reason)
            {
                case SessionSwitchReason.SessionLock:
                case SessionSwitchReason.ConsoleDisconnect:
                case SessionSwitchReason.RemoteDisconnect:
                    locked = true;
                    previousSample = 0;
                    currentProcess = 0;
                    current = null;
                    break;
                case SessionSwitchReason.SessionUnlock:
                case SessionSwitchReason.ConsoleConnect:
                case SessionSwitchReason.RemoteConnect:
                    locked = false;
                    break;
            }
        }
    }

    private static int Listen(HttpListener listener)
    {
        for (int attempt = 0; ; attempt++)
        {
            var socket = new TcpListener(IPAddress.Loopback, 0);
            socket.Start();
            int port = ((IPEndPoint)socket.LocalEndpoint).Port;
            socket.Stop();
            listener.Prefixes.Clear();
            listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
            try { listener.Start(); return port; }
            catch (HttpListenerException) { if (attempt == 4) throw; }
        }
    }

    private void Respond(HttpListener listener, string token)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = listener.GetContext(); }
            catch (HttpListenerException) { return; }
            catch (ObjectDisposedException) { return; }
            try { Handle(context, token); }
            catch (IOException) { context.Response.StatusCode = 500; }
            catch (UnauthorizedAccessException) { context.Response.StatusCode = 500; }
            catch (HttpListenerException) {}
            finally { context.Response.Close(); }
        }
    }

    private void Handle(HttpListenerContext context, string token)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;
        string origin = request.Headers["Origin"];
        if (origin != null && origin != "null")
        {
            response.StatusCode = 403;
            return;
        }
        response.Headers["Cache-Control"] = "no-store";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["Access-Control-Allow-Origin"] = "null";
        response.Headers["Access-Control-Allow-Headers"] = "Authorization";
        response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
        response.Headers["Access-Control-Allow-Private-Network"] = "true";
        if (request.HttpMethod == "OPTIONS") { response.StatusCode = 204; return; }
        if (request.Headers["Authorization"] != "Bearer " + token)
        {
            response.StatusCode = 403;
            return;
        }
        string path = request.Url.AbsolutePath;
        byte[] payload;
        lock (gate)
        {
            object result;
            if (request.HttpMethod == "POST" && (path == "/recording/on" || path == "/recording/off"))
            {
                SetEnabled(path.EndsWith("/on", StringComparison.Ordinal));
                result = Status();
            }
            else if (request.HttpMethod == "POST" && (path == "/startup/on" || path == "/startup/off"))
            {
                SetStartup(path.EndsWith("/on", StringComparison.Ordinal), page, browser, launcher);
                result = Status();
            }
            else if (request.HttpMethod == "GET" && path == "/status") result = Status();
            else if (request.HttpMethod == "GET" && path == TrayRoute)
            {
                var query = HttpUtility.ParseQueryString(request.Url.Query, Encoding.UTF8);
                if (!String.Equals(query["launcher"], launcher, StringComparison.OrdinalIgnoreCase)
                    || !String.Equals(query["page"], page, StringComparison.OrdinalIgnoreCase)
                    || !String.Equals(query["browser"], browser, StringComparison.OrdinalIgnoreCase))
                {
                    response.StatusCode = 409;
                    return;
                }
                result = Status();
            }
            else if (request.HttpMethod == "GET" && (path == "/exclusions" || path == ExclusionsRoute)) result = ExclusionStatus();
            else if (request.HttpMethod == "POST" && (path == "/exclusions/on" || path == "/exclusions/off"))
            {
                var query = HttpUtility.ParseQueryString(request.Url.Query, Encoding.UTF8);
                string app = query["app"];
                string name = query["name"];
                bool exclude = path.EndsWith("/on", StringComparison.Ordinal);
                if (String.IsNullOrWhiteSpace(app) || app.Length > 300
                    || (exclude && (String.IsNullOrWhiteSpace(name) || name.Length > 300)))
                {
                    response.StatusCode = 400;
                    return;
                }
                SetExclusion(app, name, exclude);
                result = ExclusionStatus();
            }
            else if (request.HttpMethod == "GET" && path == "/day")
            {
                long start, end;
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (!long.TryParse(request.QueryString["start"], out start) || !long.TryParse(request.QueryString["end"], out end)
                    || start < now - 8 * 86400000L || start > now || end <= start || end - start > 26 * 3600000L)
                {
                    response.StatusCode = 400;
                    return;
                }
                result = new { status = "ready", recording = enabled, sessions = Fetch(start, Math.Min(end, now)), exclusions = ExcludedApps() };
            }
            else { response.StatusCode = 404; return; }
            payload = Encoding.UTF8.GetBytes(json.Serialize(result));
        }
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = payload.Length;
        response.OutputStream.Write(payload, 0, payload.Length);
    }

    private object Status() { return new { recording = enabled, startup = StartsAtLogin() }; }

    private object[] ExcludedApps()
    {
        return exclusions.Select(entry => (object)new { app = entry.Key, name = entry.Value }).ToArray();
    }

    private object ExclusionStatus() { return new { status = "ready", exclusions = ExcludedApps() }; }

    private void SetExclusion(string app, string name, bool exclude)
    {
        if (exclusions.ContainsKey(app) == exclude) return;
        if (enabled && !locked) Sample();
        Flush();
        var updated = new Dictionary<string, string>(exclusions, StringComparer.OrdinalIgnoreCase);
        if (exclude) updated[app] = name;
        else updated.Remove(app);
        SaveExclusions(updated);
        exclusions = updated;
    }

    private void SaveExclusions(Dictionary<string, string> apps)
    {
        string next = ExclusionsPath + ".tmp";
        File.WriteAllText(next, json.Serialize(apps), Encoding.UTF8);
        if (File.Exists(ExclusionsPath)) File.Replace(next, ExclusionsPath, null);
        else File.Move(next, ExclusionsPath);
    }

    private void SetEnabled(bool value)
    {
        if (enabled == value) return;
        if (value) File.WriteAllText(EnabledPath, "");
        else
        {
            File.Delete(EnabledPath);
            enabled = false;
            previousSample = 0;
            currentProcess = 0;
            current = null;
            Flush();
        }
        enabled = value;
    }

    private void Sample()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
        uint idle = GetLastInputInfo(ref input) ? unchecked((uint)Environment.TickCount - input.Tick) : 0;
        if (current != null && !exclusions.ContainsKey(current.app) && now > previousSample && now - previousSample < 6500)
        {
            long activeUntil = Math.Min(now, now - Math.Max(0L, (long)idle - IdleLimit));
            Accumulate(current, previousSample, activeUntil);
        }
        IntPtr window = GetForegroundWindow();
        int pid = 0;
        if (window != IntPtr.Zero && idle < IdleLimit) GetWindowThreadProcessId(window, out pid);
        if (pid != currentProcess)
        {
            current = Describe(pid);
            currentProcess = pid;
        }
        if (pending != null && (current == null || pending.app != current.app || pending.end - pending.start >= 15000)) Flush();
        previousSample = now;
    }

    private static Span Describe(int pid)
    {
        if (pid == 0) return null;
        try
        {
            using (Process process = Process.GetProcessById(pid))
            {
                string app = process.ProcessName;
                if (app == "LockApp" || app == "LogonUI" || app == "dwm" || app == "ApplicationFrameHost") return null;
                string name = app;
                try
                {
                    string description = process.MainModule.FileVersionInfo.FileDescription;
                    if (!String.IsNullOrWhiteSpace(description)) name = description;
                }
                catch (Win32Exception) {}
                catch (InvalidOperationException) {}
                return new Span { app = app, name = name };
            }
        }
        catch (ArgumentException) { return null; }
    }

    private void Accumulate(Span app, long start, long end)
    {
        if (end <= start) return;
        if (pending != null && (pending.app != app.app || pending.end != start)) Flush();
        if (pending == null) pending = new Span { app = app.app, name = app.name, start = start };
        pending.end = end;
    }

    private void Flush()
    {
        if (pending == null) return;
        DateTime day = DateTimeOffset.FromUnixTimeMilliseconds(pending.start).LocalDateTime.Date;
        File.AppendAllText(DayPath(day), json.Serialize(pending) + Environment.NewLine, Encoding.UTF8);
        pending = null;
    }

    private static string DayPath(DateTime day)
    {
        return Path.Combine(DirectoryPath, day.ToString("yyyy-MM-dd", Invariant) + ".jsonl");
    }

    private List<Span> Fetch(long start, long end)
    {
        var day = DateTimeOffset.FromUnixTimeMilliseconds(start).LocalDateTime.Date;
        var sessions = new List<Span>();
        foreach (string file in new[] { DayPath(day.AddDays(-1)), DayPath(day), DayPath(day.AddDays(1)) })
        {
            if (!File.Exists(file)) continue;
            foreach (string line in File.ReadLines(file))
            {
                Span span;
                try { span = json.Deserialize<Span>(line); }
                catch (ArgumentException) { continue; }
                if (span != null) AddClipped(sessions, span, start, end);
            }
        }
        if (pending != null) AddClipped(sessions, pending, start, end);
        return sessions;
    }

    private static void AddClipped(List<Span> sessions, Span span, long start, long end)
    {
        long from = Math.Max(start, span.start);
        long until = Math.Min(end, span.end);
        if (until <= from) return;
        Span last = sessions.LastOrDefault();
        if (last != null && last.app == span.app && last.end == from) last.end = until;
        else sessions.Add(new Span { app = span.app, name = span.name, start = from, end = until });
    }

    private void CleanOldFiles()
    {
        lastCleanup = DateTime.Today;
        foreach (string file in Directory.EnumerateFiles(DirectoryPath, "*.jsonl"))
        {
            DateTime day;
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", Invariant, DateTimeStyles.None, out day)
                && day < lastCleanup.AddDays(-7)) File.Delete(file);
        }
    }
}
