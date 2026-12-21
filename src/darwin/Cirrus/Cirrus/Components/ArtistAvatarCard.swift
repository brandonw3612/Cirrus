import CirrusCore
import SwiftUI

/// Native macOS circular artist card used for Featured Artists and Similar Artists shelves.
struct ArtistAvatarCard: View {
    let artist: ArtistReference
    var avatarSize: CGFloat = 96
    var onSelect: (() -> Void)? = nil
    var menuEntries: (() -> [NativeMenuEntry])? = nil

    @State private var isHovered = false

    private var isInteractive: Bool {
        onSelect != nil && artist.artistId > 0
    }

    var body: some View {
        Button {
            onSelect?()
        } label: {
            VStack(spacing: 8) {
                RemoteImage(url: NeteaseImageURL.resized(artist.avatarImageUrl, size: 240)) {
                    ZStack {
                        Color.secondary.opacity(0.14)
                        Image(systemName: "person.fill")
                            .font(.system(size: avatarSize * 0.32))
                            .foregroundStyle(.secondary.opacity(0.65))
                    }
                }
                .frame(width: avatarSize, height: avatarSize)
                .clipShape(.circle)
                .overlay {
                    Circle()
                        .strokeBorder(
                            .primary.opacity(isHovered && isInteractive ? 0.18 : 0.08),
                            lineWidth: 0.75
                        )
                }
                .shadow(
                    color: .black.opacity(isHovered && isInteractive ? 0.16 : 0.08),
                    radius: isHovered && isInteractive ? 10 : 6,
                    y: isHovered && isInteractive ? 4 : 2
                )
                .scaleEffect(isHovered && isInteractive ? 1.03 : 1.0)

                Text(artist.name)
                    .font(.system(size: 12.5, weight: .medium))
                    .foregroundStyle(isHovered && isInteractive ? Color.accentColor : Color.primary)
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .frame(width: avatarSize + 12)
            }
            .padding(.vertical, 6)
            .padding(.horizontal, 4)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(!isInteractive)
        .onHover { hovering in
            withAnimation(.easeOut(duration: 0.16)) {
                isHovered = hovering
            }
        }
        .nativeContextMenu(isActive: isHovered && menuEntries != nil) {
            menuEntries?() ?? []
        }
    }
}

#if DEBUG
#Preview("Artist Avatar Card") {
    HStack(spacing: 16) {
        ArtistAvatarCard(
            artist: ArtistReference(
                artistId: 10,
                name: "Noah Kahan",
                avatarImageUrl: "https://p1.music.126.net/8ntqHPDwLCVZZcn3PXqREw==/109951168666900730.jpg"
            ),
            onSelect: {}
        )
        ArtistAvatarCard(
            artist: ArtistReference(artistId: 11, name: "Bon Iver"),
            onSelect: {}
        )
    }
    .padding(24)
}
#endif
