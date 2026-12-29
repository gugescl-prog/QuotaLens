"""QuotaLens local MCP server. Uses Python's standard library only."""
import base64
import hashlib
import json
import math
import os
from pathlib import Path
import subprocess
import sys
import time
from datetime import datetime, timedelta

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
URI = "ui://quota-lens/usage-v1"
MIME = "text/html;profile=mcp-app"
EXPECTED = ""
TITLE_BAR_HASH = ""
VERSION = "1.2.0"
_WINDOWS = {300: "five_hour", 10080: "weekly"}
_CACHE = {}

def number(x):
    return type(x) in (int,float) and 0 <= x < 2**53 and math.isfinite(x)

def snapshot_time(stamp):
    return datetime.fromtimestamp(stamp).astimezone().isoformat(timespec="seconds")

def read_log(path):
    """Keep numbers only. Ignore all other events, including quoted usage records."""
    previous = None
    events = []
    missing = False
    with path.open("rb") as stream:
        while True:
            raw = stream.readline(131072)
            if not raw:
                break
            if not raw.endswith(b"\n"):
                while raw and not raw.endswith(b"\n"):
                    raw = stream.readline(131072)
                continue
            if b'"token_count"' not in raw[:256]:
                continue
            try:
                line = json.loads(raw)
                if line.get("type") != "event_msg":
                    continue
                item = line["payload"]
                if item.get("type") != "token_count":
                    continue
                stamp = datetime.fromisoformat(line["timestamp"].replace("Z","+00:00")).timestamp()
                if not 0 < stamp < 253402214400:
                    continue
                limits = item.get("rate_limits") or {}
                caps = {}
                if limits.get("limit_id") in ("codex",None):
                    for key in ("primary","secondary"):
                        cap = limits.get(key) or {}
                        window = _WINDOWS.get(cap.get("window_minutes"))
                        used, until = cap.get("used_percent"), cap.get("resets_at")
                        if window and number(used) and used <= 100 and number(until) and 0 < until < 253402214400:
                            caps[window] = (round(100-used,2), int(until))
                info = item.get("info") or {}
                fields = ("total_tokens","cached_input_tokens","output_tokens")
                total = tuple((info.get("total_token_usage") or {}).get(k) for k in fields)
                last = tuple((info.get("last_token_usage") or {}).get(k) for k in fields)
                delta = None
                if number(total[0]):
                    if previous and total[0] >= previous[0]:
                        delta = tuple(x-y if number(x) and number(y) and x>=y else None for x,y in zip(total,previous))
                    elif number(last[0]):
                        delta = last
                    previous = total
                if caps or (delta and number(delta[0]) and delta[0]):
                    events.append((stamp,caps,delta if delta and number(delta[0]) and delta[0] else None))
            except (KeyError, ValueError, OSError, AttributeError, OverflowError, TypeError, RecursionError):
                missing = True
    return events, missing

def all_events(folder,now):
    items = []
    new = {}
    partial = False
    if not folder.is_dir():
        return [],False
    try:
        for base,dirs,files in os.walk(folder,followlinks=False):
            dirs[:] = [d for d in dirs if d.isdecimal() and not (Path(base)/d).is_symlink()
                       and not getattr(Path(base)/d, "is_junction", lambda:False)()]
            for file in files:
                if not (file.startswith("rollout-") and file.endswith(".jsonl")):
                    continue
                try:
                    path = Path(base)/file
                    if path.is_symlink() or not path.is_file():
                        continue
                    stat = path.stat()
                    if stat.st_mtime < now - 9*86400:
                        continue
                    tag = (path, stat.st_mtime_ns, stat.st_size)
                    data = _CACHE.get(tag)
                    if data is None:
                        data = read_log(path)
                    new[tag] = data
                    items.extend(data[0])
                    partial |= data[1]
                except OSError:
                    partial=True
    except OSError:
        partial=True
    _CACHE.clear()
    _CACHE.update(new)
    return items,partial

