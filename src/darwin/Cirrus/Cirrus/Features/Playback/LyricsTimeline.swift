import CirrusCore
import Foundation

/// Pure timeline helpers over lyric lines (Swift counterpart of the shared `LyricsExtensions.MatchPosition`).
nonisolated enum LyricsTimeline {
    enum Match: Equatable {
        /// One or more lines are active at the playback position (sorted ascending, non-empty).
        case active([Int])
        /// Between lines (or before the first / after the last); `nextIndex` is in `0...lines.count`.
        case gap(nextIndex: Int)

        var isMatched: Bool {
            if case .active = self {
                return true
            }
            return false
        }

        /// The line the scroller centers on: the first active line, or the line after a gap.
        var anchorIndex: Int {
            switch self {
            case .active(let indices): indices.first ?? 0
            case .gap(let nextIndex): nextIndex
            }
        }

        func contains(_ index: Int) -> Bool {
            switch self {
            case .active(let indices): indices.contains(index)
            case .gap: false
            }
        }
    }

    static func match(_ lines: [LyricLineItem], positionMilliseconds position: Double) -> Match {
        guard !lines.isEmpty else { return .gap(nextIndex: 0) }

        var active: [Int] = []
        for (index, line) in lines.enumerated() {
            if position >= line.startMilliseconds && position < line.startMilliseconds + line.durationMilliseconds {
                active.append(index)
            }
        }
        if !active.isEmpty {
            return .active(active)
        }

        let next = lines.firstIndex { position < $0.startMilliseconds } ?? lines.count
        return .gap(nextIndex: next)
    }
}

#if DEBUG
    extension LyricsSnapshot {
        /// Sample word-by-word lyrics with translations for previews.
        static let previewSample: LyricsSnapshot = {
            let words: [[String]] = [
                ["I ", "wake ", "up ", "to ", "the ", "sound ", "of ", "rain"],
                ["Falling ", "softly ", "on ", "the ", "windowpane"],
                ["Every ", "morning ", "feels ", "the ", "same"],
                ["But ", "I ", "still ", "remember ", "your ", "name"],
                ["Carry ", "me ", "home ", "through ", "the ", "evening ", "light"],
                ["We'll ", "be ", "alright"]
            ]
            let translations = [
                "我在雨声中醒来",
                "轻轻落在窗上",
                "每个早晨都一样",
                "可我仍记得你的名字",
                "带我穿过暮色回家",
                "我们会好起来的"
            ]
            var start: Double = 56_000
            let lines = words.enumerated().map { index, fragments -> LyricLineItem in
                let lineStart = start
                let items = fragments.map { text -> LyricFragmentItem in
                    defer { start += 420 }
                    return LyricFragmentItem(startMilliseconds: start, durationMilliseconds: 420, text: text)
                }
                start += 600
                return LyricLineItem(
                    startMilliseconds: lineStart,
                    durationMilliseconds: start - lineStart - 600,
                    text: fragments.joined(),
                    translation: translations[index],
                    fragments: items
                )
            }
            return LyricsSnapshot(
                trackId: 1,
                isLoading: false,
                hasLyrics: true,
                hasTranslation: true,
                hasWordByWordLyrics: true,
                lines: lines,
                additionalContent: nil,
                syncedLyricsContributor: nil,
                translationContributor: nil,
                errorMessage: nil
            )
        }()
    }
#endif
