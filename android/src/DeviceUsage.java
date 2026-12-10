package app.yike.focus;

import android.app.AppOpsManager;
import android.app.usage.UsageEvents;
import android.app.usage.UsageStatsManager;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.os.Build;
import android.os.Process;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.HashMap;
import java.util.HashSet;
import java.util.Map;
import java.util.Objects;
import java.util.Set;

final class DeviceUsage {
    private static final long DAY = 86_400_000L;

    private DeviceUsage() {}

    static String day(Context context, long start, long end) {
        AppOpsManager ops = context.getSystemService(AppOpsManager.class);
        if (ops == null || ops.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS,
                Process.myUid(), context.getPackageName()) != AppOpsManager.MODE_ALLOWED) {
            return "{\"status\":\"permission\"}";
        }
        long now = System.currentTimeMillis();
        if (start < now - 8 * DAY || end <= start || end - start > 26 * 60 * 60_000L || start > now) {
            return "{\"status\":\"ready\",\"sessions\":[]}";
        }
        end = Math.min(end, now);
        UsageStatsManager manager = context.getSystemService(UsageStatsManager.class);
        if (manager == null) return "{\"status\":\"error\"}";
        try {
            UsageEvents events = manager.queryEvents(start - DAY, end);
            if (events == null) return "{\"status\":\"error\"}";
            return summarize(context, events, start, end);
        } catch (SecurityException exception) {
            return "{\"status\":\"permission\"}";
        } catch (JSONException exception) {
            return "{\"status\":\"error\"}";
        }
    }

    private static String summarize(Context context, UsageEvents events, long start, long end) throws JSONException {
        PackageManager manager = context.getPackageManager();
        Set<String> ignored = new HashSet<>();
        ignored.add("com.android.systemui");
        Intent home = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME);
        for (ResolveInfo app : manager.queryIntentActivities(home, 0)) {
            ignored.add(app.activityInfo.packageName);
        }
        Map<String, String> names = new HashMap<>();
        JSONArray sessions = new JSONArray();
        UsageEvents.Event event = new UsageEvents.Event();
        String foreground = null;
        String activity = null;
        long resumedAt = start;
        int unlocks = 0;
        boolean locked = false;
        while (events.hasNextEvent()) {
            events.getNextEvent(event);
            String packageName = event.getPackageName();
            String className = event.getClassName();
            long time = event.getTimeStamp();
            switch (event.getEventType()) {
                case UsageEvents.Event.KEYGUARD_HIDDEN:
                    if (time >= start) unlocks++;
                    locked = false;
                    break;
                case UsageEvents.Event.SCREEN_INTERACTIVE:
                    locked = false;
                    break;
                case UsageEvents.Event.MOVE_TO_FOREGROUND:
                    if (!locked && !Objects.equals(foreground, packageName)) {
                        add(sessions, names, manager, foreground, resumedAt, time, start);
                        foreground = ignored.contains(packageName) ? null : packageName;
                        resumedAt = time;
                    }
                    if (!locked && foreground != null) activity = className;
                    break;
                case UsageEvents.Event.MOVE_TO_BACKGROUND:
                    if (!Objects.equals(foreground, packageName) || !Objects.equals(activity, className)) break;
                    add(sessions, names, manager, foreground, resumedAt, time, start);
                    foreground = null;
                    break;
                case UsageEvents.Event.KEYGUARD_SHOWN:
                case UsageEvents.Event.SCREEN_NON_INTERACTIVE:
                case UsageEvents.Event.DEVICE_SHUTDOWN:
                case UsageEvents.Event.DEVICE_STARTUP:
                    locked = true;
                    add(sessions, names, manager, foreground, resumedAt, time, start);
                    foreground = null;
                    break;
                default:
                    break;
            }
        }
        add(sessions, names, manager, foreground, resumedAt, end, start);
        return new JSONObject().put("status", "ready").put("sessions", sessions)
                .put("unlocks", Build.VERSION.SDK_INT >= 28 ? unlocks : JSONObject.NULL).toString();
    }

    private static void add(JSONArray sessions, Map<String, String> names, PackageManager manager,
                            String app, long from, long until, long dayStart) throws JSONException {
        from = Math.max(from, dayStart);
        if (app == null || until <= from) return;
        JSONObject previous = sessions.optJSONObject(sessions.length() - 1);
        if (previous != null && previous.getString("app").equals(app) && previous.getLong("end") == from) {
            previous.put("end", until);
            return;
        }
        String name = names.get(app);
        if (name == null) {
            try {
                name = manager.getApplicationLabel(manager.getApplicationInfo(app, 0)).toString();
            } catch (PackageManager.NameNotFoundException exception) {
                name = app;
            }
            names.put(app, name);
        }
        sessions.put(new JSONObject().put("app", app).put("name", name).put("start", from).put("end", until));
    }
}
