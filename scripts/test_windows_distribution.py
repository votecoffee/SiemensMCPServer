"""Verify a built Windows ZIP, its CLI demo, and isolated desktop installation."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import zipfile


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def run(arguments, expected=0):
    result = subprocess.run(list(map(str, arguments)), capture_output=True, timeout=90)
    if result.returncode != expected:
        raise AssertionError((arguments, result.returncode, result.stdout.decode(errors='replace'), result.stderr.decode(errors='replace')))
    return result.stdout.decode('utf-8-sig')


def verify(release, work):
    release, work = release.resolve(strict=True), work.resolve()
    work.mkdir(parents=True, exist_ok=False)
    package = release / 'package'
    manifest = json.loads((package / 'distribution.json').read_text(encoding='utf-8'))
    with zipfile.ZipFile(release / 'SiemensMCPServer-Windows-x64.zip') as archive:
        expected = {entry['path'] for entry in manifest['files']} | {'distribution.json'}
        assert set(archive.namelist()) == expected
        assert not any('Siemens.Engineering' in name for name in archive.namelist())
        for entry in manifest['files']:
            data = archive.read(entry['path'])
            assert len(data) == entry['bytes'] and hashlib.sha256(data).hexdigest() == entry['sha256']
    for line in (release / 'SHA256SUMS.txt').read_text(encoding='utf-8').splitlines():
        digest, name = line.split('  ', 1)
        assert sha(release / name) == digest
    cli = package / 'SiemensMCPServer.Cli.exe'
    assert sha(cli) == sha(release / 'SiemensMCPServer.Cli-win-x64.exe')
    run(['powershell.exe', '-NoProfile', '-File', package / 'examples/RunDemo.ps1', '-Cli', cli, '-OutputDirectory', work / 'demo'])
    verify_receipt = json.loads((work / 'demo/verify.json').read_text(encoding='utf-8'))
    assert verify_receipt['nativeOperationsPerformed'] is False
    install = package / 'build/Install-PortableDesktop.ps1'
    root = work / 'desktop-install'
    programs = work / 'start-menu'
    for profile in manifest['desktopProfiles']:
        run(['powershell.exe', '-NoProfile', '-File', install, '-TiaPortalVersion', profile, '-InstallRoot', root, '-ProgramsDirectory', programs])
        selection = json.loads((root / 'active.json').read_text(encoding='utf-8'))
        assert selection['engineeringVersion'] == profile
        assert not selection['codexSettingsChanged'] and not selection['nativeProjectChanged']
        assert Path(selection['startMenuShortcut']).is_file()
        check = json.loads(run(['powershell.exe', '-NoProfile', '-File', package / 'build/Start-Desktop.ps1', '-InstallRoot', root, '-CheckOnly']))
        assert check['state'] == 'ready'
    assert len(list(root.glob('active-previous-*.json'))) == len(manifest['desktopProfiles']) - 1
    # A modified payload must leave the previous selected desktop intact.
    tampered = work / 'tampered-package'
    shutil.copytree(package / 'build', tampered / 'build')
    shutil.copytree(package / 'desktop/V15.1', tampered / 'desktop/V15.1')
    shutil.copyfile(package / 'distribution.json', tampered / 'distribution.json')
    shutil.copyfile(package / 'LICENSE', tampered / 'LICENSE')
    executable = tampered / 'desktop/V15.1/SiemensMCPServer.exe'
    with executable.open('ab') as stream:
        stream.write(b'changed')
    before = (root / 'active.json').read_bytes()
    run(['powershell.exe', '-NoProfile', '-File', tampered / 'build/Install-PortableDesktop.ps1', '-InstallRoot', root, '-NoShortcut'], expected=1)
    assert (root / 'active.json').read_bytes() == before
    result = {'zipFileHashesVerified': len(manifest['files']), 'cliDemoPassed': True,
              'desktopProfilesInstalled': manifest['desktopProfiles'], 'startMenuShortcutsCreated': True,
              'upgradeSelectionRetained': True, 'tamperedPayloadRejected': True,
              'nativeOperationsPerformed': False, 'userInstallationChanged': False}
    (work / 'verification.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--release', required=True, type=Path)
    parser.add_argument('--work-directory', required=True, type=Path)
    args = parser.parse_args()
    print(json.dumps(verify(args.release, args.work_directory), indent=2))
