using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public static class SaveChangesAsPatch
    {
        public static Task<bool> ProcessLocalChangesAsync(string repo, List<Models.Change> changes, bool isUnstaged, string saveTo)
        {
            return WriteAsync(repo, changes.ConvertAll(c => new Models.DiffOption(c, isUnstaged)), saveTo);
        }

        public static Task<bool> ProcessRevisionCompareChangesAsync(string repo, List<Models.Change> changes, string baseRevision, string targetRevision, string saveTo)
        {
            return WriteAsync(repo, changes.ConvertAll(c => new Models.DiffOption(baseRevision, targetRevision, c)), saveTo);
        }

        public static Task<bool> ProcessStashChangesAsync(string repo, List<Models.DiffOption> opts, string saveTo)
        {
            return WriteAsync(repo, opts, saveTo);
        }

        private static Task<bool> WriteAsync(string repo, List<Models.DiffOption> opts, string saveTo)
        {
            if (opts.Count == 0)
                return Task.FromResult(false);

            return GitOutput.SaveAsync(repo, saveTo, async output =>
            {
                foreach (var opt in opts)
                {
                    var args = $"--literal-pathspecs diff --binary --no-color --no-ext-diff --unified=4 {opt}";
                    await GitOutput.CopyAsync(repo, args, output, noIndex: opt.IsNoIndex).ConfigureAwait(false);
                }
            });
        }
    }
}
