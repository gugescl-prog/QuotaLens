# QuotaLens

[English](README.en.md) · [下载 Windows 安装包](https://github.com/gugescl-prog/QuotaLens/releases/latest/download/QuotaLens-Setup.exe) · [所有版本与校验值](https://github.com/gugescl-prog/QuotaLens/releases)

在 Windows 的 ChatGPT 桌面窗口顶部，查看本机 Codex 记录的 **5 小时和每周剩余额度**，以及下次重置时间。QuotaLens 是独立的开源工具，界面为简体中文。

![额度条收起状态，显示两个周期的剩余额度与重置时间](docs/titlebar.png)

单击额度条查看进度、倒计时和快照时间。再次单击或按 Esc 收起。按住额度条拖动可移动 ChatGPT 窗口。分屏操作其他应用时，额度条随 ChatGPT 窗口显示。

![展开的额度详情和刷新按钮](docs/details.png)

上图均使用演示数据。

## 安装和使用

1. 在 Windows 10 1809 或更高版本、Windows 11 的 x64 电脑上，下载并运行 **QuotaLens-Setup.exe**。需要 .NET Framework 4.8。安装程序默认勾选登录自启，可取消。安装包未签名，校验值见同一版本的 `SHA256SUMS.txt`。
2. 打开 ChatGPT 桌面客户端。安装程序会启动标题栏组件。也可从开始菜单打开 **QuotaLens Title Bar**。标题栏跟随进程名为 ChatGPT 的桌面主窗口。窄窗口会压缩显示内容。
3. 在开始菜单打开 **QuotaLens Meter** 可使用独立悬浮窗。右键菜单提供近 7 天用量、精简模式和退出选项。

## 数据和隐私

桌面组件在本机查找 `%USERPROFILE%\.codex\sessions`（自定义目录为 `%CODEX_HOME%\sessions`）里的用量事件，每 15 秒检查一次。**刷新用量**会重新读取本机快照。最近记录超过 10 分钟时可能已过时，重置后等待新记录。

- 没有数据时，在本机使用一次支持写入额度记录的 Codex 客户端，然后刷新。仅使用网页版可能没有这些记录。
- 多账号共用同一个记录目录时统计可能混合。Token 数包含缓存输入。以[官方用量页](https://chatgpt.com/codex/settings/usage)核对账号额度。
- 桌面端在本地处理记录。可选插件调用时会把用量汇总返回聊天客户端。无需提供密码、Cookie 或 API 密钥。

## 可选的 Codex 插件

桌面额度条可独立运行。要在聊天中查询额度和近 7 天的 Token 用量，需有 Python 3.10+（命令名为 `python`）和支持本地插件的 Codex CLI。安装桌面版后，在 PowerShell 中运行以下命令。

```powershell
codex plugin marketplace add "$env:LOCALAPPDATA\Programs\QuotaLens\marketplace"
codex plugin add quota-lens@quotalens-local
```

重启客户端或新建会话，选择 QuotaLens，输入“查看我的剩余额度和重置时间”。独立的 [quota-lens.zip](https://github.com/gugescl-prog/QuotaLens/releases/latest/download/quota-lens.zip) 可用于支持导入本地插件包的客户端。启动桌面组件时插件会校验对应版本的 EXE，升级时请同步更新插件。

## 更新与卸载

运行新版本安装包即可更新桌面组件。若安装了 CLI 插件，先运行以下命令移除插件和本地目录注册，更新后按上一步重新添加。卸载桌面版时，在 Windows 设置的“应用”中找到 QuotaLens，选择“卸载”。

```powershell
codex plugin remove quota-lens@quotalens-local
codex plugin marketplace remove quotalens-local
```

## 从源码构建

在 Windows x64 上安装 Python 3.10+、.NET Framework 4.8 和 Inno Setup 6，在仓库根目录执行 `python build.py`。若安装在自定义位置，将 `ISCC` 环境变量设置为 `ISCC.exe` 完整路径。构建脚本生成 `dist` 目录中的安装包、插件 ZIP 和校验清单。源码版插件支持查询，构建时才会写入用于启动桌面组件的文件校验值。

[MIT 许可证](LICENSE)
