"""Validate isolated launch routing against the approved cross-stack contract."""
import json
import re
from collections import Counter
from pathlib import Path

docs = Path(__file__).resolve().parents[6] / "docs"

def check(template, expected):
    manifest = json.loads((docs / template).read_text())
    apis = {a["code"]: a for a in manifest["apis"]}
    assert len(apis) == len(manifest["apis"]), template
    for code, (method, path, purpose) in expected.items():
        api = apis[code]
        assert not api["enabled"] and api["operation"] == code
        assert [u["purpose"] for u in api["uses"]] == [purpose]
        if path:
            route, = api["routes"]
            assert route["method"] == method and route["path"] == path
            assert api["subjects"] == ["user"] and api["mode"] == "feature"
        else:
            assert api["entryKind"] == "internal" and not api["routes"]
            assert api["mode"] == "delegated" and api["subjects"] == ["user", "service"]

check("file/authorization/file-selection.json", {
    "File.Qa.Current": ("GET", "/api/file/qa/files", "qa"),
    "File.Qa.Versions": ("GET", "/api/file/files/{fileId}/qa/versions", "qa"),
    "File.Qa.Launch": ("POST", "/api/file/assistant-launches", "qa")
})

def installed(template, *projects):
    for project in projects:
        assert template in (docs.parent / 'aspnet-core/modules' / project / (project.split('/')[-1]+'.csproj')).read_text(), project

installed("file-selection.json", "iam/src/Nexus.Iam.Application", "file/src/Nexus.File.HttpApi")
root = docs.parent / "aspnet-core"
for path in ["modules/iam/src/Nexus.Iam.HttpApi/Controllers/Machines/MachineDecision.cs",
             "modules/iam/src/Nexus.Iam.HttpApi/Controllers/Authorization/FileQaDecision.cs",
             "framework/src/Nexus.Bff/Middleware/GatewayAuthorizationMiddleware.cs"]:
    assert "File.Qa." in (root/path).read_text(), path
def http_routes(template, controller):
    code = (root/controller).read_text()
    for api in json.loads((docs/template).read_text())['apis']:
        for route in api["routes"]:
            path = route['path'].replace('{fileId}', '{fileId:guid}')
            attribute = f'[Http{route["method"].title()}("~{path}")]'
            action = api["code"].split('.')[-1] + "Async"
            assert re.search(re.escape(attribute) + r"\s+public Task<\w+> " + action + r"\(", code), api["code"]

for layer in ["Nexus.File.Application/Permissions/FileEntryInterceptor.cs",
              "Nexus.File.HttpApi/Filters/VersionGrantRequest.cs"]:
    source = (root / "modules/file/src" / layer).read_text()
    assert '"File.Qa."' in source and all(name in source for name in ["CurrentAsync", "VersionsAsync", "LaunchAsync"])

http_routes("file/authorization/file-selection.json", "modules/file/src/Nexus.File.HttpApi/Controllers/VersionGrants/VersionGrantController.cs")

check("ai/assistant/file-qa.json", {
    "FileQa.Issue": ("POST", "", "launch"),
    "FileQa.Redeem": ("POST", "/api/ai/file-qa/launches/redeem", "redeem"),
    "FileQa.Read": ("GET", "/api/ai/file-qa/conversations/{conversationId}", "history"),
    "FileQa.Delete": ("DELETE", "/api/ai/file-qa/conversations/{conversationId}", "conversation"),
})
installed("file-qa.json", "iam/src/Nexus.Iam.Application")
iam = root / "modules/iam/src/Nexus.Iam.HttpApi/Controllers/Authorization"
delegation = (iam / 'FileQaDelegatedDecision.cs').read_text()
assert all(value in delegation for value in ['"FileQa.Issue"', '"File.Qa.Launch"', '"launch"'])
assert all(code in (iam/'FileQaDecision.cs').read_text() for code in ['"FileQa.Redeem"', '"FileQa.Read"'])
app = docs.parent/'nodejs/services/ai-api'
assert '@nexus/file-access' in json.loads((app/'package.json').read_text())['dependencies']
assert 'openFileLaunches' in (docs.parent/'nodejs/modules/assistant/core/src/index.ts').read_text()


