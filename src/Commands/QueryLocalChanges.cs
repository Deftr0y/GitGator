using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryLocalChanges : Command
    {
        public QueryLocalChanges(string repo, bool includeUntracked = true, bool noOptionalLocks = true)
        {
            WorkingDirectory = repo;
            Context = repo;
            var locks = noOptionalLocks ? "--no-optional-locks " : "";
            var status = includeUntracked ? "-c core.untrackedCache=true status -uall" : "status -uno";
            Args = $"{locks}{status} --ignore-submodules=dirty --porcelain=v1 -z";
        }

        public async Task<List<Models.Change>> GetResultAsync()
        {
            var changes = new List<Models.Change>();
            Models.Change rename = null;
            var result = await ReadToEndAsync(record =>
            {
                if (rename != null)
                {
                    rename.OriginalPath = record;
                    rename = null;
                    return;
                }

                if (record.Length < 4 || record[2] != ' ')
                    return;

                var conflict = record[..2] switch
                {
                    "DD" => Models.ConflictReason.BothDeleted,
                    "AU" => Models.ConflictReason.AddedByUs,
                    "UD" => Models.ConflictReason.DeletedByThem,
                    "UA" => Models.ConflictReason.AddedByThem,
                    "DU" => Models.ConflictReason.DeletedByUs,
                    "AA" => Models.ConflictReason.BothAdded,
                    "UU" => Models.ConflictReason.BothModified,
                    _ => Models.ConflictReason.None,
                };

                var change = new Models.Change { Path = record[3..], ConflictReason = conflict };
                if (conflict != Models.ConflictReason.None)
                    change.WorkTree = Models.ChangeState.Conflicted;
                else if (record[0] == '?')
                    change.WorkTree = Models.ChangeState.Untracked;
                else
                {
                    change.Index = Models.Change.ParseState(record[0]);
                    change.WorkTree = Models.Change.ParseState(record[1]);
                    // Porcelain -z lists the destination first, unlike diff --name-status.
                    if (record[0] is 'R' or 'C' || record[1] is 'R' or 'C')
                        rename = change;
                }

                if (change.Index != Models.ChangeState.None || change.WorkTree != Models.ChangeState.None)
                    changes.Add(change);
            }).ConfigureAwait(false);

            if (result.IsSuccess && rename == null)
                return changes;

            if (RaiseError && !CancellationToken.IsCancellationRequested)
                RaiseException(result.StdErr);
            return null;
        }
    }
}
