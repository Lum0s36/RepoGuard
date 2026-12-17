# RepoGuard

Windows desktop tool (WPF, .NET 10) that scans a GitHub repository for malicious code and prompt injection **before** it reaches your sources folder or Visual Studio.

Nothing from the repository is built, executed or opened until the scan is clean (or you accept the remaining warnings).

## How it works

1. **Stage 1, online scan:** reads the file tree, scripts, project files, workflows and the latest Actions runs through the GitHub API. Nothing is written to disk.
2. **Stage 2, clone scan:** bare clone into a temp folder (no checkout, so no hooks, filters or path tricks), then a scan of the working tree and the git history.
3. **Result view:** findings by severity and detection group, with file path, snippet, copy button and optional translation to English. Export as Markdown report.
4. **Install:** if nothing blocks, the repo is cloned (or forked, with an `upstream` remote) into your sources folder and opened in Visual Studio.

A blocking finding deletes the temp clone and disables the install for that repo.

## Detection groups

1. Command execution (process start, shells, build events, npm scripts, CI files)
2. Download, network and obfuscation
3. Secret access (blocking)
4. Persistence and system changes (blocking)
5. Prompt injection: hidden instructions, invisible Unicode, non-English text in docs, comments and configs

Gitleaks and Semgrep are used when available. Missing tools are only installed after your consent.

## Usage

Run `repoguard.exe` for the UI, or use the console mode:

```
repoguard --console [--url <github-url>] [--mode clone|fork] [--yes] [--install-tools]
```

Exit codes: `0` ok, `1` error, `2` blocked by findings, `3` cancelled.

A GitHub token is only needed for private repositories and forking. A fine-grained token needs `Contents: Read-only` and `Metadata: Read-only`. It is stored encrypted with DPAPI.

## Build

```
dotnet build RepoGuard.sln
dotnet test RepoGuard.sln
```

## Release

The **Build & Release** workflow (`.github/workflows/build-release.yml`) is started manually from the Actions tab. It runs the tests, publishes a self-contained single-file `win-x64` build and attaches it as a zip to a new GitHub release. Leave `version` empty to raise the version in `Directory.Build.props` automatically (`bump`: patch, minor or major).

## License

Third-party licenses: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

[PolyForm Noncommercial 1.0.0](LICENSE). Free to use, modify and share for non-commercial purposes; commercial use is not permitted.
