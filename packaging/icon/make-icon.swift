// Draws the Sims 2 CC Saver app icon: a Downloads folder, a CC .package box,
// and a green "put back" badge.
//   swiftc -O make-icon.swift -o make-icon && ./make-icon AppIcon-1024.png
import AppKit

let S: CGFloat = 1024
let out = CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : "AppIcon-1024.png"
let cs = CGColorSpace(name: CGColorSpace.sRGB)!
let ctx = CGContext(data: nil, width: Int(S), height: Int(S), bitsPerComponent: 8, bytesPerRow: 0,
                    space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!

func rgb(_ hex: UInt32, _ a: CGFloat = 1) -> CGColor {
    CGColor(srgbRed: CGFloat((hex >> 16) & 0xff) / 255, green: CGFloat((hex >> 8) & 0xff) / 255,
            blue: CGFloat(hex & 0xff) / 255, alpha: a)
}
func gradient(_ top: UInt32, _ bottom: UInt32) -> CGGradient {
    CGGradient(colorsSpace: cs, colors: [rgb(bottom), rgb(top)] as CFArray, locations: [0, 1])!
}
func fill(_ path: CGPath, _ top: UInt32, _ bottom: UInt32, from y0: CGFloat, to y1: CGFloat) {
    ctx.saveGState(); ctx.addPath(path); ctx.clip()
    ctx.drawLinearGradient(gradient(top, bottom), start: CGPoint(x: 0, y: y0), end: CGPoint(x: 0, y: y1), options: [])
    ctx.restoreGState()
}
func poly(_ pts: [CGPoint]) -> CGPath {
    let p = CGMutablePath(); p.addLines(between: pts); p.closeSubpath(); return p
}

// 1. Rounded-square tile (macOS grid: 824 pt inside a 1024 canvas), soft shadow.
let tileRect = CGRect(x: 100, y: 100, width: 824, height: 824)
let tile = CGPath(roundedRect: tileRect, cornerWidth: 185, cornerHeight: 185, transform: nil)
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: -10), blur: 24, color: rgb(0x000000, 0.30))
ctx.addPath(tile); ctx.setFillColor(rgb(0xEEF4FA)); ctx.fillPath()
ctx.restoreGState()
fill(tile, 0xF7FAFD, 0xD9E6F2, from: 100, to: 924)

// 2. Folder: back panel with tab, then front panel.
let back = CGMutablePath()
back.addRoundedRect(in: CGRect(x: 190, y: 250, width: 644, height: 470), cornerWidth: 40, cornerHeight: 40)
back.addRoundedRect(in: CGRect(x: 190, y: 650, width: 250, height: 110), cornerWidth: 36, cornerHeight: 36)
fill(back, 0x4E8FD6, 0x2F6DB8, from: 250, to: 760)
let front = CGPath(roundedRect: CGRect(x: 190, y: 250, width: 644, height: 400), cornerWidth: 40, cornerHeight: 40, transform: nil)
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: 8), blur: 18, color: rgb(0x0B2E5C, 0.35))
ctx.addPath(front); ctx.setFillColor(rgb(0x6AAEEF)); ctx.fillPath()
ctx.restoreGState()
fill(front, 0x7DBBF4, 0x4A92E0, from: 250, to: 650)
// a light line along the front panel's top edge
ctx.setStrokeColor(rgb(0xFFFFFF, 0.45)); ctx.setLineWidth(6)
ctx.move(to: CGPoint(x: 232, y: 640)); ctx.addLine(to: CGPoint(x: 792, y: 640)); ctx.strokePath()

