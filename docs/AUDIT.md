# GitGator repository audit

**12 December 2026 · Baseline `77691edf`**

## Scope

The checkout contained 826 tracked entries, including 511 C# files and 168
AXAML files. The local history runs from `38227b1d` (3 July 2020) through
`77691edf` (24 November 2026). All 6,053 commits reachable from local refs
were reachable from HEAD. Of these, 6,046 were already in the SourceGit
history at `c0f40a2e`. The remaining seven include the GitGator fork changes.

The review used commit and path inventories, automated searches across the
5,703 non-merge patches, and first-parent file statistics for 350 merges.
Targeted manual review followed changes to Git commands, their callers,
credential handling, AI requests, preferences and distribution scripts.
The history scan was automated. Manual review focused on operations that
could lose work, expose data, hang the app or report a false success.

The separate AvaloniaEdit scan covered 1,437 locally reachable commits
(1,009 non-merge patches and 428 merges). Of these, 1,324 are ancestors
of the pinned version, including the pin itself. I checked the fork’s handling
of line endings (`11bf2b6`) and its guard against invalid visual lines
(`ddf00a91`, pinned by GitGator in `066b8d28`). The submodule passed its
integrity check and built without changing its checkout.

## Findings and changes

| Area | History to inspect | What changed |
| --- | --- | --- |
| Rebase recovery | `d1d913aa`, `8e17ff08` | A later cleanup reintroduced recursive deletion after an abort attempt. Git now owns both rebase directories. A failed abort keeps GitGator’s plan too. |
| Discard | `029fd693`, `4c4af6ef`, `1ca86ad4`, `82cedf85` | Use Git’s ignore and nested-repository protections. Restore selected unstaged edits from the index. Reject stale intent-to-add selections before removing files. The full tracked reset still discards staged work when selected. |
| Paths and amend | `9be50eb8`, `8c772f28`, `e30ed896` | Use literal paths, NUL-delimited records and streamed input. Restore the parent’s index entries on amend, including the source of a rename and executable bits. |
| Status and background work | `8190a8ff`, `d51cd410`, `bc196738`, `a335dae9` | Count changes independently of branch headers. Drain both Git output streams. Wait for termination, preserve queue order, propagate failures and stop a commit if staging fails. |
| Stashes and remote branches | `582c1a22`, `a335dae9` | Verify selected stash identities before destructive operations. Distinguish a missing remote branch from a failed lookup. Check the exact branch ref and use the intended remote. |
| Cleanup and exports | `fa2eb0cd`, `1d037c7c` | Respect Git’s configured pruning grace period. Preserve binary content and existing files on failed exports. Handle the expected diff exit code for new files. |
| Credentials and settings | `29bfcd4e`, `77691edf` | Scope the encrypted askpass handoff to one Git process and credential target. Mask HTTP URL credentials in command logs. Use private Unix permissions for new preferences and honor new XDG directories. |
| AI commit messages | `f547ea86`, `9ada4e12`, `956e4203` | Omit the checkout’s absolute path from the prompt. Accept only selected paths for diff requests and derive rename sources locally. Cancel superseded generations. |
| Packaging and resources | `c0f40a2e`, `77691edf` | Build a framework-dependent GitGator Debian package, preserve upstream instructions, bundle notices, protect Windows portable data and check translation placeholders in CI. |

## Verification and limits

- `git fsck --full --no-dangling` and `git diff --check` passed.
- The managed Release build on Linux x64 used .NET SDK 10.0.403 and Git
  2.53.0 and produced zero warnings or errors. All 16 [regression groups](../tests/Program.cs)
  passed with disposable repositories, including local remotes and simulated
  AI tool requests.
- A headless Avalonia smoke test rendered About and the sign-in dialog with
  an isolated configuration, checking the version and a non-default port.
- The Linux x64 Debian package was built and extracted. The desktop entry,
  launcher link, bundled notices and Skia library were checked. The extracted
  executable reported `GitGator 0.1.0` with `--version`.
- The [resource check](../build/scripts/check-resources.py) parsed all 168
  AXAML files and checked 17 locale dictionaries and 970 distinct literal
  references. Dynamic keys and the quality of translations still need review.
- See the [build guide](../build/README.md) for reproducible commands.
  Local restore used cached packages. Live NuGet advisory data was unavailable.

Before distribution, exercise a real desktop session, hosted sign-in, Git
LFS, Windows cancellation, macOS, native AOT and a clean package install,
upgrade and removal. No credentials or repository contents were sent to a
hosting or AI provider during the tests. Outside processes can still modify
Git state between a check and the command that uses it. API keys entered
directly remain in the preferences JSON. Use the environment variable option
to avoid storing the key there.

**December 24, 2026 update:** the built-in AI commit-message integration,
including provider settings and SDKs, has been removed from current source.
The AI observations above describe the historical audited revision only.
