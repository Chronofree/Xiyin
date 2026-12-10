using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Community;

namespace Xiyin.Features.AccountInfo;

// 队伍里的一个角色头像
public sealed partial class TowerRoleItem(TowerRole role) : ObservableObject, IIconItem
{
    public string IconUrl { get; } = role.IconUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    public partial ImageSource? Icon { get; set; }

    public bool ShowPlaceholder => Icon is null;
}

// 矩阵和海墟的增益
public sealed partial class TowerBuffItem(string name, string iconUrl, string description) : ObservableObject, IIconItem
{
    public string Name { get; } = name;

    public string Tooltip { get; } = description.Length > 0 ? $"{name}：{description}" : name;

    public string IconUrl { get; } = iconUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    public partial ImageSource? Icon { get; set; }

    public bool ShowPlaceholder => Icon is null;
}

// ===== 逆境深塔 =====

public sealed class TowerFloorItem(AdversityFloor floor)
{
    public string Label { get; } = TowerText.Floor(floor.Floor);

    // 每层最多 3 星：亮的和暗的分开写
    public string FilledStars { get; } = new('★', Math.Clamp(floor.Star, 0, 3));

    public string EmptyStars { get; } = new('★', 3 - Math.Clamp(floor.Star, 0, 3));

    public IReadOnlyList<TowerRoleItem> Roles { get; } = floor.Roles.Select(r => new TowerRoleItem(r)).ToList();
}

public sealed class TowerAreaItem(AdversityArea area)
{
    public string Name { get; } = area.Name;

    public string StarText { get; } = TowerText.Stars(area.Star, area.MaxStar);

    public IReadOnlyList<TowerFloorItem> Floors { get; } = area.Floors.Select(f => new TowerFloorItem(f)).ToList();
}

public sealed class TowerDifficultyItem(AdversityDifficulty difficulty)
{
    public string Name { get; } = difficulty.Name;

    public string StarText { get; } = TowerText.Stars(difficulty.Star, difficulty.MaxStar);

    public IReadOnlyList<TowerAreaItem> Areas { get; } = difficulty.Areas.Select(a => new TowerAreaItem(a)).ToList();
}

// ===== 终焉矩阵 =====

public sealed class MatrixTeamItem(MatrixTeam team, int index)
{
    public string Title { get; } = $"第 {index + 1} 队";

    public string ScoreText { get; } = TowerText.Number(team.Score);

    public string Summary { get; } = TowerText.MatrixTeam(team);

    public IReadOnlyList<TowerRoleItem> Roles { get; } = team.Roles.Select(r => new TowerRoleItem(r)).ToList();

    public IReadOnlyList<TowerBuffItem> Buffs { get; } = team.Buffs.Select(b => new TowerBuffItem(b.Name, b.IconUrl, b.Description)).ToList();
}

public sealed class MatrixModeItem(MatrixMode mode)
{
    public string Name { get; } = mode.Name;

    public string ScoreText { get; } = TowerText.Number(mode.Score);

    public string Summary { get; } = TowerText.MatrixMode(mode);

    public IReadOnlyList<MatrixTeamItem> Teams { get; } = mode.Teams.Select((t, i) => new MatrixTeamItem(t, i)).ToList();
}

// ===== 冥歌海墟 =====

public sealed class SlashHalfItem(SlashHalf half, int index)
{
    public string Label { get; } = TowerText.Half(index);

    public string ScoreText { get; } = TowerText.Number(half.Score);

    public TowerBuffItem Buff { get; } = new(half.BuffName, half.BuffIconUrl, half.BuffDescription);

    public bool HasBuff { get; } = half.BuffName.Length > 0;

    public IReadOnlyList<TowerRoleItem> Roles { get; } = half.Roles.Select(r => new TowerRoleItem(r)).ToList();
}

public sealed class SlashChallengeItem(SlashChallenge challenge)
{
    public string Name { get; } = challenge.Name;

    public string Rank { get; } = challenge.Rank;

    public bool HasRank { get; } = challenge.Rank.Length > 0;

    public string ScoreText { get; } = TowerText.Number(challenge.Score);

    public IReadOnlyList<SlashHalfItem> Halves { get; } = challenge.Halves.Select((h, i) => new SlashHalfItem(h, i)).ToList();
}

public sealed class SlashDifficultyItem(SlashDifficulty difficulty)
{
    public string Name { get; } = difficulty.Name;

    public string ScoreText { get; } = TowerText.SlashScore(difficulty);

    public IReadOnlyList<SlashChallengeItem> Challenges { get; } = difficulty.Challenges.Select(c => new SlashChallengeItem(c)).ToList();
}
