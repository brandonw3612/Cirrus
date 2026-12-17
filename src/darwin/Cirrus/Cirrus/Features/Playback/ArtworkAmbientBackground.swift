import CoreGraphics
import SwiftUI
import simd

/// Slowly flowing four-color background derived from the current artwork (the WinUI `AnimationPresenter`).
///
/// The palette is extracted off the main thread whenever the artwork changes; colors then ease toward
/// the new palette in Oklab space, and the flow animation only advances while music is playing,
/// the window is active, and Reduce Motion is off.
struct ArtworkAmbientBackground: View {
    private static let transitionSettleDuration: Duration = .milliseconds(2100)

    let artworkURL: URL?
    let isPlaying: Bool

    @Environment(\.appearsActive) private var appearsActive
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    @State private var accumulatedFlowTime: TimeInterval = 0
    @State private var flowStartDate: Date?
    @State private var paletteTransition = PaletteTransition()

    private var isFlowing: Bool {
        isPlaying && appearsActive && !reduceMotion
    }

    private var shouldAnimate: Bool {
        isFlowing || (paletteTransition.isTransitioning && appearsActive)
    }

    var body: some View {
        TimelineView(.animation(paused: !shouldAnimate)) { context in
            let time = flowTime(at: context.date)
            let colors = paletteTransition.colors(at: context.date)
            Rectangle()
                .fill(.black)
                .visualEffect { content, proxy in
                    content.colorEffect(
                        ShaderLibrary.isolationBackground(
                            .float2(proxy.size),
                            .float(time),
                            Self.argument(colors[0]),
                            Self.argument(colors[1]),
                            Self.argument(colors[2]),
                            Self.argument(colors[3])
                        )
                    )
                }
        }
        // Keeps text legible on very bright palettes.
        .overlay(Color.black.opacity(0.18))
        .onChange(of: isFlowing, initial: true) { _, flowing in
            if flowing {
                if flowStartDate == nil {
                    flowStartDate = .now
                }
            } else if let start = flowStartDate {
                accumulatedFlowTime += max(Date.now.timeIntervalSince(start), 0)
                flowStartDate = nil
            }
        }
        .onChange(of: reduceMotion) { _, reduced in
            if reduced && paletteTransition.isTransitioning {
                paletteTransition.settle()
            }
        }
        .task(id: artworkURL) {
            guard let artworkURL,
                let image = await ImageCacheStore.shared.loadImage(from: artworkURL, maxPixelSize: 240)
            else {
                return
            }
            let palette = await ArtworkPalette.extractOklab(from: image, count: 4)
            guard !Task.isCancelled, let palette else { return }

            let startedAt = Date.now
            paletteTransition.setTarget(palette, at: startedAt, animated: !reduceMotion)
            guard paletteTransition.isTransitioning else { return }

            try? await Task.sleep(for: Self.transitionSettleDuration)
            guard !Task.isCancelled, paletteTransition.startDate == startedAt else { return }
            paletteTransition.settle()
        }
    }

    private func flowTime(at date: Date) -> Float {
        guard let flowStartDate else { return Float(accumulatedFlowTime) }
        return Float(accumulatedFlowTime + max(date.timeIntervalSince(flowStartDate), 0))
    }

    nonisolated private static func argument(_ color: SIMD3<Float>) -> Shader.Argument {
        .float3(color.x, color.y, color.z)
    }
}

/// Pure, time-evaluated four-color Oklab palette transition.
private struct PaletteTransition: Equatable {
    private static let transitionSpeed: Float = 4.5
    private static let black = Array(repeating: SIMD3<Float>.zero, count: 4)
    private static let permutations4: [[Int]] = [
        [0, 1, 2, 3], [0, 1, 3, 2], [0, 2, 1, 3], [0, 2, 3, 1], [0, 3, 1, 2], [0, 3, 2, 1],
        [1, 0, 2, 3], [1, 0, 3, 2], [1, 2, 0, 3], [1, 2, 3, 0], [1, 3, 0, 2], [1, 3, 2, 0],
        [2, 0, 1, 3], [2, 0, 3, 1], [2, 1, 0, 3], [2, 1, 3, 0], [2, 3, 0, 1], [2, 3, 1, 0],
        [3, 0, 1, 2], [3, 0, 2, 1], [3, 1, 0, 2], [3, 1, 2, 0], [3, 2, 0, 1], [3, 2, 1, 0]
    ]

    private var from: [SIMD3<Float>] = PaletteTransition.black
    private var to: [SIMD3<Float>] = PaletteTransition.black
    private(set) var startDate: Date?
    private var hasPalette = false
    private(set) var isTransitioning = false

    /// Sets a new Oklab palette, reordered to best match the colors already on screen so
    /// regions shift hue instead of swapping places.
    mutating func setTarget(_ candidates: [SIMD3<Float>], at date: Date, animated: Bool) {
        guard candidates.count == 4 else { return }
        let current = colors(at: date)
        let ordered = hasPalette ? Self.bestMatchingOrder(of: candidates, to: current) : candidates
        hasPalette = true
        if animated {
            from = current
            to = ordered
            startDate = date
            isTransitioning = true
        } else {
            from = ordered
            to = ordered
            startDate = nil
            isTransitioning = false
        }
    }

    mutating func settle() {
        from = to
        startDate = nil
        isTransitioning = false
    }

