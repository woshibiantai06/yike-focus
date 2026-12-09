package app.yike.focus;

import android.app.Activity;
import android.Manifest;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageManager;
import android.content.ActivityNotFoundException;
import android.content.ClipData;
import android.content.Intent;
import android.graphics.Color;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.Gravity;
import android.view.ViewGroup;
import android.view.ViewParent;
import android.webkit.WebResourceRequest;
import android.webkit.JavascriptInterface;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.TextView;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.function.BooleanSupplier;
import org.json.JSONException;
import org.json.JSONObject;
import org.json.JSONTokener;

public final class MainActivity extends Activity {
    private static final String APP_ORIGIN = "https://appassets.androidplatform.net/yike/";
    private WebView webView;
    private BluetoothBackup bluetooth;
    private static final int NOTIFICATION_PERMISSION = 20;
    private static final int CREATE_BACKUP = 31;
    private static final int OPEN_BACKUP = 32;
    private String pendingBackupName;
    private boolean backupInProgress;
    private boolean pageReady;
    private String pendingBackupReply;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        if (savedInstanceState != null) pendingBackupName = savedInstanceState.getString("pending-backup");
        try {
            String page = readPage();
            bluetooth = new BluetoothBackup(this);
            webView = new WebView(this);
            webView.setBackgroundColor(Color.rgb(234, 243, 236));
            WebView.setWebContentsDebuggingEnabled((getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0);

            WebSettings settings = webView.getSettings();
            settings.setJavaScriptEnabled(true);
            settings.setDomStorageEnabled(true);
            settings.setAllowFileAccess(false);
            settings.setAllowContentAccess(false);
            settings.setBlockNetworkLoads(true);
            settings.setMediaPlaybackRequiresUserGesture(false);
            settings.setUseWideViewPort(true);
            webView.setWebViewClient(new OfflineClient());
            webView.addJavascriptInterface(new TimerBridge(), "YikeAndroid");
            setContentView(webView);
            webView.loadDataWithBaseURL(APP_ORIGIN, page, "text/html", "UTF-8", null);
        } catch (IOException exception) {
            TextView message = new TextView(this);
            message.setText(R.string.offline_page_error);
            message.setGravity(Gravity.CENTER);
            setContentView(message);
        }
    }

    private final class TimerBridge {
        @JavascriptInterface
        public String deviceUsage(long start, long end) {
            return DeviceUsage.day(MainActivity.this, start, end);
        }

        @JavascriptInterface
        public String activityExclusions() {
            return DeviceUsage.exclusionStatus(MainActivity.this);
        }

        @JavascriptInterface
        public String setActivityExclusion(String app, String name, boolean excluded) {
            return DeviceUsage.setExclusion(MainActivity.this, app, name, excluded);
        }

        @JavascriptInterface
        public String activityDeviceKind() {
            return getApplicationContext().getResources().getConfiguration().smallestScreenWidthDp >= 600
                ? "tablet" : "phone";
        }

        @JavascriptInterface
        public void openUsageAccess() {
            runOnUiThread(() -> {
                try {
                    startActivity(new Intent(android.provider.Settings.ACTION_USAGE_ACCESS_SETTINGS));
                } catch (android.content.ActivityNotFoundException ignored) {
                    startActivity(new Intent(android.provider.Settings.ACTION_SETTINGS));
                }
            });
        }

        @JavascriptInterface
        public void exportBackup(String json, String name, boolean share) {
            runOnUiThread(() -> prepareBackup(json, name, share));
        }

        @JavascriptInterface
        public void chooseBackup() {
            runOnUiThread(() -> {
                if (backupInProgress) return;
                backupInProgress = true;
                Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE).setType("*/*");
                launchBackupPicker(picker, OPEN_BACKUP);
            });
        }

        @JavascriptInterface
        public void chooseBluetoothPeer(boolean english) {
            runOnUiThread(() -> bluetooth.choosePeer(english));
        }

        @JavascriptInterface
        public String bluetoothPeer() {
            return bluetooth.peer();
        }

        @JavascriptInterface
        public boolean isAppVisible() {
            return TimerAlerts.isAppVisible();
        }

        @JavascriptInterface
        public void updateTimer(String json) {
            runOnUiThread(() -> {
                try {
                    TimerAlerts.update(MainActivity.this, new JSONObject(json));
                } catch (JSONException ignored) {
                    // Leave the existing timer intact if a message is incomplete.
                }
            });
        }

        @JavascriptInterface
        public void requestNotifications() {
            runOnUiThread(() -> {
                if (Build.VERSION.SDK_INT < 33 || checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED) return;
                if (isFinishing() || TimerAlerts.preferences(MainActivity.this).getBoolean("permission-requested", false)) return;
                TimerAlerts.preferences(MainActivity.this).edit().putBoolean("permission-requested", true).apply();
                requestPermissions(new String[] { Manifest.permission.POST_NOTIFICATIONS }, NOTIFICATION_PERMISSION);
            });
        }

