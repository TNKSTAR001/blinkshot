#!/usr/bin/env bash
# Checks the Unity project as far as that is possible without starting Unity.
#
#   tools/verify/verify.sh [--work DIR] [--unity DIR] [STEP ...]
#
#   tools      the checks check themselves: deliberate mistakes must be found
#   packages   Packages/manifest.json against the versions that belong to the editor
#   assets     .meta files, GUIDs, references, import settings
#   csharp     every assembly, for the editor and for the Android player, against Unity's own DLLs   (needs editor files)
#   shaders    every shader against URP's own includes, for Vulkan and OpenGL ES 3.2                 (needs editor files)
#
# Without STEP all of them run. Editor files are the folder Editor/Data of Unity 6000.3.31f1, from --unity, $UNITY_DATA or /opt/unity-ref; no licence is needed to
# read them. Where there are none, the two steps that need them are skipped, and the last line says so.
# --work keeps intermediate files between runs, which makes the second run much shorter. Two people must not share one. Default: ~/.cache/prairie-static-verify
set -uo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
work=${XDG_CACHE_HOME:-$HOME/.cache}/prairie-static-verify
unity=${UNITY_DATA:-/opt/unity-ref/opt/unity/Editor/Data}
python=${PYTHON:-python3}
export PYTHONDONTWRITEBYTECODE=1

steps=()
while [ $# -gt 0 ]; do
  case $1 in
    --work) work=$2; shift 2 ;;
    --unity) unity=$2; shift 2 ;;
    tools | packages | assets | csharp | shaders) steps+=("$1"); shift ;;
    *) sed -n '2,/^set /{/^set /d;s/^# \{0,1\}//;p}' "${BASH_SOURCE[0]}"; exit 2 ;;
  esac
done
[ ${#steps[@]} -gt 0 ] || steps=(tools packages assets csharp shaders)
mkdir -p "$work" || exit 2
if [ -f "$unity/Managed/UnityEngine/UnityEngine.CoreModule.dll" ]; then reference=(--unity "$unity"); else reference=(); fi

failed=() skipped=()
run() {
  local step=$1; shift
  "$@" || { [[ " ${failed[*]-} " == *" $step "* ]] || failed+=("$step"); }
}
for step in "${steps[@]}"; do
  echo "== $step"
  if [[ $step == csharp || $step == shaders ]] && [ ${#reference[@]} -eq 0 ]; then
    echo "Skipped: no editor files (looked in $unity)"
    skipped+=("$step")
    continue
  fi
  case $step in
    tools)
      run tools "$python" "$here/../dev/test_gen_meta.py" --quiet
      run tools "$python" "$here/test_verify.py" --quiet ;;
    packages) run packages "$python" "$here/check_packages.py" ${reference[@]+"${reference[@]}"} ;;
    assets)
      run assets "$python" "$here/../dev/gen_meta.py" --check
      run assets "$python" "$here/check_assets.py" ${reference[@]+"${reference[@]}"} ;;
    csharp) run csharp "$python" "$here/compile_csharp.py" --work "$work" "${reference[@]}" ;;
    shaders) run shaders "$python" "$here/check_shaders.py" --work "$work" "${reference[@]}" ;;
  esac
done
echo "== ${#failed[@]} of ${#steps[@]} steps failed${failed[*]:+: ${failed[*]}}${skipped[*]:+; skipped for lack of editor files: ${skipped[*]}}"
[ ${#failed[@]} -eq 0 ]
