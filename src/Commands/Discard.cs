using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public static class Discard
    {
        public static async Task<bool> AllAsync(string repo, bool includeModified, bool includeUntracked, bool includeIgnored, Models.ICommandLog log)
        {
            // Let Git honor ignore rules and protect nested repositories. Never
            // recursively delete a directory based on a previous status snapshot.
            if (includeUntracked || includeIgnored)
            {
                var mode = !includeUntracked ? Models.CleanMode.OnlyIgnoredFiles :
                    includeIgnored ? Models.CleanMode.UntrackedAndIgnoredFiles : Models.CleanMode.OnlyUntrackedFiles;
                if (!await new Clean(repo, mode).Use(log).ExecAsync().ConfigureAwait(false))
                    return false;
            }

            return !includeModified || await new Reset(repo, "", "--hard").Use(log).ExecAsync().ConfigureAwait(false);
        }

        public static async Task<bool> ChangesAsync(string repo, List<Models.Change> changes, Models.ICommandLog log)
        {
            var restores = new List<string>();
            var untracked = new List<string>();
            var intentToAdd = new List<string>();
            foreach (var change in changes)
            {
                if (change.WorkTree is Models.ChangeState.Untracked or Models.ChangeState.Added)
                {
                    if (Directory.Exists(Path.Combine(repo, change.Path)))
                    {
                        Models.Notification.Send(repo, $"Cannot discard a directory as a file: {change.Path}", true);
                        return false;
                    }

                    if (change.WorkTree == Models.ChangeState.Added)
                        intentToAdd.Add(change.Path);
                    else
                        untracked.Add(change.Path);
                }
                else
                {
                    restores.Add(change.Path);
                }
            }

            // An intent-to-add entry requires git rm -f. Do not use it if the
            // file acquired real staged content while the dialog was waiting.
            if (intentToAdd.Count > 0)
            {
                var current = await new QueryLocalChanges(repo, false).GetResultAsync().ConfigureAwait(false);
                if (current == null)
                    return false;

                var pending = current.Where(c => c.Index == Models.ChangeState.None && c.WorkTree == Models.ChangeState.Added)
                    .Select(c => c.Path).ToHashSet();
                if (!pending.IsSupersetOf(intentToAdd))
                {
                    Models.Notification.Send(repo, "The selected files changed. Refresh the working copy before discarding.", true);
                    return false;
                }
            }

            if (restores.Count > 0 && !await new Restore(repo, restores).Use(log).ExecAsync().ConfigureAwait(false))
                return false;

            if (intentToAdd.Count > 0 && !await new Remove(repo, intentToAdd).Use(log).ExecAsync().ConfigureAwait(false))
                return false;

            // A queued untracked file may have been staged in the meantime.
            // git clean skips tracked files, unlike File.Delete.
            foreach (var batch in untracked.Chunk(32))
            {
                var clean = new Command
                {
                    WorkingDirectory = repo,
                    Context = repo,
                    Args = "--literal-pathspecs clean -f -- " + string.Join(' ', batch.Select(path => path.Quoted())),
                };
                if (!await clean.Use(log).ExecAsync().ConfigureAwait(false))
                    return false;
            }

            return true;
        }
    }
}
