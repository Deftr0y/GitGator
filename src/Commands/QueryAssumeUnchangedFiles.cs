using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryAssumeUnchangedFiles : Command
    {
        public QueryAssumeUnchangedFiles(string repo)
        {
            WorkingDirectory = repo;
            Args = "ls-files -v -z";
            RaiseError = false;
        }

        public async Task<List<string>> GetResultAsync()
        {
            var outs = new List<string>();
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            foreach (var line in rs.StdOut.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("h ", StringComparison.Ordinal))
                    outs.Add(line[2..]);
            }

            return outs;
        }
    }
}
