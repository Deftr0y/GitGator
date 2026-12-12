using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public partial class QueryRepositoryStatus : Command
    {
        [GeneratedRegex(@"\+(\d+) \-(\d+)")]
        private static partial Regex REG_BRANCH_AB();

        public QueryRepositoryStatus(string repo)
        {
            WorkingDirectory = repo;
            RaiseError = false;
        }

        public async Task<Models.RepositoryStatus> GetResultAsync()
        {
            Args = "status --porcelain=v2 -b -uall --ignore-submodules=dirty";
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (!rs.IsSuccess)
                return null;

            var status = new Models.RepositoryStatus();
            var lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            string oid = null;
            string head = null;
            foreach (var line in lines)
            {
                if (line.StartsWith("# branch.oid ", StringComparison.Ordinal))
                    oid = line[13..];
                else if (line.StartsWith("# branch.head ", StringComparison.Ordinal))
                    head = line[14..];
                else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal))
                    ParseTrackStatus(status, line[12..]);
                else if (!line.StartsWith('#'))
                    status.LocalChanges++;
            }

            if (head == null || oid == null)
                return null;

            status.CurrentBranch = head == "(detached)" ? $"({oid[..Math.Min(10, oid.Length)]})" : head;
            return status;
        }

        private void ParseTrackStatus(Models.RepositoryStatus status, string input)
        {
            var match = REG_BRANCH_AB().Match(input);
            if (match.Success)
            {
                status.Ahead = int.Parse(match.Groups[1].Value);
                status.Behind = int.Parse(match.Groups[2].Value);
            }
        }
    }
}
