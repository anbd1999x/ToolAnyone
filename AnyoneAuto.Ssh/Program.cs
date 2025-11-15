
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tools.Telegram;
using Tools.Accounts;
using AnyoneAuto.Ssh.Services;

namespace AnyoneAuto.Ssh;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var serviceProvider = ServiceConfiguration.Build();

        var executor = serviceProvider.GetRequiredService<SshCommandExecutor>();
        var optionsFactory = serviceProvider.GetRequiredService<ConnectionOptionsFactory>();
        var accountProvider = serviceProvider.GetRequiredService<IAccountProvider>();
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        var startupLogger = loggerFactory.CreateLogger("Startup");
        var telegramAlerts = serviceProvider.GetService<ITelegramAlertService>();
        var sheetsOptions = serviceProvider.GetRequiredService<IOptions<GoogleSheetsOptions>>().Value;

        var unknownAccounts = await LoadUnknownAccountsAsync(accountProvider, sheetsOptions, startupLogger, CancellationToken.None)
            .ConfigureAwait(false);

        var requireHost = unknownAccounts.Count == 0;
        var connectionOptions = optionsFactory.Create(args, requireHost: requireHost);

        if (unknownAccounts.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(connectionOptions.Host))
            {
                throw new InvalidOperationException("SSH host is required when no Google Sheet targets are available.");
            }

            var result = executor.ConfigureVPS(connectionOptions);
            await SendTelegramNotificationAsync(telegramAlerts, null, connectionOptions, result, CancellationToken.None).ConfigureAwait(false);
            return Environment.ExitCode;
        }


        foreach (var account in unknownAccounts)
        {
            if (string.IsNullOrWhiteSpace(account.Host))
            {
                startupLogger.LogWarning("Skipping account {Nickname} because host/IP is missing.", account.Nickname);
                continue;
            }

            var username = account.Username ?? connectionOptions.Username;
            var password = account.Password ?? connectionOptions.Password;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                startupLogger.LogWarning("Skipping account {Nickname} because credentials are incomplete.", account.Nickname);
                continue;
            }

            var commands = connectionOptions.Commands.Count > 0
                ? connectionOptions.Commands
                : new[] { $"echo \"Hello from {account.Nickname}!\"" };

            UpdateAnonrcNickname(account.Nickname ?? account.Host);

            var accountOptions = connectionOptions with
            {
                Host = account.Host,
                Username = username,
                Password = password,
                Commands = commands
            };

            startupLogger.LogInformation("Executing commands for account {Nickname} ({Host}).", account.Nickname, account.Host);
            var result = executor.ConfigureVPS(accountOptions);

            var fingerprint = result.Fingerprint ?? ExtractFingerprint(result.Commands) ?? account.Fingerprint ?? account.Host;
            var downloadFolderPath = string.IsNullOrWhiteSpace(result.DownloadRoot) ? null : "./" + result.DownloadRoot.Replace('\\', '/');
            var statusValue = result.Success ? AccountStatusEnum.configured : AccountStatusEnum.error_configured;

            await accountProvider.UpdateAccountAsync(account, statusValue, fingerprint, downloadFolderPath, CancellationToken.None)
                .ConfigureAwait(false);
            await SendTelegramNotificationAsync(telegramAlerts, account, accountOptions, result, CancellationToken.None)
                .ConfigureAwait(false);
        }

        return Environment.ExitCode;
    }

    private static async Task<List<AccountCredential>> LoadUnknownAccountsAsync(
        IAccountProvider accountProvider,
        GoogleSheetsOptions sheetsOptions,
        ILogger startupLogger,
        CancellationToken cancellationToken)
    {
        if (!sheetsOptions.Enabled)
        {
            return new List<AccountCredential>();
        }

        var status = accountProvider.IsConfigured ? "configured" : "incomplete";

        startupLogger.LogInformation(
            "Google Sheets integration is enabled ({Status}). Spreadsheet {SpreadsheetId}, range {Range}.",
            status,
            MaskValue(sheetsOptions.SpreadsheetId),
            sheetsOptions.Range ?? string.Empty);

        if (!accountProvider.IsConfigured)
        {
            return new List<AccountCredential>();
        }

        var accounts = await accountProvider.GetAccountsAsync(cancellationToken).ConfigureAwait(false);
        var unknownAccounts = accounts
            .Where(account => account.Status == AccountStatusEnum.unknown)
            .ToList();

        startupLogger.LogInformation(
            "Identified {Count} accounts with status '{Status}'.",
            unknownAccounts.Count,
            AccountStatusEnum.unknown);
        return unknownAccounts;
    }

    private static string MaskValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value.Length <= 6 ? value : $"{value[..3]}***{value[^3..]}";
    }

    private static void UpdateAnonrcNickname(string nickname)
    {
        if (string.IsNullOrWhiteSpace(nickname))
        {
            return;
        }

        var anonPath = Path.Combine(AppContext.BaseDirectory, "secrets", "anonrc.text");
        try
        {
            if (!File.Exists(anonPath))
            {
                return;
            }

            var lines = File.ReadAllLines(anonPath).ToList();
            lines.RemoveAll(static line => line.TrimStart().StartsWith("Nickname", StringComparison.OrdinalIgnoreCase));
            lines.Add($"Nickname {nickname.Trim()}");
            File.WriteAllLines(anonPath, lines);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to update anonrc nickname: {ex.Message}");
        }
    }


    private static string? ExtractFingerprint(IReadOnlyList<ExecutedCommandResult> commandResults)
    {
        for (var i = commandResults.Count - 1; i >= 0; i--)
        {
            var output = commandResults[i].Output;
            if (!string.IsNullOrWhiteSpace(output))
            {
                return output.Trim();
            }
        }

        return null;
    }

    private static async Task SendTelegramNotificationAsync(
        ITelegramAlertService? telegramAlerts,
        AccountCredential? account,
        ConnectionOptions options,
        SshExecutionResult result,
        CancellationToken cancellationToken)
    {
        if (telegramAlerts is null)
        {
            return;
        }

        var message = BuildTelegramMessage(account, options, result);
        try
        {
            await telegramAlerts.SendMessageAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to send Telegram notification: {ex.Message}");
        }
    }

    private static string BuildTelegramMessage(AccountCredential? account, ConnectionOptions options, SshExecutionResult result)
    {
        var builder = new StringBuilder();

        if (account is not null)
        {
            builder.AppendLine($"Account: {account.Nickname}");
            builder.AppendLine($"Host: {account.Host}");
        }
        else
        {
            builder.AppendLine($"Host: {options.Host}");
        }

        builder.AppendLine(result.Success ? "Status: success" : "Status: failure");

        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            builder.AppendLine($"Error: {result.ErrorMessage}");
        }

        if (result.Uploads.Count > 0)
        {
            builder.AppendLine("Uploads:");
            foreach (var upload in result.Uploads)
            {
                builder.AppendLine($"  {(upload.Success ? "[OK]" : "[FAIL]")} {upload.LocalPath} -> {upload.RemotePath}");
                if (!string.IsNullOrWhiteSpace(upload.ErrorMessage))
                {
                    builder.AppendLine($"    {upload.ErrorMessage}");
                }
            }
        }

        if (result.Downloads.Count > 0)
        {
            builder.AppendLine("Downloads:");
            foreach (var download in result.Downloads)
            {
                builder.AppendLine($"  {(download.Success ? "[OK]" : "[FAIL]")} {download.RemotePath} -> {download.LocalPath}");
                if (!string.IsNullOrWhiteSpace(download.ErrorMessage))
                {
                    builder.AppendLine($"    {download.ErrorMessage}");
                }
            }
        }

        if (result.Commands.Count > 0)
        {
            builder.AppendLine("Commands:");
            foreach (var command in result.Commands)
            {
                builder.AppendLine($"  $ {command.CommandText} -> {command.ExitStatus}");
                if (!string.IsNullOrWhiteSpace(command.ErrorOutput))
                {
                    builder.AppendLine($"    {command.ErrorOutput}");
                }
            }
        }

        return builder.ToString();
    }
}
