import Foundation
import UserNotifications

@MainActor
final class TimerReminders {
    private struct Reminder: Equatable {
        let id: String
        let due: Double
        let title: String
        let sound: Bool
    }

    private let center = UNUserNotificationCenter.current()
    private let reminderIDs = ["yike.current-timer", "yike.automatic-break"]
    private var reminders: [Reminder]?
    private var askedThisLaunch = false

    func requestAccess() {
        guard !askedThisLaunch else { return }
        askedThisLaunch = true
        center.requestAuthorization(options: [.alert, .sound]) { [weak self] granted, _ in
            guard granted else { return }
            Task { @MainActor in self?.schedule() }
        }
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
