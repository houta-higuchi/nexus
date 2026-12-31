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
probe="$S3_URL/$S3_BUCKET"
region=us-east-1
unset NEXUS_FILE_TEST_VIRTUAL_HOST
if [[ "${1:-}" == virtual ]]; then
    shift
    # 只接受解析到回环的测试域名，避免测试凭据或清理操作离开本机。
    S3_URL="http://localhost:$s3"
    S3_BUCKET="nexus-files-$(openssl rand -hex 6)-1234567890"
    python3 - "$S3_BUCKET.localhost" <<'PY'
import ipaddress, socket, sys
for name in ('localhost', sys.argv[1]):
    for entry in socket.getaddrinfo(name, 80):
        if not ipaddress.ip_address(entry[4][0]).is_loopback:
            sys.exit('S3 测试域名必须解析至回环地址')
PY
    probe="http://$S3_BUCKET.localhost:$s3/"
    region=ap-shanghai
    # 正向指定不可达的本机代理，让 .NET 只直连下方明确排除的回环地址。
    export HTTP_PROXY=http://127.0.0.1:1 HTTPS_PROXY=http://127.0.0.1:1
    export http_proxy="$HTTP_PROXY" https_proxy="$HTTPS_PROXY"
    export NEXUS_FILE_TEST_VIRTUAL_HOST=1
fi
export NO_PROXY="127.0.0.1,localhost,.localhost,${NO_PROXY:-}"
export no_proxy="$NO_PROXY"
AWS_ACCESS_KEY_ID=$(openssl rand -hex 12)
AWS_SECRET_ACCESS_KEY=$(openssl rand -hex 24)
export S3_URL S3_BUCKET AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY
(
    cd "$dir"
    export HOME="$dir" TMPDIR="$dir"
    exec "$weed" mini -ip=127.0.0.1 -ip.bind=127.0.0.1 -dir="$dir/data" -bucket="$S3_BUCKET" \
        -webdav=false -vector=false -admin.ui=false -admin.port="$admin" -admin.port.grpc="$admingrpc" \
        -admin.port.legacy=0 -mq.broker=false -s3.port.iceberg=0 -s3.port.lance=0 \
        -s3.domainName=localhost -s3.port="$s3" -master.port="$master" -volume.port="$volume" -filer.port="$filer" \
        -s3.port.grpc="$s3grpc" -master.port.grpc="$mastergrpc" -volume.port.grpc="$volumegrpc" \
        -filer.port.grpc="$filergrpc" -filer.localSocket="$dir/f.sock" -s3.localSocket="$dir/s.sock" \
        -s3.localFilerSocket="$dir/f.sock" -grpc.localSocketDir="$dir"
) > "$dir/weed.log" 2>&1 &
pid=$!
for i in {1..80}; do
    kill -0 "$pid"
    if curl -fsI --max-time 3 --noproxy '*' --aws-sigv4 "aws:amz:$region:s3" \
        --config - "$probe" > /dev/null <<< "user = \"$AWS_ACCESS_KEY_ID:$AWS_SECRET_ACCESS_KEY\""; then
        break
    fi
    if [[ "$i" == 80 ]]; then echo 'S3 服务未就绪' >&2; exit 1; fi
    sleep 0.5
done
unset Audit__RetentionDays
export NEXUS_FILE_TEST_S3=1
project=modules/file/test/Nexus.File.IntegrationTests
check_uploads=false
unset NEXUS_FILE_TEST_CLEANUP
if [[ "${1:-}" == probe ]]; then
    check_uploads=true
    set -- 'FullyQualifiedName~StorageCredentialsTests|FullyQualifiedName~S3LocationTests'
elif [[ "${1:-}" == cleanup ]]; then
    export NEXUS_FILE_TEST_CLEANUP=1
    set -- 'FullyQualifiedName~S3CleanupTests'
elif [[ "${1:-}" == browser ]]; then
    project=modules/iam/test/Nexus.Iam.IntegrationTests
    export NEXUS_BROWSER=1
    set -- 'FullyQualifiedName~FileTransferTests'
fi
dotnet test "$project" --no-build -m:1 --results-directory "${NEXUS_S3_RESULTS:-$project/obj/s3-results}" \
    --filter "${1:-FullyQualifiedName~ResumableTests|FullyQualifiedName~VersionTests|FullyQualifiedName~StorageCredentialsTests|FullyQualifiedName~RecycleTests|FullyQualifiedName~Tasks.RecoveryTests|FullyQualifiedName~Drain_allows|FullyQualifiedName~Upload_target|FullyQualifiedName~Uploads_validate_root|FullyQualifiedName~History_and_upload_worker|FullyQualifiedName~Concurrent_uploads_archive}" --logger trx

if [[ "$check_uploads" == true ]]; then
    # 专项在独占桶内只执行连接探测和已完成的文件读写。
    curl -fsS --max-time 10 --noproxy '*' --aws-sigv4 "aws:amz:$region:s3" \
        --config - "$probe?uploads" <<< "user = \"$AWS_ACCESS_KEY_ID:$AWS_SECRET_ACCESS_KEY\"" |
        python3 -c '
import sys, xml.etree.ElementTree as ET
root = ET.parse(sys.stdin).getroot()
if (root.tag.split("}")[-1] != "ListMultipartUploadsResult" or
        root.find("{*}Upload") is not None or root.findtext("{*}IsTruncated") != "false"):
    sys.exit("探测后存在残留分片上传或列举结果无效")
print("探测与读写后未发现残留分片上传")
'
fi
