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
  <br/>
</h1>

Cirrus（前身为 LyricEase）是一款网易云音乐第三方客户端。Cirrus 在 Windows 11 上基于 WinUI、在 macOS 上基于 SwiftUI 原生构建，底层共享 .NET（NativeAOT）核心，旨在为各平台提供现代、原生的用户体验。

## 下载与安装

官方预编译安装包由 GitHub Actions 自动构建并发布在 [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) 页面。项目目前仍处于活跃开发阶段，版本迭代较快。

### Windows

- **系统要求**：Windows 10（2004 / 19041 及以上）或 Windows 11（`x64` / `ARM64`）。
- **安装方式**：前往 [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) 下载对应架构的安装程序 `Cirrus-win-x64-Setup.exe` 或 `Cirrus-win-arm64-Setup.exe` 并运行即可。
- **自动更新**：使用 [Velopack](https://velopack.io/) 打包，支持应用内自动更新与增量（Delta）更新。

> **提示**：Windows 安装包目前尚未进行代码签名，首次运行时 Windows SmartScreen 可能会提示“未知发布者”，点击 **更多信息** → **仍要运行** 即可继续安装。

### macOS

- **系统要求**：**macOS 26.0** 及以上版本，**Apple Silicon (`arm64`)**。（CI 发布包暂不包含 Intel `x64`，Intel Mac 用户可通过 `-r osx-x64` 从源码自行构建。）
- **安装方式**：前往 [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) 下载 `Cirrus-<version>-<build>-arm64.dmg`（附带 `.sha256` 校验文件），打开后将 `Cirrus.app` 拖入 `/Applications`。
- **自动更新**：内置 [Sparkle](https://sparkle-project.org/) 更新框架，支持 EdDSA 签名校验与增量更新。

> **提示**：macOS 发布包目前使用 ad-hoc 签名且未经 Apple 公证。将 `Cirrus.app` 拖入 `/Applications` 后，首次打开前需在终端执行一次以下命令以移除隔离属性：
>
> ```bash
> xattr -dr com.apple.quarantine /Applications/Cirrus.app
> ```

### 应用内更新

Windows 与 macOS 客户端默认均通过 [GitHub Releases](https://github.com/brandonw3612/Cirrus/releases) 检查更新。你可以在应用的 **设置 → 软件更新** 中开启预览版（Pre-release）通道，或配置自定义的静态 HTTP(S) 更新镜像源。

## 从源码构建

### 通用配置（可选）

- **Last.fm 集成**：将 `src/shared/Cirrus.Application/app.config.template.json` 复制为
  `src/shared/Cirrus.Application/app.config.json` 并填入你的 Last.fm `ApiKey` 与 `ApiSecret`。
  该文件已被 Git 忽略且为可选项，不配置也能正常编译。

### Windows

#### 前置要求

请确保你的设备已按照 [Microsoft 文档](https://learn.microsoft.com/en-us/windows/apps/get-started/start-here) 的建议安装了以下工具：

- 已安装 **[Visual Studio 2026](https://visualstudio.microsoft.com/downloads/)**，并包含 **Windows App SDK** 工作负载（用于 IDE 开发）。
- 已安装 **[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)**。

#### 构建步骤

- 日常开发可打开 `Cirrus.Windows.slnx`，在 `Debug` 配置下选择 `x64` 或 `ARM64` 平台进行构建与调试。
- Windows 版 Cirrus 已采用独立非打包（Unpackaged）+ NativeAOT 模式（`WindowsPackageType=None`），不再需要 MSIX 签名证书。如需从命令行发布独立的 Release 版本：

  ```powershell
  dotnet publish src/windows/Cirrus/Cirrus.csproj -c Release -r win-x64 -p:Platform=x64
  ```

  ARM64 设备请改为 `-r win-arm64 -p:Platform=ARM64`。

### macOS (Darwin)

#### 前置要求

- **macOS 26.0** 及以上版本（推荐 Apple Silicon `arm64`；Intel Mac 可通过 `-r osx-x64` 构建）。
- 支持 macOS 26 SDK 的 **Xcode**。
- 已安装 **[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)**。

#### 构建步骤

1. **生成本地 `CirrusCore` Swift 包**（全新克隆仓库后必须先执行此步骤，因为 `lib/` 目录已被 Git 忽略）：

   ```bash
   dotnet publish src/darwin/Cirrus.DarwinBridge/Cirrus.DarwinBridge.csproj \
     -c Debug -r osx-arm64 --self-contained -p:_DotSwiftInAutoPublish=true
   ```

   Intel Mac 请改为 `-r osx-x64`；发布构建请使用 `-c Release`。

2. **配置本地签名（可选）**：

   将 `src/darwin/Cirrus/Config/Local.xcconfig.example` 复制为 `src/darwin/Cirrus/Config/Local.xcconfig`（已被 Git 忽略），
   并填写你的 Apple Developer Team ID（`DEVELOPMENT_TEAM`）。如果没有 Team ID，也可以直接以 ad-hoc 签名进行本地构建。

3. **在 Xcode 中运行**：

   打开 `src/darwin/Cirrus/Cirrus.xcodeproj` 运行 `Cirrus` scheme（修改共享层或桥接层代码时可打开 `Cirrus.Darwin.slnx`）。

## 许可与商业用途

本项目采用 Apache License 2.0 协议授权 — 详见 [LICENSE](LICENSE) 文件。
根据 Apache-2.0 协议，你被允许使用、复制、修改和分发本软件（包括用于商业目的），前提是你必须遵守协议条款（例如，保留版权声明并包含必要的声明）。

作者请求：项目作者恳请在未经明确许可的情况下，不要将本软件用于商业产品或服务。此请求并非法律限制，也不会更改 Apache-2.0 协议本身。如果你计划将本项目用于商业产品，请联系维护者讨论许可事宜或获取明确的商业授权。

## 贡献

欢迎参与贡献！在提交 Issue 或 Pull Request 之前，请阅读本仓库的[贡献指南](CONTRIBUTING.md)。贡献指南解释了如何报告 Bug、提议功能、运行构建和测试以及准备 Pull Request。

快速贡献步骤：

- Fork 本仓库并创建一个特性分支（例如 `feat/<名称>` 或 `fix/<名称>`）。
- 保持你的分支与上游默认分支同步。
- 在提交 PR 前，请在本地运行构建和测试（具体命令请参阅 `CONTRIBUTING.md`）。
- 开启一个 PR 并关联任何相关的 Issue。

## 社区

我们也欢迎你订阅以下 Telegram 频道和讨论组，以获取最新消息、参与讨论或寻求帮助。

<a href="https://t.me/project_cirrus">
  <img alt="Telegram" src="https://img.shields.io/badge/Telegram-频道-lightblue?style=flat&logo=telegram&logoColor=white&labelColor=blue">
</a>
<br/>
<a href="https://t.me/project_cirrus">
  <img alt="Telegram" src="https://img.shields.io/badge/Telegram-讨论组-lightblue?style=flat&logo=telegram&logoColor=white&labelColor=blue">
</a>