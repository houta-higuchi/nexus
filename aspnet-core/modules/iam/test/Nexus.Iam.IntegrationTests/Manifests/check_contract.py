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
