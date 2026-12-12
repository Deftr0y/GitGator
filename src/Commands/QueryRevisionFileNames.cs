using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryRevisionFileNames : Command
    {
        public QueryRevisionFileNames(string repo, string revision)
        {
            WorkingDirectory = repo;
            Context = repo;
            Args = $"ls-tree -r --name-only -z {revision}";
        }

        public async Task<List<string>> GetResultAsync()
        {
            var files = new List<string>();
            var result = await ReadToEndAsync(files.Add).ConfigureAwait(false);
            return result.IsSuccess ? files : [];
        }
    }
}
