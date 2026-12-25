#!/usr/bin/env bash
# Builds an installable Android file (APK) on this computer, with no Expo account and nothing to pay.
# Needs Docker and Node. The Android tools come from React Native's own Docker image.
#
#   KEYSTORE=/path/customer-app.jks KEYSTORE_PASSWORD=... ./scripts/build-apk.sh [output.apk]
#
# Always sign with the same key: a phone refuses an update signed with another one.
# The server addresses come from the "preview" profile in eas.json, so EAS builds and this one agree.
# DOCKER_ARGS passes extra options to docker run (for example a proxy). ABIS picks the processors to build for.
set -euo pipefail
cd "$(dirname "$0")/.."
: "${KEYSTORE:?path of the signing key}" "${KEYSTORE_PASSWORD:?its password}"
KEY_ALIAS=${KEY_ALIAS:-customer}
ABIS=${ABIS:-arm64-v8a,armeabi-v7a}
OUT=${1:-nepali-grains-customer.apk}
IMAGE=${IMAGE:-reactnativecommunity/react-native-android:v21.1}   # has the SDK 37 and NDK 27.1 that React Native 0.88 asks for
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT

[ -d node_modules ] || npm ci
cp package.json "$TMP/package.json"
npx expo prebuild --platform android --clean --no-install
cp "$TMP/package.json" package.json   # prebuild rewrites the "android" and "ios" scripts

node -p 'Object.entries(require("./eas.json").build.preview.env).map(([k, v]) => k + "=" + v).join("\n")' > "$TMP/apk.env"
export KEYSTORE_PASSWORD
# shellcheck disable=SC2086
docker run --rm ${DOCKER_ARGS:-} --env-file "$TMP/apk.env" -e KEYSTORE_PASSWORD -e NODE_ENV=production \
  -v "$(cd .. && pwd):$(cd .. && pwd)" -w "$PWD/android" \
  -v "$(realpath "$KEYSTORE"):/key.jks:ro" -v nepali-grains-gradle:/opt/gradle-home \
  --entrypoint bash "$IMAGE" -c "./gradlew assembleRelease --no-daemon --console=plain \
    -Dorg.gradle.jvmargs='-Xmx4g -XX:MaxMetaspaceSize=1g' \
    -PreactNativeArchitectures=$ABIS \
    -Pandroid.injected.signing.store.file=/key.jks -Pandroid.injected.signing.store.password=\"\$KEYSTORE_PASSWORD\" \
    -Pandroid.injected.signing.key.alias=$KEY_ALIAS -Pandroid.injected.signing.key.password=\"\$KEYSTORE_PASSWORD\""
cp android/app/build/outputs/apk/release/app-release.apk "$OUT"
echo "Built $OUT"
