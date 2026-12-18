# 海克斯秒换

**支持延迟预约换人与立即换人切换，默认在满 3 秒冷却后随机延迟 120~200ms 自动触发换人。**

支持海克斯大乱斗和普通大乱斗，两种模式可分别设置自动接受对局。

换人和自动接受对局均通过英雄联盟客户端的本地接口（LCU API）完成，**不修改游戏文件，不向游戏进程注入代码**。

**[下载 HexSwap.exe](https://github.com/zeqino/hex-swap/releases/latest/download/HexSwap.exe)** · Windows 免安装，双击运行

Windows 11 和 Windows 10 1903 及以上版本已自带所需组件。若系统提示缺少 .NET Framework 4.8，可从[微软官网下载运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48)。

## 怎么用

1. 登录英雄联盟，双击 `HexSwap.exe`，等待显示「已连接」。
2. 排队前确认自动接受开关（默认**海克斯开启，普通大乱斗关闭**）与候补席右上角的**延迟换人**开关：
   - **延迟换人（默认开启）**：点击刚上架处于 3 秒冷却中的候补英雄时自动预约，满 3 秒冷却后再随机延迟 120~200ms 发起换人；再次点击同一英雄可取消预约。
   - **立即换人（关闭延迟换人开关）**：点击候补英雄头像后直接发起换人。
3. 在游戏中完成初选，点击工具里的候补英雄头像，在底部查看预约与换人结果。

| 换人前 · 阿狸 | 换人后 · 伊泽瑞尔 |
| :---: | :---: |
| ![换人前的候补席](docs/screenshots/bench-before.png) | ![换人后的操作记录](docs/screenshots/bench-after.png) |

*截图使用演示数据。换人是否成功以服务器确认为准。*

> [!TIP]
> **已登录却显示[「未连接」](docs/screenshots/connection-permissions.png)？**
>
> 请先退出 HexSwap，再右键点击 `HexSwap.exe`，尝试选择「以管理员身份运行」。

第三方自动化可能带来账号处罚风险，请遵守所在区服的规则。
