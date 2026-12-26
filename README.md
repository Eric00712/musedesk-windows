# <img src="docs/images/musedesk.png" width="40" alt=""> MuseDesk · Muse 多账号协作工作台

首先感谢 [@ldjx7](https://github.com/ldjx7) 老哥开源了[「叠号」](https://github.com/ldjx7/multi-agent-account-manager)。叠号把多个 AI 账号放进同一个工作台，还能让它们一起讨论问题。MuseDesk 沿用了其中的 Muse 网页操作代码和群发思路，专注于**让多个 Muse 账号在一台 Windows 电脑上分工、互评，最后交出一份结果。**

**仅支持 [Meta Muse](https://muse.ai/)（muse.ai）和 Windows x64。** MuseDesk 是独立维护的第三方桌面应用，与 Meta 及叠号官方没有隶属关系。不接入 ChatGPT、Gemini、Hark、豆包或其他 AI 平台。

[使用指南](docs/guide.md) · [数据与联网说明](PRIVACY.md) · [版本记录](CHANGELOG.md) · [反馈与安全](SECURITY.md)

![两个模拟 Muse 账号分别拟写换书会邀请和核对活动信息，答复显示在同一个群聊窗口中](docs/images/group-chat.png)

*界面来自本地模拟测试。图中的昵称、分工、额度和回复均为示例。*

## 一条任务，可以有几种做法

以筹办一场换书会为例。你可以让两个账号各写一版邀请，也可以让一个账号起草，另一个检查时间、地点和换书规则。随后让它们互评，再指定一个账号整理成可直接使用的文案。

- **独立登录和额度显示**。每个账号使用单独的 WebView2 资料目录。官网提供用量时，可查看剩余比例、重置时间或额外额度。
- **自定义分工**。账号昵称、角色、职责和话题名由你决定。也可以留空角色，选择一个账号拆解任务，修改方案后再派发。
- **群聊与互评**。同一窗口收集文字答复。逐条选择哪些回答可以分享，发送前预览各账号将收到的内容。
- **任务队列**。一次核对多项任务，按顺序执行，同一项内并行。答复收集不完整时暂停后续任务，支持手动补录。

**本地管理，云端执行。** 启动时不自动打开账号。打开官网、登录、发送任务或分享回复时，Muse 和相关服务会联网。群聊与待执行队列只在本次窗口中保留，退出前请复制需要的结果。官网可能保留会话记录。

## 与叠号有什么区别

对照的是[叠号 0.9.15 的公开源码和功能说明](https://github.com/ldjx7/multi-agent-account-manager/tree/f06b40e028e9517d05b0f5421d0a078e90f18844)。上游有官方版和社区版，具体联网行为取决于构建及设置，详见其[隐私说明](https://github.com/ldjx7/multi-agent-account-manager/blob/f06b40e028e9517d05b0f5421d0a078e90f18844/PRIVACY.md)。

| 方面 | 叠号 0.9.15 | MuseDesk 1.1 |
| --- | --- | --- |
| 平台与系统 | 支持多个 AI 平台，覆盖桌面和移动设备 | **只支持 Meta Muse，Windows x64** |
| 技术与登录 | Tauri 2，提供网页、原生协议和多种接入方式 | C#、WPF、WebView2。在 Muse 官网登录，无 Cookie 导入或导出入口 |
| 协作 | 跨平台群聊、并行讨论、评审、接力、指挥官等模式 | 多个 Muse 账号讨论文字任务，先预览分工再派发，可逐条控制分享和指定汇总人 |
| 额度 | 按各平台的接入方式同步用量 | 读取 Muse 网页收到的订阅信息或可见用量面板。取不到时显示「额度未读取」 |
| 账号与同步 | 提供可选的跨设备同步、加密备份等 | 账号配置由当前 Windows 用户加密保存，登录资料分目录管理。无跨设备同步或云备份 |
| 更新和诊断 | 提供更新检查，官方版可选遥测默认关闭，社区版无遥测上报地址 | 手动下载新版，无应用内更新检查、使用统计或日志上传 |
| 扩展 | 提供代理池、浏览器扩展、MCP、远程控制等 | 未集成这些功能，不需要单独部署服务端 |

如果你需要跨平台混合群聊或手机同步，可以直接看看[叠号](https://github.com/ldjx7/multi-agent-account-manager)。如果日常只用 Windows 和 Muse，可以从下面的两账号流程开始。

## 开始使用

**当前版本为预览版。** Windows x64 构建依赖 [WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) 和 [.NET 9 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/9.0)。[微软已结束对 .NET 9 的支持](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)。当前构建未签名，建议先在测试环境评估，避免用它处理敏感账号或数据。

1. 如果仓库的 **Releases** 已提供 Windows 包，下载文件名含 `win-x64` 的 ZIP，完整解压后运行 `MuseDesk.exe`。GitHub 自动生成的 `Source code` 压缩包用于自行构建。
2. 点击「添加账号」，设置本地昵称，再点击「打开 muse.ai」。分别在官网完成登录，打开各自的目标对话。
3. 勾选参与账号。只想发送同一句话，用「账号网页」下方的「核对并发送」。需要收集答复，进入「AI 群聊」，输入任务并点击「预览群聊」。
4. 收到答复后核对「可分享」选项，再选择「互相评审」或「指定汇总」。每次提交都可能消耗相应账号的额度。

只使用自己拥有或已获授权的账号。网页变更可能影响登录、额度识别和回复收集。「已点击发送」只代表点击了网页按钮，请到官网确认结果，避免重复提交。更多操作见[使用指南](docs/guide.md)。

## 从源码构建

在 Windows x64 上准备 .NET 9 SDK、WebView2 Runtime 和 PowerShell。在仓库根目录运行以下命令。

```powershell
.\build.ps1 -Test
```

首次构建从 NuGet 还原锁定版本的依赖。已有本项目的依赖缓存后可运行 `.\build.ps1 -Offline -Test`。跳过模拟测试时省略 `-Test`。输出位于 `dist\`。

测试使用隔离的临时目录和模拟网页，覆盖账号隔离、额度读取、分工、互评、汇总及队列暂停。**尚未用真实账号验证登录后的完整流程。** 公开登录页的单独检查见[测试说明](PRIVACY.md#可核对的测试)。

## 来源与许可

MuseDesk 依据 [Apache License 2.0](LICENSE) 发布。移植和修改的部分包括网页输入框识别、消息提交、站点规则、额度字段与回复识别。Windows 宿主、群聊调度和本地存储单独实现。上游提交与文件对应关系见 [NOTICE](NOTICE)。Windows 包附有 WebView2 的许可和第三方声明。
