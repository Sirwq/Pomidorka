#!/usr/bin/env bash
set -euo pipefail

# The argument is the rattle/ subdirectory in a bootstrapped Anthropic checkout.
here="$(cd "$(dirname "$0")" && pwd)"
cd "${1:?Pass the directory containing build/rattle}"
if [[ ! -x build/rattle || $(uname -sm) != 'Linux x86_64' ]]; then
    echo 'Requires the Anthropic Rattle compiler built for x86-64 Linux.' >&2
    exit 1
fi

bazel build --output_groups=code //library/{core,os,access,heap,global,alloc,std}
libraries=()
for crate in core os access heap global alloc std; do
    libraries+=("$crate=bazel-bin/library/$crate/$crate.rti")
done
build/rattle build --unproved --crate-name timer --output "$here/timer-linux" \
    --library-crates core,os,access,heap,global,alloc,std "${libraries[@]}" \
    "timer=$here/timer.rt,core,std"
