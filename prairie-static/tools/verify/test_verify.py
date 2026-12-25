#!/usr/bin/env python3
"""Checks the checks: each test plants one mistake in a small project and expects it to be found.  python3 tools/verify/test_verify.py

Tests that need editor files or the shader tools are skipped where those are missing."""
import contextlib
import io
import json
import os
import shutil
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_assets  # noqa: E402
import check_packages  # noqa: E402
import check_shaders  # noqa: E402
import compile_csharp  # noqa: E402
import unityref as ref  # noqa: E402

UNITY = ref.unity_data()
SHADER_TOOLS = all(shutil.which(t) for t in ('glslangValidator', 'spirv-val', 'spirv-cross'))
HEAD = '%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n'
SCRIPT, SCENE, SHADER, PICTURE = ('%032x' % n for n in range(1, 5))
FILES = {
    'Assets/Thing.cs': 'public class Thing : UnityEngine.MonoBehaviour { }\n',
    'Assets/Demo.unity': HEAD + '--- !u!1 &10\nGameObject:\n  m_Component:\n  - component: {fileID: 11}\n--- !u!114 &11\nMonoBehaviour:\n  m_GameObject: {fileID: 10}\n'
                         '  m_Script: {fileID: 11500000, guid: %s, type: 3}\n  picture: {fileID: 2800000, guid: %s, type: 3}\n' % (SCRIPT, PICTURE),
    'Assets/Flat.shader': 'Shader "Flat" { }\n',
    'Assets/Demo.asmdef': '{"name": "Demo", "references": ["UnityEngine.UI"]}\n',
    'Assets/Resources/dirt.png': 'png',
    'ProjectSettings/EditorBuildSettings.asset': HEAD + '--- !u!1045 &1\nEditorBuildSettings:\n  m_Scenes:\n  - enabled: 1\n    path: Assets/Demo.unity\n    guid: %s\n' % SCENE,
    'ProjectSettings/GraphicsSettings.asset': HEAD + '--- !u!30 &1\nGraphicsSettings:\n  m_AlwaysIncludedShaders:\n  - {fileID: 4800000, guid: %s, type: 3}\n' % SHADER,
    'ProjectSettings/ProjectVersion.txt': 'm_EditorVersion: %s\n' % ref.EDITOR_VERSION,
    'Packages/manifest.json': '{"dependencies": {"com.unity.ugui": "2.0.0", "com.unity.modules.audio": "1.0.0"}}\n',
}
GUIDS = {'Assets/Thing.cs': SCRIPT, 'Assets/Demo.unity': SCENE, 'Assets/Flat.shader': SHADER, 'Assets/Resources/dirt.png': PICTURE, 'Assets/Demo.asmdef': 'a' * 32, 'Assets/Resources': 'b' * 32}


class SmallProject(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = os.path.join(folder.name, 'project')
        self.work = os.path.join(folder.name, 'work')
        for name, value in (('PROJECT', self.root), ('ASSETS', os.path.join(self.root, 'Assets'))):
            self.addCleanup(setattr, ref, name, getattr(ref, name))
            setattr(ref, name, value)
        for path, text in FILES.items():
            self.put(path, text)
        for path, guid in GUIDS.items():
            self.put(path + '.meta', 'fileFormatVersion: 2\nguid: %s\n%sDefaultImporter:\n' % (guid, '' if '.' in path else 'folderAsset: yes\n'))

    def put(self, path, text):
        path = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'w', encoding='utf-8') as f:
            f.write(text)

    def change(self, path, old, new):
        with open(os.path.join(self.root, path), encoding='utf-8') as f:
            text = f.read()
        self.assertIn(old, text)
        self.put(path, text.replace(old, new))

    def said(self, function, *arguments):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            result = function(*arguments)
        return result, out.getvalue()


