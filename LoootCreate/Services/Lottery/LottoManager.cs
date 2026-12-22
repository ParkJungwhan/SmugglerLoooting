using LoootCreate.Models;
using LoootCreate.Services.DB;
using LoootCreate.Services.Network;

namespace LoootCreate.Services.Lottery;

public class LottoManager
{
    public HashSet<string> hash { get; private set; }

    private int lastestDrawNo = 0;

    private LottoWebManager webManager;
    private DateOnly lastestWeekDate;

    // 지역 변수로 두면 GC가 타이머를 수거해 주기 갱신이 어느 순간 멈춘다. 필드로 잡아 둔다.
    private readonly Timer timer;

    // 시작 시 로드와 타이머 갱신이 겹치지 않도록 한다.
    private readonly object loadLock = new object();

    public LottoManager()
    {
        webManager = new LottoWebManager();

        timer = new Timer((e) =>
        {
            // 타이머 콜백에서 예외가 새면 프로세스가 죽는다. 기록만 하고 다음 주기에 다시 시도한다.
            try
            {
                UpdateLastestWeekDateLottery();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"{DateTime.Now}\t최신 로또 갱신 실패: {ex.Message}");
            }
        }, null, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
    }

    public void AllHistoryLoad()
    {
        lock (loadLock)
        {
            // DB에서 모든 로또 히스토리 가져오기
            // 번호 생성 쪽이 읽는 중인 hash를 직접 고치지 않도록, 새로 만든 뒤 마지막에 한 번에 교체한다.
            var newHash = DBManager.Instance.LotteryDB.AllHistory();
            lastestDrawNo = DBManager.Instance.LotteryDB.LastestDrawNo;

            try
            {
                SyncFromWeb(newHash);
            }
            finally
            {
                hash = newHash;
            }
        }
    }

    private void SyncFromWeb(HashSet<string> hash)
    {
        //Web에서 가져오기
        var lastweeklottodata = webManager.GetLottoLatestData();    //1209
        if (lastweeklottodata == null || lastweeklottodata.data?.list == null || lastweeklottodata.data.list.Count == 0)
        {
            Console.WriteLine($"{DateTime.Now}\t최신 로또 데이터 조회 실패. 다음 주기에 다시 시도");
            return;
        }

        if (lastweeklottodata.IsSuccess)
        {
            // 데이터를 정상적으로 받아옴(이걸 기준으로 그동안의 데이터 가져오기)
            int lastweekIdx = lastweeklottodata.data.list[0].ltEpsd;
            Console.WriteLine($"최신 로또 데이터 회차: {lastweekIdx}");

            if (false == DateTime.TryParseExact(lastweeklottodata.data.list[0].ltRflYmd, "yyyyMMdd",
                null, System.Globalization.DateTimeStyles.None, out DateTime parsedDate))
            {
                Console.WriteLine("날짜 파싱 실패");
                return;
            }

            lastestWeekDate = DateOnly.FromDateTime(parsedDate);

            // 이미 저장된 회차의 다음 회차부터 조회 (저장된 회차를 다시 넣으면 중복 키 오류로 전체가 실패)
            int startDrawNo = lastestDrawNo + 1;

            // 차이만큼 데이터 가져오기
            if (lastweekIdx >= startDrawNo)
            {
                var addlottoInfo = webManager.GetLottoRangeData(startDrawNo, lastweekIdx);
                Console.WriteLine($"로또 데이터 조회: {startDrawNo} ~ {lastweekIdx}");

                if (addlottoInfo != null && addlottoInfo.IsSuccess && addlottoInfo.data?.list != null && addlottoInfo.data.list.Count > 0)
                {
                    // 받아온 데이터의 가장 최신 회차
                    lastestDrawNo = addlottoInfo.data.list.Max(x => x.ltEpsd);

                    List<LotteryNumber> lstLotto = new List<LotteryNumber>(addlottoInfo.data.list.Count());

                    foreach (var item in addlottoInfo.data.list)
                    {
                        lstLotto.Add(new LotteryNumber()
                        {
                            lotteryid = item.ltEpsd,
                            Num1 = (byte)item.tm1WnNo,
                            Num2 = (byte)item.tm2WnNo,
                            Num3 = (byte)item.tm3WnNo,
                            Num4 = (byte)item.tm4WnNo,
                            Num5 = (byte)item.tm5WnNo,
                            Num6 = (byte)item.tm6WnNo,
                            bonusnum = (byte)item.bnsWnNo
                        });
                    }

                    // DB에 넣기

                    DBManager.Instance.LotteryDB.InsertLotteryNumbers(lstLotto);
                    Console.WriteLine($"로또 데이터 추가 완료: {lstLotto.Count()}개");

                    DBManager.Instance.LotteryDB.InsertLotteryAllInfoNumbers(addlottoInfo.data.list);
                    Console.WriteLine($"로또 데이터 추가 완료: {addlottoInfo.data.list.Count()}개");

                    foreach (var item in lstLotto)
                    {
                        string sKey = $"{item.Num1},{item.Num2},{item.Num3},{item.Num4},{item.Num5},{item.Num6}";
                        hash.Add(sKey);
                    }
                }
            }
        }
    }

    private void UpdateLastestWeekDateLottery()
    {
        // 현재의 시간이 마지막 로또 날짜보다 일주일 뒤 이후인지 확인
        var nowDate = DateOnly.FromDateTime(DateTime.Now);

        // 아직 최신 회차 날짜를 한 번도 못 받았으면(시작 시 조회 실패) 여기서 멈추지 않고 다시 시도한다.
        if (hash == null) return;   // 시작 시 로드 전

        var nextweek = lastestWeekDate.AddDays(7);
        if (lastestWeekDate == DateOnly.MinValue || nextweek < nowDate) // 일주일 뒤다
        {
            Console.WriteLine($"{DateTime.Now}\t최신 로또 갱신");
            AllHistoryLoad();
        }
    }
}