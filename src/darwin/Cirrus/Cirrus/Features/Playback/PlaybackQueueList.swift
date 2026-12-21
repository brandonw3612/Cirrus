import CirrusCore
import SwiftUI

/// Upcoming tracks of the playback queue, shown as the side panel of the playback detail page.
struct PlaybackQueueList: View {
    @Environment(PlaybackStore.self) private var store
    var onOpenSource: ((AppRoute) -> Void)? = nil

    private var indexedEntries: [QueueEntry] {
        var counts: [UInt64: Int] = [:]
        return store.upcomingTracks.map { track in
            let occurrence = counts[track.trackId, default: 0]
            counts[track.trackId] = occurrence + 1
            return QueueEntry(track: track, occurrence: occurrence)
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let source = store.playbackSource, source.isDisplayable {
                PlaybackSourceHeader(source: source, onOpenSource: onOpenSource)
                    .padding(.trailing, 12)
            }

            if store.upcomingTracks.isEmpty {
                ContentUnavailableView(
                    "Nothing Up Next",
                    systemImage: "list.bullet",
                    description: Text("Tracks queued after the current one appear here.")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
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

private struct PlaybackSourceHeader: View {
    let source: PlaybackSource
    let onOpenSource: ((AppRoute) -> Void)?

    @State private var isHovered = false

    private var navigableRoute: AppRoute? {
        guard onOpenSource != nil else { return nil }
        return source.route
    }

    var body: some View {
        if let route = navigableRoute, let onOpenSource {
            Button {
                onOpenSource(route)
            } label: {
                headerContent(showsChevron: true)
            }
            .buttonStyle(.plain)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(Color.primary.opacity(isHovered ? 0.08 : 0))
            )
            .contentShape(.rect(cornerRadius: 8, style: .continuous))
            .onHover { isHovered = $0 }
            .animation(.easeOut(duration: 0.15), value: isHovered)
            .help("Go to \"\(source.displayTitle)\"")
        } else {
            headerContent(showsChevron: false)
        }
    }

    private func headerContent(showsChevron: Bool) -> some View {
        HStack(spacing: 12) {
            sourceLeadingMedia

            VStack(alignment: .leading, spacing: 2) {
                Text(source.headerEyebrow)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                Text(source.displayTitle)
                    .font(.title3.weight(.semibold))
                    .foregroundStyle(.primary)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            if showsChevron {
                Image(systemName: "chevron.right")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(.tertiary)
                    .accessibilityHidden(true)
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 8)
    }

    @ViewBuilder
    private var sourceLeadingMedia: some View {
        let size: CGFloat = 44
        if let artworkURL = source.artworkURL(size: 120) {
            let image = RemoteImage(url: artworkURL, maxPixelSize: 120) {
                sourceIconBadge(size: size)
            }
            .frame(width: size, height: size)

            if source.isCircularArtwork {
                image
                    .clipShape(Circle())
                    .accessibilityHidden(true)
            } else {
                image
                    .clipShape(.rect(cornerRadius: 6, style: .continuous))
                    .accessibilityHidden(true)
            }
        } else {
            sourceIconBadge(size: size)
        }
    }

    private func sourceIconBadge(size: CGFloat) -> some View {
        let badge = Image(systemName: source.symbolName)
            .font(.system(size: 18, weight: .medium))
            .foregroundStyle(.secondary)
            .frame(width: size, height: size)

        return Group {
            if source.isCircularArtwork {
                badge.background(Circle().fill(Color.primary.opacity(0.08)))
            } else {
                badge.background(
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(Color.primary.opacity(0.08))
                )
            }
        }
        .accessibilityHidden(true)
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
