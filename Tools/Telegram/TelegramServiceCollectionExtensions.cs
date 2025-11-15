using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tools.Telegram;

public static class TelegramServiceCollectionExtensions
{
    private const string HttpClientName = "TelegramAlert";

    public static IServiceCollection AddTelegramAlerts(this IServiceCollection services, Action<TelegramOptions> configure)
    {
        if (services is null)
        {
            throw new ArgumentNullException(nameof(services));
        }

        if (configure is null)
        {
            throw new ArgumentNullException(nameof(configure));
        }

        ConfigureOptions(services)
            .Configure(configure);

        return AddTelegramCore(services);
    }

    public static IServiceCollection AddTelegramAlerts(this IServiceCollection services, IConfiguration configuration)
    {
        if (services is null)
        {
            throw new ArgumentNullException(nameof(services));
        }

        if (configuration is null)
        {
            throw new ArgumentNullException(nameof(configuration));
        }

        ConfigureOptions(services)
            .Bind(configuration);

        return AddTelegramCore(services);
    }

    private static OptionsBuilder<TelegramOptions> ConfigureOptions(IServiceCollection services)
        => services
            .AddOptions<TelegramOptions>()
            .Validate(static options => !options.Enabled || !string.IsNullOrWhiteSpace(options.BotToken), "Telegram bot token must be provided when alerts are enabled.")
            .Validate(static options => !options.Enabled || !string.IsNullOrWhiteSpace(options.ChatId), "Telegram chat id must be provided when alerts are enabled.")
            .ValidateOnStart();

    private static IServiceCollection AddTelegramCore(IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName)
            .ConfigureHttpClient((sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<TelegramOptions>>().Value;
                if (!options.Enabled)
                {
                    return;
                }

                client.BaseAddress = new Uri($"https://api.telegram.org/bot{options.BotToken}/", UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(30);
            });

        services.AddSingleton<ITelegramAlertService>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<TelegramOptions>>().Value;
            if (!options.Enabled)
            {
                return new NullTelegramAlertService(sp.GetRequiredService<ILogger<NullTelegramAlertService>>());
            }

            var factory = sp.GetRequiredService<IHttpClientFactory>();
            var client = factory.CreateClient(HttpClientName);
            return new TelegramAlertService(client, sp.GetRequiredService<IOptions<TelegramOptions>>(), sp.GetRequiredService<ILogger<TelegramAlertService>>());
        });

        return services;
    }

    private sealed class NullTelegramAlertService : ITelegramAlertService
    {
        private readonly ILogger<NullTelegramAlertService> _logger;

        public NullTelegramAlertService(ILogger<NullTelegramAlertService> logger)
        {
            _logger = logger;
        }

        public Task SendMessageAsync(string message, CancellationToken cancellationToken = default)
            => SendMessageAsync(message, null, cancellationToken);

        public Task SendMessageAsync(string message, string? overrideChatId, CancellationToken cancellationToken = default)
        {
            _logger.LogDebug("Telegram alerts are disabled. Skipping message dispatch.");
            return Task.CompletedTask;
        }
    }
}
