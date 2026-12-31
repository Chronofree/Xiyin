<p align="center">
  <img src="assets/icon/xiyin-1024.png" width="128" alt="汐音图标" />
</p>

<h1 align="center">汐音 Xiyin</h1>

<p align="center">鸣潮（国服）PC 端开源第三方启动器，提供游戏更新、抽卡分析、时长统计与版本待办提醒。</p>

<p align="center">
  <a href="https://github.com/Chronofree/Xiyin/releases/latest"><img src="https://img.shields.io/github/v/release/Chronofree/Xiyin?label=%E6%9C%80%E6%96%B0%E7%89%88%E6%9C%AC" alt="最新版本" /></a>
  <img src="https://img.shields.io/badge/Windows-10%201809%2B%20%7C%2011%20x64-0078D4" alt="Windows 10 1809 及以上、Windows 11，x64" />
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Chronofree/Xiyin?label=%E8%AE%B8%E5%8F%AF%E8%AF%81" alt="MIT 许可证" /></a>
</p>

<p align="center">
  <a href="https://github.com/Chronofree/Xiyin/releases/latest"><b>下载最新版本</b></a> ·
  <a href="#功能">功能</a> ·
  <a href="#安装">安装</a> ·
  <a href="#常见问题">常见问题</a> ·
  <a href="#反馈">反馈</a>
</p>

![汐音主页](assets/screenshots/home.png)

<table>
  <tr>
    <td width="50%" align="center"><img src="assets/screenshots/gacha.png" alt="抽卡分析" /><br /><sub>抽卡分析</sub></td>
    <td width="50%" align="center"><img src="assets/screenshots/playtime.png" alt="游戏时长" /><br /><sub>游戏时长</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="assets/screenshots/todo.png" alt="近期待办" /><br /><sub>近期待办</sub></td>
    <td width="50%" align="center"><img src="assets/screenshots/resource.png" alt="资源管理" /><br /><sub>资源管理</sub></td>
  </tr>
</table>

<p align="center"><sub>截图中的账号、抽卡记录与游戏时长均为演示数据。</sub></p>


## 功能

**启动与更新**

- 支持游戏的安装、更新、预下载、校验修复与卸载，更新时可选择全量或精简下载。
- 支持断点续传与下载限速，自动选用较快的下载节点；游戏运行期间自动暂停预下载，退出后继续。
- 分别管理极致、高清、流畅资源包体，可单独追加或删除。
- 更新完成后同步版本记录，官方启动器同样显示为最新版本。
- 可选择 DX12 或 DX11、设置启动参数，或通过自定义程序启动。

**抽卡**

- 长期保存抽卡记录，不受官方仅提供最近 6 个月记录的限制。
- 按卡池统计已垫抽数、五星平均、UP 平均与不歪率，并显示每个五星所用的抽数。
- 汇总各五星的获取次数，支持按卡池和星级筛选记录。
- 支持通过表格补全更早的记录，支持以 JSON 或 xlsx 格式导入和导出。

**时长与截图**

- 自动记录游戏时长，提供周视图、月视图与游玩日历。
- 按日期浏览游戏截图，仅读取，不修改原文件。

**社区（库街区）**

- 登录库街区账号后可每日自动签到，支持多个账号。
- 查看结晶波片、周常进度、深塔与资源简报，深塔和简报的往期记录保存在本机。

**近期待办**

- 集中显示周常、深塔、版本活动与卡池的截止时间，临近截止时在主页提示。
- 抽卡记录长期未更新时予以提醒。
- 前瞻直播后自动查找兑换码，点击即可复制。

**其他**

- 关闭窗口后可驻留托盘，继续记录时长和签到；此时界面进程完全退出，后台占用较低。
- 主题色与深浅主题可跟随壁纸，支持使用自选图片或视频作为壁纸。
- 自动备份数据库，数据库损坏时可从备份恢复。


## 安装

系统要求：Windows 10 1809 及以上版本或 Windows 11，64 位（x64）。安装包已包含所需的运行库，无需另行安装 .NET。目前仅在 Windows 11 上进行过测试，如在 Windows 10 上遇到问题，欢迎反馈。

