using System.Text;
using LoootCreate.Services.Lottery;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LoootCreate.Services.Telegram;

/// <summary>
/// 텔레그램 메시지 → 명령 해석 → 응답.
/// 연결/수신(TelegramBotService)과 분리되어 있어 명령 추가는 여기만 고치면 된다.
/// </summary>
public class TelegramCommandHandler
{
    private const string HelpText =
        "/lotto - 로또 번호 5게임 생성\n" +
        "/lotto 3 - 게임 수 지정 (최대 10)\n" +
        "/help - 도움말";

    private readonly LottoRequestService lotto;
    private readonly ILogger<TelegramCommandHandler> logger;

    public TelegramCommandHandler(LottoRequestService lotto, ILogger<TelegramCommandHandler> logger)
    {
        this.lotto = lotto;
        this.logger = logger;
    }

    public async Task HandleAsync(ITelegramBotClient bot, Message message, CancellationToken ct)
    {
        // 텍스트가 아닌 메시지(사진, 스티커 등)는 무시
        if (string.IsNullOrWhiteSpace(message.Text)) return;

        logger.LogInformation("Recv Chat [{ChatId}] : {Text}", message.Chat.Id, message.Text);

        var (command, arg) = Parse(message.Text);

        switch (command)
        {
            case "/lotto":
                int? count = int.TryParse(arg, out int n) ? n : null;
                await SendLottoAsync(bot, message, count, ct);
                break;

            case "/start":
            case "/help":
                await bot.SendMessage(message.Chat, HelpText, cancellationToken: ct);
                break;

            default:
                await bot.SendMessage(message.Chat, $"존재하지 않는 메뉴입니다.\n\n{HelpText}", cancellationToken: ct);
                break;
        }
    }

    private async Task SendLottoAsync(ITelegramBotClient bot, Message message, int? count, CancellationToken ct)
    {
        // 채팅 ID로 기록해 두면 당첨 시 같은 채팅으로 알림을 보낼 수 있다.
        var requester = LottoRequester.Telegram(message.Chat.Id, message.From?.Username ?? message.From?.FirstName);

        LottoResult result;
        try
        {
            result = await lotto.GenerateAsync(requester, count, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "번호 생성/저장 실패 [{ChatId}]", message.Chat.Id);
            await bot.SendMessage(message.Chat, "번호 저장에 실패했습니다. 잠시 후 다시 시도해주세요.", cancellationToken: ct);
            return;
        }

        await bot.SendMessage(message.Chat, FormatLotto(result), cancellationToken: ct);
    }

    /// <summary>"/lotto@MyBot 3" → ("/lotto", "3")</summary>
    private static (string command, string? arg) Parse(string text)
    {
        var parts = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

        string command = parts[0].ToLowerInvariant();
        int at = command.IndexOf('@');
        if (at >= 0) command = command[..at];

        return (command, parts.Length > 1 ? parts[1] : null);
    }

    private static string FormatLotto(LottoResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"제 {result.DrawNo}회 로또 번호 ({result.CreatedAt:yyyy-MM-dd HH:mm:ss})");

        foreach (var game in result.Games)
            sb.AppendLine(game.ToString());

        sb.AppendLine();
        sb.Append("당첨되면 이 채팅으로 알려드립니다.");

        return sb.ToString();
    }
}
