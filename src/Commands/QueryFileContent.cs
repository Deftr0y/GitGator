using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public static class QueryFileContent
    {
        public static Task<Stream> RunAsync(string repo, string revision, string file)
        {
            return ReadAsync(repo, $"cat-file blob {revision}:{file.Quoted()}");
        }

        public static async Task<Stream> FromLFSAsync(string repo, string oid, long size)
        {
            var pointer = $"version https://git-lfs.github.com/spec/v1\noid sha256:{oid}\nsize {size}\n";
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(pointer));
            return await ReadAsync(repo, "lfs smudge", input).ConfigureAwait(false);
        }

        private static async Task<Stream> ReadAsync(string repo, string args, Stream input = null)
        {
            var stream = new MemoryStream();
            try
            {
                await GitOutput.CopyAsync(repo, args, stream, input).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                stream.SetLength(0);
                Models.Notification.Send(repo, $"Failed to query file content: {e.Message}", true);
            }

            stream.Position = 0;
            return stream;
        }
    }
}