1. 在 [Releases](https://github.com/Chronofree/Xiyin/releases/latest) 下载 `Xiyin-v<版本>-win-x64.zip`。
2. 解压到普通文件夹，例如 `D:\Xiyin`。请勿放在 `Program Files` 中，否则无法自动更新；也请勿放在 OneDrive 等网盘的同步文件夹中，以免数据库被占用或损坏。
3. 运行 `Xiyin.exe`。汐音会自动查找游戏目录；未找到时，可在设置中手动选择，尚未安装游戏的可直接安装。

发布新版本后，汐音会在启动时提示，确认后自动完成更新。


## 使用须知

- **仅支持国服官服。** B 服等渠道服未经测试；游戏更新使用官服资源，请勿用于更新渠道服。
- **请定期更新抽卡记录。** 官方仅提供最近 6 个月的记录，逾期后无法再查询。
- **补全记录仅用于找回账号的历史记录。** 请如实填写，请勿用于编造抽卡结果，或将编造的记录作为真实结果对外展示。分享包含补全记录的统计时，建议注明。
- **库街区账号同一时间只能在一台设备上登录。** 在汐音通过短信登录后，手机 App 等其他设备上的登录会失效；如已在其他鸣潮工具中登录，可共用登录信息，详见[常见问题](#常见问题)。
- **更新或修复游戏前，请退出游戏和官方启动器。** 多个程序同时修改游戏文件可能造成损坏。
- **请勿将 `data` 文件夹发送给他人。** 其中包含 UID、抽卡记录和加密的登录信息。


## 常见问题

<details>
<summary><b>首次运行时提示“Windows 已保护你的电脑”</b></summary>

汐音没有代码签名证书，因此会触发 SmartScreen 提示。确认文件来自本仓库的 Releases 后，点击“更多信息 → 仍要运行”即可。

</details>

<details>
<summary><b>无法获取抽卡记录</b></summary>

请先在游戏中打开「唤取 → 唤取记录」，待记录显示后，返回汐音的抽卡页点击“更新记录”。查询链接具有时效，提示失效时重新打开一次即可。

如提示游戏日志已关闭，请退出游戏后点击“开启日志”，再启动游戏重试。修改前，汐音会先备份 `Engine.ini`。

</details>

<details>
<summary><b>登录后手机 App 的登录失效</b></summary>

库街区账号同一时间只能在一台设备上登录。如已在其他鸣潮工具中通过短信登录，可在登录窗口选择手动填写登录信息，共用同一次登录，不会使其他设备的登录失效。

</details>

<details>
<summary><b>如何从其他工具迁移抽卡记录</b></summary>

- [WutheringWavesTool](https://github.com/leck995/WutheringWavesTool)：下载转换工具 `Xiyin.Converter.exe`（位于 [v0.6.0](https://github.com/Chronofree/Xiyin/releases/tag/v0.6.0) 的附件中，不包含在汐音的安装包内），转换后在抽卡页的“⋯”菜单中选择“导入…”。
- 其他来源：在抽卡页的“⋯”菜单中选择“补全记录…”，保存模板，按表格内的说明填写后导入。

汐音导出的 JSON 参考了 [UIGF](https://uigf.org/) v4 的结构。UIGF 尚未收录鸣潮，其他工具不一定能够读取。

</details>

<details>
<summary><b>使用官方启动器更新游戏后，汐音能否识别</b></summary>

可以，汐音会自动重新读取游戏版本。如版本未更新，请在资源管理页的“⋯”菜单中选择“重新读取游戏信息”。

暂不支持使用官方启动器预下载的文件，更新时需重新下载。

</details>

<details>
<summary><b>如何手动更新或迁移到其他电脑</b></summary>

右键点击托盘图标并选择“退出”，将原文件夹中的 `data` 文件夹复制到新的程序文件夹。确认数据正常后，再删除原文件夹。

更换电脑或重装系统后，需重新登录库街区账号，因为登录信息仅能由原 Windows 用户解密。

</details>

<details>
<summary><b>数据备份的位置与恢复方法</b></summary>

汐音每 7 天自动备份一次数据库，更新到新版本后首次启动时也会备份，保存在 `data\backup\database`。备份保留最近 3 份，另保留 1 份更新前的备份。也可在“关于”页的“应用维护”中立即备份。

数据库损坏时，汐音会在启动时提示，并使用最近一份完整的备份恢复。如需手动恢复：

1. 右键点击托盘图标并选择“退出”。
2. 将 `data` 文件夹中的 `data.db` 移至其他位置；如存在 `data.db-wal` 和 `data.db-shm`，请一并移走。
3. 将所需的备份复制到 `data` 文件夹，并重命名为 `data.db`。

备份与程序位于同一文件夹，无法应对硬盘故障，重要记录建议另行导出保存。

</details>

<details>
<summary><b>如何卸载汐音</b></summary>

如需保留抽卡记录，请先在抽卡页导出。右键点击托盘图标并选择“退出”，然后删除程序文件夹即可，游戏不受影响。

如有未完成的下载，游戏目录中会保留 `XiyinDownload` 文件夹，可一并删除。

</details>


## 反馈

提交前，请先[搜索已有的 Issues](https://github.com/Chronofree/Xiyin/issues?q=is%3Aissue)，避免重复。如无相同内容，请[新建 Issue](https://github.com/Chronofree/Xiyin/issues/new/choose)，并选择“问题反馈”或“功能建议”。反馈问题时，请提供：

- 汐音版本号（见“关于”页）和 Windows 版本；
- 问题出现前的操作步骤，以及实际结果；
- 日志：在“关于”页的“应用维护”中导出最近 3 天的日志，压缩包保存在桌面。日志会自动遮盖用户名、UID 和登录信息，建议上传前自行检查。

Issues 内容公开可见，**请勿上传** `data` 文件夹、抽卡导出文件、抽卡链接，以及包含 UID 或角色名的截图。


## 开发

本节面向需要自行编译源码的开发者，普通用户无需安装以下工具。

- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)：项目的目标框架为 .NET 10，编译所用的 SDK 版本以 `global.json` 为准。
- Visual Studio（可选）：需安装“WinUI 应用程序开发”工作负载。

```powershell
git clone https://github.com/Chronofree/Xiyin.git
cd Xiyin
dotnet build -c Release -p:Platform=x64
dotnet test -c Release -p:Platform=x64
```


## 免责声明

- 本项目为非官方第三方工具，与库洛游戏（Kuro Games）无任何关联，也未获得其授权或认可。《鸣潮》及相关名称、图片、素材的版权归库洛游戏所有。
- 本项目仅供学习交流，作者不将其用于任何商业用途。代码以 MIT 许可证开源；使用时请遵守《鸣潮》的用户协议和相关法律法规。
- 汐音不读写游戏内存。仅在以下情况下会改动游戏目录：安装、更新、预下载、修复、卸载游戏，以及追加或删除包体时；经用户确认开启游戏日志时（修改前备份 `Engine.ini`）。其中，安装、更新、追加和删除包体后会同步官方启动器的版本记录，写入前先行备份。
- 使用“自定义启动程序”通过第三方程序（如模组加载器）启动游戏，可能违反游戏规则，风险由使用者自行承担。
- 个人数据仅保存在本机，不会上传给作者或其他第三方。联网仅用于：下载游戏文件、壁纸和图标；查询抽卡记录；登录库街区、签到并读取用户本人的数据；读取库街区公开的活动、卡池和兑换码信息；通过 GitHub 检查和下载汐音的更新。登录信息仅发送至官方服务器。
- 使用本工具产生的任何后果由使用者自行承担。如权利方认为本项目侵犯其权益，请通过 Issues 联系。


## 致谢

汐音的功能参考了 [WutheringWavesTool](https://github.com/leck995/WutheringWavesTool)，界面与架构参考了 [Starward](https://github.com/Scighost/Starward)、[Collapse](https://github.com/CollapseLauncher/Collapse) 和 [Snap Hutao](https://github.com/DGP-Studio/Snap.Hutao)，感谢这些项目的作者。

欧非程度所用的抽卡概率，引自一棵平衡树的[《鸣潮抽卡系统简析》](https://www.bilibili.com/read/cv34870533/)，其统计数据由 WuwaTracker 提供。该概率为玩家统计的推测，并非官方公布，结果仅供参考。

游戏更新的补丁合成使用了 [SharpHPatchZ](https://github.com/CollapseLauncher/SharpHDiffPatch.Core)（原名 SharpHDiffPatch），它移植自 [HDiffPatch](https://github.com/sisong/HDiffPatch)。


## 许可证

[MIT](LICENSE)
