import json
import sys
from pathlib import Path
from xml.etree.ElementTree import ParseError

from projects import InventoryError, inventory
from topology import installation, read_environment

root = Path(__file__).resolve().parent.parent
try:
    plan = inventory(root)
    plan.update(installation(read_environment(root)))
except InventoryError as error:
    sys.exit(f"计划校验失败，{error}")
except (OSError, ParseError, ValueError, RecursionError):
    sys.exit("计划校验失败，请检查工程文件和配置格式")
print(json.dumps(plan, ensure_ascii=False, sort_keys=True, indent=2))
