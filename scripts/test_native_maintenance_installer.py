"""Installer refusal controls using a tiny ZIP containing NO application code."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import zipfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--scratch', type=Path, required=True)
    parser.add_argument('--report', type=Path, required=True)
    args = parser.parse_args()
    scratch = args.scratch.resolve()
    scratch.mkdir(parents=True, exist_ok=False)
    package = scratch / 'data-only-invalid-package.zip'
    with zipfile.ZipFile(package, 'w') as archive:
        archive.writestr('synthetic-fixture.txt', 'Installer refusal fixture; no executable payload.')
    digest = hashlib.sha256(package.read_bytes()).hexdigest()
    installer = Path(__file__).resolve().parents[1] / 'build/Install-StableNativeMcp.ps1'
    full = dict(candidateZipSha256=digest, metadataPassed=True, pureWorkersPassed=True,
                nativeEditReadback=True, compileSucceeded=True, restoreVerified=True,
                saveReopenVerified=True, disposableTargetsOnly=True, uncertaintyOutstanding=False,
                scope='SYNTHETIC GUARD TEST ONLY; no actual native acceptance')
    cases = [
        ('missing-receipt', None, 'Exact-package native acceptance receipt is required'),
        ('wrong-native-package', {**full, 'candidateZipSha256': '0'*64}, 'Native acceptance is missing'),
        ('failed-native-stage', {**full, 'compileSucceeded': False}, 'Native acceptance is missing'),
        ('unknown-format', {**full, 'format': 'unreviewed-format'}, 'Unknown acceptance receipt format'),
        ('maintenance-without-cas', {'format': 'siemens-native-maintenance-acceptance-v1'}, 'Maintenance adoption requires an exact normal selection preimage'),
    ]
    results = {}
    for name, receipt, expected in cases:
        target = scratch / ('target-' + name)
        cmd = ['powershell.exe', '-NoLogo', '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass',
               '-File', str(installer), '-Package', str(package), '-InstallRoot', str(target), '-NoPause']
        if receipt is not None:
            path = scratch / (name + '.json')
            path.write_bytes((json.dumps(receipt, indent=2)+'\n').encode())
            cmd.extend(['-AcceptanceReceipt', str(path)])
        result = subprocess.run(cmd, capture_output=True, timeout=20, creationflags=subprocess.CREATE_NO_WINDOW)
        (scratch / (name+'-stdout.txt')).write_bytes(result.stdout)
        (scratch / (name+'-stderr.txt')).write_bytes(result.stderr)
        assert result.returncode != 0 and expected in result.stderr.decode('utf-8', errors='replace'), name
        assert not target.exists(), name
        results[name] = 'refused before target creation'
    report = dict(state='installer-refusal-controls-passed', syntheticOnly=True, controls=results,
                  executablePayload=False, nativeStarted=False, mcpStarted=False, targetRootsCreated=0)
    args.report.write_bytes((json.dumps(report, indent=2)+'\n').encode())
    print(json.dumps(report))


if __name__ == '__main__':
    main()
