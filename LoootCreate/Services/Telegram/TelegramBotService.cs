using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace LoootCreate.Services.Telegram;

/// <summary>
/// 웹 서버 내부에서 도는 텔레그램 봇(long polling).
/// 서버 수명주기에 묶여 시작/종료되고, 연결 실패 시 재시도한다.
/// 봇이 죽어도 웹 서버는 계속 동작한다.
/// </summary>
public class TelegramBotService : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    private readonly TelegramCommandHandler handler;
    private readonly TelegramBotProvider provider;
    private readonly ILogger<TelegramBotService> logger;

    public TelegramBotService(TelegramCommandHandler handler, TelegramBotProvider provider, ILogger<TelegramBotService> logger)
    {
        this.handler = handler;
        this.provider = provider;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var bot = provider.Client;
        if (bot == null)
        {
            logger.LogError("Telegram bot token이 없습니다. 봇 없이 웹 서버만 동작합니다.");
            return;
        }

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = [UpdateType.Message]
        };

        while (false == stoppingToken.IsCancellationRequested)
        {
            try
            {
                var me = await bot.GetMe(stoppingToken);
                logger.LogInformation("Start listening for @{Username}", me.Username);

                // stoppingToken이 취소될 때까지 반환하지 않는다.
                await bot.ReceiveAsync(HandleUpdateAsync, HandleErrorAsync, receiverOptions, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Telegram 연결 실패. {Delay}초 후 재시도", RetryDelay.TotalSeconds);

                try { await Task.Delay(RetryDelay, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        logger.LogInformation("Telegram bot stopped");
    }

    private async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken ct)
    {
        if (update.Message is not Message message) return;

        try
        {
            await handler.HandleAsync(bot, message, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "메시지 처리 실패 [{ChatId}]", message.Chat.Id);
        }
    }

    private Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken ct)
    {
        logger.LogError(exception, "Telegram polling error");
        return Task.CompletedTask;
    }
}
