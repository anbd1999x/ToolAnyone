using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tools.Telegram;

public sealed class TelegramAlertService : ITelegramAlertService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly TelegramOptions _options;
    private readonly ILogger<TelegramAlertService> _logger;

    public TelegramAlertService(HttpClient httpClient, IOptions<TelegramOptions> options, ILogger<TelegramAlertService> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task SendMessageAsync(string message, CancellationToken cancellationToken = default)
        => SendMessageAsync(message, null, cancellationToken);

    public async Task SendMessageAsync(string message, string? overrideChatId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("Message cannot be null or whitespace.", nameof(message));
        }

        var chatId = overrideChatId ?? _options.ChatId;
        if (string.IsNullOrWhiteSpace(chatId))
        {
            throw new InvalidOperationException("Telegram chat id is required. Configure TelegramOptions.ChatId or pass an override value.");
        }

        var request = new TelegramSendMessageRequest(chatId, message, _options.ParseMode);

        using var response = await _httpClient.PostAsJsonAsync("sendMessage", request, SerializerOptions, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            _logger.LogInformation("Sent Telegram alert to chat {ChatId}.", chatId);
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogError("Failed to send Telegram alert. StatusCode: {StatusCode}, Body: {Body}", response.StatusCode, body);
        response.EnsureSuccessStatusCode();
    }

    private sealed record TelegramSendMessageRequest(string chat_id, string text, string? parse_mode);
}
