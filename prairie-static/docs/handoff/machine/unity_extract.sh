#!/bin/bash
B=opt/unity/Editor/Data
pigz -dc /opt/unity-image/layer/big.bin | tar -xf - -C /opt/unity-ref --no-same-owner \
  $B/Managed $B/NetStandard $B/UnityReferenceAssemblies \
  $B/Resources/PackageManager/BuiltInPackages/com.unity.render-pipelines.universal \
  $B/Resources/PackageManager/BuiltInPackages/com.unity.render-pipelines.universal-config \
  $B/Resources/PackageManager/BuiltInPackages/com.unity.render-pipelines.core \
  $B/Resources/PackageManager/BuiltInPackages/com.unity.ugui \
  $B/Resources/PackageManager/BuiltInPackages/com.unity.test-framework \
  $B/Resources/PackageManager/BuiltInPackages/com.unity.ext.nunit \
  $B/Resources/PackageManager/Editor \
  $B/Resources/unity_builtin_extra \
  $B/PlaybackEngines/AndroidPlayer/SDK \
  $B/PlaybackEngines/AndroidPlayer/UnityEditor.Android.Extensions.dll \
  $B/PlaybackEngines/AndroidPlayer/Unity.Android.Types.dll \
  $B/PlaybackEngines/AndroidPlayer/Unity.Android.Gradle.dll \
  $B/PlaybackEngines/AndroidPlayer/Apk
echo "exit ${PIPESTATUS[*]}"
