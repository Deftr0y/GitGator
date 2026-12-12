using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OpenAI.Chat;

namespace SourceGit.AI
{
    public static class ChatTools
    {
        public static readonly ChatTool GetDetailChangesInFile = ChatTool.CreateFunctionTool(
            "GetDetailChangesInFile",
            "Get the detailed changes in the specified file in the specified repository.",
            BinaryData.FromBytes(Encoding.UTF8.GetBytes("""
            {
                "type": "object",
                "properties": {
                    "file": {
                        "type": "string",
                        "description": "An exact path from the changed files list. Use the destination for a rename or copy."
                    }
                 },
                 "required": ["file"]
            }
            """)), false);

        public static async Task<ToolChatMessage> ProcessAsync(ChatToolCall call, string repo, IReadOnlyDictionary<string, string> paths,
            string amendParent, Action<string> output, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            using var doc = JsonDocument.Parse(call.FunctionArguments);

            if (call.FunctionName.Equals(GetDetailChangesInFile.FunctionName))
            {
                // Only GitGator supplies the original path. A model can request
                // details for a selected file, never add another file to the diff.
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("file", out var requested) ||
                    requested.ValueKind != JsonValueKind.String ||
                    requested.GetString() is not { Length: > 0 } file ||
                    !paths.TryGetValue(file, out var original))
                    return new ToolChatMessage(call.Id, "Choose an exact path from the changed files list.");

                output?.Invoke($"Read changes in file: {file}");
                var command = new Commands.GetFileChangeForAI(repo, file, original, amendParent) { CancellationToken = cancellation };
                var rs = await command.ReadAsync();
                cancellation.ThrowIfCancellationRequested();
                var message = rs.IsSuccess ? rs.StdOut : string.Empty;
                return new ToolChatMessage(call.Id, message);
            }

            throw new NotSupportedException($"The tool {call.FunctionName} is not supported");
        }
    }
}
