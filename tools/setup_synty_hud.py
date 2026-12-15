#!/usr/bin/env python3
"""Stage the six Synty INTERFACE Dark Fantasy HUD sprites the interface skin uses (docs/interface.md).

Reads the pack's .unitypackage you downloaded (--from PATH), member by member, and restores only the pinned sprites
with the pack's own .meta files (GUIDs and 9-slice borders preserved), plus the folder .meta files above them (an
existing folder .meta is never overwritten). Every file is checked against its pinned size and SHA-256 for pack
v1.1.2 before anything is written. Paid art: it stays a local, gitignored dependency under Assets/Synty/. Optional:
without it the interface looks as it always has. Standard library only.

Then, in the Editor: Xybrid > Avatar Demo > Build Interface Skin.
"""
import argparse
import hashlib
import os
from pathlib import Path
import re
import sys
import tarfile

ROOT = Path(__file__).resolve().parents[1]
PACK = 'INTERFACE Dark Fantasy HUD v1.1.2 (Unity 2022.3)'
BASE = 'Assets/Synty/InterfaceDarkFantasyHUD'
# guid: (project path, asset bytes, asset SHA-256, meta bytes, meta SHA-256). The pack's own paths: pathname must agree.
SPRITES = {
    'ee3f47478c034d34e9e7a0ca5f34ead4': (BASE + '/Sprites/DarkFantasy/SPR_DarkFantasy_Frame_Box_Medium_12.png', 123603,
                                         '8cab96147c79157e3ae40f9f148953fe598f32065cf83132a706a5efd0fd2d4d', 2995,
                                         '37c8890643478e6dfe001c89928d46229aa85420e49acca8d6174de6eead39ac'),
    '370a88f086f8ad246ac0f19ce2a8a985': (BASE + '/Sprites/DarkFantasy/SPR_DarkFantasy_Frame_Box_Medium_01_Background.png', 15056,
                                         'afddcb062d27360038acc6e2c4643406ac9256d7ab7c2a0944488ea19e56b498', 2995,
                                         '3b4272875f5944d94d179d56f3846a8a5a947cbe505a45e42c10eae18718a118'),
    '6207469e7015a16418db21fe17a8e36c': (BASE + '/Sprites/DarkFantasy/SPR_DarkFantasy_Bar_04_Left.png', 47970,
                                         '31f4b8bc50910453a486b4282906b4783942b0b2287c0dba2ed36afd8909b335', 2991,
                                         '6a23aa0a7a636f15a2a47235d1a4bc5557cddf5fe969c4d1e880cb345864bdec'),
    '7751888142c6447408d59dcb91b84de1': (BASE + '/Sprites/DarkFantasy/SPR_DarkFantasy_Bar_04_Right.png', 45923,
                                         'a488c0ec183b41bae1ff9508f9e3fd16401af34c72a2351d8517f92ee930f3c4', 2991,
                                         '9594095298ac5b14d91bd2b89db58833b1f15a429fdbdaf6d4b2484d9f8534f0'),
    'c24bf1b443ca96a408654d490a0ca470': (BASE + '/Sprites/DarkFantasy/SPR_DarkFantasy_Bar_13.png', 72076,
                                         '241e028e308685dec81163a84d3afd25ce8fb67deae4a8985b1c0b22490d8df8', 2991,
                                         'bb19e303f9b5992884830fff2dcaaf43d0a91127043ee2506eb91c1e695a30ef'),
    '3e9868aea2f61fd46b849fdc67986099': (BASE + '/Sprites/HUD/SPR_HUD_DarkFantasy_Bar_Parchment_01.png', 1982,
                                         '3dd3869ff414ac9e42e629ac839a8d1934323edc34b7bc5719ee24fddc433bed', 2992,
                                         'c9dbfcf92370c24d25c42a5657f144b7af76a13ec89c325c566c37a274c7a299'),
}
# guid: (folder, meta bytes, meta SHA-256)
FOLDERS = {
    '0ecb2709218d0174c8784ad9bba882c9': (BASE, 172, '26b02f127e922e07a6d67e572fc716e1200866779a14f42076bd57153ceb3225'),
    '3f5971134d0c67c4f978c6e0f8f30df6': (BASE + '/Sprites', 172, '27bffc88a492a8886d2abec0ba8d3a935d9e2f786b6c4ea7443519ee87f27c47'),
    '08f7e68c8eeb2ea408ac98dc6d3c8a1f': (BASE + '/Sprites/DarkFantasy', 172, '8f770c0479edac0fd0d0bbf4b4b9492d8ae4f3c16dfcd1453671d61ccd0237de'),
    '4cc5aa85f624ce54c928fed7c10a7813': (BASE + '/Sprites/HUD', 172, '1f58ff89b2246e759ef900772f26450836a46611081cb1471616401d8cb0c6d5'),
}
MEMBER = re.compile(r'^([0-9a-f]{32})/(asset|asset\.meta|pathname)$')
MAX_PATHNAME = 1024


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def file_sha(path):
    digest = hashlib.sha256()
    with path.open('rb') as f:
        for block in iter(lambda: f.read(1 << 16), b''):
            digest.update(block)
    return digest.hexdigest()


