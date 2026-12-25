import AppKit

// Run from the project root in zsh.
// swiftc -parse-as-library native/{AnswerInbox,Claude*,Dashboard,L*,Manual*,P*,SkinLibrary,TaskStore,ThoughtStore,test_task_icons}.swift -o /tmp/test_task_icons && /tmp/test_task_icons
@main
struct TaskIconTests {
    static func main() {
        func check(_ running: Int, _ unread: Int, _ attention: Int, _ fresh: Bool, _ expected: TaskIcon) {
            let actual = TaskIcon.current(running: running, answers: unread, attention: attention, showingNewAnswer: fresh)
            precondition(actual == expected, "Expected \(expected), got \(actual)")
        }
        check(0, 0, 0, false, .quiet)
        check(0, 7, 0, false, .quiet)
        check(1, 7, 0, false, .active)
        check(1, 7, 2, false, .attention)
        check(0, 7, 2, false, .attention)
        check(1, 7, 2, true, .answers)
        check(1, 0, 2, true, .attention)

        let folder = URL(fileURLWithPath: "skins/nai/family", isDirectory: true)
        guard let icons = TaskIcons(folder: folder, bounds: nil) else { fatalError("Missing task icons") }
        for status in [TaskIcon.active, .attention, .answers] {
            let bitmap = icons.animation(for: status)?.representations.first as? NSBitmapImageRep
            let count = bitmap?.value(forProperty: .frameCount) as? Int
            precondition((count ?? 0) > 1, "Missing frames for \(status)")
        }
        precondition(icons.animation(for: .quiet) == nil)
        precondition(icons[.active].tiffRepresentation != icons[.attention].tiffRepresentation)
        print("Task icon tests passed")
    }
}
