using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public static class SaveRevisionFile
    {
        public static Task<bool> RunAsync(string repo, string revision, string file, string saveTo)
        {
            return GitOutput.SaveAsync(repo, saveTo, async output =>
            {
                var args = $"cat-file blob {revision}:{file.Quoted()}";
                if (await new IsLFSFiltered(repo, revision, file).GetResultAsync().ConfigureAwait(false))
                {
                    using var pointer = new MemoryStream();
                    await GitOutput.CopyAsync(repo, args, pointer).ConfigureAwait(false);
                    pointer.Position = 0;
                    await GitOutput.CopyAsync(repo, "lfs smudge", output, pointer).ConfigureAwait(false);
                }
                else
                {
                    await GitOutput.CopyAsync(repo, args, output).ConfigureAwait(false);
                }
            });
        }
    }
}