def meta_guid(path):
    """The guid a .meta file declares, or None. Unity may rewrite a sprite's .meta on import, so only its guid is
    compared once staged."""
    try:
        for line in path.read_text(errors='replace').splitlines()[:4]:
            if line.startswith('guid: '):
                return line[6:].strip()
    except OSError:
        pass
    return None


def staged(root):
    """The sprites not yet staged as pinned (missing, different bytes, or a .meta with another guid)."""
    missing = []
    for guid, (relative, size, digest, _, _) in SPRITES.items():
        path = root / relative
        if not path.is_file() or path.stat().st_size != size or file_sha(path) != digest or meta_guid(Path(str(path) + '.meta')) != guid:
            missing.append(relative)
    return missing


def wanted():
    """Every (guid, member) the archive must supply, with its exact size where known."""
    members = {}
    for guid, (_, size, _, meta_size, _) in SPRITES.items():
        members[(guid, 'asset')] = size
        members[(guid, 'asset.meta')] = meta_size
        members[(guid, 'pathname')] = None
    for guid, (_, meta_size, _) in FOLDERS.items():
        members[(guid, 'asset.meta')] = meta_size
        members[(guid, 'pathname')] = None
    return members


def read_pack(archive):
    """Reads only the pinned members, checking names, types and sizes before reading and hashes after. The archive is
    untrusted input: nothing is extracted by its own names, and destinations come from this script's tables."""
    need = wanted()
    found = {}
    try:
        with tarfile.open(archive, 'r|gz') as pack:
            for member in pack:
                match = MEMBER.match(member.name)
                if not match:
                    continue
                key = (match.group(1), match.group(2))
                if key not in need or key in found:
                    continue
                if not member.isreg():
                    raise SystemExit(f'{member.name} in the pack is not a regular file')
                expected = need[key]
                if expected is None and member.size > MAX_PATHNAME or expected is not None and member.size != expected:
                    raise SystemExit(f'{member.name} in the pack is {member.size:,} bytes, expected {expected if expected is not None else "a short path"}')
                handle = pack.extractfile(member)
                data = handle.read(member.size + 1) if handle else b''
                if len(data) != member.size:
                    raise SystemExit(f'{member.name} in the pack could not be read in full')
                found[key] = data
                if len(found) == len(need):
                    break
    except (tarfile.TarError, OSError, EOFError) as error:
        raise SystemExit(f'{archive} is not a readable .unitypackage: {error}')
    absent = sorted(f'{g}/{m}' for g, m in need if (g, m) not in found)
    if absent:
        raise SystemExit(f'{archive} is not {PACK}: missing ' + ', '.join(absent[:4]) + (' ...' if len(absent) > 4 else ''))
    for guid, (relative, _, digest, _, meta_digest) in SPRITES.items():
        check(found, guid, relative)
        if sha256(found[(guid, 'asset')]) != digest:
            raise SystemExit(f'{relative} in the pack has SHA-256 {sha256(found[(guid, "asset")])}, expected {digest} ({PACK})')
        if sha256(found[(guid, 'asset.meta')]) != meta_digest:
            raise SystemExit(f'{relative}.meta in the pack differs from {PACK}')
    for guid, (relative, _, meta_digest) in FOLDERS.items():
        check(found, guid, relative)
        if sha256(found[(guid, 'asset.meta')]) != meta_digest:
            raise SystemExit(f'{relative}.meta in the pack differs from {PACK}')
    return found