// 3. The CC .package: a green box sitting in the folder.
let cx: CGFloat = 470, cy: CGFloat = 500, w: CGFloat = 170, h: CGFloat = 190, d: CGFloat = 190
let T = CGPoint(x: cx, y: cy + h), R = CGPoint(x: cx + w, y: cy + h / 2)
let C = CGPoint(x: cx, y: cy),     L = CGPoint(x: cx - w, y: cy + h / 2)
func down(_ p: CGPoint) -> CGPoint { CGPoint(x: p.x, y: p.y - d) }
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: -10), blur: 22, color: rgb(0x0B2E5C, 0.40))
ctx.addPath(poly([T, R, down(R), down(C), down(L), L])); ctx.setFillColor(rgb(0x3E9B4F)); ctx.fillPath()
ctx.restoreGState()
fill(poly([L, C, down(C), down(L)]), 0x5DBB63, 0x3F9A48, from: cy - d, to: cy + h / 2)   // left face
fill(poly([C, R, down(R), down(C)]), 0x46A24F, 0x2E7F3A, from: cy - d, to: cy + h / 2)   // right face
fill(poly([T, R, C, L]), 0xB4E6A6, 0x86D07A, from: cy, to: cy + h)                       // top face
// parcel band across the top and down the front corner
ctx.setStrokeColor(rgb(0xFFFFFF, 0.85)); ctx.setLineWidth(14); ctx.setLineCap(.round); ctx.setLineJoin(.round)
let mid1 = CGPoint(x: (L.x + T.x) / 2, y: (L.y + T.y) / 2), mid2 = CGPoint(x: (C.x + R.x) / 2, y: (C.y + R.y) / 2)
ctx.move(to: mid1); ctx.addLine(to: mid2); ctx.addLine(to: down(mid2)); ctx.strokePath()
// crisp edges
ctx.setStrokeColor(rgb(0x1F5E2A, 0.55)); ctx.setLineWidth(5)
ctx.addPath(poly([T, R, down(R), down(C), down(L), L])); ctx.strokePath()
ctx.move(to: L); ctx.addLine(to: C); ctx.addLine(to: R); ctx.move(to: C); ctx.addLine(to: down(C)); ctx.strokePath()

// 4. Badge: green disc with a white ring and a white "put back" arrow.
let bc = CGPoint(x: 728, y: 292), br: CGFloat = 150
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: -6), blur: 18, color: rgb(0x000000, 0.35))
ctx.setFillColor(rgb(0xFFFFFF)); ctx.fillEllipse(in: CGRect(x: bc.x - br, y: bc.y - br, width: br * 2, height: br * 2))
ctx.restoreGState()
let inner = br - 16
let disc = CGPath(ellipseIn: CGRect(x: bc.x - inner, y: bc.y - inner, width: inner * 2, height: inner * 2), transform: nil)
fill(disc, 0x43C06A, 0x1E8C45, from: bc.y - inner, to: bc.y + inner)

// counter-clockwise arc with an arrowhead: the "undo / put back" sign
let ar: CGFloat = 70, lw: CGFloat = 26
let a0 = -50.0 * .pi / 180, a1 = 215.0 * .pi / 180
ctx.setStrokeColor(rgb(0xFFFFFF)); ctx.setLineWidth(lw); ctx.setLineCap(.round)
ctx.addArc(center: bc, radius: ar, startAngle: CGFloat(a0), endAngle: CGFloat(a1), clockwise: false)
ctx.strokePath()
let end = CGPoint(x: bc.x + ar * CGFloat(cos(a1)), y: bc.y + ar * CGFloat(sin(a1)))
let tan = CGPoint(x: -CGFloat(sin(a1)), y: CGFloat(cos(a1)))          // direction of travel (ccw)
let nrm = CGPoint(x: CGFloat(cos(a1)), y: CGFloat(sin(a1)))           // outward
let tip = CGPoint(x: end.x + tan.x * 44, y: end.y + tan.y * 44)
let b1 = CGPoint(x: end.x + nrm.x * 42 - tan.x * 6, y: end.y + nrm.y * 42 - tan.y * 6)
let b2 = CGPoint(x: end.x - nrm.x * 42 - tan.x * 6, y: end.y - nrm.y * 42 - tan.y * 6)
ctx.setFillColor(rgb(0xFFFFFF)); ctx.addPath(poly([tip, b1, b2])); ctx.fillPath()

// write PNG
let image = ctx.makeImage()!
let rep = NSBitmapImageRep(cgImage: image)
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: out))
print(out)
