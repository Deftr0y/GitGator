using System.Diagnostics;
using SourceGit;
using SourceGit.Commands;
using GitCredentialPrompt = SourceGit.Models.GitCredentialPrompt;
using JobQueue = SourceGit.ViewModels.JobQueue;
using JobNeeds = SourceGit.ViewModels.JobNeeds;
using Repository = SourceGit.ViewModels.Repository;
using RebaseInProgress = SourceGit.ViewModels.RebaseInProgress;
using OS = SourceGit.Native.OS;

// Keep all Git writes and configuration isolated from the developer's checkout.
var root = Directory.CreateTempSubdirectory("GitGator tests ");
try
{
    foreach (var key in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_OBJECT_DIRECTORY" })
        Environment.SetEnvironmentVariable(key, null);
    Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
    Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", Path.Combine(root.FullName, "global.config"));
    Environment.SetEnvironmentVariable("GIT_CONFIG_COUNT", "0");
    Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "GitGator Test");
    Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "test@example.invalid");
    Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "GitGator Test");
    Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "test@example.invalid");
    Environment.SetEnvironmentVariable("SSH_ASKPASS_REQUIRE", "never");
    OS.GitExecutable = "git";

    var tests = new (string Name, Func<string, Task> Run)[]
    {
        (nameof(LiteralPaths), LiteralPaths),
        (nameof(RenameAndAmend), RenameAndAmend),
        (nameof(DiscardBoundaries), DiscardBoundaries),
        (nameof(RepositoryCounts), RepositoryCounts),
        (nameof(FailedCommands), FailedCommands),
        (nameof(RebaseRecovery), RebaseRecovery),
        (nameof(JobOrdering), JobOrdering),
        (nameof(StashIdentity), StashIdentity),
        (nameof(CredentialScope), CredentialScope),
        (nameof(GitHubPicker), GitHubPicker),
        (nameof(AssistantScope), AssistantScope),
        (nameof(Exports), Exports),
        (nameof(ConcurrentOutput), ConcurrentOutput),
        (nameof(LargeStatus), LargeStatus),
        (nameof(RemoteBranches), RemoteBranches),
        (nameof(Preferences), Preferences),
        (nameof(InFlightCancellation), InFlightCancellation),
    };
    foreach (var (name, run) in tests)
    {
        var repo = root.CreateSubdirectory(name).FullName;
        Git(repo, "init", "-q");
        await run(repo).WaitAsync(TimeSpan.FromSeconds(30));
        Console.WriteLine($"PASS {name}");
    }
}
finally
{
    // Git marks loose objects read-only on Windows.
    if (OperatingSystem.IsWindows())
    {
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
            file.IsReadOnly = false;
    }
    root.Delete(true);
}

static string Git(string repo, params string[] args)
{
    var start = new ProcessStartInfo("git") { WorkingDirectory = repo, RedirectStandardOutput = true, UseShellExecute = false };
    foreach (var arg in args)
        start.ArgumentList.Add(arg);
    using var process = Process.Start(start);
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    Check(process.ExitCode == 0, $"git {string.Join(' ', args)} failed");
    return output;
}

