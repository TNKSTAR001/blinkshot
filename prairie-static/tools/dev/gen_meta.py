#!/usr/bin/env python3
"""Writes the .meta file Unity expects next to every asset, with the import settings this game needs.

    python3 tools/dev/gen_meta.py            create what is missing, update what this script wrote earlier
    python3 tools/dev/gen_meta.py --check    change nothing; exit 1 if something would change
    python3 tools/dev/gen_meta.py --prune    also remove metas of this script whose asset is gone

A new GUID is the MD5 of the asset's path, so two people who add the same file get the same one. An existing GUID is never changed. meta_hashes.txt records what
this script wrote; a meta that no longer matches its record was edited by hand or by Unity and is left alone for good. Shaders are found by name while the game runs,
which a build cannot see, so the list in GraphicsSettings.asset is kept complete here too."""
import argparse
import fnmatch
import hashlib
import json
import os
import re
import struct
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), 'verify'))
from unityref import ASSETS, PROJECT, ignored, walk  # noqa: E402

SALT = 'prairie-static/'
RECORD = os.path.join(HERE, 'meta_hashes.txt')
GAME = 'Assets/PrairieStatic/'
GRAPHICS = os.path.join(PROJECT, 'ProjectSettings', 'GraphicsSettings.asset')
with open(os.path.join(HERE, 'import_rules.json'), encoding='utf-8') as f:
    RULES = json.load(f)

ASTC_4x4, ASTC_6x6 = 48, 50
LARGEST_TEXTURE = 4096
STREAM_ABOVE, UNPACK_BELOW = 30.0, 6.0  # seconds
SOUND_QUALITY = 0.7  # of Vorbis; the sources have been compressed once already
TAIL = '  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
SIMPLE = '  externalObjects: {}\n' + TAIL


def guid_for(path):
    """path is relative to the project folder and uses forward slashes."""
    return hashlib.md5((SALT + path).encode('utf-8')).hexdigest()


def matches(name, patterns):
    return any(fnmatch.fnmatch(name, p) for p in patterns)


# --- what a file says about itself

def image_size(path):
    with open(path, 'rb') as f:
        head = f.read(32)
        if head[:8] == b'\x89PNG\r\n\x1a\n':
            return struct.unpack('>II', head[16:24])
        if head[:2] != b'\xff\xd8':
            raise ValueError('neither PNG nor JPEG')
        f.seek(2)
        while True:
            marker = f.read(4)
            if len(marker) < 4:
                raise ValueError('JPEG without a frame header')
            kind, length = marker[1], struct.unpack('>H', marker[2:])[0]
            if 0xC0 <= kind <= 0xCF and kind not in (0xC4, 0xC8, 0xCC):
                height, width = struct.unpack('>xHH', f.read(5))
                return width, height
            f.seek(length - 2, 1)


def sound_length(path):
    """Seconds."""
    with open(path, 'rb') as f:
        data = f.read()
    if data[:4] == b'OggS':
        at = data.find(b'\x01vorbis')
        rate = struct.unpack('<I', data[at + 12:at + 16])[0] if at > 0 else 48000  # Opus always counts at 48 kHz
        return struct.unpack('<q', data[data.rfind(b'OggS') + 6:][:8])[0] / rate
    if data[:4] == b'RIFF':
        at, rate = 12, 0
        while at + 8 <= len(data):
            kind, size = data[at:at + 4], struct.unpack('<I', data[at + 4:at + 8])[0]
            if kind == b'fmt ':
                rate = struct.unpack('<I', data[at + 16:at + 20])[0]
            if kind == b'data':
                return size / rate
            at += 8 + size + (size & 1)
    raise ValueError('neither Ogg nor WAV')


def font_name(path):
    """The full name in the file, which Unity shows and matches."""
    with open(path, 'rb') as f:
        data = f.read()
    for i in range(struct.unpack('>H', data[4:6])[0]):
        tag, _, offset, _ = struct.unpack('>4sIII', data[12 + 16 * i:28 + 16 * i])
        if tag == b'name':
            break
    else:
        raise ValueError('no name table')
    count, strings = struct.unpack('>HH', data[offset + 2:offset + 6])
    names = {}
    for i in range(count):
        platform, _, _, kind, length, start = struct.unpack('>6H', data[offset + 6 + 12 * i:offset + 18 + 12 * i])
        if platform == 3:
            names[kind] = data[offset + strings + start:][:length].decode('utf-16-be')
    return names.get(4) or names[1]


# --- importer blocks, in the layout this editor writes itself

