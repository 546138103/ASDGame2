# 装备店 RTC 测试

供本机 Unity 6 Windows x64 编辑器使用。C# 负责剧情，C++ 插件只处理入房、音频和 RTC 二进制消息。当前使用 AI 音视频互动方案内置的 ASR、方舟模型和 TTS。每次进入商店单独启动通话，不会修改控制台里的智能体。

## 本机配置

| Windows 用户环境变量 | 来源 |
| --- | --- |
| VOLC_RTC_APP_ID | AI 音视频互动方案的应用管理，默认应用 defaultAIAgentAppName |
| VOLC_RTC_APP_KEY | 同一应用的 AppKey |
| VOLC_ACCESSKEY | 有权调用 RTC StartVoiceChat 和 StopVoiceChat 的访问密钥 ID |
| VOLC_SECRETKEY | 对应的访问密钥 Secret |

凭据仅由编辑器读取。请勿把真实密钥填进脚本、场景、仓库或聊天。发行版需要由可信服务签发短期房间凭据并代理启停接口。当前发行版保留本地对话。

## 测试

1. 打开 Main，选择 **Park Quest → 装备店语音 → 离线剧情自检**。这会模拟 RTC 消息，测试提示顺序、购买确认和消息去重，不发起通话。
2. 在线测试会消耗额度。编辑模式下选择 **在线合成语音自检**，由 Windows 中文语音生成询价、缺钱两句测试音频。程序使用外部 PCM 输入，不打开麦克风。测试结束会调用 StopVoiceChat。
3. 在 Play 模式里，开场等待 6 秒或移动。按 V 开启商人语音，走入交互圈即可交谈。按 V 关闭，离开范围停止本次通话。若勾选 Auto Merchant Mic，进入范围会自动开麦。初始位置可能已在范围内。
4. 可以依次说“你这儿卖什么”“有什么用”“多少钱”“我买不起”“他在哪儿”。在 F2 菜单加够金币后，说“我要买一套”，再明确确认。取消或离开会清除待确认购买。E 保留本地测试入口。

在 Park Quest 组件里可以改 Intro Seconds、Merchant Model、Merchant Voice 和 Price。模型需支持工具调用，音色需兼容 seed-tts-2.0。对话 50 秒无输入或单次达到 4 分钟后关闭。RTC 只传音频，程序不写入对话录音或转写日志。

## 重建 Windows 插件

使用[火山引擎 Windows x64 SDK](https://docs.volcengine.com/docs/real-time-communication/rtc-get-sdk?lang=zh) 3.60.108.2700，原始 ZIP 的 SHA256 为 `E55051D95EBEFDDE5B00D83974A07021D8B7F6B13616BFDFEA657D9FA0549204`。在 VS 2022 x64 Native Tools 命令行中，SDK 指向含 include、lib、bin 的 VolcEngineRTC 文件夹。在项目根目录执行以下命令，替换 DLL 前先关闭使用它的编辑器。

```bat
cl /nologo /DWIN32 /DNOMINMAX /O2 /MT /utf-8 /std:c++17 /EHsc /LD /I"%SDK%\include" Tools\ParkRtc\ParkRtc.cpp /FoTemp\codex_temp_ParkRtc.obj /link /LIBPATH:"%SDK%\lib\x64" /OUT:Assets\ParkQuest\Plugins\x86_64\ParkRtc.dll /IMPLIB:Temp\codex_temp_ParkRtc.lib VolcEngineRTC.lib
```

相同目录中的其余 DLL 来自同版 SDK 的 bin/x64，由 Git LFS 管理。插件平台限制为 Editor、Windows、x86_64。接入细节参见[软件应用集成](https://docs.volcengine.com/docs/real-time-communication/integrate-software-application?lang=zh)与[客户端函数调用](https://docs.volcengine.com/docs/real-time-communication/function-calling?lang=zh)。
