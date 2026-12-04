using System.Security.Cryptography;

namespace MobilityTicketing.Reports.Application;

public sealed class ReportWorkflow(
    IReportObjectStore storage,
    IReportCatalogue catalogue,
    IUploadReceipts receipts,
    ExportLocation destination)
{
    public async Task<string> StageAsync(string reportId, byte[] bytes)
    {
        var (sha256, rowCount) = Measure(bytes);

        receipts.Reserve(reportId);
        var versionId = await storage.UploadAsync(destination, bytes);

        if (string.IsNullOrWhiteSpace(versionId) || versionId is "null" or "None")
        {
            throw new InvalidOperationException("Upload returned no usable version ID.");
        }

        var input = new ReportInput(
            reportId,
            destination.Bucket,
            destination.Key,
            versionId,
            sha256,
            rowCount);

        await receipts.WriteAsync(input);
        return versionId;
    }

    public async Task<string> PublishAsync(string reportId, byte[] bytes, string? supersedes)
    {
        await StageAsync(reportId, bytes);
        return await RecoverAsync(reportId, supersedes);
    }

    public async Task<string> RecoverAsync(string reportId, string? supersedes)
    {
        var input = await receipts.ReadAsync(reportId);
        var result = await CheckAsync(input);

        if (result != Verification.Matches)
        {
            throw new InvalidOperationException($"Recovery failed: {result}");
        }

        await catalogue.SaveAsync(input, supersedes);
        return $"Saved {reportId}";
    }

    public async Task<Verification> VerifyAsync(string reportId)
    {
        ReportInput? input;
        try
        {
            input = await catalogue.FindAsync(reportId);
        }
        catch (CatalogueException)
        {
            return Verification.CatalogueReadFailed;
        }

        if (input is null)
        {
            return Verification.UnknownReport;
        }

        return await CheckAsync(input);
    }

    private async Task<Verification> CheckAsync(ReportInput input)
    {
        var location = new ExportLocation(input.Bucket, input.Key);
        byte[] bytes;

        try
        {
            bytes = await storage.ReadVersionAsync(location, input.VersionId);
        }
        catch (ObjectStoreException)
        {
            return Verification.ReadFailed;
        }

        var (sha256, rowCount) = Measure(bytes);
        return sha256 == input.Sha256 && rowCount == input.RowCount
            ? Verification.Matches
            : Verification.Mismatch;
    }

    private static (string Sha256, int RowCount) Measure(byte[] bytes)
    {
        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var rowCount = bytes.Count(value => value == (byte)'\n');
        return (sha256, rowCount);
    }
}