import json, subprocess, urllib.request, urllib.error, base64, os, sys

# 单 commit 推送: 用 Git Data API (blob→tree→commit→ref) 一次提交所有文件
# 替代 Contents API 逐文件 PUT (每个文件一个 commit → 中间态编译失败 → CI/E2E 失败邮件)
# 用法: python scripts/push-single-commit.py

def sh(cmd):
    """执行命令并按 UTF-8 解码 stdout。

    WHY 必须是 utf-8 而不是 gbk: git 输出的提交信息是 UTF-8 中文, 用 GBK 解码会得到
    乱码, 再原样推上远端就写进了 commit message —— 2026-12-30 实测: 16b41eb / 6b32586 /
    6ca10e6 三个提交的标题全部乱码 (protected branch 禁止 force-push, 已无法回滚)。
    """
    r = subprocess.run(cmd, shell=True, capture_output=True, text=True,
                       encoding="utf-8", errors="replace")
    return r.stdout.strip()

def git_bytes(args):
    """list 形式调用 git (不经 shell), 避免中文路径经过 shell/argv 时的编码与转义问题。"""
    return subprocess.run(['git'] + args, capture_output=True, cwd=repo).stdout

def api(url, method="GET", data=None, token=None):
    req = urllib.request.Request(url, method=method,
                                 headers={"Authorization": f"Bearer {token}",
                                          "Accept": "application/vnd.github+json",
                                          "Content-Type": "application/json"})
    body = json.dumps(data).encode() if data is not None else None
    with _OPENER.open(req, body, timeout=60) as r:
        return json.loads(r.read())

repo = r"F:\sakurafilter-real"


def _resolve_opener():
    """构造带代理的 opener。

    WHY 需要: urllib 不读 git config, 也不读 WinINET 系统代理 —— 而本机到
    github.com 的直连常被阻断, GitHub API 调用必须经代理。代理地址与
    ensure-github-connectivity.ps1 选出的结果同源 (git 全局配置
    http.https://github.com/.proxy), 因此这里从 git config 取, 保证
    「推送与 checkout 走同一条链路」, 不需要人工 export 环境变量。
    取不到时回退到环境变量 (urllib 默认行为), 再回退到直连。
    """
    proxies = {}
    try:
        r = subprocess.run(['git', 'config', '--global', '--get',
                            'http.https://github.com/.proxy'],
                           capture_output=True, text=True, encoding='utf-8',
                           errors='replace', cwd=repo)
        proxy = (r.stdout or '').strip()
        if proxy:
            proxies['https'] = proxy
            proxies['http'] = proxy
    except Exception:
        pass
    if not proxies:
        for env in ("HTTPS_PROXY", "https_proxy", "HTTP_PROXY", "http_proxy"):
            v = os.environ.get(env)
            if v:
                proxies['https'] = v
                proxies['http'] = v
                break
    if proxies:
        print(f"  proxy: {proxies.get('https')}")
    return urllib.request.build_opener(urllib.request.ProxyHandler(proxies))


_OPENER = _resolve_opener()

# token 获取: 优先读本地 token 文件, 缺失时回退到 gh CLI 自带凭据。
# WHY: 临时 token 文件会被清理, 原实现直接 FileNotFoundError, 推送工具整体不可用。
token = ""
_token_file = r"F:\sakurafilter-perf\_tmp\gh_token.txt"
if os.path.exists(_token_file):
    with open(_token_file, encoding="utf-8") as f:
        token = f.read().strip()
if not token:
    token = sh("gh auth token")
if not token:
    print("ERROR: 未能获取 GitHub token (token 文件缺失且 gh auth token 为空)")
    sys.exit(1)

commit = sh(f'cd /d {repo} && git rev-parse HEAD')
msg = sh(f'cd /d {repo} && git log -1 --format=%B {commit}')

def changed_paths():
    """本次提交的变更文件路径 (UTF-8 字节流, 不经 shell, 中文路径不被 GBK 破坏)。"""
    out = git_bytes(['diff-tree', '--no-commit-id', '--name-only', '-r', '-z', commit])
    return [p.decode('utf-8') for p in out.split(b'\0') if p]

def blob_of(path):
    """从 git 对象库取该路径在 HEAD 中的 blob 内容与 mode。

    WHY 不能读工作区文件: Windows 按 core.autocrlf 检出为 CRLF, 而对象库存的是 LF
    blob, 直接读工作区会把 CRLF 版本推上远端 —— 远端 tree 与本地 tree 不一致
    (2026-12-30 实测相差 76 处 CR), CI 跑的内容与本地提交内容不同。
    """
    out = git_bytes(['ls-tree', '-r', '-z', commit])
    for rec in out.split(b'\0'):
        if not rec:
            continue
        meta, _, name = rec.partition(b'\t')
        if name.decode('utf-8') == path:
            mode, _typ, sha = meta.decode('utf-8').split()
            return mode, git_bytes(['cat-file', 'blob', sha])
    raise KeyError(path)

files = changed_paths()
print(f"提交 {commit[:8]}, {len(files)} 个文件, 单 commit 推送中...")

# 1. 当前 master 最新 commit (parent)
ref = api("https://api.github.com/repos/longxiaocao/sakurafilte/git/ref/heads/master", token=token)
parent = ref["object"]["sha"]

# 1.1 幂等守卫: 远端 master 的 tree 若已等于本地 HEAD 的 tree, 说明内容早已推送。
#     WHY: 网络抖动会让调用方重试本脚本; 本脚本每次都以「当前远端 parent」重建提交,
#          重试 N 次就在 master 留下 N 个 tree 相同的连续提交, 而 protected branch
#          禁止 force-push, 这些重复提交无法回滚 (2026-12-30 实测: 3 个重复提交)。
parent_tree = api(f"https://api.github.com/repos/longxiaocao/sakurafilte/git/commits/{parent}", token=token)["tree"]["sha"]
# WHY %T 而不是 ^{tree}: cmd.exe 会把 ^ 当转义符吃掉, git 收到的是 <sha>{tree} 而非 tree 对象
local_tree = sh(f'cd /d {repo} && git show -s --format=%T {commit}')
if parent_tree == local_tree:
    print(f"✅ 远端 master ({parent[:8]}) 的 tree 已等于本地 HEAD ({local_tree[:8]}), 内容已推送, 跳过")
    sys.exit(0)

# 2. 每个文件创建 blob (内容取自对象库, mode 取真实值)
tree_items = []
for fp in files:
    mode, content = blob_of(fp)
    blob = api("https://api.github.com/repos/longxiaocao/sakurafilte/git/blobs",
               "POST", {"content": base64.b64encode(content).decode(), "encoding": "base64"}, token)
    tree_items.append({"path": fp, "mode": mode, "type": "blob", "sha": blob["sha"]})
    print(f"  blob: {fp} ({mode}, {len(content)} B)")

# 3. 创建 tree (base = parent 的 tree)
tree = api("https://api.github.com/repos/longxiaocao/sakurafilte/git/trees",
           "POST", {"base_tree": parent_tree, "tree": tree_items}, token)

# 4. 创建 commit
new_commit = api("https://api.github.com/repos/longxiaocao/sakurafilte/git/commits",
                 "POST", {"message": msg.strip(), "tree": tree["sha"], "parents": [parent]}, token)

# 5. 更新 ref
api("https://api.github.com/repos/longxiaocao/sakurafilte/git/refs/heads/master",
    "PATCH", {"sha": new_commit["sha"], "force": False}, token)
print(f"✅ 推送成功 (单 commit): {new_commit['sha'][:8]} — CI 将只对完整代码跑一次")
