// Gives a build machine's screen a size the app's windows fit on.
//
//   swift macOS/screen.swift <width> <height>
//
// macOS lets no window be taller than the screen, and a build machine's screen can be as small as 1024x768:
// too small for the tallest design, which the self-test would then report as cut off. This picks the smallest
// size the screen offers that is at least the wanted one (the tallest one if none is) and says what it did.
// The size it ends with is read afterwards by another program (the pipeline step and the self-test's "Screen" line).
// It is only for build machines; nobody needs it to build or use the app.
import CoreGraphics
import Foundation

let arguments = CommandLine.arguments
let wantWidth = arguments.count > 1 ? (Int(arguments[1]) ?? 1920) : 1920
let wantHeight = arguments.count > 2 ? (Int(arguments[2]) ?? 1080) : 1080
let display = CGMainDisplayID()

func text(_ mode: CGDisplayMode?) -> String {
    guard let mode = mode else { return "unknown" }
    return "\(mode.width)x\(mode.height)"
}

let before = CGDisplayCopyDisplayMode(display)
let options = [kCGDisplayShowDuplicateLowResolutionModes as String: true] as CFDictionary
let all = (CGDisplayCopyAllDisplayModes(display, options) as? [CGDisplayMode]) ?? []
let modes = all.filter { $0.isUsableForDesktopGUI() }
var names: [String] = []
for mode in modes where !names.contains(text(mode)) {
    names.append(text(mode))
}
print("The screen was \(text(before)). It offers: \(names.joined(separator: ", ")).")

var best: CGDisplayMode? = nil
for mode in modes {
    guard let chosen = best else {
        best = mode
        continue
    }
    let fits = mode.width >= wantWidth && mode.height >= wantHeight
    let chosenFits = chosen.width >= wantWidth && chosen.height >= wantHeight
    let area = mode.width * mode.height
    let chosenArea = chosen.width * chosen.height
    if fits && !chosenFits {
        best = mode
    } else if fits && chosenFits {
        // The smallest that is big enough, and of two alike the one with fewer pixels to draw.
        if area < chosenArea || (area == chosenArea && mode.pixelWidth < chosen.pixelWidth) {
            best = mode
        }
    } else if !fits && !chosenFits {
        if mode.height > chosen.height || (mode.height == chosen.height && mode.width > chosen.width) {
            best = mode
        }
    }
}

// The change must outlast this program: one made for the program alone is undone the moment it ends.
func keep(_ mode: CGDisplayMode, _ scope: CGConfigureOption) -> CGError {
    var config: CGDisplayConfigRef? = nil
    var result = CGBeginDisplayConfiguration(&config)
    if result != CGError.success {
        return result
    }
    result = CGConfigureDisplayWithDisplayMode(config, display, mode, nil)
    if result != CGError.success {
        CGCancelDisplayConfiguration(config)
        return result
    }
    return CGCompleteDisplayConfiguration(config, scope)
}

if let mode = best, let now = before, mode.height > now.height || mode.width > now.width {
    var result = keep(mode, CGConfigureOption.permanently)
    if result != CGError.success {
        print("The screen did not keep \(text(mode)) for good (error \(result.rawValue)); trying until log-out.")
        result = keep(mode, CGConfigureOption.forSession)
    }
    if result != CGError.success {
        print("The screen did not take \(text(mode)) (error \(result.rawValue)).")
    } else {
        print("Asked for \(text(mode)).")
    }
} else {
    print("Nothing bigger to choose.")
}
