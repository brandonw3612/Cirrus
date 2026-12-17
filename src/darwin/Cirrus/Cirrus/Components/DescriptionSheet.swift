import SwiftUI

struct DescriptionSheet: View {
    @Environment(\.dismiss) private var dismiss

    let title: String
    var subtitle: String? = nil
    let content: String

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            VStack(alignment: .leading, spacing: 8) {
                Text(title)
                    .font(.title)
                    .foregroundStyle(.primary)
                    .textSelection(.enabled)

                if let subtitle, !subtitle.isEmpty {
                    Text(subtitle)
                        .font(.title2)
                        .foregroundStyle(.secondary)
                        .textSelection(.enabled)
                }
            }

            ScrollView {
                Text(content)
                    .font(.body)
                    .foregroundStyle(.primary)
                    .lineSpacing(4)
                    .textSelection(.enabled)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .scrollBounceBehavior(.basedOnSize)
            .frame(minHeight: 0, maxHeight: 400)

            HStack {
                Spacer()

                Button {
                    dismiss()
                } label: {
                    Text("Done")
                        .font(.body)
                        .padding(4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glassProminent)
                .keyboardShortcut(.defaultAction)
            }
        }
        .padding(20)
        .frame(width: 480)
        .onExitCommand {
            dismiss()
        }
    }
}

#if DEBUG
#Preview {
    DescriptionSheet(
        title: "Stick Season (We'll All Be Here Forever)",
        subtitle: "Noah Kahan",
        content: """
        Stick Season (We'll All Be Here Forever) is the expanded edition of Noah Kahan's acclaimed third studio album, exploring life in small-town New England with raw lyricism and acoustic warmth.

        Recorded across Vermont and Nashville, the record blends folk storytelling with driving indie-rock arrangements.
        """
    )
}
#endif
