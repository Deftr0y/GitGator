using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public partial class Command
    {
        public class Result
        {
            public bool IsSuccess { get; set; } = false;
            public string StdOut { get; set; } = string.Empty;
            public string StdErr { get; set; } = string.Empty;

            public static Result Failed(string reason) => new Result() { StdErr = reason };
        }

        public enum EditorType
        {
            None,
            CoreEditor,
            RebaseEditor,
        }

        public string Context { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = null;
        public EditorType Editor { get; set; } = EditorType.CoreEditor;
        public string SSHKey { get; set; } = string.Empty;
        public string Args { get; set; } = string.Empty;

        public CancellationToken CancellationToken { get; set; } = CancellationToken.None;
        public bool RaiseError { get; set; } = true;
        public Models.ICommandLog Log { get; set; } = null;

        // Send literal, NUL-terminated paths over stdin. An empty list must never
        // turn a selected-files command into a whole-repository operation.
        protected IReadOnlyList<string> Paths { get; set; }

        public async Task<bool> ExecAsync()
        {
            if (CancellationToken.IsCancellationRequested || Paths is { Count: 0 })
                return false;

            Log?.AppendLine($"$ git {RedactCredentials(Args)}\n");
            var errs = new List<string>();
            var inputFailed = false;
            using var proc = new Process();
            proc.StartInfo = CreateGitStartInfo(true);
            proc.OutputDataReceived += (_, e) => HandleOutput(e.Data, errs);
            proc.ErrorDataReceived += (_, e) => HandleOutput(e.Data, errs);

            try
            {
                proc.Start();
                using var registration = RegisterCancellation(proc);
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (Paths != null)
                {
                    try
                    {
                        await using var input = proc.StandardInput;
                        foreach (var path in Paths)
                        {
                            await input.WriteAsync(path).ConfigureAwait(false);
                            await input.WriteAsync('\0').ConfigureAwait(false);
                        }
                    }
                    catch (IOException e)
                    {
                        // Git may close stdin early on error. Still drain both pipes.
                        inputFailed = true;
                        HandleOutput(e.Message, errs);
                    }
                }

                // A cancellation requests termination. Don't release the job's slot
                // until Git has exited and both output readers have finished.
                await proc.WaitForExitAsync().ConfigureAwait(false);
                if (CancellationToken.IsCancellationRequested)
                    return false;
                if (!inputFailed && proc.ExitCode == 0)
                    return true;

                if (RaiseError)
                {
                    var error = string.Join("\n", errs).Trim();
                    RaiseException(error.Length > 0 ? error : $"Git exited with code {proc.ExitCode}.");
                }
                return false;
            }
            catch (Exception e)
            {
                if (RaiseError && !CancellationToken.IsCancellationRequested)
                    RaiseException(e.Message);
                return false;
            }
            finally
            {
                Log?.AppendLine(string.Empty);
            }
        }

        protected Result ReadToEnd()
        {
            return ReadToEndAsync().GetAwaiter().GetResult();
        }

        protected async Task<Result> ReadToEndAsync(Action<string> onNullTerminatedRecord = null)
        {
            if (CancellationToken.IsCancellationRequested)
                return Result.Failed("Cancelled");

            using var proc = new Process();
            proc.StartInfo = CreateGitStartInfo(true);
            try
            {
                proc.Start();
            }
            catch (Exception e)
            {
                return Result.Failed(e.Message);
            }

            using var registration = RegisterCancellation(proc);
            var stderr = proc.StandardError.ReadToEndAsync();
            var output = string.Empty;
            if (onNullTerminatedRecord == null)
                output = await proc.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            else
                await ReadRecordsAsync(proc.StandardOutput, onNullTerminatedRecord).ConfigureAwait(false);

            await proc.WaitForExitAsync().ConfigureAwait(false);
            var error = await stderr.ConfigureAwait(false);
            if (CancellationToken.IsCancellationRequested)
                return Result.Failed("Cancelled");

            return new Result { IsSuccess = proc.ExitCode == 0, StdOut = output, StdErr = error };
        }

        // Git's -z output may contain tabs, quotes and line breaks in paths.
        // Keep only the unfinished record when a name crosses a buffer boundary.
        private static async Task ReadRecordsAsync(StreamReader reader, Action<string> onRecord)
        {
            var buffer = new char[8192];
            var partial = new StringBuilder();
            int count;
            while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
            {
                var start = 0;
                int end;
                while ((end = Array.IndexOf(buffer, '\0', start, count - start)) >= 0)
                {
                    if (partial.Length == 0)
                        onRecord(new string(buffer, start, end - start));
                    else
                    {
                        onRecord(partial.Append(buffer, start, end - start).ToString());
                        partial.Clear();
                    }
                    start = end + 1;
                }

                partial.Append(buffer, start, count - start);
            }
        }

        // Streaming queries consume stdout themselves. Never leave a redirected
        // stderr pipe unread while waiting for Git to produce more stdout.
        protected CancellationTokenRegistration StartRead(Process proc)
        {
            CancellationToken.ThrowIfCancellationRequested();
            proc.StartInfo = CreateGitStartInfo(true);
            proc.Start();
            proc.BeginErrorReadLine();
            return RegisterCancellation(proc);
        }

        private CancellationTokenRegistration RegisterCancellation(Process proc)
        {
            return CancellationToken.Register(() =>
            {
                try
                {
                    if (!proc.HasExited)
                        Native.OS.TerminateProcess(proc);
                }
                catch (InvalidOperationException)
                {
                    // The process exited between the check and termination.
                }
            });
        }

        protected ProcessStartInfo CreateGitStartInfo(bool redirect)
        {
            var useSetSid = CancellationToken.CanBeCanceled && Native.OS.SupportSetSid();
            var selfExecFile = Environment.ProcessPath;
            var builder = new StringBuilder(2048);

            if (useSetSid)
                builder.Append(Native.OS.GitExecutable.Quoted()).Append(' ');

            builder.Append("--no-pager -c core.quotepath=off ");

            // Inherit Git's configured credentials unless a helper was explicitly selected.
            if (!string.IsNullOrEmpty(Native.OS.CredentialHelper))
                builder.Append("-c credential.helper=").Append(Native.OS.CredentialHelper.Quoted()).Append(' ');

            switch (Editor)
            {
                case EditorType.CoreEditor:
                    builder.Append($"""-c core.editor="\"{selfExecFile}\" --core-editor" """);
                    break;
                case EditorType.RebaseEditor:
                    builder.Append($"""-c core.editor="\"{selfExecFile}\" --rebase-message-editor" -c sequence.editor="\"{selfExecFile}\" --rebase-todo-editor" -c rebase.abbreviateCommands=true """);
                    break;
                default:
                    builder.Append("-c core.editor=true ");
                    break;
            }

            if (Paths != null)
                builder.Append("--literal-pathspecs ");
            builder.Append(Args);
            if (Paths != null)
                builder.Append(" --pathspec-from-file=- --pathspec-file-nul");

            var start = new ProcessStartInfo();
            start.FileName = useSetSid ? Native.OS.GetSetSidExecutable() : Native.OS.GitExecutable;
            start.Arguments = builder.ToString();
            start.UseShellExecute = false;
            start.CreateNoWindow = true;

            if (Paths != null)
            {
                start.RedirectStandardInput = true;
                start.StandardInputEncoding = new UTF8Encoding(false);
            }

            if (redirect)
            {
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                start.StandardOutputEncoding = Encoding.UTF8;
                start.StandardErrorEncoding = Encoding.UTF8;
            }

            // Force using this app as SSH askpass program
            start.Environment["SSH_ASKPASS"] = selfExecFile; // Can not use parameter here, because it invoked by SSH with `exec`
            start.Environment["SSH_ASKPASS_REQUIRE"] = "prefer";
            start.Environment["SOURCEGIT_LAUNCH_AS_ASKPASS"] = "TRUE";
            start.Environment[Models.GitCredentialPrompt.SessionKey] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            if (!OperatingSystem.IsLinux())
                start.Environment["DISPLAY"] = "required";

            // If an SSH private key was provided, sets the environment.
            if (!start.Environment.ContainsKey("GIT_SSH_COMMAND") && !string.IsNullOrEmpty(SSHKey))
                start.Environment["GIT_SSH_COMMAND"] = $"ssh -i '{SSHKey.Replace("'", "'\\''")}' -o AddKeysToAgent=yes";

            // Force the C locale on Unix, so that git's output (including fatal errors) can always be parsed.
            if (!OperatingSystem.IsWindows())
            {
                start.Environment["LANG"] = "C";
                start.Environment["LC_ALL"] = "C";
            }

            // Working directory
            if (!string.IsNullOrEmpty(WorkingDirectory))
                start.WorkingDirectory = WorkingDirectory;

            return start;
        }

        protected void RaiseException(string error)
        {
            Models.Notification.Send(Context, error, true);
        }

        private void HandleOutput(string line, List<string> errs)
        {
            if (line == null)
                return;

            line = RedactCredentials(line);
            Log?.AppendLine(line);

            // Lines to hide in error message.
            if (line.Length > 0)
            {
                if (line.StartsWith("remote: Enumerating objects:", StringComparison.Ordinal) ||
                    line.StartsWith("remote: Counting objects:", StringComparison.Ordinal) ||
                    line.StartsWith("remote: Compressing objects:", StringComparison.Ordinal) ||
                    line.StartsWith("Filtering content:", StringComparison.Ordinal) ||
                    line.StartsWith("hint:", StringComparison.Ordinal))
                    return;

                if (REG_PROGRESS().IsMatch(line))
                    return;
            }

            lock (errs)
                errs.Add(line);
        }

        private static string RedactCredentials(string text)
        {
            return text.Contains('@') ? REG_URL_USERINFO().Replace(text, "$1***@") : text;
        }

        [GeneratedRegex(@"(https?://)[^/\s""']+@", RegexOptions.IgnoreCase)]
        private static partial Regex REG_URL_USERINFO();

        [GeneratedRegex(@"\d+%")]
        private static partial Regex REG_PROGRESS();
    }
}
