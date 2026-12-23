// Draws the app icon. Usage: swift icon.swift <output.iconset>
import AppKit

let output = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)

func color(_ hex: Int) -> NSColor {
    NSColor(srgbRed: CGFloat(hex >> 16 & 255) / 255, green: CGFloat(hex >> 8 & 255) / 255, blue: CGFloat(hex & 255) / 255, alpha: 1)
}

/// Draws on a 1024-point canvas: a box with a zipper down its middle.
func draw() {
    let plate = NSBezierPath(roundedRect: NSRect(x: 100, y: 100, width: 824, height: 824), xRadius: 185, yRadius: 185)
    NSGradient(starting: color(0x2F7FE0), ending: color(0x174E9E))!.draw(in: plate, angle: -90)

    color(0xF4F7FB).setFill()
    NSBezierPath(roundedRect: NSRect(x: 250, y: 250, width: 524, height: 400), xRadius: 36, yRadius: 36).fill()
    color(0xD3DFEE).setFill()
    NSBezierPath(roundedRect: NSRect(x: 220, y: 610, width: 584, height: 140), xRadius: 36, yRadius: 36).fill()

    color(0x174E9E).setFill()
    for row in 0..<7 {
        let x: CGFloat = row % 2 == 0 ? 466 : 514
        NSBezierPath(roundedRect: NSRect(x: x, y: 700 - CGFloat(row) * 44, width: 44, height: 28), xRadius: 6, yRadius: 6).fill()
    }

    color(0xF2A33A).setFill()
    let pull = NSBezierPath(roundedRect: NSRect(x: 462, y: 290, width: 100, height: 136), xRadius: 26, yRadius: 26)
    pull.append(NSBezierPath(roundedRect: NSRect(x: 492, y: 316, width: 40, height: 54), xRadius: 14, yRadius: 14))
    pull.windingRule = .evenOdd
    pull.fill()
}

for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let pixels = points * scale
        let bitmap = NSBitmapImageRep(
            bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4,
            hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
        let transform = NSAffineTransform()
        transform.scale(by: CGFloat(pixels) / 1024)
        transform.concat()
        draw()
        NSGraphicsContext.restoreGraphicsState()
        let name = "icon_\(points)x\(points)\(scale == 2 ? "@2x" : "").png"
        try bitmap.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent(name))
    }
}
