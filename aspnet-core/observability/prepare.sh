#!/bin/sh
# 为本机开发或隔离测试生成独立环境。已有目录不覆盖。
set -eu
umask 077
dir=${1:-.local}
archive_dir=${SIGNOZ_ARCHIVES:-}
if [ -n "$archive_dir" ]; then
    archive_dir=$(cd "$archive_dir" && pwd)
fi
mkdir "$dir"
cd "$dir"

cat > env <<END
SIGNOZ_FILES=$PWD
SIGNOZ_DB_ROOT_PASSWORD=$(openssl rand -hex 32)
SIGNOZ_DB_PASSWORD=$(openssl rand -hex 32)
SIGNOZ_JWT_SECRET=$(openssl rand -hex 32)
END
case $(docker info --format '{{.Architecture}}') in
    x86_64|amd64) arch=amd64; digest=33997073eb6d82b7be4f27f9fc8ec9e28a395e0f20674d5d54bb2fa28a75488d ;;
    aarch64|arm64) arch=arm64; digest=e5605ebffa82a450ebbcdf6cf19dad546e1e40d52dbf3e03cfd2d2d5b7394211 ;;
    *) echo 'Unsupported Docker architecture' >&2; exit 1 ;;
esac
fetch() {
    if [ -n "$archive_dir" ]; then
        cp "$archive_dir/$1" "$1"
    else
        curl --fail --location --silent --show-error --max-time 120 --retry 2 \
            "https://github.com/SigNoz/$2/$1" -o "$1"
    fi
    if [ "$(openssl dgst -sha256 -r "$1" | cut -d ' ' -f1)" != "$3" ]; then
        echo "SHA256 mismatch: $1" >&2
        exit 1
    fi
}

file=histogram-quantile_linux_$arch.tar.gz
fetch "$file" signoz/releases/download/histogram-quantile%2Fv0.0.1 "$digest"
tar -xzf "$file" histogram-quantile
mv histogram-quantile histogramQuantile
chmod 755 histogramQuantile

if [ "${SIGNOZ_MOUNT_COLLECTOR:-}" = 1 ]; then
    case $arch in
        amd64) digest=0a440eda6127117fdcb1436853d3cebf5e3a2d1eeba552d432e7c6d939f01ac1 ;;
        arm64) digest=8198b6655cfd4ab81716927cddde2cf20c1670f8835e275d8c441eda04669e02 ;;
    esac
    name=signoz-otel-collector_linux_$arch
    fetch "$name.tar.gz" signoz-otel-collector/releases/download/v0.144.5 "$digest"
    tar -xzf "$name.tar.gz" "$name/bin/signoz-otel-collector"
    mv "$name/bin/signoz-otel-collector" signoz-otel-collector
    chmod 755 signoz-otel-collector
fi