class Assets(SmallProject):
    def found(self):
        p = check_assets.Project()
        p.check_resources()
        p.check_assemblies()
        p.check_metas()
        p.check_references()
        p.check_settings()
        self.assertEqual(set(p.wanted_assemblies), {'UnityEngine.UI'})
        return p.problems + ['unknown GUID ' + g for g in p.wanted_guids]

    def expect(self, text):
        found = self.found()
        self.assertEqual(len(found), 1, found)
        self.assertIn(text, found[0])

    def test_the_sound_project_passes(self):
        self.assertEqual(self.found(), [])

    def test_missing_meta(self):
        self.put('Assets/New.txt', 'x')
        self.expect('New.txt: has no .meta')

    def test_left_over_meta(self):
        self.put('Assets/Gone.cs.meta', 'fileFormatVersion: 2\nguid: %s\n' % ('c' * 32))
        self.expect('Gone.cs.meta: belongs to nothing')

    def test_double_guid(self):
        self.put('Assets/Copy.txt', 'x')
        self.put('Assets/Copy.txt.meta', 'fileFormatVersion: 2\nguid: %s\n' % ('a' * 32))
        self.expect('has the same GUID as Assets/Copy.txt')

    def test_folder_meta_on_a_file(self):
        self.put('Assets/Demo.asmdef.meta', 'fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\n' % ('a' * 32))
        self.expect('was written for a folder')

    def test_dangling_guid(self):
        self.change('Assets/Demo.unity', PICTURE, 'd' * 32)
        self.expect('unknown GUID ' + 'd' * 32)

    def test_dangling_object(self):
        self.change('Assets/Demo.unity', '{fileID: 11}', '{fileID: 12}')
        self.expect('line 6 refers to object 12, which is not in this file')

    def test_wrong_object_of_a_file(self):
        self.change('Assets/Demo.unity', 'fileID: 2800000', 'fileID: 4800000')
        self.expect('refers to object 4800000 of Assets/Resources/dirt.png')

    def test_wrong_reference_type(self):
        self.change('Assets/Demo.unity', PICTURE + ', type: 3', PICTURE + ', type: 2')
        self.expect('dirt.png with type 2')

    def test_renamed_class(self):
        self.change('Assets/Thing.cs', 'class Thing', 'class Other')
        self.expect('Thing.cs, which has no class of that name')

    def test_broken_yaml(self):
        self.change('Assets/Demo.unity', '  m_GameObject: {fileID: 10}\n', '  m_GameObject: {fileID: 10}\n   oops: [\n')
        self.expect('is not valid YAML')

    def test_scene_that_moved(self):
        self.change('ProjectSettings/EditorBuildSettings.asset', 'Demo.unity', 'Old.unity')
        self.expect('Assets/Old.unity does not exist')

    def test_shader_a_build_would_miss(self):
        self.change('ProjectSettings/GraphicsSettings.asset', '  - {fileID: 4800000, guid: %s, type: 3}\n' % SHADER, '')
        self.expect('Flat.shader: is not on the list of shaders to include')

    def test_two_resources_with_one_name(self):
        self.put('Assets/Resources/Dirt.jpg', 'jpg')
        self.put('Assets/Resources/Dirt.jpg.meta', 'fileFormatVersion: 2\nguid: %s\n' % ('c' * 32))
        self.expect('cannot be told from')

    def test_broken_json(self):
        self.put('Assets/Resources/data.json', '{"a": 1,}')
        self.put('Assets/Resources/data.json.meta', 'fileFormatVersion: 2\nguid: %s\n' % ('c' * 32))
        self.expect('data.json: is not valid JSON')


class Versions(SmallProject):
    def found(self):
        (problems, _), _ = self.said(check_packages.check, ref.Packages())
        return problems

    def test_the_sound_manifest_passes(self):
        self.assertEqual(self.found(), [])

    def test_other_version(self):
        self.change('Packages/manifest.json', '"com.unity.ugui": "2.0.0"', '"com.unity.ugui": "1.0.0"')
        self.assertIn('com.unity.ugui: the project asks for 1.0.0, the editor has 2.0.0', self.found())

    def test_unknown_package(self):
        self.change('Packages/manifest.json', '"com.unity.modules.audio"', '"com.example.audio"')
        self.assertTrue(any('com.example.audio: not known' in p for p in self.found()))

    def test_lock_file_that_disagrees(self):
        self.put('Packages/packages-lock.json', '{"dependencies": {"com.unity.ugui": {"version": "1.0.0"}}}')
        self.assertTrue(any('packages-lock.json has com.unity.ugui 1.0.0, expected 2.0.0' in p for p in self.found()))

    def test_other_editor(self):
        self.put('ProjectSettings/ProjectVersion.txt', 'm_EditorVersion: 6000.0.1f1\n')
        self.assertIn('ProjectVersion.txt does not name ' + ref.EDITOR_VERSION, self.found())


