using System.Threading.RateLimiting;
using LoootCreate.Models;
using LoootCreate.Services;
using LoootCreate.Services.DB;
using LoootCreate.Services.Lottery;
using LoootCreate.Services.Telegram;

var builder = WebApplication.CreateBuilder(args);

// 1. 설정 (appsettings.json / 환경변수)
AppConfig.ConnectionString = builder.Configuration["ConnectionString"] ?? string.Empty;
if (string.IsNullOrEmpty(AppConfig.ConnectionString))
{
    Console.WriteLine("Config Load Fail. Exit");
    return;
}

// 2. DB 초기화 (텔레그램 봇 토큰도 여기서 DB로부터 로드됨)
DBManager.Instance.InitializeDBManagers();

// 3. 서비스 등록
builder.Services.AddSingleton<LottoMaker>();                 // 번호 생성 (기존 방식 그대로)
builder.Services.AddSingleton<LotteryPickDBManager>();       // 생성 번호 저장 / 당첨 대조
builder.Services.AddSingleton<LottoRequestService>();        // 번호 생성 요청 진입점 (웹 + 봇 공용)
builder.Services.AddSingleton<TelegramBotProvider>();        // 봇 API 연결 (수신/발신 공용)
builder.Services.AddSingleton<TelegramCommandHandler>();     // 봇 명령 처리
builder.Services.AddHostedService<TelegramBotService>();     // 봇 수신 (서버 내부에서 동작)
builder.Services.AddHostedService<LottoWinCheckService>();   // 당첨 대조 + 텔레그램 당첨 알림

// 공개 API라 같은 사용자의 과도한 요청(DB insert)을 막는다. Cloudflare 터널 뒤에서는 CF-Connecting-IP가 실제 IP.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("lotto", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Request.Headers["CF-Connecting-IP"].FirstOrDefault()
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

// 4. 로또 History 로드 (DB → 동행복권 api) : 봇/웹 요청을 받기 전에 완료
app.Services.GetRequiredService<LottoRequestService>().Initialize();

app.UseRateLimiter();

// 번호 요청 페이지 (wwwroot/index.html)
app.UseDefaultFiles();
app.UseStaticFiles();

// 5. 웹 요청
app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.Now }));

// POST /api/lotto?count=5&name=닉네임
app.MapPost("/api/lotto", async (int? count, string? name, LottoRequestService lotto, CancellationToken ct) =>
{
    try
    {
        return Results.Ok(await lotto.GenerateAsync(LottoRequester.Web(name), count, ct));
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        app.Logger.LogError(ex, "번호 생성/저장 실패 [web]");
        return Results.Problem("번호 저장에 실패했습니다. 잠시 후 다시 시도해주세요.", statusCode: StatusCodes.Status500InternalServerError);
    }
}).RequireRateLimiting("lotto");

app.Run();
