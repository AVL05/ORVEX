using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// The persistent trail of remote approval decisions, one JSON line each, next to the config. It holds identifiers and results,
/// never a command, a path, a digest or a credential. A decision that cannot be written here is not taken (see
/// <see cref="PilotApprovals"/>). Kept to two files of <see cref="MaxBytes"/> each.
/// </summary>
internal sealed class ApprovalAudit(string path)
{
    internal const long MaxBytes = 512 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Lock _lock = new();

    public bool TryAppend(object record)
    {
        lock (_lock)
        {
            try
            {
                var file = new FileInfo(path);
                Directory.CreateDirectory(file.DirectoryName!);
                if (file.Exists && file.Length >= MaxBytes) File.Move(path, path + ".1", true);
                if (!File.Exists(path)) AppPaths.CreatePrivate(path).Dispose();
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                stream.Write(JsonSerializer.SerializeToUtf8Bytes(record, Json));
                stream.WriteByte((byte)'\n');
                stream.Flush(flushToDisk: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }
}
