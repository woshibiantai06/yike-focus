package app.yike.focus;

import android.app.AppOpsManager;
import android.app.usage.UsageEvents;
import android.app.usage.UsageStatsManager;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.os.Build;
import android.os.Process;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Objects;
import java.util.Set;

final class DeviceUsage {
    private static final long DAY = 86_400_000L;
    private static final String EXCLUSIONS = "exclusions";

    private DeviceUsage() {}

    private static SharedPreferences preferences(Context context) {
        return context.getSharedPreferences("device-activity", Context.MODE_PRIVATE);
    }

    private static JSONArray exclusions(Context context) throws JSONException {
        return new JSONArray(preferences(context).getString(EXCLUSIONS, "[]"));
    }

    private static JSONArray activeExclusions(JSONArray exclusions) throws JSONException {
        JSONArray active = new JSONArray();
        for (int index = 0; index < exclusions.length(); index++) {
            JSONObject window = exclusions.getJSONObject(index);
            if (!window.has("end")) active.put(new JSONObject().put("app", window.getString("app"))
                    .put("name", window.getString("name")));
        }
        return active;
    }

    private static String exclusionStatus(JSONArray windows) throws JSONException {
        return new JSONObject().put("status", "ready").put("exclusions", activeExclusions(windows)).toString();
    }

    static String exclusionStatus(Context context) {
        try {
            return exclusionStatus(exclusions(context));
        } catch (JSONException exception) {
            return "{\"status\":\"error\"}";
        }
    }

    static synchronized String setExclusion(Context context, String app, String name, boolean exclude) {
        if (app == null || app.isEmpty() || app.length() > 300
                || (exclude && (name == null || name.trim().isEmpty() || name.length() > 300))) {
            return "{\"status\":\"error\"}";
        }
        try {
            long now = System.currentTimeMillis();
            JSONArray old = exclusions(context);
            JSONArray updated = new JSONArray();
            boolean previouslyExcluded = false;
            for (int index = 0; index < old.length(); index++) {
                JSONObject window = old.getJSONObject(index);
                if (app.equals(window.getString("app")) && !window.has("end")) {
                    previouslyExcluded = true;
                    if (!exclude) window.put("end", Math.max(now, window.getLong("start")));
                }
                if (window.optLong("end", Long.MAX_VALUE) > now - 8 * DAY) updated.put(window);
            }
            if (exclude && !previouslyExcluded) updated.put(new JSONObject().put("app", app).put("name", name).put("start", now));
            if (previouslyExcluded != exclude && !preferences(context).edit().putString(EXCLUSIONS, updated.toString()).commit()) {
                return "{\"status\":\"error\"}";
            }
            return exclusionStatus(updated);
        } catch (JSONException exception) {
            return "{\"status\":\"error\"}";
        }
    }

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
        JSONArray windows = exclusions(context);
        Map<String, List<JSONObject>> blocked = new HashMap<>();
        for (int index = 0; index < windows.length(); index++) {
            JSONObject window = windows.getJSONObject(index);
            blocked.computeIfAbsent(window.getString("app"), key -> new ArrayList<>()).add(window);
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
                        add(sessions, names, manager, blocked.get(foreground), foreground, resumedAt, time, start);
                        foreground = ignored.contains(packageName) ? null : packageName;
                        resumedAt = time;
                    }
                    if (!locked && foreground != null) activity = className;
                    break;
                case UsageEvents.Event.MOVE_TO_BACKGROUND:
                    if (!Objects.equals(foreground, packageName) || !Objects.equals(activity, className)) break;
                    add(sessions, names, manager, blocked.get(foreground), foreground, resumedAt, time, start);
                    foreground = null;
                    break;
                case UsageEvents.Event.KEYGUARD_SHOWN:
                case UsageEvents.Event.SCREEN_NON_INTERACTIVE:
                case UsageEvents.Event.DEVICE_SHUTDOWN:
                case UsageEvents.Event.DEVICE_STARTUP:
                    locked = true;
                    add(sessions, names, manager, blocked.get(foreground), foreground, resumedAt, time, start);
                    foreground = null;
                    break;
                default:
                    break;
            }
        }
        add(sessions, names, manager, blocked.get(foreground), foreground, resumedAt, end, start);
        return new JSONObject().put("status", "ready").put("sessions", sessions)
                .put("exclusions", activeExclusions(windows))
                .put("unlocks", Build.VERSION.SDK_INT >= 28 ? unlocks : JSONObject.NULL).toString();
    }

    private static void add(JSONArray sessions, Map<String, String> names, PackageManager manager,
                            List<JSONObject> blocked, String app, long from, long until, long dayStart) throws JSONException {
        from = Math.max(from, dayStart);
        if (app == null || until <= from) return;
        if (blocked != null) {
            for (JSONObject window : blocked) {
                long start = window.getLong("start");
                long end = window.optLong("end", Long.MAX_VALUE);
                if (end <= from) continue;
                if (start >= until) break;
                append(sessions, names, manager, app, from, Math.min(until, start));
                from = Math.max(from, end);
                if (from >= until) return;
            }
        }
        append(sessions, names, manager, app, from, until);
    }

    private static void append(JSONArray sessions, Map<String, String> names, PackageManager manager,
                               String app, long from, long until) throws JSONException {
        if (until <= from) return;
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
