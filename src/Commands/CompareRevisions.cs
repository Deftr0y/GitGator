using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class CompareRevisions : Command
    {
        public CompareRevisions(string repo, string start, string end, string path = null)
        {
            WorkingDirectory = repo;
            Context = repo;

            var based = string.IsNullOrEmpty(start) ? "-R" : start;
            Args = $"--literal-pathspecs diff --name-status -z {based} {end} --";
            if (!string.IsNullOrEmpty(path))
                Args += $" {path.Quoted()}";
        }

        public async Task<List<Models.Change>> ReadAsync()
        {
            var fields = new List<string>();
            var result = await ReadToEndAsync(fields.Add).ConfigureAwait(false);
            if (!result.IsSuccess)
                return [];

            var changes = ParseChanges(fields);
            changes.Sort((l, r) => Models.NumericSort.Compare(l.Path, r.Path));
            return changes;
        }

        internal static List<Models.Change> ParseChanges(IReadOnlyList<string> fields)
        {
            var changes = new List<Models.Change>();
            for (var i = 0; i + 1 < fields.Count;)
            {
                var change = ReadChange(fields, ref i);
                if (change != null)
                    changes.Add(change);
            }
            return changes;
        }

        internal static Models.Change ReadChange(IReadOnlyList<string> fields, ref int i)
        {
            var status = fields[i++].TrimStart('\n', '\r');
            if (status.Length == 0 || i >= fields.Count)
                return null;

            var state = Models.Change.ParseState(status[0]);
            var source = fields[i++];
            if (state == Models.ChangeState.None)
                return null;

            if (state is Models.ChangeState.Renamed or Models.ChangeState.Copied)
            {
                if (i >= fields.Count)
                    return null;
                return new Models.Change { Index = state, OriginalPath = source, Path = fields[i++] };
            }

            return new Models.Change { Index = state, Path = source };
        }
    }
}
