using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

// 按实测返回结构缩小的样例；剩余时间取自 2026-11-20 14:36:55（东八区）的实测值
public static class TowerSamples
{
    public static readonly DateTimeOffset FetchedAt = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    // 剩余约 16.5 天 → 12月7日 4:00 结束
    public const string Adversity = """
        {
          "isUnlock": true,
          "seasonEndTime": 1430574539,
          "difficultyList": [
            {
              "difficulty": 1, "difficultyName": "稳定区",
              "towerAreaList": [
                { "areaId": 1, "areaName": "残响之塔", "star": 3, "maxStar": 6,
                  "floorList": [
                    { "floor": 2, "star": 0, "roleList": null },
                    { "floor": 1, "star": 3, "roleList": [ { "roleId": 1304, "iconUrl": "https://example.com/1304.png" } ] }
                  ] }
              ]
            },
            {
              "difficulty": 3, "difficultyName": "深境区",
              "towerAreaList": [
                { "areaId": 2, "areaName": "回音之塔", "star": 6, "maxStar": 12, "floorList": [] },
                { "areaId": 1, "areaName": "残响之塔", "star": 12, "maxStar": 12, "floorList": [] }
              ]
            },
            {
              "difficulty": 4, "difficultyName": "超载区",
              "towerAreaList": []
            }
          ]
        }
        """;

    // 已结束约 8.4 天 → 11月12日 4:00 结束
    public const string Matrix = """
        {
          "isUnlock": true,
          "cycleId": 8,
          "endTime": -728961688,
          "reward": 11,
          "totalReward": 11,
          "seasonBeginTime": 1783627200000,
          "seasonEndTime": 1797883200000,
          "modeDetails": [
            { "modeId": 1, "hasRecord": true, "isUnlock": true, "score": 64769, "rank": 7, "passBoss": 5, "bossCount": 5, "round": 2,
              "teams": [
                { "round": 1, "score": 7961, "passBoss": 2, "bossCount": 5,
                  "roleList": [ { "roleId": 1409, "iconUrl": "https://example.com/1409.png", "skillBranchIndex": 0 } ],
                  "buffs": [ { "buffId": 34, "buffName": "异常效应强化", "buffIcon": "https://example.com/b34.png", "desc": "说明" } ] }
              ] },
            { "modeId": 0, "hasRecord": true, "isUnlock": true, "score": 10823, "rank": 3, "passBoss": 4, "bossCount": 4, "teams": [] }
          ]
        }
        """;

    // 剩余约 2.6 天 → 11月23日 4:00 结束
    public const string Slash = """
        {
          "isUnlock": true,
          "seasonEndTime": 220972703,
          "difficultyList": [
            { "difficulty": 1, "difficultyName": "再生海域-海隙", "allScore": 0, "maxScore": 15500, "teamIcon": "https://example.com/t1.png",
              "challengeList": [
                { "challengeId": 8, "challengeName": "涡流", "rank": null, "score": 0, "halfList": [] },
                { "challengeId": 7, "challengeName": "险滩", "rank": null, "score": 0, "halfList": [] }
              ] },
            { "difficulty": 0, "difficultyName": "禁忌海域", "allScore": 1730, "maxScore": 9600, "teamIcon": "https://example.com/t0.png",
              "challengeList": [
                { "challengeId": 6, "challengeName": "沉骨回湾", "rank": "S", "score": 1730,
                  "halfList": [
                    { "score": 870, "buffName": "遗落令旗-布道", "buffIcon": "https://example.com/h1.png", "buffDescription": "说明", "buffQuality": 3,
                      "roleList": [ { "roleId": 1603, "iconUrl": "https://example.com/1603.png" } ] },
                    { "score": 860, "buffName": "遗落令旗-审判", "buffIcon": "https://example.com/h2.png", "buffDescription": "说明", "buffQuality": 2,
                      "roleList": [] }
                  ] }
              ] }
          ]
        }
        """;

    public const string Locked = """{ "isUnlock": false }""";

    public static string For(TowerKind kind) => kind switch
    {
        TowerKind.Adversity => Adversity,
        TowerKind.Matrix => Matrix,
        _ => Slash,
    };
}