def texture(path, name):
    rules = RULES['textures']
    width, height = image_size(os.path.join(PROJECT, path))
    size = 32
    while size < min(max(width, height), LARGEST_TEXTURE):
        size *= 2
    sprite = path.startswith(GAME + 'Resources/Ui/')
    colour = sprite or name.endswith(('_a', '_e'))  # everything else is data; the preview runner (AssetLibrary.IsSrgbName) goes by the same endings
    fine = sprite or matches(name, rules['fine'])
    aniso = 4 if matches(name, rules['ground']) else 1
    v = {
        'mips': int(not sprite), 'srgb': int(colour), 'readable': int(matches(name, rules['readable'])), 'size': size, 'aniso': aniso, 'wrap': int(sprite), 'mode': int(sprite),
        'mesh': 0 if sprite else 1, 'transparent': int(sprite), 'type': 8 if sprite else 0}
    block = '''TextureImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: %(mips)d
    sRGBTexture: %(srgb)d
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: %(readable)d
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: %(aniso)d
    mipBias: 0
    wrapU: %(wrap)d
    wrapV: %(wrap)d
    wrapW: %(wrap)d
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: %(mode)d
  spriteExtrude: 1
  spriteMeshType: %(mesh)d
  alignment: 0
  spritePivot: {x: 0.5, y: 0.5}
  spritePixelsToUnits: 100
  spriteBorder: {x: 0, y: 0, z: 0, w: 0}
  spriteGenerateFallbackPhysicsShape: 0
  alphaUsage: 1
  alphaIsTransparency: %(transparent)d
  spriteTessellationDetail: -1
  textureType: %(type)d
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 1
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
''' % v
    for target, override, form in (('DefaultTexturePlatform', 0, -1), ('Android', 1, ASTC_4x4 if fine else ASTC_6x6)):
        block += '''  - serializedVersion: 4
    buildTarget: %s
    maxTextureSize: %d
    resizeAlgorithm: 0
    textureFormat: %d
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: %d
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
''' % (target, size, form, override)
    return block + '''  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData: 
    physicsShape: []
    bones: []
    spriteID: %s
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
''' % (hashlib.md5((SALT + 'sprite/' + path).encode()).hexdigest() if sprite else '') + TAIL


def audio(path, name):
    seconds = sound_length(os.path.join(PROJECT, path))
    load = 2 if seconds > STREAM_ABOVE else 0 if seconds < UNPACK_BELOW else 1  # streaming, decompressed when loaded, compressed in memory
    return '''AudioImporter:
  externalObjects: {}
  serializedVersion: 7
  defaultSettings:
    serializedVersion: 2
    loadType: %d
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 1
    quality: %s
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: %d
  normalize: 0
  loadInBackground: %d
  ambisonic: 0
  3D: 1
''' % (load, SOUND_QUALITY, matches(name, RULES['audio']['mono']), load != 0) + TAIL


def typeface(path, name):
    shown = font_name(os.path.join(PROJECT, path))
    return '''TrueTypeFontImporter:
  externalObjects: {}
  serializedVersion: 4
  fontSize: 16
  forceTextureCase: -2
  characterSpacing: 0
  characterPadding: 1
  includeFontData: 1
  fontName: %s
  fontNames:
  - %s
  fallbackFontReferences: []
  customCharacters: 
  fontRenderingMode: 0
  ascentCalculationMode: 1
  useLegacyBoundsCalculation: 0
  shouldRoundAdvanceValue: 1
''' % (shown, shown) + TAIL


def script(path, name):
    return '''MonoImporter:
  externalObjects: {}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: %d
  icon: {instanceID: 0}
''' % RULES['executionOrder'].get(path[len(GAME):], 0) + TAIL


def simple(importer, extra=''):
    return lambda path, name: importer + ':\n  externalObjects: {}\n' + extra + TAIL


IMPORTERS = {
    '.cs': script, '.png': texture, '.jpg': texture, '.jpeg': texture, '.ogg': audio, '.wav': audio, '.ttf': typeface, '.otf': typeface,
    '.shader': simple('ShaderImporter', '  defaultTextures: []\n  nonModifiableTextures: []\n'), '.hlsl': simple('ShaderIncludeImporter'), '.cginc': simple('ShaderIncludeImporter'),
    '.asmdef': simple('AssemblyDefinitionImporter'), '.asmref': simple('AssemblyDefinitionReferenceImporter'), '.unity': simple('DefaultImporter'), '.asset': simple('NativeFormatImporter', '  mainObjectFileID: 11400000\n'),
    '.mat': simple('NativeFormatImporter', '  mainObjectFileID: 2100000\n'),
    **{e: simple('TextScriptImporter') for e in ('.json', '.bytes', '.txt', '.xml', '.csv', '.md', '.html')}}


