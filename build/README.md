# Building GitGator on Ubuntu / Linux

Use .NET SDK 10.0.100 or a newer 10.0 feature band (global.json), Git 2.25.1+,
and the pinned AvaloniaEdit submodule. Package restore requires NuGet access.

```sh
git submodule update --init --recursive
dotnet restore GitGator.slnx
dotnet build GitGator.slnx -c Debug --no-restore
dotnet run --project tests/GitGator.Tests.csproj --no-build
dotnet run --project src/GitGator.csproj --no-build
dotnet build GitGator.slnx -c Release -p:DisableAOT=true
```

Linux desktop runtime dependencies include libx11-6, libice6, libsm6,
libfontconfig1, the distribution's libicu and OpenSSL libraries, and zlib1g.
Install xdg-utils for opening files, folders and links. Configure a Git credential
helper (such as Git Credential Manager or libsecret) for HTTPS remotes as needed.

For a self-contained managed Linux x64 directory:

```sh
dotnet publish src/GitGator.csproj -c Release -r linux-x64 --self-contained true -p:DisableAOT=true -o artifacts/linux-x64
```

Native AOT is inherited from upstream and enabled for Release publishing unless
DisableAOT=true. It additionally requires clang and zlib1g-dev on Ubuntu.
A successful managed build does not validate AOT or a distributable package.

## Regression tests

Run `python3 build/scripts/check-resources.py` to check AXAML syntax, duplicate
translation keys, format arguments and literal resource references. It uses
the Python standard library and leaves translations unchanged.

The test runner creates disposable repositories and supplies its own Git
identity. It needs Git on PATH. It does not contact a hosting provider, change
global Git settings or require a display server. The managed Release checks
match CI.

```sh
dotnet restore GitGator.slnx -p:Configuration=Release -p:DisableAOT=true
dotnet build GitGator.slnx -c Release -p:DisableAOT=true --no-restore
dotnet run --project tests/GitGator.Tests.csproj -c Release -p:DisableAOT=true --no-build
```

## Ubuntu package

Run `./build/scripts/package.linux.sh` with the .NET 10 SDK, Git and
`dpkg-deb` installed. The script chooses the build machine’s architecture by
default. Set `RUNTIME=linux-x64` or `RUNTIME=linux-arm64` to target a specific
architecture. It publishes to a temporary directory and produces
`build/gitgator_<version>_<arch>.deb`, where the architecture is `amd64` or
`arm64`. No installation or root access is needed to build the package.

The package uses the distribution’s `dotnet-runtime-10.0` package. It installs
the app under `/opt/gitgator`, a launcher at `/usr/bin/GitGator`, a desktop
entry and icons. Use `GitGator --version` to check the installed version
without opening a window.

For Windows packaging, see the [Windows instructions](../README.md#build-and-run-on-windows).
The macOS script and the original [Linux script](../docs/upstream/package.linux.sh)
still target SourceGit. The release workflows in `docs/upstream/workflows` are
archived references.

## Local desktop entry and icon

Once `GitGator` is on PATH, install the development launcher and its orange
gator icon for your account:

```sh
install -Dm644 packaging/linux/io.github.Deftr0y.GitGator.desktop "$HOME/.local/share/applications/io.github.Deftr0y.GitGator.desktop"
install -Dm644 packaging/linux/gitgator.png "$HOME/.local/share/icons/hicolor/512x512/apps/io.github.Deftr0y.GitGator.png"
install -Dm644 branding/gitgator.svg "$HOME/.local/share/icons/hicolor/scalable/apps/io.github.Deftr0y.GitGator.svg"
```

The [branding source and export instructions](../branding/README.md) describe
how to regenerate the in-app PNG, window ICO, and Linux icon from the same SVG.
