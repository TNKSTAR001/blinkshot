#!/usr/bin/env bash
# Signs an Android App Bundle with the upload key:   tools/dev/sign_bundle.sh IN.aab OUT.aab
#
# For build servers, where the editor builds the bundle with a debug signature (AndroidBuild.ReleaseAabToSign) and never sees the key. The key comes from the same
# environment variables as a local release build. Passwords are handed on by name, so they appear neither in the list of processes nor in the output.
#   PS_KEYSTORE_PATH  PS_KEYSTORE_PASSWORD  PS_KEY_ALIAS  PS_KEY_PASSWORD
set -euo pipefail

fail() { echo "sign_bundle: $*" >&2; exit 1; }
[ $# -eq 2 ] || { sed -n '2,/^set /{/^set /d;s/^# \{0,1\}//;p}' "${BASH_SOURCE[0]}"; exit 2; }
in=$1 out=$2
[ -f "$in" ] || fail "there is no file $in"
[ "$in" != "$out" ] || fail "the signed bundle needs a name of its own"
missing=()
for name in PS_KEYSTORE_PATH PS_KEYSTORE_PASSWORD PS_KEY_ALIAS PS_KEY_PASSWORD; do [ -n "${!name:-}" ] || missing+=("$name"); done
[ ${#missing[@]} -eq 0 ] || fail "set these environment variables: ${missing[*]}. See docs/BUILDING.md."
[ -f "$PS_KEYSTORE_PATH" ] || fail "there is no file where PS_KEYSTORE_PATH points"
for tool in jarsigner keytool python3; do command -v "$tool" > /dev/null || fail "$tool is missing (jarsigner and keytool come with a JDK)"; done

part=$out.part
trap 'rm -f "$part"' EXIT
# The store refuses a bundle with two signatures, so the debug one goes first.
python3 -I - "$in" "$part" <<'PYTHON'
import re, shutil, sys, zipfile
if not zipfile.is_zipfile(sys.argv[1]):
    sys.exit('sign_bundle: %s is not an app bundle' % sys.argv[1])
with zipfile.ZipFile(sys.argv[1]) as old, zipfile.ZipFile(sys.argv[2], 'w') as new:
    names = set(old.namelist())
    if 'BundleConfig.pb' not in names:
        sys.exit('sign_bundle: %s is not an app bundle' % sys.argv[1])
    for entry in old.infolist():
        if not re.fullmatch(r'META-INF/(MANIFEST\.MF|[^/]+\.(SF|RSA|DSA|EC))', entry.filename):
            with old.open(entry) as source, new.open(entry, 'w', force_zip64=entry.file_size > 1 << 31) as target:
                shutil.copyfileobj(source, target, 1 << 20)
PYTHON
jarsigner -keystore "$PS_KEYSTORE_PATH" -storepass:env PS_KEYSTORE_PASSWORD -keypass:env PS_KEY_PASSWORD -sigalg SHA256withRSA -digestalg SHA-256 "$part" "$PS_KEY_ALIAS" > /dev/null || fail "jarsigner refused the key"
jarsigner -verify "$part" | grep -q '^jar verified' || fail "the signature does not verify"
mv "$part" "$out"
echo "Signed $out"
keytool -printcert -jarfile "$out" | grep -m1 'SHA256:' | sed 's/^[[:space:]]*/Upload certificate /'