static Task GitHubPicker(string _)
{
    var repos = SourceGit.Models.GitHubCli.ParseRepositories(
        "me/My.Project\ttrue\r\nteam/My.Project\tfalse\nME/my.project\ttrue\n" +
        "bad/../name\ttrue\nuser/..\tfalse\nunknown\ninvalid/name\tinvalid\n");
    Check(repos.Count == 2, "Ignore duplicates and malformed rows without merging different owners");
    Check(repos[0].IsPrivate && !repos[1].IsPrivate, "Preserve visibility and API ordering");
    Check(repos[0].CloneUrl == "https://github.com/me/My.Project.git", "Build a clean HTTPS clone URL");
    Check(repos[1].Matches(" TEAM/ ") && repos[1].Matches("project") && !repos[1].Matches("me/"), "Filter owner or name");
    Check(SourceGit.Models.GitHubCli.ParseRepositories("").Count == 0, "Handle an empty account");
    return Task.CompletedTask;
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static async Task LiteralPaths(string repo)
{
    var files = new List<string> { " leading space", "[ab].txt", "a.txt", "-option", "é 文件" };
    if (!OperatingSystem.IsWindows())
        files.AddRange(["line\nbreak", "a\tb", "literal*", "\"double\"", "colon:", ":(exclude)file", "back\\\"slash", "tail\\"]);

    foreach (var name in files)
        File.WriteAllText(Path.Combine(repo, name), name);
    var changes = await new QueryLocalChanges(repo).GetResultAsync();
    Check(changes.Count == files.Count && files.All(name => changes.Any(c => c.Path == name)), "Untracked names changed");
    Check(await new Add(repo, ["[ab].txt"]).ExecAsync(), "Failed to stage the literal pattern");
    Check(Git(repo, "ls-files", "-z") == "[ab].txt\0", "Stage included a different file");
    Check(await new Reset(repo, ["[ab].txt"]).ExecAsync(), "Unstage on unborn branch");
    Check(Git(repo, "ls-files").Length == 0, "Index should be empty");
    Check(await new Add(repo, files).ExecAsync(), "Stage unusual names");
    Git(repo, "commit", "-qm", "root");
    var tree = await new QueryRevisionFileNames(repo, "HEAD").GetResultAsync();
    var objects = await new QueryRevisionObjects(repo, "HEAD", null).GetResultAsync();
    Check(files.All(name => tree.Contains(name) && objects.Any(o => o.Path == name)), "Revision tree changed paths");

    foreach (var name in files)
        File.AppendAllText(Path.Combine(repo, name), "modified");
    Check(await new Restore(repo, ["[ab].txt"]).ExecAsync(), "Restore one file");
    Check(File.ReadAllText(Path.Combine(repo, "a.txt")).EndsWith("modified"), "Restore modified a sibling");
    Check(await new Add(repo, files).ExecAsync(), "Stage modifications");
    Check(await new Reset(repo, files).ExecAsync(), "Unstage modifications");
    Check(await new Restore(repo, files).ExecAsync(), "Restore modifications");
    Check(Git(repo, "status", "--porcelain").Length == 0, "Unexpected changes after restore");
    foreach (var name in files)
    {
        var size = await new QueryFileSize(repo, name, "HEAD").GetResultAsync();
        Check(size == new FileInfo(Path.Combine(repo, name)).Length, $"Wrong size for {name}");
    }
}

static async Task RenameAndAmend(string repo)
{
    var before = OperatingSystem.IsWindows() ? "old name" : "old -> name";
    var after = OperatingSystem.IsWindows() ? "new name" : " new\tname\n";
    File.WriteAllText(Path.Combine(repo, before), "content");
    Git(repo, "add", ".");
    Git(repo, "update-index", "--chmod=+x", before);
    Git(repo, "commit", "-qm", "initial");
    Git(repo, "mv", before, after);
    var rename = (await new QueryLocalChanges(repo).GetResultAsync()).Single();
    Check(rename.Path == after && rename.OriginalPath == before, "Incorrect rename in status");
    Git(repo, "commit", "-qm", "rename");
    var diff = (await new CompareRevisions(repo, "HEAD^", "HEAD").ReadAsync()).Single();
    Check(diff.Path == after && diff.OriginalPath == before, "Incorrect rename in diff");
    var history = await new QueryFileHistory(repo, after, "HEAD").GetResultAsync();
    Check(history.Count == 2 && history[0].OriginalPath == before && history[1].Path == before, "Lost rename history");
    var amend = new QueryStagedChangesWithAmend(repo).GetResult().Single();
    Check(await new Reset(repo, [amend.Path, amend.OriginalPath], amend.DataForAmend.ParentSHA).ExecAsync(), "Amend reset failed");
    Check(Git(repo, "write-tree") == Git(repo, "rev-parse", "HEAD^^{tree}"), "Amend lost the file or executable bit");
}

static async Task DiscardBoundaries(string repo)
{
    File.WriteAllText(Path.Combine(repo, ".gitignore"), "*.ignored\n");
    File.WriteAllText(Path.Combine(repo, "tracked"), "base");
    Git(repo, "add", ".");
    Git(repo, "commit", "-qm", "initial");
    File.WriteAllText(Path.Combine(repo, "tracked"), "staged");
    Git(repo, "add", "tracked");
    File.WriteAllText(Path.Combine(repo, "tracked"), "unstaged");
    var changes = await new QueryLocalChanges(repo).GetResultAsync();
    Check(await SourceGit.Commands.Discard.ChangesAsync(repo, changes, null), "Discard failed");
    Check(File.ReadAllText(Path.Combine(repo, "tracked")) == "staged", "Discard lost the staged edit");

    File.WriteAllText(Path.Combine(repo, "[ab]"), "selected");
    File.WriteAllText(Path.Combine(repo, "a"), "unselected");
    var selected = (await new QueryLocalChanges(repo).GetResultAsync()).Find(c => c.Path == "[ab]");
    Check(await SourceGit.Commands.Discard.ChangesAsync(repo, [selected], null), "Discard untracked file");
    Check(!File.Exists(Path.Combine(repo, "[ab]")) && File.Exists(Path.Combine(repo, "a")), "Discard changed the wrong file");

    File.WriteAllText(Path.Combine(repo, "pending"), "keep");
    Git(repo, "add", "-N", "pending", "a");
    var pending = (await new QueryLocalChanges(repo).GetResultAsync()).Where(c => c.WorkTree == SourceGit.Models.ChangeState.Added).ToList();
    Check(pending.Count == 2, "Expected two intent-to-add entries");
    Git(repo, "add", "pending");
    Check(!await SourceGit.Commands.Discard.ChangesAsync(repo, pending, null), "Accepted a stale discard");
    Check(Git(repo, "show", ":pending") == "keep" && File.Exists(Path.Combine(repo, "a")), "Stale discard removed a file");
    Check(await SourceGit.Commands.Discard.ChangesAsync(repo, [pending.Single(c => c.Path == "a")], null), "Discard intent-to-add");
    Check(!File.Exists(Path.Combine(repo, "a")), "Intent-to-add file remained");

    var nested = Directory.CreateDirectory(Path.Combine(repo, "nested")).FullName;
    Git(nested, "init", "-q");
    File.WriteAllText(Path.Combine(nested, "keep"), "keep");
    File.WriteAllText(Path.Combine(repo, "keep.ignored"), "ignored");
    Check(await SourceGit.Commands.Discard.AllAsync(repo, false, true, false, null), "Clean failed");
    Check(File.Exists(Path.Combine(nested, "keep")) && File.Exists(Path.Combine(repo, "keep.ignored")), "Clean crossed repository or ignore boundary");
    Check(Git(repo, "show", ":tracked") == "staged", "Clean changed the index");
}

static async Task RepositoryCounts(string repo)
{
    File.WriteAllText(Path.Combine(repo, "one"), "1");
    var status = await new QueryRepositoryStatus(repo).GetResultAsync();
    Check(status.LocalChanges == 1, "Unborn branch count");
    Git(repo, "add", ".");
    Git(repo, "commit", "-qm", "initial");
    Git(repo, "checkout", "--detach", "-q");
    File.WriteAllText(Path.Combine(repo, "two"), "2");
    status = await new QueryRepositoryStatus(repo).GetResultAsync();
    Check(status.LocalChanges == 1 && status.CurrentBranch.StartsWith('('), "Detached HEAD count");
}

static async Task FailedCommands(string repo)
{
    Git(repo, "commit", "--allow-empty", "-qm", "initial");
    Check(!await new Add(repo, ["missing"]).ExecAsync(), "Staging error reported as success");
    Check(!await new Reset(repo, Array.Empty<string>()).ExecAsync(), "Empty selection ran reset");
    Check(!await new SourceGit.Commands.Commit(repo, "empty", false, false, false, false, false).RunAsync(), "Implicit empty commit");
    Check(await new SourceGit.Commands.Commit(repo, "empty", false, false, false, false, true).RunAsync(), "Explicit empty commit");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    Check(!await new Command { WorkingDirectory = repo, Args = "branch unexpected", CancellationToken = cancelled.Token }.ExecAsync(), "Cancellation reported success");
    Check(!Git(repo, "branch", "--list").Contains("unexpected"), "Cancelled command ran");
}

static async Task RebaseRecovery(string repo)
{
    var gitDir = Path.Combine(repo, ".git");
    var model = new Repository(false, repo, gitDir);
    var state = Directory.CreateDirectory(Path.Combine(gitDir, "rebase-apply"));
    var sentinel = Path.Combine(state.FullName, "rebasing");
    File.WriteAllText(sentinel, "");
    File.WriteAllText(Path.Combine(state.FullName, "head-name"), "refs/heads/topic");
    var plan = Path.Combine(gitDir, "gitgator.interactive_rebase");
    File.WriteAllText(plan, "plan");
    var rebase = new RebaseInProgress(model);
    Check(rebase.HeadName == "topic", "Wrong rebase backend");
    Check(!await rebase.AbortAsync(null), "Incomplete rebase should fail to abort");
    Check(File.Exists(sentinel) && File.Exists(plan), "Failed abort deleted recovery state");
}

static async Task JobOrdering(string repo)
{
    JobQueue.SuccessLinger = JobQueue.FailureLinger = TimeSpan.Zero;
    var queue = new JobQueue();
    var gate = new TaskCompletionSource<bool>();
    var first = queue.Enqueue("remote", JobNeeds.Remote, _ => gate.Task);
    var both = queue.Enqueue("both", JobNeeds.All, _ => Task.FromResult(false));
    var later = queue.Enqueue("local", JobNeeds.Local, _ => Task.FromResult(true));
    Check(first.IsRunning && both.IsQueued && later.IsQueued, "Overtook an earlier operation");
    queue.Cancel(both);
    Check(!await both.Completion && await later.Completion && first.IsRunning, "Cancellation did not free the local slot");
    var pending = Enumerable.Range(0, 200).Select(i => queue.Enqueue(i.ToString(), JobNeeds.Remote, _ => Task.FromResult(true))).ToList();
    gate.SetResult(false);
    Check(!await first.Completion && (await Task.WhenAll(pending.Select(j => j.Completion))).All(ok => ok), "Failure blocked later jobs");
    Check(!queue.IsActive && !queue.HasJobs, "Queue did not drain");
}

static async Task StashIdentity(string repo)
{
    var selected = Path.Combine(repo, "[ab].txt");
    var other = Path.Combine(repo, "a.txt");
    File.WriteAllText(selected, "initial");
    File.WriteAllText(other, "initial");
    Git(repo, "add", ".");
    Git(repo, "commit", "-qm", "start");
    File.WriteAllText(selected, "changed");
    File.WriteAllText(other, "unrelated");
    var stash = new Stash(repo);
    Check(await stash.PushAsync("chosen", new[] { "[ab].txt" }, false), "Selected stash failed");
    Check(File.ReadAllText(selected) == "initial" && File.ReadAllText(other) == "unrelated", "Stash affected a sibling");
    var original = (await new QueryStashes(repo).GetResultAsync()).Single();
    var temporary = await stash.PushTemporaryAsync("temporary");
    Check(temporary != null && !await stash.DropAsync(original), "Stale selection dropped the wrong stash");
    Check(await stash.PushTemporaryAsync("no-op") == null, "No-op incorrectly claimed a user stash");
    Check(await stash.PopAsync(temporary), "Could not restore temporary stash");
    Check(File.ReadAllText(other) == "unrelated" && Git(repo, "rev-parse", "refs/stash").Trim() == original.SHA, "Unexpected stash contents");
}

static async Task CredentialScope(string repo)
{
    Check(GitCredentialPrompt.Parse("Password for 'https://github.com': ").IsGitHub, "Expected GitHub prompt");
    Check(!GitCredentialPrompt.Parse("Password for 'http://github.com': ").IsGitHub, "Plain HTTP should not use GitHub sign-in");
    Check(!GitCredentialPrompt.Parse("Password for 'https://github.com:8443': ").IsGitHub, "Unexpected GitHub port");
    Check(GitCredentialPrompt.Parse("Enter passphrase for key") == null, "SSH passphrase treated as HTTPS");

    Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", repo);
    var key = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    Environment.SetEnvironmentVariable("GITGATOR_ASKPASS_KEY", key);
    var prompt = GitCredentialPrompt.Parse("Username for 'https://example.invalid:8443/repo': ");
    prompt.StashSecret("a@b", "test-only-value");
    const string followUp = "Password for 'https://a%40b@example.invalid:8443/repo': ";
    Check(!GitCredentialPrompt.TryAnswerSilently(followUp.Replace("8443", "8444"), out _), "Credential crossed ports");
    Check(!GitCredentialPrompt.TryAnswerSilently(followUp.Replace("/repo", "/other"), out _), "Credential crossed paths");
    Environment.SetEnvironmentVariable("GITGATOR_ASKPASS_KEY", new string('0', 64));
    Check(!GitCredentialPrompt.TryAnswerSilently(followUp, out _), "Credential crossed operations");
    Environment.SetEnvironmentVariable("GITGATOR_ASKPASS_KEY", key);
    Check(GitCredentialPrompt.TryAnswerSilently(followUp, out var answer) && answer == "test-only-value", "Missing credential");
    Check(!GitCredentialPrompt.TryAnswerSilently(followUp, out _), "Credential was reusable");
    Environment.SetEnvironmentVariable("GITGATOR_ASKPASS_KEY", null);

    var log = new TestLog();
    var command = new Command { WorkingDirectory = repo, Args = "check-ref-format https://name:test-only-value@example.invalid/repo", Log = log };
    await command.ExecAsync();
    Check(log.Lines.All(l => !l.Contains("test-only-value")), "URL credential appeared in log");
}

static async Task AssistantScope(string repo)
{
    File.WriteAllText(Path.Combine(repo, "[ab]"), "included");
    File.WriteAllText(Path.Combine(repo, "a"), "unselected");
    Git(repo, "add", ".");
    var paths = new Dictionary<string, string>(StringComparer.Ordinal) { ["[ab]"] = "" };

    async Task<string> Request(string arguments)
    {
        var call = OpenAI.Chat.ChatToolCall.CreateFunctionToolCall("test", "GetDetailChangesInFile", BinaryData.FromString(arguments));
        var result = await SourceGit.AI.ChatTools.ProcessAsync(call, repo, paths, null, null, CancellationToken.None);
        return result.Content[0].Text;
    }

    var diff = await Request("""{"file":"[ab]","originalFile":"a"}""");
    Check(diff.Contains("included") && !diff.Contains("unselected"), "Assistant diff included another file");
    Check(!(await Request("""{"file":"a"}""")).Contains("unselected"), "Assistant read an unselected file");
    Check(!(await Request("""{"file":"."}""")).Contains("included"), "Assistant read the whole index");
}

static async Task Exports(string repo)
{
    var path = Path.Combine(repo, "binary");
    var data = new byte[] { 1, 0, 255, 42 };
    File.WriteAllBytes(path, data);
    File.WriteAllText(Path.Combine(repo, "second"), "second");
    var changes = await new QueryLocalChanges(repo).GetResultAsync();
    var patch = Path.Combine(repo, "changes.patch");
    Check(await SaveChangesAsPatch.ProcessLocalChangesAsync(repo, changes, true, patch), "Untracked patch failed");
    Check(File.ReadAllText(patch).Contains("GIT binary patch") && File.ReadAllText(patch).Contains("+second"), "Incomplete patch");
    Git(repo, "add", "binary");
    Git(repo, "commit", "-qm", "binary");
    var saved = Path.Combine(repo, "saved");
    Check(await SaveRevisionFile.RunAsync(repo, "HEAD", "binary", saved), "Export failed");
    Check(File.ReadAllBytes(saved).SequenceEqual(data), "Binary content changed");
    Check(!await SaveRevisionFile.RunAsync(repo, "HEAD", "missing", saved), "Export of absent blob succeeded");
    Check(File.ReadAllBytes(saved).SequenceEqual(data), "Failed export truncated the destination");
}

static async Task ConcurrentOutput(string repo)
{
    // Exceed the stderr pipe's capacity before emitting the last stdout line.
    var config = Path.Combine(repo, ".git", "config");
    File.AppendAllText(config, "\n[alias]\n\tlarge-output = \"!i=0; while test $i -lt 4096; do echo warning-warning-warning-warning >&2; i=$((i+1)); done; echo complete\"\n");
    var query = new TestQuery { WorkingDirectory = repo, Args = "large-output" };
    var result = await query.ReadAsync();
    Check(result.IsSuccess && result.StdOut.Trim() == "complete" && result.StdErr.Length > 100000, "Pipe drain failed");
}

static async Task LargeStatus(string repo)
{
    var names = Enumerable.Range(0, 256).Select(i => $"{i:D4} résumé {new string('x', 40)}").ToList();
    foreach (var name in names)
        File.WriteAllText(Path.Combine(repo, name), "1");
    var changes = await new QueryLocalChanges(repo).GetResultAsync();
    Check(changes.Select(c => c.Path).SequenceEqual(names), "Lost or duplicated names across read buffers");
    Check(await new Add(repo, names).ExecAsync(), "Large stage failed");
    Git(repo, "commit", "-qm", "initial");
    Check((await new QueryRevisionFileNames(repo, "HEAD").GetResultAsync()).SequenceEqual(names), "Large tree was truncated");
}

static async Task RemoteBranches(string repo)
{
    Git(repo, "commit", "--allow-empty", "-qm", "base");
    Git(repo, "tag", "topic");
    Git(repo, "branch", "folder/topic");
    var remote = new SourceGit.Models.Remote { Name = "." };
    var branch = new SourceGit.Models.Branch { Name = "topic" };
    Check(await new DoesBranchExistOnRemote(repo, remote, branch).GetResultAsync() == false, "Tag or suffix matched branch");
    Git(repo, "branch", "topic");
    Check(await new DoesBranchExistOnRemote(repo, remote, branch).GetResultAsync() == true, "Missed existing branch");
    remote.Name = "./missing";
    Check(await new DoesBranchExistOnRemote(repo, remote, branch).GetResultAsync() == null, "Unreachable remote treated as missing branch");
}

static Task Preferences(string repo)
{
    OS.SetShellOrTerminal(null);
    Check(OS.ShellOrTerminal.Length == 0 && OS.ShellOrTerminalArgs.Length == 0, "Clearing terminal failed");
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    if (!OperatingSystem.IsWindows() && home.Length > 1)
        Check(OS.GetRelativePathToHome(home + "-other") == home + "-other", "Home abbreviation crossed directory boundary");

    if (OperatingSystem.IsLinux())
    {
        Environment.SetEnvironmentVariable("APPIMAGE", null);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(repo, "config"));
        Environment.SetEnvironmentVariable("XDG_CACHE_HOME", Path.Combine(repo, "cache"));
        OS.SetupBasicDirectories();
        Check(OS.BasicDirectories.ConfigDir == Path.Combine(repo, "config", "GitGator"), "Ignored a new XDG config directory");
        Check(OS.BasicDirectories.CacheDir == Path.Combine(repo, "cache", "GitGator"), "Ignored a new XDG cache directory");
        var preferences = SourceGit.ViewModels.Preferences.Instance;
        preferences.SetCanModify();
        preferences.Save();
        var settings = Path.Combine(OS.BasicDirectories.ConfigDir, "preference.json");
        Check(File.GetUnixFileMode(settings) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "Settings file is not private");
    }
    return Task.CompletedTask;
}

static async Task InFlightCancellation(string repo)
{
    if (OperatingSystem.IsWindows())
        return; // Windows console signalling requires a separate interactive smoke test.

    Git(repo, "config", "alias.wait-for-test", "!echo ready > started; sleep 15");
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var command = new Command { WorkingDirectory = repo, Args = "wait-for-test", CancellationToken = cancellation.Token };
    var running = command.ExecAsync();
    while (!File.Exists(Path.Combine(repo, "started")) && !running.IsCompleted)
        await Task.Delay(10, cancellation.Token);
    Check(!running.IsCompleted, "Test command did not start");
    await cancellation.CancelAsync();
    Check(!await running.WaitAsync(TimeSpan.FromSeconds(5)), "Running cancellation reported success");
}

sealed class TestLog : SourceGit.Models.ICommandLog
{
    public System.Collections.Concurrent.ConcurrentQueue<string> Lines { get; } = new();
    public void AppendLine(string line) => Lines.Enqueue(line);
}

sealed class TestQuery : Command
{
    public Task<Result> ReadAsync() => ReadToEndAsync();
}