        @JavascriptInterface
        public void ringBreak(String id, long until, boolean sound, boolean english) {
            runOnUiThread(() -> TimerAlerts.ring(MainActivity.this, id, until, sound, english, false));
        }

        @JavascriptInterface
        public void ringFocus(String id, long until, boolean sound, boolean english) {
            runOnUiThread(() -> TimerAlerts.ring(MainActivity.this, id, until, sound, english, true));
        }

        @JavascriptInterface
        public void chimeFocus(String id, long dueAt) {
            runOnUiThread(() -> TimerAlerts.chime(MainActivity.this, id, dueAt));
        }

        @JavascriptInterface
        public String timerControls(long after) {
            android.content.SharedPreferences saved = TimerAlerts.preferences(MainActivity.this);
            return saved.getLong("control-seq", 0) > after ? saved.getString("controls", "") : "";
        }

        @JavascriptInterface
        public String dismissedAlarm() {
            return TimerAlerts.preferences(MainActivity.this).getString("dismissed", "");
        }

        @JavascriptInterface
        public void dismissAlarm(String id) {
            runOnUiThread(() -> TimerAlerts.dismiss(MainActivity.this, id));
        }

    }

    @Override
    public void onRequestPermissionsResult(int requestCode, String[] permissions, int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == NOTIFICATION_PERMISSION && webView != null) {
            webView.evaluateJavascript("typeof syncNativeTimer === 'function' && syncNativeTimer()", null);
        }
        if (requestCode == BluetoothBackup.PERMISSION && bluetooth != null) {
            bluetooth.onPermissionResult(grantResults.length > 0 && grantResults[0] == PackageManager.PERMISSION_GRANTED);
        }
    }

    private final class OfflineClient extends WebViewClient {
        @Override
        public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
            return true;
        }

        @Override
        public void onPageFinished(WebView view, String url) {
            pageReady = true;
            if (pendingBackupReply != null) {
                view.evaluateJavascript(pendingBackupReply, null);
                pendingBackupReply = null;
            }
            if (TimerAlerts.isAppVisible() && bluetooth != null) bluetooth.start();
        }
    }

    private void prepareBackup(String json, String name, boolean share) {
        if (backupInProgress) return;
        backupInProgress = true;
        new Thread(() -> {
            try {
                byte[] bytes = json.getBytes(StandardCharsets.UTF_8);
                if (bytes.length > BackupProvider.MAX_BYTES) {
                    replyBackup("large", null);
                    return;
                }
                File file = BackupProvider.file(this, name);
                File directory = file.getParentFile();
                if (!directory.isDirectory() && !directory.mkdirs()) throw new IOException("Backup folder unavailable");
                File[] files = directory.listFiles();
                if (files != null) {
                    long cutoff = System.currentTimeMillis() - 2 * 24 * 60 * 60 * 1000L;
                    for (File old : files) if (old.lastModified() < cutoff) old.delete();
                }
                Files.write(file.toPath(), bytes);
                runOnUiThread(() -> {
                    if (isDestroyed() || isFinishing()) return;
                    if (share) {
                        Uri uri = BackupProvider.uri(this, file);
                        Intent send = new Intent(Intent.ACTION_SEND).setType("application/octet-stream")
                            .putExtra(Intent.EXTRA_STREAM, uri)
                            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                        send.setClipData(ClipData.newRawUri(file.getName(), uri));
                        try {
                            startActivity(Intent.createChooser(send, null));
                            backupInProgress = false;
                        } catch (ActivityNotFoundException error) {
                            replyBackup("error", null);
                        }
                    } else {
                        pendingBackupName = name;
                        Intent picker = new Intent(Intent.ACTION_CREATE_DOCUMENT)
                            .addCategory(Intent.CATEGORY_OPENABLE).setType(BackupProvider.TYPE)
                            .putExtra(Intent.EXTRA_TITLE, name);
                        launchBackupPicker(picker, CREATE_BACKUP);
                    }
                });
            } catch (IOException | IllegalArgumentException error) {
                replyBackup("error", null);
            }
        }, "yike-export-backup").start();
    }

    private void launchBackupPicker(Intent picker, int request) {
        try {
            startActivityForResult(picker, request);
        } catch (ActivityNotFoundException error) {
            pendingBackupName = null;
            replyBackup("error", null);
        }
    }

    @Override
    protected void onSaveInstanceState(Bundle state) {
        super.onSaveInstanceState(state);
        state.putString("pending-backup", pendingBackupName);
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != CREATE_BACKUP && requestCode != OPEN_BACKUP) return;
        String name = pendingBackupName;
        pendingBackupName = null;
        if (resultCode != RESULT_OK || data == null || data.getData() == null) {
            backupInProgress = false;
            return;
        }
        backupInProgress = true;
        Uri uri = data.getData();
        new Thread(() -> {
            try {
                if (requestCode == CREATE_BACKUP) {
                    try (OutputStream out = getContentResolver().openOutputStream(uri, "wt")) {
                        if (out == null) throw new IOException("No output stream");
                        Files.copy(BackupProvider.file(this, name).toPath(), out);
                    }
                    replyBackup("saved", null);
                } else {
                    try (InputStream in = getContentResolver().openInputStream(uri)) {
                        if (in == null) throw new IOException("No input stream");
                        ByteArrayOutputStream buffer = new ByteArrayOutputStream();
                        byte[] block = new byte[8192];
                        for (int read; (read = in.read(block)) != -1;) {
                            if (buffer.size() + read > BackupProvider.MAX_BYTES) {
                                replyBackup("large", null);
                                return;
                            }
                            buffer.write(block, 0, read);
                        }
                        replyBackup("import", new String(buffer.toByteArray(), StandardCharsets.UTF_8));
                    }
                }
            } catch (IOException | IllegalArgumentException | SecurityException error) {
                replyBackup("error", null);
            }
        }, "yike-backup-document").start();
    }

    private void replyBackup(String operation, String text) {
        runOnUiThread(() -> {
            backupInProgress = false;
            if (webView == null || isDestroyed()) return;
            String reply = "typeof onNativeBackup === 'function' && onNativeBackup("
                + JSONObject.quote(operation) + "," + (text == null ? "null" : JSONObject.quote(text)) + ")";
            if (pageReady) webView.evaluateJavascript(reply, null);
            else pendingBackupReply = reply;
        });
    }

    void bluetoothStatus(String operation, String peer) {
        if (pageReady && webView != null && !isDestroyed()) {
            webView.evaluateJavascript("typeof updateBluetoothNote === 'function' && updateBluetoothNote("
                + JSONObject.quote(operation) + "," + JSONObject.quote(peer) + ")", null);
        }
    }

    String exchangeBluetoothBackup(String text, BooleanSupplier stopped) {
        CompletableFuture<String> reply = new CompletableFuture<>();
        runOnUiThread(() -> {
            if (stopped.getAsBoolean() || !pageReady || webView == null || !TimerAlerts.isAppVisible()) {
                reply.complete("");
                return;
            }
            webView.evaluateJavascript("typeof onNativeBluetoothSync === 'function' && onNativeBluetoothSync("
                + JSONObject.quote(text) + ")", encoded -> {
                    try {
                        Object result = new JSONTokener(encoded == null ? "null" : encoded).nextValue();
                        reply.complete(result instanceof String ? (String) result : "");
                    } catch (JSONException invalid) {
                        reply.complete("");
                    }
                });
        });
        try {
            return reply.get(18, TimeUnit.SECONDS);
        } catch (InterruptedException interrupted) {
            Thread.currentThread().interrupt();
            return "";
        } catch (ExecutionException | TimeoutException unavailable) {
            return "";
        }
    }

    private String readPage() throws IOException {
        try (InputStream page = getAssets().open("index.html");
             ByteArrayOutputStream contents = new ByteArrayOutputStream()) {
            byte[] buffer = new byte[8192];
            int count;
            while ((count = page.read(buffer)) != -1) {
                contents.write(buffer, 0, count);
            }
            return new String(contents.toByteArray(), StandardCharsets.UTF_8);
        }
    }

    @Override
    protected void onPause() {
        if (bluetooth != null) bluetooth.stop();
        if (webView != null) webView.onPause();
        TimerAlerts.setAppVisible(false);
        super.onPause();
    }

    @Override
    protected void onResume() {
        super.onResume();
        TimerAlerts.setAppVisible(true);
        if (webView != null) {
            webView.onResume();
            webView.evaluateJavascript("if (typeof refresh === 'function') refresh();"
                    + " if (typeof refreshUsage === 'function' && typeof view !== 'undefined' && view === 'usage') refreshUsage();", null);
        }
        if (pageReady && bluetooth != null) bluetooth.start();
    }

    @Override
    @SuppressWarnings("deprecation")
    public void onBackPressed() {
        if (webView == null) {
            super.onBackPressed();
            return;
        }
        webView.evaluateJavascript("typeof handleAppBack === 'function' && handleAppBack()", handled -> {
            if (!"true".equals(handled)) super.onBackPressed();
        });
    }

    @Override
    protected void onDestroy() {
        if (webView != null) {
            ViewParent parent = webView.getParent();
            if (parent instanceof ViewGroup) ((ViewGroup) parent).removeView(webView);
            webView.destroy();
            webView = null;
        }
        super.onDestroy();
    }
}
