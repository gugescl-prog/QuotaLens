---
name: quota-lens
description: "Check local ChatGPT and Codex quota snapshots, reset times and token usage. 查询本机剩余额度、重置时间和 Token 用量。"
---

# QuotaLens

When the user asks about their own usage, call `show_quota` once with no arguments.
Respond in the user's language. Give the remaining percentage and local reset time for
each available window, the snapshot timestamp and its UTC offset. Mark snapshots
older than ten minutes as stale. After reset, show "awaiting update" until a new
snapshot arrives. Leave missing values unknown.

For a usage trend, include dates and totals. Counts include cached input and can
combine accounts on the same PC. Never infer billing or a message count from tokens.
Use only the summary returned by the tool. Never request credentials or conversations.

Only on explicit request, use `open_quotalens_titlebar` for the title bar or
`open_quotalens_window` for the floating meter. These require a matching desktop
build and plugin. A launch request alone does not establish window visibility.

If tools are unavailable, the bundled `scripts/usage.py` accepts `--summary` using
Python 3.10 or later. If the PC is unavailable or there are no records, link to
[Codex usage](https://chatgpt.com/codex/settings/usage).