def report(folder=None,now=None):
    if now is None:
        now = int(time.time())
    if folder is None:
        folder = Path(os.environ.get("CODEX_HOME") or Path.home()/".codex")/"sessions"
    items, partial = all_events(folder,now)
    today = datetime.fromtimestamp(now).date()
    days = {(today-timedelta(days=i)).isoformat():None for i in reversed(range(7))}
    sums = [0,0,0]
    latest = None
    limits = {}
    for stamp,caps,delta in sorted(items,key=lambda row:row[0]):
        if stamp > now+30:
            partial = True
            continue
        for name,(left,reset) in caps.items():
            limits[name] = dict(snapshot=snapshot_time(stamp),reset=snapshot_time(reset),
                remaining_pct=left if reset>now else None,
                status="expired" if reset<=now else "stale" if now-stamp>600 else "recent")
        if not delta:
            continue
        date = datetime.fromtimestamp(stamp).date().isoformat()
        if date not in days:
            continue
        days[date]=(days[date] or 0)+delta[0]
        if date==today.isoformat():
            sums=[x+y if number(x) and number(y) else None for x,y in zip(sums,delta)]
        latest={"time":snapshot_time(stamp),"tokens":delta[0]}
    daily = [{"day":day,"tokens":tokens} for day,tokens in days.items()]
    return {"checked":snapshot_time(now),"limits":limits,"daily":daily,
        "today":{"tokens":daily[-1]["tokens"],"cached_input":sums[1] if sums[0] else None,
                 "output":sums[2] if sums[0] else None},
        "seven_day_tokens":sum(v or 0 for v in days.values()) if latest else None,
        "last_call":latest,"partial":partial,
        "source":"本机 Codex 用量快照，Token 含缓存输入。可能滞后或混合本机不同账号，不代表实际扣费。"}

def launch(title_bar=False):
    # No arguments, file selection, shell, network, or installation.
    if sys.platform != "win32":
        return False,"仅支持在 Windows 上启动 QuotaLens 桌面组件。"
    local = os.environ.get("LOCALAPPDATA")
    if not local:
        return False, "无法获取当前用户的应用目录。"
    root = Path(local) / "Programs" / "QuotaLens"
    if title_bar:
        path = root/"QuotaLens.TitleBar.exe"
        expected = TITLE_BAR_HASH
        label = "标题栏额度条"
    else:
        path = root/"QuotaLens.exe"
        expected = EXPECTED
        label = "桌面悬浮窗"
    if not expected:
        return False, "此源码版本仅支持查询。请使用安装包配套的插件来启动桌面组件。"
    try:
        if not path.is_file() or path.is_symlink() or path.stat().st_size > 1048576:
            return False,f"没有找到可用的 QuotaLens {label}。仍可使用聊天中的用量面板。"
        if hashlib.sha256(path.read_bytes()).hexdigest()!=expected:
            return False,"本机程序与原版本不一致，已取消启动。"
        proc=subprocess.Popen([str(path)],cwd=str(path.parent),stdin=subprocess.DEVNULL,
                            stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,close_fds=True)
        try:
            if proc.wait(timeout=.3):
                return False,f"Windows {label}未能正常启动。"
        except subprocess.TimeoutExpired:
            pass
        return True,f"已向本机 QuotaLens {label}发送启动请求，窗口是否可见需以桌面为准。"
    except OSError:
        return False,f"无法启动本机{label}。请使用聊天中的用量面板。"

def tool(name,title,description,kind=None,launcher=False):
    data = {"name":name,"title":title,"description":description,
        "inputSchema":{"type":"object","properties":{},"additionalProperties":False},
        "annotations":{"readOnlyHint":not launcher,"openWorldHint":False,
                       "destructiveHint":False,"idempotentHint":True}}
    if launcher:
        return data
    ui = {"visibility":["app"] if kind else ["model","app"]}
    if kind!="refresh":
        ui["resourceUri"]=URI
    meta = {"ui":ui}
    if kind in ("global","thread"):
        meta["openai/ui"]={"entrypoints":[{"type":kind}]}
    data["_meta"]=meta
    return data

