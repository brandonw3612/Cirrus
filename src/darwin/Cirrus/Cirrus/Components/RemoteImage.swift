import Foundation
import ImageIO
import SwiftUI

/// High-performance native macOS cached remote image view.
/// Images are downloaded and pre-decoded off the main thread as `CGImage`.
struct RemoteImage<Placeholder: View>: View {
    let url: URL?
    var maxPixelSize: CGFloat = 480
    @ViewBuilder var placeholder: () -> Placeholder

    @State private var loadedImage: CGImage?
    @State private var loadedURL: URL?

    private var displayedImage: CGImage? {
        guard let url else { return nil }
        if loadedURL == url, let loadedImage {
            return loadedImage
        }
        return ImageCacheStore.shared.cachedImage(for: url)
    }

    var body: some View {
        Group {
            if let cgImage = displayedImage {
                Image(decorative: cgImage, scale: 2.0)
                    .resizable()
                    .scaledToFill()
            } else {
                placeholder()
            }
        }
        .task(id: url) {
            guard let url else {
                loadedImage = nil
                loadedURL = nil
                return
            }

            if let cached = ImageCacheStore.shared.cachedImage(for: url) {
                loadedImage = cached
                loadedURL = url
                return
            }

            if loadedURL != url {
                loadedImage = nil
            }

            if let fetched = await ImageCacheStore.shared.loadImage(from: url, maxPixelSize: maxPixelSize) {
                guard !Task.isCancelled else { return }
                loadedImage = fetched
                loadedURL = url
            }
        }
    }
}
