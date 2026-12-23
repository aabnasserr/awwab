// Draws the Awwab mark and writes every icon the apps need:
//   swift scripts/make_icons.swift
// assets/Awwab.icns, assets/logo.svg, assets/logo.png and windows/Awwab/Assets/app.ico
import AppKit

/// The mark in a 100×100 box, y down: a mihrab drawn as one line that leaves and comes back to its point.
/// The same path is in Sources/Awwab/DesignSystem.swift (AppMark) for the menu bar.
let markSVG = "M22 86V48C22 33 32 21 50 12C68 21 78 33 78 48V60C78 76 68 86 54 86C44 86 36.5 78 36.5 68C36.5 58.5 43 52 52 52"
func markPath() -> CGPath {
    let p = CGMutablePath()
    p.move(to: .init(x: 22, y: 86)); p.addLine(to: .init(x: 22, y: 48))
    p.addCurve(to: .init(x: 50, y: 12), control1: .init(x: 22, y: 33), control2: .init(x: 32, y: 21))
    p.addCurve(to: .init(x: 78, y: 48), control1: .init(x: 68, y: 21), control2: .init(x: 78, y: 33))
    p.addLine(to: .init(x: 78, y: 60))
    p.addCurve(to: .init(x: 54, y: 86), control1: .init(x: 78, y: 76), control2: .init(x: 68, y: 86))
    p.addCurve(to: .init(x: 36.5, y: 68), control1: .init(x: 44, y: 86), control2: .init(x: 36.5, y: 78))
    p.addCurve(to: .init(x: 52, y: 52), control1: .init(x: 36.5, y: 58.5), control2: .init(x: 43, y: 52))
    return p
}
let top: UInt32 = 0x23967A, bottom: UInt32 = 0x0A4A47, gold: UInt32 = 0xF6CF6B
func rgb(_ h: UInt32) -> CGColor {
    CGColor(srgbRed: CGFloat(h >> 16 & 255) / 255, green: CGFloat(h >> 8 & 255) / 255, blue: CGFloat(h & 255) / 255, alpha: 1)
}

/// `inset`: the empty margin around the tile, as a share of the icon (macOS wants about 10%, Windows none).
func png(_ size: Int, inset: CGFloat) -> Data {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8, samplesPerPixel: 4,
                               hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    let c = NSGraphicsContext(bitmapImageRep: rep)!.cgContext
    let s = CGFloat(size), m = s * inset, side = s - 2 * m
    c.translateBy(x: 0, y: s); c.scaleBy(x: 1, y: -1)
    c.addPath(NSBezierPath(roundedRect: .init(x: m, y: m, width: side, height: side), xRadius: side * 0.2257, yRadius: side * 0.2257).cgPath)
    c.clip()
    let g = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!, colors: [rgb(top), rgb(bottom)] as CFArray, locations: nil)!
    c.drawLinearGradient(g, start: .init(x: 0, y: m), end: .init(x: 0, y: s - m), options: [])
    // Small sizes get a bigger, heavier mark so it stays readable.
    let small = size <= 32
    let box = side * (small ? 0.88 : 0.74)
    c.translateBy(x: s / 2 - box / 2, y: s / 2 - box * 0.49); c.scaleBy(x: box / 100, y: box / 100)
    c.setStrokeColor(.white); c.setLineWidth(small ? 9.5 : 8); c.setLineCap(.round); c.setLineJoin(.round)
    c.addPath(markPath()); c.strokePath()
    let r: CGFloat = small ? 6.5 : 6
    c.setFillColor(rgb(gold)); c.fillEllipse(in: .init(x: 57 - r, y: 68 - r, width: 2 * r, height: 2 * r))
    return rep.representation(using: .png, properties: [:])!
}

let fm = FileManager.default
let set = fm.temporaryDirectory.appendingPathComponent("Awwab.iconset")
try? fm.removeItem(at: set)
try fm.createDirectory(at: set, withIntermediateDirectories: true)
for s in [16, 32, 128, 256, 512] {
    try png(s, inset: 0.0977).write(to: set.appendingPathComponent("icon_\(s)x\(s).png"))
    try png(s * 2, inset: 0.0977).write(to: set.appendingPathComponent("icon_\(s)x\(s)@2x.png"))
}
let iconutil = try Process.run(URL(fileURLWithPath: "/usr/bin/iconutil"), arguments: ["-c", "icns", set.path, "-o", "assets/Awwab.icns"])
iconutil.waitUntilExit()
try png(512, inset: 0).write(to: URL(fileURLWithPath: "assets/logo.png"))

// A .ico is a small directory followed by the PNGs.
let sizes = [16, 20, 24, 32, 40, 48, 64, 256]
let images = sizes.map { png($0, inset: 0) }
var ico = Data([0, 0, 1, 0, UInt8(sizes.count), 0])
var offset = UInt32(6 + 16 * sizes.count)
for (s, d) in zip(sizes, images) {
    ico.append(contentsOf: [UInt8(s & 255), UInt8(s & 255), 0, 0, 1, 0, 32, 0])
    for v in [UInt32(d.count), offset] { withUnsafeBytes(of: v.littleEndian) { ico.append(contentsOf: $0) } }
    offset += UInt32(d.count)
}
images.forEach { ico.append($0) }
try ico.write(to: URL(fileURLWithPath: "windows/Awwab/Assets/app.ico"))

try """
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><defs><linearGradient id="g" x2="0" y2="1"><stop stop-color="#23967A"/><stop offset="1" stop-color="#0A4A47"/></linearGradient></defs><rect width="100" height="100" rx="22.57" fill="url(#g)"/><g transform="translate(13 13.74) scale(.74)" fill="none" stroke="#fff" stroke-width="8" stroke-linecap="round" stroke-linejoin="round"><path d="\(markSVG)"/><circle cx="57" cy="68" r="6" fill="#F6CF6B" stroke="none"/></g></svg>

""".write(toFile: "assets/logo.svg", atomically: true, encoding: .utf8)
print("icons written")
