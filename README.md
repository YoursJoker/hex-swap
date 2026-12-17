# 海克斯秒换 · HexSwap

在 Windows 上玩海克斯大乱斗或普通大乱斗时，点击候补席头像即可请求换人。两个模式可以分别设置自动接受对局。

**[下载 HexSwap.exe](https://github.com/YoursJoker/hex-swap/releases/latest/download/HexSwap.exe)** · [发行说明与校验文件](https://github.com/YoursJoker/hex-swap/releases/latest) · [快速上手](#快速上手) · [连接排障](#连接排障)

运行环境为 Windows 和 .NET Framework 4.8 或更高版本。下载一个 EXE 即可运行，图标和备用英雄资料已内置。

## 换人效果

以下两张截图取自 **v1.0.1 实际窗口的离线演示模式**，使用模拟英雄数据。点击任一图片可查看原图。

| 换人前 · 当前英雄为阿狸 | 换人后 · 当前英雄为伊泽瑞尔 |
| :---: | :---: |
| [![换人前，伊泽瑞尔位于候补席第一格](docs/screenshots/bench-before.png)](docs/screenshots/bench-before.png) | [![换人后，阿狸回到候补席第一格，操作记录显示已换到伊泽瑞尔](docs/screenshots/bench-after.png)](docs/screenshots/bench-after.png) |

点击左图候补席第一格的**伊泽瑞尔**后，阿狸回到候补席。右图底部的「已换到伊泽瑞尔」表示工具已确认当前英雄发生变化。

## 功能说明

| 游戏模式 | 点击头像换人 | 首次启动时自动接受对局 |
| --- | :---: | :---: |
| 海克斯大乱斗 | 支持 | **开启** |
| 普通大乱斗 | 支持 | 关闭 |
| 排位、自定义及其他队列 | 不启用 | 不启用 |

- **候补席换人**　完成初选后，窗口显示当前英雄和候补席。点击头像会立即发起一次交换，确认结果前会暂时禁用其他头像，避免重复点击。
- **自动接受对局**　工具会检查匹配状态、队列和你的回应。只在对应开关已开启且你尚未回应时接受。关闭开关不影响手动换人。
- **英雄资料同步**　连接时从本机 LOL 客户端读取英雄名单，每次进入选人时重新读取当前英雄和候补席头像。新英雄和改版头像会自动刷新，无需重新下载工具。
- **窗口置顶与后台运行**　拖动标题栏可移动窗口，点击图钉可置顶。最小化后自动接受仍然有效，关闭窗口即停止。开关与置顶状态会自动保存。
- **操作记录**　窗口底部保留最近 30 条记录，最新结果排在最上方。退出后清空。

> [!IMPORTANT]
> 「秒换」指点击后立即发起请求。能否换到目标英雄取决于客户端冷却、英雄可用性和队友的操作。第三方自动化可能带来账号处罚风险，使用前请查看 [Riot 第三方应用说明](https://support-leagueoflegends.riotgames.com/hc/en-us/articles/225266848-Third-Party-Applications) 和所在区服的规则。

## 快速上手

1. 登录英雄联盟，双击 `HexSwap.exe`，等待标题栏显示绿色「已连接」。
2. 排队前检查窗口右侧的两个自动接受开关。**如果想自己确认海克斯大乱斗匹配，请先关闭对应开关。**
3. 在 LOL 客户端中选择初始英雄。候补席有英雄后，点击 HexSwap 中想换的头像。
4. 查看左上角的当前英雄和底部操作记录。若提示「未确认换到」，请回到游戏客户端核对。

### 离线试用

在 EXE 所在文件夹打开 PowerShell，运行以下命令即可体验上图的换人流程。演示模式不会连接游戏，也不会修改正式设置。

```powershell
.\HexSwap.exe --demo
```

已克隆仓库的用户也可以直接双击 [Demo.cmd](Demo.cmd)。正式运行可使用仓库内的 [dist/HexSwap.exe](dist/HexSwap.exe)。

## 连接排障

| 窗口提示 | 处理方法 |
| --- | --- |
| 等待英雄联盟启动 | 登录并进入 LOL 客户端大厅。工具会自动重试。 |
| 检测到多个客户端 | 在当前 Windows 会话中只保留一个 LOL 客户端。 |
| 无法读取客户端连接信息 | 检查游戏和工具的运行权限，见下方截图。 |
| 候补席暂时为空 | 等待其他玩家放出英雄。若显示「等待初选」，先回游戏选择初始英雄。 |
| 英雄只显示编号 | 暂时未获取到资料，工具会自动重试。仍可点击该英雄请求交换。 |

<details>
<summary>已打开 LOL，为什么还显示「未连接」？点击查看实际报错截图</summary>

![LOL 已启动，HexSwap 提示无法读取客户端连接信息并自动重试](docs/screenshots/connection-permissions.png)

工具已经检测到游戏进程，但还没有取得连接所需的信息。请确认游戏和工具在同一个 Windows 会话中，优先让两者都以普通权限运行。

如果 WeGame 或 LOL 必须以管理员身份运行，请先退出 HexSwap，仅在信任该文件时再右键选择「以管理员身份运行」。如果客户端没有提供可用的连接信息，权限一致也可能无法连接。

</details>

## 本地数据与隐私

HexSwap 通过 Windows WMI 查询当前会话中的 `LeagueClientUx`，必要时读取对应的 `lockfile`。运行时仅请求本机的 [League Client API](https://developer.riotgames.com/docs/lol#league-client-api)，认证信息仅保留在内存中，不修改游戏文件。该接口未获官方支持，客户端更新可能导致功能失效。

| 路径 | 用途 |
| --- | --- |
| `%LOCALAPPDATA%\HexSwap\settings.json` | 保存两个模式的自动接受开关和窗口置顶状态 |
| `%LOCALAPPDATA%\HexSwap\heroes\` | 缓存英雄名称和头像。同步失败时优先读取缓存，再使用内置资料 |

## 构建与验证

项目使用 C#、WPF 和 .NET Framework 4.8。在仓库根目录打开 Windows PowerShell，运行以下命令。

```powershell
.\build.ps1 -Test
```

脚本调用系统的 64 位 .NET Framework 编译器，将单文件程序写入 `dist\HexSwap.exe`，并运行逻辑和窗口测试。测试截图保存在 `output\`。仅构建时可去掉 `-Test`。

<details>
<summary>客户端诊断、模拟接口测试和内置资源更新</summary>

| 命令 | 作用 |
| --- | --- |
| `.\output\Tests.exe --probe` | 只读检查客户端阶段。返回 -1 表示未启动，-2 表示多个客户端，-3 表示无法读取启动参数，-4 表示缺少连接信息。 |
| `node test/fixture.js` | 用本机 HTTPS 模拟服务验证英雄资料、自动接受和换人请求。需要 Node.js 和 OpenSSL，可在命令末尾传入 `openssl.exe` 的完整路径。 |
| `node scripts/assets.js 16.24.1` | 从 [Data Dragon](https://developer.riotgames.com/docs/lol#data-dragon) 更新打包用的备用资料，需要 Node.js 和 curl.exe。日常运行和自动同步不依赖这一步。 |

</details>

## 参考与声明

换人流程参考 [tiantong007/LOL-champion-swapper](https://github.com/tiantong007/LOL-champion-swapper)。支持的 [Riot 队列](https://static.developer.riotgames.com/docs/lol/queues.json) 为海克斯大乱斗（2400）和普通大乱斗（450）。

HexSwap is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
