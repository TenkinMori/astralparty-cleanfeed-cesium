# AstralCleanFeed

吉星派对的 CesiumLoader 直播模组。通过 OBS 浏览器源输出独立画面，支持隐藏全部 UI、保留原生 HUD 或尝试过滤隐私控件。

[下载安装包](https://github.com/TenkinMori/astralparty-cleanfeed-cesium/releases/latest) · [安装与试录](#第一次试录)

**直播前请用虚构信息试录。** 自动识别可能漏掉新控件或误隐藏原生内容，privacy 无法保证敏感信息完全不可见。

Windows / CesiumLoader SDK 4.1.11 / OBS 浏览器源

0.9.0 实验版在三种模式下均尝试复用场景帧。请先在单独的 OBS 测试场景里试录。已在实际游戏中确认异步回读成功并抽查棋盘输出，尚未验证所有场景和 OBS 录制结果。

original 和 privacy 也会过滤战斗胜率助手的棋盘攻防标签、悬停详情及对战击杀率、击倒奖励和防闪建议，并隐藏 Esc 中的玩家行为统计、结算自动点赞面板和自动点赞模组的点赞按钮。

## 0.9.2 可选的 Direct 自动启动

Windows 下可以将配套 AstralParty_Capture.exe 放到 AstralCleanFeed.dll 旁边，在 config.json 中设置 `"autoStartDirect": true` 并保持异步回读开启，重启游戏生效。只使用可信安装包中的程序。新装默认关闭此功能。游戏初始化后会尝试启动一次独立进程，无需 Windows 登录启动项。按 Ctrl+Alt+F9 可退出本次接收。

OBS 的游戏采集选择捕获特定窗口，选 `[AstralParty_Capture.exe]: AstralParty Capture`。首次连接可能要等几秒。请不要让浏览器源或其他接收器同时占用连接。直接捕获游戏主窗口仍会显示本地 Mod UI。

在 Visual Studio x64 Native Tools 命令行进入 Direct 目录，运行 build.cmd 构建接收器。


## 1440p 高刷实验

游戏画幅为 16∶9 时，可退出游戏后在 config.json 里更新以下字段，保留其他配置。

```json
{
  "width": 2560,
  "fps": 144,
  "asyncReadback": true,
  "webGLStream": true,
  "rgb565": true,
  "reuseScene": true
}
```

这是采集目标。实际帧率还受游戏、GPU 回读、浏览器刷新和 OBS 自身设置限制。重启游戏后刷新 viewer.html，按 F8 查看格式、尺寸和浏览器绘制帧率。启动阶段的日志仅统计相机前五秒输出。发送积压时跳过额外取帧。

rgb565 默认关闭。开启后每像素由 4 字节降至 2 字节，2560×1440 每秒 144 帧的原始数据约为 1.06 GB/s。颜色精度降低，渐变可能出现色带。回读报错时先恢复 BGRA32，再失败则转为最高 30 FPS 的同步 JPEG。颜色异常可关闭 rgb565。若负载过高，建议先将 fps 调至 90 或 60。恢复 1080p60 时设置 width 为 1920、fps 为 60、rgb565 为 false。

## 自动识别

original 和 privacy 默认开启 autoDetectModUI。仅有观众时每 250 毫秒从 Cesium 注册实例及两层助手对象查找动态控件，缓存字段和结果。仅处理无资源绑定的简单文本、图形和由其组成的小型容器。引用关系无法证明创建者，可能短暂漏出或误隐藏。静态字段、集合中的控件、原生文字改写等可能无法识别。skipAutoModIds 可填写逗号分隔的 Mod ID 排除自动判断。关闭自动检测仍保留固定规则。修改后重启生效。

## 直播界面

退出游戏后修改模组目录 config.json，重启生效。uiMode 可选以下值。

- clean 默认隐藏整层 UI，优先复用场景。无效模式也按此处理。
- original 保留原生 HUD，按名称排除已知 Mod 控件。房号、密码、聊天可能完整显示。
- privacy 在 original 基础上尝试遮挡下文列出的敏感控件。旧版 keepPublicUI 为 true 且未配置 uiMode 时自动使用此模式。

后两种模式会额外渲染，可能降低帧率。hiddenUiNames 可填写额外的 FairyGUI 控件名，例如 "MyMod.Panel,MyMod.Label"。区分大小写，逗号或分号分隔。匹配容器会隐藏整棵子树，避免填写共用容器名。未命名控件、直接修改原生文字或其他渲染方式可能仍然可见。请先用假数据试录。

## 浏览器帧缓冲

网页启动时先积累 2 帧或等待约 30 毫秒再随浏览器刷新绘制。高于 83 FPS 时队列最多保留 3 帧，其他情况下最多 5 帧，超过时丢弃最旧的帧。长连接中断会自动重试。如果 WebGL 不可用，改用 stream2d 保留长连接。连接反复失败时回到 legacy 图片模式，约 10 秒后重试。JPEG 或手动关闭长连接时保留兼容模式。

浏览器按 F8 显示或隐藏诊断信息。webgl 表示 WebGL 长连接，stream2d 表示 CPU 颜色转换，legacy 表示逐帧图片。FPS 为网页绘制次数，最大间隔为该统计周期内最长绘制间隔，跳过为累计缺失序号和队列丢弃数。诊断文字会出现在录制画面中，正式录制时请关闭。升级后重启游戏并刷新 viewer.html。仅使用一个浏览器源。

## 长连接与 WebGL

默认 webGLStream 为 true。在 asyncReadback 开启时，本机浏览器通过一条持续的 HTTP 连接接收 BGRA32 或 RGB565 像素，WebGL 会按实际帧尺寸更新纹理并转换颜色。游戏窗口比例变化时自动调整。1920×1080 每秒 60 帧的原始像素约 498 MB/s，仅在本机传输。此选项减少每帧新建请求和图像解码的开销，不降低像素数据量。

同一时间只使用一个浏览器源，避免其他浏览器标签占用长连接。在多个 OBS 场景中使用同一现有源，勿重复创建。升级后请刷新浏览器源。OBS 的浏览器硬件加速和 WebGL 支持可能影响表现。若画面异常，可在 config.json 把 webGLStream 改为 false 后重启游戏并刷新源，或退回 0.5.0。

## 异步传输

asyncReadback 默认为 true。每帧由 GPU 异步回读像素，最多允许 3 个未完成请求。只发送最新完成的帧，旧帧和已切换场景的迟到结果会丢弃。兼容模式下后台线程将帧以无损 BMP 格式发给本机浏览器。当前模式牺牲几帧延迟来减少同步等待和 JPEG 编码。若画面颠倒，设置 flipY 为 true 并重启。修改后可以在 OBS 刷新浏览器源。

日志「异步 BGRA 回读成功」表示异步路径工作。若设备不支持或请求失败，将回退到同步 JPEG。可将 asyncReadback 设为 false 手动使用旧路径。异步模式不受 jpegQuality 影响。1280×720 每秒 30 帧约需 111 MB/s 本机传输量，不占用外网流量，但会占用本机内存带宽和浏览器资源。宽度固定，高度跟随游戏窗口比例。日志中的帧率是模组输出采样，不代表游戏本身或 OBS 成片帧率。

## CesiumLoader 版单次渲染实验

默认 reuseScene 为 true、uiMode 为 clean。在确认游戏主相机排除 UI 图层并叠加 UICamera 时，尝试通过 URP 渲染步骤复制透明物体绘制后的场景颜色。画面可能缺少后处理和其他叠加相机效果。此模式可搭配异步回读或同步 JPEG。无需原生 DLL 或额外安装 OBS 插件。

clean 模式可在日志中查看「Cesium 单次渲染已出帧」。original 和 privacy 模式复用场景后单独合成过滤过的 HUD，成功时记录「场景复用与过滤 HUD 合成成功」。离屏相机先绘制时会使用前一次采集的背景，快速移动时可能与 HUD 有轻微时间差。切换相机或缓存过期时重新绘制场景。连续三次复制失败或连续三次合成回调异常后，本次运行停用复用。程序无法自动判断画面是否缺少特效或发生错位。如有异常，退出游戏，将 config.json 中的 reuseScene 改为 false 后重启。

与 0.2.2、0.3.0、0.4.0 使用同一模组 ID。退出游戏后覆盖 DLL 和 JSON 即可，保留 config.json。不要同时加载两个版本。

## 战斗相机和清晰度

会优先使用对战演出的 PKMainCamera，演出结束后切回棋盘相机。日志记录相机切换和首次连续 5 秒的估算输出帧率。该数值不代表 OBS 的成片帧率。要看公共战斗 UI，需另行测试 privacy 模式。

建议先从 1280 宽、30 FPS 开始。若需要 1080p，请在 16:9 窗口下将 width 设为 1920，fps 可单独调至 60。更高帧率取决于游戏帧率、编码和 OBS 设置。不要将浏览器源显示尺寸当作实际取帧分辨率。

## 第一次试录

1. 退出游戏。将压缩包里的 AstralCleanFeed 文件夹放入 AstralParty_ModLoader\mods\。确认路径为 mods\AstralCleanFeed\AstralCleanFeed.dll。
2. 启动游戏，进入大厅并等待模组初始化。约 10 秒后检查同目录的 viewer.html 和 config.json。若未生成，查看 CesiumLoader 日志中的 AstralCleanFeed 或「独立画面暂停」。
3. 在 OBS 新建空场景，只添加「浏览器」源，勾选「本地文件」并选择生成的 viewer.html。建议将浏览器源尺寸设为与输出一致，如 1920 × 1080（16:9）。不要叠加游戏捕获、显示器捕获或原版滤镜。建议勾选「不可见时关闭源」，游戏重启后如无画面，刷新浏览器源。
4. 先进入练习对局。默认不渲染 UI 层，预期玩家能看到正常 HUD，OBS 只看到场景。纯 UI 页面可能没有可用背景。检查模组日志中是否出现「独立画面首帧完成」。此消息只代表生成了图像。
5. 想保留公共 UI 时，在退出游戏后把 config.json 中的 uiMode 改为 "privacy"，重新启动游戏。用虚构密码测试创建、进房、打开聊天、个人资料、切换分辨率和场景，逐帧检查录像。若有漏出、错位或闪烁，请停止使用该模式。需要声音时单独添加音频源，留意音画同步。

## 过滤范围

- uiMode 为 clean 时，输出排除 Unity 的 UI 层。没有原生 HUD，也可能缺少使用其他叠加相机的角色、特效和背景。
- uiMode 为 privacy 时，额外叠加一台 UI 相机。仅在独立 UI 相机渲染期间尝试排除房间设置里的房间号、密码输入控件、聊天面板和个人资料 UID 按钮，之后恢复原图层。控件本身的底图也可能消失。UI 合批、弹窗、其他位置显示的相同文字或新版本的界面可能不受保护。此模式会短暂改变控件的渲染图层，若游戏端发生异常，退出并移除测试模组。

## 配置与性能

默认 width 为 1280，支持 480 到 2560，按主相机宽高比计算高度。fps 目标默认为 30，范围 5 到 144。jpegQuality 默认为 85，范围 50 到 95。配置修改后重启游戏。分辨率和帧率越高，本机传输开销越大。没有观众请求时停止额外取帧。

仅通过本机 127.0.0.1 的临时端口传输。viewer.html 含本次会话的随机访问地址，请勿分享。断流后页面会用深色清屏，不会自动切换到桌面。停止使用时移除浏览器源，退出游戏，移走 AstralCleanFeed 模组目录。

## 构建和测试
## 构建和测试

使用 .NET 9 SDK。自行准备匹配游戏版本的引用程序集，具体文件名见 [项目文件](ModFeed/AstralCleanFeed.csproj)。仓库不分发游戏和 SDK 程序集。

- references/lib 放置 CesiumLoader.SDK.dll（4.1.11）
- references/refs/game 放置游戏和 Unity 引用
- references/unity 放置两个渲染管线程序集和 UnityEngine.ImageConversionModule.dll

在仓库根目录运行 `dotnet build ModFeed -c Release`。可以用 MSBuild 属性 ReferenceRoot 和 UnityRefs 指向其他引用目录。将输出目录中的 AstralCleanFeed.dll 和 AstralCleanFeed.json 放到同一模组目录。

独立测试使用模拟 UI 和合成帧，无需游戏。请先安装 Microsoft Edge 和 Python 3，在 Windows 下运行以下命令。

```powershell
cd tests
py -3 -m pip install pillow playwright
dotnet build -c Release
py -3 test.py
```

## 许可证

[MIT](LICENSE)
