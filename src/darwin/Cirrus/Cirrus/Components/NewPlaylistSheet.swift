import CirrusCore
import SwiftUI

/// Names a new playlist, created through `LibraryStore` with the request's tracks added to it.
struct NewPlaylistSheet: View {
    @Environment(\.dismiss) private var dismiss
    @Environment(LibraryStore.self) private var libraryStore

    let request: PlaylistCreationRequest
    var onCreated: (PlaylistReference) -> Void = { _ in }

    @State private var title = ""
    @State private var isPrivate = false
    @State private var isCreating = false
    @State private var errorMessage: String?
    @FocusState private var isTitleFocused: Bool

    private var trimmedTitle: String {
        title.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            Text("New Playlist")
                .font(.title2.weight(.semibold))

            VStack(alignment: .leading, spacing: 12) {
                TextField("Title", text: $title)
                    .textFieldStyle(.plain)
                    .padding(.vertical, 8)
                    .padding(.horizontal, 12)
                    .glassEffect()
                    .onSubmit(create)

                Toggle("Private playlist", isOn: $isPrivate)

                if let errorMessage {
                    Text(errorMessage)
                        .font(.callout)
                        .foregroundStyle(.red)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .disabled(isCreating)

            HStack {
                Spacer()

                Button(role: .cancel) {
                    dismiss()
                } label: {
                    Text("Cancel")
                        .padding(4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
                .keyboardShortcut(.cancelAction)
                .disabled(isCreating)

                Button(action: create) {
                    if isCreating {
                        ProgressView()
                            .controlSize(.small)
                    } else {
                        Text("Create")
                            .padding(4)
                    }
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glassProminent)
                .keyboardShortcut(.defaultAction)
                .disabled(trimmedTitle.isEmpty || isCreating)
            }
        }
        .padding(20)
        .frame(width: 360)
        .interactiveDismissDisabled(isCreating)
        .onAppear {
            isTitleFocused = true
        }
    }

    private func create() {
        guard !trimmedTitle.isEmpty, !isCreating else { return }
        isCreating = true
        errorMessage = nil
        Task {
            let result = await libraryStore.createPlaylist(title: trimmedTitle, isPrivate: isPrivate, for: request)
            isCreating = false
            switch result {
            case .success(let created):
                dismiss()
                onCreated(created)
            case .failure(let failure):
                errorMessage = failure.message
            }
        }
    }
}

#if DEBUG
#Preview("New Playlist Sheet") {
    NewPlaylistSheet(request: PlaylistCreationRequest(trackIds: [1]))
        .environment(LibraryStore.preview())
}
#endif
