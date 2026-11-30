package app.yike.focus;

import android.Manifest;
import android.app.AlertDialog;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothManager;
import android.bluetooth.BluetoothServerSocket;
import android.bluetooth.BluetoothSocket;
import android.content.Context;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import java.io.Closeable;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

final class BluetoothBackup {
    static final int PERMISSION = 33;
    private static final UUID SERVICE = UUID.fromString("e1f2681c-bbe8-4819-882b-840940451fe0");
    private static final int MAGIC = 0x59494b31;
    private final MainActivity activity;
    private final SharedPreferences preferences;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private Listener listener;
    private boolean english;

    BluetoothBackup(MainActivity activity) {
        this.activity = activity;
        this.preferences = activity.getSharedPreferences("bluetooth-sync", Context.MODE_PRIVATE);
    }

    String peer() {
        return preferences.getString("name", "");
    }

    void choosePeer(boolean english) {
        this.english = english;
        if (!hasPermission()) {
            activity.requestPermissions(new String[] { Manifest.permission.BLUETOOTH_CONNECT }, PERMISSION);
            return;
        }
        showDevices();
    }

    void onPermissionResult(boolean granted) {
        if (granted) showDevices();
        else activity.bluetoothStatus("permission", "");
    }

    private boolean hasPermission() {
        return Build.VERSION.SDK_INT < 31 || activity.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT)
            == PackageManager.PERMISSION_GRANTED;
    }

    private BluetoothAdapter adapter() {
        BluetoothManager manager = activity.getSystemService(BluetoothManager.class);
        return manager == null ? null : manager.getAdapter();
    }

    private void showDevices() {
        BluetoothAdapter adapter = adapter();
        if (adapter == null || !adapter.isEnabled()) {
            activity.bluetoothStatus("unavailable", "");
            return;
        }
        List<BluetoothDevice> devices;
        try {
            devices = new ArrayList<>(adapter.getBondedDevices());
        } catch (SecurityException denied) {
            activity.bluetoothStatus("permission", "");
            return;
        }
        if (devices.isEmpty()) {
            activity.bluetoothStatus("noPeer", "");
            return;
        }
        String[] names = new String[devices.size()];
        for (int i = 0; i < devices.size(); i++) {
            BluetoothDevice device = devices.get(i);
            String name = device.getName();
            names[i] = name == null || name.isEmpty() ? device.getAddress() : name;
        }
        AlertDialog.Builder chooser = new AlertDialog.Builder(activity)
            .setTitle(english ? "Allow your paired computer" : "选择要授权的电脑")
            .setItems(names, (dialog, index) -> {
                stop();
                preferences.edit().putString("address", devices.get(index).getAddress())
                    .putString("name", names[index]).apply();
                start();
            })
            .setNegativeButton(english ? "Cancel" : "取消", null);
        if (!peer().isEmpty()) {
            chooser.setNeutralButton(english ? "Revoke access" : "取消授权", (dialog, which) -> {
                stop();
                preferences.edit().remove("address").remove("name").apply();
                activity.bluetoothStatus("phone", "");
            });
        }
        chooser.show();
    }

    void start() {
        String address = preferences.getString("address", "");
        if (listener != null || address.isEmpty() || !hasPermission()) return;
        BluetoothAdapter adapter = adapter();
        if (adapter == null || !adapter.isEnabled()) {
            activity.bluetoothStatus("unavailable", "");
            return;
        }
        listener = new Listener(adapter, address);
        new Thread(listener, "yike-bluetooth-sync").start();
    }

    void stop() {
        Listener current = listener;
        listener = null;
        if (current != null) current.close();
    }

    private static void closeQuietly(Closeable resource) {
        try {
            if (resource != null) resource.close();
        } catch (IOException ignored) {}
    }

    private final class Listener implements Runnable {
        private final BluetoothAdapter adapter;
        private final String address;
        private volatile boolean closed;
        private BluetoothServerSocket server;
        private BluetoothSocket connection;

        Listener(BluetoothAdapter adapter, String address) {
            this.adapter = adapter;
            this.address = address;
        }

        @Override
        public void run() {
            try (BluetoothServerSocket socket = adapter.listenUsingRfcommWithServiceRecord("Yike Focus", SERVICE)) {
                synchronized (this) {
                    if (closed) return;
                    server = socket;
                }
                activity.runOnUiThread(() -> {
                    if (listener == this) activity.bluetoothStatus("ready", peer());
                });
                while (!closed) {
                    try (BluetoothSocket candidate = socket.accept()) {
                        BluetoothDevice device = candidate.getRemoteDevice();
                        if (!address.equals(device.getAddress()) || device.getBondState() != BluetoothDevice.BOND_BONDED) continue;
                        synchronized (this) {
                            if (closed) return;
                            connection = candidate;
                        }
                        transfer(candidate);
                    }
                }
            } catch (IOException | SecurityException unavailable) {
                activity.runOnUiThread(() -> {
                    if (listener != this) return;
                    listener = null;
                    activity.bluetoothStatus("unavailable", "");
                });
            }
        }

        private void transfer(BluetoothSocket socket) {
            Runnable timeout = () -> closeQuietly(socket);
            handler.postDelayed(timeout, 90_000);
            try {
                DataInputStream in = new DataInputStream(socket.getInputStream());
                DataOutputStream out = new DataOutputStream(socket.getOutputStream());
                if (in.readInt() != MAGIC) return;
                int length = in.readInt();
                if (length <= 0 || length > BackupProvider.MAX_BYTES) return;
                byte[] bytes = new byte[length];
                in.readFully(bytes);
                if (closed) return;
                byte[] reply = activity.exchangeBluetoothBackup(new String(bytes, StandardCharsets.UTF_8), () -> closed)
                    .getBytes(StandardCharsets.UTF_8);
                int size = reply.length <= BackupProvider.MAX_BYTES ? reply.length : 0;
                out.writeInt(MAGIC);
                out.writeInt(size);
                if (size > 0) out.write(reply);
                out.flush();
                if (size > 0) in.readInt();
            } catch (IOException disconnected) {
                // A later transfer can retry without duplicating merged items.
            } finally {
                handler.removeCallbacks(timeout);
                synchronized (this) { connection = null; }
            }
        }

        synchronized void close() {
            closed = true;
            closeQuietly(connection);
            closeQuietly(server);
        }
    }
}
