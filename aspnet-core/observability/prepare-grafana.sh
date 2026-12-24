#!/bin/sh
set -eu
cd "$(dirname "$0")"
dest="${GRAFANA_FILES:-.local-grafana}"
mkdir -p "$dest"
cd "$dest"
fetch() {
    archive="${1##*/}"
    if [ ! -f "$archive" ]; then
        curl -fsSL --retry 3 "https://github.com/$1" -o "$archive"
    fi
    printf '%s  %s\n' "$2" "$archive" | shasum -a 256 -c -
}
fetch grafana/tempo/releases/download/v2.8.1/tempo_2.8.1_linux_amd64.tar.gz 3ae537720814c7c5bea9e7ff82c373b62c44eea1271e1d0ac34d92922f53b223
fetch grafana/loki/releases/download/v3.5.1/loki-linux-amd64.zip 08629c54448e33781b7d6bbd03e67b61c82d5d1cc4f9db3cc25da096b734ca21
fetch prometheus/prometheus/releases/download/v3.4.1/prometheus-3.4.1.linux-amd64.tar.gz 09203151c132f36b004615de1a3dea22117ad17e6d7a59962e34f3abf328f312
tar xzf tempo_2.8.1_linux_amd64.tar.gz tempo
unzip -oq loki-linux-amd64.zip loki-linux-amd64
tar xzf prometheus-3.4.1.linux-amd64.tar.gz --strip-components=1 prometheus-3.4.1.linux-amd64/prometheus
chmod 755 tempo loki-linux-amd64 prometheus
