import CirrusCore
import Testing
@testable import Cirrus

struct LyricsTimelineTests {
    private static let sampleLines: [LyricLineItem] = [
        LyricLineItem(
            startMilliseconds: 1000,
            durationMilliseconds: 2000,
            text: "Line 1",
            translation: "",
            fragments: []
        ),
        LyricLineItem(
            startMilliseconds: 4000,
            durationMilliseconds: 2000,
            text: "Line 2",
            translation: "",
            fragments: []
        ),
        LyricLineItem(
            startMilliseconds: 5000,
            durationMilliseconds: 2000,
            text: "Line 3 (overlaps Line 2)",
            translation: "",
            fragments: []
        )
    ]

    @Test func emptyLinesReturnInitialGap() {
        let match = LyricsTimeline.match([], positionMilliseconds: 500)
        #expect(match == .gap(nextIndex: 0))
        #expect(!match.isMatched)
        #expect(match.anchorIndex == 0)
        #expect(!match.contains(0))
    }

    @Test func positionBeforeFirstLineReturnsGapZero() {
        let match = LyricsTimeline.match(Self.sampleLines, positionMilliseconds: 500)
        #expect(match == .gap(nextIndex: 0))
        #expect(match.anchorIndex == 0)
    }

    @Test func positionInsideSingleLineReturnsActive() {
        let match = LyricsTimeline.match(Self.sampleLines, positionMilliseconds: 1500)
        #expect(match == .active([0]))
        #expect(match.isMatched)
        #expect(match.anchorIndex == 0)
        #expect(match.contains(0))
        #expect(!match.contains(1))
    }

    @Test func positionBetweenLinesReturnsGapPointingToNextLine() {
        let match = LyricsTimeline.match(Self.sampleLines, positionMilliseconds: 3500)
        #expect(match == .gap(nextIndex: 1))
        #expect(match.anchorIndex == 1)
    }

    @Test func overlappingLinesReturnAllActiveIndices() {
        let match = LyricsTimeline.match(Self.sampleLines, positionMilliseconds: 5500)
        #expect(match == .active([1, 2]))
        #expect(match.anchorIndex == 1)
        #expect(match.contains(1))
        #expect(match.contains(2))
    }

    @Test func positionPastLastLineReturnsEndGap() {
        let match = LyricsTimeline.match(Self.sampleLines, positionMilliseconds: 9000)
        #expect(match == .gap(nextIndex: 3))
        #expect(match.anchorIndex == 3)
    }
}