def meta_for(path, folder, guid):
    head = 'fileFormatVersion: 2\nguid: ' + guid + '\n'
    if folder:
        return head + 'folderAsset: yes\nDefaultImporter:\n' + SIMPLE
    name, ending = os.path.splitext(os.path.basename(path))
    return head + IMPORTERS.get(ending.lower(), simple('DefaultImporter'))(path, name)


def digest(text):
    return hashlib.sha1(text.encode('utf-8')).hexdigest()


def read(path):
    with open(path, encoding='utf-8', newline='') as f:
        return f.read()


def write(path, text):
    with open(path + '.part', 'w', encoding='utf-8', newline='') as f:
        f.write(text)
    os.replace(path + '.part', path)


def guid_in(text):
    found = re.search(r'^guid: ([0-9a-f]{32})\s*$', text, re.M)
    return found.group(1) if found else None


def include_shaders(guids, check):
    """Returns the shaders that were not on Unity's list of always included ones, and puts them there."""
    text = read(GRAPHICS)
    listed = re.search(r'(  m_AlwaysIncludedShaders:\n)((?:  - .*\n)*)', text)
    built_in = [l for l in listed.group(2).splitlines(True) if 'guid: 0000000000000000f000000000000000' in l]
    ours = ['  - {fileID: 4800000, guid: %s, type: 3}\n' % guids[p] for p in sorted(guids) if p.endswith('.shader') and p.startswith(GAME + 'Shaders/')]
    new = text[:listed.start()] + listed.group(1) + ''.join(built_in + ours) + text[listed.end():]
    if new != text and not check:
        write(GRAPHICS, new)
    return new != text


def main(arguments=None):
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--check', action='store_true')
    p.add_argument('--prune', action='store_true')
    a = p.parse_args(arguments)
    record = dict(reversed(line.split('  ', 1)) for line in read(RECORD).splitlines()) if os.path.exists(RECORD) else {}
    keep, guids, owners, new, updated, by_hand, problems = {}, {}, {}, [], [], [], []
    for full, folder in walk(ASSETS):
        path = os.path.relpath(full, PROJECT).replace(os.sep, '/')
        meta = full + '.meta'
        text = read(meta) if os.path.exists(meta) else None
        guid = guid_in(text) if text else guid_for(path)
        if guid is None:
            problems.append(path + '.meta has no GUID')
            continue
        if owners.setdefault(guid, path) != path:
            problems.append('%s has the same GUID as %s. Delete the meta of the copy and run this again.' % (path, owners[guid]))
            continue
        guids[path] = guid
        if text is not None and record.get(path) != digest(text):
            by_hand.append(path)
            continue
        try:
            wanted = meta_for(path, folder, guid)
        except (ValueError, struct.error, IndexError, KeyError, ZeroDivisionError) as e:
            problems.append('%s cannot be read: %s' % (path, e))
            continue
        if text != wanted:
            (new if text is None else updated).append(path)
            if not a.check:
                write(meta, wanted)
        keep[path] = digest(wanted)

    orphans = []
    for folder, folders, files in os.walk(ASSETS):
        folders[:] = [d for d in folders if not ignored(d)]
        for name in files:
            if name.endswith('.meta') and not ignored(name):
                path = os.path.relpath(os.path.join(folder, name[:-5]), PROJECT).replace(os.sep, '/')
                if path not in guids:
                    orphans.append(path)
    for path in sorted(orphans):
        meta = os.path.join(PROJECT, path + '.meta')
        mine = record.get(path) == digest(read(meta))
        if mine and a.prune and not a.check:
            os.remove(meta)
        else:
            problems.append('%s.meta belongs to nothing%s' % (path, '; --prune removes it' if mine else ''))
            if mine:
                keep[path] = record[path]

    shaders = include_shaders(guids, a.check)
    lines = ''.join('%s  %s\n' % (keep[k], k) for k in sorted(keep))
    if not a.check and (not os.path.exists(RECORD) or read(RECORD) != lines):
        write(RECORD, lines)
    for word, paths in (('new', new), ('updated', updated)):
        for path in paths[:12]:
            print('  %s %s' % (word, path))
        if len(paths) > 12:
            print('  ... and %d more %s' % (len(paths) - 12, word))
    print('Metas: %d assets, %d new, %d updated, %d left as edited%s%s' % (len(guids), len(new), len(updated), len(by_hand), ', shader list updated' if shaders else '', ' (nothing written)' if a.check else ''))
    for text in problems:
        print('  problem: ' + text)
    return 1 if problems or a.check and (new or updated or shaders) else 0


if __name__ == '__main__':
    sys.exit(main())
