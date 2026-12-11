using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class ClockAlarms
{
    public sealed class Alarm
    {
        public string name { get; set; }
        public string time { get; set; }
        public int days { get; set; }
        public long at { get; set; }

        public long NextTime(long after)
        {
            if (days == 0) return at > after ? at : long.MaxValue;
            TimeSpan clock;
            if (!TimeSpan.TryParseExact(time, @"hh\:mm", CultureInfo.InvariantCulture, out clock)) return long.MaxValue;
            DateTime first = DateTimeOffset.FromUnixTimeMilliseconds(after).LocalDateTime.Date;
            for (int offset = 0; offset <= 7; offset++)
            {
                DateTime day = first.AddDays(offset);
                if ((days & (1 << (int)day.DayOfWeek)) == 0) continue;
                long candidate = new DateTimeOffset(day.Add(clock)).ToUnixTimeMilliseconds();
                if (candidate > after) return candidate;
            }
            return long.MaxValue;
        }
    }

    public sealed class Schedule
    {
        public Alarm[] alarms { get; set; }
        public bool english { get; set; }
    }

    private readonly string path;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 262144 };
    private Schedule current = new Schedule { alarms = new Alarm[0] };
    private long checkedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    internal ClockAlarms(string directory)
    {
        path = Path.Combine(directory, "clock-alarms.json");
        if (!File.Exists(path)) return;
        try { current = Parse(File.ReadAllText(path)) ?? current; }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
    }

    private Schedule Parse(string value)
    {
        try
        {
            var schedule = json.Deserialize<Schedule>(value);
            return schedule != null && schedule.alarms != null && schedule.alarms.All(alarm => alarm != null
                && !String.IsNullOrWhiteSpace(alarm.name) && alarm.name.Length <= 48
                && alarm.days >= 0 && alarm.days <= 127 && alarm.at >= 0 && alarm.time != null) ? schedule : null;
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    internal bool Replace(string value)
    {
        var updated = Parse(value);
        if (updated == null) return false;
        string temp = path + ".tmp";
        File.WriteAllText(temp, value, Encoding.UTF8);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
        current = updated;
        return true;
    }

    internal string TakeDue(out string title)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long since = Math.Max(checkedAt, now - 90000);
        checkedAt = now;
        title = current.english ? "Yike · Alarm" : "一刻 · 闹钟";
        return String.Join(" · ", current.alarms.Where(alarm => alarm.NextTime(since) <= now).Select(alarm => alarm.name));
    }
}