def assistant_routes(source):
    # 只识别当前表中的路径常量、字面量和拼接。未识别的注册形式必须失败。
    paths = {}

    def resolve(expression):
        parts = re.split(r"\s*\+\s*", expression.strip())
        assert all(part in paths or re.fullmatch(r"'/[\w:/-]+'", part) for part in parts), expression
        return ''.join(paths[part] if part in paths else part[1:-1] for part in parts)

    table = source[source.index('const base = '):]
    for key in ('base', 'conversation', 'run', 'evidence'):
        expression, = re.findall(rf"^\s*const {key}\s*=\s*([^;]+);", table, re.M)
        paths[key] = resolve(expression)

    assert re.findall(r"\b(?:routes|app)\.(route|get|post|put|delete|patch|head|options)\s*\(", source) == ['route']
    assert re.search(r"routes\.route\(\{\s*method,\s*url,\s*exposeHeadRoute:\s*false,", source)
    assert "const action = select({" in source and "authorize(req, action, token)" in source
    assert re.search(r"addContentTypeParser<Buffer>\('application/json', \{ parseAs: 'buffer', bodyLimit: 65536 \}", source)
    assert re.search(r"const read = [^;]+&& action;", table)
    assert re.search(r"const citation = [^;]+&& read\(action\)\(input\);", table)
    message, = re.findall(r"^\s*const message: Select = ([^;]+);", table, re.M)
    calls = re.findall(r"^\s*route\('(\w+)',\s*([^,]+),\s*(.*?)\);$", source, re.M | re.S)
    assert len(calls) == len(re.findall(r"(?<!\.)\broute\s*\(", source)), '路由声明不完整'
    for method, expression, select in calls:
        path = resolve(expression)
        if select == 'message, true':
            choices = re.findall(r"body\?\.intent === '(\w+)' \? '(\w+)'", message)
            assert len(choices) == 3, message
            for value, operation in choices:
                yield method, path, 'FileQa.' + operation, 'intent', value
        elif 'body.action' in select:
            choices = re.findall(r"body\.action === '(\w+)'[^;]+&& '(\w+)';", select)
            assert len(choices) == 2, select
            for value, operation in choices:
                yield method, path, 'FileQa.' + operation, 'action', value
        else:
            if ':evidenceId' in path:
                match = re.fullmatch(r"citation\('(\w+)'\)", select)
            else:
                match = re.fullmatch(r"read\('(\w+)'\)", select) or re.search(r"&& '(\w+)'$", select)
            assert match, select
            yield method, path, 'FileQa.' + match[1], '', ''


def check_assistant_routes(apis, source):
    # 内部委派签发不在站点路由中，单独按联合契约检查。
    expected = [('POST', '/internal/ai/file-launches', 'FileQa.Issue', '', '')]
    for api in apis:
        for route in api['routes']:
            path = re.sub(r"\{(\w+)\}", r":\1", route['path'])
            selector = route.get('selector', {})
            expected.append((route['method'], path, api['operation'], selector.get('name', ''), selector.get('value', '')))
    # 保留重复项，拒绝漏项、额外入口和共享路径下的操作错配。
    declared = Counter(expected)
    actual = Counter(assistant_routes(source))
    assert len(declared) == len(expected), '清单路由重复'
    assert actual == declared, {'缺少': declared - actual, '多出': actual - declared}


apps = docs.parent/'apps'
assert 'File.Qa.Current' in (apps/'file-admin/src/router/routes/modules/dashboard.ts').read_text()
assert '/api/ai/file-qa/launches/redeem' in (apps/'ai-assistant/src/App.vue').read_text()

# The web and delegated entries must not share a feature with ordinary Personal.
template = json.loads((docs/'ai/assistant/file-qa.json').read_text())
check_assistant_routes(template['apis'], (app/'src/file-launch.ts').read_text())
personal = json.loads((docs/'ai/assistant/Assistant.json').read_text())
assert {x['code'] for x in template['features']}.isdisjoint(x['code'] for x in personal['features'])
for api in template['apis']:
    if api['code'] in ('FileQa.Issue', 'FileQa.Read', 'FileQa.Redeem'):
        assert api['linkedFeatures'] == api['requiredFeatures'] == 'Assistant.' + api['code']
        assert api['uses'][0]['contributingFeatures'] == [api['linkedFeatures']]
assert not any(a['code'].startswith('FileQa.') for a in personal['apis'])

check('ai/assistant/file-qa.json', {
    'FileQa.Ask': ('POST', '/api/ai/file-qa/conversations/{conversationId}/messages', 'ask'),
    'FileQa.RunRead': ('GET', '/api/ai/file-qa/runs/{runId}', 'snapshot'),
    'FileQa.Events': ('GET', '/api/ai/file-qa/runs/{runId}/events', 'replay'),
    'FileQa.Evidence': ('GET', '/api/ai/file-qa/runs/{runId}/evidence/{evidenceId}', 'evidence')
})
entries = {a['code']: a for a in template['apis']}
assert entries['FileQa.Ask']['routes'][0]['selector'] == dict(source='json', name='intent', value='ask', maxBytes=65536)
for name in ['Parse', 'Retrieve', 'Expand', 'Tool', 'Model', 'Publish']:
    api = entries['FileQa.' + name]
    assert not api['enabled'] and api['entryKind'] == 'internal' and not api['routes']
    assert api['linkedFeatures'] == api['code'] == api['uses'][0]['purpose']
    assert api['subjects'] == ['user'] and api['mode'] == 'feature'

