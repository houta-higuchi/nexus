"""Approved operations are separate, off by default and store no conversational payload."""
import json
import re
from pathlib import Path

root = Path(__file__).resolve().parents[6]
docs = root / 'docs'
assistant = docs / 'ai/assistant'
files = docs / 'file/authorization'

def operation(path, code):
    manifest = json.loads(path.read_text())
    api, = [a for a in manifest['apis'] if a['code'] == code]
    assert api['enabled'] is False and api['operation'] == code
    assert api['linkedFeatures'] == api['requiredFeatures']
    return api

delete = operation(assistant / 'file-qa.json', 'FileQa.Delete')
assert delete['routes'] == [dict(method='DELETE', path='/api/ai/file-qa/conversations/{conversationId}',
                                 parameterTypes={'conversationId': 'segment'})]
assert delete['subjects'] == ['user'] and delete['uses'][0]['action'] == 'Delete'
assert delete['uses'][0]['purpose'] == 'conversation' and not delete['uses'][0]['fieldCeiling']
assert 'operationId: FileQa.Delete' in (assistant / 'file-qa.draft.yaml').read_text()

for template, code, resource, action, purpose, keys in [
    (assistant / 'file-jobs.json', 'FileQa.Cleanup', None, None, None, []),
    (assistant / 'file-qa.json', 'FileQa.Retire', 'Disclosure', 'Delete', 'FileQa.Retire', ['fileId','versionId']),
    (files / 'file-read.json', 'FileRead.Retirement', 'RetiredVersion', 'Read', 'retention', ['fileId','versionId','retired']),
]:
    api = operation(template, code)
    assert api['subjects'] == ['service'] and api['mode'] == 'service' and not api['routes']
    assert api['entryKind'] == ('internal' if resource else 'task')
    feature = code if code.startswith('FileQa.') else 'ConfirmRetirement'
    assert api['linkedFeatures'] == feature
    assert api['uses'] == ([dict(resource=resource, action=action, purpose=purpose, contributingFeatures=[feature],
        fieldCeiling={key:dict(read='plain', permissions=[]) for key in keys})] if resource else [])

assert 'operationId: FileRead.Retirement' in (files / 'file-qa.draft.yaml').read_text()
ledger = (root / 'nodejs/modules/assistant/core/src/disclosure.ts').read_text()
columns = ledger.split('CREATE TABLE IF NOT EXISTS assistant.file_disclosures (')[1].split('PRIMARY KEY')[0]
assert {part.strip().split()[0] for part in columns.split(',') if part.strip()} == {
    'tenant','actor','file','version','mapping','visible','positions','pending','reservation'}
assert not re.search(r'ALTER TABLE assistant.file_disclosures', ledger)

route = 'internal/file/version-retirements'
controller = root / 'aspnet-core/modules/file/src/Nexus.File.HttpApi/Controllers/FileReads/RetirementController.cs'
assert f'[Route("{route}")]' in controller.read_text() and '[HttpPost("check")]' in controller.read_text()
assert '/'+route+'/check' in (root / 'nodejs/packages/file-access/src/retirement.ts').read_text()
assert '/'+route+'/check:' in (files / 'file-qa.draft.yaml').read_text()
