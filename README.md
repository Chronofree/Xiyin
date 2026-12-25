<p align="center">
  <img src="assets/icon/xiyin-1024.png" width="128" alt="汐音图标" />
</p>

<h1 align="center">汐音 Xiyin</h1>

汐音是鸣潮（国服）PC 端的开源第三方启动器。除了安装、更新、预下载、校验修复这些启动器的基本功能，还加入了一些常用的拓展功能：

- 保存和分析抽卡记录，支持导入导出
- 记录游戏时长
- 浏览游戏截图
- 社区账号的自动签到、体力、深塔与资源简报

关闭窗口后，汐音可以留在托盘继续记录时长和签到，只占几 MB 内存。

![汐音主页](assets/screen.png)


## 安装

运行环境：Windows 10 1809 及以上 / Windows 11，x64。不需要另装 .NET 或其他运行库。

在 [Releases](../../releases) 下载最新版本的压缩包，解压后运行 `Xiyin.exe`。程序没有代码签名，首次运行如果出现 SmartScreen 提示，点“更多信息 → 仍要运行”。

汐音会自动找到游戏目录；没有装游戏时，可以在主页直接安装。之后汐音会在启动时检查自己的新版本，确认后自动完成更新。


## 使用须知

- **抽卡记录**：先在游戏里打开一次「唤取 → 唤取记录」，再到汐音的抽卡页更新记录。官方只提供最近 6 个月的记录，汐音会把每次获取的记录保存在本机，越早开始使用，记录越完整。
- **导入导出**：抽卡记录导出为 JSON 文件，格式由汐音自己定义，结构参考了原神等游戏通用的 [UIGF](https://uigf.org/) v4。鸣潮不在 UIGF 收录的游戏里，其他工具不一定能读取。
- **旧记录迁移**：使用过 [WutheringWavesTool](https://github.com/leck995/WutheringWavesTool) 的用户，可以用 Releases 中的 `Xiyin.Converter.exe` 转换旧记录，再在抽卡页导入。
- **社区账号**：同一时间只能在一台设备上登录，在汐音用短信登录后，手机 App 等其他地方的登录会失效。已经在其他鸣潮工具里登录过的，可以在登录窗口改用手动填写登录信息，共用同一次登录。
- **游戏更新与修复**：进行前请退出游戏和官方启动器。完成后官方启动器同样会显示已是最新版本。
- **自动更新**：放在 Program Files 这类需要管理员权限的文件夹时，汐音无法自动更新。
- **数据**：所有数据保存在程序旁的 `data` 文件夹，登录信息按当前 Windows 用户加密。手动换新版本时，把 `data` 文件夹复制过去即可；删除汐音前，先在托盘右键“退出”。


## 开发

需要 .NET 10 SDK，以及装有“WinUI 应用程序开发”负载的 Visual Studio。

```powershell
dotnet build -c Release -p:Platform=x64
dotnet test -c Release -p:Platform=x64
```


## 免责声明

- 本项目为非官方第三方工具，与库洛游戏（Kuro Games）无任何关联，也未获得其授权或认可。《鸣潮》及相关名称、图片、素材的版权归库洛游戏所有。
- 本项目仅供学习交流，不得用于任何商业用途。
- 汐音不读写游戏内存。只有在安装、更新、修复、追加包体和卸载游戏时，以及经你确认开启游戏日志时（会先备份 `Engine.ini`），才会改动游戏目录。
- 使用“自定义启动程序”通过第三方程序（如模组加载器）启动游戏，可能违反游戏规则，风险由使用者自行承担。
- 所有数据只保存在本机，不会上传到任何第三方服务器。社区功能只用你自己的账号读取你自己的数据。
- 使用本工具产生的任何后果由使用者自行承担。如权利方认为本项目侵犯其权益，请通过 Issues 联系。


## 致谢

汐音的功能参考了 [WutheringWavesTool](https://github.com/leck995/WutheringWavesTool)，界面与架构参考了 [Starward](https://github.com/Scighost/Starward)、[Collapse](https://github.com/CollapseLauncher/Collapse) 和 [Snap Hutao](https://github.com/DGP-Studio/Snap.Hutao)，感谢这些项目的作者。

游戏更新的补丁合成使用了 [SharpHPatchZ](https://github.com/CollapseLauncher/SharpHDiffPatch.Core)，它移植自 [HDiffPatch](https://github.com/sisong/HDiffPatch)。


## 许可证

[MIT](LICENSE)
