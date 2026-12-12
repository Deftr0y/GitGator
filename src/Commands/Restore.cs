using System.Collections.Generic;

namespace SourceGit.Commands
{
    public class Restore : Command
    {
        public Restore(string repo, IReadOnlyList<string> paths)
        {
            WorkingDirectory = repo;
            Context = repo;
            Paths = paths;
            Args = "restore --progress --worktree --recurse-submodules";
        }
    }
}
