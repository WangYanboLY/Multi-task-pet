import AppKit

// Run with: swift native/GenerateIcon.swift /path/to/AgentPet.iconset [main|gpt|claude]
// The pixel cat stands on a 32 x 32 grid, so its pixels stay sharp at every icon size.

private struct Drawing {
    let rows: [String]
    /// Pixels across the whole icon, and where the drawing starts on them.
    let grid: Int
    let left: Int
    let top: Int
}

private let body = Drawing(rows: """
    ####            ####
    ####            ####
    ######        ######
    ######        ######
    ##oo############oo##
  ####oo############oo####
  ####oooooooooooooooo####
  ##oooooooooooooooooooo##
  ##oooooooooooooooooooo##
####oooo##oooooooo##oooo####
##oooooo##oooooooo##oooooo##
##oooooo##oooooooo##oooooo##
##oooooo##oooooooo##oooooo##
##oopppooooo#oo#ooooopppoo##
##oooooooooo####oooooooooo##
##oooooooooooooooooooooooo##
####oooooooooooooooooooo####
  ####oooooooooooooooo####
  ####oooooooooooooooo####
    ##oo############oo##
  ss##oo############oo##ss
ssss######ssssssss######ssss
  ss######ssssssss######ss
    ssssssssssssssssssss
""".components(separatedBy: "\n"), grid: 32, left: 2, top: 4)

/// Only the face fits into 16 pixels.
private let face = Drawing(rows: """
##..........##
###........###
#oo########oo#
#oooooooooooo#
#oo##oooo##oo#
#oo##oooo##oo#
#oo##oooo##oo#
#oppoo##ooppo#
#oooooooooooo#
.############.
""".components(separatedBy: "\n"), grid: 16, left: 1, top: 3)

private struct Backdrop {
    let color: UInt32
    let shadow: UInt32

    /// One cat for all three; the color behind it says who is calling.
    static let named = [
        "main": Backdrop(color: 0xC8B3F7, shadow: 0x9A82D8),
        "gpt": Backdrop(color: 0x8FD6C0, shadow: 0x5DAE95),
        "claude": Backdrop(color: 0xF2A27E, shadow: 0xCB7350)
    ]
}

private func color(_ hex: UInt32) -> CGColor {
    CGColor(srgbRed: CGFloat(hex >> 16 & 0xFF) / 255, green: CGFloat(hex >> 8 & 0xFF) / 255, blue: CGFloat(hex & 0xFF) / 255, alpha: 1)
}

private func render(_ size: Int, on backdrop: Backdrop) -> Data {
    let context = CGContext(data: nil, width: size, height: size, bitsPerComponent: 8, bytesPerRow: 0,
                            space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let radius = CGFloat(size) * 218 / 1024
    context.addPath(CGPath(roundedRect: CGRect(x: 0, y: 0, width: size, height: size), cornerWidth: radius, cornerHeight: radius, transform: nil))
    context.setFillColor(color(backdrop.color))
    context.fillPath()
    let drawing = size < 32 ? face : body, pixel = size / drawing.grid
    let colors: [Character: UInt32] = ["#": 0x1C1B17, "o": 0xF6F1E3, "p": 0xF6B6D1, "s": backdrop.shadow]
    for (y, row) in drawing.rows.enumerated() {
        for (x, cell) in row.enumerated() {
            guard let hex = colors[cell] else { continue }
            context.setFillColor(color(hex))
            context.fill(CGRect(x: (drawing.left + x) * pixel, y: size - (drawing.top + y + 1) * pixel, width: pixel, height: pixel))
        }
    }
    return NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])!
}

private let arguments = CommandLine.arguments
guard (2...3).contains(arguments.count), let backdrop = Backdrop.named[arguments.count == 3 ? arguments[2] : "main"] else {
    fputs("Usage: GenerateIcon /path/to/AgentPet.iconset [main|gpt|claude]\n", stderr)
    exit(2)
}
private let folder = URL(fileURLWithPath: arguments[1], isDirectory: true)
do {
    try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    for points in [16, 32, 128, 256, 512] {
        try render(points, on: backdrop).write(to: folder.appendingPathComponent("icon_\(points)x\(points).png"))
        try render(points * 2, on: backdrop).write(to: folder.appendingPathComponent("icon_\(points)x\(points)@2x.png"))
    }
} catch {
    fputs("GenerateIcon: \(error)\n", stderr)
    exit(1)
}
