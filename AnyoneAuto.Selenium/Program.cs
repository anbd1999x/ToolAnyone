using AnyoneAuto.Selenium.Configuration;
using AnyoneAuto.Selenium.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenQA.Selenium;
using Tools.Accounts;

internal class Program
{
    private static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);

        builder.Services
            .AddOptions<MetaMaskOptions>()
            .Bind(builder.Configuration.GetSection("MetaMask"));

        builder.Services.AddSingleton<IMetaMaskConfigProvider, MetaMaskConfigProvider>();
        builder.Services.AddSingleton<MetaMaskAutomation>();
        builder.Services.Configure<GoogleSheetsOptions>(builder.Configuration.GetSection("GoogleSheets"));
        builder.Services.AddSingleton<IAccountProvider, GoogleSheetsAccountProvider>();

        using var host = builder.Build();

        var automation = host.Services.GetRequiredService<MetaMaskAutomation>();
        var accountProvider = host.Services.GetService<IAccountProvider>();
        var context = new AutomationContext(automation);
        var cancellationSource = new CancellationTokenSource();

        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellationSource.Cancel();
            context.Dispose();
        };

        try
        {

            await DisplayMenuAsync(context, accountProvider, cancellationSource.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to run MetaMask automation: {ex.Message}");
            Console.Error.WriteLine(ex);
            Environment.ExitCode = 1;
        }
        finally
        {
            context.Dispose();
            cancellationSource.Dispose();
        }

        static MenuItem CreateMenuItem(string key, string description, Action<AutomationContext> action)
            => new(key, description, (ctx, _) =>
            {
                action(ctx);
                return Task.CompletedTask;
            });

        static async Task DisplayMenuAsync(AutomationContext context, IAccountProvider? accountProvider, CancellationToken cancellationToken)
        {
            var menuItems = new List<MenuItem>
            {
                CreateMenuItem("1", "Open MetaMask extension (manual login)", ctx => ctx.EnsureSessionStarted()),
                CreateMenuItem("2", "Open dashboard", ctx => ctx.OpenDashboard()),
                new("3", "Process configured accounts (resolve lock nodes)", async (ctx, token) =>
                {
                    if (accountProvider is null)
                    {
                        Console.WriteLine("Account provider not available. Skipping automated lock resolution.");
                        return;
                    }

                    await ProcessConfiguredAccountsAsync(accountProvider, ctx, token).ConfigureAwait(false);
                }),
                new("4", "Process locked accounts (resolve claim nodes)", async (ctx, token) =>
                {
                    if (accountProvider is null)
                    {
                        Console.WriteLine("Account provider not available. Skipping automated claim resolution.");
                        return;
                    }

                    await ProcessLockedAccountsAsync(accountProvider, ctx, token).ConfigureAwait(false);
                }),
            };

            var lookup = new Dictionary<string, MenuItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var menuItem in menuItems)
            {
                lookup[menuItem.Key] = menuItem;
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Console.WriteLine();
                Console.WriteLine("MetaMask automation menu:");
                foreach (var menuItem in menuItems)
                {
                    Console.WriteLine($" {menuItem.Key.PadLeft(2)} - {menuItem.Description}");
                }
                Console.WriteLine(" 0  - Exit");

                Console.Write("Select option: ");
                var choice = Console.ReadLine()?.Trim() ?? string.Empty;

                if (choice == "0" || choice.Equals("q", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                if (!lookup.TryGetValue(choice, out var selectedItem))
                {
                    Console.WriteLine("Invalid selection.");
                    continue;
                }

                try
                {
                    await selectedItem.Handler(context, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("Operation cancelled.");
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Action failed: {ex.Message}");
                }
            }
        }

        static async Task ProcessConfiguredAccountsAsync(IAccountProvider accountProvider, AutomationContext context, CancellationToken cancellationToken)
        {
            if (!accountProvider.IsConfigured)
            {
                Console.WriteLine("Account provider is not fully configured. Skipping automated account processing.");
                return;
            }

            var accounts = await accountProvider.GetAccountsAsync(cancellationToken).ConfigureAwait(false);
            var configuredAccounts = accounts
                .Where(account => account.Status == AccountStatusEnum.configured && !string.IsNullOrWhiteSpace(account.Fingerprint))
                .ToList();

            if (configuredAccounts.Count == 0)
            {
                Console.WriteLine("No configured accounts with fingerprint data found. Skipping automated lock resolution.");
                return;
            }

            Console.WriteLine($"Detected {configuredAccounts.Count} configured account(s) to process.");

            //var configuredAccounts2 = new List<AccountCredential> { configuredAccounts[0] };
            foreach (var account in configuredAccounts)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var fingerprint = account.Fingerprint!.Trim();
                //var fingerprint = "1508F6084BEB0F3CD03A5E516651D98777A8AAEE";

                try
                {

                    var isSuccess = context.ResolveLockNode(fingerprint);

                    if (!isSuccess)
                    {
                        Console.WriteLine($"No lockable nodes detected for account {account.Nickname} ({fingerprint}).");
                    }

                    await accountProvider.UpdateAccountStatusAsync(account, isSuccess ? AccountStatusEnum.locked : AccountStatusEnum.error_locked, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("Account processing cancelled.");
                    throw;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Failed to process account {account.Nickname} ({fingerprint}): {ex.Message}");
                }
            }
        }

        static async Task ProcessLockedAccountsAsync(IAccountProvider accountProvider, AutomationContext context, CancellationToken cancellationToken)
        {
            if (!accountProvider.IsConfigured)
            {
                Console.WriteLine("Account provider is not fully configured. Skipping automated account processing.");
                return;
            }

            var accounts = await accountProvider.GetAccountsAsync(cancellationToken).ConfigureAwait(false);
            var lockedAccounts = accounts
                .Where(account => account.Status == AccountStatusEnum.claimed && !string.IsNullOrWhiteSpace(account.Fingerprint))
                .ToList();

            if (lockedAccounts.Count == 0)
            {
                Console.WriteLine("No configured accounts with fingerprint data found. Skipping automated claim resolution.");
                return;
            }

            Console.WriteLine($"Detected {lockedAccounts.Count} configured account(s) to process.");

            //var configuredAccounts2 = new List<AccountCredential> { lockedAccounts[0] };

            foreach (var account in lockedAccounts)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var fingerprint = account.Fingerprint!.Trim();
                //var fingerprint = "1508F6084BEB0F3CD03A5E516651D98777A8AAEE";
                try
                {
                    var isSuccess = context.ResolveClaimNode(fingerprint);

                    if (!isSuccess)
                    {
                        Console.WriteLine($"No lockable nodes detected for account {account.Nickname} ({fingerprint}).");
                    }

                    await accountProvider.UpdateAccountStatusAsync(account, isSuccess ? AccountStatusEnum.claimed : AccountStatusEnum.error_claimed, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("Account processing cancelled.");
                    throw;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Failed to process account {account.Nickname} ({fingerprint}): {ex.Message}");
                }
                break;
            }
        }
    }
}

sealed class AutomationContext : IDisposable
{
    private readonly MetaMaskAutomation _automation;
    private IWebDriver? _driver;

    public AutomationContext(MetaMaskAutomation automation)
    {
        _automation = automation;
    }

    public void EnsureSessionStarted()
    {
        if (_driver != null)
        {
            Console.WriteLine("MetaMask session already running.");
            return;
        }
        _driver = _automation.StartChrome();
        _automation.OpenMetaMaskHome(_driver);
        Console.WriteLine("Opened MetaMask extension. Complete the login manually if prompted.");
    }

    public void ImportWallet()
    {
        if (!EnsureDriverAvailable())
        {
            return;
        }

        _automation.ImportWalletFromConfig(_driver!);
    }

    public void ConfirmApproval()
    {
        if (!EnsureDriverAvailable())
        {
            return;
        }

        _automation.ConfirmApproval(_driver!);
    }

    public void RejectApproval()
    {
        if (!EnsureDriverAvailable())
        {
            return;
        }

        _automation.RejectApproval(_driver!);
    }


    public bool ResolveLockNode(string fingerprint)
    {
        if (!EnsureDriverAvailable())
        {
            return false;
        }

        return _automation.ResolveLockNode(_driver!, fingerprint);
    }
    public bool ResolveClaimNode(string fingerprint)
    {
        if (!EnsureDriverAvailable())
        {
            return false;
        }

        return _automation.ResolveClaimNode(_driver!, fingerprint);
    }

    public void OpenDashboard(string? fingerprint = null, bool openInNewTab = true)
    {
        if (!EnsureDriverAvailable())
        {
            return;
        }

        _automation.OpenDashboard(_driver!, fingerprint, openInNewTab);
    }
    private bool EnsureDriverAvailable()
    {
        if (_driver != null)
        {
            return true;
        }

        Console.WriteLine("Start MetaMask first by choosing option 1.");
        return false;
    }

    public void Dispose()
    {
        if (_driver == null)
        {
            return;
        }

        try
        {
            _driver.Quit();
        }
        catch (Exception)
        {
            // ignore shutdown issues
        }
        finally
        {
            _driver.Dispose();
            _driver = null;
        }
    }
}

sealed record MenuItem(string Key, string Description, Func<AutomationContext, CancellationToken, Task> Handler);
