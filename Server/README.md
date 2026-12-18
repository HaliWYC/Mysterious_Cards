# 诡秘卡牌 · 房间服务器

## 游戏内开房

两人各自完整解压同一版试玩包。要试小丑备牌，请确保双方客户端与房主服务都已更新。Windows x64 打开 `Mysterious_Cards.exe`，Mac 打开 `Mysterious_Cards.app`。两种系统都能当房主。游戏包内已带齐运行组件，无需安装 Unity、.NET 或 Cloudflare。

双方从大厅进入[多人模式](../Docs/Development/Screenshots/HallVersus.png)，点击「创建房间」卡片打开[好友房间](../Docs/Development/Screenshots/HallRoom.png)页。打开页面不会启动服务。旧版 Host 试玩包从「多人游戏」进入[联机页](../Docs/Development/Screenshots/HostedHostMenu.png)。

1. 房主在「好友房间」页按「创建房间」，等待本机服务和隧道启动，其间可以[取消创建](../Docs/Development/Screenshots/HostedCreating.png)。
2. 房主在「对战房间」点「[复制邀请](../Docs/Development/Screenshots/HostedLobby.png)」，将整段文字私发给朋友。保留从 `wss://` 到末尾 `#` 和六位码的全部内容。临时地址和访问密钥包含在邀请里。任何拿到邀请的人都可以尝试连接，请勿公开或贴进调试日志。
3. 朋友复制收到的原文，在「好友房间」页点「[粘贴邀请](../Docs/Development/Screenshots/HostedJoin.png)」，也可按 Ctrl+V 或 ⌘V。核对房间码后点「加入房间」。双方各自[选择套牌](#房间选牌)，再点「准备对战」。
4. 房主保持电脑唤醒、联网。短暂断线或「投降留房」会保留服务和隧道。房主关闭房间或退出游戏后两者一起停止，重开时需发新邀请。

游戏通过标准输入管道维持子进程 `Cards.Server --desktop-host` 的生命周期。服务绑定随机回环端口，每次生成新的 128 位密钥，启动同目录的 `cloudflared`，等到获得域名且隧道注册完成，再通过私有管道通知游戏建房。房主直连回环地址，客人通过 Cloudflare 的 WSS 地址连接。两端都使用相同的密钥路径。离线玩法、加入朋友房间和自定义服务器连接都不会启动本机服务。

[Cloudflare Quick Tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) 用于临时测试，连通性受双方网络影响。遇到 429 请稍后再开房。缺少开服组件时请确认完整解压了同一版游戏，Windows 建议放在较短路径下。打算使用固定地址时可在「好友房间」页选「自定义服务器」。

粘贴完整邀请后，首次加入遇到临时连接故障会在 90 秒内自动重试，间隔依次为 2、4、8 秒，之后每次 10 秒。点「取消连接」或按 Esc 会停止重试，邀请保留在「好友房间」页。证书验证失败、服务器明确拒绝或加入请求可能已发出时停止重试，避免重复占座。入座后的断线仍按原有流程恢复。

### 房间选牌

双方可以混用自组套牌和默认测试牌组。在同一房间再战时，客户端会沿用各自的选择。旧版服务未返回 `SupportsDecks` 时，客户端会提示只能使用测试牌组。

| 选项 | 准备时提交 | 开局流程 |
|---|---|---|
| [已保存的套牌](../Docs/Development/LOBBY_DATA.md#套牌构筑) | `Deck` 为 24 张初始牌的 ID 数组，`Ability` 为占卜家能力 ID，`ClownDeck` 为 0 至 12 张小丑备牌的 ID 数组 | 使用保存的能力，跳过本方选技。未提交备牌时按空数组处理 |
| 默认测试牌组 | `Deck`、`ClownDeck` 和 `Ability` 同时省略或为 `null` | 使用该座位的 36 张测试牌和 12 张小丑备牌。开局时选择能力 |

[房间服务](RoomHub.cs)收到 `ready` 后，按[服务端卡表](../Assets/Scripts/Network/GameConfig.cs)校验自组套牌。初始牌限序列 9，小丑备牌限序列 8。两组均限愚者途径牌或中立牌，排除衍生牌。4、3、2 级档案每种最多 2 张，1、0 级每种最多 1 张。能力须在该座位英雄的候选列表中。服务端暂不验证收藏数量。校验失败时该玩家仍未准备，可根据提示重新选牌。

携带小丑备牌时，客户端要求房主返回 `SupportsClownDeck`。服务端在各自晋升完成时将该玩家的备牌洗入其剩余牌库。双方只同步牌库张数，玩家不能查看对手的备牌清单。

### 开发和打包

在 Mac 项目根目录执行。开发脚本使用项目版本对应的 Unity 编辑器，打 Windows 包还需 Windows Build Support (Mono)。首次在编辑器建房前，运行 `./Server/prepare-host.sh` 将本机架构的服务端和连接工具放到 `Logs/RoomHost`。

修改卡牌、所属序列或英雄能力后，在 Unity 执行 **Mysterious Cards → 导出联机对战配置**，更新 [game.json](game.json)。导出会同步已有缓存的配置文件。**导出后或服务端代码更新后，关闭旧房间并重新运行 `./Server/prepare-host.sh`**，确保缓存中的服务程序也支持当前协议，再新建房间。独立运行的服务器需要重新编译并重启，已发布的游戏包需要重新打包。

| 命令 | 用途 |
|---|---|
| `./Tests/LocalRooms.command --check-host-local` | 运行真实服务端和两个临时游戏窗口，以本机模拟隧道。让加入方先遇到两次连接失败，验证取消保留邀请、恢复后仅入座一次，再检查断线重连、再战和关闭。 |
| `./Tests/LocalRooms.command --check-host` | 只在需要时验证真实的临时公网隧道，第二个客户端走 WSS。两端日志在 `Logs/LocalRooms`。 |
| `./Tests/BuildHosted.command Win64` | 生成 `Builds/MysteriousCards-Win64-Host.zip`。 |
| `./Tests/BuildHosted.command macOS` | 生成 `Builds/MysteriousCards-macOS-Host.zip`，包含 Apple 芯片和 Intel 两套组件，应用使用本地临时签名。 |
| `./Tests/BuildHosted.command Win64 Manuscripts` | 生成 Windows 编纂与拆解试玩包。 |
| `./Tests/BuildHosted.command macOS Manuscripts` | 生成 Mac 编纂与拆解试玩包。 |

使用 `Manuscripts` 标签时，打包脚本只在隔离工程中设置试玩初值。首次进入时有 2,000 金币，文稿、粉尘和蜡烛均为 0，收藏和套牌为空。收藏和套牌使用独立的本机存档 `Manuscripts.2000.v1`，重启游戏或重新解压同版会延续进度。旧版存档及编辑器场景保持原样。

以上命令共用双窗口测试工程，请依次执行。再次发布时可在平台名后加新版本名以保留已有包。打包脚本核对卡表、排除测试代码，Unity 生成游戏后再把组件放进 `StreamingAssets/RoomHost/<平台架构>`。首次运行会下载并按固定摘要校验构建依赖，包括 .NET SDK、运行时和 [cloudflared](https://github.com/cloudflare/cloudflared/releases/tag/2026.12.0)。缓存保存在 `Logs/HostTools` 和 `Logs/HostConnectors`，玩家无需下载。更新版本时同步检查脚本内的版本号和校验值。

## 在同一台 Mac 开一局

### 一键启动

安装项目所用的 Unity 6000.6.0f1 后，在 Finder 中打开 [Tests](../Tests) 目录，双击 **LocalRooms.command**。也可以在项目根目录执行以下命令。

```bash
./Tests/LocalRooms.command
```

脚本会复用隔离工程的导入缓存，编译一份临时 Mac 客户端，再启动本机服务器和两个窗口。首次导入需要等待一段时间。可以保持主工程打开。若窗口重叠，请拖动标题栏分开。结束时关闭两个游戏窗口，脚本会清理本次客户端和备份，并停止自己启动的服务。若之前手动启动了 8787 服务，脚本会复用它并让它保持运行。

### 只启动服务

想在 Unity 的 Play 模式里看断点时，可以单独启动服务器。运行后保持这个终端开着。

```bash
./Server/run.sh
```

看到 `Now listening on: http://127.0.0.1:8787` 后，在另一个终端检查服务。

```bash
curl -fsS http://127.0.0.1:8787/health
```

初次启动应返回 `{"status":"ok","rooms":0}`。脚本优先使用本项目 Unity 编辑器随附的 .NET 8 SDK，也能通过 `UNITY_DOTNET_SDK` 指向指定 SDK 根目录。没有 Unity 时可以使用 PATH 中的 dotnet。无需额外数据库或 NuGet 依赖。

### 建房和加入

1. 打开两个相同版本的客户端，分别进「多人模式 → 创建房间」，在「好友房间」页点「自定义服务器」。两个客户端都填 `ws://127.0.0.1:8787/ws`。可单击输入框后粘贴，Mac 用 ⌘V，Windows 用 Ctrl+V。用 `LocalRooms.command` 或启动参数 `-roomUrl` 指定地址时，「好友房间」页会直接显示自定义服务器地址。
2. 客户端 A 点「在此服务器建房」，客户端 B 输入 A 显示的 6 位房间码并加入。房主是 P1，加入者是 P2。房间码只分享给朋友。
3. 双方准备后，服务器每局随机决定先手。只有使用测试牌组的玩家需要选能力，两人都需要选时由后手先选。双方都用自组套牌时直接进入第 1 回合。两端都应该看到己方在下方，只有当前行动方能操作。可以让先手的英雄进场，结束回合，再从另一端核对同一英雄的位置和数值。
4. 点击「离开房间」，选择「投降留房」。双方都能看到结果。两人再准备可在原房间开下一局。主动离开直接腾出席位，对局中离开按投降处理。手动启动的服务器可在终端按 Ctrl+C 停止。

`127.0.0.1` 永远指当前这台电脑。朋友在别处时，单发房间码无法连到这台 Mac，双方还需要填同一台可达服务器的地址。

## WebSocket 在这里做什么

每个客户端主动向服务器建立一条持续连接。两端都能随时发消息，服务器可以在对手行动后立即推送结果。具体机制见 [ASP.NET Core 的 WebSocket 说明](https://learn.microsoft.com/aspnet/core/fundamentals/websockets)。

```text
P1 客户端 ─── /ws ───┐                  ┌─ 给 P1 的战场和 P1 手牌
                    房间 → 共享战斗规则 ┤
P2 客户端 ─── /ws ───┘                  └─ 给 P2 的战场和 P2 手牌
```

房间码定位房间，连接确定席位。洗牌、开局能力、费用、移动、伤害、占卜和胜负均由服务器结算。准备时客户端可提交初始牌和能力 ID，开局后只提交行动意图。两端共用规则坐标，画面由各端按自己的席位朝向显示。每次通过验证的变更都会给双方各发一份完整快照，包含自己的手牌和对手手牌数量。猜牌候选、梦境预测、对方手牌副本编号和重连凭证不会发给对面。

例如 P2 拖出斥候松手。P2 的程序先在本地计算哪些格子可以高亮，松手时把手牌副本编号、目标格和当前局面版本交给服务器。服务器核对席位、费用及格子，确认合法后扣费并放置斥候，将新的局面分别推给双方。P2 看见自己的手牌少一张，P1 只看见对方牌背少一张。两边都会看到同一张斥候落地，但棋盘相差 180°。可对照同一回合的 [P1 画面](../Docs/Development/Screenshots/RoomsPlayer1.png) 和 [P2 画面](../Docs/Development/Screenshots/RoomsPlayer2.png)。

「多人模式」的本地对战和「单人模式」的训练模式、人机对战都可以脱离房间服务器运行。以后做匹配时，队列选出两名玩家后可复用入座、准备、结算、同步和断线处理。当前没有公开匹配队列。

### 占卜结算暂停

服务器在公开最终结果时为这批事件分配正数 `DivinationId`。客户端按 `LastResult` 的事件顺序逐条展示，全部播完后自动发送携带该编号的 `divinationSeen`。两席都确认后，服务器广播 `divinationEnd`，清零编号，恢复剩余时间。客户端继续播放已保存的行动效果，无需再次出牌或请求结算。

同批回执可重复发送，过期编号不会影响下一批。断线保留本批编号和已收到的回执，暂停期间仍可重连或离开。双方在线的累计时长达到每条 3 秒再加整批 12 秒宽限时，服务端自动恢复，防止丢失回执后一直等待。双方客户端与房间服务需使用支持该协议的版本。

### 回合计时

双方的起始能力都确定后，第 1 回合开始倒计时。每次换手算一个回合。第 1 至 6 回合每回合 60 秒，第 7 至 14 回合 70 秒，从第 15 回合起 80 秒。最后 20 秒整只发条表逐渐变红。出牌、占卜和打开菜单都不会重置计时。

[房间服务](RoomHub.cs)使用[共用回合计时规则](../Assets/Scripts/Combat/Logic/TurnClock.cs)，每次广播局面时给双方相同的 `TurnRemainingMs`。服务器会在处理请求前检查是否到时。到时自动换手并广播 `turnTimeout`，迟到的上一回合操作会因版本过期被拒绝。若占卜已亮牌但未猜，按失败结算。若已猜，保留猜测结果，放弃尚未确认的封禁或排序。

### 房间和断线

- 客户端约每 15 秒发送一次 `ping`，服务器回复 `pong`。连续 55 秒没有收到完整请求，服务器结束该连接。网络瞬断要等连接被判定为失效才会显示离线。
- 服务器确认掉线后暂停操作与回合倒计时，保留席位 90 秒。原客户端可以用房间码和本席的 `Token` 发送 `resume`，恢复最新快照，双方重新在线后继续使用本回合的剩余时间。即使旧连接仍处于半断开状态，合法的重连也能替换它。只知道房间码无法抢占保留席位。凭证只在当前进程内保存，自动重连时请保持窗口打开。关闭并重开游戏无法恢复原席位。重连后以服务器最新局面为准，断线期间错过的动画和历史记录不会补播。
- 超时未回到对局则判对手获胜。尚未开局的对战房间有空位时可以重新加入。结束后的房间若已有一人离开，请重新建房。空房间自动清理。
- 服务是单进程、内存存储，重启会清空房间与进度。正式做多实例之前需要让同一房间的连接抵达同一进程，并补齐持久化和故障恢复。

## 从局域网到异地

### 受信任的局域网

仅在受信任的局域网临时测试时，使用 Mac 实际的局域网 IP 绑定服务。把下例中的地址替换为系统网络设置里显示的 IP。

```bash
./Server/run.sh --urls http://192.168.1.23:8787
```

两台电脑都填 `ws://192.168.1.23:8787/ws`，允许 macOS 防火墙接收该测试端口的局域网连接。这个连接没有加密，避免在公共网络使用，勿把路由器公网端口转发到本机。

### Mac 临时开服

这是兼容旧版的外部启动方式。新版试玩包可以直接按本文开头的[游戏内开房](#游戏内开房)操作。

房主这台 Mac 需要本项目、项目指定的 Unity 编辑器和 Mac 联机试玩包。外部启动脚本按 Manuscripts、Prayer、CustomDecks、InviteFix、Fulfillment、Host、Rooms 的顺序在 `Builds/` 里查找压缩包。朋友只需对应系统的同版试玩包，无需安装 Unity、Cloudflare 客户端或 VPN。

1. 在 Finder 双击 [Cloudflare.command](Cloudflare.command)，或从项目根目录运行 `./Server/Cloudflare.command`。首次会从 [Cloudflare 官方仓库](https://github.com/cloudflare/cloudflared/releases/tag/2026.12.0) 下载当前 Mac 架构的工具，校验归档 SHA-256 和程序签名。缓存位于 `Logs/Cloudflare`，不会安装系统服务。
2. 等待终端提示「Cloudflare 已注册临时隧道，房主直连 Mac」，房主游戏会自动打开。进「多人模式 → 创建房间」，在预填地址的页面点「在此服务器建房」，再点「[复制邀请](../Docs/Development/Screenshots/CloudflareLobby.png)」。旧版入口为「多人游戏 → 创建房间」。如果按钮显示「复制房间码」，请确认打开的是脚本启动的窗口。
3. 把**完整邀请**私发给朋友，保留从 `wss://` 到末尾六位房间码的全部文本。它包含临时地址、随机访问密钥和房间码，不含重连令牌。只发六位码无法定位这台 Mac。
4. 朋友解压整个压缩包，启动 `Mysterious_Cards.exe` 或 `Mysterious_Cards.app`，复制收到的邀请，点「多人模式 → 创建房间 → [粘贴邀请](../Docs/Development/Screenshots/CloudflareJoin.png) → 加入房间」。旧版从「多人游戏」页粘贴邀请。也可在任一输入框里粘贴完整邀请。无需在浏览器打开链接。双方先[选择套牌](#房间选牌)，再点「准备对战」。
5. 试玩时保持 Mac 唤醒、终端和房主游戏打开。返回大厅可以重建房间。退出房主程序或在终端按 Ctrl+C 会停止服务，房间和进度随之清空。重新启动后要发送新邀请。

房间服务只监听 Mac 上随机分配的回环端口。房主通过本机连接，朋友通过 Cloudflare 的临时地址建立加密 WebSocket 连接，Mac 负责结算。临时域名刚注册时，朋友的网络可能还查不到这个地址。请保持房间开启，等待加入方自动重试。

这个地址可从公网访问，服务仅接受本次生成的带密钥路径，禁用 `/health`、普通 `/ws` 和带浏览器 Origin 的请求。任何拿到完整邀请的人在服务有效期内都能连接游戏服务，只发给可信朋友。不要把邀请、原始网络帧或剪贴板内容放到公开日志里。

[Cloudflare Quick Tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) 仅用于短期测试，每次重新建立隧道都会换地址，服务可用性没有保证。此脚本沿用 Unity 附带的 .NET 8 做临时试玩，长期托管请参考下节。

| 现象 | 处理 |
|---|---|
| 申请临时地址时出现 429 | Cloudflare 暂时拒绝分配地址。此时还未建房，脚本会关闭本地服务。稍后再试，避免反复重启。 |
| 隧道已注册但检查失败 | 先确认本机网络能访问 Cloudflare。若有 DNS 或代理限制，检查临时域名是否可达。不要在路由器上开放游戏端口。 |
| 朋友提示邀请无效 | 复制原始完整文本。不要附带聊天引号、换行或句号，核对两人用的都是 Rooms 版。 |
| 能填入邀请但连接失败 | 确认本次开服还在运行、两边的网络可访问临时域名。重启过服务或重建房间时，重新复制邀请。 |
| 无法解析房间域名 | 请房主保持房间开启，加入方换用手机热点等其他网络，再用原邀请重试。也可以交换房主，使用新邀请。 |
| 未收到加入结果 | 先让房主确认是否已经入座。加入请求可能已经送达，客户端不会自动重复提交。 |

| 调试命令 | 检查范围 |
|---|---|
| `./Tests/LocalRooms.command --check` | 原六位码联机，两个客户端都走本机。 |
| `./Server/Cloudflare.command --check-local` | 临时密钥和完整邀请流程。使用示例域名，两端都走本机，不开公网隧道。 |
| `./Server/Cloudflare.command --probe` | 申请一次临时隧道，检查带密钥的路径能抵达服务、无密钥路径返回 404，随后关闭。 |
| `./Server/Cloudflare.command --check` | 申请一次临时隧道并执行上述公网检查，再运行两个 Mac 测试进程。房主走本机，第二个客户端读取邀请后走公网，验证准备、回合、重连和再战。 |

上述检查均无需试玩压缩包。后两项每次执行都会申请新地址，日常开发优先用前两项。

### 后续长期托管

先选一台两边都能稳定访问的 Linux 主机，使用单独的域名。让两位玩家各自在实际网络上测试可达性。以下部署步骤供后续使用，本地验证无需购买云服务。

1. Unity 随附 .NET 8 用于本机联调。根据 [微软支持周期](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)，.NET 8 已于 2026 年 11 月结束支持。公网部署建议使用仍受支持、及时更新的 SDK 与 ASP.NET Core Runtime。示例使用 .NET 10，先在安装了 .NET 10 SDK 的机器上从同版本源码编译，重新跑一遍端到端测试。

```bash
dotnet build Server/Tests/RoomTests.csproj -p:ServerFramework=net10.0 -c Release
dotnet Server/Tests/bin/Release/net10.0/RoomTests.dll
dotnet publish Server/Cards.Server.csproj -p:ServerFramework=net10.0 -p:UseAppHost=false -c Release
```

2. 把 `Server/bin/Release/net10.0/publish/` 内全部文件放到主机 `/opt/mysterious-cards/`，包括 `game.json`。安装同版本的 ASP.NET Core Runtime，运行 `dotnet --list-runtimes` 确认有 `Microsoft.AspNetCore.App`。在主机用独立的低权限用户运行服务，只监听回环地址。可参考 [微软的 systemd 托管示例](https://learn.microsoft.com/aspnet/core/host-and-deploy/linux-nginx#monitor-the-app)，创建 `/etc/systemd/system/mysterious-cards.service`。替换用户名和 dotnet 路径为实际值。

```ini
[Unit]
Description=Mysterious Cards room server
After=network.target

[Service]
WorkingDirectory=/opt/mysterious-cards
ExecStart=/usr/bin/dotnet /opt/mysterious-cards/Cards.Server.dll --urls http://127.0.0.1:8787
User=cards
Restart=on-failure
RestartSec=3

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now mysterious-cards
curl -fsS http://127.0.0.1:8787/health
sudo journalctl -u mysterious-cards -f
```

3. 将域名解析到公网主机，按 [Caddy 的 HTTPS 前提条件](https://caddyserver.com/docs/automatic-https) 配好 DNS 及入站 80、443。保持 8787 只在本机可用。安装 Caddy 后可用以下 Caddyfile。Caddy 的 [反向代理](https://caddyserver.com/docs/caddyfile/directives/reverse_proxy) 可以直接转发 WebSocket。此配置只公开游戏端点，本机健康检查仍走回环地址。

```caddyfile
cards.example.com {
    handle /ws {
        reverse_proxy 127.0.0.1:8787
    }
    handle {
        respond 404
    }
}
```

4. 验证配置并重载 Caddy，双方填 `wss://cards.example.com/ws`，再按建房流程试一局。对外测试前先限制访问范围和连接频率。房间码只适合小范围邀请试玩，当前版本没有账号、持久存档和正式匹配。配置示例尚需在实际域名、证书、目标运行时和两地网络上验证。

## 调试

```bash
./Tests/run.sh
./Server/test.sh
./Tests/LocalRooms.command --check
```

第一条验证战斗规则。第二条在随机本机端口启动独立的 Kestrel 实例，使用真实 WebSocket 连接验证建房、第三人被拒、越权和过期命令、开局、双方的私有快照、梦境和占卜、重连、进场移动、打出手牌、走近普攻和伤害同步、投降、再战、退出、超时与清理。测试还用两个固定种子复查先手、抽牌与镜像，用模拟时钟验证断线暂停和 15 次自动换手，覆盖两次时长变化及迟到的猜牌。它不会占用 8787，也不构建 Unity Player。

第三条会构建一份 Mac 测试客户端，在两个独立进程中模拟点击菜单、输入房间码和选择开局能力，并通过对战接口执行进场、占卜、换手、断线恢复、投降、再战和离线模式检查。请等待两个窗口自动退出。最新日志保存在 `Logs/LocalRooms/`，自动检查的画面保存在该目录的 `Screenshots/`。改动服务器代码后，应先关闭之前手动启动的服务，避免复用旧进程。

### 对照双方日志

例如同一次动作在一方有反应，另一边画面没动，可以从项目根目录打开另一个终端。

```bash
tail -f Logs/LocalRooms/server.log Logs/LocalRooms/P1.log Logs/LocalRooms/P2.log
```

脚本自行启动服务时会生成 `server.log`。如果复用了已有服务，直接查看启动那个服务的终端。先找服务端的 `v=数字`，再查看两个客户端最近的 `[Room]` 行。服务器没有对应版本时，检查客户端是否发出指令或收到错误。只有一端有该版本时，先检查另一端的连接状态。两端版本一致而显示有差异时，检查 `ViewerId`、同步后的棋盘位置以及画面刷新。

服务端日志例如 `Room #4 round=1 v=9 P2 action phase=game`。这里的 `#4` 仅是本次服务进程的流水号，`round` 表示本房间第几局，`v` 表示状态版本，后面是引发变化的席位、操作和阶段。记录问题时附上两端看到的回合、操作和对应的日志行。不要分享房间码、令牌、原始网络帧或未公开手牌。收到 `error` 时只会回给发起者，版本保持不变。

| 现象 | 先检查 |
|---|---|
| 进程启动失败 | 终端中的首个报错。用 `lsof -nP -iTCP:8787 -sTCP:LISTEN` 查端口。如果已有服务，改用 `./Server/run.sh --urls http://127.0.0.1:8788`，两端同步改端口。 |
| 健康检查正常但客户端不通 | 连接地址必须以 `/ws` 结尾。浏览器普通 GET 访问 `/ws` 返回 400 属于预期。公网还要检查域名证书和反向代理。 |
| 进不去朋友的房间 | 先核对服务器地址、端口、房间码和房间人数，两台电脑填各自的回环地址会连到不同服务。 |
| 行动被拒绝 | 核对当前席位和最新版本，检查是否还在开局选择、占卜或等待重连。不要自动重复提交已过期的行动。 |
| 只能选测试牌组 | 查看房间回复的 `SupportsDecks`。若缺失或为 `false`，请房主更新房间服务。编辑器建房时按[开发和打包](#开发和打包)刷新本机缓存。 |
| 客户端展示与服务器规则不一致 | 确认两端客户端和服务器使用同一版源码与卡牌配置。重新导出 `Server/game.json` 后，编辑器建房需运行 `./Server/prepare-host.sh`，独立服务需重新编译并重启，再开新局。 |

### 代码断点

1. 在 [Peer.cs](Peer.cs) 的 `Read` 看是否收到文本请求。单条请求最大 16 KiB，每连接每秒最多 30 条。调试器长时间暂停会触发超时。
2. 在 [RoomHub.cs](RoomHub.cs) 的 `Process` 核对席位和版本，在 `Apply` 看规则返回的失败原因。对局指令 `opening`、`action`、`end`、`guess`、`finish` 和投降 `concede` 都要携带最近的 `Version`。一次成功变化只增加一个版本。再战后版本继续递增，上一局迟到的投降请求会被拒绝，不会影响新对局。
3. 在 `Publish` 检查两个视角的 [BattleSnapshot](../Assets/Scripts/Network/BattleSnapshot.cs)，在 Unity 端检查同一版本的快照应用和显示。字段表见 [Protocol.cs](../Assets/Scripts/Network/Protocol.cs)，使用区分大小写的 JSON 字段名和数字枚举。
4. 在 Unity 附加调试器，按 [GameFlow.Submit](../Assets/Scripts/UI/Online/GameFlow.cs) → [RoomSocket.Write / Run](../Assets/Scripts/UI/Online/RoomSocket.cs) → `GameFlow.Accept` → [CombatManager.AcceptState](../Assets/Scripts/Manager/CombatManager.cs) 跟踪一次来回。服务端调试器附加到正在运行 `Cards.Server.dll` 的 dotnet 进程。先用日志定位，再在相应进程打断点，避免让另一边等到心跳超时。
