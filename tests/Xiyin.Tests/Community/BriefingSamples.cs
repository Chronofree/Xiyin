namespace Xiyin.Tests.Community;

// 按 2026-11-20 实测返回结构缩小的样例
public static class BriefingSamples
{
    public const string Periods = """
        {"weeks":[{"title":"10月26日~11月1日","index":202644},{"title":"11月16日~11月22日","index":202647},
                  {"title":"11月2日~11月8日","index":202645},{"title":"11月9日~11月15日","index":202646}],
         "months":[{"title":"9月","index":202609},{"title":"10月","index":202610},{"title":"11月","index":202611}],
         "versions":[{"title":"3.8版本","index":30800},{"title":"3.7版本","index":30700}]}
        """;

    public const string Month = """
        {"itemList":[
           {"type":1,"total":4358986,"inc":"11%","detail":[{"type":"其他","num":351125,"sort":1},{"type":"日常挑战","num":1928000,"sort":0}]},
           {"type":2,"total":7512,"inc":"31%","detail":[{"type":"日常挑战","num":1790,"sort":0},{"type":"海市兑换","num":0,"sort":6}]},
           {"type":3,"total":10,"inc":"","detail":[{"type":"海市兑换","num":7,"sort":6}]},
           {"type":4,"total":15,"inc":null,"detail":[]}],
         "totalCoin":4358986,"totalStar":7512,"coinInc":"11%","starInc":"31%",
         "copyWriting":"文案","recommend":null}
        """;

    // 旧结构：只有贝币和星声
    public const string Legacy = """
        {"totalCoin":435000,"totalStar":300,"coinInc":null,"starInc":"5%",
         "coinList":[{"type":"日常挑战","num":325000,"sort":0}],"starList":[{"type":"日常挑战","num":240,"sort":0}]}
        """;
}