meter = entries['FileQa.Meter']
assert meter['enabled'] is False and meter['entryKind'] == 'internal' and not meter['routes']
assert meter['subjects'] == ['user'] and meter['mode'] == 'feature'
assert meter['requiredFeatures'] == meter['linkedFeatures'] == meter['operation'] == 'FileQa.Meter'
assert meter['uses'] == [dict(resource='Disclosure', action='Edit', purpose='FileQa.Meter',
    contributingFeatures=['FileQa.Meter'],
    fieldCeiling={key: dict(read='plain', permissions=['write']) for key in ['positions', 'count']})]
assert entries['FileQa.Evidence']['uses'][0]['fieldCeiling']['excerpt'] == dict(read='plain', permissions=[])
for path in [iam/'FileQaDecision.cs', root/'modules/iam/src/Nexus.Iam.Application/Authorization/FileQaDelegationPolicy.cs',
             app/'src/file-launch.ts']:
    assert 'FileQa.Meter' in path.read_text(), path

expand = entries['FileQa.Expand']
assert expand['requiredFeatures'] == expand['operation'] == 'FileQa.Expand'
assert expand['uses'] == [{
    'resource': 'QaConversation', 'action': 'Read', 'purpose': 'FileQa.Expand',
    'contributingFeatures': ['FileQa.Expand'],
    'fieldCeiling': {field: {'read': 'plain', 'permissions': []} for field in ('scope', 'content')}
}]

check('ai/assistant/file-qa.json', {
    'FileQa.Steer': ('POST', '/api/ai/file-qa/runs/{runId}/commands', 'steer'),
    'FileQa.Cancel': ('POST', '/api/ai/file-qa/runs/{runId}/commands', 'cancel'),
})
steer = entries['FileQa.Steer']
assert steer['requiredFeatures'] == steer['linkedFeatures'] == 'Assistant.FileQa.Steer'
assert steer['routes'][0]['selector'] == dict(source='json', name='action', value='steer', maxBytes=65536)
assert steer['uses'] == [dict(resource='QaConversation', action='Edit', purpose='steer',
    contributingFeatures=['Assistant.FileQa.Steer'], fieldCeiling=dict(
        text=dict(read='hidden', permissions=['write']), commandId=dict(read='plain', permissions=[])))]
for boundary in ['Application/Authorization/FileQaDelegationPolicy', 'HttpApi/Controllers/Authorization/FileQaDecision']:
    assert '"FileQa.Steer"' in (root / ('modules/iam/src/Nexus.Iam.' + boundary + '.cs')).read_text(), boundary
assert entries['FileQa.Cancel']['routes'][0]['selector'] == dict(source='json', name='action', value='cancel', maxBytes=65536)
assert entries['FileQa.Cancel']['uses'][0]['fieldCeiling'] == {'commandId': {'read': 'plain', 'permissions': []}}

check('ai/assistant/file-qa.json', {
    'FileQa.Tasks': ('GET', '/api/ai/file-qa/tasks', 'tasks'),
    'FileQa.Ack': ('POST', '/api/ai/file-qa/tasks/{runId}/ack', 'receipt'),
})
assert entries['FileQa.Tasks']['uses'][0]['fieldCeiling']['createdAt'] == dict(read='hidden', permissions=['sort'])
assert entries['FileQa.Ack']['uses'][0]['fieldCeiling'] == {'unread': {'read': 'hidden', 'permissions': ['write']}}

for operation, purpose in [('Regenerate', 'reuse'), ('Reanalyze', 'analyze')]:
    code = 'FileQa.' + operation
    check('ai/assistant/file-qa.json', {code: ('POST', '/api/ai/file-qa/conversations/{conversationId}/messages', purpose)})
    api = entries[code]
    assert api['requiredFeatures'] == api['linkedFeatures'] == 'Assistant.' + code
    assert api['routes'][0]['selector'] == dict(source='json', name='intent', value=operation.lower(), maxBytes=65536)
    assert api['uses'] == [dict(resource='QaConversation', action='Create', purpose=purpose,
        contributingFeatures=['Assistant.' + code], fieldCeiling=dict(
            parentMessageId=dict(read='hidden', permissions=['write']),
            runId=dict(read='plain', permissions=[]), inputMessageId=dict(read='plain', permissions=[])))]

