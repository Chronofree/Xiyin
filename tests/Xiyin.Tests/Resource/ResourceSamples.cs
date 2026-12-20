namespace Xiyin.Tests.Resource;

// 按 2026-11-21 实测的清单结构缩小而成，数字只用于测试
public static class ResourceSamples
{
    public const string Index = """
        {
          "cdnList": [
            {"P": 8714, "url": "https://cdn-a.example/", "K1": 1, "K2": 1},
            {"P": 10, "url": "https://cdn-b.example", "K1": 1, "K2": 1},
            {"P": 1, "url": "http://insecure.example/"}
          ],
          "resourcePacks": {
            "common": {
              "version": "3.8.0",
              "indexFile": "g/3.8.0/common/indexFile.json",
              "indexFileMd5": "936a07a04ba9ac09f124f6c0d4bd00a2",
              "baseUrl": "g/3.8.0/zip/",
              "size": 42602068827,
              "unCompressSize": 42602068827,
              "patchType": "patch",
              "patchConfig": [
                {"version": "3.0.0", "indexFile": "g/3.8.0/common/3.0.0/indexFile.json", "indexFileMd5": "fa8e", "baseUrl": "g/3.8.0/zip/", "size": 42025052614, "unCompressSize": 42025052614, "ext": {}},
                {"version": "3.7.1", "indexFile": "g/3.8.0/common/3.7.1/indexFile.json", "indexFileMd5": "c371", "baseUrl": "g/3.8.0/common/3.7.1/resources", "size": 9123456789, "unCompressSize": 42602068827, "ext": {"requiredDiskSpace": 7285603441, "deltaSize": 76658330, "maxFileSize": 1503111455}}
              ]
            },
            "uhd": {
              "version": "3.8.0",
              "indexFile": "g/3.8.0/uhd/indexFile.json",
              "indexFileMd5": "520948a402cd2a8b2b2d7b4543da5701",
              "baseUrl": "g/3.8.0/zip/",
              "size": 66870965809,
              "unCompressSize": 66870965809,
              "patchType": "patch",
              "patchConfig": [
                {"version": "3.7.1", "indexFile": "g/3.8.0/uhd/3.7.1/indexFile.json", "indexFileMd5": "u371", "baseUrl": "g/3.8.0/uhd/3.7.1/resources", "size": 4989783749, "unCompressSize": 66737541586, "ext": {"requiredDiskSpace": 30906574943, "deltaSize": 1550926324, "maxFileSize": 1065374274}}
              ]
            },
            "hd": {
              "version": "3.8.0",
              "indexFile": "g/3.8.0/hd/indexFile.json",
              "baseUrl": "g/3.8.0/zip/",
              "size": 45786001512,
              "unCompressSize": 45786001512
            },
            "broken": {"version": "3.8.0"}
          },
          "bundles": {
            "UHD": {"resourcePacks": ["common", "uhd"], "config": {}},
            "HD": {"resourcePacks": ["common", "hd"], "config": {}},
            "SD": {"resourcePacks": ["common", "sd"], "config": {}}
          },
          "config": {
            "keyFileCheckList": ["Client/Binaries/Win64/Client-Win64-Shipping.exe", "Wuthering Waves.exe"],
            "experiment": {
              "res_check": {"fileSizeCheckSwitch": "1", "fileCheckWhiteListConfig": "Client/Config/RTX.json:Engine/Extras/Redist/en-us/UE4PrereqSetup_x64.exe:Client/Saved/"},
              "repair": {"repairFileCheckWhiteListConfig": "Client/Saved/"}
            },
            "functionCode": {"background": "5b3a2442a9fb4927a531069f602d304b"}
          },
          "resourcesGray": null,
          "predownload": null
        }
        """;

    private const string Predownload = """
        "predownload": {
          "resourcePacks": {
            "common": {
              "version": "3.9.0", "indexFile": "g/3.9.0/common/indexFile.json", "baseUrl": "g/3.9.0/zip/", "size": 43000000000, "unCompressSize": 43000000000,
              "patchConfig": [{"version": "3.8.0", "indexFile": "g/3.9.0/common/3.8.0/indexFile.json", "baseUrl": "g/3.9.0/common/3.8.0/resources", "size": 1000, "unCompressSize": 43000000000, "ext": {"requiredDiskSpace": 3000, "maxFileSize": 3000}}]
            },
            "uhd": {
              "version": "3.9.0", "indexFile": "g/3.9.0/uhd/indexFile.json", "baseUrl": "g/3.9.0/zip/", "size": 67000000000, "unCompressSize": 67000000000,
              "patchConfig": [{"version": "3.8.0", "indexFile": "g/3.9.0/uhd/3.8.0/indexFile.json", "baseUrl": "g/3.9.0/uhd/3.8.0/resources", "size": 2000, "unCompressSize": 67000000000, "ext": {"requiredDiskSpace": 5000, "maxFileSize": 5000}}]
            }
          }
        }
        """;

    // 有预下载（预下载里没写包体，沿用当前的）
    public static readonly string IndexWithPredownload = Index.Replace("\"predownload\": null", Predownload);
}