    func colors(at date: Date) -> [SIMD3<Float>] {
        guard isTransitioning, let startDate else { return to }
        let elapsed = Float(max(date.timeIntervalSince(startDate), 0))
        let factor = 1 - exp(-Self.transitionSpeed * elapsed)
        let mixFactor = SIMD3<Float>(repeating: factor)
        return (0..<4).map { index in
            simd_mix(from[index], to[index], mixFactor)
        }
    }

    private static func bestMatchingOrder(of candidates: [SIMD3<Float>], to current: [SIMD3<Float>]) -> [SIMD3<Float>] {
        var best = candidates
        var bestDistance = Float.infinity
        for permutation in permutations4 {
            var distance: Float = 0
            for index in 0..<4 {
                distance += simd_distance(current[index], candidates[permutation[index]])
            }
            if distance < bestDistance {
                bestDistance = distance
                best = permutation.map { candidates[$0] }
            }
        }
        return best
    }
}

/// Dominant-color extraction: k-means in Oklab over a downsampled copy of the artwork.
nonisolated private enum ArtworkPalette {
    private static let sampleSide = 32

    /// Returns `count` dominant colors in Oklab space, or `nil` if the image cannot be read or task is cancelled.
    @concurrent
    static func extractOklab(from image: CGImage, count: Int) async -> [SIMD3<Float>]? {
        guard !Task.isCancelled,
            let samples = samplePixels(of: image),
            samples.count >= count
        else {
            return nil
        }

        var centroids = initialCentroids(from: samples, count: count)
        var assignments = [Int](repeating: 0, count: samples.count)

        for _ in 0..<10 {
            if Task.isCancelled { return nil }
            var changed = false
            for (index, sample) in samples.enumerated() {
                let nearest = nearestIndex(of: sample, in: centroids)
                if assignments[index] != nearest {
                    assignments[index] = nearest
                    changed = true
                }
            }
            var sums = [SIMD3<Float>](repeating: .zero, count: count)
            var weights = [Float](repeating: 0, count: count)
            for (index, sample) in samples.enumerated() {
                sums[assignments[index]] += sample
                weights[assignments[index]] += 1
            }
            for cluster in 0..<count {
                if weights[cluster] > 0 {
                    centroids[cluster] = sums[cluster] / weights[cluster]
                }
            }
            if !changed { break }
        }

        return Task.isCancelled ? nil : centroids
    }

    private static func samplePixels(of image: CGImage) -> [SIMD3<Float>]? {
        let side = sampleSide
        var pixels = [UInt8](repeating: 0, count: side * side * 4)
        let drawn = pixels.withUnsafeMutableBytes { buffer -> Bool in
            guard
                let context = CGContext(
                    data: buffer.baseAddress,
                    width: side,
                    height: side,
                    bitsPerComponent: 8,
                    bytesPerRow: side * 4,
                    space: CGColorSpace(name: CGColorSpace.sRGB) ?? CGColorSpaceCreateDeviceRGB(),
                    bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
                )
            else { return false }
            context.interpolationQuality = .medium
            context.draw(image, in: CGRect(x: 0, y: 0, width: side, height: side))
            return true
        }
        guard drawn else { return nil }

        return stride(from: 0, to: pixels.count, by: 4).map { offset in
            Oklab.fromSRGB(
                SIMD3(
                    Float(pixels[offset]) / 255,
                    Float(pixels[offset + 1]) / 255,
                    Float(pixels[offset + 2]) / 255
                ))
        }
    }

    /// Deterministic farthest-point seeding, starting from the sample closest to the mean.
    private static func initialCentroids(from samples: [SIMD3<Float>], count: Int) -> [SIMD3<Float>] {
        let mean = samples.reduce(SIMD3<Float>.zero, +) / Float(samples.count)
        var centroids = [samples[nearestIndex(of: mean, in: samples)]]
        while centroids.count < count {
            var farthest = samples[0]
            var farthestDistance: Float = -1
            for sample in samples {
                let distance = centroids.map { simd_distance_squared($0, sample) }.min() ?? 0
                if distance > farthestDistance {
                    farthestDistance = distance
                    farthest = sample
                }
            }
            centroids.append(farthest)
        }
        return centroids
    }

    private static func nearestIndex(of point: SIMD3<Float>, in candidates: [SIMD3<Float>]) -> Int {
        var bestIndex = 0
        var bestDistance = Float.infinity
        for (index, candidate) in candidates.enumerated() {
            let distance = simd_distance_squared(point, candidate)
            if distance < bestDistance {
                bestDistance = distance
                bestIndex = index
            }
        }
        return bestIndex
    }
}

/// sRGB -> Oklab conversion (matching the Oklab -> sRGB coefficients in `Isolation.metal`).
nonisolated private enum Oklab {
    static func fromSRGB(_ color: SIMD3<Float>) -> SIMD3<Float> {
        func linear(_ value: Float) -> Float {
            let clamped = min(max(value, 0), 1)
            return clamped <= 0.04045 ? clamped / 12.92 : pow((clamped + 0.055) / 1.055, 2.4)
        }
        let r = linear(color.x)
        let g = linear(color.y)
        let b = linear(color.z)
        let l = cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
        let m = cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
        let s = cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        return SIMD3(
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s
        )
    }
}

#if DEBUG
#Preview("Artwork Ambient Background") {
    ArtworkAmbientBackground(
        artworkURL: NeteaseImageURL.resized("https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg", size: 240),
        isPlaying: true
    )
    .frame(width: 600, height: 400)
}
#endif
