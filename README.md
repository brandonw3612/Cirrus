<h1 align='center'>
  <image src='assets/Application Icon.png' width='128' />
  <br/>
  Cirrus
  <br/>
  <a href="https://github.com/brandonw3612/Cirrus/releases">
    <img alt="GitHub Release" src="https://img.shields.io/github/v/release/brandonw3612/Cirrus?include_prereleases">
  </a>
  <a href="https://github.com/brandonw3612/Cirrus/actions/workflows/release.yml">
    <img alt="Release Workflow" src="https://github.com/brandonw3612/Cirrus/actions/workflows/release.yml/badge.svg">
  </a>
  <a href="https://github.com/brandonw3612/Cirrus/blob/main/LICENSE">
    <img alt="License" src="https://img.shields.io/github/license/brandonw3612/Cirrus">
  </a>
  <br/>
  <a href="https://github.com/brandonw3612/Cirrus/blob/main/README.md">
    <img alt="GitHub ReadMe English" src="https://img.shields.io/badge/README-English-lightgray?logo=github">
  </a>
  <a href="https://github.com/brandonw3612/Cirrus/blob/main/README-ZH.md">
    <img alt="GitHub ReadMe Chinese" src="https://img.shields.io/badge/README-中文-lightgray?logo=github">
  </a>
</h1>

Cirrus, previously known as LyricEase, is a third-party client for NetEase Cloud Music. Built natively with
WinUI on Windows 11 and SwiftUI on macOS and backed by a shared .NET core (NativeAOT), Cirrus aims to provide
a modern and native user experience on each platform.

## Download & Install

Pre-built installers are automatically built and published via GitHub Actions on the
[GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) page. The project is still under active
development, so expect frequent updates and occasional rough edges.

### Windows

- **Requirements**: Windows 10 (version 2004 / build 19041+) or Windows 11 (`x64` or `ARM64`).
- **Install**: Download `Cirrus-win-x64-Setup.exe` (or `Cirrus-win-arm64-Setup.exe` on ARM64) from
  [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) and run the installer.
- **Updates**: Packaged with [Velopack](https://velopack.io/) for automatic in-app updates (including delta updates).

> **Note**: Windows release installers are currently unsigned. On first run, Windows SmartScreen may display an
> unrecognized app warning—select **More info** → **Run anyway** to proceed.

### macOS

- **Requirements**: **macOS 26.0** or later on **Apple Silicon (`arm64`)**. (Intel Macs are not included in CI
  releases, but can be built from source with `-r osx-x64`.)
- **Install**: Download `Cirrus-<version>-<build>-arm64.dmg` from
  [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) (an optional `.sha256` checksum is provided),
  open the disk image, and drag `Cirrus.app` into `/Applications`.
- **Updates**: Powered by [Sparkle](https://sparkle-project.org/) with EdDSA-signed `appcast.xml` feeds and delta
  updates.

> **Note**: macOS release builds are currently ad-hoc signed and not notarized by Apple. After copying `Cirrus.app`
> to `/Applications`, remove the quarantine attribute once in Terminal before opening it:
>
> ```bash
> xattr -dr com.apple.quarantine /Applications/Cirrus.app
> ```

### In-App Updates

Both Windows and macOS clients check [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) for updates
automatically. In **Settings → Software Update**, you can also opt into preview (pre-release) builds or configure a
custom static HTTP(S) update mirror.

## Build from Source

### Shared Configuration (Optional)

- **Last.fm integration**: Copy `src/shared/Cirrus.Application/app.config.template.json` to
  `src/shared/Cirrus.Application/app.config.json` and fill in your Last.fm `ApiKey` and `ApiSecret`.
  This file is gitignored and optional—the project builds cleanly without it.

### Windows

#### Prerequisites

Please ensure your machine is set up with the following tools, as suggested by the
[Microsoft documentation](https://learn.microsoft.com/en-us/windows/apps/get-started/start-here):

- **[Visual Studio 2026](https://visualstudio.microsoft.com/downloads/)** with the **Windows App SDK** workloads
  (for IDE development).
- **[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)**.

#### Build Steps

- For development, open `Cirrus.Windows.slnx` and build under the `Debug` configuration (`x64` or `ARM64`).
- Cirrus on Windows runs as a self-contained unpackaged NativeAOT app (`WindowsPackageType=None`), so no MSIX
  signing certificate is required. To publish a standalone release build from the CLI:

  ```powershell
  dotnet publish src/windows/Cirrus/Cirrus.csproj -c Release -r win-x64 -p:Platform=x64
  ```

  Use `-r win-arm64 -p:Platform=ARM64` for ARM64 builds.

### macOS (Darwin)

#### Prerequisites

- **macOS 26.0** or later (Apple Silicon `arm64` recommended; Intel `x64` is supported by passing `-r osx-x64`).
- **Xcode** supporting the macOS 26 SDK.
- **[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)**.

#### Build Steps

1. **Generate the `CirrusCore` Swift package** (required before opening the Xcode project on a fresh clone, as `lib/` is gitignored):

   ```bash
   dotnet publish src/darwin/Cirrus.DarwinBridge/Cirrus.DarwinBridge.csproj \
     -c Debug -r osx-arm64 --self-contained -p:_DotSwiftInAutoPublish=true
   ```

   Use `-r osx-x64` on Intel Macs or `-c Release` for release builds.

2. **Configure local signing (optional)**:

   Copy `src/darwin/Cirrus/Config/Local.xcconfig.example` to `src/darwin/Cirrus/Config/Local.xcconfig` (gitignored)
   and set `DEVELOPMENT_TEAM` to your Apple Developer Team ID. If you don't have a Team ID, you can still build
   locally with ad-hoc signing.

3. **Run in Xcode**:

   Open `src/darwin/Cirrus/Cirrus.xcodeproj` (and optionally `Cirrus.Darwin.slnx` for the .NET bridge/shared
   libraries) and run the `Cirrus` scheme.

## License and Commercial Use

This project is licensed under the Apache License 2.0 — see the [LICENSE](LICENSE) file for full terms.
Under Apache-2.0 you are allowed to use, copy, modify, and distribute the software, including for commercial purposes,
provided you comply with the license terms (for example, preserving copyright notices and including the required notices).

Author request: The project authors kindly ask that this software not be used for commercial products or services
without explicit permission. This request is not a legal restriction and does not change the Apache-2.0 license.
If you plan to use this project in a commercial product, please contact the maintainers to discuss licensing or to
obtain an explicit commercial license.

## Contributing

Contributions are welcome! Please read the repository's [guidelines for contributing](CONTRIBUTING.md) before opening
issues or submitting pull requests. The contributing guide explains how to report bugs, propose features, run the build
and tests, and prepare pull requests.

Quick contributing steps:

- Fork the repository and create a topic branch (e.g. `feat/<short>`, `fix/<short>`).
- Keep your branch up-to-date with the upstream default branch.
- Run the build and tests locally before submitting a PR (see `CONTRIBUTING.md` for commands).
- Open a PR and reference any related issues.
