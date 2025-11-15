using System;
using AnyoneAuto.Ssh.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tools.Telegram;
using Tools.Accounts;

namespace AnyoneAuto.Ssh;

internal static class ServiceConfiguration
{
    public static ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();

        var services = new ServiceCollection();

        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging(builder =>
        {
            builder.AddConsole();
            builder.SetMinimumLevel(LogLevel.Information);
        });

        services.Configure<SshSettings>(configuration.GetSection("Ssh"));
        services.Configure<GoogleSheetsOptions>(configuration.GetSection("GoogleSheets"));

        services.AddTelegramAlerts(configuration.GetSection("Telegram"));

        services.AddSingleton<ConnectionOptionsFactory>();
        services.AddSingleton<SshCommandExecutor>();
        services.AddSingleton<IAccountProvider, GoogleSheetsAccountProvider>();

        return services.BuildServiceProvider();
    }
}
