import AppKit
import CoreText
import SwiftUI

/// Text drawn from bitmap fonts, one point per font pixel. Chinese uses the 16 px
/// GB18030 Bitmap font and Latin uses Geneva's 14 px bitmaps; both ship with macOS.
struct PixelText: View {
    private let text: String
    private let glyphs: PixelGlyphs

    init(_ text: String, bold: Bool = false, scale: CGFloat = 1, limit: Int? = nil) {
        self.text = text
        glyphs = PixelGlyphs(text: text, bold: bold, scale: scale, limit: limit)
    }

    var body: some View {
        glyphs
            .fill(style: FillStyle(antialiased: false))
            .accessibilityElement()
            .accessibilityLabel(text)
    }
}

private struct PixelGlyphs: Shape {
    let text: String
    let bold: Bool
    let scale: CGFloat
    let limit: Int?

    func sizeThatFits(_ proposal: ProposedViewSize) -> CGSize {
        let lines = lines(width: proposal.width)
        let width = lines.map { PixelFont.width($0, bold: bold) }.max() ?? 0
        let height = lines.count * PixelFont.lineHeight + max(0, lines.count - 1) * PixelFont.leading
        return CGSize(width: CGFloat(width) * scale, height: CGFloat(height) * scale)
    }

    func path(in rect: CGRect) -> Path {
        var path = Path()
        for (row, line) in lines(width: rect.width).enumerated() {
            var x = 0
            let y = row * (PixelFont.lineHeight + PixelFont.leading)
            for character in line {
                let glyph = PixelFont.glyph(character)
                for run in glyph.runs {
                    path.addRect(CGRect(x: rect.minX + CGFloat(x + run.x) * scale,
                                        y: rect.minY + CGFloat(y + run.y) * scale,
                                        width: CGFloat(run.length + (bold ? 1 : 0)) * scale,
                                        height: scale))
                }
                x += glyph.advance + (bold ? 1 : 0)
            }
        }
        return path
    }

    private func lines(width: CGFloat?) -> [[Character]] {
        let available = width.flatMap { $0.isFinite ? Int(($0 / scale).rounded(.down)) : nil }
        return PixelFont.lines(text, bold: bold, width: available, limit: limit)
    }
}

enum PixelFont {
    struct Glyph {
        struct Run { let x: Int, y: Int, length: Int }
        let runs: [Run]
        let advance: Int
    }

    static let lineHeight = 16
    static let leading = 4

    private static let ascent = 14
    private static let latin = CTFontCreateWithName("Geneva" as CFString, 14, nil)
    private static let chinese = CTFontCreateWithName("GB18030Bitmap" as CFString, 16, nil)
    private static let lock = NSLock()
    private static var cache: [Character: Glyph] = [:]
    private static let notAtLineStart = Set<Character>("，。、；：？！）》」』”’…·,.;:?!)%")
    private static let notAtLineEnd = Set<Character>("（《「『“‘(")

    /// Text fields draw natively, so they get the same fonts as a cascade.
    static let input: Font = {
        let fallback = CTFontCopyFontDescriptor(chinese)
        let descriptor = CTFontDescriptorCreateWithAttributes([
            kCTFontNameAttribute: "Geneva", kCTFontCascadeListAttribute: [fallback]
        ] as CFDictionary)
        return Font(CTFontCreateWithFontDescriptor(descriptor, 14, nil))
    }()

    static func glyph(_ character: Character) -> Glyph {
        lock.lock()
        defer { lock.unlock() }
        if let glyph = cache[character] { return glyph }
        let glyph = rasterize(character)
        cache[character] = glyph
        return glyph
    }

    static func width(_ line: [Character], bold: Bool) -> Int {
        line.reduce(0) { $0 + glyph($1).advance + (bold ? 1 : 0) }
    }

    static func lines(_ text: String, bold: Bool, width: Int?, limit: Int?) -> [[Character]] {
        let available = max(width ?? .max, lineHeight)
        var lines: [[Character]] = []
        for paragraph in text.split(separator: "\n", omittingEmptySubsequences: false) {
            var line: [Character] = []
            var used = 0
            var breakIndex = 0
            for character in paragraph {
                if canBreak(after: line.last, before: character) { breakIndex = line.count }
                let advance = glyph(character).advance + (bold ? 1 : 0)
                if used + advance > available, !line.isEmpty, character != " " {
                    let cut = breakIndex > 0 ? breakIndex : line.count
                    lines.append(Array(line[..<cut]))
                    line = Array(line[cut...])
                    used = Self.width(line, bold: bold)
                    breakIndex = 0
                }
                line.append(character)
                used += advance
            }
            lines.append(line)
        }
        guard let limit, lines.count > limit else { return lines }
        lines = Array(lines[..<limit])
        var last = lines[limit - 1]
        while !last.isEmpty, Self.width(last + "...", bold: bold) > available { last.removeLast() }
        while last.last == " " { last.removeLast() }
        lines[limit - 1] = last + "..."
        return lines
    }

    private static func canBreak(after previous: Character?, before next: Character) -> Bool {
        guard let previous, !notAtLineStart.contains(next), !notAtLineEnd.contains(previous) else { return false }
        return " -/".contains(previous) || isWide(previous) || isWide(next)
    }

    private static func isWide(_ character: Character) -> Bool {
        character.unicodeScalars.first!.value >= 0x2E80
    }

    /// Draws one character without smoothing and keeps its pixels as horizontal runs.
    private static func rasterize(_ character: Character) -> Glyph {
        let scalar = character.unicodeScalars.first!.value
        let font = scalar < 0x250 || (character.isWhitespace && scalar != 0x3000) ? latin : chinese
        // Ideographs sit two pixels above the font's own punctuation and Geneva's capitals.
        let drop = (0x2E80..<0x3000).contains(scalar) || (0x3040..<0xF900).contains(scalar) ? 2 : 0
        // Formatted times contain narrow spaces that neither font has.
        let text = character.isWhitespace && scalar != 0x3000 ? " " : String(character)
        let line = CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: [
            kCTFontAttributeName as NSAttributedString.Key: font,
            kCTForegroundColorAttributeName as NSAttributedString.Key: CGColor(gray: 1, alpha: 1)
        ]))
        let width = 56, height = 40, originX = 12, originY = 12
        var pixels = [UInt8](repeating: 0, count: width * height)
        pixels.withUnsafeMutableBytes { buffer in
            guard let context = CGContext(data: buffer.baseAddress, width: width, height: height,
                                          bitsPerComponent: 8, bytesPerRow: width,
                                          space: CGColorSpaceCreateDeviceGray(),
                                          bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return }
            context.setAllowsAntialiasing(false)
            context.setShouldAntialias(false)
            context.textPosition = CGPoint(x: originX, y: originY)
            CTLineDraw(line, context)
        }
        var runs: [Glyph.Run] = []
        for row in 0..<height {
            var column = 0
            while column < width {
                guard pixels[row * width + column] > 127 else { column += 1; continue }
                let start = column
                while column < width, pixels[row * width + column] > 127 { column += 1 }
                runs.append(Glyph.Run(x: start - originX, y: row + ascent + drop + originY - height, length: column - start))
            }
        }
        let advance = Int(CTLineGetTypographicBounds(line, nil, nil, nil).rounded())
        let inkEnd = runs.map { $0.x + $0.length }.max() ?? 0
        return Glyph(runs: runs, advance: max(advance, inkEnd + 1))
    }
}
