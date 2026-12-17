import Foundation
import ImageIO
import OSLog

/// Thread-safe, off-main-thread decoded image cache with in-flight request deduplication.
nonisolated final class ImageCacheStore: @unchecked Sendable {
    static let shared = ImageCacheStore()

    private let memoryCache: NSCache<NSURL, CGImage> = {
        let cache = NSCache<NSURL, CGImage>()
        cache.countLimit = 600
        cache.totalCostLimit = 64 * 1024 * 1024
        return cache
    }()

    private let lock = NSLock()
    private var inFlightTasks: [URL: Task<CGImage?, Never>] = [:]

    private let session: URLSession = {
        let config = URLSessionConfiguration.default
        config.requestCachePolicy = .returnCacheDataElseLoad
        config.httpMaximumConnectionsPerHost = 8
        config.urlCache = URLCache(
            memoryCapacity: 32 * 1024 * 1024,
            diskCapacity: 256 * 1024 * 1024
        )
        return URLSession(configuration: config)
    }()

    private init() {}

    func cachedImage(for url: URL) -> CGImage? {
        memoryCache.object(forKey: url as NSURL)
    }

    func loadImage(from url: URL, maxPixelSize: CGFloat = 480) async -> CGImage? {
        if let cached = cachedImage(for: url) {
            return cached
        }

        let task: Task<CGImage?, Never> = lock.withLock {
            if let existing = inFlightTasks[url] {
                return existing
            }
            let newTask = Task.detached(priority: .userInitiated) { [session] in
                await Self.fetchAndDecode(session: session, url: url, maxPixelSize: maxPixelSize)
            }
            inFlightTasks[url] = newTask
            return newTask
        }

        let image = await task.value

        lock.withLock {
            if inFlightTasks[url] == task {
                inFlightTasks.removeValue(forKey: url)
            }
        }

        if let image {
            let cost = image.bytesPerRow * image.height
            memoryCache.setObject(image, forKey: url as NSURL, cost: cost)
        }
        return image
    }

    private static func fetchAndDecode(
        session: URLSession,
        url: URL,
        maxPixelSize: CGFloat
    ) async -> CGImage? {
        var request = URLRequest(url: url)
        request.cachePolicy = .returnCacheDataElseLoad

        do {
            let (data, response) = try await session.data(for: request)
            if let httpResponse = response as? HTTPURLResponse,
               !(200...299).contains(httpResponse.statusCode) {
                AppLogger.imageCache.warning(
                    "HTTP \(httpResponse.statusCode) for \(url.absoluteString, privacy: .public)"
                )
                return nil
            }
            return decodeCGImage(from: data, maxPixelSize: maxPixelSize)
        } catch is CancellationError {
            return nil
        } catch let error as URLError where error.code == .cancelled {
            return nil
        } catch {
            AppLogger.imageCache.error(
                "Failed to load \(url.absoluteString, privacy: .public): \(error.localizedDescription, privacy: .public)"
            )
            return nil
        }
    }

    /// Pre-decodes and downscales image data off the main thread via ImageIO
    /// so SwiftUI renders with zero main-thread JPEG decompression cost.
    private static func decodeCGImage(from data: Data, maxPixelSize: CGFloat) -> CGImage? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil) else {
            return nil
        }
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: Int(max(maxPixelSize, 32))
        ]
        if let thumbnail = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary) {
            return thumbnail
        }
        let fallbackOptions: [CFString: Any] = [
            kCGImageSourceShouldCacheImmediately: true
        ]
        return CGImageSourceCreateImageAtIndex(source, 0, fallbackOptions as CFDictionary)
    }
}
