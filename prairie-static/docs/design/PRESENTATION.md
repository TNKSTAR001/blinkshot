# Presentation: how the game looks, sounds and plays

Read [`../ARCHITECTURE.md`](../ARCHITECTURE.md) first. Presentation reads the simulation and never changes it except through
`PlayerCommand`. Nothing here may decide an outcome.

## Art direction

**One sentence**: a documentary shot on a phone-sized cinema camera, in wheat country, at the last ten minutes of sun, under something enormous.

- Natural exposure, not fantasy grading. The storm is a dark blue-grey ceiling; the only strong light is a low amber band under it to the
  west-north-west. Silhouettes first, detail second. Blacks stay slightly lifted by haze. Saturated colour is rare: headlamps, tail lamps, a radar screen,
  a power flash.
- Scale comes from haze, parallax, slow rotation, tiny familiar things (poles, a grain elevator, tail lamps) against huge ones, and from sound arriving late.
- Everything is used: dust on the truck, sun-split paint, patched asphalt, bent fence wire. Nothing looks bought.
- **Interface**: the language of a barograph and a field notebook. Bone-white ink on near-black slate, hairline rules, ticks, tabular numerals; amber for
  "watch this", red only for danger to life, cyan never. Typefaces: **Barlow Condensed** (road-sign heritage) for labels and headings, **IBM Plex Mono** for
  readings and time. No rounded glass cards, no gradients, no glow, no emoji. The sky and horizon stay clear; controls live in the lower corners.
- Mark: PRAIRIE STATIC set in Barlow Condensed SemiBold, letterspaced, over a single pen trace that jumps once.

## Frame

HDR linear, `R11G11B10F` or `RGBA16F` target, reversed-Z where the platform has it. All custom passes are written once against
`UnityEngine.Rendering.CommandBuffer` in `Game/Rendering` and scheduled by a URP renderer feature in `GameUrp` (RenderGraph unsafe pass) and by the runner's
pipeline. URP post-processing and the skybox are off.

1. **Pre**: sky lookup tables, storm shadow map (top-down sun transmittance), low-resolution environment panorama (sky plus storm) for ambient and reflections, wind
   textures, ground wetness and damage uploads.
2. Main-light cascaded shadows, depth prepass, opaque.
3. **Storm**: downsample depth, march clouds, precipitation, tornado and dust in one integrator, temporal accumulation, upsample against depth, composite with
   sky and aerial perspective.
4. Transparent: water, glass, soft particles, fire, rain streaks, lightning channel.
5. **Finish**: exposure, bloom, tone curve and grade, lens water, FXAA or temporal AA, dither. Then UI.

Frame budget on a Galaxy S25 at 60 FPS: storm 4.5 ms at quarter resolution, opaque 4 ms, shadows 1.5 ms, transparents 1.5 ms, finish 1.2 ms, UI 0.7 ms.
Quality levels scale resolution, steps, shadow and vegetation density; they never change what can be detected or how far rain lets you see.

## Shader rules

- `.shader` files with ShaderLab + HLSL, SM 4.5 level. Every pass includes `Include/PsCore.hlsl` and nothing from URP directly:

```hlsl
#ifdef PS_RUNNER
  #include "PsRunnerCompat.hlsl"      // supplied by tools/runner, clean-room
#else
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#endif
```

- Allowed from the core library: `TransformObjectToWorld`, `TransformWorldToHClip`, `TransformObjectToHClip`, `TransformObjectToWorldNormal/Dir`, `GetVertexNormalInputs`-free
  code, `TEXTURE2D/3D/2D_ARRAY(_X)`, `SAMPLER(sampler_X)`, `SAMPLE_TEXTURE2D(_LOD/_BIAS)`, `SAMPLE_TEXTURE3D(_LOD)`, `SAMPLE_TEXTURE2D_ARRAY`, `LOAD_TEXTURE2D(_LOD)`,
  `SampleSceneDepth`, `LinearEyeDepth`, `Linear01Depth`, `UNITY_REVERSED_Z`, `UNITY_NEAR_CLIP_VALUE`, `ComputeWorldSpacePosition`, `UNITY_MATRIX_VP/I_VP/V/P/M`, `_WorldSpaceCameraPos`,
  `_ScreenParams`, `_ProjectionParams`, `_ZBufferParams`, `_Time`, `_MainLightPosition`, `_MainLightColor`, `TransformWorldToShadowCoord`, `MainLightRealtimeShadow`, `CBUFFER_START/END`,
  `UNITY_VERTEX_INPUT_INSTANCE_ID`, `UNITY_SETUP_INSTANCE_ID`, `UNITY_TRANSFER_INSTANCE_ID`, `real/half/float`. Anything else: add it to the compat header and say so.
- Vertex + fragment only. No compute, geometry, tessellation, UAV or structured buffers; pass data in textures. Full-screen work draws one triangle from `SV_VertexID`.
- Up to 12 textures per pass, `highp` positions, no unbounded loops, no derivatives inside varying branches. Must survive HLSL → SPIR-V → GLSL ES 3.2.
- Global uniforms start `_Ps`. Material properties live in `CBUFFER UnityPerMaterial` (SRP Batcher compatible).
- Normal maps are imported as plain linear textures and decoded with `xyz * 2 - 1`; mask maps are R metallic, G occlusion, B detail or height, A smoothness.

## Engine API the game may use

`Game` code is limited to this list so it runs in both hosts. Need something else? Extend the runner in the same change.

