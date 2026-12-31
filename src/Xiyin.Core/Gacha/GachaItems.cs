namespace Xiyin.Core.Gacha;

public sealed record GachaItem(string ItemId, string Name, string ItemType, int Rank);

// 从本机已有的记录里整理出的物品名单
public sealed class GachaItems
{
    // 本机没有出现过的物品不知道编号，用名称代替
    private const string NameOnlyPrefix = "name:";

    // 常驻五星角色会影响是否歪了的判断，没抽到过也要认得
    private static readonly GachaItem[] StandardCharacters =
    [
        new("1104", "凌阳", GachaIconIndex.CharacterType, 5),
        new("1203", "安可", GachaIconIndex.CharacterType, 5),
        new("1301", "卡卡罗", GachaIconIndex.CharacterType, 5),
        new("1405", "鉴心", GachaIconIndex.CharacterType, 5),
        new("1503", "维里奈", GachaIconIndex.CharacterType, 5),
    ];

    private readonly Dictionary<string, GachaItem> _byName = new(StringComparer.Ordinal);

    public GachaItems(IEnumerable<GachaRecord> records)
    {
        // 官方记录的编号优先
        foreach (var record in records.OrderBy(r => r.Source))
        {
            _byName.TryAdd(record.Name, new GachaItem(record.ItemId, record.Name, record.ItemType, record.Rank));
        }

        foreach (var item in StandardCharacters)
        {
            _byName.TryAdd(item.Name, item);
        }

        ThreeStars = OfRank(3);
        FourStars = OfRank(4);
    }

    // 自动补齐时从这里随机选
    public IReadOnlyList<GachaItem> ThreeStars { get; }

    public IReadOnlyList<GachaItem> FourStars { get; }

    public GachaItem? Find(string name) => _byName.GetValueOrDefault(name);

    public static bool IsNameOnly(string itemId) => itemId.StartsWith(NameOnlyPrefix, StringComparison.Ordinal);

    public static GachaItem NameOnly(string name, string itemType, int rank) =>
        new(NameOnlyPrefix + name, name, itemType, rank);

    private List<GachaItem> OfRank(int rank) =>
        _byName.Values
            .Where(i => i.Rank == rank && !IsNameOnly(i.ItemId))
            .OrderBy(i => i.ItemId, StringComparer.Ordinal)
            .ToList();
}
