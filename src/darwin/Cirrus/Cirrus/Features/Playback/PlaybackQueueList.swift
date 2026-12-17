import CirrusCore
import SwiftUI

/// Upcoming tracks of the playback queue, shown as the side panel of the playback detail page.
struct PlaybackQueueList: View {
    @Environment(PlaybackStore.self) private var store

    private var indexedEntries: [QueueEntry] {
        var counts: [UInt64: Int] = [:]
        return store.upcomingTracks.map { track in
            let occurrence = counts[track.trackId, default: 0]
            counts[track.trackId] = occurrence + 1
            return QueueEntry(track: track, occurrence: occurrence)
        }
    }

    var body: some View {
        Group {
            if store.upcomingTracks.isEmpty {
                ContentUnavailableView(
                    "Nothing Up Next",
                    systemImage: "list.bullet",
                    description: Text("Tracks queued after the current one appear here.")
                )
            } else {
                ScrollView {
                    LazyVStack(spacing: 2) {
                        ForEach(indexedEntries) { entry in
                            UpcomingTrackRow(
                                track: entry.track,
                                canSkipTo: store.canSkipToQueuedTrack,
                                canRemove: store.canRemoveFromQueue,
                                onSkipTo: { store.skipTo(trackId: entry.track.trackId) },
                                onRemove: { store.removeFromQueue(trackId: entry.track.trackId) }
                            )
                        }
                    }
                    .padding(.trailing, 12)
                }
                .scrollIndicators(.automatic)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
    }
}

/// Unique identity wrapper so repeated occurrences of the same `trackId` in a queue never collide.
private struct QueueEntry: Identifiable {
    struct ID: Hashable {
        let trackId: UInt64
        let occurrence: Int
    }

    let track: TrackItem
    let occurrence: Int

    var id: ID { ID(trackId: track.trackId, occurrence: occurrence) }
}

private struct UpcomingTrackRow: View {
    let track: TrackItem
    let canSkipTo: Bool
    let canRemove: Bool
    let onSkipTo: () -> Void
    let onRemove: () -> Void

    @State private var isHovered = false

    var body: some View {
        HStack(spacing: 12) {
            RemoteImage(url: NeteaseImageURL.resized(track.albumArtworkUrl, size: 100), maxPixelSize: 100) {
                ZStack {
                    Color.primary.opacity(0.08)
                    Image(systemName: "music.note")
                        .foregroundStyle(.secondary)
                }
            }
            .frame(width: 40, height: 40)
            .clipShape(.rect(cornerRadius: 6, style: .continuous))
            .accessibilityHidden(true)

            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 4) {
                    Text(track.title)
                        .font(.callout.weight(.medium))
                        .lineLimit(1)
                    if track.isExplicit {
                        Image(systemName: "e.square.fill")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .accessibilityLabel("Explicit")
                    }
                }
                Text(track.displayArtist)
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            if canRemove && isHovered {
                Button(action: onRemove) {
                    Label("Remove from Up Next", systemImage: "minus.circle")
                        .labelStyle(.iconOnly)
                        .font(.system(size: 15))
                }
                .buttonStyle(ControlBarButtonStyle(size: 28))
                .help("Remove from Up Next")
            } else {
                Text(DurationFormatter.trackDuration(milliseconds: track.durationMilliseconds))
                    .font(.caption.monospacedDigit())
                    .foregroundStyle(.secondary)
                    .frame(minWidth: 28, alignment: .trailing)
            }
        }
        .padding(.horizontal, 8)
        .frame(height: 54)
        .background(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(Color.primary.opacity(isHovered ? 0.08 : 0))
        )
        .contentShape(.rect(cornerRadius: 8, style: .continuous))
        .onHover { isHovered = $0 }
        .onTapGesture(count: 2) {
            if canSkipTo { onSkipTo() }
        }
        .contextMenu {
            Button("Play Now", systemImage: "play", action: onSkipTo)
                .disabled(!canSkipTo)
            Button("Remove from Up Next", systemImage: "minus.circle", action: onRemove)
                .disabled(!canRemove)
        }
        .accessibilityElement(children: .combine)
        .accessibilityAction(named: "Play Now") {
            if canSkipTo { onSkipTo() }
        }
        .accessibilityAction(named: "Remove from Up Next") {
            if canRemove { onRemove() }
        }
        .help(canSkipTo ? LocalizedStringKey("Double-click to play") : LocalizedStringKey(""))
    }
}

#if DEBUG
#Preview("Playback Queue List") {
    @Previewable @State var store = PlaybackStore.preview(isPlaying: true)
    PlaybackQueueList()
        .environment(store)
        .padding(24)
        .background(.black)
        .environment(\.colorScheme, .dark)
        .frame(width: 420, height: 480)
}
#endif
