import Foundation
import Testing
@testable import Cirrus

struct NeteaseImageURLTests {
    @Test func upgradesHTTPToHTTPS() {
        let url = NeteaseImageURL.resized("http://p1.music.126.net/abc==/123.jpg", size: 600)
        #expect(url?.absoluteString == "https://p1.music.126.net/abc==/123.jpg?param=600y600")
    }

    @Test func keepsHTTPS() {
        let url = NeteaseImageURL.resized("https://p1.music.126.net/abc==/123.jpg", size: 600)
        #expect(url?.absoluteString == "https://p1.music.126.net/abc==/123.jpg?param=600y600")
    }

    @Test func replacesExistingResizeParameter() {
        let url = NeteaseImageURL.resized("http://p1.music.126.net/abc==/123.jpg?param=200y200", size: 600)
        #expect(url?.absoluteString == "https://p1.music.126.net/abc==/123.jpg?param=600y600")
    }

    @Test func returnsNilForMissingURL() {
        #expect(NeteaseImageURL.resized(nil, size: 600) == nil)
        #expect(NeteaseImageURL.resized("  ", size: 600) == nil)
    }
}
