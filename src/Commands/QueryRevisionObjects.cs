using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public partial class QueryRevisionObjects : Command
    {
        [GeneratedRegex(@"^\d+\s+(\w+)\s+([0-9a-f]+)\t(.*)$", RegexOptions.Singleline)]
        private static partial Regex REG_FORMAT();

        public QueryRevisionObjects(string repo, string sha, string parentFolder)
        {
            WorkingDirectory = repo;
            Context = repo;

            var builder = new StringBuilder(1024);
            builder.Append("--literal-pathspecs ls-tree -z ").Append(sha);
            if (!string.IsNullOrEmpty(parentFolder))
                builder.Append(" -- ").Append(parentFolder.Quoted());

            Args = builder.ToString();
        }

        public async Task<List<Models.Object>> GetResultAsync()
        {
            var outs = new List<Models.Object>();

            var result = await ReadToEndAsync(line =>
            {
                var match = REG_FORMAT().Match(line);
                if (!match.Success)
                    return;

                var obj = new Models.Object();
                obj.SHA = match.Groups[2].Value;
                obj.Type = Models.ObjectType.Blob;
                obj.Path = match.Groups[3].Value;

                obj.Type = match.Groups[1].Value switch
                {
                    "blob" => Models.ObjectType.Blob,
                    "tree" => Models.ObjectType.Tree,
                    "tag" => Models.ObjectType.Tag,
                    "commit" => Models.ObjectType.Commit,
                    _ => obj.Type,
                };

                outs.Add(obj);
            }).ConfigureAwait(false);

            return result.IsSuccess ? outs : [];
        }
    }
}
