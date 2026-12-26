"""Validate isolated launch routing against the approved cross-stack contract."""
import json
from pathlib import Path

docs = Path(__file__).resolve().parents[6] / "docs"

def check(template, expected):
    manifest = json.loads((docs / template).read_text())
    apis = {a["code"]: a for a in manifest["apis"]}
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
def http_routes(template, path):
    code = (root/path).read_text()
    for api in json.loads((docs/template).read_text())['apis']:
        for route in api["routes"]:
            if route['method'] in ('GET', 'POST'):
                assert route['path'].replace('{fileId}', '{fileId:guid}') in code, route["path"]

for layer in ["Nexus.File.Application/Permissions/FileEntryInterceptor.cs",
              "Nexus.File.HttpApi/Filters/VersionGrantRequest.cs"]:
    source = (root / "modules/file/src" / layer).read_text()
    assert '"File.Qa."' in source and all(name in source for name in ["CurrentAsync", "VersionsAsync", "LaunchAsync"])

http_routes("file/authorization/file-selection.json", "modules/file/src/Nexus.File.HttpApi/Controllers/VersionGrants/VersionGrantController.cs")

check("ai/assistant/file-qa.json", {
    "FileQa.Issue": ("POST", "", "launch"),
    "FileQa.Redeem": ("POST", "/api/ai/file-qa/launches/redeem", "redeem"),
    "FileQa.Read": ("GET", "/api/ai/file-qa/conversations/{conversationId}", "history"),
})
installed("file-qa.json", "iam/src/Nexus.Iam.Application")
iam = root / "modules/iam/src/Nexus.Iam.HttpApi/Controllers/Authorization"
delegation = (iam / 'FileQaDelegatedDecision.cs').read_text()
assert all(value in delegation for value in ['"FileQa.Issue"', '"File.Qa.Launch"', '"launch"'])
assert all(code in (iam/'FileQaDecision.cs').read_text() for code in ['"FileQa.Redeem"', '"FileQa.Read"'])
app = docs.parent/'nodejs/services/ai-api'
assert '@nexus/file-access' in json.loads((app/'package.json').read_text())['dependencies']
assert 'openFileLaunches' in (docs.parent/'nodejs/modules/assistant/core/src/index.ts').read_text()
for route in ['/internal/ai/file-launches', '/api/ai/file-qa/launches/redeem', '/api/ai/file-qa/conversations/:conversationId']:
    assert any(route in p.read_text() for p in (app/'src').glob('*.ts')), route

apps = docs.parent/'apps'
assert 'File.Qa.Current' in (apps/'file-admin/src/router/routes/modules/dashboard.ts').read_text()
assert '/api/ai/file-qa/launches/redeem' in (apps/'ai-assistant/src/App.vue').read_text()

# The web and delegated entries must not share a feature with ordinary Personal.
template = json.loads((docs/'ai/assistant/file-qa.json').read_text())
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