@unittest.skipUnless(UNITY and shutil.which('dotnet'), 'needs editor files and the .NET SDK')
class CSharp(SmallProject):
    def compile(self, text):
        self.put('Assets/Thing.cs', text)
        return self.said(compile_csharp.Compiler(UNITY, self.work).run, False, None, False, 1)

    def test_a_sound_script_compiles(self):
        good, said = self.compile('public class Thing : UnityEngine.MonoBehaviour { public UnityEngine.UI.Image Picture; public UnityEngine.AudioSource Sound; }')
        self.assertTrue(good, said)

    def test_newer_language_is_refused(self):
        self.assertIn("Feature 'file-scoped namespace' is not available in C# 9.0", self.compile('namespace Demo;\nclass Thing { }\n')[1])

    def test_mistakes_are_found(self):
        good, said = self.compile('class Thing : UnityEngine.MonoBehaviour\n{\n    void Start() { transform.Banana(); GetComponent<UnityEngine.Rigidbody>(); UnityEditor.AssetDatabase.Refresh(); }\n}\n')
        self.assertFalse(good)
        for mistake in ('Banana', "'Rigidbody'", "'UnityEditor'"):  # the physics module is not in the manifest, and a player has no UnityEditor
            self.assertIn(mistake, said)


@unittest.skipUnless(UNITY and SHADER_TOOLS, 'needs editor files, glslang, SPIRV-Tools and SPIRV-Cross')
class Shaders(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        folder = tempfile.TemporaryDirectory()
        cls.addClassCleanup(folder.cleanup)
        cls.work = folder.name
        with open(os.path.join(check_shaders.SAMPLES, 'Sample.shader'), encoding='utf-8') as f:
            cls.sample = f.read()

    def found(self, *changes, quick=True):
        text = self.sample
        for old, new in changes:
            self.assertIn(old, text)
            text = text.replace(old, new, 1)
        path = os.path.join(self.work, 'Broken.shader')
        with open(path, 'w', encoding='utf-8') as f:
            f.write(text)
        return [t for _, t in check_shaders.check([path], UNITY, self.work, quick)[0]]

    def expect(self, text, *changes, **options):
        found = self.found(*changes, **options)
        self.assertTrue(found and all(text in f for f in found), found)

    def test_the_sample_passes(self):
        self.assertEqual(self.found(), [])

    def test_unknown_function_with_its_line(self):
        line = self.sample[:self.sample.index('SampleSH(normal)')].count('\n') + 1
        self.expect('Broken.shader(%d)' % line, ('SampleSH(normal)', 'SampleSky(normal)'))

    def test_wrong_arguments(self):
        self.expect('no matching overloaded function', ('TransformWorldToHClip(o.positionWS)', 'TransformWorldToHClip(o.positionWS, v.uv, 1)'))

    def test_mistake_behind_a_keyword(self):
        change = ('light += l.color *', 'light += l.colour *')
        self.assertEqual(self.found(change), [])
        self.expect('[only with _ADDITIONAL_LIGHTS]', change, quick=False)

    def test_mistake_on_one_api_only(self):
        self.expect('[only with GLES 3.2]', ('return half4(base * light, 1.0);', '\n#if defined(SHADER_API_GLES3)\nreturn half4(base * lihgt, 1.0);\n#endif\nreturn half4(base * light, 1.0);'))

    def test_foreign_stage(self):
        self.expect('a geometry stage is not allowed', ('#pragma fragment Frag', '#pragma fragment Frag\n#pragma geometry Geo'))

    def test_too_many_textures(self):
        many = range(14)
        self.expect('textures; 12 is the limit', ('float4 _PsSampleTint;', 'float4 _PsSampleTint; ' + ' '.join('TEXTURE2D(_T%d);' % i for i in many)),
                    ('return half4(base * light, 1.0);', 'light += ' + ' + '.join('SAMPLE_TEXTURE2D(_T%d, sampler_BaseMap, i.uv).rgb' % i for i in many) + '; return half4(base * light, 1.0);'))

    def test_material_block_that_differs(self):
        block = 'CBUFFER_START(UnityPerMaterial)\n            float4 _BaseMap_ST;\n            half4 _BaseColor;\n        CBUFFER_END'
        self.expect('UnityPerMaterial differs between the passes "Forward" and "FullScreen"', (block, ''), ('TEXTURE2D(_BaseMap);', block + ' TEXTURE2D(_BaseMap);'), ('Varyings Vert(uint id', block.replace('half4', 'float4') + ' Varyings Vert(uint id'))

    def test_derivatives_in_a_loop(self):
        self.expect('inside a loop', ('half4 Frag(Varyings i) : SV_Target\n            {', 'half4 Frag(Varyings i) : SV_Target\n            {\n for (int n = 0; n < 40; n++) { if (SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * n).r > 0.5) break; }'))

    def test_forgotten_brace(self):
        self.expect('a brace is never closed', ('ZTest Always ZWrite Off Cull Off', 'ZTest Always ZWrite Off Cull Off Stencil {'))


if __name__ == '__main__':
    unittest.main()
