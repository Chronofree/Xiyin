namespace Xiyin.Tests.Gacha;

public static class GameLogSamples
{
    public const string Host = "https://aki-gm-resources.aki-game.com/aki/gacha/index.html#/record";

    public static string Link(string recordId = "rec0001", string separator = "&") =>
        Host + "?svr_id=svr0001" + separator + "player_id=100000001" + separator + "lang=zh-Hans"
        + separator + "gacha_id=100001" + separator + "gacha_type=2" + separator + "svr_area=cn"
        + separator + "record_id=" + recordId + separator + "resources_id=pool0001" + separator + "platform=PC";

    public static string JsonLine(string link) =>
        "[2026.11.04-22.55.43:200][541][GameThread]Sharphereal: Display: [C#][36945][Info][KuroSdk][YZY][76464] "
        + "OpenWebView [sdkJson: {\"title\":\"\",\"url\":\"" + link + "\",\"transparent\":true,\"titlebar\":false}]";

    public static string UrlLine(string link) =>
        "[2026.11.04-22.55.43:262][546][GameThread]Sharphereal: Display: [C#][36962][Info][KuroSdk][YZY][76469] "
        + "sdklog [Info: level=1,msg=[KUROGAME][krwebclientlauncher.cpp:767][openWebViewByWebclient] webclient: webviewId=10000000000001 url="
        + link + " dlgType=3]";

    public static byte[] Obfuscate(byte[] plain) =>
        plain.Select(b => (byte)(b ^ ((b & 1) == 0 ? 0xA5 : 0xEF))).ToArray();
}