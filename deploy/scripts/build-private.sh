#!/bin/sh
# Current committed revision only. Private candidates never push refs or upload packages.
set -eu
umask 077
cd "$(dirname "$0")/../.."
case "${1:-}" in /*) ;; *) echo "需要全新的绝对输出路径" >&2; exit 2 ;; esac
out=$1
mkdir "$out"
mkdir "$out/src"
source_id=$(git rev-parse --verify 'HEAD^{commit}')
printf '%s\n' "$source_id" >"$out/commit"
git archive --format=tar --output="$out/source.tar" "$source_id"
tar -xf "$out/source.tar" -C "$out/src"
cd "$out/src"
export DOTNET_PROCESSOR_COUNT=4
for site in sso iam-admin file-admin; do
    (
        cd "apps/$site"
        corepack pnpm install --frozen-lockfile --prefer-offline
        corepack pnpm typecheck
        corepack pnpm build
    ) >"$out/$site.log" 2>&1
done
(
    cd aspnet-core
    dotnet restore Nexus.slnx
    dotnet build --no-restore -c Release Nexus.slnx
) >"$out/dotnet.log" 2>&1
./deploy/nexus package "$out/bundle" >"$out/built.tmp" 2>"$out/package.log"
mv "$out/built.tmp" "$out/built.json"
printf 'Private build %s\n' "$source_id"
