using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using UglyToad.PdfPig;

namespace ChurchManagement.Api.Services;

public interface IStatementImportService
{
    Task<StatementPreviewDto> PreviewAsync(Stream pdf, CancellationToken ct);
}

/// <summary>Reads a wallet statement PDF and matches its incoming payments to pending gift claims. Suggests only; nothing is stored or changed.</summary>
public class StatementImportService(IGiftClaimService claims, ILogger<StatementImportService> logger) : IStatementImportService
{
    public const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxPages = 60;

    public async Task<StatementPreviewDto> PreviewAsync(Stream pdf, CancellationToken ct)
    {
        var bytes = await ReadAllAsync(pdf, ct);
        if (bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P' || bytes[2] != 'D' || bytes[3] != 'F')
            throw new BadRequestException("Upload the statement as a PDF file.");

        ParsedStatement parsed;
        try
        {
            parsed = StatementParser.Parse(ReadPages(bytes));
        }
        catch (FormatException ex)
        {
            throw new BadRequestException(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not AppException)
        {
            logger.LogWarning(ex, "A statement PDF could not be read");
            throw new BadRequestException("This PDF could not be read. Download the statement again from MTN and try once more.");
        }

        // Payments that are already in the books (an earlier batch, or entered by hand) are not new information
        var recorded = await claims.RecordedTransactionIdsAsync(
            parsed.Incoming.Select(l => l.TransactionId).Where(id => id.Length > 0).Distinct().ToList(), ct);
        var incoming = parsed.Incoming.Where(l => !recorded.Contains(l.TransactionId)).ToList();

        var pending = await claims.PendingForMatchingAsync(ct);
        var forMatching = pending.Select(c =>
        {
            string? phone = null;
            if (c.MemberPhone is not null && PhoneNumber.TryNormalize(c.MemberPhone, "233", out var n)) phone = n;
            return new StatementClaim(c.Id, phone, c.MemberName, c.Amount, c.SentOn, c.TransactionId);
        }).ToList();

        var matches = StatementMatcher.Match(incoming, forMatching);
        var byClaim = pending.ToDictionary(c => c.Id);
        var usedLines = matches.Select(m => m.LineIndex).ToHashSet();
        var matchedClaims = matches.Select(m => m.ClaimId).ToHashSet();

        return new StatementPreviewDto
        {
            WalletNumber = parsed.WalletNumber ?? string.Empty,
            RowCount = parsed.RowCount,
            IncomingCount = parsed.Incoming.Count,
            AlreadyRecordedCount = parsed.Incoming.Count - incoming.Count,
            Matches = matches.Select(m => new StatementMatchDto
            {
                Claim = byClaim[m.ClaimId],
                Line = ToDto(incoming[m.LineIndex]),
                Level = m.Level.ToString(),
                AmountDiffers = m.AmountDiffers
            }).ToList(),
            PendingWithoutPayment = pending.Where(c => !matchedClaims.Contains(c.Id)).ToList(),
            UnclaimedLines = incoming.Where((_, i) => !usedLines.Contains(i)).Select(ToDto).ToList()
        };
    }

    private static StatementLineDto ToDto(StatementLine l) => new()
    {
        At = l.At,
        FromNumber = l.FromNumber,
        FromName = l.FromName,
        Amount = l.Amount,
        TransactionId = l.TransactionId,
        Note = string.IsNullOrWhiteSpace(l.Note) ? null : l.Note,
        IsInteroperability = l.IsInteroperability
    };

    private static IEnumerable<IReadOnlyList<StatementWord>> ReadPages(byte[] bytes)
    {
        using var document = PdfDocument.Open(bytes);
        if (document.NumberOfPages > MaxPages) throw new FormatException($"This statement has more than {MaxPages} pages. Download a shorter period.");
        foreach (var page in document.GetPages())
        {
            // PDF coordinates grow upward; the parser wants distance from the top
            yield return page.GetWords()
                .Select(w => new StatementWord(w.Text, w.BoundingBox.Left, w.BoundingBox.Right, page.Height - w.BoundingBox.Centroid.Y))
                .ToList();
        }
    }

    private static async Task<byte[]> ReadAllAsync(Stream s, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await s.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes) throw new BadRequestException("The statement must be 5 MB or smaller.");
        }
        return buffer.ToArray();
    }
}
