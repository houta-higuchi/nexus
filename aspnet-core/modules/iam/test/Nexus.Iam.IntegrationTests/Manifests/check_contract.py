"""Run with uv run --with openapi-spec-validator --with openapi-schema-validator --with pyyaml."""
from copy import deepcopy
import json
from pathlib import Path
import re

import yaml
from openapi_schema_validator import OAS30Validator
from openapi_spec_validator import validate


project = Path(__file__).resolve().parents[1]
docs = project.parents[4] / "docs/iam/authorization"
spec = yaml.safe_load((docs / "openapi.yaml").read_text())
validate(spec)
publish = spec["paths"]["/authorization/v1/applications/{application}/modules/{module}/manifest"]
assert [p.get("name") or p["$ref"].split("/")[-1].lower() for p in publish["parameters"]] == ["application", "module"]
put = publish["put"]
assert put["operationId"] == "publishPermissionManifest"


def validator(schema):
    return OAS30Validator({**schema, "components": spec["components"]})


manifest = validator(put["requestBody"]["content"]["application/json"]["schema"])
revision = validator(put["responses"]["200"]["content"]["application/json"]["schema"])
order, result, event = map(json.loads, re.findall(r"```json\n(.*?)\n```", (docs / "registration.md").read_text(), re.S))
manifest.validate(order)
revision.validate(result)
validator(spec["components"]["schemas"]["PermissionChanged"]).validate(event)
product = json.loads((project / "TestData/product-manifest.json").read_text())
manifest.validate(product)
for key in ("purpose", "resource", "action", "fieldCeiling"):
    invalid = deepcopy(product)
    del invalid["apis"][0]["uses"][0][key]
    assert not manifest.is_valid(invalid)
for key in ("enabled", "operation", "uses", "subjects", "routes"):
    invalid = deepcopy(product)
    del invalid["apis"][0][key]
    assert not manifest.is_valid(invalid)
for key in ("code", "type", "classification"):
    invalid = deepcopy(product)
    del invalid["resources"][0]["fields"][0][key]
    assert not manifest.is_valid(invalid)
assert not manifest.is_valid(dict(product, module="other"))
assert not revision.is_valid({"moduleVersion": "1.0.0"})
print("Manifest, Revision and PermissionChanged examples and negative contract cases passed")

evaluate = spec["paths"]["/authorization/v1/decisions"]["post"]
assert evaluate["operationId"] == "evaluatePermission"
request = validator(evaluate["requestBody"]["content"]["application/json"]["schema"])
decision = validator(evaluate["responses"]["200"]["content"]["application/json"]["schema"])
vectors = json.loads((docs / "policy-vectors.json").read_text())
assert order == vectors["manifest"]
assert [vectors["request"], vectors["decision"]] == list(map(json.loads, re.findall(
    r"```json\n(.*?)\n```", (docs / "integration.md").read_text(), re.S)))
assert order["variables"] == ["currentUser", "assignment"]
for example in vectors["comparisons"]:
    validator(spec["components"]["schemas"]["Condition"]).validate(example["condition"])
    for binding in example.get("bindings", {}).values():
        validator(spec["components"]["schemas"]["Value"]).validate(binding)
request.validate(vectors["request"])
decision.validate(vectors["decision"])
assert not manifest.is_valid(dict(order, variables=["currentUser", "currentUser"]))
invalid = deepcopy(order)
invalid["resources"][0]["relations"] = [""]
assert not manifest.is_valid(invalid)
assert not request.is_valid(dict(vectors["request"], capabilities=["and", "and"]))
for path, value in [
    (["plans", 0, "bindings", "plant", "values"], [1]),
    (["plans", 0, "bindings", "me", "type"], "int"),
    (["plans", 0, "branches", 0, "condition", "children"], []),
    (["plans", 0, "mandatory"], {"type": "relation"}),
    (["plans", 0, "mandatory"], {"type": "comparison", "field": "owner", "operator": "sql"}),
]:
    invalid = deepcopy(vectors["decision"])
    target = invalid
    for key in path[:-1]:
        target = target[key]
    target[path[-1]] = value
    assert not decision.is_valid(invalid), path


def required_capabilities(plan):
    required = set()
    pending = [plan["mandatory"]]
    for branch in plan["branches"]:
        pending.append(branch["condition"])
        for field in branch["fields"].values():
            if field["read"] == "masked":
                required.add("mask:" + field["mask"])
    while pending:
        node = pending.pop()
        kind = node["type"]
        if kind == "relation":
            required.add("relation:" + node["name"])
        elif kind not in ("all", "none"):
            required.add(kind)
            pending.extend(node.get("children", []))
    return required



required = required_capabilities(vectors["decision"]["plans"][0])
assert required <= set(vectors["request"]["capabilities"])
for case in vectors["rejections"]:
    if case["path"] == ["request", "capabilities"]:
        assert not required <= set(case["value"])
print("DecisionRequest, Decision, variable, relation and capability contract cases passed")

# Separate capabilities and exact parameter sets for the two isolated delegations.
scopes = yaml.safe_load((docs / "assistant-scopes.yaml").read_text())
validate(scopes)
for name in ["ai/assistant/attachment", "ai/assistant/statistics", "file/authorization/file-attachment",
             "file/authorization/file-statistics"]:
    manifest.validate(json.loads((docs.parents[1] / (name + ".json")).read_text()))
identifier = "b2b94b60-5c92-48cb-b386-b915dd274983"
second = "2884b593-4797-427b-899f-24189701124c"
for group, call in [
    ("Attachment", dict(callId=identifier, purpose="upload", requestId=second, fileName="sample.txt",
                        length=1048576, sha256="0" * 64)),
    ("Statistics", dict(callId=identifier, purpose="statistics", requestId=second, scopeId="controlled",
                        sourceRevision="r1", directoryIds=[identifier, second], ruleId="synthetic-temperature-v1")),
]:
    schema = OAS30Validator({**scopes["components"]["schemas"][group + "Call"], "components": scopes["components"]})
    schema.validate(call)
    assert not schema.is_valid(dict(call, actorId=identifier))
    assert not schema.is_valid(dict(call, taskId=identifier))
    if group == "Attachment":
        assert not schema.is_valid(dict(call, length=1048577))
    else:
        assert not schema.is_valid(dict(call, directoryIds=[identifier, identifier]))
print("Assistant scope manifests, IAM contract, and strict upload and statistics calls passed")
