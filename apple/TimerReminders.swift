import Foundation
import UserNotifications

@MainActor
final class TimerReminders: NSObject, UNUserNotificationCenterDelegate {
    private struct Reminder: Equatable {
        let id: String
        let due: Double
        let title: String
        let sound: Bool
    }

    private let center = UNUserNotificationCenter.current()
    private let reminderIDs = ["yike.current-timer", "yike.automatic-break"]
    private let clockIDsKey = "yike.scheduled-clock-alarms"
    private var reminders: [Reminder]?
    private var clockAlarms: [ClockAlarm] = []
    private var askedThisLaunch = false

    private struct ClockAlarm: Codable, Equatable {
        let id: String
        let name: String
        let time: String
        let days: Int
        let at: Double
    }

    private struct ClockSchedule: Decodable {
        let alarms: [ClockAlarm]
    }

    override init() {
        super.init()
        center.delegate = self
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) {
        completionHandler(notification.request.identifier.hasPrefix("yike.clock.") ? [.banner, .list, .sound] : [])
    }

    func requestAccess() {
        guard !askedThisLaunch else { return }
        askedThisLaunch = true
        center.requestAuthorization(options: [.alert, .sound]) { [weak self] granted, _ in
            guard granted else { return }
            Task { @MainActor in
                self?.schedule()
                self?.scheduleClockAlarms()
            }
        }
    }

    func updateClockAlarms(_ json: String) {
        guard let snapshot = try? JSONDecoder().decode(ClockSchedule.self, from: Data(json.utf8)) else { return }
        clockAlarms = snapshot.alarms
        scheduleClockAlarms()
    }

    private func scheduleClockAlarms() {
        let now = Date().timeIntervalSince1970
        var requests: [UNNotificationRequest] = []
        for alarm in clockAlarms {
            let id = "yike.clock." + alarm.id
            let content = UNMutableNotificationContent()
            content.title = alarm.name
            content.sound = .default
            if alarm.days == 0 {
                let interval = alarm.at / 1_000 - now
                if interval > 0 {
                    let trigger = UNTimeIntervalNotificationTrigger(timeInterval: max(interval, 1), repeats: false)
                    requests.append(UNNotificationRequest(identifier: id, content: content, trigger: trigger))
                }
                continue
            }
            let parts = alarm.time.split(separator: ":").compactMap { Int($0) }
            guard parts.count == 2 else { continue }
            let days = alarm.days == 127 ? [nil] : (0...6).filter { alarm.days & (1 << $0) != 0 }.map { Optional($0 + 1) }
            for weekday in days {
                let date = DateComponents(hour: parts[0], minute: parts[1], second: 0, weekday: weekday)
                let trigger = UNCalendarNotificationTrigger(dateMatching: date, repeats: true)
                let key = id + "." + String(weekday ?? 0)
                requests.append(UNNotificationRequest(identifier: key, content: content, trigger: trigger))
            }
        }
        let nextIDs = Set(requests.map(\.identifier))
        let previousIDs = Set(UserDefaults.standard.stringArray(forKey: clockIDsKey) ?? [])
        center.removePendingNotificationRequests(withIdentifiers: Array(previousIDs.subtracting(nextIDs)))
        for request in requests { center.add(request) }
        UserDefaults.standard.set(Array(nextIDs), forKey: clockIDsKey)
    }

    func update(_ state: [String: Any]) {
        let english = state["english"] as? Bool == true
        let rest = state["rest"] as? Bool == true
        let sound = state["sound"] as? Bool == true
        let breakTitle = english ? "Break over" : "休息结束"
        let focusTitle = english ? "Focus goal reached" : "专注时间到"
        var next: [Reminder] = []
        if state["status"] as? String == "running", state["countdown"] as? Bool == true,
           let end = state["endAt"] as? Double, end.isFinite, end > Date().timeIntervalSince1970 * 1_000 {
            next.append(Reminder(id: reminderIDs[0], due: end, title: rest ? breakTitle : focusTitle, sound: sound))
            if !rest, state["focusAlert"] as? String != "alarm", state["focusAfter"] as? String == "rest",
               let duration = state["nextBreakDuration"] as? Double, duration.isFinite, duration > 0 {
                next.append(Reminder(id: reminderIDs[1], due: end + duration, title: breakTitle, sound: sound))
            }
        }
        guard reminders != next else { return }
        reminders = next
        schedule()
    }

    private func schedule() {
        center.removePendingNotificationRequests(withIdentifiers: reminderIDs)
        for reminder in reminders ?? [] {
            let interval = reminder.due / 1_000 - Date().timeIntervalSince1970
            guard interval > 0 else { continue }
            let content = UNMutableNotificationContent()
            content.title = reminder.title
            if reminder.sound { content.sound = .default }
            let trigger = UNTimeIntervalNotificationTrigger(timeInterval: max(interval, 1), repeats: false)
            center.add(UNNotificationRequest(identifier: reminder.id, content: content, trigger: trigger))
        }
    }
}
