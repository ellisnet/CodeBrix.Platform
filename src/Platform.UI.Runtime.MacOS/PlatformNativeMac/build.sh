#!/bin/bash

set -e

rm -rf build
xcodebuild $@
mkdir -p ../runtimes/osx/native
cp -R build/Release/libCodeBrixNativeMac.* ../runtimes/osx/native || true
