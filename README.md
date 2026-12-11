# 一刻 · Yike Focus

无广告、可离线使用的番茄钟，带正向计时、任务备注和专注报告。

An offline, ad-free Pomodoro timer with count-up sessions, task notes, and focus reports.

[下载安装包 · Download](https://github.com/woshibiantai06/yike-focus/releases) · [报告问题 · Report an issue](https://github.com/woshibiantai06/yike-focus/issues)

![一刻电脑版专注界面 · Yike Focus desktop timer](assets/desktop.png)

[English desktop screenshot](assets/desktop-en.png) · [Android screenshot](assets/android-en.png) · [Break alarm screenshot](assets/break-alarm.png)

## 开始使用

| 设备 | 下载后怎么打开 |
| --- | --- |
| Windows | 解压 `Yike-Focus-Windows.zip` 到固定文件夹，打开 `Yike-Focus.exe`。再次打开会回到现有的一刻窗口。需要 Chrome 或 Edge。 |
| 其他电脑 | 将 `Yike-Focus-Desktop.html` 保存到固定位置，用 Chrome 或 Edge 打开。升级时用新版 HTML 替换原文件，继续使用同一个浏览器。 |
| 安卓手机和平板（8.0 及以上） | 下载 `Yike-Focus-Android.apk`，从系统文件管理器打开。平板支持横屏、竖屏和分屏。 |
| iPhone、iPad、Mac | [打开一刻网页 App](https://woshibiantai06.github.io/yike-focus/)。iPhone 和 iPad 用 Safari 加到主屏幕，Mac 可在 Safari 加到程序坞。 |

- Windows 可在「设置」开启「登录 Windows 时打开一刻」。
- Windows 任务栏右下角的一刻图标会显示设备用时记录状态。关闭窗口后仍可从托盘打开一刻，右键选择「退出一刻」可停止后台记录。
- 从侧栏打开「设备用时」，在同一张时间轴里查看专注记录和设备活动。设备列可以收起，时间轴下方的「按应用统计」随所选设备和时段切换，点击应用可看使用明细。安卓授权后也可查看当天解锁次数。Windows 开启记录后统计前台窗口用时，连续 5 分钟无操作后暂停计入。
- 从应用明细确认「从专注扣除」后，一刻会记住该应用，以后同一台设备上它和专注重叠的时段会自动扣除。应用用时照常记录，可在「设备用时」顶部的「减法名单」停止自动扣除。
- 在「备份与迁移」勾选包含设备用时，可以用备份文件或现有蓝牙同步交换最近 7 天的设备活动。点对比页上的应用时段可计入任务，或给该设备上的应用设置自动归类。纸质学习可以补记起止时间。
- 在**设置 → 语言 / Language**中切换简体中文和英文。
- 专注默认 25 分钟、短休息 5 分钟，四轮后长休息 15 分钟。正向计时手动完成，休息默认 10 分钟。
- 点倒计时或休息的数字，可以按分钟和秒设置时长，也可以设定本轮到几点几分。选到已过的钟点时会使用次日的时间。计时中调整会保留已计时间，整轮时长计入完成或提前结束时选中的任务。
- 在侧栏打开「闹钟」，可以设置一次性提醒，或选择每周重复的日期。Windows 从一刻启动器打开后由托盘提醒，安卓和苹果原生版使用系统通知。网页版请保持页面开启。
- 正向计时忘停时，点数字填入实际专注时长，再点「保存并结束」。已经完成的记录可点「改时长」，或在报告里点击该条记录的时长。
- 在设置中选择倒计时结束提示。轻提示可接着正向计时或自动开始休息。持续响铃时，在闹钟上选择继续专注或开始休息。延长的专注与原倒计时合计为一条记录。
- 报告可在柱状图、任务圆环、专注日历和每日时间轴间切换。时间轴按实际时段排布专注，暂停留白，跨午夜分到两天，旧记录标为估算。点日历日期可查看当天记录。
- 默认外观是薄荷色。在任务列表下方的「外观主题」切换全局配色，或选择「随计时变化」。手机上从左侧导航打开任务栏。
- 点计时页上的任务名可以快速换任务。结束后可以核对这一轮的任务与时长，也可以补记、纠正任务。点圆环扇区或标注可以筛选专注记录。
- 在「我的任务」点文件夹图标创建分类。文件夹左侧箭头可折叠，右侧加号可在里面建任务。拖动六点把手可以排序，或把任务拖进和拖出文件夹。
- 点文件夹名称可编辑文件夹，选中具体任务即可为它计时。报告默认逐项显示任务。圆环标签超出显示空间时才合并同文件夹的部分任务，「按任务统计」里的箭头可以展开合并项。
- 两种计时和休息都支持轻点暂停、长按结束。正向专注可以切到休息，休息后可以继续同一轮。安卓版允许通知后，通知栏会用大字显示计时，点通知可回到一刻操作。持续闹钟最多响铃、振动 3 分钟。
- 任务、设置和历史存储在使用它的浏览器或手机里。卸载安卓 App 或清除浏览器数据会丢失本地记录。电脑和手机各自保存。
- **设置 → 备份与迁移**可以导出任务、备注、文件夹和专注记录。在另一台设备点「导入并合并」并选中备份文件。重复导入会保留本机已有项。安卓版也可以直接分享备份文件。
- 苹果原生工程位于 `apple/YikeFocus.xcodeproj`。iPhone 和 iPad 原生真机包需要在 Xcode 选择自己的开发团队签名。苹果原生版支持本地计时通知，系统级设备用时暂未接入。网页 App 的计时、任务和报告可离线使用，手机锁屏提醒以原生版为准。
- **蓝牙同步**为试用功能。先在系统中配对 Android 和电脑。手机在「备份与迁移」里选择「授权电脑同步」，并保持一刻开启。然后在使用 Chrome 的电脑上点「蓝牙同步」，按浏览器提示选择手机。两边会互相补上新增记录。
- 这是公开测试版。锁屏和后台提示音受系统限制。旧的个人预览包和公开包可同时安装，且分别保存记录。

## Getting started

| Device | Open the release download |
| --- | --- |
| Windows | Extract `Yike-Focus-Windows.zip` to a permanent folder and open `Yike-Focus.exe`. Open it again to bring the existing Yike window forward. Requires Chrome or Edge. |
| Other desktop | Save `Yike-Focus-Desktop.html` to a permanent folder and open it in Chrome or Edge. To upgrade, replace the old HTML in place and keep using the same browser. |
| Android phones and tablets (8.0 and later) | Open `Yike-Focus-Android.apk` in your file manager. Tablets support landscape, portrait and split screen. |
| iPhone, iPad and Mac | [Open the Yike web app](https://woshibiantai06.github.io/yike-focus/). In Safari, add it to the Home Screen on iPhone or iPad, or to the Dock on Mac. |

- On Windows, enable **Open Yike when I sign in to Windows** in Settings.
- The Windows tray icon shows device activity recording status. Click it to reopen Yike after closing its window, or right-click and choose **Quit Yike** to stop recording in the background.
- Open **Device activity** in the sidebar to compare focus and app sessions by hour. Each device with activity has a collapsible column. The **By app** list follows the selected device and time range, and each app opens its session details. Android also shows daily unlocks after usage access is granted. Windows records foreground app time when enabled and pauses after five minutes of inactivity.
- Confirm **Subtract from focus** in app activity details to remember the app on that device. Future overlap is deducted from focus while app usage is logged as usual. Use **Automatic focus deductions** in Device activity to turn off a rule.
- Opt in to include the last seven days of device activity in backups and Bluetooth sync. Select an app session to log time to a task or set up auto-assignment for that app on its device. Enter a time range to log offline study.
- Switch between Simplified Chinese and English in **Settings → 语言 / Language**.
- Countdown mode defaults to 25 minutes of focus, a 5-minute break, and a 15-minute break after every four sessions. Count-up sessions end manually and have a 10-minute break by default.
- Tap the countdown or break time to set minutes and seconds or pick a clock time for this session. A clock time that has already passed rolls over to tomorrow. Changes preserve time already counted, and the session goes to the task selected when it ends.
- Open **Alarms** to set a one-time reminder or pick days of the week. The Windows launcher supports tray reminders, and the native Android and Apple apps use system notifications. Keep the web page open for web reminders.
- If you forgot to stop a count-up, tap the timer, enter the actual focus time, and choose **Save and finish**. Tap **Edit time** after a session or tap its duration in Reports to correct a saved entry.
- Choose a focus countdown alert in Settings. A soft chime can keep counting up or start a break automatically. A ringing alarm lets you choose what happens next. Overtime and the planned focus time are logged together.
- Switch between bars, a task donut, a focus calendar, and a daily timeline in Reports. The timeline shows focus blocks by time of day, leaves gaps for pauses, splits sessions at midnight, and labels estimates for older sessions. Tap a calendar date to see its sessions.
- The default theme is Mint. Choose a color or **Follow timer** below the task list. On mobile, open Tasks in the left sidebar.
- Tap the current task to switch tasks, check the task and duration after each session, or correct its task in the history. Tap a donut slice or label to filter the history.
- Use the folder icon in My tasks to create a folder. Collapse it with the arrow or add a task with its plus button. Drag the dotted handles to reorder folders and tasks, or to move a task into or out of a folder.
- Tap a folder name to edit the folder, or select a task to time it. Reports show tasks individually and group only as many tasks from the same folder as the ring chart needs to fit its labels. Expand a group in **By task** to see its items.
- Tasks, settings, and history are stored in the current browser or on the phone. Uninstalling the Android app or clearing browser data removes local records. Desktop and Android store records separately.
- Use **Settings → Backup and transfer** to export tasks, notes, folders, and focus sessions. Choose **Import and merge** on another device. Existing items are preserved, so importing twice does not duplicate them. Android can also share the backup file.
- The native Apple project is in `apple/YikeFocus.xcodeproj`. In Xcode, select your own signing team to install on iPhone or iPad hardware. The Apple app supports local timer notifications. System-wide activity tracking is not included on Apple platforms yet. The web app can run offline after first opening.
- To try Bluetooth sync, pair Android and the computer in system settings. In **Backup and transfer** on Android, allow the paired computer and keep Yike open. Click **Bluetooth sync** in desktop Chrome and select the phone if prompted. Each device receives items it is missing.
- Tap to pause or hold to end a focus session or break. Pausing reveals Resume and End. Early finishes log the time spent. Use Add task on the timer or in Reports to tag a session afterward.
- In count-up mode you can take a break and resume the same focus session afterward. On Android, allow notifications to see the large timer in the notification shade. Tap the notification to return to Yike. Ringing alarms sound and vibrate for up to three minutes.
- This is a public beta. Lock-screen and background alerts depend on device settings. The previous personal preview and public beta can be installed side by side and have separate data.

## 开发 · Build from source

Open `index.html` directly to develop the timer. Android, Windows, the Apple project and the web app share this page.

On a Mac, open `apple/YikeFocus.xcodeproj` and choose an iPhone, an iPad or My Mac in Xcode. The build copies the shared page into the native app. GitHub Actions builds macOS and opens the app on iPhone and iPad simulators.

在 Windows 上构建 Android 包需要 PowerShell、JDK 17 或更高版本、Android SDK Platform 34 和 Build Tools 36.1.0。设置 `JAVA_HOME`，或向脚本传入 `-Jdk`。若 SDK 不在默认位置，可传入 `-Sdk`。

To build on Windows, install PowerShell, JDK 17 or later, Android SDK Platform 34, and Build Tools 36.1.0. Set `JAVA_HOME` or pass `-Jdk`. Pass `-Sdk` for a custom SDK location. Set `YIKE_SIGNING_STORE` and `YIKE_SIGNING_PASSWORD` for your own PKCS#12 keystore with the alias `yike-release`, then run:

```powershell
./android/build-apk.ps1
```

The APK and desktop HTML are written to `release/`. Run `./windows/build-launcher.ps1` afterward to build the Windows ZIP with the same desktop HTML. Attach all three artifacts to the same GitHub Release. Builds signed with a different key require a separate installation from the official package. For a public fork, choose your own app ID.

## 许可 · License

MIT. The embedded Nunito font is licensed under the SIL Open Font License 1.1. Its full license and copyright notice are included in `index.html`.
