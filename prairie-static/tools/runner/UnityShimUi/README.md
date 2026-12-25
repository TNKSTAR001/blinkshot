# UnityShimUi: canvas UI, text and pointer events for the preview runner

Assembly `UnityShimUi`, references `UnityShim` only. Clean room: written from the public API and documented behaviour.

## Types defined here (so UnityShim must not define them)

- `UnityEngine`: `RectTransform`, `Canvas`, `CanvasGroup`, `CanvasRenderer`, `RectTransformUtility`, `RenderMode`, `AdditionalCanvasShaderChannels`,
  `ICanvasRaycastFilter`, `UIVertex`, `Sprite` and its enums, `Font`, `TextAnchor`, `FontStyle`
- `UnityEngine.Events` (unless UnityShim already has them): `UnityAction`, `UnityEvent`, `UnityEvent<T>`
- `UnityEngine.UI`, `UnityEngine.EventSystems`, `TMPro`, `UnityEngine.TextCore`

Assembly `RunnerAudio` (folder `Audio`) defines `AudioClip`, `AudioSource`, `AudioListener`, `AudioLowPassFilter`, `AudioHighPassFilter`, `AudioSettings` and their enums.

## What this layer needs from UnityShim

1. `Transform` is not sealed. `new GameObject(name, typeof(RectTransform))` and `AddComponent(typeof(T))` with `T : Transform` replace the object's transform and keep parent, sibling
   index and children.
2. Notifications, internal is fine: parent about to change, parent changed, sibling order changed, `activeInHierarchy` changed, component added or destroyed. A static delegate each is enough.
3. `[RequireComponent]`, `[DisallowMultipleComponent]`, `[DefaultExecutionOrder]` honoured.
4. `Resources.Load<T>` lets other assemblies register a loader per type (here: `TMP_FontAsset`, `Font`; in `Audio`: `AudioClip`).
5. `Texture.GetNativeTexturePtr()` returns the GL texture name (the Unity contract for GLES). The UI renderer binds it directly.

## What hosts call

```csharp
UiSystem.BeginFrame(pointers)        // before MonoBehaviour.Update: routes touches, pad navigation
UiSystem.UpdateCanvases()            // after LateUpdate: scaling, layout, text, meshes, batches
UiSystem.Render(width, height)       // after the Finish pass, with the output framebuffer bound; sRGB target, linear blending like Unity
UiSystem.ContextLost()               // GL objects are gone; everything is rebuilt on the next Render
```
