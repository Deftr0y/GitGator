using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryFileHistory : Command
    {
        public QueryFileHistory(string repo, string path, string head)
        {
            WorkingDirectory = repo;
            Context = repo;
            RaiseError = false;

            var builder = new StringBuilder();
            builder.Append("--literal-pathspecs log --no-show-signature --date-order -n 10000 --decorate=no --format=\"@%H%x00%P%x00%aN±%aE%x00%at%x00%s\" --follow --name-status -z ");
            if (!string.IsNullOrEmpty(head))
                builder.Append(head).Append(" ");
            builder.Append("-- ").Append(path.Quoted());

            Args = builder.ToString();
        }

        public async Task<List<Models.FileVersion>> GetResultAsync()
        {
            var versions = new List<Models.FileVersion>();
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (!rs.IsSuccess)
                return versions;

            var fields = rs.StdOut.Split('\0');
            for (var i = 0; i + 4 < fields.Length;)
            {
                var header = fields[i++];
                if (!header.StartsWith('@'))
                    continue;

                var version = new Models.FileVersion
                {
                    SHA = header[1..],
                    HasParent = fields[i++].Length > 0,
                    Author = Models.User.FindOrAdd(fields[i++]),
                    AuthorTime = ulong.Parse(fields[i++]),
                    Subject = fields[i++],
                };
                if (i < fields.Length && !fields[i].StartsWith('@'))
                    version.Change = CompareRevisions.ReadChange(fields, ref i) ?? new Models.Change();
                versions.Add(version);
            }

            return versions;
        }
    }
}
