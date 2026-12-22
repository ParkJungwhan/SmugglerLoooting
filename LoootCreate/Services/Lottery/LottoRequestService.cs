using LoootCreate.Services.DB;

namespace LoootCreate.Services.Lottery;

/// <summary>한 게임(6개 번호)</summary>
public sealed record LottoGame(int No, int[] Numbers)
{
    public override string ToString() => $"{No}: {string.Join(", ", Numbers)}";
}

/// <summary>번호를 요청한 사람. 나중에 당첨자를 찾는 기준이 된다.</summary>
public sealed record LottoRequester(string Source, string? Id, string? Name)
{
    private const int MaxLength = 64;

    public static LottoRequester Telegram(long chatId, string? name) => new("telegram", chatId.ToString(), Clean(name));

    public static LottoRequester Web(string? name) => new("web", null, Clean(name));

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        value = value.Trim();
        return value.Length > MaxLength ? value[..MaxLength] : value;
    }
}

/// <summary>번호 생성 요청 1건의 결과</summary>
public sealed record LottoResult(Guid RequestId, int DrawNo, DateTime CreatedAt, IReadOnlyList<LottoGame> Games);

/// <summary>
/// 번호 생성 요청의 단일 진입점.
/// 웹 API와 텔레그램 봇이 모두 이 서비스를 통해서만 번호를 요청한다.
/// 번호 생성 방식 자체(LottoMaker)는 건드리지 않는다.
/// </summary>
public class LottoRequestService
{
    public const int DefaultGameCount = 5;
    public const int MaxGameCount = 10;

    private readonly LottoMaker maker;
    private readonly LotteryPickDBManager pickDB;

    // LottoMaker는 static 배열을 섞어 쓰므로 동시 요청(웹 + 봇)을 직렬화한다.
    private readonly Lock gate = new();

    public LottoRequestService(LottoMaker maker, LotteryPickDBManager pickDB)
    {
        this.maker = maker;
        this.pickDB = pickDB;
    }

    /// <summary>당첨 이력 로드(DB + 동행복권). 서버 시작 시 1회 호출.</summary>
    public void Initialize()
    {
        maker.Init();
    }

    /// <summary>
    /// 번호 생성 → DB 저장 → 반환.
    /// 저장에 실패하면 예외를 던져 번호를 내보내지 않는다(저장 안 된 번호는 당첨 확인이 불가능).
    /// </summary>
    public async Task<LottoResult> GenerateAsync(LottoRequester requester, int? count = null, CancellationToken ct = default)
    {
        int gameCount = Math.Clamp(count ?? DefaultGameCount, 1, MaxGameCount);

        var games = new List<LottoGame>(gameCount);

        lock (gate)
        {
            for (int i = 0; i < gameCount; i++)
                games.Add(new LottoGame(i + 1, maker.MakeNumber()));
        }

        var result = new LottoResult(Guid.NewGuid(), LottoDrawCalendar.TargetDrawNo(DateTime.UtcNow), DateTime.Now, games);

        await pickDB.InsertPicksAsync(result, requester, ct);

        return result;
    }
}
