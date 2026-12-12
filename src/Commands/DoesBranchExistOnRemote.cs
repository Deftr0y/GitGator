using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class DoesBranchExistOnRemote : Command
    {
        public DoesBranchExistOnRemote(string repo, Models.Remote remote, Models.Branch branch)
        {
            WorkingDirectory = repo;
            SSHKey = remote.PrivateSSHKey;
            Context = repo;
            var reference = $"refs/heads/{branch.Name}";
            Args = $"ls-remote --heads -- {remote.Name.Quoted()} {reference.Quoted()}";
        }

        public async Task<bool?> GetResultAsync()
        {
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (rs.IsSuccess)
                return rs.StdOut.Length > 0;

            // An unreachable remote is different from a confirmed missing branch.
            RaiseException(rs.StdErr);
            return null;
        }
    }
}
