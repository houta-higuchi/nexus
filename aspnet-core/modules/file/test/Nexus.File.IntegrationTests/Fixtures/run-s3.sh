#!/usr/bin/env bash
# SeaweedFS 4.59 验收入口。仅用于独立回环测试，数据在退出时移除。
set +x
set -euo pipefail
umask 077
cd "$(dirname "$0")/../../../../.."
weed=$(command -v "${WEED_BIN:-weed}")
dir=$(mktemp -d /tmp/nexus-s3.XXXXXXXX)
cleanup() {
    if [[ -n "${pid:-}" ]]; then
        kill -TERM "$pid" 2>/dev/null || true
        wait "$pid" || true
    fi
    rm -r -- "$dir"
}
trap cleanup EXIT
trap 'exit 130' INT TERM
mkdir "$dir/data"
read -r s3 master volume filer s3grpc mastergrpc volumegrpc filergrpc admin admingrpc < <(
    python3 - <<'PY'
import socket
sockets = [socket.socket() for _ in range(10)]
for sock in sockets:
    sock.bind(("127.0.0.1", 0))
print(*(sock.getsockname()[1] for sock in sockets))
PY
)
S3_URL="http://127.0.0.1:$s3"
S3_BUCKET=nexus-$(openssl rand -hex 8)
AWS_ACCESS_KEY_ID=$(openssl rand -hex 12)
AWS_SECRET_ACCESS_KEY=$(openssl rand -hex 24)
export S3_URL S3_BUCKET AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY
(
    cd "$dir"
    export HOME="$dir" TMPDIR="$dir"
    exec "$weed" mini -ip=127.0.0.1 -ip.bind=127.0.0.1 -dir="$dir/data" -bucket="$S3_BUCKET" \
        -webdav=false -vector=false -admin.ui=false -admin.port="$admin" -admin.port.grpc="$admingrpc" \
        -admin.port.legacy=0 -mq.broker=false -s3.port.iceberg=0 -s3.port.lance=0 \
        -s3.port="$s3" -master.port="$master" -volume.port="$volume" -filer.port="$filer" \
        -s3.port.grpc="$s3grpc" -master.port.grpc="$mastergrpc" -volume.port.grpc="$volumegrpc" \
        -filer.port.grpc="$filergrpc" -filer.localSocket="$dir/f.sock" -s3.localSocket="$dir/s.sock" \
        -s3.localFilerSocket="$dir/f.sock" -grpc.localSocketDir="$dir"
) > "$dir/weed.log" 2>&1 &
pid=$!
for i in {1..80}; do
    kill -0 "$pid"
    if curl -fsI --max-time 3 --noproxy '*' --aws-sigv4 'aws:amz:us-east-1:s3' \
        --config - "$S3_URL/$S3_BUCKET" > /dev/null <<< "user = \"$AWS_ACCESS_KEY_ID:$AWS_SECRET_ACCESS_KEY\""; then
        break
    fi
    if [[ "$i" == 80 ]]; then echo 'S3 服务未就绪' >&2; exit 1; fi
    sleep 0.5
done
unset Audit__RetentionDays
export NEXUS_FILE_TEST_S3=1
project=modules/file/test/Nexus.File.IntegrationTests
if [[ "${1:-}" == browser ]]; then
    project=modules/iam/test/Nexus.Iam.IntegrationTests
    export NEXUS_BROWSER=1
    set -- 'FullyQualifiedName~FileTransferTests'
fi
dotnet test "$project" --no-build -m:1 --results-directory "$project/obj/s3-results" \
    --filter "${1:-FullyQualifiedName~ResumableTests|FullyQualifiedName~VersionTests|FullyQualifiedName~StorageCredentialsTests|FullyQualifiedName~RecycleTests|FullyQualifiedName~RecoveryTests|FullyQualifiedName~Drain_allows|FullyQualifiedName~Upload_target|FullyQualifiedName~Uploads_validate_root|FullyQualifiedName~History_and_upload_worker|FullyQualifiedName~Concurrent_uploads_archive}" --logger trx
