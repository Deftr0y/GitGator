using System.Collections.Generic;

namespace SourceGit.Commands
{
    public class Reset : Command
    {
        public Reset(string repo, string revision, string mode)
        {
            WorkingDirectory = repo;
            Context = repo;
            Args = $"reset {mode} {revision}";
        }

        public Reset(string repo, IReadOnlyList<string> paths, string revision = null)
        {
            WorkingDirectory = repo;
            Context = repo;
            Paths = paths;
            Args = revision == null ? "reset" : $"reset {revision}";
        }
    }
}
