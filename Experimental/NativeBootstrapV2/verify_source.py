"""Read-only source-fork inventory check; never builds or starts a process."""
from pathlib import Path
import difflib
import hashlib
import json

base = Path(__file__).resolve().parent
repo = base.parents[1]
manifest = json.loads((base / "Backend/source-origins.json").read_bytes())
assert manifest["format"] == "siemens-bootstrap-v2-source-fork-v2"
assert manifest["hashEncoding"] == "UTF-8 with CRLF normalized to LF"
for entry in manifest["files"]:
    original = (repo / entry["source"]).read_bytes()
    staged = (base / "Backend" / entry["copy"]).read_bytes()
    assert hashlib.sha256(original.replace(b"\r\n", b"\n")).hexdigest() == entry["sourceSha256"], entry["source"]
    assert hashlib.sha256(staged.replace(b"\r\n", b"\n")).hexdigest() == entry["copySha256"], entry["copy"]
    print("".join(difflib.unified_diff(original.decode("utf-8").replace("\r\n", "\n").splitlines(True), staged.decode("utf-8").splitlines(True), fromfile=entry["source"], tofile=entry["copy"])))
print(json.dumps({"state": "source-fork-inventory-verified", "files": len(manifest["files"]), "processesStarted": 0}))