- **Core**: `Object`, `GameObject`, `Component`, `Behaviour`, `MonoBehaviour` (`Awake OnEnable Start Update LateUpdate OnDisable OnDestroy OnApplicationPause`), `Transform`, `Vector2/3/4`,
  `Quaternion`, `Matrix4x4`, `Color`, `Color32`, `Rect`, `Bounds`, `Ray`, `Plane`, `Mathf`, `Time`, `Application`, `Screen`, `SystemInfo`, `Debug`, `Resources.Load/LoadAll`, `TextAsset`. No
  coroutines, `async`, `Find*`, `SendMessage`, physics, `Animator`, `JsonUtility`, `PlayerPrefs`.
- **Rendering**: `Mesh`, `MeshFilter`, `MeshRenderer`, `SkinnedMeshRenderer`, `Material`, `MaterialPropertyBlock`, `Shader`, `Texture2D`, `Texture3D`, `Texture2DArray`, `RenderTexture`,
  `Camera`, `Light` (one directional), `Graphics.RenderMesh`, `Graphics.RenderMeshInstanced<Matrix4x4>`, `RenderParams`, `CommandBuffer`.
- **UI**: `Canvas`, `CanvasScaler`, `CanvasGroup`, `RectTransform`, `Image`, `RawImage`, `MaskableGraphic` + `VertexHelper`, `RectMask2D`, `TextMeshProUGUI`, `Button`, `Slider`, `Toggle`, `ScrollRect`,
  pointer and drag event interfaces, `Sprite.Create`. No layout groups; use the project's `UiKit` helpers.
- **Audio**: `AudioClip`, `AudioSource`, `AudioListener`, `AudioLowPassFilter`, `AudioHighPassFilter`.
- **Platform**: anything device-specific (touch, gamepad, keyboard, tilt, haptics, file paths, photo capture, safe area) goes through the small interfaces in `Game/Platform`. The Unity
  implementation uses the Input System; the runner has its own.

## Modules

**Storm and sky** (`Game/Rendering/Storm`, `Shaders/Storm*`, `Sky*`). Physically based sky (Rayleigh, Mie haze and dust, ozone; transmittance, multiple-scattering and sky-view tables). One
density function in `StormDensity.hlsl`, fed by `StormCellState` and `VortexState`, shared by the camera march, the shadow map and the panorama so silhouette, shade and reflection always agree.
It must show: flared, striated updraft with depth; rain-free base with texture; wall cloud with rotation that can be read in five seconds; tail cloud and inflow bands moving into it; clear slot
eating around; anvil overhead with a crisp far edge and mammatus; flanking towers; scud; rain core as streaked curtains with a hard inflow edge, drifting; the bright band beneath. Detail noise
is carried by the flow (two phases, cross-faded) so nothing slides or repeats. Lighting: low sun through the slot, dual-lobe phase, multiple-scattering approximation, sky ambient, ground
bounce, lightning from inside.

**Tornado** (same integrator). Condensation, dust and debris are separate densities built from the vortex nodes. Surface texture winds at a rate from the actual tangential speed at that radius:
inner filaments fast, outer curtains slow; vertical streaming; subvortices as separate cores with their own condensation and dust; ragged, never smooth, edges; collar into the
wall cloud; backlit translucency; dust colour from the soil; larger debris as rendered bodies. Has to hold up at 300 m and at 15 km.

**Land** (`Game/World`). Terrain chunks from `ITerrain`, material by surface with macro variation, wheel ruts, ditches. Roads with crown, cracks, patches, tar seams, gravel windrows, worn paint; wet
response through `IGround`. **Wheat** is the second hero: near stalks as real geometry, mid cards, far canopy, all bending from the wind texture (vector and gust), lighter undersides
flashing as gusts pass, so strips travel downwind; lodged, stripped, scoured and burnt states from `GroundDamageMap`. Grass, fence lines, trees that heave and lose leaves, river, puddles.

**Structures and props** (`Game/Structures`). One mesh per component from `ComponentDef`, batched while intact, separated the moment it matters. Damage, sag, char and wetness from state. Broken edges
show framing. Interior rooms behind windows. Poles, sagging wires that swing, arc flashes, yard lights that go out.

**Vehicle, people, cameras** (`Game/Actors`). Interpolated bodies, suspension, steering, doors, wipers, lamps, gauges that read real values, glass water and fog. Character animation: clip player with
blending, foot planting, hand targets, look direction, lean into wind, cloth and hair motion. Cameras: cockpit, hood, chase, on foot first and third person, probe, tower, photo; weighty, never through
walls, wind and road shake with a comfort setting.

**Effects** (`Game/Effects`). Near rain streaks from real rain and wind, splashes, spray, windshield water, dust, leaves, tyre plumes, sparks, fire and smoke lit by the scene, lightning channel with
bloom and screen-space light, debris trails.

**Interface** (`Game/Ui`). Two-thumb driving and walking controls, one contextual action, data strip, radio captions, radar workstation (pinch, pan, tilt, product, loop, range rings, value picker, markers,
layers, north-up or heading-up, scan age), equipment sheet, camera viewfinder, decision card that never pauses the storm, title, character and outfit screen with a live model under three lights, outlook with
sounding and hodograph, settings and accessibility, result sheet, Chase Review with timeline, map and tap-to-explain.

**Sound** (`Game/Audio`). `AudioDirector` mixes from simulation state: layered wind by local speed and shelter, tornado roar by distance, strength and direction with travel delay, rain by surface and
rate, engine by rpm and load, tyres by surface, body and cab resonance, doors that change the scene, structure groans before failure, breakage with travel delay, thunder built from
distance, radio voice through a small speaker with static from lightning. Captions for critical sounds.
