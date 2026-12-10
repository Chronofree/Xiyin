namespace Xiyin.Tests.Community;

public static class GameDataSamples
{
    public const string Daily = """
        {"gameId":3,"userId":1,"serverTime":1795156615,"hasSignIn":true,"roleId":"100","roleName":"x",
         "energyData":{"name":"结晶波片","cur":135,"total":240,"refreshTimeStamp":1795194406,"expireTimeStamp":0},
         "livenessData":{"name":"活跃度","cur":0,"total":100,"refreshTimeStamp":0},
         "battlePassData":[{"name":"电台等级","cur":70,"total":0,"refreshTimeStamp":0},{"name":"本周经验","cur":0,"total":12000,"refreshTimeStamp":0}],
         "storeEnergyData":{"name":"结晶单质","cur":114,"total":480,"refreshTimeStamp":0},
         "towerData":{"name":"逆境深塔·深境区","cur":36,"total":36,"refreshTimeStamp":1796587200},
         "slashTowerData":{"name":"冥歌海墟·再生-湍渊","cur":3,"total":3,"refreshTimeStamp":1795377600},
         "weeklyData":{"name":"战歌重奏","cur":0,"total":3,"refreshTimeStamp":0},
         "weeklyRougeData":{"name":"千道门扉的异想","cur":0,"total":6000,"refreshTimeStamp":0},
         "newTowerData":{"name":"终焉矩阵-奇点扩张","cur":10823,"total":0,"refreshTimeStamp":1797883200},
         "weeklyFrameData":{"name":"周度游历","cur":0,"total":6000,"refreshTimeStamp":0}}
        """;

    public const string Base = """
        {"achievementCount":850,"activeDays":714,"energy":135,"level":80,"worldLevel":8,"serverTime":1795156623,
         "boxList":[{"boxName":"朴素奇藏箱","id":1,"num":1269}],
         "treasureBoxList":[{"id":1,"name":"朴素奇藏箱","num":839},{"id":2,"name":"基准奇藏箱","num":947},
                            {"id":3,"name":"精密奇藏箱","num":426},{"id":4,"name":"辉光奇藏箱","num":101}],
         "phantomBoxList":[{"id":1,"name":"潮汐之遗·绿","num":193},{"id":2,"name":"潮汐之遗·紫","num":175},{"id":3,"name":"潮汐之遗·金","num":175}]}
        """;
}
