using System.Text.Json;

namespace Nighthaven.GmProvisioning;

internal sealed record SavedReceipt(Guid RequestId, string WorldId, DateTimeOffset VerifiedAt)
{
    public override string ToString() =>
        $"{WorldId}  |  {VerifiedAt.ToLocalTime():yyyy-MM-dd HH:mm}  |  {RequestId.ToString("N")[..8]}";
}

internal sealed class SavedReceiptStore(string path)
{
    private string FilePath => Path.IsPathFullyQualified(path)
        ? path
        : throw new IOException("Windows local application data is unavailable.");

    internal SavedReceipt[] Load()
    {
        try
        {
            using var file = File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var receipts = JsonSerializer.Deserialize<SavedReceipt[]>(file);
            if (receipts is null || receipts.Any(r => r is null || r.RequestId == Guid.Empty ||
                r.WorldId is not ("grease_monkey" or "nighthaven")))
            {
                throw new InvalidDataException("Invalid saved receipt history.");
            }
            return receipts;
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
    }

    internal SavedReceipt[] Save(SavedReceipt receipt)
    {
        var destination = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var lease = File.Open(destination + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var existing = Load();
        if (existing.Any(item => item.RequestId == receipt.RequestId)) return existing;
        SavedReceipt[] updated = [receipt, .. existing];
        var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, updated);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return updated;
    }
}
