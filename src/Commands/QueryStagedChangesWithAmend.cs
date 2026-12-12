using System;
using System.Collections.Generic;

namespace SourceGit.Commands
{
    public class QueryStagedChangesWithAmend : Command
    {
        public QueryStagedChangesWithAmend(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
        }

        public List<Models.Change> GetResult()
        {
            Args = "show --no-show-signature --format=\"%H %P\" -s HEAD";
            var rs = ReadToEnd();
            if (!rs.IsSuccess)
                return [];

            var shas = rs.StdOut.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (shas.Length == 0)
                return [];

            var parent = shas.Length > 1 ? shas[1] : Models.EmptyTreeHash.Guess(shas[0]);
            Args = $"diff-index --cached -M --name-status -z {parent} --";
            var fields = new List<string>();
            rs = ReadToEndAsync(fields.Add).GetAwaiter().GetResult();
            if (!rs.IsSuccess)
                return [];

            var changes = CompareRevisions.ParseChanges(fields);
            foreach (var change in changes)
                change.DataForAmend = new Models.ChangeDataForAmend { ParentSHA = parent };

            return changes;
        }
    }
}
