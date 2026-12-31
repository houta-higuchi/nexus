"""Check the approved independent A/B modules and HTTP exposure."""
import json
from pathlib import Path

docs = Path(__file__).resolve().parents[6] / "docs"
attachment = "/api/ai/private-attachments"
conversation = attachment + "/conversations/{conversationId}"
run = attachment + "/runs/{runId}"
evidence = run + "/evidence/{evidenceId}"
routes = {
    "Attachment.Upload": ("POST", attachment),
    "Attachment.Reuse": ("POST", conversation + "/reuse"),
    "Attachment.Ask": ("POST", conversation + "/messages"),
    "Attachment.History": ("GET", conversation),
    "Attachment.Result": ("GET", run),
    "Attachment.Cancel": ("POST", run + "/cancel"),
    "Attachment.Replay": ("GET", run + "/events"),
    "Attachment.Preview": ("GET", evidence + "/preview"),
    "Attachment.Download": ("GET", evidence + "/download"),
    "Statistics.Temperature": ("POST", "/api/ai/statistics/knowledge-bases/{baseId}/temperature"),
}
for module, path, operations, http in [
    ("Attachment", "ai/assistant/attachment",
     "Upload Reuse Ask History Result Cancel Replay Preview Download Parse Retrieve Rerank Model Publish Meter Run VerifyTask Purge", 9),
    ("Statistics", "ai/assistant/statistics", "Temperature Resolve Compute Deliver", 1),
    ("FileAttachment", "file/authorization/file-attachment", "Create Check Content Lines Original Expire", 0),
    ("FileStatistics", "file/authorization/file-statistics", "Freeze Page Input Check Expire", 0),
]:
    manifest = json.loads((docs / (path + ".json")).read_text())
    expected = {module + "." + name for name in operations.split()}
    assert {f["code"] for f in manifest["features"]} == expected
    assert {a["code"] for a in manifest["apis"]} == expected
    assert sum(len(a["routes"]) for a in manifest["apis"]) == http
    for api in manifest["apis"]:
        assert api["enabled"] is False
        assert api["code"] == api["operation"] == api["linkedFeatures"] == api["requiredFeatures"]
        if api["routes"]:
            assert api["subjects"] == ["user"]
            route, = api["routes"]
            assert (route["method"], route["path"]) == routes[api["code"]]
        else:
            assert api["entryKind"] in ("task", "internal")
        if api["code"] in ("Statistics.Compute", "FileStatistics.Input"):
            fields = api["uses"][0]["fieldCeiling"]
            assert fields["device"]["permissions"] == ["filter"]
            assert fields["temperature"]["permissions"] == ["aggregate"]
        if api["code"] == "FileStatistics.Freeze":
            fields = api["uses"][0]["fieldCeiling"]
            assert fields["directoryId"]["permissions"] == ["filter"]
            assert fields["type"]["permissions"] == ["filter"]
            assert fields["fileId"]["permissions"] == ["sort"]
            assert fields["total"]["permissions"] == fields["matches"]["permissions"] == ["aggregate"]

root = docs.parent / "aspnet-core"
endpoints = (root / "modules/iam/src/Nexus.Iam.HttpApi/Controllers/Authorization/GatewayDecisionEndpoints.cs").read_text()
contract = (docs / "iam/authorization/assistant-scopes.yaml").read_text()
for group, capability in [("private-attachments", "privateAttachmentAssignment"), ("statistics", "statisticsAssignment")]:
    assert capability in contract
    for suffix in ["delegations", "decisions"]:
        path = f"/authorization/v1/{group}-{suffix}"
        assert path in contract and path in endpoints

bff = (root / "framework/src/Nexus.Bff/Middleware/GatewayAuthorizationMiddleware.cs").read_text()
for header in ["X-Nexus-Purpose", "X-Nexus-Task-Id", "X-Nexus-Task-Actor", "X-Nexus-Task-Proof",
               "X-Nexus-Call-Id", "X-Nexus-Subject-Proof", "X-Nexus-Upstream-Proof", "X-Nexus-Delegation-Proof"]:
    assert f'Remove("{header}")' in bff
assert "Attachment.Upload" in bff and "1_500_000" in bff
host = (root / "services/src/Nexus.Iam.HttpApi.Host/Program.cs").read_text()
assert "AttachmentProfile" in host and "StatisticsProfile" in host and "AttachmentTask" in host

application = root / "modules/iam/src/Nexus.Iam.Application"
policy = (application / "Authorization/FileQaDelegationPolicy.cs").read_text()
for module in ("Attachment", "FileAttachment", "Statistics", "FileStatistics"):
    assert f'LogicalName="{module}"' in (application / "Nexus.Iam.Application.csproj").read_text()
    assert f'Contract("{module}")' in policy
browser = (root / "modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/BrowserFixture.cs").read_text()
assert 'AddHttpClient("AttachmentTask")' in browser
machine = (application / "Machines/MachinePolicy.cs").read_text()
for task in ("FileAttachment.Expire", "FileStatistics.Expire", "Attachment.Purge"):
    assert task in machine
