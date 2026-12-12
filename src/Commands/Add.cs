using System.Collections.Generic;

namespace SourceGit.Commands
{
    public class Add : Command
    {
        public Add(string repo, IReadOnlyList<string> paths)
        {
            WorkingDirectory = repo;
            Context = repo;
            Paths = paths;
            Args = "add --force --verbose";
        }
    }
}
