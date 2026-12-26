#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
common="$(git rev-parse --path-format=absolute --git-common-dir)"
export NEXUS_ACCESS_ROOT="${NEXUS_ACCESS_ROOT:-$(dirname "$common")}"
exec ./deploy/nexus private-browser
