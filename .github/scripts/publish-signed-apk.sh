#!/usr/bin/env bash
# Publishes the Android app as an APK signed with the given keystore, and fails if the APK turns out
# to be signed with any other certificate.
#
# Usage: publish-signed-apk.sh <keystore> [extra dotnet publish arguments...]
#   <keystore>         absolute path of a keystore holding a key with the alias "shubh"
#   KEYSTORE_PASSWORD  environment variable with the keystore password
set -euo pipefail

keystore=$1
shift
key_alias=shubh
: "${KEYSTORE_PASSWORD:?Set KEYSTORE_PASSWORD to the keystore password}"

# APK only: the env: form, which keeps the password out of the build log, does not work for app
# bundles. A keystore made by keytool has one password for both the store and the key.
dotnet publish ShubhMatchManager.csproj -f net10.0-android -c Release \
  -p:AndroidPackageFormats=apk \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore="$keystore" \
  -p:AndroidSigningKeyAlias="$key_alias" \
  -p:AndroidSigningKeyPass=env:KEYSTORE_PASSWORD \
  -p:AndroidSigningStorePass=env:KEYSTORE_PASSWORD \
  "$@"

# A build that silently fell back to the debug key would install, but could never be updated.
apksigner=$(printf '%s\n' "$ANDROID_HOME"/build-tools/*/apksigner | sort -V | tail -n 1)
expected=$(keytool -exportcert -keystore "$keystore" -alias "$key_alias" -storepass:env KEYSTORE_PASSWORD | sha256sum | cut -d ' ' -f 1)
actual=$("$apksigner" verify --print-certs bin/Release/net10.0-android/publish/*-Signed.apk |
  sed -n 's/.*certificate SHA-256 digest: //p' | head -n 1)

if [[ "$actual" != "$expected" ]]; then
  echo "::error::The APK is signed with certificate '$actual', not the keystore's '$expected'."
  exit 1
fi
echo "The APK is signed with the keystore's certificate (SHA-256 $actual)."
