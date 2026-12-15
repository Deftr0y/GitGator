<img src="branding/gitgator.svg" alt="GitGator orange gator logo" width="128" />

# GitGator

A free, open-source Git GUI focused on Ubuntu and Linux, starting from
[SourceGit](https://github.com/sourcegit-scm/sourcegit) under the MIT license.

This is an initial development baseline, version 0.1.0. The interface assumes
you work with an AI assistant: it shows what you need to decide and keeps the
technical tools one click away. Colors and shapes follow PeerBrush's warm dark
website and Ubuntu's dark style.

- **Header.** The branch pill shows where you are and switches or creates
  branches. Next to it, one sentence says whether the branch is in sync
  ("2 commits to push", "Up to date", "Only on this computer"). On the right:
  **Fetch**, which becomes **Pull N** once there is something to pull, and
  **Push N**, which only appears while there is something to push (or
  **Publish branch** for a branch the remote has not seen). Clicking a label
  runs it with the usual settings; the small arrow beside it opens the options
  first. Fetch, Pull and Push with options are also under **⋯**.
- **Activity.** Git work runs in the background and the window stays usable.
  A pill in the middle of the header names what is running and counts what is
  waiting; click it for the list, with a cancel button per item. Work that
  needs the same thing waits its turn in the order you asked for it: a Fetch
  clicked during a Push runs right after it. Work that does not overlap starts
  at once, so you can stage and commit while a Push or Fetch is running. A Pull
  uses both the remote and your files, so it waits for either. Failures show
  as a message and do not hold up the next job.
- **Push and Pull dialogs.** A card at the top shows the route (for example
  `main` → `origin/main`), says in one sentence what will move, and shows the
  remote's address. Force push and skipping hooks are folded under Advanced.
  Pull says what happens to uncommitted work; with rebase on, it sets the work
  aside and puts it back by default, because a rebase cannot start otherwise.
- **Sidebar.** Changes, History and your local branches. Stashes, remotes, tags,
  submodules and worktrees sit under **Advanced**, which stays closed until you
  open it. Stashes also appears on its own while something is stashed.
- **Changes.** One list of changed files, one message box, one button. With
  nothing staged the button is **Commit all**. Select files and choose
  **Stage selected** (or Space/Enter, or double-click) to commit only part of
  the work; a **Staged for commit** list appears and the button becomes
  **Commit staged**. **Write with AI** drafts the message from the staged
  changes, staging everything first when nothing is staged; without a provider
  it opens Preferences on the AI page. File previews stay hidden until you
  choose **Preview**. Committing is local; Pull and Push remain separate.
- **History.** Taller rows with message, author and time. The commit ID column
  is off by default and can be turned back on from the column options. The
  detail panel leads with author and message; ID, parents and refs follow as
  reference lines.

Repositories open in tabs. The new tab centers Clone, Open and Terminal actions
above repository search and the saved repository list. After signing in with
GitHub, choose **Clone from GitHub** beside the search box. Search by owner
or repository name, then choose **Clone…** to review the destination folder.
Choose **Local repositories** or press Escape to return to the saved list.

GitGator inherits SourceGit's commit graph, branches, remotes, stash,
merge/rebase, worktrees and optional AI commit-message generation. Less-used
tools are available through menus. The orange gator identity is used throughout
the app. Further AI features are planned.
AI providers are optional and may charge separately. No provider is configured
by default. When you request a message, the provider receives the branch name,
the selected paths and their change types, plus any custom instructions. It can
request staged diffs for those paths. Review the selection before generating a
message, especially if you have local configuration files or credentials staged.
To keep an API key out of `preference.json`, choose the environment variable
option and enter the variable name in the key field.

## Build and run on Ubuntu

Install Git (2.25.1+) and the .NET 10 SDK. The SDK can be installed locally with
Microsoft's dotnet-install script, or from a supported Ubuntu package source.
Use a terminal where `dotnet --info` reports a 10.0 SDK.

```sh
git submodule update --init --recursive
dotnet restore GitGator.slnx
dotnet build GitGator.slnx -c Debug --no-restore
dotnet run --project src/GitGator.csproj --no-build
```

The executable is `src/bin/Debug/net10.0/GitGator`.
For a managed Release build, use `-c Release -p:DisableAOT=true`.
Run `dotnet run --project tests/GitGator.Tests.csproj --no-build` after the
Debug build to exercise local Git operations in disposable repositories.

On Ubuntu, `./build/scripts/package.linux.sh` builds a Debian package in
`build/`. The installed app needs the .NET 10 runtime. See the
[build instructions](build/README.md) for architecture options and dependencies.

## Build and run on Windows

Install [Git for Windows](https://git-scm.com/download/win) (it brings Git
Credential Manager, which GitGator uses for HTTPS sign-in) and the .NET 10 SDK
(`winget install Microsoft.DotNet.SDK.10`). Then, in PowerShell:

```powershell
git submodule update --init --recursive
dotnet restore GitGator.slnx
dotnet build GitGator.slnx -c Debug --no-restore
dotnet run --project src/GitGator.csproj --no-build
```

To make a self-contained folder and zip, run
`./build/scripts/package.win.ps1` (add `-Runtime win-arm64` for ARM). It writes
`build\GitGator\GitGator.exe` and `build\gitgator_<version>.<runtime>.zip`.
Settings live in `%APPDATA%\GitGator`; an empty `data` folder next to
`GitGator.exe` keeps them there instead (portable mode). For **Sign in with
GitHub**, install the GitHub CLI with `winget install GitHub.cli`.

## Signing in

When Git needs to sign in over HTTPS, GitGator opens a **Connect an account**
window instead of a bare password box. The same window is in the gator menu
under **Accounts and sign-in…**.

- **Sign in with GitHub** opens your browser on GitHub's device page with the
  one-time code already copied. It uses the
  [GitHub CLI](https://github.com/cli/cli/blob/trunk/docs/install_linux.md)
  (`gh`), asks for the `workflow` scope so pushes may include
  `.github/workflows`, and runs `gh auth setup-git` so Git keeps using the
  sign-in. Git's follow-up password question is then answered from `gh`.
  Opened from the menu while signed in, the GitHub card shows the account and
  which name and email your commits use. **Use my GitHub name and picture**
  sets Git's global name to your username and its email to your GitHub
  address (`ID+username@users.noreply.github.com`), which is how GitHub
  connects new commits to your account and shows your picture. Commits made
  earlier keep their author; adding their email to your GitHub account
  connects those too.
- **Sign in with Bitbucket** opens Atlassian's API token page; paste the token
  back into the window. Bitbucket has no browser sign-in GitGator can use.
- **Use an SSH key** opens the SSH key manager, the host's SSH settings page,
  and can switch the repository's remotes for that host to SSH.
- **Enter a username and token** works with any server.

With `gh` installed, you can also sign in from a terminal. To match the app’s requested scope, run

```sh
gh auth login --hostname github.com --git-protocol https --web --scopes workflow
gh auth setup-git --hostname github.com
```

Git's author name and email are separate settings and must also be set
before creating commits.

## App identity and storage

The app, executable, assembly and solution are named GitGator. Internal C#
namespaces remain SourceGit to reduce upstream merge conflicts.
Linux uses `${XDG_CONFIG_HOME:-~/.config}/GitGator` for settings and
`${XDG_CACHE_HOME:-~/.cache}/GitGator` for cache and logs. Windows and macOS
also use a separate GitGator directory. Existing SourceGit data is not migrated.
Repository-specific settings use `gitgator.*` files inside `.git`.

SourceGit update prompts are disabled. CI builds and runs the regression
suite on Ubuntu and Windows. It keeps the Debian package and Windows zip
as build artifacts for 14 days. Publishing a release is a separate step.

## Initial priorities

1. Validate the inherited interface on Ubuntu with X11 and Wayland, and on Windows.
2. Refine onboarding around GitGator's orange gator identity.
3. Validate package install, upgrade and removal on clean Ubuntu systems.
4. Design opt-in AI assistance with clear controls over submitted repository data.

## License and credits

[MIT](LICENSE). Based on SourceGit v2026.23; see [attribution](NOTICE.md),
[third-party notices](THIRD-PARTY-LICENSES.md), and the retained Git history.
