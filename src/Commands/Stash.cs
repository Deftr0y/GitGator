using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class Stash : Command
    {
        public Stash(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
        }

        // A successful stash push may be a no-op. Never pop an older user stash
        // just because Git reported success, or a newer one created while waiting.
        public async Task<Models.Stash> PushTemporaryAsync(string message)
        {
            var tip = new QueryRevisionByRefName(WorkingDirectory, "refs/stash");
            var before = await tip.GetResultAsync().ConfigureAwait(false);
            if (!await PushAsync(message, false).ConfigureAwait(false))
                return null;

            var after = await tip.GetResultAsync().ConfigureAwait(false);
            if (after == null || after == before)
            {
                RaiseException("Git did not create a new stash. Refresh changes and try again.");
                return null;
            }

            return new Models.Stash { Name = "stash@{0}", SHA = after };
        }

        private async Task<bool> MatchesAsync(Models.Stash stash)
        {
            var revision = await new QueryRevisionByRefName(WorkingDirectory, stash.Name).GetResultAsync().ConfigureAwait(false);
            if (!string.IsNullOrEmpty(revision) && revision == stash.SHA)
                return true;

            RaiseException($"The stash list changed. Refresh it before using {stash.Name}.");
            return false;
        }

        public async Task<bool> PushAsync(string message, bool includeUntracked = true, bool keepIndex = false)
        {
            var builder = new StringBuilder();
            builder.Append("stash push ");
            if (includeUntracked)
                builder.Append("--include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PushAsync(string message, List<Models.Change> changes, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("--literal-pathspecs stash push --include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted()).Append(' ');

            builder.Append("-- ");
            foreach (var c in changes)
                builder.Append(c.Path.Quoted()).Append(' ');

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PushAsync(string message, IReadOnlyList<string> paths, bool keepIndex)
        {
            var builder = new StringBuilder();
            Paths = paths;
            builder.Append("stash push --include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());

            Args = builder.ToString();
            try
            {
                return await ExecAsync().ConfigureAwait(false);
            }
            finally
            {
                Paths = null;
            }
        }

        public async Task<bool> PushOnlyStagedAsync(string message, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("stash push --staged ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());
            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> ApplyAsync(string name, bool restoreIndex)
        {
            var opts = restoreIndex ? "--index" : string.Empty;
            Args = $"stash apply -q {opts} {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> CheckoutBranchAsync(Models.Stash stash, string branch)
        {
            if (!await MatchesAsync(stash).ConfigureAwait(false))
                return false;

            Args = $"stash branch {branch.Quoted()} {stash.Name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PopAsync(Models.Stash stash)
        {
            if (!await MatchesAsync(stash).ConfigureAwait(false))
                return false;

            Args = $"stash pop -q --index {stash.Name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> DropAsync(Models.Stash stash)
        {
            if (!await MatchesAsync(stash).ConfigureAwait(false))
                return false;

            Args = $"stash drop -q {stash.Name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> ClearAsync()
        {
            Args = "stash clear";
            return await ExecAsync().ConfigureAwait(false);
        }
    }
}
