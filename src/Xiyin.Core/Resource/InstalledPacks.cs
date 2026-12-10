using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

// 本机已安装的包体合在一起看：共用的资源包（如公共资源包）只算一次，本机版本取包含它的包体里最低的
public sealed class InstalledPacks
{
    private readonly Dictionary<string, string> _localVersions;

    private InstalledPacks(
        IReadOnlyList<ResourceBundle> bundles,
        IReadOnlyList<ResourcePack> packs,
        Dictionary<string, string> localVersions,
        ResourceRelease release)
    {
        Bundles = bundles;
        Packs = packs;
        _localVersions = localVersions;
        Release = release;
    }

    // 有版本的包体
    public IReadOnlyList<ResourceBundle> Bundles { get; }

    // 这个版本清单里的资源包，不重复
    public IReadOnlyList<ResourcePack> Packs { get; }

    public ResourceRelease Release { get; }

    public string LowestVersion => LowestOf(Bundles)!;

    public string LocalVersionOf(ResourcePack pack) => _localVersions[pack.Name];

    // 比本机新的资源包
    public IEnumerable<ResourcePack> Outdated() =>
        Packs.Where(p => ResourceUpdatePlanner.IsNewer(p.Version, LocalVersionOf(p)));

    // 包体 → 它的资源包名，写官方版本记录用
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PackNamesByBundle() =>
        Bundles.ToDictionary(
            b => b.Name,
            b => (IReadOnlyList<string>)Release.PacksOf(b.Name)!.Select(p => p.Name).ToList(),
            StringComparer.OrdinalIgnoreCase);

    // 没有版本的包体不算安装；有包体在清单里找不到时返回 null
    public static InstalledPacks? Resolve(ResourceRelease release, IEnumerable<ResourceBundle> installed)
    {
        var bundles = installed.Where(b => b.Version is not null).ToList();
        if (bundles.Count == 0)
        {
            return null;
        }

        var packs = new List<ResourcePack>();
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bundle in bundles)
        {
            if (release.PacksOf(bundle.Name) is not { } bundlePacks)
            {
                return null;
            }

            foreach (var pack in bundlePacks)
            {
                if (versions.TryGetValue(pack.Name, out var known))
                {
                    versions[pack.Name] = Lower(known, bundle.Version!);
                }
                else
                {
                    versions[pack.Name] = bundle.Version!;
                    packs.Add(pack);
                }
            }
        }

        return new InstalledPacks(bundles, packs, versions, release);
    }

    // 有版本的包体里最低的版本；都没有版本时为 null
    public static string? LowestOf(IEnumerable<ResourceBundle> installed) =>
        installed.Select(b => b.Version).OfType<string>().Aggregate((string?)null, (lowest, v) => lowest is null ? v : Lower(lowest, v));

    // 例如 UHD,HD
    public static string NamesOf(IEnumerable<ResourceBundle> installed) =>
        string.Join(",", installed.Where(b => b.Version is not null).Select(b => b.Name));

    private static string Lower(string a, string b) => ResourceUpdatePlanner.IsNewer(a, b) ? b : a;
}
