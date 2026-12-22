using LoootCreate.Models;
using Telegram.Bot;

namespace LoootCreate.Services.Telegram;

/// <summary>
/// 텔레그램 봇 API 연결(클라이언트)을 한 곳에서 만든다.
/// 수신(TelegramBotService)과 발신(당첨 알림)이 같은 클라이언트를 공유한다.
/// 토큰: 설정/환경변수(Telegram:BotToken)가 있으면 우선, 없으면 DB에서 읽어온 값.
/// </summary>
public class TelegramBotProvider
{
    /// <summary>토큰이 없으면 null (봇 없이 웹 서버만 동작)</summary>
    public ITelegramBotClient? Client { get; }

    public TelegramBotProvider(IConfiguration config)
    {
        string? token = config["Telegram:BotToken"];
        if (string.IsNullOrWhiteSpace(token)) token = AppConfig.TelegramBotToken;

        if (false == string.IsNullOrWhiteSpace(token))
            Client = new TelegramBotClient(token);
    }
}
