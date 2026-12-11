package app.yike.focus;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.media.AudioAttributes;
import android.os.Build;
import android.provider.Settings;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.time.DateTimeException;
import java.time.Instant;
import java.time.LocalDate;
import java.time.LocalTime;
import java.time.ZoneId;
import java.util.ArrayList;
import java.util.List;

public final class ClockAlarms extends BroadcastReceiver {
    private static final String DUE = "app.yike.focus.CLOCK_ALARM_DUE";
    private static final String CHANNEL = "clock-alarms";
    private static final int NOTIFICATION = 103;
    private static final int FLAGS = PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT;

    private static SharedPreferences preferences(Context context) {
        return context.getSharedPreferences(CHANNEL, Context.MODE_PRIVATE);
    }

    private static boolean canScheduleExactly(AlarmManager manager) {
        return Build.VERSION.SDK_INT < 31 || manager.canScheduleExactAlarms();
    }

    static String status(Context context) {
        if (!context.getSystemService(NotificationManager.class).areNotificationsEnabled()) return "permission";
        return canScheduleExactly(context.getSystemService(AlarmManager.class)) ? "exact" : "inexact";
    }

    static void update(Context context, String json) {
        try {
            JSONObject data = new JSONObject(json);
            if (data.optJSONArray("alarms") == null) return;
            preferences(context).edit().putString("alarms", json).apply();
            schedule(context, data, System.currentTimeMillis());
        } catch (JSONException ignored) {}
    }

    private static long nextTime(JSONObject alarm, long after) {
        int days = alarm.optInt("days") & 127;
        if (days == 0) {
            long at = alarm.optLong("at");
            return at > after ? at : Long.MAX_VALUE;
        }
        try {
            LocalTime time = LocalTime.parse(alarm.getString("time"));
            ZoneId zone = ZoneId.systemDefault();
            LocalDate first = Instant.ofEpochMilli(after).atZone(zone).toLocalDate();
            for (int offset = 0; offset <= 7; offset++) {
                LocalDate day = first.plusDays(offset);
                if ((days & (1 << (day.getDayOfWeek().getValue() % 7))) == 0) continue;
                long at = day.atTime(time).atZone(zone).toInstant().toEpochMilli();
                if (at > after) return at;
            }
        } catch (DateTimeException | JSONException ignored) {}
        return Long.MAX_VALUE;
    }

    private static PendingIntent openApp(Context context) {
        Intent open = new Intent(context, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        return PendingIntent.getActivity(context, NOTIFICATION, open, FLAGS);
    }

    private static void schedule(Context context, JSONObject data, long now) throws JSONException {
        JSONArray alarms = data.getJSONArray("alarms");
        long next = Long.MAX_VALUE;
        for (int i = 0; i < alarms.length(); i++) next = Math.min(next, nextTime(alarms.getJSONObject(i), now));
        AlarmManager manager = context.getSystemService(AlarmManager.class);
        Intent intent = new Intent(context, ClockAlarms.class).setAction(DUE).putExtra("at", next);
        PendingIntent operation = PendingIntent.getBroadcast(context, NOTIFICATION, intent, FLAGS);
        preferences(context).edit().putLong("due", next).apply();
        if (next == Long.MAX_VALUE) {
            manager.cancel(operation);
            return;
        }
        try {
            if (canScheduleExactly(manager)) {
                manager.setAlarmClock(new AlarmManager.AlarmClockInfo(next, openApp(context)), operation);
                return;
            }
        } catch (SecurityException ignored) {}
        manager.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, next, operation);
    }

    @Override
    public void onReceive(Context context, Intent intent) {
        try {
            SharedPreferences saved = preferences(context);
            JSONObject data = new JSONObject(saved.getString("alarms", "{\"alarms\":[]}"));
            long now = System.currentTimeMillis();
            if (DUE.equals(intent.getAction())) {
                long at = intent.getLongExtra("at", Long.MAX_VALUE);
                if (at != saved.getLong("due", Long.MAX_VALUE)) return;
                if (at <= now) showDue(context, data, at);
            }
            schedule(context, data, now);
        } catch (JSONException ignored) {}
    }

    private static void showDue(Context context, JSONObject data, long at) throws JSONException {
        boolean english = data.optBoolean("english");
        List<String> names = new ArrayList<>();
        JSONArray alarms = data.getJSONArray("alarms");
        for (int i = 0; i < alarms.length(); i++) {
            JSONObject alarm = alarms.getJSONObject(i);
            if (nextTime(alarm, at - 1) == at) names.add(alarm.optString("name", english ? "Alarm" : "闹钟"));
        }
        NotificationManager manager = context.getSystemService(NotificationManager.class);
        if (names.isEmpty() || !manager.areNotificationsEnabled()) return;
        NotificationChannel channel = new NotificationChannel(CHANNEL, english ? "Alarms" : "闹钟", NotificationManager.IMPORTANCE_HIGH);
        channel.setSound(Settings.System.DEFAULT_ALARM_ALERT_URI,
            new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).build());
        channel.enableVibration(true);
        manager.createNotificationChannel(channel);
        manager.notify(NOTIFICATION, new Notification.Builder(context, CHANNEL)
            .setSmallIcon(R.drawable.ic_timer_status)
            .setContentTitle(String.join(" · ", names))
            .setContentText(english ? "Alarm time" : "闹钟响了")
            .setCategory(Notification.CATEGORY_ALARM)
            .setContentIntent(openApp(context))
            .setAutoCancel(true)
            .build());
    }
}
