import CirrusCore
import SwiftUI

/// Native macOS circular user profile card used in search results and profile grids.
struct UserAvatarCard: View {
    let user: UserReference
    var avatarSize: CGFloat = 96
    var onSelect: (() -> Void)? = nil
    var menuEntries: (() -> [NativeMenuEntry])? = nil

    @State private var isHovered = false

    private var isInteractive: Bool {
        onSelect != nil && user.userId > 0
    }

    var body: some View {
        Button {
            onSelect?()
        } label: {
            VStack(spacing: 8) {
                RemoteImage(url: NeteaseImageURL.resized(user.avatarImageUrl, size: 240)) {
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

                Text(user.nickname)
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
#Preview("User Avatar Card") {
    HStack(spacing: 16) {
        UserAvatarCard(
            user: UserReference(userId: 1001, nickname: "Alex", avatarImageUrl: nil, bio: nil),
            onSelect: {}
        )
        UserAvatarCard(
            user: UserReference(userId: 1002, nickname: "Sam", avatarImageUrl: nil, bio: nil),
            onSelect: {}
        )
    }
    .padding(24)
}
#endif
