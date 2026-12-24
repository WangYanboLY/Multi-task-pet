import AppKit

/// Decides the pet's pose. It breathes faster while conversations run, hops when asked
/// and falls asleep when nothing has been running for a while.
@MainActor
final class PetMotion: ObservableObject {
    @Published private(set) var pose = PetPose()

    var isWorking = false {
        didSet { if isWorking { wake() } }
    }

    private static let interval = 0.1
    private static let ticksUntilSleep = 200
    private static let hop = [1, 3, 4, 4, 3, 1, 0]
    private static let ticksHappy = 12

    private var timer: Timer?
    private var tick = 0
    private var nextBlink = 20
    private var lastAwake = 0
    private var landed = -PetMotion.ticksHappy
    private var jumps: [Int] = []

    init() {
        guard !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion else { return }
        let timer = Timer(timeInterval: Self.interval, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.advance() }
        }
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    deinit { timer?.invalidate() }

    func hop(times: Int = 1) {
        wake()
        guard timer != nil, jumps.isEmpty else { return }
        jumps = Array(repeatElement(Self.hop, count: times).joined())
    }

    private func wake() {
        lastAwake = tick
    }

    private func advance() {
        tick += 1
        var next = PetPose()
        if !jumps.isEmpty {
            next.lift = jumps.removeFirst()
            next.bent = next.lift == 0
            landed = tick
        } else {
            next.asleep = !isWorking && tick - lastAwake > Self.ticksUntilSleep
            let breath = next.asleep ? 14 : (isWorking ? 4 : 8)
            next.bent = (tick / breath) % 2 == 1
            if next.asleep {
                next.dream = (tick / 7) % 4
            } else if tick >= nextBlink {
                next.eyesClosed = true
                if tick > nextBlink { nextBlink = tick + Int.random(in: 25...60) }
            }
        }
        next.happy = tick - landed < Self.ticksHappy
        if next != pose { pose = next }
    }
}
