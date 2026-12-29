import json, os, subprocess, urllib.request, base64

os.environ.pop('HTTPS_PROXY', None)
os.environ.pop('HTTP_PROXY', None)
REPO = r'F:\sakurafilter-real'
API = 'https://api.github.com/repos/longxiaocao/sakurafilte'


def sh(cmd):
    return subprocess.run(cmd, shell=True, capture_output=True, text=True, cwd=REPO).stdout.strip()


def sh_bytes(cmd):
    return subprocess.run(cmd, shell=True, capture_output=True, cwd=REPO).stdout


def api(url, method='GET', data=None, token=None):
    req = urllib.request.Request(url, method=method, headers={
        'Authorization': f'Bearer {token}', 'Accept': 'application/vnd.github+json', 'Content-Type': 'application/json'})
    body = json.dumps(data).encode() if data is not None else None
    with urllib.request.urlopen(req, body, timeout=60) as r:
        return json.loads(r.read())


token = sh('gh auth token')
commit = sh('git rev-parse HEAD')
files = [l for l in sh(f'git diff-tree --no-commit-id --name-only -r {commit}').splitlines() if l.strip()]
msg = sh(f'git log -1 --format=%B {commit}')
ref = api(f'{API}/git/ref/heads/master', token=token)
parent = ref['object']['sha']
items = []
for path in files:
    blob = api(f'{API}/git/blobs', 'POST', {
        'content': base64.b64encode(sh_bytes(f'git show {commit}:{path}')).decode(), 'encoding': 'base64'}, token)
    items.append({'path': path, 'mode': '100644', 'type': 'blob', 'sha': blob['sha']})
    print('blob', path)
parent_tree = api(f'{API}/git/commits/{parent}', token=token)['tree']['sha']
tree = api(f'{API}/git/trees', 'POST', {'base_tree': parent_tree, 'tree': items}, token)
new_commit = api(f'{API}/git/commits', 'POST', {'message': msg, 'tree': tree['sha'], 'parents': [parent]}, token)
api(f'{API}/git/refs/heads/master', 'PATCH', {'sha': new_commit['sha'], 'force': False}, token)
print('PUSHED', new_commit['sha'])
