using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    internal static class GitOutput
    {
        // Write alongside the destination so a failed export leaves the old file intact.
        public static async Task<bool> SaveAsync(string repo, string destination, Func<Stream, Task> write)
        {
            string pending = null;
            try
            {
                var path = Path.GetFullPath(destination);
                var directory = Path.GetDirectoryName(path)!;
                Directory.CreateDirectory(directory);
                var temp = Path.Combine(directory, Path.GetRandomFileName());
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    pending = temp;
                    await write(output).ConfigureAwait(false);
                }

                File.Move(temp, path, true);
                pending = null;
                return true;
            }
            catch (Exception e)
            {
                Models.Notification.Send(repo, $"Save file failed: {e.Message}", true);
                return false;
            }
            finally
            {
                if (pending != null)
                    File.Delete(pending);
            }
        }

        public static async Task CopyAsync(string repo, string args, Stream output, Stream input = null, bool noIndex = false)
        {
            var start = new ProcessStartInfo(Native.OS.GitExecutable, args)
            {
                WorkingDirectory = repo,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = input != null,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = Process.Start(start)!;
            var errors = proc.StandardError.ReadToEndAsync();
            var startPosition = output.Position;
            var copy = proc.StandardOutput.BaseStream.CopyToAsync(output);
            if (input != null)
            {
                // git lfs smudge waits for EOF before returning the object.
                await using var stdin = proc.StandardInput.BaseStream;
                await input.CopyToAsync(stdin).ConfigureAwait(false);
            }

            await copy.ConfigureAwait(false);
            await proc.WaitForExitAsync().ConfigureAwait(false);
            var error = await errors.ConfigureAwait(false);
            // git diff --no-index returns 1 when the files differ.
            if (proc.ExitCode != 0 && !(noIndex && proc.ExitCode == 1 && output.Position > startPosition))
                throw new IOException(error.Trim());
        }
    }
}
