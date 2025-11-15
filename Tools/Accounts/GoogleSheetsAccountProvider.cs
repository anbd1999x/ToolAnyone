using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Google.Apis.Sheets.v4;
using Google.Apis.Sheets.v4.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tools.Accounts;

public sealed class GoogleSheetsAccountProvider : IAccountProvider
{
    private static readonly string[] Scopes =
    {
        SheetsService.Scope.Spreadsheets
    };

    private const int StatusColumn = 0;
    private const int NicknameColumn = 1;
    private const int HostColumn = 2;
    private const int PasswordColumn = 3;
    private const int FingerprintColumn = 4;
    private const int FolderColumn = 5;

    private readonly GoogleSheetsOptions _options;
    private readonly ILogger<GoogleSheetsAccountProvider> _logger;

    public GoogleSheetsAccountProvider(IOptions<GoogleSheetsOptions> options, ILogger<GoogleSheetsAccountProvider> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.SpreadsheetId) &&
        !string.IsNullOrWhiteSpace(_options.CredentialsPath) &&
        (!string.IsNullOrWhiteSpace(_options.Range) || !string.IsNullOrWhiteSpace(_options.AccountWorksheetName));

    public async Task<IReadOnlyList<AccountCredential>> GetAccountsAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            _logger.LogDebug("Google Sheets provider is not fully configured. Skipping account retrieval.");
            return Array.Empty<AccountCredential>();
        }

        var range = ResolveRange();
        var rows = await FetchRowsAsync(range, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return Array.Empty<AccountCredential>();
        }

        var accounts = ParseAccounts(rows);
        _logger.LogInformation("Loaded {Count} account rows from Google Sheet {SpreadsheetId}.", accounts.Count, _options.SpreadsheetId);
        return accounts;
    }

    public async Task UpdateAccountAsync(AccountCredential account, AccountStatusEnum status, string? fingerprint, string? downloadFolderPath, CancellationToken cancellationToken)
    {
        if (!TryPrepareUpdate(account, out var worksheet))
        {
            return;
        }

        var ranges = new List<ValueRange>
        {
            CreateSingleCellRange(worksheet, 'A', account.RowIndex, status.ToString()),
            CreateSingleCellRange(worksheet, 'E', account.RowIndex, fingerprint ?? string.Empty),
            CreateSingleCellRange(worksheet, 'F', account.RowIndex, downloadFolderPath ?? string.Empty)
        };

        await ExecuteBatchUpdateAsync(
                account,
                ranges,
                () => _logger.LogInformation("Updated Google Sheet for account {Nickname} (row {Row}).", account.Nickname, account.RowIndex),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpdateAccountStatusAsync(AccountCredential account, AccountStatusEnum status, CancellationToken cancellationToken)
    {
        if (!TryPrepareUpdate(account, out var worksheet))
        {
            return;
        }

        var ranges = new List<ValueRange>
        {
            CreateSingleCellRange(worksheet, 'A', account.RowIndex, status.ToString())
        };

        await ExecuteBatchUpdateAsync(
                account,
                ranges,
                () => _logger.LogInformation(
                    "Updated Google Sheet status for account {Nickname} (row {Row}) to {Status}.",
                    account.Nickname,
                    account.RowIndex,
                    status),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task ExecuteBatchUpdateAsync(
        AccountCredential account,
        IList<ValueRange> ranges,
        Action onSuccess,
        CancellationToken cancellationToken)
    {
        try
        {
            var service = CreateSheetsService();
            var batchRequest = new BatchUpdateValuesRequest
            {
                ValueInputOption = "USER_ENTERED",
                Data = ranges
            };

            await service.Spreadsheets.Values.BatchUpdate(batchRequest, _options.SpreadsheetId)
                .ExecuteAsync(cancellationToken)
                .ConfigureAwait(false);

            onSuccess();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update Google Sheet for account {Nickname} on row {Row}.", account.Nickname, account.RowIndex);
        }
    }

    private bool TryPrepareUpdate(AccountCredential account, out string worksheet)
    {
        worksheet = string.Empty;

        if (!IsConfigured)
        {
            _logger.LogDebug("Skipping account update for {Nickname} because the provider is not configured.", account.Nickname);
            return false;
        }

        if (account.RowIndex <= 0)
        {
            _logger.LogWarning("Unable to update Google Sheet for account {Nickname} because the row index is unknown.", account.Nickname);
            return false;
        }

        worksheet = ResolveWorksheetName();
        return true;
    }

    private async Task<IList<IList<object>>> FetchRowsAsync(string range, CancellationToken cancellationToken)
    {
        var service = CreateSheetsService();

        _logger.LogInformation("Fetching accounts from spreadsheet {SpreadsheetId} range {Range}.", _options.SpreadsheetId, range);

        var request = service.Spreadsheets.Values.Get(_options.SpreadsheetId, range);
        ValueRange response;
        try
        {
            response = await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read Google Sheet {SpreadsheetId} range {Range}.", _options.SpreadsheetId, range);
            throw;
        }

        if (response.Values is null || response.Values.Count == 0)
        {
            _logger.LogWarning("No rows returned from Google Sheet {SpreadsheetId} range {Range}.", _options.SpreadsheetId, range);
            return Array.Empty<IList<object>>();
        }

        return response.Values;
    }

    private IReadOnlyList<AccountCredential> ParseAccounts(IList<IList<object>> rows)
    {
        var startRow = ResolveRangeStartRow();
        var startIndex = HasHeaderRow(rows[0]) ? 1 : 0;
        var accounts = new List<AccountCredential>();

        for (var i = startIndex; i < rows.Count; i++)
        {
            var row = rows[i];
            var statusText = GetCell(row, StatusColumn);
            var nickname = GetCell(row, NicknameColumn).Trim();
            var host = GetCell(row, HostColumn).Trim();
            var password = GetCell(row, PasswordColumn).Trim();
            var fingerprint = GetCell(row, FingerprintColumn).Trim();
            var folder = GetCell(row, FolderColumn).Trim();

            if (string.IsNullOrWhiteSpace(nickname) && string.IsNullOrWhiteSpace(host))
            {
                continue;
            }

            var rowIndex = startRow + i;

            accounts.Add(new AccountCredential(
                Status: ParseStatus(statusText),
                Nickname: nickname,
                Host: host,
                Username: null,
                Password: string.IsNullOrWhiteSpace(password) ? null : password,
                Fingerprint: fingerprint,
                Folder: folder,
                RowIndex: rowIndex));
        }

        return accounts;
    }

    private static AccountStatusEnum ParseStatus(string statusText)
    {
        if (Enum.TryParse(statusText, true, out AccountStatusEnum parsed))
        {
            return parsed;
        }

        return AccountStatusEnum.unknown;
    }

    private SheetsService CreateSheetsService()
    {
        if (string.IsNullOrWhiteSpace(_options.CredentialsPath))
        {
            throw new InvalidOperationException("Google Sheets credentials path must be provided.");
        }

        GoogleCredential credential;
        try
        {
            credential = GoogleCredential.FromFile(_options.CredentialsPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to load Google credentials from {Path}.", _options.CredentialsPath);
            throw;
        }

        credential = credential.CreateScoped(Scopes);

        var initializer = new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = _options.ApplicationName ?? "AnyoneAuto"
        };

        return new SheetsService(initializer);
    }

    private string ResolveRange()
    {
        if (!string.IsNullOrWhiteSpace(_options.Range))
        {
            return _options.Range!;
        }

        var worksheet = ResolveWorksheetName();
        return $"{worksheet}!A:F";
    }

    private string ResolveWorksheetName()
    {
        if (!string.IsNullOrWhiteSpace(_options.Range))
        {
            var range = _options.Range!;
            var exclam = range.IndexOf('!');
            var sheet = exclam >= 0 ? range[..exclam] : range;
            return sheet.Trim('\'', '"');
        }

        return string.IsNullOrWhiteSpace(_options.AccountWorksheetName) ? "Sheet1" : _options.AccountWorksheetName!;
    }

    private int ResolveRangeStartRow()
    {
        if (string.IsNullOrWhiteSpace(_options.Range))
        {
            return 1;
        }

        var range = _options.Range!;
        var exclam = range.IndexOf('!');
        var segment = exclam >= 0 ? range[(exclam + 1)..] : range;
        if (string.IsNullOrWhiteSpace(segment))
        {
            return 1;
        }

        var colon = segment.IndexOf(':');
        var firstCell = colon >= 0 ? segment[..colon] : segment;
        var digits = new string(firstCell.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0 ? parsed : 1;
    }

    private static string GetCell(IList<object> row, int index)
        => index < row.Count ? Convert.ToString(row[index], CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;

    private static bool HasHeaderRow(IList<object> firstRow)
    {
        if (firstRow.Count == 0)
        {
            return false;
        }

        var firstCell = Convert.ToString(firstRow[0], CultureInfo.InvariantCulture);
        return string.Equals(firstCell, "status", StringComparison.OrdinalIgnoreCase);
    }

    private static ValueRange CreateSingleCellRange(string worksheet, char column, int rowIndex, string value)
    {
        return new ValueRange
        {
            Range = $"{worksheet}!{column}{rowIndex}",
            Values = new List<IList<object>> { new List<object> { value } }
        };
    }
}
