# 海克斯秒换

Windows 桌面工具，参考 [tiantong007/LOL-champion-swapper](https://github.com/tiantong007/LOL-champion-swapper) 的点击换人流程，使用 C#、WPF、.NET Framework 4.8 实现。运行时只需 `dist\HexSwap.exe`。

可从 [最新发行版](https://github.com/YoursJoker/hex-swap/releases/latest) 下载 `HexSwap.exe`，也可以直接运行仓库里的 [dist/HexSwap.exe](dist/HexSwap.exe)。在已安装 .NET Framework 4.8 或更高版本的 Windows 上，双击即可运行，无需安装 HexSwap。图标和备用英雄资料均已嵌入 EXE，`SHA256SUMS.txt` 仅供校验。

## 快速使用

1. 离线试用时，在 EXE 所在目录的 PowerShell 中运行 `.\HexSwap.exe --demo`，或双击源码目录中的 `Demo.cmd`。演示模式使用模拟英雄，不连接客户端，不修改正式设置。
2. 实际使用时，登录英雄联盟，双击 `dist\HexSwap.exe`。留意标题栏的连接状态。
3. 检查两个自动接受开关。**海克斯大乱斗默认开启，普通大乱斗默认关闭。** 每次修改立即生效，保存在本机 `%LOCALAPPDATA%\HexSwap\settings.json`。
4. 在游戏中完成初选，点击工具候补席中的英雄头像即可请求交换。工具会再次读取当前英雄确认结果。交换受冷却、英雄可用性、队友操作和服务器规则影响。
5. 图钉可切换窗口置顶。最小化后继续工作，关闭窗口停止。记录仅保存在本次运行的内存中。

两种模式均支持手动点击换人。自动接受仅响应 [Riot 队列表](https://static.developer.riotgames.com/docs/lol/queues.json) 的 2400 和 450。排位、自定义、无法确认队列或玩家已回应时不会自动接受。关闭某个开关只影响该模式的自动接受。

## 英雄资料自动更新

正式模式连接到本机 LOL 客户端后会自动同步英雄名单。进入大乱斗选人阶段时再次检查名单，并按需读取当前英雄和候补席头像。即使英雄 ID 不变，下一次进入选人时也会重新读取头像。新英雄出现在候补席时会自动加载，无需重新下载工具。

资料保存在 `%LOCALAPPDATA%\HexSwap\heroes`。首次显示时优先使用本地缓存或内置资料，更新完成后原地替换。读取失败会重试，缺少资料的新英雄暂时显示编号，仍可点击交换。资料跟随本机客户端版本，演示模式只使用内置资源。

## 连接与限制

- 工具通过 Windows 的 WMI 查询当前会话中的 LeagueClientUx，必要时读取对应的 LeagueClient lockfile。认证参数只在进程内存中使用，网络请求只发往本机回环地址。工具不会修改客户端文件。
- 未启动游戏时会自动重试。若提示无法读取连接信息，请确认游戏和工具在同一个 Windows 会话中并使用相同权限。优先都以普通权限运行。若客户端必须以管理员身份运行，仅在你信任该程序时才考虑使用同等权限。国服客户端可能不提供连接信息，即使权限一致也可能无法连接。
- [League Client API](https://developer.riotgames.com/docs/lol#league-client-api) 为非官方支持的本地接口，更新后可能失效。本项目未获官方认可，第三方自动化可能带来账号处罚风险。请查看 [Riot 第三方应用说明](https://support-leagueoflegends.riotgames.com/hc/en-us/articles/225266848-Third-Party-Applications) 及所在区服的规则。

## 构建与验证

在项目目录中用 Windows PowerShell 运行 `.\build.ps1 -Test`。脚本调用系统的 64 位 .NET Framework 编译器，构建单文件程序并完成逻辑和 WPF 模拟测试。去掉 `-Test` 可只构建。测试截图在 `output` 目录。

可选命令：

- `.\output\Tests.exe --probe` 仅读取本地客户端阶段。返回 -1 表示客户端未启动，-2 表示多个客户端，-3 表示无法读取启动参数，-4 表示缺少连接信息。
- `node test/fixture.js` 启动一次性本机 HTTPS 模拟服务并验证接受与换人请求。需要 Node.js 和 OpenSSL，可在命令尾部指定 openssl.exe 的完整路径。
- `node scripts/assets.js 16.24.1` 用于开发时更新 EXE 内置的备用资源，需 curl.exe。项目已包含 [Data Dragon](https://developer.riotgames.com/docs/lol#data-dragon) 16.24.1 的中文名称和头像，正常构建和自动同步不需要 Node.js 或外部下载。

HexSwap is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
