#!/usr/bin/env python3
"""Checks the promises of gen_meta.py on a small project in a temporary folder:  python3 tools/dev/test_gen_meta.py"""
import contextlib
import io
import os
import struct
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gen_meta  # noqa: E402

GAME = 'Assets/PrairieStatic/'
GRAPHICS = 'GraphicsSettings:\n  m_AlwaysIncludedShaders:\n  - {fileID: 10770, guid: 0000000000000000f000000000000000, type: 0}\n  m_PreloadedShaders: []\n'


def png(width, height):
    return b'\x89PNG\r\n\x1a\n' + struct.pack('>I4sIIBBBBB', 13, b'IHDR', width, height, 8, 2, 0, 0, 0)


def jpeg(width, height):
    return b'\xff\xd8\xff\xe0' + struct.pack('>H', 4) + b'\0\0\xff\xc0' + struct.pack('>HBHHB', 17, 8, height, width, 3) + b'\0' * 9


def ogg(seconds, rate=48000):
    return b'OggS\0\2' + b'\0' * 20 + b'\x01vorbis' + struct.pack('<IBI', 0, 1, rate) + b'OggS\0\4' + struct.pack('<q', int(seconds * rate))


class GenMeta(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = folder.name
        for name, value in (('PROJECT', self.root), ('ASSETS', os.path.join(self.root, 'Assets')), ('RECORD', os.path.join(self.root, 'record.txt')), ('GRAPHICS', os.path.join(self.root, 'graphics.asset'))):
            self.addCleanup(setattr, gen_meta, name, getattr(gen_meta, name))
            setattr(gen_meta, name, value)
        self.put('graphics.asset', GRAPHICS)
        self.put(GAME + 'Game/A.cs', 'class A {}')

    def put(self, path, content):
        path = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'wb') as f:
            f.write(content if isinstance(content, bytes) else content.encode())

    def get(self, path):
        with open(os.path.join(self.root, path), encoding='utf-8') as f:
            return f.read()

    def run_it(self, *arguments):
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            code = gen_meta.main(list(arguments))
        return code, said.getvalue()

    def setting(self, path, key):
        return [line.split(':', 1)[1].strip() for line in self.get(GAME + path + '.meta').splitlines() if line.strip().startswith(key + ':')]

    def test_running_again_changes_nothing(self):
        self.assertEqual(self.run_it()[0], 0)
        first = self.get(GAME + 'Game/A.cs.meta')
        self.assertIn('guid: ' + gen_meta.guid_for(GAME + 'Game/A.cs'), first)
        self.assertIn(' 0 new, 0 updated', self.run_it()[1])
        self.assertEqual(self.get(GAME + 'Game/A.cs.meta'), first)

    def test_check_writes_nothing(self):
        self.assertEqual(self.run_it('--check')[0], 1)
        self.assertFalse(os.path.exists(os.path.join(self.root, GAME + 'Game/A.cs.meta')))

    def test_an_edited_meta_is_left_alone(self):
        self.run_it()
        edited = self.get(GAME + 'Game/A.cs.meta').replace('executionOrder: 0', 'executionOrder: 7')
        self.put(GAME + 'Game/A.cs.meta', edited)
        for _ in range(2):
            code, said = self.run_it()
            self.assertEqual((code, self.get(GAME + 'Game/A.cs.meta')), (0, edited))
            self.assertIn('1 left as edited', said)

    def test_a_foreign_meta_is_left_alone(self):
        foreign = 'fileFormatVersion: 2\nguid: 0123456789abcdef0123456789abcdef\n'
        self.put(GAME + 'Game/A.cs.meta', foreign)
        self.run_it()
        self.assertEqual(self.get(GAME + 'Game/A.cs.meta'), foreign)

    def test_new_rules_reach_old_metas_but_keep_the_guid(self):
        self.put(GAME + 'Resources/Textures/ground_x_a.png', png(1024, 1024))
        self.run_it()
        self.addCleanup(gen_meta.RULES['textures'].update, ground=gen_meta.RULES['textures']['ground'])
        self.assertEqual(self.setting('Resources/Textures/ground_x_a.png', 'aniso'), ['4'])
        gen_meta.RULES['textures']['ground'] = []
        self.assertIn('1 updated', self.run_it()[1])
        self.assertEqual(self.setting('Resources/Textures/ground_x_a.png', 'aniso'), ['1'])
        self.assertEqual(self.setting('Resources/Textures/ground_x_a.png', 'guid'), [gen_meta.guid_for(GAME + 'Resources/Textures/ground_x_a.png')])

    def test_two_assets_never_share_a_guid(self):
        self.run_it()
        self.put(GAME + 'Game/B.cs', 'class B {}')
        self.put(GAME + 'Game/B.cs.meta', self.get(GAME + 'Game/A.cs.meta'))
        code, said = self.run_it()
        self.assertEqual(code, 1)
        self.assertIn('same GUID', said)

    def test_metas_without_an_asset_are_reported_and_pruned_only_if_untouched(self):
        self.put(GAME + 'Game/B.cs', 'class B {}')
        self.run_it()
        self.put(GAME + 'Game/B.cs.meta', self.get(GAME + 'Game/B.cs.meta') + '# note\n')
        os.remove(os.path.join(self.root, GAME + 'Game/A.cs'))
        os.remove(os.path.join(self.root, GAME + 'Game/B.cs'))
        self.put(GAME + 'Game/C.cs', 'class C {}')
        self.assertEqual(self.run_it()[0], 1)
        self.run_it('--prune')
        self.assertFalse(os.path.exists(os.path.join(self.root, GAME + 'Game/A.cs.meta')))
        self.assertTrue(os.path.exists(os.path.join(self.root, GAME + 'Game/B.cs.meta')))

    def test_folders_get_metas_unless_empty_or_hidden(self):
        os.makedirs(os.path.join(self.root, GAME, 'Empty/Inside'))
        self.put(GAME + 'Hidden~/x.txt', 'x')
        self.run_it()
        self.assertIn('folderAsset: yes', self.get(GAME + 'Game.meta'))
        self.assertFalse(os.path.exists(os.path.join(self.root, GAME, 'Empty.meta')))
        self.assertFalse(os.path.exists(os.path.join(self.root, GAME, 'Hidden~.meta')))

    def test_textures(self):
        for name, data in (('ground_x_a.png', png(1024, 512)), ('bld_y_n.png', png(2048, 2048)), ('bld_y_m.png', png(600, 300)), ('bld_y_e.jpg', jpeg(512, 256)), ('veh_z_n.png', png(4096, 4096)), ('fx_dust_rlt.png', png(256, 256)), ('../Ui/icon.png', png(96, 96))):
            self.put(os.path.normpath(GAME + 'Resources/Textures/' + name), data)
        self.assertEqual(self.run_it()[0], 0)
        expected = {  # sRGB, largest side, Android format, anisotropy, mip levels, texture type
            'Textures/ground_x_a.png': ('1', '1024', '50', '4', '1', '0'), 'Textures/bld_y_n.png': ('0', '2048', '50', '1', '1', '0'), 'Textures/bld_y_m.png': ('0', '1024', '50', '1', '1', '0'),
            'Textures/bld_y_e.jpg': ('1', '512', '50', '1', '1', '0'), 'Textures/veh_z_n.png': ('0', '4096', '48', '1', '1', '0'), 'Textures/fx_dust_rlt.png': ('0', '256', '50', '1', '1', '0'), 'Ui/icon.png': ('1', '128', '48', '1', '0', '8')}
        for name, want in expected.items():
            path = 'Resources/' + name
            found = tuple(self.setting(path, key)[i] for key, i in (('sRGBTexture', 0), ('maxTextureSize', -1), ('textureFormat', -1), ('aniso', 0), ('enableMipMap', 0), ('textureType', 0)))
            self.assertEqual(found, want, name)

    def test_sounds(self):
        for name, seconds in (('thunder_near_01', 3.0), ('tornado_mid', 14.0), ('wind_open_low', 45.0)):
            self.put(GAME + 'Resources/Audio/' + name + '.ogg', ogg(seconds))
        self.assertEqual(self.run_it()[0], 0)
        found = {n: tuple(self.setting('Resources/Audio/' + n + '.ogg', k)[0] for k in ('loadType', 'forceToMono')) for n in ('thunder_near_01', 'tornado_mid', 'wind_open_low')}
        self.assertEqual(found, {'thunder_near_01': ('0', '1'), 'tornado_mid': ('1', '1'), 'wind_open_low': ('2', '0')})

    def test_an_unreadable_file_is_named(self):
        self.put(GAME + 'Resources/Textures/broken_a.png', b'not a picture')
        code, said = self.run_it()
        self.assertEqual(code, 1)
        self.assertIn('broken_a.png cannot be read', said)

    def test_shaders_join_the_list_of_included_ones(self):
        self.put(GAME + 'Shaders/Lit.shader', 'Shader "PrairieStatic/Lit" {}')
        self.run_it()
        listed = self.get('graphics.asset')
        self.assertIn('guid: %s, type: 3}\n  m_PreloadedShaders' % gen_meta.guid_for(GAME + 'Shaders/Lit.shader'), listed)
        os.remove(os.path.join(self.root, GAME + 'Shaders/Lit.shader'))
        self.run_it('--prune')
        self.assertEqual(self.get('graphics.asset'), GRAPHICS)


if __name__ == '__main__':
    unittest.main()
