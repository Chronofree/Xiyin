using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaReconcilerTests
{
    private const string Player = "100000001";

    // 角色常驻唤取，不判断是否歪了
    private const int Pool = 3;

    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();
    private static readonly DateTimeOffset Now = new(2027, 12, 1, 0, 0, 0, TimeSpan.Zero);

    // 随机生成真实的抽卡过程，本机只有后面一段，前面的全部补全；再拿到更早的官方记录
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 补全后再合并更早的官方记录_五星和抽数都和真实的一致(bool complete)
    {
        var tested = 0;
        for (var seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            var truth = History(random);
            var localFrom = SecondStart(truth, random.Next(1, truth.Count));
            var local = truth.Skip(localFrom).ToList();
            var expected = FiveStars(truth);
            if (Complete(truth, localFrom, random) is not { } completed)
            {
                continue;
            }

            tested++;
            Assert.Equal(expected, FiveStars(completed));

            var official = truth.Skip(SecondStart(truth, random.Next(0, localFrom + 1))).ToList();
            var merged = Merge(completed, official, complete, seed);

            Assert.Equal(expected, FiveStars(merged));
            Assert.Empty(official.Except(merged));
            Assert.Empty(local.Except(merged));
            Assert.Equal(merged.Count, merged.Select(r => r.Id).Distinct().Count());

            // 再更新一次不会再变
            Assert.Equal(expected, FiveStars(Merge(merged, official, complete, seed)));
        }

        Assert.True(tested > 100, $"只测到 {tested} 次");
    }

    [Fact]
    public void 平时更新_只有更新的记录_补全的不动()
    {
        var tested = 0;
        for (var seed = 0; seed < 50; seed++)
        {
            var truth = History(new Random(seed));
            var localFrom = SecondStart(truth, truth.Count / 2);
            var known = truth.Take(SecondStart(truth, truth.Count - 20)).ToList();
            if (Complete(known, localFrom, new Random(seed)) is not { } completed)
            {
                continue;
            }

            // 接口每次都返回本机最早一条以后的全部记录
            var adjustment = new GachaReconciler(Catalog).Reconcile(completed, truth.Skip(localFrom).ToList(), complete: true);

            tested++;
            Assert.Empty(adjustment.Removed);
            Assert.Empty(adjustment.Added);
        }

        Assert.True(tested > 10, $"只测到 {tested} 次");
    }

    [Fact]
    public void 没有补全的记录_不调整()
    {
        var truth = History(new Random(1));

        var adjustment = new GachaReconciler(Catalog).Reconcile(truth.Skip(20).ToList(), truth, complete: true);

        Assert.Empty(adjustment.Removed);
        Assert.Empty(adjustment.Added);
    }

    [Fact]
    public void 日期差几天的同名五星_保留并提示核对()
    {
        var time = new DateTimeOffset(2026, 3, 1, 0, 0, 1, GachaRecordIds.ServerOffset);
        GachaRecord manual = new(Player, GachaRecordIds.ForCompleted(time, Pool, 1), Pool, time, "1", "维里奈", "角色", 5, 1, GachaRecordSource.Manual);
        var official = GachaRecordIds.Assign(Player, Pool, [GachaSamples.Item("2026-03-04 12:00:00", "维里奈", "1", "角色", 5)]);

        var adjustment = new GachaReconciler(Catalog).Reconcile([manual], official, complete: true);

        Assert.Empty(adjustment.Removed);
        Assert.Equal(new[] { "维里奈" }, adjustment.Suspects);
    }

    // 按用户的做法补全：更早的五星只写日期和抽数，本机第一个五星改成实际抽数
    private static List<GachaRecord>? Complete(List<GachaRecord> truth, int localFrom, Random random)
    {
        var local = truth.Skip(localFrom).ToList();
        var pool = Catalog.Find(Pool);
        var rows = new List<GachaSheetRow>();
        foreach (var five in GachaStats.Compute(pool, truth, Catalog.StandardFiveStars).FiveStars)
        {
            var isLocal = five.Record.Time >= local[0].Time;
            var time = isLocal ? five.Record.Time : five.Record.Time.AddTicks(-five.Record.Time.TimeOfDay.Ticks);

            // 和本机最早的记录在同一天时，只写日期分不出先后
            if (!isLocal && time.Date == local[0].Time.Date)
            {
                return null;
            }

            rows.Add(new GachaSheetRow(
                rows.Count + 2, time, isLocal ? GachaTimePrecision.Second : GachaTimePrecision.Day,
                pool, five.Record.Name, "", 5, five.Pulls, isLocal));
            if (isLocal)
            {
                break;
            }
        }

        var items = new GachaItems(truth);
        var plan = new GachaCompletion(Player, items, Catalog.StandardFiveStars, Now, random)
            .Plan(local, new GachaSheetReadResult(rows, []));
        Assert.Empty(plan.Problems);
        return Sorted(local.Concat(plan.Records));
    }

    private static List<GachaRecord> Merge(List<GachaRecord> existing, List<GachaRecord> official, bool complete, int seed)
    {
        var adjustment = new GachaReconciler(Catalog, new Random(seed)).Reconcile(existing, official, complete);
        Assert.All(adjustment.Removed, r => Assert.NotEqual(GachaRecordSource.Official, r.Source));
        Assert.Empty(adjustment.Dropped);
        return Sorted(existing.Except(adjustment.Removed).Union(official).Concat(adjustment.Added));
    }

    private static List<GachaRecord> Sorted(IEnumerable<GachaRecord> records) =>
        records.OrderBy(r => r.Time).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();

    private static IEnumerable<(string Name, int Pulls)> FiveStars(List<GachaRecord> records) =>
        GachaStats.Compute(Catalog.Find(Pool), records, Catalog.StandardFiveStars).FiveStars.Select(f => (f.Record.Name, f.Pulls));

    // 单抽和十连混着来，80 抽保底
    private static List<GachaRecord> History(Random random)
    {
        var records = new List<GachaRecord>();
        var time = new DateTimeOffset(2024, 6, 1, 12, 0, 0, GachaRecordIds.ServerOffset);
        var total = random.Next(80, 500);
        var pity = 0;
        while (records.Count < total)
        {
            var batch = new List<GachaApiItem>();
            for (var i = random.NextDouble() < 0.6 ? 10 : 1; i > 0; i--)
            {
                pity++;
                var five = pity >= 80 || random.NextDouble() < (pity > 60 ? 0.05 : 0.012);
                batch.Add(five
                    ? new GachaApiItem($"5{records.Count + batch.Count}", $"五星{records.Count + batch.Count}", "角色", 5, 1, time)
                    : pity % 10 == 0
                        ? new GachaApiItem("4", "四星", "角色", 4, 1, time)
                        : new GachaApiItem("3", "三星", "武器", 3, 1, time));
                pity = five ? 0 : pity;
            }

            batch.Reverse();
            records.AddRange(GachaRecordIds.Assign(Player, Pool, batch));
            time = time.AddSeconds(random.Next(3, 40)).AddDays(random.Next(4) == 0 ? random.Next(1, 6) : 0);
        }

        return records;
    }

    // 不从同一秒的中间切开
    private static int SecondStart(List<GachaRecord> records, int index)
    {
        while (index > 0 && index < records.Count && records[index].Time == records[index - 1].Time)
        {
            index--;
        }

        return index;
    }
}
