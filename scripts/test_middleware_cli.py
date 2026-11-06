"""Check the installed CLI contract using a saved, sanitized classic export."""

import argparse
import ctypes
from ctypes import wintypes
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile


EXPORT = '''<?xml version="1.0" encoding="utf-16"?>
<Document><Engineering version="V15.1"/>
<Hmi.TextGraphicList.TextList ID="0"><AttributeList><Name>Machine Status</Name></AttributeList>
<ObjectList><Hmi.TextGraphicList.TextListEntry ID="1">
<AttributeList><DefaultEntry>false</DefaultEntry><EntryType>SingleValue</EntryType><From>1</From><To>1</To></AttributeList>
<ObjectList><MultilingualText ID="2" CompositionName="Text"><ObjectList>
<MultilingualTextItem ID="3"><AttributeList><Culture>en-US</Culture><Text><body><p>Ready</p></body></Text></AttributeList></MultilingualTextItem>
<MultilingualTextItem ID="4"><AttributeList><Culture>es-MX</Culture><Text><body><p>Máquina lista</p></body></Text></AttributeList></MultilingualTextItem>
</ObjectList></MultilingualText></ObjectList>
</Hmi.TextGraphicList.TextListEntry></ObjectList></Hmi.TextGraphicList.TextList>
</Document>'''


def invoke(cli, *args, expected=0):
    run = subprocess.run([str(cli), *args], capture_output=True, encoding="utf-8", timeout=50, check=False)
    assert run.returncode == expected, (run.returncode, run.stdout, run.stderr)
    return json.loads(run.stdout), run.stderr


def test(cli, directory):
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateMutexW.argtypes = [wintypes.LPVOID, wintypes.BOOL, wintypes.LPCWSTR]
    kernel.CreateMutexW.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    kernel.WaitForSingleObject.restype = wintypes.DWORD
    kernel.ReleaseMutex.argtypes = [wintypes.HANDLE]
    kernel.CloseHandle.argtypes = [wintypes.HANDLE]
    handle = kernel.CreateMutexW(None, False, r"Local\OpenAIEngineeringMiddleware.Job.v1")
    if not handle:
        raise ctypes.WinError(ctypes.get_last_error())
    export = directory / "Machine Status.xml"
    export.write_bytes(EXPORT.encode("utf-16"))
    try:
        observed = kernel.WaitForSingleObject(handle, 0)
        if observed not in (0, 128):
            raise RuntimeError("The shared slot is in use. Schedule the contention fixture for an idle time.")
        try:
            catalog, _ = invoke(cli, "list")
            assert {item["name"] for item in catalog["operations"]} == {"inspect-export", "preview-translation", "write-translation-copy", "plan-native-copy"}
            result, _ = invoke(cli, "inspect-export", "--input", str(export), "--offset", "1", "--limit", "1")
            other = directory / "Independent.xml"
            other.write_bytes(export.read_bytes())
            independent, _ = invoke(cli, "inspect-export", "--input", str(other))
            assert independent["input"]["path"] == str(other)
        finally:
            assert kernel.ReleaseMutex(handle)
        source_hash = hashlib.sha256(export.read_bytes()).hexdigest()
        assert result["input"]["sha256"] == source_hash
        assert result["result"]["name"] == "Machine Status"
        assert result["result"]["rows"] == [{"entry": "1", "culture": "es-MX", "text": "Máquina lista"}]
        assert result["ownedChildren"] == 0 and not result["nativeOperationsPerformed"]
        bad = directory / "malformed.xml"
        bad.write_text('<!DOCTYPE Document [<!ENTITY probe "blocked">]><Document>&probe;</Document>', encoding="utf-8")
        failed, stderr = invoke(cli, "inspect-export", "--input", str(bad), expected=65)
        assert failed["error"] == "invalid_export" and stderr
        edits = directory / "edits.json"
        edits.write_text(json.dumps([{"entry": "1", "culture": "en-US", "expectedText": "Ready", "newText": "Ready\r\nfor review"}]), encoding="utf-8-sig")
        args = ["--input", str(export), "--expected-sha256", source_hash, "--edits", str(edits)]
        preview, _ = invoke(cli, "preview-translation", *args)
        copy = directory / "Review.xml"
        wrong = ["--expected-candidate-sha256", "0" * 64, "--output", str(copy)]
        invoke(cli, "write-translation-copy", *args, *wrong, expected=65)
        assert not copy.exists()
        publish = ["--expected-candidate-sha256", preview["candidate"]["sha256"], "--output", str(copy)]
        written, _ = invoke(cli, "write-translation-copy", *args, *publish)
        invoke(cli, "write-translation-copy", *args, *publish, expected=65)
        copied, _ = invoke(cli, "inspect-export", "--input", str(copy))
        assert written["output"]["readbackVerified"] and copied["input"]["sha256"] == preview["candidate"]["sha256"]
        assert copied["result"]["rows"] == [
            {"entry": "1", "culture": "en-US", "text": "Ready\r\nfor review"},
            {"entry": "1", "culture": "es-MX", "text": "Máquina lista"},
        ]
        assert hashlib.sha256(export.read_bytes()).hexdigest() == source_hash
        assert not list(directory.glob(".siemens-translation-*.tmp"))
        return {"independentReadsWhileOldMutexHeld": 2, "export": result, "invalidExport": failed, "write": written}
    finally:
        kernel.CloseHandle(handle)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("cli", type=lambda value: Path(value).resolve(strict=True))
    parser.add_argument("--fixture-dir", type=Path, help="Retain fixtures under a fresh directory")
    arguments = parser.parse_args()
    if arguments.fixture_dir:
        directory = arguments.fixture_dir.resolve()
        directory.mkdir(parents=True)
        report = test(arguments.cli, directory)
    else:
        with tempfile.TemporaryDirectory(prefix="siemens-middleware-smoke-") as folder:
            report = test(arguments.cli, Path(folder))
    print(json.dumps(report, indent=2))