check("file/authorization/file-read.json", {"FileRead.Lines": ("POST", "", "preview")})
check("ai/assistant/file-qa.json", {
    "FileQa.Preview": ("GET", "/api/ai/file-qa/runs/{runId}/evidence/{evidenceId}/preview", "preview")
})
assert entries['FileQa.Preview']['uses'][0]['fieldCeiling']['lines'] == dict(read='plain', permissions=[])
assert '"FileRead.Lines"' in delegation and '"FileQa.DelegatePreview"' in delegation
for path in [iam/'FileQaDecision.cs', root/'modules/iam/src/Nexus.Iam.Application/Authorization/FileQaDelegationPolicy.cs',
             app/'src/file-launch.ts']:
    assert 'FileQa.Preview' in path.read_text(), path

check('file/authorization/file-read.json', {'FileRead.Download': ('GET', '', 'download')})
check('ai/assistant/file-qa.json', {
    'FileQa.Download': ('GET', '/api/ai/file-qa/runs/{runId}/evidence/{evidenceId}/download', 'download')
})
read = json.loads((docs / 'file/authorization/file-read.json').read_text())
download = next(a for a in read['apis'] if a['code'] == 'FileRead.Download')
for api, feature in [(download, 'OriginalDownload'), (entries['FileQa.Download'], 'Assistant.FileQa.Download')]:
    assert api['linkedFeatures'] == api['requiredFeatures'] == feature
    assert api['uses'][0]['contributingFeatures'] == [feature]
    assert api['uses'][0]['fieldCeiling'] == {name: dict(read='plain', permissions=[]) for name in ['fileName', 'content']}
assert '"FileRead.Download"' in delegation and '"FileQa.DelegateDownload"' in delegation
assert 'DownloadOperations' in delegation
for path in [iam/'FileQaDecision.cs', root/'modules/iam/src/Nexus.Iam.Application/Authorization/FileQaDelegationPolicy.cs',
             app/'src/file-launch.ts']:
    assert 'FileQa.Download' in path.read_text(), path
assert '/internal/file/files/{fileId:guid}/versions/{versionId:guid}/download' in (
    root / 'modules/file/src/Nexus.File.HttpApi/Controllers/FileReads/FileReadController.cs').read_text()

check('ai/assistant/file-qa.json', {
    'FileQa.Latest': ('POST', '/api/ai/file-qa/conversations/{conversationId}/latest', 'latest'),
})
assert entries['FileQa.Latest']['uses'][0]['fieldCeiling'] == {
    'fileId': dict(read='hidden', permissions=['write']), 'conversationId': dict(read='plain', permissions=[])}
check('file/authorization/file-read.json', {
    'FileRead.Current': ('GET', '', 'qa'),
})

check('ai/assistant/file-qa.json', {
    'FileQa.Search': ('GET', '/api/ai/file-qa/conversations', 'search'),
})
search = entries['FileQa.Search']
assert search['linkedFeatures'] == search['requiredFeatures'] == 'Assistant.FileQa.Search'
assert search['uses'] == [dict(resource='QaConversation', action='Read', purpose='search',
    contributingFeatures=['Assistant.FileQa.Search'], fieldCeiling={
        key: dict(read='hidden' if key == 'text' else 'plain', permissions=
            ['filter'] if key in ('title', 'text') else ['sort'] if key in ('updatedAt', 'pinned') else [])
        for key in ('conversationId', 'title', 'text', 'snippet', 'updatedAt', 'pinned', 'archived', 'branch')})]

check("file/authorization/file-read.json", {"FileRead.Page": ("POST", "", "preview")})
page = next(a for a in json.loads((docs/"file/authorization/file-read.json").read_text())["apis"] if a["code"] == "FileRead.Page")
assert page["linkedFeatures"] == page["requiredFeatures"] == "PreviewPage"
assert page["uses"][0]["fieldCeiling"] == dict(pageImage=dict(read='plain', permissions=[]))
assert entries["FileQa.Preview"]["uses"][0]["fieldCeiling"]["pageImage"] == dict(read='plain', permissions=[])
assert '"FileRead.Page"' in delegation
assert '/preview/page' in (root/'modules/file/src/Nexus.File.HttpApi/Controllers/FileReads/FileReadController.cs').read_text()

rerank = entries['FileQa.Rerank']
assert rerank['enabled'] is False and rerank['entryKind'] == 'internal' and not rerank['routes']
assert rerank['subjects'] == ['user'] and rerank['mode'] == 'feature'
assert rerank['requiredFeatures'] == rerank['linkedFeatures'] == rerank['operation'] == 'FileQa.Rerank'
assert rerank['uses'] == [dict(resource='QaConversation', action='Read', purpose='FileQa.Rerank',
    contributingFeatures=['FileQa.Rerank'],
    fieldCeiling={key: dict(read='plain', permissions=[]) for key in ['scope', 'candidates', 'context']})]