def tools():
    tools_list=[
        tool("show_quota","额度一览","显示本机的 ChatGPT / Codex 用量快照、5 小时与每周重置时间、Token 统计面板。"),
        tool("quota_home","QuotaLens 额度一览","打开用量总览。","global"),
        tool("quota_panel","额度一览","在对话侧边查看额度。","thread"),
        tool("refresh_quota","更新本机快照","面板刷新时重新读取本机用量。","refresh"),
        tool("open_quotalens_window","打开桌面悬浮窗","仅在用户明确要求时启动已校验的 Windows QuotaLens 悬浮窗。",launcher=True),
        tool("open_quotalens_titlebar","打开标题栏额度条","用户要求启动或恢复 ChatGPT 标题栏额度条时，唤起已校验的本机 QuotaLens 组件。",launcher=True)]
    icon=ROOT/"assets"/"icon.png"
    if icon.is_file():
        logo="data:image/png;base64,"+base64.b64encode(icon.read_bytes()).decode("ascii")
        for spec in tools_list[:3]:
            spec["icons"]=[{"src":logo,"mimeType":"image/png","sizes":["256x256"]}]
    return tools_list

def serve(msg):
    req=msg.get("id")
    def ok(obj):
        if modern:
            obj["resultType"]="complete"
            obj["_meta"]={"io.modelcontextprotocol/serverInfo":{"name":"quota-lens","version":VERSION}}
            if m in ("tools/list","resources/list","resources/templates/list","server/discover"):
                obj.update(ttlMs=60000,cacheScope="private")
        return {"jsonrpc":"2.0","id":req,"result":obj}
    def err(code,reason):
        return {"jsonrpc":"2.0","id":req,"error":{"code":code,"message":reason}}
    if "id" not in msg:
        return None
    m=msg.get("method")
    p=msg.get("params",{})
    if not isinstance(p,dict):
        return err(-32602,"Invalid params")
    modern=m=="server/discover" or (p.get("_meta") or {}).get("io.modelcontextprotocol/protocolVersion")=="2026-07-28"
    if m in ("initialize","server/discover"):
        info={"name":"quota-lens","title":"QuotaLens 额度一览","version":VERSION}
        cap={"tools":{},"resources":{}}
        vs=["2026-07-28","2025-11-25","2025-06-18","2025-03-26","2024-11-05"]
        if m=="server/discover":
            return ok({"supportedVersions":vs,"capabilities":cap})
        v=p.get("protocolVersion")
        return ok({"serverInfo":info,"protocolVersion":v if v in vs else vs[1],"capabilities":cap})
    if m=="ping":
        return ok({})
    if m=="tools/list":
        return ok({"tools":tools()})
    if m=="tools/call":
        key=p.get("name")
        if p.get("arguments",{})!={}:
            return err(-32602,"No arguments accepted")
        if key in ("open_quotalens_window", "open_quotalens_titlebar"):
            done,text=launch(title_bar=key=="open_quotalens_titlebar")
            return ok({"content":[{"type":"text","text":text}],"isError":not done})
        if key not in ("show_quota","quota_home","quota_panel","refresh_quota"):
            return err(-32602,"Unknown tool")
        result=report()
        return ok({"structuredContent":result,"content":[{"type":"text","text":json.dumps(result,ensure_ascii=False)}]})
    if m=="resources/list":
        return ok({"resources":[{"name":"QuotaLens","uri":URI,"mimeType":MIME}]})
    if m=="resources/templates/list":
        return ok({"resourceTemplates":[]})
    if m=="resources/read":
        if p.get("uri")!=URI:
            return err(-32002,"Resource not found")
        modes={"availableDisplayModes":["inline","fullscreen"],"preferredDisplayMode":"inline"}
        return ok({"contents":[{"uri":URI,"mimeType":MIME,"text":(HERE/"panel.html").read_text(encoding="utf-8"),
            "_meta":{"ui":dict(modes,csp={"connectDomains":[],"resourceDomains":[]}),"openai/ui":modes}}]})
    return err(-32601,"Method not found")

def main():
    if sys.argv[1:]==["--summary"]:
        print(json.dumps(report(),ensure_ascii=True))
        return
    for line in sys.stdin.buffer:
        try:
            msg=json.loads(line)
            out=serve(msg)
        except Exception:
            out={"jsonrpc":"2.0","id":None,"error":{"code":-32603,"message":"QuotaLens could not process this request."}}
        if out is not None:
            print(json.dumps(out,ensure_ascii=True,separators=(",",":")),flush=True)

if __name__=="__main__":
    main()