def check(found, guid, relative):
    lines = found[(guid, 'pathname')].decode('utf-8', 'replace').splitlines()
    named = lines[0].strip() if lines else ''
    if named != relative:
        raise SystemExit(f'{guid} in the pack is named {named!r}, expected {relative!r}')


def write(path, data):
    """Through a .partial file and os.replace, so Unity never sees half a file."""
    path.parent.mkdir(parents=True, exist_ok=True)
    partial = path.with_name(path.name + '.partial')
    try:
        partial.write_bytes(data)
        os.replace(partial, path)
    finally:
        if partial.exists():
            partial.unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--from', dest='source', type=Path,
                        help='The pack you downloaded: INTERFACE_Dark_Fantasy_HUD_Unity_2022_3_v1_1_2.unitypackage.')
    parser.add_argument('--dry-run', action='store_true', help='Read and verify the pinned files, print the plan, write nothing.')
    parser.add_argument('--project-root', type=Path, default=ROOT, help='Unity project to stage into (default: this checkout).')
    args = parser.parse_args()

    root = args.project_root.resolve()
    missing = staged(root)
    if not missing:
        print(f'Already staged: {len(SPRITES)} sprites from {PACK} under {BASE}/Sprites.')
        print('Next (if not done yet): Xybrid > Avatar Demo > Build Interface Skin in the Editor.')
        return
    if args.source is None:
        parser.error(f'{len(missing)} of {len(SPRITES)} sprites are not staged; pass --from <the {PACK} .unitypackage>')
    archive = args.source.expanduser().resolve()
    if not archive.is_file():
        parser.error(f'--from {archive} is not a file')

    print(f'Reading {archive.name} ({PACK})...')
    found = read_pack(archive)
    total = sum(size for _, size, _, _, _ in SPRITES.values())
    print(f'Verified {len(SPRITES)} sprites ({total:,} bytes) and their .meta files against {PACK}.')
    plan = []
    for guid, (relative, _, _) in FOLDERS.items():
        meta = root / (relative + '.meta')
        if meta.exists():
            print(f'  keep   {relative}.meta (exists)')
        else:
            plan.append((meta, found[(guid, 'asset.meta')]))
            print(f'  folder {relative}.meta (guid {guid})')
    for guid, (relative, size, _, _, _) in SPRITES.items():
        print(f'  sprite {relative} ({size:,} bytes, guid {guid})')
        # The .meta first: a sprite never appears without its guid and borders.
        plan.append((root / (relative + '.meta'), found[(guid, 'asset.meta')]))
        plan.append((root / relative, found[(guid, 'asset')]))
    if args.dry_run:
        print(f'Dry run: would write {len(plan)} files under {root / BASE}. Nothing written.')
        return
    for path, data in plan:
        write(path, data)
    left = staged(root)
    if left:
        raise SystemExit('Staging did not verify: ' + ', '.join(left))
    print(f'Staged {len(SPRITES)} sprites under {BASE}/Sprites (gitignored, like the other Synty packs).')
    print('Next: in the Editor, Xybrid > Avatar Demo > Build Interface Skin.')


if __name__ == '__main__':
    sys.exit(main())
