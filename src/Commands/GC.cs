namespace SourceGit.Commands
{
    public class GC : Command
    {
        public GC(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
            // Respect the repository’s configured grace period for unreachable objects.
            Args = "gc";
        }
    }
}
